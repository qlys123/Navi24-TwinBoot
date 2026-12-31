using System;
using System.Xml.Linq;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace TwinBoot {
 internal sealed class Product {
    public string Folder,ImageFile,Log;
    public int Mode;
    public readonly List<Item> Files=new List<Item>();
    public long VolumeBytes {get{return Files.Sum(f=>f.Length);}}
    public void Add(string name,byte[] b){Files.Add(new Item(name,b));}
    public string BuildList(){
        var t=new StringBuilder();
        t.AppendLine("N24-INDEX-1\t"+Mode);
        foreach(var f in Files.OrderBy(x=>x.Name,StringComparer.Ordinal)){
            t.AppendLine(f.Hash+"\t"+f.Offset+"\t"+f.Length+"\t"+f.Name);
        }
        return t.ToString();
    }
    public void CheckFiles(Stream input,Job job){
        Util.Require(input.Length==FatImage.Size(Mode),"所制作镜像大小已发生变化，取消写入。");
        long total=VolumeBytes,done=0;
        var buf=new byte[2*1048576];
        foreach(var f in Files.OrderBy(x=>x.Offset)) {
            job.Poll();input.Position=f.Offset;
            var hash=Item.Pump(input,null,f.Length,job,"校验 U 盘来源",done,total,buf);
            Util.Require(hash==f.Hash,"来源镜像内容与清单不符，请重新制作。");done+=f.Length;
        }
    }
 }
 internal static class Maker {
    public static readonly string[] PartHash={"e8cfac870fd1c429d2cb7f2ac7523931e92c301e034c417f23d49aca7e5538d7","f65cacc59449881778595d8276f18a208704c4797f3d841cff5de30b3fc86bd8","3b07145987a6f84da582f6780c34878a4970652c967a2fada8c188815cf8967e","6160981a7670d48bb5c3e55e04985a236c55a80461cba3c9de34f9a3eea5f48c"};
    public static readonly string[] Names={"仅引导与诊断","Apple 恢复环境","完整安装介质"};
    public static readonly string[] Builds={"Darwin 24.x","15.6.1 · 24G90","15.8.5 · 24H350"};
    public static string MediaName(int mode){return mode==2?"Navi24-Sequoia-24H350.img":mode==1?"Navi24-Recovery-24G90.img":"Navi24-Boot.img";}
    static long Remaining(string path,long full){
        if(File.Exists(path))return 0;
        string tmp=path+".part";
        if(!File.Exists(tmp))return full;
        Util.NoLink(tmp);
        return Math.Max(0,full-new FileInfo(tmp).Length);
    }
    public static long Needed(Options o){
        long n=512L*1048576 + (o.Image?FatImage.Size(o.Mode):0);
        if(o.Download && o.Mode>0) {
            string cache=Path.Combine(o.Destination,"Apple-24H350");
            n+=Remaining(Path.Combine(cache,Apple.DmgFile),Apple.RecoveryBytes);
            if(o.Mode==2)n+=Remaining(Path.Combine(cache,Apple.FullFile),Apple.PackageBytes);
        }
        return n;
    }
    static void CheckSource(string p,long size) {
        Util.Require(!String.IsNullOrWhiteSpace(p),"请选择本地系统文件。");
        Util.CheckDir(Path.GetDirectoryName(Path.GetFullPath(p)));
        Util.NoLink(p);
        Util.Require(File.Exists(p) && new FileInfo(p).Length==size,"缺少对应的 "+Path.GetFileName(p)+" 或字节数不符。需要 "+size+" 字节。");
    }
    static string Local(string path){
        Util.Require(!String.IsNullOrWhiteSpace(path),"请选择包含 Apple 恢复文件的目录。");
        Util.CheckDir(path);
        if(!File.Exists(Path.Combine(path,Apple.DmgFile))&&Directory.Exists(Path.Combine(path,"com.apple.recovery.boot")))
            return Path.Combine(path,"com.apple.recovery.boot");
        return path;
    }
    public static void Preflight(Options o) {
        o.Check();
        Util.Require(!String.IsNullOrWhiteSpace(o.Destination),"需要一个独立工作目录。");
        Util.CheckDir(o.Destination);
        string full=Path.GetFullPath(o.Destination);
        Util.Require(full.Length<=108 && full.Length>3 && !full.Contains("\t"),"请选择长度不超过 108 字的本地子目录。");
        Util.Require(!Path.GetPathRoot(full).Equals(Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase),"工作目录请放在 H 盘等非 Windows 系统盘。");
        Util.Space(full,Needed(o));
        if(o.Mode>0&&!o.Download){
            string dir=Local(o.RecoveryFolder);
            CheckSource(Path.Combine(dir,Apple.DmgFile),Apple.RecoveryBytes);
            CheckSource(Path.Combine(dir,Apple.ListFile),3352);
            if(o.Mode==2)CheckSource(o.PackagePath,Apple.PackageBytes);
        }
    }
    static void Sources(Product prod,Options o,Job j){
        if(o.Mode==0){j.Say(100,"只生成引导与检测工具。");return;}
        string rec,pkg;
        if(o.Download){
            rec=Path.Combine(o.Destination,"Apple-24H350");pkg=Path.Combine(rec,Apple.FullFile);
            Apple.Acquire(rec,o.Mode==2,j);
        }else{
            rec=Local(o.RecoveryFolder);pkg=o.PackagePath;
            j.Say(0,"核对本地 15.6.1 恢复文件的签名与各段摘要。");
            using(var f=Util.Read(Path.Combine(rec,Apple.DmgFile)))
                Apple.ReadCnk(Path.Combine(rec,Apple.ListFile)).Verify(f,j.Range(0,o.Mode==2?7:100));
            if(o.Mode==2){
                j.Say(7,"核对本地完整系统 15.8.5（24H350）的 XAR 签名及 1,493 段数据。");
                using(var f=Util.Read(pkg))Apple.Package().Verify(f,j.Range(7,100));
            }
        }
        prod.Files.Add(new Item("com.apple.recovery.boot/"+Apple.ListFile,Path.Combine(rec,Apple.ListFile),0,3352,Apple.RecoveryDigest));
        prod.Files.Add(new Item("com.apple.recovery.boot/"+Apple.DmgFile,Path.Combine(rec,Apple.DmgFile),0,Apple.RecoveryBytes,Apple.DmgSha));
        if(o.Mode==2){
            for(int k=0;k<4;k++){
                long pos=k*4000000000L;
                prod.Files.Add(new Item("N24FULL/InstallAssistant.pkg."+k,pkg,pos,Math.Min(4000000000L,Apple.PackageBytes-pos),PartHash[k]));
            }
        }
    }
    static void ReadEfi(Product p,string dir,string folder){
        string path=Path.Combine(dir,"EFI","OC");
        foreach(var src in Directory.GetFiles(path,"*",SearchOption.AllDirectories).OrderBy(x=>x,StringComparer.Ordinal)){
            string name="EFI/"+folder+"/"+src.Substring(path.Length+1).Replace('\\','/');
            p.Add(name,File.ReadAllBytes(src));
        }
    }
    internal static void MakeBoot(Product p,Options o,Assets assets,Job j) {
        string dest=p.Folder;
        var boot=new BootKit(assets,dest);
        string prof=Path.Combine(dest,"Profiles");
        var x=Path.Combine(prof,BootKit.Basic);var y=Path.Combine(prof,BootKit.Test);
        j.Say(0,"构建 A · WhateverGreen 基础显示，保留故障恢复路径。");
        boot.Create(x,o,false);
        j.Say(25,"A 通过 ocvalidate。构建 B · Navi 24，核对 743F 与四个匹配入口。");
        boot.Create(y,o,true);
        j.Say(50,"B 通过 ocvalidate。核对两份独立引导及本地平台身份。");
        ReadEfi(p,x,"OC");ReadEfi(p,y,"N24B");
        if(o.Radio){
            string r=Path.Combine(prof,"R-Realtek");
            j.Say(60,"校验 R · 独立的板载蓝牙试验入口，检查内部端口与固件依赖。");
            boot.Create(r,o,true,true);
            ReadEfi(p,r,"N24R");
            string t=Path.Combine(prof,"T-BasicBT");
            boot.Create(t,o,false,true);
            ReadEfi(p,t,"N24T");
            j.Say(80,"R 与 T 通过 ocvalidate。蓝牙冷启动、配对、音频需目标机验证。");
        }else if(o.WantBluetooth)j.Say(80,"报告未匹配板载模块或缺少内置蓝牙端口，跳过 R。");
        if(o.Wireless){
            string w=Path.Combine(prof,"W-Wireless");
            j.Say(81,"检查 W · 原生 AirportRTW 2.3.3，不更改系统安全策略。");
            boot.Create(w,o,true,o.Radio,true);
            ReadEfi(p,w,"N24W");
            string fback=Path.Combine(prof,"F-BasicWiFi");
            boot.Create(fback,o,false,o.Radio,true);
            ReadEfi(p,fback,"N24F");
            j.Say(92,"W 与 F 通过配置检查。驱动准入、扫描、连接和唤醒需实机测试。");
        }else if(o.WantWifi)j.Say(82,"未识别 RTL8922AE，跳过 W。");
        {
            j.Say(93,"检查精简入口 S 和 M，省略附加 USB、声卡与网络驱动。");
            foreach(var key in new[]{"S","M","C","L","K","H"}){
                bool audio=key=="C"||key=="L",hid=key=="K"||key=="H";
                if((audio&&!o.UseSound)||(hid&&!o.Radio))continue;
                var profile=audio?o.AlternateAudio():hid?o.Hid():o.Minimal(key=="M");
                string directory=Path.Combine(prof,key+(audio?"-AltAudio":hid?"-Keyboard":"-Minimal"));
                j.Poll();
                boot.Create(directory,profile,key=="L"||key=="H",hid);
                ReadEfi(p,directory,"N24"+key);
            }
            foreach(char entry in DriverRules.NewModes){
                string key=entry.ToString();
                if((key=="D"&&!o.UseSound)||(key=="N"&&!(o.Radio&&o.Wireless))||(key=="J"&&!o.Radio)||(key=="Y"&&!o.Wireless)||
                    (DriverRules.IsAir("N24"+key)&&(!o.Wireless||(key=="U"&&!o.Radio))))continue;
                var directory=Path.Combine(prof,key+"-Driver");
                j.Poll();
                boot.Create(directory,o,key!="V"&&key!="I",key=="J"||key=="U"||(key=="Z"&&o.Radio),key=="N"||key=="Y"||DriverRules.IsAir("N24"+key),key);
                ReadEfi(p,directory,"N24"+key);
            }
            j.Say(96,"已核对独立回退配置和适用的备用设备入口。");
        }
        var sel=assets.Get("selector.efi");
        Util.Require(sel.Length>512&&sel[0]==77&&sel[1]==90,"UEFI 菜单缺失。");
        p.Add("EFI/BOOT/BOOTX64.EFI",sel);
        // Keep the firmware fallback path visible to UEFI, but exclude the selector from OC itself.
        p.Add("EFI/BOOT/.contentVisibility",Encoding.ASCII.GetBytes("Disabled"));
        if(o.Experimental)p.Add("EFI/BOOT/DEFAULT.B",Encoding.ASCII.GetBytes("N24-B\r\n"));
        var cfg=Pl.Parse(p.Files.Single(f=>f.Name=="EFI/OC/config.plist").Data);
        var alt=Pl.Parse(p.Files.Single(f=>f.Name=="EFI/N24B/config.plist").Data);
        Util.Require(cfg.At("PlatformInfo/Generic/SystemUUID").Value==alt.At("PlatformInfo/Generic/SystemUUID").Value,"启动配置间的平台身份不一致。");
        foreach(var entry in p.Files.Where(f=>f.Name.StartsWith("EFI/")&&f.Name.EndsWith("/config.plist"))){
            var profile=Pl.Parse(entry.Data);
            Util.Require(XNode.DeepEquals(cfg.At("PlatformInfo/Generic"),profile.At("PlatformInfo/Generic")),"配置间的平台身份不一致。");
        }
        string sums=String.Join("\n",p.Files.Where(f=>f.Name.StartsWith("EFI/")).OrderBy(f=>f.Name,StringComparer.Ordinal).Select(f=>f.Hash+"  "+f.Name))+"\n";
        p.Add("EFI.SHA256",Util.Utf8.GetBytes(sums));
        foreach(string k in assets.Keys.Where(n=>n.StartsWith("mac/")).OrderBy(n=>n,StringComparer.Ordinal)){
            var name=k.Substring(4);
            if((k=="mac/START.command"||k=="mac/GO"||k=="mac/N24/sata.sh"||k=="mac/N24/assemble.sh")&&o.Mode!=2)continue;
            p.Add(name,assets.Get(k));
        }
        p.Add("N24/Probe.sha",Encoding.ASCII.GetBytes(Util.Sha(assets.Get("mac/N24/N24Probe"))+"\n"));
        p.Add("N24/App.sha",Encoding.ASCII.GetBytes(Util.Sha(assets.Get("mac/N24/Windows.app/Contents/MacOS/ToWindows"))+"\n"));
        if(o.Mode==2){
            string optional=Path.Combine(Path.GetDirectoryName(p.Files.First(f=>f.Name=="N24FULL/InstallAssistant.pkg.0").Path),"Assistant.cpio");
            const string expect="2ba4b9e0b649bc2791c726006fd694753dfa5d528ba924df46d1671bb5595f40";
            Util.NoLink(optional);
            if(!File.Exists(optional)||new FileInfo(optional).Length!=58429952||Util.ShaFile(optional)!=expect){
                j.Say(93,"正在从已验证原包提取 24H350 安装器，用于恢复环境离线展开。");
                string helper=Path.Combine(dest,"Checks","Assistant.exe");
                optional=Path.Combine(dest,"Checks","Assistant.cpio");
                var blob=assets.Get("Assistant.exe");Util.Save(helper,blob);
                var pkg=p.Files.First(f=>f.Name=="N24FULL/InstallAssistant.pkg.0").Path;
                using(var lockHelper=Util.Read(helper)){
                    Util.Require(Util.ShaFile(helper)==Util.Sha(blob),"安装器解包工具被更改。");
                    Util.Exec(helper,Util.Q(Path.GetFullPath(pkg))+" "+Util.Q(Path.GetFullPath(optional)),180000);
                }
            }
            Util.NoLink(optional);
            Util.Require(new FileInfo(optional).Length==58429952&&Util.ShaFile(optional)==expect,"安装器展开副本与 24H350 不符。");
            p.Files.Add(new Item("N24FULL/Assistant.cpio",optional,0,58429952,expect));
            j.Say(94,"已核对 Apple 安装器归档，可在恢复环境本地展开。");
        }
        p.Add("N24-Readme.txt",Util.Utf8.GetBytes("双盘引导助手  •  "+Names[o.Mode]+"  "+Builds[o.Mode]+"\r\n"+
          "F12 选 870 EVO 的 UEFI 项（U 盘模式选 U 盘）。首次只接一台显示器，使用网线和有线键鼠。方向键选项，回车启动，Esc 回默认，空格暂停。支持鼠标的固件可用滚轮或右键选项、左键确认。\r\n\r\n"+
          DriverRules.Preview(o.Hw,o.UseNetwork,o.UseSound?o.Layout:0,o.UseSound?BoardFit.Alternate(o.Hw,o.Layout):0,o.Map,o.Radio,o.Wireless)+"\r\n\r\n"+
          "V / G 尝试 1080p 引导。P 试原有 CPU 监测。D 测 N24ALC，Z 组合入口含按需 CPU 功耗采样。在设备助手按 Z 查看，K 打开键鼠助手。\r\n"+
          (o.Radio?"J 不启用蓝牙扩展自身的空闲挂起请求，可能增加待机耗电。\r\n":"")+
          (o.Wireless?"系统无线试 F / W，独立无线试 I / O。进入桌面运行 POST 安装 N24Air，然后选网络。Q 关闭 802.11ax。\r\n":"")+
          "S 和 M 为精简模式，省略板载音频、网络和 USB 映射，M 切换 SetupVirtualMap 设置。\r\n"+
          "仅使用已核实的独立 1 TB 870 EVO SATA。保留 PM9A1 与所有 Windows 分区。请先读随附中文指南。\r\n"+
          (o.Mode==2?"完整包在 N24FULL 中。进入恢复环境后，在终端运行 bash /Volumes/NAVI24/GO，实际卷名以核对结果为准。只检查时运行 bash /Volumes/NAVI24/GO CHECK。\r\n":"")+
          "进入 macOS 后在终端运行 bash /Volumes/NAVI24/POST，可分别添加回切、无线助手、键鼠助手、体检、兼容播放和设备助手。\r\n"+
          "未经目标实机验证。仅在符合 Apple 软件许可的设备与授权范围内使用。\r\n"));
        foreach(var entry in p.Files.Where(f=>f.Data!=null)){
            var output=Path.Combine(dest,"Boot",entry.Name);
            Util.Save(output,entry.Data);
        }
        foreach(var k in assets.Keys.Where(k=>k.StartsWith("notices/")||k.StartsWith("docs/")||k=="dependencies.json"))
            Util.Save(Path.Combine(dest,k),assets.Get(k));
        j.Say(100,"完成引导文件、诊断工具与本地校验清单。");
    }
    public static Product Create(Options o,Job j) {
        Preflight(o);
        var prod=new Product{Folder=Util.Fresh(o.Destination,"Navi24"),Mode=o.Mode};
        prod.Log=j.LogPath=Path.Combine(prod.Folder,"制作日志.txt");
        try{
            j.Say(0,Names[o.Mode]+"  ·  "+Builds[o.Mode]+"  ·  默认 "+o.Profile+"。");
            j.Say(0,(o.Hw==null?"固定目标模板":"经核对的设备报告")+"。不写系统盘、EFI 分区或固件变量。");
            int a=o.Mode==0?1:o.Download?60:38;
            int b=o.Image?a+(o.Mode==0?51:5):98;
            var assets=new Assets();
            int cut=assets.Has("AMD.plist")?1:(o.Mode==0?18:15);
            if(cut>a){a=cut;b=Math.Max(b,a+10);}
            Drivers.Complete(assets,Path.Combine(o.Destination,"Components"),o,j.Range(1,cut),o.OfflineComponents);
            Sources(prod,o,j.Range(cut,a));
            MakeBoot(prod,o,assets,j.Range(a,b));
            if(o.Image) {
                var media=new FatImage(o.Mode,prod.Files);
                prod.ImageFile=Path.Combine(prod.Folder,MediaName(o.Mode));
                media.Write(prod.ImageFile,j.Range(b,99));
                Util.Text(Path.Combine(prod.Folder,"Media.tsv"),prod.BuildList());
            }
            j.Say(100,o.Image?"制作通过。可检查文件，或继续复制到已确认的空白 FAT32 U 盘。":"引导目录已生成。未制作镜像。");
            return prod;
        }catch(Exception e){
            try{File.AppendAllText(prod.Log,"未完成 · "+Util.SafeError(e)+"\r\n",Util.Utf8);}catch{}
            throw;
        }
    }
 }
}
