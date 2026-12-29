using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Security.Cryptography;
namespace TwinBoot {
 internal static class PieceCases {
    static int count;
    static void Check(bool ok,string what){if(!ok)throw new Exception(what);count++;Console.WriteLine("PASS "+what);}
    static bool Reject(Action f){try{f();return false;}catch(InvalidDataException){return true;}}
    public static int Run(string area,string source){
        Util.CheckDir(area);Util.CheckDir(source);
        string root=Util.Fresh(area,"Pieces");var pkg=Path.Combine(source,Apple.FullFile);
        var plan=Apple.Package();
        var crossings=plan.Chunks.Where(c=>c.Start/PieceStream.Slice!=(c.Start+c.Length-1)/PieceStream.Slice).ToList();
        Check(crossings.Count==3,"three official chunks must be split across a FAT32 boundary");
        int pulls=0;object gate=new object();
        using(var file=Util.Read(pkg)){
            Apple.Reader fromFile=(i,c,b,j)=>{lock(gate){pulls++;file.Position=c.Start;Util.ReadAll(file,b,c.Length);}};
            var cts=new CancellationTokenSource();int last=-1;
            var job=new Job{Token=cts.Token,Progress=(p,msg)=>{if(p>=last+15||p==100){Console.WriteLine("progress "+p);last=p;}}};
            using(var dst=new PieceStream(root,true)){
                Check(Reject(()=>dst.Position=dst.Length+1),"reject out-of-bounds seek");
                dst.Position=dst.Length;Check(Reject(()=>dst.Write(new byte[]{0},0,1)),"no out-of-bounds writes");
                try{
                    Apple.FillPieces(dst,(i,c,b,j)=>{fromFile(i,c,b,j);if(i>=25)cts.Cancel();},job,1);
                    throw new Exception("cancellation not observed");
                }catch(OperationCanceledException){Check(pulls>0&&pulls<=26,"partial download cancellation leaves verified chunks");}
            }
            Check(PieceStream.Missing(root)<Apple.PackageBytes&&PieceStream.Missing(root)>0,"resume size");
            pulls=0;job.Token=CancellationToken.None;
            int bad=0;
            using(var dst=new PieceStream(root,true)){
                Apple.FillPieces(dst,(i,c,b,j)=>{fromFile(i,c,b,j);if(i==400&&Interlocked.Increment(ref bad)==1)b[c.Length/2]^=1;},job,4);
            }
            Check(pulls>1400&&pulls<1493&&bad==2,"resume skipped good cached chunks and retried one bad incoming chunk");
            Check(PieceStream.Missing(root)==0,"all 15,653,327,810 bytes placed directly into four files");
            using(var dst=new PieceStream(root,true)){
                foreach(var c in crossings){
                    long where=(c.Start/PieceStream.Slice+1)*PieceStream.Slice;
                    dst.Position=where-2;var b=Util.Bytes(dst,4);b[0]^=1;b[3]^=1;dst.Position=where-2;dst.Write(b,0,4);
                }
                dst.Position=dst.Length-1;int value=dst.ReadByte();dst.Position=dst.Length-1;dst.WriteByte((byte)(value^1));dst.Sync();
            }
            pulls=0;
            using(var dst=new PieceStream(root,true)){Apple.FillPieces(dst,fromFile,job,3);}
            Check(pulls==4,"only four damaged Apple chunks read again, including all three file boundaries");
            using(var src=new PieceStream(root,false)){
                Check(Reject(()=>src.WriteByte(0)),"verified package locked read-only");
                Apple.VerifyXar(src);
                Check(src.Position==0,"Apple XAR signature from split stream and seek reset");
            }
            PieceStream.VerifyFiles(root,job);
            var outcpio=Path.Combine(root,"Assistant.cpio");string helper=Path.Combine(root,"Assistant.exe");
            var kit=new Assets();Util.Save(helper,kit.Get("Assistant.exe"));
            using(var l=Util.Read(helper)){Util.Exec(helper,Util.Q(PieceStream.FileAt(root,0))+" "+Util.Q(outcpio),180000);}
            Check(Util.ShaFile(outcpio)=="2ba4b9e0b649bc2791c726006fd694753dfa5d528ba924df46d1671bb5595f40","exact 24H350 application extracted from first validated FAT32 piece");
        }
        Console.WriteLine("PASS "+count+" piece checks, local files only, no physical devices.");return 0;
    }
 }
}
