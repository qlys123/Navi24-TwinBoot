using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using Forms=System.Windows.Forms;
namespace TwinBoot {
 internal static class LaunchSata {
    internal const int Activated=79;
    public static int Elevate(string args){
        try{
            string exe=Forms.Application.ExecutablePath;
            using(var hold=Util.Read(exe))
            using(var child=Process.Start(new ProcessStartInfo{
                FileName=exe,WorkingDirectory=Environment.SystemDirectory,UseShellExecute=true,
                Verb="runas",Arguments=args
            })){
                Util.Require(child!=null,"没有启动管理员确认窗口。");
                child.WaitForExit();return child.ExitCode;
            }
        }catch(Win32Exception ex){
            if(ex.NativeErrorCode==1223)return 0;
            throw;
        }
    }
    static bool IsHash(string x){return Regex.IsMatch(x??"",@"\A[a-f0-9]{64}\z");}
    static DriverPlan ReadBoard(SataPlan p,Hardware hw){
        SataPlan.CheckHardware(hw);
        var survey=RootPorts.TryCapture(hw);
        var selected=BoardFit.Load(SataBind.StageFolder(p),hw,survey);
        Util.Require(selected.Locked,"未发现本版设置，保留原有布局。请用最初的启动器继续。");
        return selected.Bind(hw,survey);
    }
    internal const int CheckedBoot=83;
    internal static int InspectBoot(string key){
        Util.Require(SataBind.Elevated&&IsHash(key),"需要管理员读取固件启动记录。");
        try{
            SataBind.Preflight();
            var selected=Support.Open();
            Util.Require(selected.ToolsKey()==key,"盘符、分区或切换工具已变化，请重新打开启动管理。");
            BootRead.FirmwareAccess();
            string message=BootRead.Preview(()=>{
                var pair=BootRead.Read();
                Util.Require(pair.Sata.Key==selected.Plan.Target.Key&&pair.Windows.Key==selected.Plan.Windows.Key&&
                    pair.Sata.Number==selected.Plan.Target.Number&&pair.Windows.Number==selected.Plan.Windows.Number,
                    "固件与选中的两块盘不一致。");
                return pair;
            });
            Util.Require(key==selected.ToolsKey(),"检查期间安装资料发生变化，未确认切换条件。");
            MessageBox.Show(message,"切换条件  ·  只读检查",MessageBoxButton.OK,MessageBoxImage.Information);
            return CheckedBoot;
        }catch(Exception ex){
            MessageBox.Show(Util.SafeError(ex)+"\n\n未写入固件或请求重启。请用 F12 检查两块盘的 UEFI 入口。",
                "暂未确认切换条件",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 1;
        }
    }
    public static int Finish(string layout,string digest){
        Util.Require(IsHash(layout)&&IsHash(digest),"引导参数不正确。");
        SataBind.RequireAdmin();SataBind.Preflight();
        var hw=Inventory.Scan();SataPlan.CheckHardware(hw);
        var p=SataBind.Reopen(layout);p.Unchanged(SataPlan.Read(hw.Disks));
        StorageContract.Preflight(p);
        string selector=Util.Sha(Util.Resource("Selector"));
        Action review=()=>{
            SataReview.Ready(p.StageRoot,digest);
            string expectedMenu=SataReview.Menu(File.Exists(Path.Combine(p.LoaderRoot,"EFI","N24R","OpenCore.efi")),
                File.Exists(Path.Combine(p.LoaderRoot,"EFI","N24W","OpenCore.efi")),
                File.Exists(Path.Combine(p.LoaderRoot,"EFI","N24C","OpenCore.efi")));
            Support.ConfirmCurrent(p.StageRoot,expectedMenu);
            SataReview.Review(p.LoaderRoot,digest,selector,Util.Resource("Pins"),ReadBoard(p,hw));
        };
        review();
        if(MessageBox.Show(p.Description()+"\n\n仅把这块 SATA 盘上已核验的 512 MiB 引导区改为 EFI 类型。\n保留 PM9A1、Windows BCD 和固件默认启动顺序。不会重启。\n\n确认完成引导？",
             "最后一步  ·  870 EVO",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return 0;
        new SataStorage().Activate(p,review);return Activated;
    }
    // The verified worker only receives a layout fingerprint, never an arbitrary
    // path. Standard input is a cancellation line. Output is strictly data.
    static string RunWorker(string app,SataPlan plan,bool rebar,Job job,SourceSet source){
        string folder=Path.GetDirectoryName(app);
        var si=new ProcessStartInfo{FileName=app,WorkingDirectory=folder,UseShellExecute=false,
            CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardInput=true,StandardOutputEncoding=Util.Utf8};
        si.EnvironmentVariables["N24_START"]=Pin.Version;
        si.EnvironmentVariables.Remove("N24_WORK");
        si.EnvironmentVariables.Remove("N24_BOARD");
        si.EnvironmentVariables.Remove("N24_LOCAL");
        if(plan!=null){
            si.EnvironmentVariables["N24_WORK"]=SataBind.StageFolder(plan);
            Util.Require(source!=null,"缺少本次来源确认。");source.ConfirmLocation();
            Util.Require(!String.IsNullOrEmpty(source.Settings)&&source.Settings.Length<128,"缺少已核对的主板选项。");
            si.EnvironmentVariables["N24_BOARD"]=source.Settings;
            if(source.Local!=null)si.EnvironmentVariables["N24_LOCAL"]=source.Local;
            si.Arguments="--sata "+plan.LayoutKey+(rebar?" 1":" 0");
        }else si.Arguments="--sata-probe";
        string result=null,error=null;
        job.Poll();
        using(var child=Process.Start(si)){
            using(job.Token.Register(delegate{try{child.StandardInput.Close();}catch{}})){
                try{
                    string line;
                    while((line=child.StandardOutput.ReadLine())!=null){
                        Util.Require(line.Length<600&&error==null&&result==null,"准备程序的状态格式不符。");
                        string[] f=line.Split('\t');int p;
                        if(f.Length==3&&f[0]=="P"&&int.TryParse(f[1],out p)&&p>=0&&p<=100){
                            if(!job.Token.IsCancellationRequested)job.Tick(p,Util.Clean(f[2],240));
                        }else if(f.Length==2&&f[0]=="R"&&IsHash(f[1]))result=f[1];
                        else if(f.Length==2&&f[0]=="E")error=Util.Clean(f[1],260);
                        else throw new InvalidDataException("准备程序返回了无法识别的信息。");
                    }
                }finally{
                    try{child.StandardInput.Close();}catch{}
                    child.WaitForExit();
                }
                job.Poll();
                Util.Require(child.ExitCode==0&&error==null&&IsHash(result),error??"安装资料准备中断。再次选择 SATA 可复核并继续。");
                return result;
            }
        }
    }
    internal static string RunChild(string app,SataPlan plan,bool rebar,Job job){
        Util.Require(plan==null,"缺少本次来源确认。");
        return RunWorker(app,null,rebar,job,null);
    }
    internal static string Prepare(SataPlan p,bool rebar,Job job,SourceSet data){
        SataBind.Preflight();var watch=new SataWatch(p);job.Guard=watch.Poll;
        string digest=null;
        Util.Require(data!=null,"请从安装前体检重新开始。");data.ConfirmLocation();
        if(data.Runtime!=null){
            job.Say(0,"复用分区前已校验的组件…");
            data.Seed(SataBind.StageFolder(p),job.Range(0,3),watch.Check);
        }
        ReleaseInstaller.Install(SataBind.StageFolder(p),job.Range(3,6),false,false,p,app=>{
            watch.Check();job.Say(6,"工具已验证。开始准备完整安装文件…");
            digest=RunWorker(app,p,rebar,job.Range(6,97),data);
        });
        watch.Check();SataReview.Ready(p.StageRoot,digest);
        var verifiedHw=Inventory.Scan(false);
        SataReview.Review(p.LoaderRoot,digest,Util.Sha(Util.Resource("Selector")),Util.Resource("Pins"),ReadBoard(p,verifiedHw));
        watch.Check();job.Say(98,"文件已通过核验。下一步只标记这块盘的独立 EFI。");return digest;
    }
    public static void Seal(SataPlan p,string digest){
        p.Unchanged(SataBind.Reopen(p.LayoutKey));
        Util.Require(IsHash(digest),"没有有效的引导清单。");
        SataReview.Ready(p.StageRoot,digest);
        int rc=Elevate("--sata-finish "+p.LayoutKey+" "+digest);
        var n=SataBind.Current();p.SamePhysical(n);
        Util.Require(n.Activated&&n.Complete&&n.Receipt()==p.Receipt()&&SataReview.ActiveStamp(n)==digest&&rc==Activated,
            "EFI 尚未确认。已保存全部下载，请再次选择 SATA 继续。");
    }
 }
}
