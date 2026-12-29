using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace TwinBoot {
 // This class never opens raw devices and contains no format, overwrite or delete operation.
 internal sealed class UsbTarget {
    public Disk Device;
    public Part Part;
    public string Root,VolumeId;
    public long Space;
    public static string Ask(int n,string letter){return "USB "+n+" "+letter;}
    public string Phrase {get{return Ask(Device.Number,Part.Letter);}}
    public string Display {get{return Device.Title+"   "+Root+"   FAT32   可用 "+Util.Size(Space);}}
    public override string ToString(){return Display;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool GetVolumeNameForVolumeMountPoint(string point,StringBuilder name,int length);
    static string Vol(string root){
        var result=new StringBuilder(128);
        Util.Require(GetVolumeNameForVolumeMountPoint(root,result,result.Capacity),"未能复核 U 盘卷标识。");
        return result.ToString();
    }
    static bool SystemFolder(string path){
        string leaf=Path.GetFileName(path);
        return (leaf.Equals("System Volume Information",StringComparison.OrdinalIgnoreCase)||leaf.Equals("$RECYCLE.BIN",StringComparison.OrdinalIgnoreCase))
            && Directory.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
    }
    public static bool Allowed(Disk d){
        return d!=null && d.Thumb && d.Parts.Count==1 && d.Bytes>0 && d.Bytes<=256L*1024*1024*1024 &&
            d.Parts[0].Fs=="FAT32" && d.Parts[0].Offset>0 && d.Parts[0].Bytes>0 && Regex.IsMatch(d.Parts[0].Letter??"","^[D-Z]$");
    }
    static UsbTarget Inspect(Disk d,Product product,bool empty){
        Util.Require(Allowed(d),"该盘不属于单分区 FAT32 可移动 U 盘。");
        var part=d.Parts[0];string root=part.Letter+@":\";
        string vol=Vol(root);var info=new DriveInfo(root);
        Util.Require(info.IsReady && info.DriveType==DriveType.Removable && info.DriveFormat=="FAT32","只允许可移动 FAT32 U 盘。");
        Util.Require(vol!=Vol(Path.GetPathRoot(Environment.SystemDirectory)) && vol!=Vol(Path.GetPathRoot(product.ImageFile)),"拒绝写入系统或镜像所在卷。");
        Util.Require(part.Bytes<=d.Bytes && part.Offset<=d.Bytes-part.Bytes+1048576 && info.TotalSize<=part.Bytes && !String.IsNullOrEmpty(vol),"介质容量不一致。");
        if(empty){
            Util.Require(Directory.EnumerateFileSystemEntries(root).All(SystemFolder),"U 盘已有个人文件或引导目录，不执行复制。");
            Util.Require(info.AvailableFreeSpace>=product.VolumeBytes+64*1048576L,"U 盘空间不足。请使用空白 32 GB FAT32 U 盘。");
        }
        return new UsbTarget{Device=d,Part=part,Root=root,VolumeId=vol,Space=info.AvailableFreeSpace};
    }
    public static List<UsbTarget> Find(Product p){
        Util.Require(p!=null && !string.IsNullOrEmpty(p.ImageFile),"请先制作镜像。");
        var result=new List<UsbTarget>();
        foreach(var d in Inventory.Storage().Where(Allowed)){
            try{result.Add(Inspect(d,p,true));}catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return result;
    }
    public bool Matches(UsbTarget t) {
        return t!=null && t.VolumeId==VolumeId && t.Root==Root && t.Device.Key==Device.Key &&
           t.Device.Model==Device.Model && t.Device.Number==Device.Number && t.Device.Bytes==Device.Bytes &&
           t.Part.Number==Part.Number && t.Part.Bytes==Part.Bytes && t.Part.Offset==Part.Offset && t.Part.Letter==Part.Letter;
    }
    void Refresh(Product p,bool empty){
        var d=Inventory.Storage().SingleOrDefault(x=>x.Number==Device.Number);
        Util.Require(Allowed(d)&&Matches(Inspect(d,p,empty)),"盘号、硬件或分区有变化，已停止。请重新检测。");
    }
    public static void CopyStream(Product product,Stream input,string root,Action recheck,Job job){
        var buffer=new byte[2*1048576];long done=0,total=product.VolumeBytes;
        var list=product.Files.OrderBy(f=>f.Name=="EFI/BOOT/BOOTX64.EFI"?2:f.Name.StartsWith("EFI/")?1:0).ThenBy(f=>f.Offset);
        var folders=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(Item item in list){
            job.Poll();recheck();
            string[] parts=item.Name.Split('/');string path=root;
            for(int k=0;k<parts.Length-1;k++){
                path=Path.Combine(path,parts[k]);
                if(folders.Add(path)){
                    Util.Require(!Directory.Exists(path)&&!File.Exists(path),"同名目录已出现，取消复制。");
                    Directory.CreateDirectory(path);
                }
                Util.NoLink(path);
            }
            recheck();
            string dest=Path.Combine(path,parts.Last());
            input.Position=item.Offset;
            using(var f=Util.New(dest)){
                Util.Require(Item.Pump(input,f,item.Length,job.Range(0,65),"复制 · "+parts.Last(),done,total,buffer)==item.Hash,"镜像数据已变化。");
                f.Flush(true);
            }
            done+=item.Length;
            job.Tick((int)(65L*done/Math.Max(1,total)),"写入 U 盘  "+Util.Size(done)+" / "+Util.Size(total));
        }
        job.Say(65,"已按原目录新建文件，开始回读 U 盘。");done=0;
        var sub=job.Range(65,100);
        foreach(Item item in list){
            job.Poll();recheck();
            string dest=Path.Combine(root,item.Name);
            Util.NoLink(dest);
            using(var f=Util.Read(dest))Util.Require(f.Length==item.Length &&
              Item.Pump(f,null,item.Length,sub,"回读 U 盘",done,total,buffer)==item.Hash,"U 盘回读失败，请暂停使用并检查介质。");
            done+=item.Length;
        }
        job.Say(100,"U 盘文件已全部回读验证。");
    }
    public void Write(Product p,string phrase,Job j){
        Util.Require(phrase==Phrase,"确认短语与当前 U 盘不一致。");
        Refresh(p,true);
        Util.NoLink(p.ImageFile);
        using(var input=Util.Read(p.ImageFile)){
            j.Say(0,"复核镜像内容与设备身份。请勿插拔任何存储设备。");
            p.CheckFiles(input,j.Range(0,25));
            Refresh(p,true);
            j.Say(25,"设备与空目录检查通过。仅新建文件，不分区、不格式化。");
            CopyStream(p,input,Root,()=>Util.Require(Vol(Root)==VolumeId,"U 盘已被替换。"),j.Range(25,99));
        }
        Refresh(p,false);
        j.Say(100,"已通过 U 盘回读。使用系统安全弹出功能后再拔盘。");
    }
 }
 // Only a release-specific, compile-time pinned manifest may be re-opened.
 internal static class Bundled {
    public const string Manifest="Media.tsv";
    public static string InitialFolder {
        get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Ready");}
    }
    public static Product Open(string dir,string expected){
        Util.CheckDir(dir);
        string index=Path.Combine(dir,Manifest);
        Util.NoLink(index);
        Util.Require(expected!=null && expected.Length==64 && File.Exists(index) && new FileInfo(index).Length<524288,"未找到随附的成品清单。");
        var raw=File.ReadAllBytes(index);
        Util.Require(Util.Sha(raw)==expected,"随附清单与本版程序不符，请重新制作。");
        string[] rows=Util.Utf8.GetString(raw).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
        Util.Require(rows.Length>10&&rows.Length<2000&&rows[0]=="N24-INDEX-1\t2","成品清单标识无效。");
        string image=Path.Combine(dir,Maker.MediaName(2));
        Util.NoLink(image);
        Util.Require(File.Exists(image)&&new FileInfo(image).Length==FatImage.Size(2),"随附完整镜像缺失或长度错误。");
        var p=new Product{Mode=2,Folder=dir,ImageFile=image};
        foreach(var row in rows.Skip(1)){
            string[] f=row.Split('\t');
            Util.Require(f.Length==4 && Regex.IsMatch(f[0],"^[0-9a-f]{64}$"),"成品清单条目不完整。");
            long a=long.Parse(f[1]),n=long.Parse(f[2]);
            Util.Require(a>=1048576 && n>=0 && n<=UInt32.MaxValue && a<=FatImage.Size(2)-n,"成品清单数据范围有误。");
            p.Files.Add(new Item(f[3],image,a,n,f[0]){Offset=a});
        }
        Util.Require(p.Files.Any(x=>x.Name=="EFI/BOOT/BOOTX64.EFI") && p.Files.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==p.Files.Count,"引导入口缺失或重复。");
        for(int i=0;i<4;i++)Util.Require(p.Files.Single(x=>x.Name=="N24FULL/InstallAssistant.pkg."+i).Hash==Maker.PartHash[i],"系统包部分摘要无效。");
        return p;
    }
 }
}
