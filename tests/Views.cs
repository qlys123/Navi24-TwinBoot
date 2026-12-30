using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace TwinBoot {
 internal static class Views {
    static byte[] Png(Visual target,int w,int h){
        var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(target);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var s=new MemoryStream()){enc.Save(s);return s.ToArray();}
    }
    internal static void Snapshot(Window win,string path,int w,int h){
        var body=(FrameworkElement)win.Content;
        body.Measure(new Size(w,h));body.Arrange(new Rect(0,0,w,h));body.UpdateLayout();
        File.WriteAllBytes(path,Png(body,w,h));
    }
    static SolidColorBrush Paint(string c){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));}
    public static void Icon(string path){
        int[] sizes={16,24,32,48,64,128,256};
        using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){
            w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
            byte[][] parts=new byte[sizes.Length][];int pos=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                int n=sizes[i];var dv=new DrawingVisual();
                using(var d=dv.RenderOpen()){
                    d.PushTransform(new ScaleTransform(n/48.0,n/48.0));
                    d.DrawRoundedRectangle(Paint("#102738"),null,new Rect(1,1,46,46),11,11);
                    d.DrawGeometry(Paint("#61E2C3"),null,Geometry.Parse("M 8 15 L24 8 L40 15 L24 22 Z M 8 20 L24 27 L40 20 L40 25 L24 32 L8 25 Z"));
                    d.DrawGeometry(Paint("#79ADCB"),null,Geometry.Parse("M 8 30 L24 37 L40 30 L40 35 L24 42 L8 35 Z"));
                    d.Pop();
                }
                byte[] b=parts[i]=Png(dv,n,n);
                w.Write((byte)n);w.Write((byte)n);w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)32);w.Write(b.Length);w.Write(pos);pos+=b.Length;
            }
            foreach(var b in parts)w.Write(b);w.Flush();File.WriteAllBytes(path,s.ToArray());
        }
    }
    internal static int Pack(string pack) {
        if(Application.Current==null)new Application();
        Environment.SetEnvironmentVariable("N24_USB_SOURCES",pack);
        var wizard=new Wizard();
        var opt=wizard.Read();
        Util.Require(!opt.Download&&opt.OfflineComponents==Path.Combine(pack,"Components")&&
            opt.RecoveryFolder==Path.Combine(pack,"Apple-24H350")&&opt.PackagePath==Path.Combine(opt.RecoveryFolder,Apple.FullFile)
            &&Environment.GetEnvironmentVariable("N24_USB_SOURCES")==null,"USB offline source selection");
        int bad=0;
        foreach(var name in new[]{@"\\invalid\N24Offline",@"..\N24Offline",
            Path.Combine(pack,"..","N24Offline"),Path.Combine(pack,"Bad"),pack+":stream",""}){
            try{Wizard.Sources(name);}catch(Exception){bad++;}
        }
        Util.Require(bad==6,"USB local path acceptance");
        var normal=new Wizard();
        Util.Require(normal.Read().OfflineComponents==null,"pack retained across wizards");
        Console.WriteLine("PASS  USB wizard offline source, six invalid paths, no inheritance. No USB or network access.");
        return 0;
    }
    internal static int Run(string dest) {
        if(Application.Current==null)new Application();
        Directory.CreateDirectory(dest);
        var wizard=new Wizard();
        Util.Require(wizard.Read().Mode==2&&wizard.Read().Experimental,"Default profile");
        for(int i=0;i<5;i++){
            wizard.Page(i);
            Snapshot(wizard.Window,Path.Combine(dest,"step"+i+".png"),1110,730);
        }
        wizard.Page(0);Snapshot(wizard.Window,Path.Combine(dest,"small.png"),850,570);
        Snapshot(new Collector().Window,Path.Combine(dest,"collect.png"),876,668);
        Console.WriteLine("Rendered five pages, compact view and collector. No device action.");return 0;
    }
 }
}
