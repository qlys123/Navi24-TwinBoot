using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace TwinBoot {
 internal static class LauncherTests {
    internal static void Shot(Window w,string path,int width,int height){
        var view=(FrameworkElement)w.Content;
        view.Measure(new Size(width,height));view.Arrange(new Rect(0,0,width,height));view.UpdateLayout();
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(view);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(path)){enc.Save(f);}
    }
    internal static SataPlan Mock(bool prepared){
        var win=new Disk{Model="Samsung PM9A1",Number=0,Boot=true,System=true,Bus="NVMe",Checked=true,Style=2,Key=new string('a',64),Bytes=1024209543168,Sector=512};
        win.Parts.Add(new Part{Number=1,Type="EFI",Bytes=104857600,Offset=1048576,GptType=SataPlan.Esp,GptId=Guid.NewGuid()});
        var target=new Disk{Model="Samsung SSD 870 EVO 1TB",Number=2,Checked=true,Bus="SATA",Style=0,Key=new string('b',64),Bytes=1000204886016,Sector=512,Provisionable=true};
        var disks=new System.Collections.Generic.List<Disk>{win,target};var p=SataPlan.Read(disks);
        if(prepared){
            target.DiskId=Guid.NewGuid();target.Style=2;
            target.Parts.Add(new Part{Number=1,GptType=SataPlan.Esp,GptId=Guid.NewGuid(),Bytes=SataPlan.BootSize,Offset=SataPlan.BootOffset});
            target.Parts.Add(new Part{Number=2,GptType=SataPlan.Data,GptId=Guid.NewGuid(),Bytes=SataPlan.SetupSize,Offset=SataPlan.SetupOffset,Letter="E",Fs="FAT32"});
            target.Parts.Add(new Part{Number=3,GptType=SataPlan.Apple,GptId=Guid.NewGuid(),Bytes=p.OsSize,Offset=SataPlan.OsOffset});
            p=SataPlan.Read(disks);
        }
        return p;
    }
    static void ReadOnlyStorage(){
        const string ns=@"root\Microsoft\Windows\Storage";
        var all=Inventory.Storage();
        Console.WriteLine("Read-only MSFT inventory. Total {0}, full snapshots {1}, GPT {2}",all.Count,all.Count(d=>d.Checked),all.Count(d=>d.Style==2));
        Util.Require(all.Count>0&&all.All(d=>d.Checked),"incomplete snapshots");
        var disk=all.Single(d=>d.Boot);
        using(var search=new ManagementObjectSearcher(ns,"SELECT * FROM MSFT_Disk WHERE Number="+disk.Number))
        using(var c=search.Get()){
            foreach(ManagementObject row in c){
                using(var test=new ManagementObject(row.Scope,new ManagementPath(row.Path.Path),null)){
                    test.Get();var key=Util.Sha(Util.Utf8.GetBytes(Convert.ToString(test["Path"]).Trim().TrimEnd('\0')+"\n"+Convert.ToString(test["UniqueId"]).Trim().TrimEnd('\0')));
                    Util.Require(disk.Key==key&&disk.Parts.Count==Convert.ToInt32(test["NumberOfPartitions"]),"disk projection");
                    using(var meta=test.GetMethodParameters("CreatePartition")){
                        Util.Require(meta.Properties["GptType"]!=null&&meta.Properties["AssignDriveLetter"]!=null,"creation metadata");
                    }
                }
            }
        }
        var part=disk.Parts.Single(x=>x.Letter==Path.GetPathRoot(Environment.SystemDirectory).Substring(0,1));
        int matches=0;
        using(var search=new ManagementObjectSearcher(ns,"SELECT * FROM MSFT_Partition WHERE DiskNumber="+disk.Number+" AND PartitionNumber="+part.Number))
        using(var c=search.Get()){
            foreach(ManagementObject row in c){
                using(var test=new ManagementObject(row.Scope,new ManagementPath(row.Path.Path),null)){
                    test.Get();
                    using(var meta=test.GetMethodParameters("SetAttributes")){
                        Util.Require(meta.Properties["GptType"]!=null,"type change metadata");
                    }
                    using(var assoc=new ManagementObjectSearcher(ns,"ASSOCIATORS OF {"+test.Path.RelativePath+"} WHERE AssocClass=MSFT_PartitionToVolume ResultClass=MSFT_Volume"))
                    using(var volumes=assoc.Get()){
                        foreach(ManagementObject vol in volumes){
                            using(var v=new ManagementObject(vol.Scope,new ManagementPath(vol.Path.Path),null)){
                                v.Get();string name=Convert.ToString(v["Path"]);
                                Util.Require((test["AccessPaths"] as string[]).Contains(name,StringComparer.OrdinalIgnoreCase)&&
                                    String.Equals(name,SataBind.Volume(Path.GetPathRoot(Environment.SystemDirectory)),StringComparison.OrdinalIgnoreCase),"volume association");
                                using(var fmt=v.GetMethodParameters("Format"))Util.Require(fmt.Properties["FileSystemLabel"]!=null,"format metadata");
                                matches++;
                            }
                        }
                    }
                }
            }
        }
        Util.Require(matches==1,"volume count");
        Console.WriteLine("PASS disk identity, partition count, provider metadata, single volume association and mount identity. No provider changes.");
    }
    // Test-only. Read the synthetic layouts, never launch an older binary.
    static int VersionMatrix(string folder){
        int ok=0,refused=0;
        for(int version=11;version<=19;++version){
            for(int switcher=11;switcher<=19;++switcher){
                string root=Path.Combine(folder,"s"+version+"x"+switcher);
                string menu=Support.ReadAllowed(root);
                int result;
                try { result=Support.VerifyTools(root,menu); }
                catch(InvalidDataException) {
                    if(version==switcher)throw;
                    refused++;
                    continue;
                }
                Util.Require(version==switcher&&result==version,"Incorrect installer and switcher pair.");
                ok++;
                if(version==19)Support.ConfirmCurrent(root,menu);
            }
        }
        Util.Require(ok==9&&refused==72,"Incomplete matrix.");
        Console.WriteLine("PASS 9 matched installer and switcher versions, rejected all 72 different-version pairs. File checks only.");
        return 0;
    }
    [STAThread] public static int Main(string[] args){
        try {
            if(args.Length!=2)throw new Exception("Specify a test directory and render, install, or negative");
            string path=Path.GetFullPath(args[0]);
            if(LabChecks.Handles(args[1]))return LabChecks.Run(path,args[1]);
            if(args[1]=="versions")return VersionMatrix(path);
            if(args[1]=="inventory"){ReadOnlyStorage();return 0;}
            if(args[1]=="render"){
                new Application();var gui=new Launcher();
                Shot(gui.Window,path,720,676);
                LabChecks.Views(Path.GetDirectoryName(path));
                string folder=Path.GetDirectoryName(path);
                var choose=new SataDialog();var h=new Hardware();
                h.Devices.AddRange(new[]{"PCI 10EC:8125 Wired","HDA 10EC:1220 Sound","PCI 10EC:8922 WiFi","USB 0BDA:8922 Bluetooth"});
                var plan=Mock(false);choose.Describe(plan,h,true);
                var device=(System.Windows.Controls.ComboBox)choose.Window.FindName("Device");
                var next=(System.Windows.Controls.Button)choose.Window.FindName("Next");
                var consent=(System.Windows.Controls.CheckBox)choose.Window.FindName("Consent");
                var phrase=(System.Windows.Controls.TextBox)choose.Window.FindName("Phrase");
                Util.Require(!next.IsEnabled&&device.SelectedIndex==0&&!consent.IsEnabled,"unselected");
                device.SelectedIndex=1;Util.Require(consent.IsEnabled&&!next.IsEnabled,"selection");
                Shot(choose.Window,Path.Combine(folder,"Sata.png"),740,682);
                consent.IsChecked=true;phrase.Text="SATA 0 870";Util.Require(!next.IsEnabled,"wrong disk");
                phrase.Text=plan.Challenge;Util.Require(next.IsEnabled,"match");
                device.SelectedIndex=0;Util.Require(!next.IsEnabled&&phrase.Text==""&&consent.IsChecked==false,"reset");
                var finished=new SataDialog();finished.Preview();finished.Describe(Mock(true),h,false);finished.Ready();
                Shot(finished.Window,Path.Combine(folder,"Complete.png"),740,682);
                Shot(finished.Window,Path.Combine(folder,"Compact.png"),572,525);
                Console.WriteLine("PASS layout gate and four offscreen WPF views, synthetic data only");return 0;
            }
            if(args[1]=="probe"){
                ReleaseInstaller.Install(path,new Job(),false,false,null,app=>{
                    var digest=LaunchSata.RunChild(app,null,false,new Job());
                    Util.Require(digest==Util.Sha(Util.Resource("Selector")),"runtime communication or selector differs");
                    Console.WriteLine("PASS verified startup, UTF-8 status pipe and embedded selector; no disk worker");
                });return 0;
            }
            if(args[1]=="install") {
                var dir=ReleaseInstaller.Install(path,new Job{Progress=(p,s)=>Console.WriteLine(p+" "+s)},false,false);
                Console.WriteLine("Verified. No execution. "+dir);return 0;
            }
            if(args[1]=="negative"){
                string dest=Util.Fresh(path,"reject");
                string bad=Path.Combine(dest,Pin.Name);
                using(var f=Util.New(bad)) f.SetLength(Pin.Bytes);
                bool pass=false;try{ReleaseInstaller.Install(dest,new Job(),false,false);}catch(InvalidDataException){pass=true;}
                Util.Require(pass && Directory.GetFiles(dest,"*",SearchOption.AllDirectories).Length==1,"Corrupted package accepted");
                pass=false;try{ReleaseInstaller.Location(Path.Combine(Path.GetPathRoot(Environment.SystemDirectory),"Test"),false);}catch(InvalidDataException){pass=true;}
                Util.Require(pass,"Accepted system volume");
                Console.WriteLine("PASS reject damaged package and Windows system volume");return 0;
            }
            throw new Exception("Unknown command");
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
 }
}
