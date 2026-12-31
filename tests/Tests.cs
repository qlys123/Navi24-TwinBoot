using System;
using System.IO;
using System.Linq;
namespace TwinBoot {
 internal static class Tests {
    // Intercept the actual download APIs used by the runtime, in this test process only.
    sealed class NoDownloads : System.Net.IWebRequestCreate {
        int calls;
        public System.Net.WebRequest Create(Uri url){
            System.Threading.Interlocked.Increment(ref calls);throw new InvalidDataException("Unexpected transfer in offline test");
        }
        internal static void Enable(){
            var block=new NoDownloads();
            foreach(var url in new[]{"https://github.com/","https://api.github.com/","https://raw.githubusercontent.com/",
                "https://osrecovery.apple.com/","https://swcdn.apple.com/","https://oscdn.apple.com/","http://oscdn.apple.com/"}){
                Util.Require(System.Net.WebRequest.RegisterPrefix(url,block),"request intercept");
                try{System.Net.WebRequest.Create(new Uri(url+"offline-self-test"));}catch(InvalidDataException){continue;}
                throw new InvalidDataException("WebRequest guard did not fire");
            }
            Util.Require(block.calls==7,"test intercept");block.calls=0;
            AppDomain.CurrentDomain.ProcessExit+=delegate{if(block.calls!=0)Environment.ExitCode=1;};
            Console.WriteLine("Offline test process blocks all seven permitted transfer origins.");
        }
    }
    [STAThread]
    public static int Main(string[] args) {
        try{
            if(args.Length==3&&(args[0]=="satamapped"||args[0]=="sataoffline")||args.Length==2&&args[1]=="usbpack")NoDownloads.Enable();
            if(args.Length==4&&args[0]=="satareuse"){
                NoDownloads.Enable();
                return SataMedia.Run(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]),null,Path.GetFullPath(args[2]),true,Path.GetFullPath(args[3]));
            }
            if(args.Length==3&&args[0]=="boardmatrix")return BoardMatrix.Run(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]));
            if(args.Length==3&&args[0]=="satamapped")return SataMedia.Run(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]),null,Path.GetFullPath(args[2]),true);
            if(args.Length==2&&args[0]=="satapins")return SataMedia.CheckFiles(Path.GetFullPath(args[1]));
            if(args.Length==3&&args[0]=="sataoffline")return SataMedia.Run(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]),null,Path.GetFullPath(args[2]));
            if(args.Length==2&&args[0]=="satamap")return FatImage.SataMap(Path.GetFullPath(args[1]));
            if((args.Length==3||args.Length==4)&&args[0]=="satamedia")return SataMedia.Run(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]),args.Length==4?Path.GetFullPath(args[3]):null);
            if(args.Length==3&&args[0]=="pieces")return PieceCases.Run(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]));
            if(args.Length==1&&args[0]=="satacases")return SataCases.Run();
            if(args.Length>=2&&args[1]=="safety")return Safety.Run(args[0],args.Length>2?args[2]:null);
            if(args.Length==4&&args[1]=="media")return Safety.Media(args[0],args[2],args[3]);
            if(args.Length==2&&args[1]=="usbpack")return Views.Pack(Path.GetFullPath(args[0]));
            if(args.Length==2&&args[1]=="render")return Views.Run(args[0]);
            if(args.Length==2&&args[1]=="icon"){Views.Icon(args[0]);return 0;}
            if(args.Length==3&&args[1]=="kit"){
                var components=new Assets();var root=Path.GetFullPath(args[0]);
                var lab=Path.GetFullPath(args[2]);Util.CheckDir(lab);
                Drivers.Complete(components,Path.Combine(root,"Components"),new Options{Mode=0,Destination=root},new Job());
                foreach(string f in components.Keys.Where(f=>f.StartsWith("Kexts/")))Util.Save(Path.Combine(lab,"data",f),components.Get(f));
                Console.WriteLine("Verified kexts exported for local compatibility tests only.");return 0;
            }
            if(args.Length>=2&&args[1]=="drivers"){
                var root=Path.GetFullPath(args[0]);
                var dest1=Util.Fresh(root,"Network");
                var kit=new Assets();var options=new Options{Mode=0,Destination=root,WantBluetooth=true,WantWifi=true};
                int last=-7;
                Drivers.Complete(kit,Path.Combine(root,"Components"),options,new Job{LogPath=Path.Combine(dest1,"network.log"),Progress=(p,msg)=>{if(p>=last+6||p==100){Console.WriteLine(p+" "+msg);last=p;}}});
                var kit1=new BootKit(kit,dest1);
                kit1.Create(Path.Combine(dest1,"W"),options,true,true,true);
                Console.WriteLine("Downloaded assets passed ocvalidate");return 0;
            }
            if(args.Length>=3&&args[1]=="image"){
                var local=Path.GetFullPath(args[2]);
                var opt=new Options{Mode=args.Length>3?int.Parse(args[3]):1,Destination=Path.GetFullPath(args[0]),Experimental=true,Download=false,
                    RecoveryFolder=local,PackagePath=Path.Combine(local,Apple.FullFile)};
                var parent=Directory.GetParent(local);
                if(parent!=null&&parent.Name=="N24Offline"&&Path.GetFileName(local)=="Apple-24H350")
                    {NoDownloads.Enable();opt.OfflineComponents=Wizard.Sources(parent.FullName);}
                int last=-9;
                var product=Maker.Create(opt,new Job{Progress=(percent,msg)=>{if(percent>=last+5||percent>=100){Console.WriteLine("{0,3}%  {1}",percent,msg);last=percent;}}});
                Console.WriteLine(product.ImageFile);
                return 0;
            }
            var dest=Util.Fresh(Path.GetFullPath(args[0]),"smoke");
            var pack=new Assets();var boot=new BootKit(pack,dest);
            var o=new Options{UseNetwork=true,UseSound=true,DebugGpu=false,Experimental=false,Map=false,Rebar=false,VirtualMap=false};
            Console.WriteLine(boot.Create(Path.Combine(dest,BootKit.Basic),o,false));
            Console.WriteLine(boot.Create(Path.Combine(dest,BootKit.Test),o,true));
            Console.WriteLine("Paths: "+dest);
            var hw=Inventory.Scan();
            Console.WriteLine("Local counts {0} CPU cores {1} GPU {2} disk {3} PCI {4} USB {5} controllers; pair={6}",hw.Cores,hw.Cards.Count,hw.Disks.Count,hw.Devices.Count,hw.Ports.Count,hw.Controllers.Count,hw.Pair);
            Console.WriteLine("Local match cpu={0} board={1} gpu={2} VRAM read={3}",hw.CpuOK,hw.BoardOK,hw.GpuOK,hw.Cards.Count(x=>x.VRamMiB>0));
            if(hw.CpuOK&&hw.BoardOK&&hw.GpuOK)throw new Exception("Host contaminated template");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
 }
}
