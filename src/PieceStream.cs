using System;
using System.IO;
using System.Linq;
namespace TwinBoot {
 // A seekable view over the four FAT32-safe pieces. The Apple 10 MiB chunks at
 // three boundaries must straddle two files while still being verified as one.
 internal sealed class PieceStream:Stream {
    public const long Slice=4000000000L;
    public static long Bytes(int k){Util.Require(k>=0&&k<4,"无效系统片段。");return Math.Min(Slice,Apple.PackageBytes-Slice*k);}
    public static string Name(int k){return Apple.FullFile+"."+k;}
    public static string FileAt(string dir,int k){return Path.Combine(dir,Name(k));}
    public static long Missing(string dir){
        long n=0;
        for(int k=0;k<4;k++){
            string path=FileAt(dir,k);Util.NoLink(path);
            long have=File.Exists(path)?new FileInfo(path).Length:0;
            Util.Require(have<=Bytes(k),"已有片段比指定版本更大，请核对来源。");n+=Bytes(k)-have;
        }
        return n;
    }
    readonly FileStream[] parts=new FileStream[4];
    readonly bool writable;
    long cursor;
    public PieceStream(string dir,bool write){
        writable=write;
        Util.CheckDir(dir);
        if(write)Directory.CreateDirectory(dir);
        try{
            for(int k=0;k<4;k++){
                string path=FileAt(dir,k);Util.NoLink(path);
                var f=parts[k]=write?new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,131072,FileOptions.RandomAccess):Util.Read(path);
                if(write)Util.RequirePrivate(f);
                Util.Require(f.Length<=Bytes(k)&&(write||f.Length==Bytes(k)),"第 "+(k+1)+" 个文件的大小异常。");
            }
        }catch{Dispose();throw;}
    }
    protected override void Dispose(bool disposing){
        if(disposing)foreach(var p in parts)if(p!=null)p.Dispose();base.Dispose(disposing);
    }
    public bool Present(Chunk c){
        long start=c.Start;long end=start+c.Length;
        Util.Require(start>=0&&end<=Length&&end>start,"清单分段越界。");
        while(start<end){
            int k=(int)(start/Slice);long limit=Math.Min(end,(k+1)*Slice);
            if(parts[k].Length<limit-k*Slice)return false;start=limit;
        }
        return true;
    }
    public override long Length{get{return Apple.PackageBytes;}}
    public override bool CanWrite{get{return writable;}}
    public override bool CanRead{get{return true;}}
    public override bool CanSeek{get{return true;}}
    public override long Position{get{return cursor;}set{Util.Require(value>=0&&value<=Length,"读写位置无效。");cursor=value;}}
    public override long Seek(long n,SeekOrigin mode){
        checked{Position=(mode==SeekOrigin.Begin?0:mode==SeekOrigin.Current?cursor:Length)+n;}return cursor;
    }
    public override void SetLength(long size){throw new NotSupportedException();}
    public override void Flush(){if(writable)foreach(var p in parts)p.Flush();}
    public void Sync(){
        for(int i=0;i<4;i++){if(writable)parts[i].Flush(true);Util.Require(parts[i].Length==Bytes(i),"有系统分段尚未完成，请重试。");}
    }
    public override int Read(byte[] b,int off,int count){
        int done=0;
        while(count>0&&cursor<Length){
            int k=(int)(cursor/Slice);long pos=cursor%Slice;
            int take=(int)Math.Min(count,Bytes(k)-pos);
            var f=parts[k];if(f.Position!=pos)f.Position=pos;
            int got=f.Read(b,off,take);if(got==0)break;
            count-=got;off+=got;cursor+=got;done+=got;
        }
        return done;
    }
    public override void Write(byte[] b,int off,int count){
        Util.Require(writable&&count>=0&&count<=Length-cursor,"只读或越界的分段写入。");
        while(count>0){
            int k=(int)(cursor/Slice);long pos=cursor%Slice;
            int take=(int)Math.Min(count,Bytes(k)-pos);
            var f=parts[k];if(f.Position!=pos)f.Position=pos;
            f.Write(b,off,take);count-=take;off+=take;cursor+=take;
        }
    }
    internal static void VerifyFiles(string dir,Job j){
        long n=0;var buffer=new byte[2097152];
        for(int i=0;i<4;i++){
            string path=FileAt(dir,i);Util.NoLink(path);
            using(var f=Util.Read(path)){
                Util.Require(f.Length==Bytes(i)&&Item.Pump(f,null,Bytes(i),j,"回读 FAT32 系统文件 "+(i+1)+" / 4",n,Apple.PackageBytes,buffer)==Maker.PartHash[i],"FAT32 分段内容异常，禁止激活引导。");
            }
            n+=Bytes(i);
        }
        j.Say(100,"四个文件的独立 SHA-256 均已通过。");
    }
 }
}
