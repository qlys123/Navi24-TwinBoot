using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace TwinBoot {
 // Separate from the physical-disk workflow. Only creates/continues a versioned
 // file bundle in an ordinary, user-selected NTFS or exFAT folder.
 internal static class Portable {
    internal const string Mark="N24PACK.TXT";
    internal const string Label="Navi24-"+Pin.Version+"-Offline";
    internal const string LauncherName="Navi24-Launcher.exe";
    internal static string Ticket {get{return "Navi24 portable "+Pin.Version+"\n"+Pin.Digest+"\n";}}
    internal static string Choose(string parent){
        string p=ReleaseInstaller.Location(parent,false);
        var disk=new DriveInfo(Path.GetPathRoot(p));
        Util.Require(disk.DriveFormat=="NTFS"||disk.DriveFormat=="exFAT","16.6 GB 离线包必须使用 NTFS 或 exFAT。");
        if(!String.Equals(Path.GetFileName(p),Label,StringComparison.OrdinalIgnoreCase))p=Path.Combine(p,Label);
        else p=Path.Combine(Path.GetDirectoryName(p),Label);
        Util.CheckDir(p);
        Util.Require(p.Length<=90,"离线目录路径太长，请选择靠近盘符的短目录。");
        return p;
    }
    internal static void CheckDestination(IEnumerable<Disk> disks,string folder){
        string letter=folder.Substring(0,1).ToUpperInvariant();
        var found=disks.Where(d=>d.Parts.Any(p=>p.Letter==letter)).ToArray();
        Util.Require(found.Length==1,"无法核对工作盘归属。请改用已分配盘符的本地独立盘。");
        var disk=found[0];
        Util.Require(disk.Checked&&!disk.Boot&&!disk.System&&!disk.IsPm&&!disk.Locked&&!(disk.IsEvo&&disk.Bus=="SATA")
          &&disk.Parts.Count(p=>p.Letter==letter&&!p.Protected)==1,"不能把离线包写到 Windows、PM9A1、内置 870 EVO 或受保护卷。请选择独立工作盘。");
    }
    static void RequireOwned(string root){
        Util.CheckDir(root);
        Util.Require(!File.Exists(root),"检测到同名文件，保留原件。");
        if(!Directory.Exists(root))return;
        var mark=Path.Combine(root,Mark);Util.NoLink(mark);
        Util.Require(File.Exists(mark)&&new FileInfo(mark).Length<180&&File.ReadAllText(mark,Util.Utf8)==Ticket,"版本目录已有其他内容，未写入。请另选空白的上级目录。");
        var allowed=new[]{Mark,LauncherName,Pin.Name,SourceSet.LocalName,"Collect.exe","Guide-zh-CN.txt","SHA256-OFFLINE.txt","先读我.txt"};
        foreach(var entry in Directory.GetFileSystemEntries(root)){
            Util.NoLink(entry);string n=Path.GetFileName(entry);
            Util.Require(allowed.Contains(n)&&Directory.Exists(entry)==(n==SourceSet.LocalName),"离线目录出现本版以外的文件，已停止。请换一个目录。");
        }
    }
    static long Have(string root,string file,long max){
        string p=Path.Combine(root,file);Util.NoLink(p);Util.NoLink(p+".part");
        return File.Exists(p)?Math.Min(max,new FileInfo(p).Length):File.Exists(p+".part")?Math.Min(max,new FileInfo(p+".part").Length):0;
    }
    static void CopyApple(string from,string to,Job job){
        var list=Path.Combine(from,Apple.ListFile);Util.NoLink(list);
        Util.Require(File.Exists(list)&&new FileInfo(list).Length==3352,"离线恢复签名清单缺失。");
        var rec=Apple.ReadCnk(list);
        SourceSet.Store(to,Apple.ListFile,File.ReadAllBytes(list),Apple.RecoveryDigest);
        foreach(var f in new[]{Apple.DmgFile,Apple.FullFile}){
            bool full=f==Apple.FullFile;
            string src=Path.Combine(from,f);Util.NoLink(src);
            var manifest=full?Apple.Package():rec;
            using(var data=Util.Read(src)){
                Util.Require(data.Length==manifest.Total,"本地来源文件大小不符。");
                Apple.Fetch(Path.Combine(to,f),manifest,(i,c,b,j)=>{
                    j.Poll();lock(data){data.Position=c.Start;Util.ReadAll(data,b,c.Length);}
                },full?job.Range(7,100):job.Range(0,7),2);
            }
        }
    }
    static void Text(string dir,string name,string value){
        var b=Util.Utf8.GetBytes(value);
        SourceSet.Store(dir,name,b,Util.Sha(b));
    }
    internal static string Build(string dest,string home,string self,Job job,bool? expectedLocal=null){
        Util.CheckDir(dest);Util.Require(Path.GetFileName(dest)==Label&&Choose(dest)==dest,"只接受专属版本目录。");
        var local=SourceSet.Chosen(home,expectedLocal);
        var root=Path.Combine(dest,SourceSet.LocalName);var apple=Path.Combine(root,SourceSet.SystemDir);
        var drivers=Path.Combine(root,SourceSet.PartsDir);
        Util.Require(!String.Equals(root,local,StringComparison.OrdinalIgnoreCase)&&
         !Path.GetFullPath(self).StartsWith(dest+"\\",StringComparison.OrdinalIgnoreCase),"已在离线目录中。使用首页的离线核验即可。");
        Util.CheckDir(root);Util.CheckDir(apple);Util.CheckDir(drivers);RequireOwned(dest);
        long space=Apple.PackageBytes+Apple.RecoveryBytes+124L*1048576-Have(apple,Apple.FullFile,Apple.PackageBytes)-Have(apple,Apple.DmgFile,Apple.RecoveryBytes);
        Util.Space(dest,space);job.Poll();
        if(!Directory.Exists(dest)){
            Directory.CreateDirectory(dest);Util.CheckDir(dest);
            Util.Require(!Directory.EnumerateFileSystemEntries(dest).Any(),"目录刚被其他任务使用，已停止。");
            Util.Text(Path.Combine(dest,Mark),Ticket);
        }
        RequireOwned(dest);Directory.CreateDirectory(apple);Directory.CreateDirectory(drivers);
        Util.CheckDir(apple);Util.CheckDir(drivers);
        var runtime=File.Exists(Path.Combine(dest,Pin.Name))?SourceSet.Archive(dest,job.Range(0,2)):SourceSet.Archive(home,job.Range(0,2),local!=null);
        SourceSet.Store(dest,Pin.Name,runtime,Pin.Digest);
        var expected=FixedGroup.All();
        job.Say(2,"准备 14 组完整驱动，可用于其他目标机。");
        var summary=new List<string>();int n=0;
        foreach(var group in expected){
            job.Poll();var part=job.Range(2+n*8/expected.Count,2+(n+1)*8/expected.Count);
            if(local!=null){
                var data=group.Read(Path.Combine(local,SourceSet.PartsDir),part);
                SourceSet.Store(drivers,group.Name,data,group.Hash);
            }else GitFetch.Download(drivers,group.Label,group.Urls,group.Size,group.Hash,group.Raw,part);
            summary.Add(group.Hash+"  N24Offline/Components/"+group.Name);
            n++;job.Say(2+n*8/expected.Count,group.Label+" 已核验    "+n+" / "+expected.Count);
        }
        RequireOwned(dest);job.Say(10,"按固定版本准备 Apple 原件。中断后请再次选择同一位置。");
        if(local==null)Apple.Acquire(apple,true,job.Range(10,98));
        else CopyApple(Path.Combine(local,SourceSet.SystemDir),apple,job.Range(10,98));
        job.Poll();RequireOwned(dest);
        summary.Add(Apple.RecoveryDigest+"  N24Offline/Apple-24H350/"+Apple.ListFile);
        summary.Add(Apple.DmgSha+"  N24Offline/Apple-24H350/"+Apple.DmgFile);
        summary.Add(Apple.FullSha+"  N24Offline/Apple-24H350/"+Apple.FullFile);
        Text(dest,"SHA256-OFFLINE.txt",String.Join("\n",summary)+"\n");
        var files=ReleaseInstaller.UnpackBytes(runtime);
        foreach(string item in new[]{"Collect.exe","docs/Guide.txt"}){
            var data=files[item];SourceSet.Store(dest,item=="Collect.exe"?item:"Guide-zh-CN.txt",data,Util.Sha(data));
        }
        Text(dest,"先读我.txt","\uFEFFNAVI 24 · "+Pin.Version+" 离线准备包\r\n\r\n请将整个目录带到目标 Windows 电脑，打开 Navi24-Launcher.exe。先读中文指南并备份，使用“安装前体检”核对硬件。仅在具备相应授权时使用。\r\n请勿把 Apple 文件、驱动包、机器身份或个人报告上传到公共仓库。安装阶段仍可能联网。\r\n");
        Util.NoLink(self);byte[] bin;
        using(var f=Util.Read(self)){Util.Require(f.Length>=120000&&f.Length<=2000000,"启动器大小异常。");bin=Util.Bytes(f,(int)f.Length);}
        Util.Require(bin[0]=='M'&&bin[1]=='Z',"启动器格式错误。");
        job.Poll();RequireOwned(dest);SourceSet.Store(dest,LauncherName,bin,Util.Sha(bin));
        job.Say(100,"离线包已完成。请把整个 "+Label+" 文件夹带到目标电脑。");return dest;
    }
 }
}
