using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace TwinBoot {
 internal sealed class Assessment {
    public readonly List<string> Lines=new List<string>();
    public readonly List<string> Issues=new List<string>();
    public SataPlan Plan;
    public Hardware Hardware;
    internal PortSurvey Survey;
    internal BoardFit Fit;
    public bool CanPrepare{get{return Issues.Count==0&&Plan!=null&&!Plan.Activated;}}
    internal void Test(bool ok,string name,string pass,string error) {
        Lines.Add((ok?"通过    ":"阻止    ")+name+"     "+(ok?pass:error));
        if(!ok)Issues.Add(name+" · "+error);
    }
    internal static string Bind(SataPlan p, Hardware h){
        return Util.Sha(Util.Utf8.GetBytes(p.LayoutKey+"\n"+p.Target.Style+"\n"+p.Target.Model+"\n"+p.Windows.DiskId+"\n"+
          h.Cpu+"\n"+h.Board+"\n"+h.Brand+"\n"+h.Cards[0].Id+"\n"+h.Cards[0].VRamMiB+"\n"+h.Lan+h.Audio+h.Wifi+h.Bt+"\n"+h.BuiltInPath+"\n"+h.Revision+"\n"+String.Join("\n",h.Controllers.OrderBy(x=>x,StringComparer.Ordinal))+"\n"+String.Join("\n",h.Devices.Where(x=>x.StartsWith("HDA ")||x.StartsWith("PCI 10EC:")||x.StartsWith("USB ")&&TwinBoot.Hardware.IsRadio(x.Substring(4))).OrderBy(x=>x,StringComparer.Ordinal))));
    }
    internal static Assessment Inspect(Hardware h,string firmware,PortSurvey ports=null){
        h.Validate();
        var a=new Assessment{Hardware=h,Survey=ports??new PortSurvey()};
        a.Fit=BoardFit.Auto(h,a.Survey);
        a.Test(firmware==null,"固件","UEFI，满足当前 EFI 要求",firmware);
        a.Test(h.CpuOK,"处理器","Ryzen 5 5600XT，6 核 12 线程","需要 Ryzen 5 5600XT 六核十二线程，请核对实际型号。");
        a.Test(h.Exact,"主板","技嘉 B550M X AORUS ELITE WIFI7","请核对主板丝印、修订号和 BIOS 里的完整型号。");
        a.Test(h.GpuOK&&h.Cards[0].VRamMiB>=3900&&h.Cards[0].VRamMiB<=4352,"独显","单张 RX 6500 XT 4 GB，硬件加速待测","需要单卡 RX 6500 XT 4 GB，请核对显卡或安装 Windows 显卡驱动。");
        try{
            SataPlan p;
            if(h.Disks.Any(d=>SataPlan.Model(d)&&d.Parts.Any(t=>t.GptType==SataPlan.Apfs)))p=SataPlan.Installed(h.Disks);
            else p=SataPlan.Read(h.Disks);
            a.Plan=p;
            a.Test(p.Empty||p.Complete,"双盘",p.Empty?"Windows 和 EFI 同在 PM9A1，目标为独立 870 EVO 空盘。":
               p.Activated?"检测到独立 EFI，请打开启动管理核对实际资料。":"识别到未完成的专用布局，按本机凭据继续。",
               "分区未完整创建。请保留数据，不要重新初始化。");
        }catch(Exception e){a.Test(false,"双盘","",Util.SafeError(e));}
        a.Lines.Add((h.Lan?"匹配    ":"待核    ")+"网线     "+(h.Lan?(h.BuiltInPath.Length>0?"技嘉 RTL8125，已核对本机 PCI 位置":"RTL8125，优先使用有线联网"):"未看到 8125，请准备兼容的有线网络。"));
        a.Lines.Add((h.Wifi?"试验    ":"待核    ")+"无线     "+(h.Wifi?"RTL8922，O 选网，Q 关 AX，F / W 试系统菜单":h.WifiAmbiguous?"无线候选不唯一，先移除额外模块。":"未匹配到 8922 系列，不强制注入。"));
        a.Lines.Add((a.Fit.Bt?"试验    ":"待核    ")+"蓝牙     "+(a.Fit.Bt?"R / T 常规，H / K 键鼠，J / U / Z 试 N24BT":h.BluetoothAmbiguous?"USB 候选不唯一，先拔下外接蓝牙。":"未确认板载套件，检查内部 USB 端口。"));
        a.Lines.Add((a.Fit.AudioId>0?"匹配    ":"待核    ")+"音频     "+(a.Fit.AudioId>0?"10EC:"+BoardFit.Codec(h)+"，C / L 备用布局，D / Z 试 N24ALC":"未确定唯一声卡，跳过 AppleALC。"));
        a.Lines.Add((a.Survey.Ready?"已读    ":"待核    ")+"USB      "+a.Survey.Summary());
        a.Lines.Add("观察    键鼠     "+InputPorts.Status(h));
        int monitors=h.Hdmi+h.Dp+h.OtherDisplay;
        if(monitors>0)a.Lines.Add("观察    屏幕     HDMI "+h.Hdmi+"    DP "+h.Dp+"    其他 "+h.OtherDisplay+
            (monitors>1?"。首次启动建议只接一块显示器。":"。按 Windows 报告标注，转接器可能改变结果。"));
        if(h.FastBootSetting==1)a.Lines.Add("提醒    电源     Windows 快速启动设置为开，切换请用重启。蓝牙消失时先完整关机。");
        a.Lines.Add("观察    ReBAR    "+BarHint(h));
        a.Lines.Add("待测    显示     B 为实验驱动。黑屏按 A，仍卡住试 S。视频优先软件解码。");
        return a;
    }
    internal static string BarHint(Hardware h){
        return h.ApertureMiB==0?"未取得显存窗口。固件确实启用时，在下方主板选项勾选。":
          h.ApertureMiB+" MiB 显存窗口。"+(h.WideWindow?"已建议适配大窗口，可按固件实际状态取消。":"无法据此断定固件状态。");
    }
    internal static Assessment Current(){
        string fw=null;try{SataBind.Preflight();}catch(Exception e){fw=Util.SafeError(e);}
        var host=Inventory.Scan();Inventory.DisplayHints(host);var a=Inspect(host,fw,RootPorts.TryCapture(host));
        if(a.Plan!=null&&!a.Plan.Activated&&(a.Plan.Empty||a.Plan.Complete)){
            try{
                StorageContract.Preflight(a.Plan);
                a.Lines.Add("通过    存储接口   Windows 提供本次布局所需的方法与参数。");
            }catch(InvalidDataException ex){a.Test(false,"存储接口","",Util.SafeError(ex));}
            catch(Exception){a.Lines.Add("待核    存储接口   当前权限无法确认参数，管理员窗口会在磁盘操作前核对。");}
        }
        if(a.Plan!=null&&!a.Plan.Empty&&a.Plan.Complete){
            try{
                if(a.Plan.Activated)SataReview.ActiveStamp(a.Plan);else {
                    a.Plan.Unchanged(SataBind.Reopen(a.Plan.LayoutKey));
                    a.Fit=BoardFit.Load(SataBind.StageFolder(a.Plan),host,a.Survey);
                    if(a.Fit.Locked)a.Lines.Add("沿用    原设置   "+BoardFit.Summary(a.Fit,host));
                }
                a.Lines.Add("通过    凭据     设备、分区布局与本地标记相符。完整文件需另行核验。");
            }catch(Exception e){a.Test(false,"凭据","",Util.SafeError(e));}
        }
        return a;
    }
    internal string Redacted(){
        string status=Plan==null?"未匹配":Plan.Empty?(Plan.Target.Style==0?"RAW 空盘":"GPT 空盘"):
            Plan.Complete?(Plan.Activated?"已建独立 EFI":"已分区未标记 EFI"):"部分布局";
        var text=new StringBuilder();
        text.AppendLine("NAVI 24  "+Pin.Version+"   只读体检").AppendLine("布局    "+status);
        foreach(var line in Lines)text.AppendLine(line);
        text.AppendLine().AppendLine("不含原始硬件报告、序列号、机器身份、网络名称或 Windows 用户目录。");
        text.AppendLine("体检只验证准备条件，未在本机验证安装、Metal、网络或切换。");
        return text.ToString();
    }
 }
 internal sealed class Support {
    internal const string Preference="N24MODE.TXT", Available="N24MENU.TXT";
    internal static readonly string[] Values={"AB","ABRT","ABWF","ABRTWF","ABSM","ABSMCL","ABWFSM","ABWFSMCL","ABRTSMKH","ABRTSMCLKH","ABRTWFSMKH","ABRTWFSMCLKH",
            "ABSMVGEP","ABSMCLVGEDP","ABWFSMVGEPY","ABWFSMCLVGEDPY","ABRTSMKHVGEPJ","ABRTSMCLKHVGEDPJ","ABRTWFSMKHVGEPNJY","ABRTWFSMCLKHVGEDPNJY",
            "ABSMVGEPX","ABSMCLVGEDPX","ABRTSMKHVGEPJX","ABRTSMCLKHVGEDPJX","ABWFSMVGEPYIOQXZ","ABWFSMCLVGEDPYIOQXZ","ABRTWFSMKHVGEPNJYIOQUXZ","ABRTWFSMCLKHVGEDPNJYIOQUXZ"};
    internal static readonly string[] PackHashes={"e8cfac870fd1c429d2cb7f2ac7523931e92c301e034c417f23d49aca7e5538d7","f65cacc59449881778595d8276f18a208704c4797f3d841cff5de30b3fc86bd8","3b07145987a6f84da582f6780c34878a4970652c967a2fada8c188815cf8967e","6160981a7670d48bb5c3e55e04985a236c55a80461cba3c9de34f9a3eea5f48c"};
    internal const string Cpio="2ba4b9e0b649bc2791c726006fd694753dfa5d528ba924df46d1671bb5595f40";
    internal SataPlan Plan;
    internal string Volume,Ready,Modes,Mode;
    public static string ReadAllowed(string root){
        var f=Path.Combine(root,Available);Util.NoLink(f);
        Util.Require(File.Exists(f)&&new FileInfo(f).Length<=27,"没有找到当前介质的可用入口记录。");
        string val=Encoding.ASCII.GetString(File.ReadAllBytes(f));
        Util.Require(Values.Any(v=>v+"\n"==val),"菜单配置异常。请保留原有文件，使用 F12。");
        return val.Substring(0,val.Length-1);
    }
    internal static string ReadMode(string root,string choices){
        var p=Path.Combine(root,Preference);Util.NoLink(p);
        Util.Require(!Directory.Exists(p),"默认入口文件位置有误。");
        if(!File.Exists(p))return "";
        using(var f=Util.Read(p))return Parse(f,choices);
    }
    static string Parse(Stream file,string allowed){
        Util.Require(file.Length==10,"已有首选项异常，拒绝覆盖。");
        file.Position=0;string s=Encoding.ASCII.GetString(Util.Bytes(file,10));
        Util.Require(s.StartsWith("N24MODE=",StringComparison.Ordinal)&&s[9]=='\n'&&allowed.IndexOf(s[8])>=0,"原首选项不属于本盘已安装的模式。");
        return s.Substring(8,1);
    }
    internal static Support Open(){
        var p=SataPlan.Installed(Inventory.Storage());
        var root=p.StageRoot;var stamp=SataReview.ActiveStamp(p);
        var info=new Support{Plan=p,Volume=SataBind.Volume(root),Ready=stamp,Modes=ReadAllowed(root)};
        Util.Require(info.Volume!=SataBind.Volume(Path.GetPathRoot(Environment.SystemDirectory)),"不能使用 Windows 卷。");
        info.Mode=ReadMode(root,info.Modes);
        return info;
    }
    void Check(bool checkMode){
        var n=Open();Plan.Unchanged(n.Plan);
        Util.Require(Plan.StageRoot==n.Plan.StageRoot&&Volume==n.Volume&&Ready==n.Ready&&Modes==n.Modes&&
          (!checkMode||Mode==n.Mode),"硬盘、挂载点、凭据或首选项已变化。请重新检测。");
    }
    public void Save(string choice){
        Util.Require(!SataBind.Elevated,"请直接双击启动器，以普通用户身份使用启动管理。");
        var hw=Inventory.Scan(false);SataPlan.CheckHardware(hw);
        Check(true);
        Commit(Plan.StageRoot,Modes,Mode,choice,()=>Check(true));
        Check(false);
        Util.Require(ReadMode(Plan.StageRoot,Modes)==choice,"启动首选项回读不符，请重新打开管理页。");
        Mode=choice;
    }
    // Only the one-byte preference is mutable. Never open the hidden EFI, the
    // macOS slice or a physical path. Files with invalid prior content are refused.
    internal static void Commit(string root,string modes,string before,string choice,Action check){
        Util.CheckDir(root);Util.Require(Values.Contains(modes)&&choice!=null&&choice.Length==1&&modes.Contains(choice),"所选模式不属于此盘。");
        string p=Path.Combine(root,Preference);Util.NoLink(p);
        check();Util.Require(modes==ReadAllowed(root)&&before==ReadMode(root,modes),"设置已更改，请重新检测。");
        if(choice==before)return;
        var next=Encoding.ASCII.GetBytes("N24MODE="+choice+"\n");
        if(before==""){
            var temp=Path.Combine(root,"N24-pref-"+Util.Id().Substring(0,12)+".tmp");
            Util.Save(temp,next);Util.Require(ReadTemp(temp,choice,modes),"首选项写入校验失败。");
            check();Util.Require(ReadAllowed(root)==modes&&!File.Exists(p)&&!Directory.Exists(p),"偏好发生变化，已停止。");
            File.Move(temp,p);
        }else{
            check();Util.NoLink(p);
            using(var f=new FileStream(p,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                Util.RequirePrivate(f);
                Util.Require(Parse(f,modes)==before,"本机首选项已改变。");
                f.Position=8;f.WriteByte(next[8]);f.Flush(true);
                Util.Require(Parse(f,modes)==choice,"回读设置不符。");
            }
        }
        Util.Require(ReadMode(root,modes)==choice,"新的默认入口未保存。");
    }
    static bool ReadTemp(string path,string expected,string modes){using(var f=Util.Read(path))return Parse(f,modes)==expected;}
    static string FileHash(string path,long length,Job j){
        Util.CheckDir(Path.GetDirectoryName(path));Util.NoLink(path);
        Util.Require(File.Exists(path),"找不到 "+Path.GetFileName(path)+"。");
        using(var f=Util.Read(path))using(var h=SHA256.Create()){
            Util.Require(f.Length==length,"长度不符 · "+Path.GetFileName(path));
            var b=new byte[1048576];int n;
            while((n=f.Read(b,0,b.Length))>0){j.Poll();h.TransformBlock(b,0,n,b,0);j.Tick((int)(f.Position*100/length),"只读核验  "+Path.GetFileName(path)+"   "+Util.Size(f.Position)+" / "+Util.Size(length));}
            h.TransformFinalBlock(new byte[0],0,0);return Util.Hex(h.Hash);
        }
    }
    static bool Scripts(string root,string name){
        var index=Util.Utf8.GetString(Util.Resource(name)).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
        Util.Require(index.Length>=14,"内置脚本清单有误。");
        foreach(var line in index){
            var rel=line.Substring(66);
            Util.Require(!rel.Contains("..")&&!rel.Contains(":")&&!Path.IsPathRooted(rel),"脚本清单路径有误。");
            var path=Path.Combine(root,rel.Replace('/','\\'));Util.NoLink(path);Util.CheckDir(Path.GetDirectoryName(path));
            if(!File.Exists(path)||new FileInfo(path).Length>1048576||Util.ShaFile(path)!=line.Substring(0,64))return false;
        }
        foreach(var f in new[]{new[]{"Probe.sha","N24/N24Probe"},new[]{"App.sha","N24/Windows.app/Contents/MacOS/ToWindows"}}){
            string want=index.Single(x=>x.Substring(66)==f[1]).Substring(0,64)+"\n";
            string file=Path.Combine(root,"N24",f[0]);Util.NoLink(file);
            if(!File.Exists(file)||new FileInfo(file).Length!=65||File.ReadAllText(file,Util.Utf8)!=want)return false;
        }
        return true;
    }
    internal static void CheckSwitcher(string root,bool old){CheckSwitcher(root,old?11:19);}
    internal static void CheckSwitcher(string root,int version){
        string path=Path.Combine(root,"进入macos.exe");Util.CheckDir(root);Util.NoLink(path);
        Util.Require(version==11||version==12||version==13||version==14||version==15||version==16||version==17||version==18||version==19,"未知安装版本。");
        string hash=version==18?"cb889deef633d62d74c28b209d5c1f9b973413439a1019ce03eb77c89472e754":version==17?"8421aa3b93e18976bf3afacf0cb881877935260d0cdd224588faa9fe699ecc32":version==16?"d92e0b1d04bf1dd289eed1601b8ed6e784d76506f090352d5faaf7ab310e7e95":version==15?"d005b043f8733141cc905fa4d3bd216a7742d36e171947092de6c57df41ab74d":version==14?"001b62231b39f4f60e3bd6fe69c6a77c83d653d7810ff0d3462273cec099e5a6":version==13?"aeae5d8565c9336f612707132cd436165aba8cf66cc1f2c96055c097d7871ac9":version==12?"23b76e8210d8d752c4c605c2af6cb3ab6106029dc6adcb0cdeb3623b7899a696":version==11?"71653cf210470cc034b13fa4948df9566c164667d59bcbf82433ddebef496c7e":Pin.SwitchDigest;
        Util.Require(File.Exists(path)&&new FileInfo(path).Length<=1048576&&Util.ShaFile(path)==hash,
           "进入macos.exe 缺失或与该版安装脚本不匹配。请勿运行可疑副本，使用 F12。");
    }
    internal static void ConfirmCurrent(string root,string expectedMenu){
        Util.Require(Scripts(root,"Stage19")&&expectedMenu.Contains("VGE")&&expectedMenu.Contains("X")&&expectedMenu.Contains("Z")==expectedMenu.Contains("W")&&expectedMenu.Contains("IOQ")==expectedMenu.Contains("W"),"安装脚本或桌面工具发生变化。不会标记 EFI。请用本版复核。");
        Util.Require(ReadAllowed(root)==expectedMenu,"启动菜单与引导目录不一致。");
        ReadMode(root,expectedMenu);CheckSwitcher(root,false);
    }
    internal static int VerifyTools(string root,string installed){
        int version=Scripts(root,"Stage19")?19:Scripts(root,"Stage18")?18:Scripts(root,"Stage17")?17:Scripts(root,"Stage16")?16:Scripts(root,"Stage15")?15:Scripts(root,"Stage14")?14:Scripts(root,"Stage13")?13:Scripts(root,"Stage12")?12:Scripts(root,"Stage11")?11:0;
        Util.Require(version!=0,"本盘安装脚本或诊断工具与 1.9 / 1.8 / 1.7 / 1.6 / 1.5 / 1.4 / 1.3 / 1.2 / 1.1 固定版本不符。请勿运行，保留现场。");
        Util.Require(installed.Contains("SM")== (version>=13)&&installed.Contains("VGE")== (version>=16)&&
            installed.Contains("X")== (version>=17)&&installed.Contains("IOQ")== (version>=17&&installed.Contains("W"))&&
            installed.Contains("Z")== (version>=17&&installed.Contains("W")),"该盘菜单和安装脚本版本不一致。");
        CheckSwitcher(root,version);
        return version;
    }
    internal string ToolsKey(){
        Check(true);
        int version=VerifyTools(Plan.StageRoot,Modes);
        Check(true);
        return Util.Sha(Util.Utf8.GetBytes(Plan.LayoutKey+"\n"+Volume+"\n"+Ready+"\n"+Modes+"\n"+Mode+"\n"+version));
    }
    internal static void ReadBack(string root,Job j){
        j.Poll();string installed=ReadAllowed(root);ReadMode(root,installed);
        VerifyTools(root,installed);
        j.Say(1,"正在核验恢复环境、原版安装器和四份完整分段。");
        string rec=Path.Combine(root,"com.apple.recovery.boot"),pkg=Path.Combine(root,"N24FULL");
        Util.Require(FileHash(Path.Combine(rec,Apple.ListFile),3352,j.Range(1,2))==Apple.RecoveryDigest,"恢复签名清单损坏。");
        Util.Require(FileHash(Path.Combine(rec,Apple.DmgFile),Apple.RecoveryBytes,j.Range(2,7))==Apple.DmgSha,"恢复镜像损坏。");
        Util.Require(FileHash(Path.Combine(pkg,"Assistant.cpio"),58429952,j.Range(7,8))==Cpio,"安装应用归档损坏。");
        for(int i=0;i<4;i++){
            string piece=Apple.FullFile+"."+i;
            Util.Require(FileHash(Path.Combine(pkg,piece),i==3?3653327810L:4000000000L,j.Range(8+23*i,31+23*i))==PackHashes[i],"分段校验错误 · "+piece+"。请保留文件并核对介质。");
        }
        j.Say(100,"NAVI24 安装资料核验通过。没有挂载隐藏 EFI 或检查已安装系统。");
    }
    public void Verify(Job j){
        Check(false);
        j.Guard=()=>Util.Require(Volume==SataBind.Volume(Plan.StageRoot),"分区已重新挂载，停止检查。");
        ReadBack(Plan.StageRoot,j);Check(false);
    }
 }
}
