using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
namespace TwinBoot {
 // Non-interactive child of the verified launcher. It accepts no target path or
 // disk number. Its only write locations are derived from the two mounted areas.
 internal static class SataRuntime {
    public static int Run(string[] args,string start) {
        if(start!="1.7.0")return 10;
        using(var output=new StreamWriter(Console.OpenStandardOutput(),Util.Utf8){AutoFlush=true})
        using(var cancel=new CancellationTokenSource()){
            Action<string> send=line=>{lock(output)output.WriteLine(line);};
            Action<int,string> progress=(value,message)=>send("P\t"+value+"\t"+Util.Clean(message,220));
            try{
                if(args.Length==1&&args[0]=="--sata-probe"){
                    var kit=new Assets();progress(0,"组件通信正常");
                    var pipe=new Thread(delegate(){
                        try{Console.OpenStandardInput().ReadByte();}catch{}
                    }){IsBackground=true};
                    pipe.Start();
                    Util.Require(!pipe.Join(180),"标准输入没有保持连接。");
                    send("R\t"+Util.Sha(kit.Get("selector.efi")));return 0;
                }
                Util.Require(args.Length==3&&args[0]=="--sata"&&Regex.IsMatch(args[1],@"\A[a-f0-9]{64}\z")&&(args[2]=="0"||args[2]=="1"),"无效的直装请求。");
                SataBind.Preflight();
                var p=SataBind.Reopen(args[1]);
                string root=SataBind.StageFolder(p);
                var app=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                Util.Require(app.Parent!=null && String.Equals(app.Parent.FullName,root,StringComparison.OrdinalIgnoreCase)&&
                    app.Name.StartsWith("Tools-1.7.0-",StringComparison.Ordinal)&&String.Equals(Environment.GetEnvironmentVariable("N24_WORK"),root,StringComparison.OrdinalIgnoreCase),
                    "直装只能从本次新建的安装区启动。");
                var watch=new SataWatch(p);
                var hw=Inventory.Scan();p.Unchanged(SataPlan.Read(hw.Disks));
                var opts=Environment.GetEnvironmentVariable("N24_BOARD");
                Environment.SetEnvironmentVariable("N24_BOARD",null);
                var ports=RootPorts.TryCapture(hw);var fit=BoardFit.Decode(opts,hw,ports);
                var saved=BoardFit.Load(root,hw,ports);
                Util.Require(!saved.Locked||saved.Stamp==opts,"已有的硬件设置与本次选择不同。请保留文件并返回体检。");
                var o=SataFiles.OptionsFor(hw,ports,fit);Util.Require(o.Rebar==(args[2]=="1"),"显存窗口选项发生变化。");
                var j=new Job{Token=cancel.Token,Progress=progress,Guard=watch.Poll};
                // Stop on explicit cancel or loss of parent. No commands are evaluated.
                var listener=new Thread(delegate(){
                    try{Console.OpenStandardInput().ReadByte();}catch{}
                    try{cancel.Cancel();}catch{}
                }){IsBackground=true};
                listener.Start();
                string sibling=Environment.GetEnvironmentVariable("N24_LOCAL");
                string digest=SataFiles.Prepare(p.StageRoot,p.LoaderRoot,o,j,watch.Check,null,sibling);
                watch.Check();j.Poll();send("R\t"+digest);return 0;
            }catch(Exception ex){
                try{send("E\t"+Util.Clean(Util.SafeError(ex),260));}catch{}
                return cancel.IsCancellationRequested?2:1;
            }
        }
    }
 }
}
