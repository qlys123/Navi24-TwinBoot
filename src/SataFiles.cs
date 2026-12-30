using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace TwinBoot {
 // One installation volume holds the four original non-overlapping Apple slices;
 // the boot volume carries only the EFI and its local verification information.
 internal static class SataFiles {
    const string AppleDir="N24FULL", RecoveryDir="com.apple.recovery.boot";
    public const string CpioSha="2ba4b9e0b649bc2791c726006fd694753dfa5d528ba924df46d1671bb5595f40";
    public const string Done=SataReview.Done, Sums=SataReview.Sums;
    static void CheckSmall(string path,string hash,long length){
        Util.NoLink(path);var f=new FileInfo(path);
        Util.Require(f.Exists&&f.Length==length&&Util.ShaFile(path)==hash,"文件不存在或不符合本版清单 · "+Path.GetFileName(path));
    }
    static void Put(string root,string name,byte[] bytes){
        Util.Require(name.Split('/').All(k=>k.Length>0&&k!="."&&k!=".."&&k.IndexOfAny(Path.GetInvalidFileNameChars())<0),"拒绝不安全的路径。");
        string path=root;
        foreach(var c in name.Split('/')){path=Path.Combine(path,c);Util.NoLink(path);}
        string hash=Util.Sha(bytes);
        if(!File.Exists(path)){
            var tmp=path+".tmp-"+Util.Id().Substring(0,8);
            Util.Save(tmp,bytes);CheckSmall(tmp,hash,bytes.Length);File.Move(tmp,path);
        }
        CheckSmall(path,hash,bytes.Length);
    }
    static void RequireOnly(string dir,params string[] allowed){
        Util.NoLink(dir);if(!Directory.Exists(dir))return;
        foreach(var f in Directory.GetFileSystemEntries(dir)){
            Util.NoLink(f);
            Util.Require(!Directory.Exists(f)&&allowed.Contains(Path.GetFileName(f),StringComparer.OrdinalIgnoreCase),"专用系统分段目录中有其他文件，拒绝合并。");
        }
    }
    static string Choose(string root,string scratch,string name){
        var old=Path.Combine(root,name);var work=Path.Combine(scratch,name);
        Util.NoLink(old);Util.NoLink(work);
        Util.Require(!File.Exists(old)&&!File.Exists(work)&&!(Directory.Exists(old)&&Directory.Exists(work)),"发现两份同名系统目录，请检查介质。");
        return Directory.Exists(old)?old:work;
    }
    static void Publish(string stage,string final,Action validate){
        validate();Util.NoLink(stage);Util.NoLink(final);
        if(!String.Equals(stage,final,StringComparison.OrdinalIgnoreCase)){
            Util.Require(!Directory.Exists(final)&&!File.Exists(final),"拒绝覆盖已有安装区文件。");Directory.Move(stage,final);
        }
    }
    public static Options OptionsFor(Hardware h){
        return OptionsFor(h,null,BoardFit.Auto(h,null));
    }
    internal static Options OptionsFor(Hardware h,PortSurvey ports,BoardFit fit){
        SataPlan.CheckHardware(h);string key=fit.Encode(h,ports);
        var o=new Options{Mode=2,Direct=true,Image=false,Hw=h,Experimental=true,Download=true,
            UseSound=fit.AudioId!=0,Layout=fit.AudioId,UseNetwork=h.Lan,LanPath=fit.InternalLan?h.BuiltInPath:"",BoardChoice=key,Selection=fit.Bind(h,ports),Map=fit.Map,
            WantWifi=fit.Wifi,WantBluetooth=fit.Bt,VirtualMap=fit.VirtualMap,Rebar=fit.Rebar,DebugGpu=fit.Debug};
        if(fit.Map)h.Ports=ports.Proposed.ToList();
        o.Check();return o;
    }
    // A previous download may have completed just before the final UAC prompt.
    // Reuse it only after checking both manifests and every byte of the four pieces.
    public static string Prepare(string root,string loader,Options o,Job j,Action validate,Apple.Reader source,string portable=null){
        Util.CheckDir(root);Util.CheckDir(loader);validate();SataPlan.CheckHardware(o.Hw);o.Check();
        string sum=Path.Combine(loader,Sums),efi=Path.Combine(loader,"EFI");
        Util.NoLink(sum);Util.NoLink(efi);
        if(!File.Exists(sum)){
            Util.Require(!Directory.Exists(efi)&&!File.Exists(Path.Combine(root,Done)),"存在未签收的引导或完成标记，拒绝重建或合并。");
            return Build(root,loader,o,j,validate,source,portable);
        }
        j.Say(2,"发现已写入的引导清单。正在复核原有安装文件…");
        var a=new Assets();string digest=ReadDigest(loader);
        string pkg=Path.Combine(root,AppleDir);Util.CheckDir(pkg);
        PieceStream.VerifyFiles(pkg,j.Range(2,90));
        validate();
        if(!Directory.Exists(efi)){
            // Only the narrow failure window between placing the manifest and
            // moving EFI is recoverable. An arbitrary existing EFI is never replaced.
            string[] found=Directory.EnumerateDirectories(loader)
                .Where(x=>Regex.IsMatch(Path.GetFileName(x),@"\AN24TMP-[0-9a-f]{12}\z"))
                .Where(x=>{Util.NoLink(x);return File.Exists(Path.Combine(x,Sums))&&ReadDigest(x)==digest&&Directory.Exists(Path.Combine(x,"EFI"));}).ToArray();
            Util.Require(found.Length==1,"引导文件不完整，未找到唯一的已核验临时目录。");
            Review(found[0],digest,a,o.Selection);validate();Directory.Move(Path.Combine(found[0],"EFI"),efi);
        }
        j.Say(93,"重新核验 EFI、恢复环境与桌面工具。");
        validate();FinishReceipt(root,loader,digest,a,o.Selection);validate();
        j.Say(100,"可继续标记 EFI，不重复分区。");return digest;
    }
    static string LocalFile(string root,string name,long size){
        Util.CheckDir(root);string file=Path.Combine(root,name);Util.NoLink(file);
        Util.Require(File.Exists(file)&&new FileInfo(file).Length==size,"离线包不完整或版本不符。请核对 N24Offline 或将启动器单独放入空目录联网制作。");
        return file;
    }
    static Apple.Reader LocalReader(FileStream f){
        return (i,c,b,r)=>{r.Poll();lock(f){f.Position=c.Start;Util.ReadAll(f,b,c.Length);}};
    }
    static void OfflineRecovery(string rec,string local,Job j){
        string list=LocalFile(local,Apple.ListFile,3352),dmg=LocalFile(local,Apple.DmgFile,Apple.RecoveryBytes);
        var m=Apple.ReadCnk(list);
        Directory.CreateDirectory(rec);
        Put(rec,Apple.ListFile,File.ReadAllBytes(list));
        using(var input=Util.Read(dmg))Apple.Fetch(Path.Combine(rec,Apple.DmgFile),m,LocalReader(input),j,2);
    }
    public static string Build(string root,string loader,Options o,Job j,Action validate,Apple.Reader source,string portable=null){
        Util.CheckDir(root);Util.CheckDir(loader);validate();
        Util.Require(!String.Equals(root,loader,StringComparison.OrdinalIgnoreCase)&&o.Mode==2&&o.Hw!=null&&o.Download&&!o.Image,"需要两块不同的新 FAT32 分区与目标硬件实测信息。");
        SataPlan.CheckHardware(o.Hw);o.Check();
        var kitFolder=Path.Combine(root,SataPlan.Kit);Util.CheckDir(kitFolder);Directory.CreateDirectory(kitFolder);
        if(o.BoardChoice!=null){validate();Put(kitFolder,BoardFit.Settings,Util.Utf8.GetBytes(o.BoardChoice));}
        var work=Path.Combine(kitFolder,"Temp-24H350");Util.CheckDir(work);Directory.CreateDirectory(work);
        string rec=Choose(root,work,RecoveryDir),pkg=Choose(root,work,AppleDir);
        string finalRec=Path.Combine(root,RecoveryDir),finalPkg=Path.Combine(root,AppleDir);
        var pieces=Enumerable.Range(0,4).Select(PieceStream.Name).ToArray();
        RequireOnly(pkg,pieces.Concat(new[]{"Assistant.cpio"}).ToArray());
        RequireOnly(rec,Apple.ListFile,Apple.DmgFile,Apple.DmgFile+".part");
        if(pkg==finalPkg)Util.Require(PieceStream.Missing(pkg)==0,"已发布系统目录不完整，拒绝覆盖。");
        long missing=PieceStream.Missing(pkg)+(File.Exists(Path.Combine(rec,Apple.DmgFile))?0:Apple.RecoveryBytes);
        Util.Require(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace>missing+640*SataPlan.MiB,"安装资料区剩余容量不足。");
        var prod=new Product{Mode=2,Folder=Util.Fresh(kitFolder,"Build")};
        j.LogPath=prod.Log=Path.Combine(prod.Folder,"制作日志.txt");o.Destination=kitFolder;
        j.Say(0,"本机设置 · "+(o.UseSound?"音频布局 "+o.Layout:"板载音频关闭")+
            (o.Map?" · 生成 "+o.Hw.Ports.Count+" 个逻辑端口，A 入口保持默认枚举":" · 保留原 USB 枚举")+
            (o.Radio?" · 蓝牙入口":"")+(o.Wireless?" · 无线入口":""));
        j.Say(0,"独立 SATA 模式 · 只在刚核对过的分区新建安装文件。");
        var a=new Assets();
        string local=null,drivers=null;
        if(portable!=null){
            Util.CheckDir(portable);
            local=Path.Combine(portable,"Apple-24H350");drivers=Path.Combine(portable,"Components");
            Util.CheckDir(local);Util.CheckDir(drivers);
            Util.Require(Directory.Exists(local)&&Directory.Exists(drivers),"N24Offline 需要配套 Apple-24H350 和 Components。单独放置启动器即可联网准备。");
            j.Say(1,"使用启动器旁的离线资料，逐段核验原件和所有驱动。");
        }
        Drivers.Complete(a,Path.Combine(kitFolder,"Components"),o,j.Range(0,12),drivers);
        validate();j.Say(12,"核验 Apple 恢复环境，准备本机安装器。");
        if(rec==finalRec){
            using(var f=Util.Read(Path.Combine(rec,Apple.DmgFile)))Apple.ReadCnk(Path.Combine(rec,Apple.ListFile)).Verify(f,j.Range(12,18));
        }else if(local!=null)OfflineRecovery(rec,local,j.Range(12,18));
        else Apple.Acquire(rec,false,j.Range(12,18));
        validate();j.Say(18,"直接分段到 SATA。已核对的下载片段可续用。");
        using(var f=new PieceStream(pkg,pkg!=finalPkg)){
            if(pkg==finalPkg)Apple.Package().Verify(f,j.Range(18,73));
            else if(local!=null){
                using(var input=Util.Read(LocalFile(local,Apple.FullFile,Apple.PackageBytes)))Apple.FillPieces(f,LocalReader(input),j.Range(18,73),3);
            }else if(source==null)Apple.AcquirePieces(f,j.Range(18,73));
            else Apple.FillPieces(f,source,j.Range(18,73),4);
        }
        validate();PieceStream.VerifyFiles(pkg,j.Range(73,89));
        for(int k=0;k<4;k++)prod.Files.Add(new Item(AppleDir+"/"+pieces[k],PieceStream.FileAt(pkg,k),0,PieceStream.Bytes(k),Maker.PartHash[k]));
        j.Say(89,"AMD 六核、独显和板载设备配置检查。");
        Maker.MakeBoot(prod,o,a,j.Range(89,95));
        var app=prod.Files.Single(x=>x.Name==AppleDir+"/Assistant.cpio");string cpio=Path.Combine(pkg,"Assistant.cpio");
        if(!File.Exists(cpio)){validate();Put(pkg,"Assistant.cpio",File.ReadAllBytes(app.Path));}
        CheckSmall(cpio,CpioSha,58429952);
        RequireOnly(pkg,pieces.Concat(new[]{"Assistant.cpio"}).ToArray());
        RequireOnly(rec,Apple.ListFile,Apple.DmgFile);
        j.Say(95,"整理安装区和诊断工具。");
        Publish(pkg,finalPkg,validate);Publish(rec,finalRec,validate);
        // Never put the bootstrapper in the data volume's EFI path.
        foreach(var f in prod.Files.Where(x=>x.Data!=null&&!x.Name.StartsWith("EFI/")&&x.Name!=Sums)){
            j.Poll();Put(root,f.Name,f.Data);
        }
        if(!File.Exists(Path.Combine(root,"GO")))throw new InvalidDataException("缺少专用的恢复环境启动命令。");
        j.Say(96,"核对独立引导区。");
        var set=prod.Files.Where(f=>f.Name.StartsWith("EFI/")).OrderBy(f=>f.Name=="EFI/BOOT/BOOTX64.EFI"?1:0).ToList();
        var sums=prod.Files.Single(f=>f.Name==Sums).Data;
        string modes=SataReview.Menu(o.Radio,o.Wireless,o.UseSound);
        Put(root,"N24MENU.TXT",Util.Utf8.GetBytes(modes+"\n"));
        var final=Path.Combine(loader,"EFI");
        Util.NoLink(final);Util.Require(!Directory.Exists(final)&&!File.Exists(final),"已有引导，请先使用已完成检查。不会合并现有 EFI。");
        foreach(string f in Directory.GetFileSystemEntries(loader)){
            if(SataBind.SystemFile(f))continue;
            string leaf=Path.GetFileName(f);Util.NoLink(f);
            Util.Require(leaf==SataPlan.Stamp||leaf==Sums||Regex.IsMatch(leaf,"^N24TMP-[0-9a-f]{12}$"),"引导区有不属于本任务的内容，停止。");
        }
        validate();var temp=Path.Combine(loader,"N24TMP-"+Util.Id().Substring(0,12));
        Util.Require(!Directory.Exists(temp)&&!File.Exists(temp),"临时目录冲突。");Directory.CreateDirectory(temp);
        foreach(var f in set){j.Poll();Put(temp,f.Name,f.Data);}
        Put(temp,Sums,sums);
        string digest=Util.Sha(sums);
        Review(temp,digest,a,o.Selection);
        validate();j.Say(98,"文件校验通过。最后放置 UEFI 引导目录。");
        // Both moves stay inside the newly allocated boot volume.
        Put(loader,Sums,sums);validate();Directory.Move(Path.Combine(temp,"EFI"),final);
        Review(loader,digest,a,o.Selection);
        FinishReceipt(root,loader,digest,a,o.Selection);validate();
        j.Say(100,"SATA 文件已就绪。下一步确认将本次新建的 512 MiB 分区标记为 EFI。");
        return digest;
    }
    public static void Review(string root,string expected,Assets kit,DriverPlan plan){
        SataReview.Review(root,expected,Util.Sha(kit.Get("selector.efi")),kit.Get("Pinned.tsv"),plan);
    }
    public static void FinishReceipt(string root,string loader,string digest,Assets a,DriverPlan plan){
        Review(loader,digest,a,plan);
        string profiles=SataReview.Menu(File.Exists(Path.Combine(loader,"EFI","N24R","OpenCore.efi")),
            File.Exists(Path.Combine(loader,"EFI","N24W","OpenCore.efi")),File.Exists(Path.Combine(loader,"EFI","N24C","OpenCore.efi")));
        var modes=Util.Utf8.GetBytes(profiles+"\n");CheckSmall(Path.Combine(root,"N24MENU.TXT"),Util.Sha(modes),modes.Length);
        foreach(var key in a.Keys.Where(k=>k.StartsWith("mac/"))){
            var b=a.Get(key);CheckSmall(Path.Combine(root,key.Substring(4)),Util.Sha(b),b.Length);
        }
        string pkg=Path.Combine(root,AppleDir);Util.NoLink(pkg);
        for(int k=0;k<4;k++){
            string f=PieceStream.FileAt(pkg,k);Util.NoLink(f);Util.Require(File.Exists(f)&&new FileInfo(f).Length==PieceStream.Bytes(k),"完整包分段不齐。");
        }
        CheckSmall(Path.Combine(pkg,"Assistant.cpio"),CpioSha,58429952);
        CheckSmall(Path.Combine(root,RecoveryDir,Apple.ListFile),Apple.RecoveryDigest,3352);
        CheckSmall(Path.Combine(root,RecoveryDir,Apple.DmgFile),Apple.DmgSha,Apple.RecoveryBytes);
        Put(root,Done,Util.Utf8.GetBytes("N24-SATA-11\n"+digest+"\n"));
    }
    public static string ReadDigest(string loader){
        var path=Path.Combine(loader,Sums);Util.NoLink(path);Util.Require(File.Exists(path)&&new FileInfo(path).Length<256*1024,"找不到本次引导清单。");return Util.ShaFile(path);
    }
 }
}
