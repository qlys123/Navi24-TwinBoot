using System;
using System.IO;
using System.Text;
using System.Net;
using System.Linq;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Controls;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;
using Forms=System.Windows.Forms;
namespace TwinBoot {
 internal static class ReleaseInstaller {
    const string Repo="qlys123/Navi24-TwinBoot";
    const string Switch="进入macos.exe";
    const string Tool="TwinBoot.exe";
    public static readonly string[] Members={Tool,"Collect.exe",Switch,"docs/Guide.txt"};
    public static string[] Urls {
        get {return new[]{
           "https://github.com/"+Repo+"/releases/download/v"+Pin.Version+"/"+Pin.Name,
           "https://api.github.com/repos/"+Repo+"/releases/assets/"+Pin.Asset
        };}
    }
    public static string Location(string path,bool automatic){
        string s=path.Trim();
        Util.Require(System.Text.RegularExpressions.Regex.IsMatch(s,@"^[A-Za-z]:\\"),"选择非 Windows 系统盘的普通目录。");
        string root=Path.GetFullPath(s);
        if(root.Length==3)root=Path.Combine(root,"Navi24");
        root=root.TrimEnd('\\');Util.CheckDir(root);
        Util.Require(root.Length<=90 && !File.Exists(root) && !root.Contains("\t"),"请选择长度不超过 90 字的普通目录。");
        var drive=new DriveInfo(Path.GetPathRoot(root));
        Util.Require(!drive.Name.Equals(Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase),"请使用 Windows 系统盘以外的工作目录。");
        Util.Require(drive.IsReady && (drive.DriveType==DriveType.Fixed || drive.DriveType==DriveType.Removable),"请选择本地可用磁盘。");
        if(automatic)Util.Require(drive.DriveFormat.Equals("NTFS",StringComparison.OrdinalIgnoreCase)||drive.DriveFormat.Equals("exFAT",StringComparison.OrdinalIgnoreCase),"完整镜像需要 NTFS 或 exFAT 工作盘。");
        Util.Space(root,automatic?17L*1024*1024*1024:32L*1048576);
        return root;
    }
    public static Dictionary<string,byte[]> Unpack(string file) {
        Util.NoLink(file);
        using(var s=Util.Read(file)){
            Util.Require(s.Length==Pin.Bytes,"工具包大小不正确。");
            return UnpackBytes(Util.Bytes(s,(int)s.Length));
        }
    }
    internal static Dictionary<string,byte[]> UnpackBytes(byte[] bytes){
        Util.Require(bytes!=null&&bytes.LongLength==Pin.Bytes&&Util.Sha(bytes)==Pin.Digest,"工具包摘要与本启动器不符，已停止。");
        using(var s=new MemoryStream(bytes,false)){
            var result=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            using(var z=new ZipArchive(s,ZipArchiveMode.Read,true,Encoding.UTF8)){
                Util.Require(z.Entries.Count==Members.Length,"工具包文件数不符。");
                foreach(var entry in z.Entries){
                    Util.Require(Members.Contains(entry.FullName)&&entry.Length>0&&entry.Length<8388608&&!result.ContainsKey(entry.FullName),"工具包清单无效。");
                    using(var f=entry.Open()){
                        byte[] b=Util.Bytes(f,(int)entry.Length);
                        Util.Require(f.ReadByte()==-1,"工具包文件长度有误。");
                        if(entry.FullName.EndsWith(".exe"))Util.Require(b.Length>1024&&b[0]=='M'&&b[1]=='Z',"无法识别应用程序。");
                        result.Add(entry.FullName,b);
                    }
                }
            }
            return result;
        }
    }
    public static string Install(string root,Job job,bool start,bool automatic,SataPlan direct=null,Action<string> verified=null){
        if(direct!=null){
            Util.Require(!start&&!automatic&&verified!=null&&root==SataBind.StageFolder(direct),"直装工作目录不匹配。");
            job.Poll();SataBind.Reopen(direct.LayoutKey);
        }
        root=Location(root,automatic);
        Directory.CreateDirectory(root);Util.CheckDir(root);
        string offline=start?SourceSet.Offline(AppDomain.CurrentDomain.BaseDirectory):null;
        string source=Path.Combine(root,Pin.Name);
        if(!File.Exists(source)){
            string bin=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Pin.Name);
            if(File.Exists(bin))source=bin;
            else {
                Util.Require(offline==null,"离线资料旁缺少本版运行包。请保留启动器、运行包与 N24Offline，或另建目录单独运行联网版。");
                source=GitFetch.Download(Path.Combine(root,"Components"),"双盘引导助手 "+Pin.Version,Urls,Pin.Bytes,Pin.Digest,false,job.Range(0,84));
            }
        }
        job.Say(85,"验证发行版与文件清单…");
        var files=Unpack(source);
        string alias=Path.Combine(direct==null?root:direct.StageRoot,Switch);Util.NoLink(alias);
        bool exists=File.Exists(alias);
        Util.Require(!Directory.Exists(alias)&&(!exists||Same(alias,files[Switch])),"该目录已有其他版本的进入macos.exe，无法覆盖。请选新的工作目录。");
        job.Poll();
        string dir=Util.Fresh(root,"Tools-"+Pin.Version);
        foreach(string key in Members){
            job.Poll();string path=Path.Combine(dir,key);
            Util.CheckDir(Path.GetDirectoryName(path));Util.Save(path,files[key]);
            Util.Require(Same(path,files[key]),"工具文件回读异常。");
        }
        job.Say(95,"保存 Windows 端的单次启动工具…");
        if(!exists)Util.Save(alias,files[Switch]);
        Util.Require(Same(alias,files[Switch]),"单次启动程序校验失败。");
        if(verified!=null){
            string tool=Path.Combine(dir,Tool);
            using(var file=Util.Read(tool)){
                Util.Require(Same(tool,files[Tool]),"主程序已发生变化，停止启动。");job.Poll();
                verified(tool);
            }
        }
        if(start){
            string app=Path.Combine(dir,Tool);
            var si=new ProcessStartInfo{FileName=app,WorkingDirectory=dir,UseShellExecute=false};
            si.EnvironmentVariables.Remove("N24_START");
            si.EnvironmentVariables.Remove("N24_USB_SOURCES");
            if(offline!=null)si.EnvironmentVariables["N24_USB_SOURCES"]=offline;
            if(automatic){si.EnvironmentVariables["N24_START"]=Pin.Version;si.Arguments="--prepare "+Util.Q(root);}
            si.EnvironmentVariables["N24_WORK"]=root;
            using(var handle=Util.Read(app)){
                Util.Require(Same(app,files[Tool]),"主程序摘要已改变，停止启动。");
                job.Poll();using(Process.Start(si)){}
            }
        }
        job.Say(100,"工具已就绪。");
        return dir;
    }
    static bool Same(string path,byte[] b){
        Util.NoLink(path);
        return File.Exists(path)&&new FileInfo(path).Length==b.Length&&Util.ShaFile(path)==Util.Sha(b);
    }
 }
 internal sealed class Launcher {
    internal readonly Window Window;
    CancellationTokenSource cancel;
    bool directBusy;
    T Get<T>(string id) where T:FrameworkElement{return (T)Window.FindName(id);}
    TextBox Field{get{return Get<TextBox>("Path");}}
    TextBlock Status{get{return Get<TextBlock>("Status");}}
    Button Go{get{return Get<Button>("Go");}}
    bool Auto{get{return Get<CheckBox>("Auto").IsChecked==true;}}
    [STAThread] public static int Main(string[] args){
        try{
            var app=new Application();
            if(args.Length!=0){
                app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
                if(args.Length==2&&args[0]=="--inspect-boot")return LaunchSata.InspectBoot(args[1]);
                if(args.Length==2&&args[0]=="--sata-layout")return SataDialog.Layout(args[1]);
                if(args.Length==3&&args[0]=="--sata-finish")return LaunchSata.Finish(args[1],args[2]);
                return 1;
            }
            return app.Run(new Launcher().Window);
        }
        catch(Exception ex){MessageBox.Show(Util.SafeError(ex),"Navi 24",MessageBoxButton.OK,MessageBoxImage.Error);return 1;}
    }
    internal Launcher(){
        Window=(Window)XamlReader.Parse(Util.Utf8.GetString(Util.Resource("LauncherPage")));
        Window.MinHeight=Math.Min(Window.MinHeight,SystemParameters.WorkArea.Height);
        Window.Height=Math.Min(Window.Height,SystemParameters.WorkArea.Height);Window.Width=Math.Min(Window.Width,SystemParameters.WorkArea.Width);
        if(Directory.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"N24Offline")))
            Get<TextBlock>("Source").Text="已发现 N24Offline   ·   使用本地整包和驱动   ·   逐段校验";
        Get<Button>("Choose").Click+=delegate{
            using(var d=new Forms.FolderBrowserDialog{Description="选择非 Windows 系统盘的工作目录",ShowNewFolderButton=true}){
                if(Directory.Exists(Field.Text))d.SelectedPath=Field.Text;
                if(d.ShowDialog()==Forms.DialogResult.OK)Field.Text=d.SelectedPath.Length==3?Path.Combine(d.SelectedPath,"Navi24"):d.SelectedPath;
            }
        };
        Field.TextChanged+=delegate{Get<CheckBox>("Agree").IsChecked=false;Update();};
        Get<CheckBox>("Auto").Click+=delegate{Get<CheckBox>("Agree").IsChecked=false;Update();};
        Get<CheckBox>("Agree").Click+=delegate{Update();};
        Go.Click+=async delegate{await Install();};
        Get<Expander>("Alternative").Expanded+=delegate{
            Window.Dispatcher.InvokeAsync(delegate{Get<ScrollViewer>("Body").ScrollToEnd();},System.Windows.Threading.DispatcherPriority.Loaded);
        };
        Get<Button>("Direct").Click+=async delegate{await DirectInstall();};
        Get<Button>("Manage").Click+=delegate{new Bench(PageKind.Service).Open(Window);};
        Get<Button>("Portable").Click+=delegate{new Bench(PageKind.Portable).Open(Window);};
        Window.Closing+=(s,e)=>{if(directBusy){e.Cancel=true;return;}if(cancel!=null){e.Cancel=true;cancel.Cancel();Status.Text="正在暂停…";}};
        Update();
    }
    void Update(){
        bool busy=cancel!=null||directBusy;bool ready=false;
        Get<Button>("Direct").IsEnabled=Get<Button>("Manage").IsEnabled=Get<Button>("Portable").IsEnabled=!busy;
        Get<Expander>("Alternative").IsEnabled=!directBusy;
        if(directBusy){Go.IsEnabled=false;return;}
        Get<Button>("Choose").IsEnabled=Get<CheckBox>("Auto").IsEnabled=Get<CheckBox>("Agree").IsEnabled=Field.IsEnabled=!busy;
        var room=Get<TextBlock>("Room");
        room.Foreground=new SolidColorBrush(Color.FromRgb(67,102,124));
        if(Field.Text.Length<3)room.Text="建议预留 36 GiB，使用 NTFS 或 exFAT。";
        else try{
            var dir=ReleaseInstaller.Location(Field.Text,Auto);
            var d=new DriveInfo(Path.GetPathRoot(dir));
            room.Text="可用 "+Util.Size(d.AvailableFreeSpace)+"   /   "+d.DriveFormat+"   /   "+(Auto?"首次制作建议预留 36 GiB":"仅下载并启动工具");
            ready=true;
        }catch(Exception e){room.Text=Util.SafeError(e);room.Foreground=new SolidColorBrush(Color.FromRgb(158,70,15));}
        Go.IsEnabled=busy||(ready&&Get<CheckBox>("Agree").IsChecked==true);
        Go.Content=busy?"暂停下载":Auto?"下载并制作   →":"下载工具   →";
    }
    async Task DirectInstall(){
        if(directBusy||cancel!=null)return;
        bool done=false;
        try{
            directBusy=true;Update();
            Status.Text="正在只读检测本机。取消后可回到首页。";
            using(var source=new SourceSet())
            using(var single=new Mutex(false,@"Local\N24_11_SataSession")){
                bool got=false;
                try{
                    try{got=single.WaitOne(0);}catch(AbandonedMutexException){got=true;}
                    Util.Require(got,"另一窗口正在准备 SATA 安装盘。");
                    var pre=new Bench(PageKind.Check);
                    if(!pre.Before(Window,source)){
                        Status.Text="已返回。没有提交新的分区请求。";return;
                    }
                    var previous=pre.Inspection.Plan;
                    Status.Text="请核对管理员窗口里两块物理盘的信息。";
                    int rc=await Task.Run(()=>LaunchSata.Elevate("--sata-layout "+source.Key));
                    Status.Text="已返回。若已完成分区，可再次选择 SATA 继续准备。";
                    if(rc==0||rc==1)return;
                    bool rebar=source.Preference.Rebar;
                    int ch=rc;
                    Util.Require(ch>=65&&ch<=90,"未收到有效的安装分区确认。");
                    Status.Text="复核分区凭据与挂载关系…";
                    var plan=await Task.Run(()=>{
                        var p=SataBind.Current();Util.Require(p.Complete&&!p.Activated&&p.StageRoot[0]==ch,"分区信息有变化，停止。");
                        previous.SamePhysical(p);
                        if(!previous.Empty)previous.Unchanged(p);
                        return SataBind.Reopen(p.LayoutKey);
                    });
                    done=new SataDialog().Start(Window,plan,rebar,source);
                }finally{if(got)single.ReleaseMutex();}
            }
        }catch(Exception ex){
            Status.Text=Util.SafeError(ex);
            MessageBox.Show(Window,Status.Text,"SATA 直装",MessageBoxButton.OK,MessageBoxImage.Warning);
        }finally{directBusy=false;Update();}
        if(done)Window.Close();
    }
    async Task Install(){
        if(cancel!=null){cancel.Cancel();Go.IsEnabled=false;Status.Text="正在暂停…";return;}
        bool ok=false;
        try{
            bool auto=Auto;string dir=ReleaseInstaller.Location(Field.Text,auto);
            if(Get<CheckBox>("Agree").IsChecked!=true)return;
            cancel=new CancellationTokenSource();Update();
            var job=new Job{Token=cancel.Token,Progress=(p,s)=>Window.Dispatcher.InvokeAsync(()=>{Status.Text=s;Get<ProgressBar>("Progress").Value=p;})};
            await Task.Run(()=>ReleaseInstaller.Install(dir,job,true,auto));ok=true;
        }catch(Exception e){Status.Text=Util.SafeError(e);if(!(e is OperationCanceledException))MessageBox.Show(Window,Status.Text,"双盘引导助手",MessageBoxButton.OK,MessageBoxImage.Warning);}
        finally{if(cancel!=null)cancel.Dispose();cancel=null;Update();}
        if(ok)Window.Close();
    }
 }
}
