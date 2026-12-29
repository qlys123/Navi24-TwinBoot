using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace TwinBoot {
 internal static class LauncherTests {
    [STAThread] public static int Main(string[] args){
        try {
            if(args.Length!=2)throw new Exception("Specify a test directory and render, install, or negative");
            string path=Path.GetFullPath(args[0]);
            if(args[1]=="render"){
                new Application();var gui=new Launcher();var el=(FrameworkElement)gui.Window.Content;
                el.Measure(new Size(674,606));el.Arrange(new Rect(0,0,674,606));el.UpdateLayout();
                var bmp=new RenderTargetBitmap(674,606,96,96,PixelFormats.Pbgra32);bmp.Render(el);
                var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
                using(var s=File.Create(path)){enc.Save(s);}
                return 0;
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
