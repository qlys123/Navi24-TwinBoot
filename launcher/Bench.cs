using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using Forms=System.Windows.Forms;

namespace TwinBoot {
 internal enum PageKind {Check,Service,Portable}
 internal sealed class Bench {
    internal readonly Window Window;
    readonly PageKind kind;
    internal Assessment Inspection;
    internal Support SupportInfo;
    SourceSet keep;
    bool busy,accepted,homeLocal;
    string destination,chosen;
    CancellationTokenSource stop;
    int run;
    T Get<T>(string name) where T:FrameworkElement {return (T)Window.FindName(name);}
    Button Primary{get{return Get<Button>("Primary");}}
    Button Secondary{get{return Get<Button>("Secondary");}}
    Button Back{get{return Get<Button>("Back");}}
    TextBox Folder{get{return Get<TextBox>("Folder");}}
    CheckBox Agree{get{return Get<CheckBox>("Consent");}}
    ProgressBar Bar{get{return Get<ProgressBar>("Bar");}}
    ComboBox Modes{get{return Get<ComboBox>("Modes");}}
    StackPanel Rows{get{return Get<StackPanel>("Rows");}}
    void Text(string key,string value){Get<TextBlock>(key).Text=value;}
    void Show(string key,bool on){Get<FrameworkElement>(key).Visibility=on?Visibility.Visible:Visibility.Collapsed;}
    static SolidColorBrush Ink(string hex){return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);}
    void Head(string heading,string detail,bool warn=false){
        Text("Heading",heading);Text("Hint",detail);
        Get<Border>("Banner").Background=Ink(warn?"#FFF0DD":"#E1F3EE");
        Get<TextBlock>("Heading").Foreground=Ink(warn?"#92491B":"#0B6058");
    }
    void Row(string label,string text,string tone){
        var panel=new Grid{Margin=new Thickness(0,2,0,2)};
        panel.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(84)});
        panel.ColumnDefinitions.Add(new ColumnDefinition());
        var tag=new TextBlock{Text=label,Foreground=Ink(tone),FontWeight=FontWeights.SemiBold,FontSize=13};
        var value=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Foreground=Ink("#2C495E"),FontSize=13.5,LineHeight=20};
        Grid.SetColumn(value,1);panel.Children.Add(tag);panel.Children.Add(value);Rows.Children.Add(panel);
    }
    void Status(string s){Text("Status",s);}
    internal Bench(PageKind page){
        kind=page;
        Window=(Window)XamlReader.Parse(Util.Utf8.GetString(Util.Resource("BenchPage")));
        var rect=SystemParameters.WorkArea;
        Window.MinHeight=Math.Min(Window.MinHeight,rect.Height);Window.Height=Math.Min(Window.Height,rect.Height);
        Window.MinWidth=Math.Min(Window.MinWidth,rect.Width);Window.Width=Math.Min(Window.Width,rect.Width);
        Window.Closing+=(a,b)=>{if(busy){b.Cancel=true;Pause();}};
        Back.Click+=delegate{if(busy)Pause();else Window.Close();};
        Primary.Click+=async delegate{await Act(true);};
        Secondary.Click+=async delegate{await Act(false);};
        Agree.Click+=delegate{Update();};
        homeLocal=Directory.Exists(Path.Combine(SourceSet.Home,SourceSet.LocalName));
        if(page==PageKind.Portable){
            Text("Title","完整离线包");Text("Lead","任意兼容的 Windows 电脑都能准备。无需选择或初始化系统目标盘。");
            Text("Section","保存到独立的本地工作盘");
            Head(homeLocal?"已发现本地资料，可核验或再复制一份":"下载一次，带到目标机使用",
                 "macOS Sequoia 15.8.5 完整包、15.6.1 恢复环境、16 组驱动及本版启动器。");
            Row("容量","首次约 16.6 GB。使用 NTFS 或 exFAT，建议至少 17 GiB 可用。","#13696A");
            Row("续传","中断后再次选择同一目录。保留断点并重新核对完整包。","#13696A");
            Row("带走","完成后把整个 "+Portable.Label+" 文件夹复制到目标机。","#13696A");
            Show("ExportPanel",true);
            Text("Notice","Apple 标准许可限 Apple 品牌电脑。请只在具备授权时使用，勿公开上传本地系统和驱动包。安装器仍可能联网。");
            Primary.Content=homeLocal?"复制离线包":"下载离线包";
            Secondary.Content=homeLocal?"核验现有包":"仅检查来源";
            Status(homeLocal?"可直接核验启动器旁的 N24Offline。":"仅检查来源会下载少量样本、程序和驱动，约 65 MB。");
            Get<Button>("Pick").Click+=delegate{
                using(var picker=new Forms.FolderBrowserDialog{Description="选择独立工作盘上的文件夹。将自动新建 "+Portable.Label,ShowNewFolderButton=true}){
                    if(Directory.Exists(Folder.Text))picker.SelectedPath=Folder.Text;
                    if(picker.ShowDialog()==Forms.DialogResult.OK)Folder.Text=picker.SelectedPath;
                }
            };
            Folder.TextChanged+=delegate{Agree.IsChecked=false;ChooseFolder();Update();};
        }else if(page==PageKind.Check){
            foreach(string id in new[]{"Ports","Wifi","Bt","Lan","Memory","Debug","Bar"})Option(id).Click+=delegate{Adjust();};
            AudioList.SelectionChanged+=delegate{Adjust();};
            Text("Title","安装前体检");Text("Lead","先读取本机设备与固件状态。只有核对来源后才进入管理员选盘窗口。");
            Text("Section","本机检查结果");
            Head("正在读取本机设备","不写入分区表，不改 Windows 引导，也不上传硬件信息。");
            Text("Notice","请备份数据和 BitLocker 恢复密钥。Apple 标准许可限 Apple 品牌电脑。证实硬件匹配仍不能保证实机成功。");
            Primary.Content="正在检测";Secondary.Content="复制体检摘要";
            Show("Consent",false);
        }else{
            Text("Title","启动管理与资料复核");Text("Lead","只操作已识别的 NAVI24 安装资料区。保留原有 EFI 和 Windows 默认启动项。");
            Text("Section","独立 SATA 与菜单");
            Head("正在核对专用布局","仅接受同盘凭据匹配、有独立 EFI 的本项目介质。");
            Text("Notice","保存首选项只影响本项目的第一层菜单。固件若直接指向某份 OpenCore 配置，请使用 F12 选择 SATA 的常规 UEFI 入口。");
            Primary.Content="保存默认入口";Secondary.Content="核验安装资料";
            Get<Button>("LocateSwitch").Click+=async delegate{await SwitchTools(false);};
            Get<Button>("ReadBoot").Click+=async delegate{await SwitchTools(true);};
            Show("Consent",false);
            Modes.SelectionChanged+=delegate{chosen=Modes.SelectedItem==null?null:Modes.SelectedItem.ToString().Substring(0,1);Update();};
        }
        Update();
    }
    public bool Before(Window owner,SourceSet source){
        keep=source;Open(owner);return accepted;
    }
    public void Open(Window owner){
        Window.Owner=owner;
        if(kind!=PageKind.Portable)Window.Loaded+=async delegate{await Scan();};
        Window.ShowDialog();
    }
    bool filling;
    ComboBox AudioList {get{return Get<ComboBox>("BoardAudio");}}
    CheckBox Option(string id){return Get<CheckBox>("Board"+id);}
    internal BoardFit Settings(){
        var a=Inspection;
        if(a.Fit.Locked)return a.Fit;
        var item=(ComboBoxItem)AudioList.SelectedItem;
        Util.Require(item!=null,"请选择本机声卡布局。");
        return new BoardFit{AudioId=(int)item.Tag,Bt=Option("Bt").IsChecked==true,Wifi=Option("Wifi").IsChecked==true,
            InternalLan=Option("Lan").IsChecked==true,Map=Option("Ports").IsChecked==true,Rebar=Option("Bar").IsChecked==true,Debug=Option("Debug").IsChecked==true,VirtualMap=Option("Memory").IsChecked==true};
    }
    void ReportDrivers(BoardFit fit,Hardware hw){
        string preview=DriverRules.Preview(hw,hw.Lan,fit.AudioId,fit.AudioId>0?BoardFit.Alternate(hw,fit.AudioId):0,fit.Map,fit.Bt,fit.Wifi);
        Text("DriverPreview",preview);
    }
    void Adjust(){
        if(filling||busy||Inspection==null||!Inspection.CanPrepare)return;
        Agree.IsChecked=false;Update();
        var fit=Settings();Text("BoardLine",BoardFit.Summary(fit,Inspection.Hardware));
        ReportDrivers(fit,Inspection.Hardware);
    }
    void Populate(Assessment a){
        Show("BoardPanel",a.CanPrepare);if(!a.CanPrepare)return;
        filling=true;
        try{
            var h=a.Hardware;var fit=a.Fit;var view=a.Survey;
            AudioList.Items.Clear();
            foreach(int id in BoardFit.Layouts(h)){
                var option=new ComboBoxItem{Content=BoardFit.Meaning(h,id),Tag=id};
                AudioList.Items.Add(option);if(fit.AudioId==id)AudioList.SelectedItem=option;
            }
            AudioList.IsEnabled=AudioList.Items.Count>1;
            Option("Ports").IsChecked=fit.Map;Option("Ports").IsEnabled=BoardFit.CanMap(h,view);
            Option("Lan").IsChecked=fit.InternalLan;Option("Lan").IsEnabled=h.BuiltInPath.Length>0;
            Text("BoardLanHint",h.BuiltInPath.Length>0?"仅在常用入口标记本机的板载网络接口。A、C、S、M、V 保留原状。":
                "未确认独立的技嘉 PCI 位置。保留原始网卡属性，不影响已匹配的驱动。");
            Option("Wifi").IsChecked=fit.Wifi;Option("Wifi").IsEnabled=h.Exact&&h.Wifi;
            Option("Bt").IsChecked=fit.Bt;Option("Bt").IsEnabled=BoardFit.CanBt(h)&&view.Conflict==0;
            Option("Debug").IsChecked=fit.Debug;Option("Memory").IsChecked=fit.VirtualMap;Option("Bar").IsChecked=fit.Rebar;
            Text("BoardPortHint",!BoardFit.CanMap(h,view)?
                view.InputConflict?"键鼠所在根端口待核对，保留原枚举。建议接主板 USB 后重查。":
                "缺少完整端口资料或板载蓝牙位置，保留原枚举。也可在备用镜像模式逐个采集。":
                view.Radio!=view.Confirmed?"固件把蓝牙候选标成外接。仅在确认它来自主板后手动勾选。":
                view.CPorts+" 个 Type-C 逻辑端口，"+view.Mirrors+" 个端口提供配对信息。每个控制器最多 15 个。");
            Text("BoardLine",(fit.Locked?"沿用原设置    ":"")+BoardFit.Summary(fit,h));
            ReportDrivers(fit,h);
            Get<StackPanel>("BoardControls").IsEnabled=!fit.Locked;
            Get<Expander>("BoardOpen").IsExpanded=false;
        }finally{filling=false;}
    }
    async Task SwitchTools(bool read){
        if(busy||kind!=PageKind.Service||SupportInfo==null)return;
        var item=SupportInfo;
        if(read&&MessageBox.Show(Window,"将用管理员权限只读核对现有 UEFI 记录和双盘对应关系。\n不会设置 BootNext、改启动顺序或重启。继续吗？",
            "检查切换条件",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        Start(false);Status("正在复核设备、安装脚本和切换工具…");
        try{
            string key=await Task.Run(()=>item.ToolsKey());
            if(read){
                Status("请查看管理员确认窗口，读取启动记录…");
                int result=await Task.Run(()=>LaunchSata.Elevate("--inspect-boot "+key));
                Status(result==LaunchSata.CheckedBoot?"只读检查通过，仍须实测。未安排重启。":result==0?"已取消只读检查。":"未确认切换条件，请保留 F12 入口。");
            }else{
                string file=Path.Combine(item.Plan.StageRoot,"进入macos.exe");
                var explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                using(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo{FileName=explorer,
                    Arguments="/select,"+Util.Q(file),UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory})){}
                Status("已请求在文件资源管理器中选中 "+file+"。没有执行切换。");
            }
        }catch(Exception ex){
            Head("暂未确认切换工具",Util.SafeError(ex),true);Get<ScrollViewer>("Body").ScrollToHome();
            Status("未执行切换，保留原启动设置。");
        }finally{End();}
    }
    void Update(){
        Get<Button>("LocateSwitch").IsEnabled=Get<Button>("ReadBoot").IsEnabled=!busy&&SupportInfo!=null;
        Get<Border>("BoardPanel").IsEnabled=!busy;
        bool consent=Agree.IsChecked==true;
        Agree.IsEnabled=Modes.IsEnabled=Get<Button>("Pick").IsEnabled=Folder.IsEnabled=!busy;
        Back.Content=busy?"停止":"返回";
        Back.IsEnabled=!busy||stop!=null&&!stop.IsCancellationRequested;
        if(busy){Primary.IsEnabled=Secondary.IsEnabled=false;return;}
        if(kind==PageKind.Portable){Primary.IsEnabled=destination!=null&&consent;Secondary.IsEnabled=consent;return;}
        if(kind==PageKind.Check){
            Primary.IsEnabled=Inspection==null||!Inspection.CanPrepare||consent;
            Secondary.IsEnabled=Inspection!=null;return;
        }
        Primary.IsEnabled=SupportInfo==null||chosen!=null&&chosen!=SupportInfo.Mode;
        Secondary.IsEnabled=SupportInfo!=null;
    }
    void ChooseFolder(){
        destination=null;
        if(Folder.Text.Trim().Length<3){Text("Space","请选择非系统的 NTFS 或 exFAT 工作盘。");return;}
        try{
            destination=Portable.Choose(Folder.Text);
            var disk=new DriveInfo(Path.GetPathRoot(destination));
            Text("Space",disk.DriveFormat+"   /   可用 "+Util.Size(disk.AvailableFreeSpace)+"   /   "+destination);
        }catch(Exception ex){Text("Space",Util.SafeError(ex));}
    }
    void Pause(){
        if(stop!=null){stop.Cancel();Back.IsEnabled=false;Status("正在停止，保留已验证的数据…");}
    }
    void Start(bool canCancel){
        run++;busy=true;Bar.IsIndeterminate=!canCancel;Bar.Value=0;
        if(canCancel)stop=new CancellationTokenSource();
        Update();
    }
    void End(){
        run++;busy=false;Bar.IsIndeterminate=false;
        if(stop!=null)stop.Dispose();stop=null;Update();
    }
    Job Track(){
        int id=run;
        return new Job{Token=stop.Token,Progress=(p,m)=>Window.Dispatcher.InvokeAsync(delegate{
            if(run==id&&stop!=null&&!stop.IsCancellationRequested){Bar.Value=Math.Max(p,Bar.Value);Status((int)Bar.Value+"%   "+m);}
        })};
    }
    internal void Describe(Assessment a){
        Inspection=a;Rows.Children.Clear();
        foreach(string l in a.Lines){
            int p=l.IndexOf(' ');string label=l.Substring(0,p);
            Row(label,l.Substring(p).Trim(),label=="通过"||label=="匹配"?"#006B63":label=="阻止"?"#AC3019":"#855013");
        }
        bool active=a.Plan!=null&&a.Plan.Activated&&a.Issues.Count==0;
        if(a.CanPrepare){
            var p=a.Plan;
            Head(p.Empty?"硬件与空盘条件符合":"已识别本机的未完成制作",
              p.Windows.Title+"  ·  Windows 保护盘\n"+p.Target.Title+"  ·  "+(p.Empty?"空盘候选":"核对后继续，不重新分区"));
            Primary.Content=p.Empty?"核验来源并选盘   →":"继续准备   →";
            Text("ConsentText",!p.Empty?"已确认备份与授权，允许继续之前的安装准备。":homeLocal?"已确认备份与授权，同意先只读核对现有完整包。":"已确认备份与授权，允许先联网核对组件及 Apple 样本。");
            Status(!p.Empty?"断点恢复仍会核对介质和文件。":homeLocal?"分区前将读完约 16.6 GB 的离线资料。":"来源预检通常约 65 MB，后续完整下载约 16.6 GB。");
        }else if(active){
            Head("已准备过这块 SATA","无需再次分区。可改默认入口或只读复核安装资料。");
            Primary.Content="打开启动管理";Status("未改动任何文件。");
        }else{
            Head("有 "+a.Issues.Count+" 项准备条件未满足","本次不分区。请先核对下方标记为“阻止”的项目。",true);
            Primary.Content="重新检测";Status("若在另一台电脑上准备，请回首页选择“制作或检查离线包”。");
        }
        Populate(a);Show("Consent",a.CanPrepare);Agree.IsChecked=false;Update();
    }
    internal void Describe(Support item){
        SupportInfo=item;Rows.Children.Clear();
        var p=item.Plan;
        string now=item.Mode==""?"B（出厂默认）":item.Mode;
        Head("当前默认入口   "+now,p.Target.Title+"   /   NAVI24 ("+p.Setup.Letter+":)");
        Row("保护盘",p.Windows.Title,"#17676B");
        Row("系统区",p.SystemArea.GptType==SataPlan.Apfs?"检测到 APFS，未读取其中的用户资料。":"系统区尚未转换成 APFS。","#17676B");
        Row("校验范围","切换程序、恢复镜像、脚本、诊断工具及完整安装包四段。不会挂载隐藏 EFI。","#17676B");
        Modes.Items.Clear();
        var all=new[]{"A   基础显示，禁用加速","B   RX 6500 XT 实验驱动","R   实验显卡 + 蓝牙","T   基础显示 + 蓝牙","W   实验显卡 + 无线","F   基础显示 + 无线",
            "S   精简显示，无附加网卡和声卡","M   精简显示，备用 UEFI 映射","C   基础显示，备用声卡布局","L   实验显卡，备用声卡布局",
            "K   基础显示，低功耗蓝牙键鼠","H   实验显卡，低功耗蓝牙键鼠",
            "V   基础显示，1080p，已启用的有线改用 N24Ether","G   实验显卡，1080p 启动","E   实验显卡，原包与旧有线",
            "D   实验显卡，声卡延迟 500 ms","P   实验显卡，CPU 仅监测","N   实验显卡，仅无线不加蓝牙",
            "J   实验显卡，蓝牙不请求空闲挂起","Y   实验显卡，保守无线协商",
            "I   基础显示 + N24Air 无线助手","O   实验显卡 + N24Air 无线助手",
            "Q   实验显卡 + N24Air 关闭 802.11ax","U   实验显卡 + N24Air 与 N24BT",
            "X   N24Radeon 单独测试","Z   组合测试，显卡、无线和匹配的蓝牙及有线"};
        foreach(string label in all)if(item.Modes.Contains(label.Substring(0,1)))Modes.Items.Add(label);
        Modes.SelectedIndex=item.Modes.IndexOf(now[0]);Show("ModesPanel",true);
        Primary.Content="保存默认入口";Status("切换默认入口不会立即重启电脑。");Update();
    }
    async Task Scan(){
        if(busy)return;
        Start(false);Inspection=null;SupportInfo=null;Rows.Children.Clear();
        Show("BoardPanel",false);Status("只读检测中…");Show("ModesPanel",false);Show("Consent",false);
        try{
            if(kind==PageKind.Check)Describe(await Task.Run(()=>Assessment.Current()));
            else Describe(await Task.Run(()=>Support.Open()));
        }catch(Exception e){
            Head("暂时无法继续",Util.SafeError(e),true);Primary.Content="重新检测";
            Status(kind==PageKind.Service?"仅适用于本工具已完成并可核对的 870 EVO，请勿手动格式化。":"未做任何分区操作。");
        }finally{End();}
    }
    async Task Act(bool primary){
        if(busy)return;
        try{
            if(kind==PageKind.Check){
                if(!primary){
                    if(Inspection!=null){Clipboard.SetText(Inspection.Redacted());Status("体检摘要已复制。未上传。");}
                    return;
                }
                if(Inspection==null||!Inspection.CanPrepare){
                    if(Inspection!=null&&Inspection.Issues.Count==0&&Inspection.Plan!=null&&Inspection.Plan.Activated)
                        new Bench(PageKind.Service).Open(Window);
                    else await Scan();
                    return;
                }
                if(Agree.IsChecked!=true||keep==null)return;
                var old=Inspection;var fit=Settings();string settings=fit.Encode(old.Hardware,old.Survey);
                Start(true);var job=Track();
                Status("核对本次安装来源…");
                await Task.Run(()=>{
                    keep.Preference=fit;
                    if(old.Plan.Empty)keep.Check(SourceSet.Home,old.Hardware,job,homeLocal);
                    else keep.Local=SourceSet.Chosen(SourceSet.Home,homeLocal);
                    keep.ConfirmLocation();
                    job.Poll();var now=Assessment.Current();
                    Util.Require(now.CanPrepare,"当前设备已改变，请重新检测。");
                    old.Plan.Unchanged(now.Plan);string key=Assessment.Bind(old.Plan,old.Hardware);
                    Util.Require(key==Assessment.Bind(now.Plan,now.Hardware),"体检后的硬件发生变化。");
                    BoardFit.Decode(settings,now.Hardware,now.Survey);
                    Util.Require(old.Fit.Locked==now.Fit.Locked&&(!now.Fit.Locked||settings==now.Fit.Stamp),"原安装选项发生了变化。");
                    job.Poll();keep.Settings=settings;keep.Key=key;
                });
                job.Poll();accepted=true;End();Window.Close();return;
            }
            if(kind==PageKind.Portable){
                if(Agree.IsChecked!=true)return;
                string dest=destination;
                if(primary&&dest==null)return;
                Start(true);var j=Track();Status(primary?"核对工作盘和资料…":"只读核验来源…");
                if(primary){
                    string self=Assembly.GetExecutingAssembly().Location;
                    await Task.Run(()=>{
                        Portable.CheckDestination(Inventory.Storage(),dest);
                        var vol=SataBind.Volume(Path.GetPathRoot(dest));
                        using(var one=new Mutex(false,@"Local\N24_12_Portable")){
                            bool got=false;
                            try{
                                try{got=one.WaitOne(0);}catch(AbandonedMutexException){got=true;}
                                Util.Require(got,"另一窗口正在创建离线包。");
                                j.Guard=()=>Util.Require(vol==SataBind.Volume(Path.GetPathRoot(dest)),"工作盘挂载点已变化。");
                                Portable.Build(dest,SourceSet.Home,self,j,homeLocal);
                            }finally{if(got)one.ReleaseMutex();}
                        }
                    });
                    Head("离线包已就绪",dest+"\n请保留完整目录结构，在目标 Windows 上打开其中的启动器。");
                    Status("运行包、Apple 原件及 16 组组件已核验。");
                }else{
                    await Task.Run(()=>{using(var src=new SourceSet())src.Check(SourceSet.Home,null,j,homeLocal);});
                    Head(homeLocal?"完整离线包已核验":"联网来源抽检通过",
                      homeLocal?"运行程序、16 组组件、恢复环境与完整安装包通过校验。":"运行包、16 组组件及两个 Apple 来源的清单和抽样片段通过。尚未下载完整系统。");
                    Status("没有初始化或修改任何磁盘分区。");
                }
                Bar.Value=100;return;
            }
            if(SupportInfo==null){await Scan();return;}
            if(primary){
                string mode=chosen;
                if(mode==null||mode==SupportInfo.Mode)return;
                if(MessageBox.Show(Window,SupportInfo.Plan.Target.Title+"\n\n仅更改这块盘的 NAVI24 安装区内的默认入口为 "+mode+"。保留 Windows 和 EFI，不重启。继续吗？",
                  "保存启动入口",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                Start(false);Status("重新确认介质与菜单…");
                await Task.Run(()=>SupportInfo.Save(mode));Describe(SupportInfo);Status("已保存并回读。下次进入该 SATA 的首层菜单时生效。");
            }else{
                Start(true);var j=Track();Status("只读核对安装资料，约 16.7 GB…");
                await Task.Run(()=>SupportInfo.Verify(j));Bar.Value=100;
                Status("切换程序、安装分段、恢复镜像、脚本及诊断工具通过。已安装系统与隐藏 EFI 未检查。");
            }
        }catch(Exception ex){
            if(stop!=null&&stop.IsCancellationRequested){Status("已停止。可在同一目录续传。");}
            else{
                Head("已停止本次操作",Util.SafeError(ex),true);
                Get<ScrollViewer>("Body").ScrollToHome();
                Status("保留已有文件。请核对提示后再继续。");
            }
            if(kind==PageKind.Check&&primary&&keep!=null){keep.Dispose();keep.Key=null;keep.Settings=null;Agree.IsChecked=false;}
        }finally{if(busy)End();}
    }
 }
}
