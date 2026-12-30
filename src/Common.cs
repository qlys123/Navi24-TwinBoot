using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Threading;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

[assembly: AssemblyTitle("双盘引导助手 · Navi 24 实验版")]
[assembly: AssemblyCompany("Navi24 Lab")]
[assembly: AssemblyProduct("双盘引导助手")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]

namespace TwinBoot {
 internal static class Util {
    public static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    public static readonly string[] AllowedLabels = {"未记录","HDMI","DP","HDMI + DP"};
    public static string Id() { return Guid.NewGuid().ToString("N"); }
    public static void Require(bool ok, string reason) { if(!ok) throw new InvalidDataException(reason); }
    public static byte[] RandomBytes(int n) { var b = new byte[n]; using(var g=RandomNumberGenerator.Create()) g.GetBytes(b); return b; }
    public static string Hex(byte[] b) {return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
    public static byte[] Unhex(string s) {
        Require(s!=null && s.Length%2==0 && Regex.IsMatch(s,@"\A[0-9A-Fa-f]+\z"),"校验值格式有误。");
        var b=new byte[s.Length/2];
        for(int i=0;i<b.Length;i++) b[i]=byte.Parse(s.Substring(2*i,2),NumberStyles.HexNumber);
        return b;
    }
    public static byte[] Digest(byte[] b) { using(var h=SHA256.Create()) return h.ComputeHash(b); }
    public static string Sha(byte[] b) { return Hex(Digest(b)); }
    public static string ShaFile(string p) { using(var s=Read(p)) using(var h=SHA256.Create()) return Hex(h.ComputeHash(s)); }
    public static string Size(long n) {
        if(n<0) return "未知";
        return n>=1073741824? (n/1073741824.0).ToString("0.00")+" GiB":n>=1048576?(n/1048576.0).ToString("0.0")+" MiB":n>=1024?(n/1024.0).ToString("0.#")+" KiB":n+" B";
    }
    public static void ReadAll(Stream f, byte[] b,int len) {
        int pos=0;while(pos<len){int got=f.Read(b,pos,len-pos); if(got==0)throw new EndOfStreamException("文件过短，可能下载未完成。");pos+=got;}
    }
    public static byte[] Bytes(Stream f, int n) { var b=new byte[n]; ReadAll(f,b,n);return b; }
    public static FileStream Read(string path) {
        Require(!path.StartsWith(@"\\.\")&&!path.StartsWith(@"\\?\"),"不接受设备路径。");
        return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1048576,FileOptions.SequentialScan);
    }
    public static FileStream New(string path) { return new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,131072); }
    public static void Save(string p,byte[] bytes) {
        var dir=Path.GetDirectoryName(Path.GetFullPath(p)); Directory.CreateDirectory(dir);
        using(var s=New(p)) { s.Write(bytes,0,bytes.Length); s.Flush(true); }
    }
    public static void Text(string p,string content) { Save(p, Utf8.GetBytes(content)); }
    public static string Clean(string t,int max) {
        t = Regex.Replace(t??"", @"[\p{C}\r\n\t]+"," ").Trim();
        return t.Length>max?t.Substring(0,max):t;
    }
    [StructLayout(LayoutKind.Sequential)]struct FileInfoNative {
        public uint attrs,cl,ch,al,ah,wl,wh,volume,high,low,links,idhi,idlo;
    }
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle,out FileInfoNative info);
    public static void RequirePrivate(FileStream s){
        FileInfoNative i;
        Util.Require(GetFileInformationByHandle(s.SafeFileHandle,out i) && i.links==1 && (i.attrs&0x400)==0,"下载缓存存在链接，已停止写入。");
    }
    public static void NoLink(string path) {
        string p=Path.GetFullPath(path);
        if(Directory.Exists(p) || File.Exists(p)) Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"不能使用链接或目录联接。请改选普通目录。");
    }
    public static void CheckDir(string path) {
        string p=Path.GetFullPath(path);
        Require(Regex.IsMatch(p,@"\A[A-Za-z]:\\") && !p.Substring(2).Contains(":") && !Regex.IsMatch(p,@"(?i)\\(EFI|Windows|System Volume Information|boot)(\\|$)") && !p.Contains("\""),"请选择普通本地工作目录，避开 EFI、引导目录和 Windows 目录。");
        for(var d=new DirectoryInfo(p); d!=null;d=d.Parent) NoLink(d.FullName);
    }
    public static void Space(string path,long needed) {
        var drive=new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)));
        Require(drive.AvailableFreeSpace>=needed,"工作盘空间不足，至少还需 "+Size(needed-drive.AvailableFreeSpace)+"。");
        Require(needed<4294967295L || !drive.DriveFormat.StartsWith("FAT",StringComparison.OrdinalIgnoreCase),"大文件需要 NTFS 或 exFAT 工作目录。");
    }
    public static string Fresh(string root,string prefix) {
        CheckDir(root);
        string p=Path.Combine(Path.GetFullPath(root),prefix+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Id().Substring(0,6));
        Require(!Directory.Exists(p) && !File.Exists(p),"输出路径已存在，请重试。");
        Directory.CreateDirectory(p);CheckDir(p);return p;
    }
    public static string SafeError(Exception e) {
        while(e is AggregateException && e.InnerException!=null)e=e.InnerException;
        if(e is OperationCanceledException)return "操作已停止。已校验的下载片段会保留，重试时自动续传。";
        if(e is UnauthorizedAccessException)return "无法访问文件或目录。检查是否只读，或改用有写入权限的本地目录。";
        if(e is PathTooLongException)return "目录层级过深，请选择路径较短的工作目录。";
        if(e is System.Net.WebException){var ex=(System.Net.WebException)e; var rsp=ex.Response as System.Net.HttpWebResponse;return "网络请求失败（"+(rsp==null?ex.Status.ToString():((int)rsp.StatusCode).ToString())+"）。检查网络与系统时间，再重试或导入本地文件。";}
        if(e is IOException && !(e is InvalidDataException) && !(e is EndOfStreamException))return "文件读写失败（0x"+e.HResult.ToString("X8")+"）。检查空间、设备连接和文件占用后重试。";
        if(e is InvalidDataException || e is EndOfStreamException || e is ApplicationException)
            return Clean(Regex.Replace(e.Message,@"(?i)(?:[A-Z]:\\|https?://|\\\\)\S+","[已隐藏]"),260);
        return "操作未完成（"+e.GetType().Name+"，0x"+e.HResult.ToString("X8")+"）。请检查输入和运行环境。";
    }
    public static byte[] Resource(string name) {
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){
            Require(s!=null,"缺少内置资源。请使用完整程序。"); return Bytes(s,checked((int)s.Length));
        }
    }
    public static string Q(string s) {Require(!s.Contains("\""),"文件名包含非法字符。");return "\""+s+"\""; }
    public static string Exec(string file,string args,int timeout) {
        var si=new ProcessStartInfo {FileName=Path.GetFullPath(file),WorkingDirectory=Path.GetDirectoryName(Path.GetFullPath(file)),Arguments=args,
            UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
        using(var p=Process.Start(si)) {
            var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(timeout)){try{p.Kill();}catch{}throw new InvalidDataException("组件执行超时。请检查安全软件拦截记录。");}
            string s=stdout.Result+"\n"+stderr.Result;
            if(p.ExitCode!=0)throw new InvalidDataException(Path.GetFileName(file)+" 校验失败，退出码 "+p.ExitCode+"。"+Clean(Regex.Replace(s,@"(?i)[a-z]:\\.*?(?:plist|exe)", "[本地文件]"),170));
            return s.Trim();
        }
    }
 }
 internal sealed class Job {
    public CancellationToken Token=CancellationToken.None;
    public Action<int,string> Progress;
    public string LogPath;
    private Stopwatch sw=Stopwatch.StartNew();
    public Action Guard;
    public void Poll(){Token.ThrowIfCancellationRequested();if(Guard!=null)Guard();}
    public void Say(int percent,string msg) {
        Poll(); if(LogPath!=null) File.AppendAllText(LogPath,DateTime.Now.ToString("HH:mm:ss")+"  "+msg+Environment.NewLine,Util.Utf8);
        if(Progress!=null)Progress(Math.Min(100,Math.Max(0,percent)),msg);
    }
    public void Tick(int percent,string msg) {
        Poll();if(sw.ElapsedMilliseconds<110)return;sw.Restart();
        if(Progress!=null)Progress(Math.Min(100,Math.Max(0,percent)),msg);
    }
    public Job Range(int a,int b) {
        return new Job{Token=Token,Guard=Guard,LogPath=LogPath,Progress=(p,s)=>{if(Progress!=null)Progress(a+(b-a)*p/100,s);}};
    }
 }
}
