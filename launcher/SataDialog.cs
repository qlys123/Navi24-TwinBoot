using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Threading;
using System.Threading.Tasks;
namespace TwinBoot {
 internal sealed class SataDialog {
    internal readonly Window Window;
    SataPlan plan;
    int result;
    bool busy,done,runtime;
    CancellationTokenSource cancel;
    string digest,matched;
    SourceSet prepared;
    T Get<T>(string n) where T:FrameworkElement{return (T)Window.FindName(n);}
    void Display(string n,bool b){Get<FrameworkElement>(n).Visibility=b?Visibility.Visible:Visibility.Collapsed;}
    void Text(string n,string s){Get<TextBlock>(n).Text=s;}
    Button Next{get{return Get<Button>("Next");}}
    Button Stop{get{return Get<Button>("Stop");}}
    ComboBox Device{get{return Get<ComboBox>("Device");}}
    TextBox Phrase{get{return Get<TextBox>("Phrase");}}
    ProgressBar Bar{get{return Get<ProgressBar>("Bar");}}
    void State(string s){Text("State",s);}
    internal SataDialog(){
        Window=(Window)XamlReader.Parse(Util.Utf8.GetString(Util.Resource("SataPage")));
        var rect=SystemParameters.WorkArea;
        Window.MinHeight=Math.Min(Window.MinHeight,rect.Height);Window.Height=Math.Min(Window.Height,rect.Height);
        Window.MinWidth=Math.Min(Window.MinWidth,rect.Width);Window.Width=Math.Min(Window.Width,rect.Width);
        Window.Closing+=(s,e)=>{if(busy){e.Cancel=true;Pause();}};
        Stop.Click+=delegate{
            if(busy)Pause();
            else if(done&&runtime){
                try{
                    var current=SataBind.Current();plan.SamePhysical(current);
                    Util.Require(SataReview.ActiveStamp(current)==digest&&current.StageRoot==plan.StageRoot,"安装盘已重新挂载。请在文件资源管理器中查看 NAVI24。");
                    var explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                    using(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo{FileName=explorer,
                        Arguments="/select,"+Util.Q(Path.Combine(current.StageRoot,"进入macos.exe")),UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory})){}
                }catch(Exception ex){State(Util.SafeError(ex));}
            }else Window.Close();
        };
        Device.SelectionChanged+=delegate{Phrase.Clear();Get<CheckBox>("Consent").IsChecked=false;Enable();};
        Phrase.TextChanged+=delegate{Enable();};
        Get<CheckBox>("Consent").Click+=delegate{Enable();};
        Next.Click+=async delegate{
            if(busy)return;
            if(done)Window.Close();
            else if(runtime)await RunFiles();
            else if(plan==null)await Scan();
            else await Confirm();
        };
    }
    void Pause(){
        if(cancel!=null){
            Stop.IsEnabled=false;State("正在暂停。保留已验证的数据…");cancel.Cancel();
        }
    }
    public static int Layout(string key){
        SataBind.RequireAdmin();
        Util.Require(System.Text.RegularExpressions.Regex.IsMatch(key??"",@"\A[a-f0-9]{64}\z"),"请先完成安装前体检。");
        var page=new SataDialog{matched=key};
        page.Window.Loaded+=async delegate{await page.Scan();};
        page.Window.ShowDialog();
        return page.result;
    }
    void Enable(){
        if(runtime||done||busy||plan==null)return;
        bool chosen=Device.SelectedIndex==1;
        var consent=Get<CheckBox>("Consent");
        consent.IsEnabled=chosen;
        Phrase.IsEnabled=chosen;
        bool agreed=consent.IsChecked==true;
        bool match=!plan.Empty||Phrase.Text==plan.Challenge;
        Next.IsEnabled=chosen&&agreed&&match;
        State(!chosen?"请在上方选择实体盘。":!agreed?"请核对两块硬盘、备份和使用授权。":!match?"请输入左侧短语，保留空格。":plan.Empty?"只会初始化选中的空盘。":"只恢复本次制作，不重新分区。");
    }
    static string Detected(Hardware h){
        return "检测到   RX 6500 XT 4 GB"+(h.Lan?"   /   RTL8125":"")+(h.Audio?"   /   ALC1220":"")+
            (h.Wifi?"   /   RTL8922 系列":"")+(h.Bt?"   /   蓝牙候选":"");
    }
    internal void Describe(SataPlan p,Hardware h,bool selectable){
        plan=p;Device.Items.Clear();Display("Summary",true);
        Text("Protect",p.Windows.Title);
        if(selectable)Device.Items.Add(new ComboBoxItem{Content="请选择下面的实体硬盘，核对机箱内的铭牌",IsEnabled=false});
        Device.Items.Add(p.Target.Title);Device.SelectedIndex=0;Device.IsEnabled=selectable;
        Text("Capacity",Util.Size(p.OsSize));
        Text("Description",p.Empty?(p.Target.Style==0?"未初始化的 RAW 空盘，将新建 GPT 分区表。":"无数据分区的 GPT 盘，保留原有保留区。"):
            "已核对专用布局    ·   NAVI24 ("+p.Setup.Letter+":)   ·   "+(p.Activated?"EFI 已标记":"可从上次中断处继续"));
        Text("Devices",h==null?"以本机设备 ID 为准。无线和蓝牙驱动使用独立测试入口。":Detected(h));
        Display("Choice",selectable);
        if(!selectable)return;
        Display("ConfirmPanel",p.Empty);
        Text("TitleText",p.Empty?"01    选择并核对 SATA 空盘":"01    继续准备 SATA");
        Text("Hint","独立双盘   /   主板与显卡已匹配   /   不写入 Windows 盘");
        Text("Challenge","输入   "+p.Challenge+"   确认空盘");
        Text("Notice",(p.Empty?"分区会覆盖目标盘上的残留数据。需要恢复旧文件请取消。":"已核对两份本地凭据，不重复创建或格式化分区。")+
          "安装仍需在恢复环境确认 APFS 和目标卷。Apple 标准许可限 Apple 品牌硬件。");
        Next.Content=p.Empty?"分区并准备   →":"继续准备   →";Enable();
    }
    async Task Scan(){
        if(busy)return;
        busy=true;Bar.IsIndeterminate=true;Next.IsEnabled=Stop.IsEnabled=false;
        State("读取 UEFI 和 Windows 存储信息…");Display("Instructions",false);
        try{
            Hardware h=null;
            var p=await Task.Run(()=>{
                SataBind.RequireAdmin();SataBind.Preflight();h=Inventory.Scan();SataPlan.CheckHardware(h);
                var n=SataPlan.Read(h.Disks);
                Util.Require(Assessment.Bind(n,h)==matched,"设备与刚刚体检时不一致。请返回首页重新检测。");
                Util.Require(n.Empty||n.Complete,"发现未完整创建的分区。为保护已有内容，停止自动操作。请核对磁盘管理中的分区，不要清盘。");
                if(n.Activated)SataReview.ActiveStamp(n);
                else {
                    StorageContract.Preflight(n);
                    if(n.Complete)n.Unchanged(SataBind.Reopen(n.LayoutKey));
                }
                return n;
            });
            busy=false;Describe(p,h,!p.Activated);Stop.IsEnabled=true;
            if(p.Activated)Ready();
        }catch(Exception ex){Blocked(ex);}
        finally{Bar.IsIndeterminate=false;busy=false;}
    }
    void Blocked(Exception ex){
        busy=false;plan=null;Display("Summary",false);Display("Choice",false);Display("Instructions",true);
        Text("TitleText","已停止自动操作");Text("Hint","不会清盘、删除已有分区或修改 PM9A1 启动项。");
        Text("Steps",Util.SafeError(ex)+"\n\n若只想制作安装镜像，可返回首页展开“其他方式”。");
        State("请核对设备后重试。");Stop.IsEnabled=Next.IsEnabled=true;
        Stop.Content="返回";Next.Content="重新检查";
    }
    async Task Confirm(){
        Enable();if(!Next.IsEnabled)return;
        var p=plan;
        string phrase=Phrase.Text;
        if(p.Empty&&MessageBox.Show(Window,p.Description()+"\n\n只允许操作这块空盘。旧数据可能无法恢复。确认按上述布局创建分区？",
            "确认物理盘  ·  磁盘 "+p.Target.Number,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        busy=true;Device.IsEnabled=false;Display("Choice",false);Bar.IsIndeterminate=true;
        Display("Instructions",true);Text("Steps","创建和复核新分区期间，请勿断电、拔盘或在磁盘管理里进行其他操作。");
        Next.IsEnabled=Stop.IsEnabled=false;
        try{
            var ready=await Task.Run(()=>{
                SataBind.Preflight();var h=Inventory.Scan();SataPlan.CheckHardware(h);p.Unchanged(SataPlan.Read(h.Disks));
                Util.Require(Assessment.Bind(p,h)==matched,"来源预检后的硬件信息发生变化。已停止。");
                StorageContract.Preflight(p);
                var z=p.Empty?SataProvision.Execute(new SataStorage(),p,phrase,v=>Window.Dispatcher.InvokeAsync(()=>State(v))):p;
                return SataBind.Reopen(z.LayoutKey);
            });
            result=(int)ready.StageRoot[0];busy=false;Window.Close();
        }catch(Exception ex){Blocked(ex);}
        finally{busy=false;Bar.IsIndeterminate=false;}
    }
    bool rebar;
    internal void Preview(){runtime=true;}
    public bool Start(Window owner,SataPlan p,bool bar,SourceSet inputs){
        prepared=inputs;
        runtime=true;Window.Owner=owner;rebar=bar;Describe(p,null,false);
        Window.Loaded+=async delegate{await RunFiles();};
        Window.ShowDialog();return done;
    }
    internal void ShowProgress(int value,string message){
        Bar.Value=Math.Max(value,Bar.Value);
        State(((int)Bar.Value)+"%   "+message);
    }
    async Task RunFiles(){
        if(busy||done)return;
        busy=true;Next.IsEnabled=false;Stop.IsEnabled=false;Next.Content="处理中…";
        Text("TitleText","02    准备完整安装文件");
        Text("Hint","下载到 NAVI24 分区   /   回读校验   /   生成独立 EFI");
        Display("Instructions",true);
        bool local=Directory.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"N24Offline"));
        Text("Steps",(local?"已检测到本地完整资料包。只读取与本版本匹配的原版文件和组件。":"程序和驱动来自 GitHub 与各组件上游。系统文件来自 Apple。")+"\n完成后会回读四段安装文件，再核验引导。请保持磁盘连接。\n如需暂停，请用下方按钮。下次仍从首页选择 SATA。");
        try{
            if(digest==null){
                Bar.Value=0;Stop.Content="暂停";Stop.IsEnabled=true;State("准备下载及校验程序…");
                cancel=new CancellationTokenSource();
                try{
                    var job=new Job{Token=cancel.Token,Progress=(p,m)=>Window.Dispatcher.InvokeAsync(delegate{
                        if(cancel!=null&&!cancel.IsCancellationRequested)ShowProgress(p,m);
                    })};
                    digest=await Task.Run(()=>LaunchSata.Prepare(plan,rebar,job,prepared));
                    job.Token.ThrowIfCancellationRequested();
                }finally{cancel.Dispose();cancel=null;}
            }
            Stop.IsEnabled=false;Text("TitleText","03    确认独立 EFI");
            Text("Hint","下载与文件回读已完成。请检查管理员确认窗口。");
            Text("Steps","引导区独立于 Windows。下一步仅更改本次 512 MiB 暂存区的分区类型，不会格式化分区或改动固件启动顺序。");
            ShowProgress(98,"等待 EFI 确认…");
            await Task.Run(()=>LaunchSata.Seal(plan,digest));
            Ready();
        }catch(Exception ex){
            Text("TitleText",digest==null?"准备已暂停":"还差 EFI 确认");
            Text("Hint","本次不再进行其他操作。已核验的文件会保留。");
            Text("Steps",Util.SafeError(ex)+"\n\n盘符或分区有变化时请先返回首页重新核对。不要清空分区。");
            State("可在此重试，也可关闭后再继续。");
            Next.IsEnabled=Stop.IsEnabled=true;Next.Content=digest==null?"重新检查并继续":"重新确认 EFI";Stop.Content="返回";
        }finally{busy=false;}
    }
    internal void Ready(){
        done=true;Display("Choice",false);Display("Instructions",true);Bar.IsIndeterminate=false;Bar.Value=100;
        Text("TitleText","安装盘已就绪   ·   进入恢复环境");
        Text("Hint","Windows 默认引导保持不变。请保存工作并备妥 BitLocker 恢复密钥。");
        Text("Description","NAVI24 ("+plan.Setup.Letter+":)   ·   独立 EFI 已确认   ·   尚未安装 macOS");
        Text("Steps","1   重启按 F12，选择 870 EVO 的 UEFI 项。先试 B，黑屏改 A，再试 S 或 M。\n"+
          "2   选择 NAVI24 (dmg)，未显示时按空格。在“实用工具 → 终端”运行\n      bash /Volumes/NAVI24/GO\n"+
          "3   只检查可在 GO 后加空格和 CHECK。正式安装需确认 APFS，只选 MacLab。\n"+
          "4   安装期间重启按 F12 回到 870 EVO，优先 macOS Installer，完成后选 MacLab。\n"+
          "5   到桌面后在终端运行 bash /Volumes/NAVI24/POST，按提示添加回切和设备助手。\n"+
          "6   如菜单有 I 或 O，重启按 I（基础显示）或 O（显卡实验）后用 N24Air 连无线。");
        State("Windows 切换工具保存在 "+plan.StageRoot+"进入macos.exe");
        Next.Content="完成";Next.IsEnabled=true;Display("Stop",runtime);Stop.IsEnabled=runtime;Stop.Content="打开所在位置";
    }
 }
}
