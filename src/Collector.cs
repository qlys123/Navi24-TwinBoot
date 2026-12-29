using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Media;
namespace TwinBoot {
 internal sealed class Collector {
    public readonly Window Window;
    Hardware hw;
    bool running;
    T Get<T>(string id) where T:FrameworkElement{return (T)Window.FindName(id);}
    public Collector(){
        Window=(Window)XamlReader.Parse(Util.Utf8.GetString(Util.Resource("CollectorPage")));
        Window.Height=Math.Min(Window.Height,SystemParameters.WorkArea.Height);
        Get<ComboBox>("Cable").ItemsSource=Util.AllowedLabels;Get<ComboBox>("Cable").SelectedIndex=0;
        Get<Button>("Refresh").Click+=async delegate{await Scan();};
        Get<Button>("Export").Click+=delegate{Save();};
        Window.Loaded+=async delegate{await Scan();};
    }
    [STAThread] public static int Main(){
        try{var app=new Application();return app.Run(new Collector().Window);}
        catch(Exception e){MessageBox.Show(Util.SafeError(e),"硬件采集");return 1;}
    }
    void Display(){
        Get<TextBox>("Report").Text=hw.Summary()+"\r\n已观察到的直连 USB 设备\r\n"+
          String.Join("\r\n",hw.Ports.Select(p=>p.Location+"    "+p.Device+"    接口候选 "+p.Kind));
    }
    async Task Scan(){
        if(running)return;
        var state=Get<TextBlock>("State");
        try{
            running=true;Get<Button>("Export").IsEnabled=Get<Button>("Refresh").IsEnabled=false;
            state.Text="正在读取设备 ID 和磁盘布局…";
            var data=await Task.Run(()=>Inventory.Scan());
            int count=hw==null?0:hw.Ports.Count;
            if(hw!=null)Inventory.MergePorts(data,hw);
            else {Get<TextBox>("Revision").Text=data.Revision;}
            hw=data;
            state.Text="已观察到 "+hw.Ports.Count+" 个端口，本次新增 "+(hw.Ports.Count-count)+" 个。可换插头和插座后再次采集。";
            Display();
        }catch(Exception ex){state.Text=Util.SafeError(ex);}
        finally{running=false;Get<Button>("Export").IsEnabled=hw!=null;Get<Button>("Refresh").IsEnabled=true;}
    }
    void Save(){
        try{
            if(hw==null||running)return;
            string loc=AppDomain.CurrentDomain.BaseDirectory;
            var d=new Microsoft.Win32.SaveFileDialog{Filter="双盘助手硬件报告|*.json",Title="保存硬件报告，请选用未占用的文件名",AddExtension=true,DefaultExt=".json",
                InitialDirectory=loc,FileName="Navi24-Hardware-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json",OverwritePrompt=false};
            if(d.ShowDialog(Window)!=true)return;
            Util.Require(d.FileName.EndsWith(".json",StringComparison.OrdinalIgnoreCase),"请保存为 JSON 文件。");
            Util.CheckDir(Path.GetDirectoryName(d.FileName));
            Util.Require(!File.Exists(d.FileName),"文件已存在，请另起文件名。");
            hw.Cable=(string)Get<ComboBox>("Cable").SelectedItem;hw.Revision=Util.Clean(Get<TextBox>("Revision").Text,40);
            hw.GpuMaker=Util.Clean(Get<TextBox>("GpuMaker").Text,24);
            hw.Save(d.FileName);Display();
            Get<TextBlock>("State").Text="已在本地保存 "+Path.GetFileName(d.FileName)+"。回到主程序，点击“导入采集报告”。";
        }catch(Exception e){MessageBox.Show(Window,Util.SafeError(e),"保存报告",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
 }
}
