using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Linq;
using System.Collections.Generic;
using Forms=System.Windows.Forms;

namespace TwinBoot {
 internal static class Program {
    [STAThread] public static int Main(string[] args) {
        try {
            string start=Environment.GetEnvironmentVariable("N24_START");
            Environment.SetEnvironmentVariable("N24_START",null);
            if(args.Length>0&&(args[0]=="--sata"||args[0]=="--sata-probe"))return SataRuntime.Run(args,start);
            var app=new Application();
            var shell=new Wizard();
            if(!String.IsNullOrEmpty(start)&&args.Length==2&&args[0]=="--prepare" &&
                String.Equals(Path.GetFullPath(args[1]).TrimEnd('\\'),Directory.GetParent(Wizard.Base.TrimEnd('\\')).FullName,StringComparison.OrdinalIgnoreCase) &&
                start=="1.9.0") shell.Window.ContentRendered+=shell.Begin;
            return app.Run(shell.Window);
        } catch(Exception ex) {
            MessageBox.Show(Util.SafeError(ex),"双盘引导助手",MessageBoxButton.OK,MessageBoxImage.Error);
            return 1;
        }
    }
 }
 internal sealed class Wizard {
    public readonly Window Window;
    public static string Base {get{return AppDomain.CurrentDomain.BaseDirectory;}}
    readonly string[] titles={"核对目标硬件","准备系统文件","配置引导与驱动","制作与校验","安装与切换"};
    readonly string[] subtitles={
      "在另一台电脑上制作时，保留指定硬件配置。",
      "系统文件只从 Apple 官方渠道或你有权使用的本地副本获取。",
      "保留基础显示入口。新驱动单独加载，方便逐项排查。",
      "先在工作目录生成镜像，再单独确认是否复制到空白 U 盘。",
      "按阶段验证冷启动、桌面和加速。保留原始 Windows 引导。"};
    const string fixedText=
       "处理器      AMD Ryzen 5 5600XT     ·     6 核 12 线程\n"+
       "主　板      技嘉 B550M X AORUS ELITE WIFI7     ·     以丝印和设备 ID 为准\n"+
       "显　卡      RX 6500 XT 4 GB     ·     Navi 24     ·     独显直连\n"+
       "板　载      RTL8125 有线    /    RTL8922AE 无线与蓝牙候选    /    ALC1220";
    readonly int[] types={0,3,8,9,10,255};
    int page;
    Hardware hw;
    Product product;
    bool busy;
    CancellationTokenSource cancel;
    T Get<T>(string n) where T:FrameworkElement {var elt=Window.FindName(n) as T;if(elt==null)throw new InvalidDataException("界面控件缺失 "+n);return elt;}
    Button B(string n){return Get<Button>(n);}
    TextBox X(string n){return Get<TextBox>(n);}
    TextBlock L(string n){return Get<TextBlock>(n);}
    ComboBox C(string n){return Get<ComboBox>(n);}
    ToggleButton Tgl(string n){return Get<ToggleButton>(n);}
    bool On(string n){return Tgl(n).IsChecked==true;}
    void Show(string n,bool show){Get<FrameworkElement>(n).Visibility=show?Visibility.Visible:Visibility.Collapsed;}
    void Bind(string n,Action body){B(n).Click+=delegate{try{body();}catch(Exception e){Error(e);}};}
    void Error(Exception e){MessageBox.Show(Window,Util.SafeError(e),"双盘引导助手",MessageBoxButton.OK,MessageBoxImage.Warning);}
    static SolidColorBrush ColorOf(string code){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(code));}
    string offlineComponents;
    // Only data files are accepted. The compiled pins and signed Apple
    // manifests remain mandatory for these paths, including after startup.
    internal static string Sources(string dir){
        Util.Require(!String.IsNullOrEmpty(dir)&&dir.Length>=4&&dir[1]==':'&&dir[2]=='\\'
          &&String.Equals(dir,Path.GetFullPath(dir),StringComparison.OrdinalIgnoreCase)
          &&String.Equals(Path.GetFileName(dir),"N24Offline",StringComparison.OrdinalIgnoreCase),"离线资料路径无效。");
        var drive=new DriveInfo(Path.GetPathRoot(dir));
        Util.Require(drive.IsReady&&(drive.DriveType==DriveType.Fixed||drive.DriveType==DriveType.Removable),"请使用本地离线资料。");
        string components=Path.Combine(dir,"Components");
        Util.CheckDir(components);Util.CheckDir(Path.Combine(dir,"Apple-24H350"));
        Util.Require(Directory.Exists(components),"离线资料缺少 Components。需要联网时，可将启动器单独放到新目录。");
        return components;
    }
    public Wizard(){
        Window=(Window)XamlReader.Parse(Util.Utf8.GetString(Util.Resource("MainPage")));
        var rect=SystemParameters.WorkArea;
        Window.MinHeight=Math.Min(Window.MinHeight,rect.Height);Window.Height=Math.Min(Window.Height,rect.Height);
        Window.MinWidth=Math.Min(Window.MinWidth,rect.Width);Window.Width=Math.Min(Window.Width,rect.Width);
        Window.Closing+=(s,e)=>{if(busy){
            e.Cancel=true;
            if(cancel!=null&&MessageBox.Show(Window,"操作进行中。要暂停并保留已下载的内容吗？\n暂停复制后，请勿使用不完整的 U 盘。","确认暂停",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)cancel.Cancel();
        }};
        for(int i=0;i<5;i++){int n=i;Bind("Nav"+i,()=>Page(n));}
        Bind("Prev",()=>Page(page-1));Bind("Next",()=>Page(page==4?0:page+1));
        Bind("UseFixed",()=>Source(null,"跨机制作  /  固定目标"));
        Bind("UseLive",async ()=>await Measure(false));
        Bind("UseImport",()=>{var s=FilePick("选择本地硬件报告","TwinBoot 硬件报告|*.json");if(s!=null)Source(Hardware.Load(s),"已导入  /  本地报告");});
        Bind("OpenCollect",()=>Open("Collect.exe"));
        Bind("Folder",()=>DirPick("Destination","选择非系统盘工作目录"));
        Bind("PickRecovery",()=>DirPick("Recovery","选择含 BaseSystem.dmg 和 BaseSystem.chunklist 的目录"));
        Bind("PickPackage",()=>{string p=FilePick("选择 24H350 原版 InstallAssistant.pkg","Apple 完整安装包|*.pkg");if(p!=null)X("Package").Text=p;});
        Bind("ApplyPort",SavePort);Get<ListBox>("Ports").SelectionChanged+=delegate{ReadPort();};
        foreach(string n in new[]{"Online","Local","UseMap","Bt","Wifi","Lan","Audio","DefaultA","DefaultB","DebugGpu","Rebar","VirtualMap"}){
            Tgl(n).Click+=delegate{Changed();};
        }
        Tgl("Consent").Click+=delegate{State();};
        C("SourceMode").SelectionChanged+=delegate{Changed();};C("Layout").SelectionChanged+=delegate{Changed();};
        foreach(var n in new[]{"Destination","Recovery","Package"})X(n).TextChanged+=delegate{Changed();};
        Bind("Cancel",()=>{if(cancel!=null){cancel.Cancel();B("Cancel").IsEnabled=false;L("Status").Text="正在安全暂停…";}});
        Bind("Build",async ()=>await Build(false));
        Bind("UseReady",async ()=>await Build(true));
        Bind("OpenResult",()=>Open(product.Folder));
        Bind("Instructions",()=>Open(Path.Combine("docs","Guide.txt")));
        Bind("SeeSwitch",()=>Open(Base));
        Bind("FindUsb",async ()=>await Find());
        C("UsbList").SelectionChanged+=delegate{Choose();};
        X("Phrase").TextChanged+=delegate{State();};
        Bind("WriteUsb",async ()=>await Write());
        string preset=Base.TrimEnd('\\');
        string parent=Environment.GetEnvironmentVariable("N24_WORK");
        Environment.SetEnvironmentVariable("N24_WORK",null);
        if(!String.IsNullOrEmpty(parent)&&Directory.GetParent(preset)!=null&&String.Equals(Directory.GetParent(preset).FullName,parent,StringComparison.OrdinalIgnoreCase))preset=parent;
        if(!Path.GetPathRoot(preset).Equals(Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase))
            X("Destination").Text=preset;
        string pack=Environment.GetEnvironmentVariable("N24_USB_SOURCES");
        Environment.SetEnvironmentVariable("N24_USB_SOURCES",null);
        if(pack!=null)offlineComponents=Sources(pack);
        string local=Path.Combine(pack??Base,"Apple-24H350");
        if(pack!=null||(File.Exists(Path.Combine(local,Apple.FullFile))&&File.Exists(Path.Combine(local,Apple.DmgFile)))){
            if(pack!=null){Tgl("Online").IsEnabled=false;Tgl("Local").Content="离线整包和驱动，可重选同版本 Apple 原件";}
            X("Recovery").Text=local;X("Package").Text=Path.Combine(local,Apple.FullFile);Tgl("Local").IsChecked=true;
        }
        Show("UseReady",BuildInfo.Media.Length==64);
        Source(null,"跨机制作  /  固定目标");Page(0);
    }
    void Open(string path){
        string p=Path.GetFullPath(Path.Combine(Base,path));Util.NoLink(p);
        Util.Require(File.Exists(p)||Directory.Exists(p),"未找到对应的配套文件，请保留完整程序目录。");
        if(path=="Collect.exe"){
            using(var f=Util.Read(p)){
                Util.Require(Util.ShaFile(p)==BuildInfo.Collector,"采集程序版本不匹配，已停止。");
                using(Process.Start(new ProcessStartInfo(p){UseShellExecute=false,WorkingDirectory=Base})){}
            }
        }else using(Process.Start(new ProcessStartInfo(p){UseShellExecute=true})){}
    }
    string FilePick(string t,string f){
        var d=new Microsoft.Win32.OpenFileDialog{Filter=f,Title=t,CheckFileExists=true,Multiselect=false};
        return d.ShowDialog(Window)==true?d.FileName:null;
    }
    void DirPick(string field,string label){
        using(var d=new Forms.FolderBrowserDialog{Description=label,ShowNewFolderButton=true}){
            var initial=X(field).Text;if(Directory.Exists(initial))d.SelectedPath=initial;
            if(d.ShowDialog()==Forms.DialogResult.OK)X(field).Text=d.SelectedPath;
        }
    }
    internal void Page(int n){
        if(n<0||n>4||busy)return;
        page=n;L("PageTitle").Text=titles[n];L("Subtitle").Text=subtitles[n];
        for(int i=0;i<5;i++){
            Show("Page"+i,i==n);B("Nav"+i).Background=ColorOf(i==n?"#205675":"#122943");
            B("Nav"+i).Foreground=ColorOf(i==n?"#FFFFFF":"#C8DCEB");}
        B("Next").Content=n==4?"返回首页":n==2?"检查制作方案    →":"下一步    →";
        Get<ScrollViewer>("MainScroll").ScrollToTop();
        Plan();State();
    }
    void Source(Hardware value,string s) {
        hw=value;L("Origin").Text=s;
        var layouts=BoardFit.Layouts(hw);
        foreach(ComboBoxItem opt in C("Layout").Items){
            int id=int.Parse((string)opt.Content);opt.IsEnabled=layouts.Contains(id);
            if(id==layouts[0])opt.IsSelected=true;
        }
        foreach(string b in new[]{"UseFixed","UseLive","UseImport"}) B(b).Style=(Style)Window.FindResource(
          b==(value==null?"UseFixed":s.StartsWith("已导入")?"UseImport":"UseLive")?(object)"Go":typeof(Button));
        bool match=hw==null||(hw.GpuOK&&hw.BoardOK&&hw.CpuOK);
        L("HwState").Text=hw==null?"待实机核对":!match?"硬件未匹配":hw.Pair?"已检测到双盘候选":"需复核双盘";
        L("HwState").Foreground=ColorOf(hw!=null&&match&&hw.Pair?"#00756A":"#994F19");
        L("HwTitle").Text=hw==null?"指定主机":"主机与双盘";
        L("OriginNote").Text=hw==null?"不读取开发机配置。主板修订号、设备 ID 和 USB 映射需在目标机确认。":
            match?"根据已识别设备选择驱动。报告中的盘号只供查看，复制前会重新检测。":"请核实 Windows 显卡驱动、CPU 和主板型号。在其他电脑制作时，点击“固定目标”。";
        L("HwSummary").Text=hw==null?fixedText:hw.Summary();
        foreach(var x in new[]{new{Key="Lan",Ok=hw==null||hw.Lan},new{Key="Audio",Ok=hw==null||BoardFit.Codec(hw)!=""},
             new{Key="Bt",Ok=hw==null||(BoardFit.CanBt(hw))},new{Key="Wifi",Ok=hw==null||(hw.Exact&&hw.Wifi)}}){
            Tgl(x.Key).IsEnabled=x.Ok;Tgl(x.Key).IsChecked=x.Ok;
        }
        Tgl("Rebar").IsChecked=hw!=null&&hw.GpuOK&&hw.WideWindow;
        Tgl("UseMap").IsChecked=false;Tgl("UseMap").IsEnabled=hw!=null&&!hw.InputUnsafe&&hw.Ports.Count>0;
        FillPorts(0);Changed();
    }
    void FillPorts(int index){
        var box=Get<ListBox>("Ports");box.Items.Clear();
        if(hw==null)return;
        foreach(var item in hw.Ports)box.Items.Add((item.Selected?"✓  ":"—  ")+item.Location+"     "+(item.Input==0?item.Device:InputPorts.Label(item.Input)+" · 保留")+"     类型 "+item.Kind);
        if(box.Items.Count>0)box.SelectedIndex=index;
    }
    void ReadPort(){
        int i=Get<ListBox>("Ports").SelectedIndex;if(i<0||hw==null)return;
        var p=hw.Ports[i];Tgl("PortOn").IsChecked=p.Selected;Tgl("PortOn").IsEnabled=p.Input==0;C("PortKind").SelectedIndex=Array.IndexOf(types,p.Kind);
    }
    void SavePort(){
        int i=Get<ListBox>("Ports").SelectedIndex;Util.Require(i>=0&&hw!=null&&C("PortKind").SelectedIndex>=0,"先选一条端口记录。");
        var p=hw.Ports[i];Util.Require(p.Input==0||(On("PortOn")&&types[C("PortKind").SelectedIndex]!=255),"键鼠或接收器所在的 USB 根端口需要保留为外接。");
        p.Selected=On("PortOn");p.Kind=types[C("PortKind").SelectedIndex];
        FillPorts(i);Changed();
    }
    internal Options Read(){
        return new Options{Hw=hw,OfflineComponents=offlineComponents,Mode=2-C("SourceMode").SelectedIndex,Download=On("Online"),Destination=X("Destination").Text.Trim(),
           RecoveryFolder=X("Recovery").Text.Trim(),PackagePath=X("Package").Text.Trim(),Experimental=On("DefaultB"),
           Rebar=On("Rebar"),VirtualMap=On("VirtualMap"),DebugGpu=On("DebugGpu"),
           UseNetwork=On("Lan"),UseSound=On("Audio"),Layout=int.Parse((string)((ComboBoxItem)C("Layout").SelectedItem).Content),
           WantBluetooth=On("Bt"),WantWifi=On("Wifi"),Map=On("UseMap")};
    }
    void Plan(){
        try {
            var o=Read();bool full=o.Mode==2;bool sys=o.Mode>0;
            Show("ApplePanel",sys);Show("LocalPanel",!o.Download);Show("LocalPackage",full);Show("PortPanel",o.Map);
            C("Layout").IsEnabled=o.UseSound;
            L("ModeHint").Text=full?"完整包约 15.65 GB，另带 0.89 GB 恢复环境。将自动拆分到 FAT32 可容纳的大小。":
                sys?"只准备恢复环境。安装时必须联网，建议使用主板有线网。":"仅生成引导镜像、配置和诊断工具。没有系统安装内容。";
            L("NetworkNote").Text=full?"完整包可在恢复终端本地展开。首次验证、固件检查等仍可能要求联网。请仅在有权使用的设备和授权范围内操作。":
                sys?"断点检查使用固定摘要及 Apple 签名。官方旧版资源若下架，可改用相同版本的合法原件。":"";
            L("MapHint").Text=o.Map?"按实际插座类型逐个保存。每个控制器最多选 15 个逻辑端口，内部蓝牙选 255。":
                "用采集器逐个测试 USB 2 和 USB 3 插头。未选择实测映射时不注入虚构端口。";
            L("RadioHint").Text=(o.Radio?"T / R 蓝牙，J 试 N24BT。":"未启用蓝牙。")+(o.Wireless?o.Radio?"I 单测无线，U 联用单卡和蓝牙，Z 全组合。":"I / O 无线助手，Q 关 AX，Z 组合。":"未启用 Wi-Fi。")+(o.UseSound?"C / L 试备用布局 "+BoardFit.Alternate(hw,o.Layout)+"。":"");
            string where=o.Destination;
            L("Plan").Text=Maker.Names[o.Mode]+"   ·   "+Maker.Builds[o.Mode]+"   ·   默认 "+o.Profile+"\n"+
                (hw==null?"固定目标":hw.Pair?"已读取双盘信息":"实机双盘待复核")+"    /    A B S M"+(o.UseSound?" C L":"")+(o.Radio?" T R J":"")+(o.Wireless?" I O Q Z":"")+" 等"+
                (o.Map?"    /    实测 USB":"    /    默认 USB")+"\n"+(where.Length>0?where:"请先在第 2 步选择工作目录");
            L("Space").Foreground=ColorOf("#526A80");
            if(where.Length<3){L("Space").Text="请选择非 Windows 系统盘的普通子目录。完整模式建议预留 36 GiB。";return;}
            Util.CheckDir(where);
            var di=new DriveInfo(Path.GetPathRoot(Path.GetFullPath(where)));
            Util.Require(!di.Name.Equals(Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase),"请改选非 Windows 系统盘。");
            long size=Maker.Needed(o);long free=di.AvailableFreeSpace;
            L("Space").Text="预计新增约 "+Util.Size(size)+"    /    可用 "+Util.Size(free)+"    /    "+di.DriveFormat+
                    (free<size?"    空间不足":"    仅生成文件");
            if(free<size)L("Space").Foreground=ColorOf("#A64B19");
        }catch(Exception e){L("Space").Text=Util.SafeError(e);L("Space").Foreground=ColorOf("#A64B19");}
    }
    void Changed(){
        Tgl("Consent").IsChecked=false;Clear();Plan();State();
    }
    void Clear(){
        product=null;C("UsbList").ItemsSource=null;Choose();
        L("MediaTag").Text="先完成镜像核验";
    }
    UsbTarget Selected {get{return C("UsbList").SelectedItem as UsbTarget;}}
    void Choose(){
        var d=Selected;
        X("Phrase").Clear();Show("UsbAction",d!=null);
        L("UsbDetail").Text=d==null?"建议 32 GB。写入前会复核盘号、容量、卷和分区，再索取确认短语。":
            d.Display+"\n"+d.Device.Layout+"\n请核对实物，输入  "+d.Phrase+"  确认本次复制。";
        State();
    }
    void State(){
        B("Build").IsEnabled=B("UseReady").IsEnabled=!busy&&On("Consent");
        B("Prev").IsEnabled=page>0&&!busy;B("Next").IsEnabled=!busy;
        Get<StackPanel>("SideNav").IsEnabled=!busy;
        for(int k=0;k<=2;k++)Get<StackPanel>("Page"+k).IsEnabled=!busy;
        Tgl("Consent").IsEnabled=!busy;B("Cancel").IsEnabled=busy&&cancel!=null;
        B("OpenResult").IsEnabled=B("FindUsb").IsEnabled=!busy&&product!=null;
        C("UsbList").IsEnabled=X("Phrase").IsEnabled=!busy;
        B("WriteUsb").IsEnabled=!busy&&product!=null&&Selected!=null&&X("Phrase").Text==Selected.Phrase;
        L("Footer").Text=(page+1).ToString("00")+" / 05    ·    "+(busy?"任务进行中":product!=null?"已核验镜像   /   尚需实机验证":"Windows 引导保持原样");
    }
    public async void Begin(object sender,EventArgs e){
        Window.ContentRendered-=Begin;
        try {
            X("Destination").Text=Directory.GetParent(Base.TrimEnd('\\')).FullName;
            Tgl(offlineComponents==null?"Online":"Local").IsChecked=true;
            await Measure(true);
        }catch(Exception ex){Error(ex);}
    }
    async Task Measure(bool automatic){
        if(busy)return;
        bool good=false;
        try{
            busy=true;State();L("HwState").Text="正在读取 …";
            var value=await Task.Run(()=>Inventory.Scan());
            Source(value,"已检测  /  当前电脑");
            good=value.CpuOK&&value.BoardOK&&value.GpuOK;
        }catch(Exception e){L("HwState").Text="检测失败";Error(e);}
        finally{busy=false;State();}
        if(automatic&&good){Page(3);Tgl("Consent").IsChecked=true;await Build(false);}
        else if(automatic)L("OriginNote").Text="已下载工具。未确认唯一 6500 XT、5600XT 和主板。请核对硬件或选择“固定目标”跨机制作。";
    }
    int prev=-1;
    void Progress(int percent,string msg){
        L("Percent").Text=percent+"%";Get<ProgressBar>("Bar").Value=percent;L("Status").Text=msg;
        if(prev!=percent||percent==100||percent==0){
            var box=X("Log");
            if(box.Text.Length>8000)box.Text=box.Text.Substring(box.Text.Length-6000);
            box.AppendText(DateTime.Now.ToString("HH:mm:ss")+"    "+msg+Environment.NewLine);box.ScrollToEnd();
            prev=percent;
        }
    }
    async Task Run(Action<Job> work,Action finish){
        if(busy)return;
        try{
            busy=true;cancel=new CancellationTokenSource();State();prev=-1;
            Progress(0,"正在准备任务…");
            var job=new Job{Token=cancel.Token,Progress=(p,s)=>Window.Dispatcher.InvokeAsync(()=>Progress(p,s))};
            await Task.Run(()=>work(job));finish();
        }catch(Exception e){
            prev=-1;Progress((int)Get<ProgressBar>("Bar").Value,Util.SafeError(e));
            B("Build").Content="重试制作";
            if(!(e is OperationCanceledException))Error(e);
        }finally{
            if(cancel!=null)cancel.Dispose();
            busy=false;cancel=null;State();
        }
    }
    async Task Build(bool ready){
        if(busy||!On("Consent"))return;
        try{
            var o=Read();
            if(ready){
                if(MessageBox.Show(Window,"随附镜像固定为完整 24H350，默认 B，可选入口以镜像内菜单为准。使用这份成品时不会应用界面中的定制选项。继续核验吗？","核验随附镜像",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            }else Maker.Preflight(o);
            Clear();X("Log").Clear();Product built=null;
            await Run(job=>{
                if(ready){
                    built=Bundled.Open(Bundled.InitialFolder,BuildInfo.Media);
                    using(var src=Util.Read(built.ImageFile))built.CheckFiles(src,job);
                }else built=Maker.Create(o,job);
            },()=>{
                product=built;B("Build").Content="制作新镜像";
                Progress(100,"镜像已验证。插入空白 FAT32 U 盘，再点“扫描 U 盘”。");
                L("MediaTag").Text=Maker.Names[built.Mode]+"   /   "+Util.Size(built.VolumeBytes);
                X("Log").AppendText(built.Folder+Environment.NewLine);X("Log").ScrollToEnd();
                Get<ScrollViewer>("MainScroll").ScrollToEnd();
            });
        }catch(Exception ex){Error(ex);}
    }
    async Task Find(){
        if(busy||product==null)return;
        try{
            C("UsbList").ItemsSource=null;Choose();busy=true;State();L("UsbDetail").Text="正在核对可移动设备…";
            var list=await Task.Run(()=>UsbTarget.Find(product));C("UsbList").ItemsSource=list;
            L("UsbDetail").Text=list.Count==0?"未找到可用介质。需单分区、空白、足够大的 FAT32 可移动 U 盘。若看不到磁盘，请核对存储查询权限。":"请展开列表并选择设备。";
        }catch(Exception ex){Error(ex);L("UsbDetail").Text="无法确认 U 盘，请重新检测。";}
        finally{busy=false;State();}
    }
    async Task Write(){
        try{
            var device=Selected;string phrase=X("Phrase").Text;
            if(busy||device==null||phrase!=device.Phrase||product==null)return;
            if(MessageBox.Show(Window,device.Display+"\n"+device.Device.Layout+"\n\n只对这只空白 U 盘新增文件，完成后逐个回读。确认继续吗？","最后核对 U 盘",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            bool success=false;var current=product;
            await Run(job=>{device.Write(current,phrase,job);},()=>{success=true;Progress(100,"U 盘复制和回读完成。请安全弹出，转到第 5 步。");});
            C("UsbList").ItemsSource=null;Choose();
            L("UsbDetail").Text=success?"完成。使用 Windows 安全弹出功能。":"未完成。请勿用未完整验证的 U 盘启动。";
        }catch(Exception ex){Error(ex);}
    }
 }
}
