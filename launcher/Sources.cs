using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;

namespace TwinBoot {
 // The network and all local input parsing stay in the ordinary user's process.
 // No disk number, storage provider or launchable file is taken from a local list.
 internal sealed class FixedGroup {
    internal string Label,Hash;
    internal string[] Urls;
    internal long Size;
    internal bool Raw;
    internal string Name{get{return Hash+".blob";}}
    public static List<FixedGroup> All(){
        var groups=new List<FixedGroup>();
        foreach(string line in Util.Utf8.GetString(Util.Resource("Pins")).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
            if(!line.StartsWith("G\t"))continue;
            var a=line.Split('\t');long n;
            Util.Require(a.Length==7&&Regex.IsMatch(a[3],@"\A[a-f0-9]{64}\z")&&(a[6]=="zip"||a[6]=="raw"),"驱动版本清单有误。");
            Util.Require(Int64.TryParse(a[2],out n)&&n>=128&&n<33554432,"组件大小无效。");
            groups.Add(new FixedGroup{Label=a[1],Size=n,Hash=a[3],Urls=new[]{a[5],a[4]},Raw=a[6]=="raw"});
        }
        Util.Require(groups.Count==16&&groups.Sum(t=>t.Size)==44781251L&&groups.Select(t=>t.Hash).Distinct().Count()==groups.Count,"组件版本或数量有误。");
        return groups;
    }
    internal bool Needed(Hardware h,BoardFit fit=null){
        if(h==null)return true;
        switch(Label){
            case "AirportRTW":return h.Wifi&&h.Exact&&(fit==null||fit.Wifi);
            case "RealtekBluetoothFirmware":case "BrcmPatchRAM":return BoardFit.CanBt(h)&&(fit==null||fit.Bt);
            case DriverRules.Lan:case DriverRules.Old:return h.Lan;
            case "AppleALC":return h.Audio&&(fit==null||fit.AudioId!=0);
            default:return true;
        }
    }
    internal byte[] Read(string folder,Job job){
        job.Poll();
        if(folder==null)return GitFetch.Memory(Label,Urls,Size,Hash,Raw,job);
        string file=Path.Combine(folder,Name);
        Util.CheckDir(folder);Util.NoLink(file);
        Util.Require(File.Exists(file)&&new FileInfo(file).Length==Size,"离线组件缺失或长度不符 · "+Label);
        byte[] bytes;
        using(var input=Util.Read(file)){Util.Require(input.Length==Size,"离线组件大小改变。");bytes=Util.Bytes(input,(int)Size);}
        Util.Require(Util.Sha(bytes)==Hash,"离线组件摘要错误 · "+Label+"。请重新准备完整资料。");
        return bytes;
    }
 }
 internal sealed class SourceSet:IDisposable {
    public const string LocalName="N24Offline", SystemDir="Apple-24H350", PartsDir="Components";
    internal byte[] Runtime;
    internal BoardFit Preference;
    internal string Local;
    internal string Key,Settings;
    internal readonly Dictionary<string,byte[]> Drivers=new Dictionary<string,byte[]>(StringComparer.Ordinal);
    readonly List<FileStream> held=new List<FileStream>();
    internal static string Home{get{return AppDomain.CurrentDomain.BaseDirectory;}}
    internal static string Offline(string home){
        string sibling=Path.Combine(home,LocalName);
        Util.NoLink(sibling);
        Util.Require(!File.Exists(sibling),"发现名为 N24Offline 的文件，请核对完整离线目录。");
        if(!Directory.Exists(sibling))return null;
        Util.CheckDir(sibling);return sibling;
    }
    internal static string Chosen(string home,bool? expect){
        string local=Offline(home);
        Util.Require(!expect.HasValue||expect.Value==(local!=null),"离线资料位置变化，已停止。请重新打开页面确认来源。");
        return local;
    }
    internal void ConfirmLocation(){
        Util.Require(String.Equals(Offline(Home),Local,StringComparison.OrdinalIgnoreCase),"预检后离线目录已变化。请返回首页重新确认来源。");
    }
    internal static byte[] Archive(string home,Job j,bool requireLocal=false){
        var file=Path.Combine(home,Pin.Name);Util.NoLink(file);
        byte[] raw;
        if(File.Exists(file)){
            j.Say(0,"验证启动器旁的 "+Pin.Name);
            using(var f=Util.Read(file)){
                Util.Require(f.Length==Pin.Bytes,"本地运行包大小不符，请使用与启动器同版本的原件。");
                raw=Util.Bytes(f,(int)Pin.Bytes);
            }
        }else{
            Util.Require(!requireLocal&&Offline(home)==null,"检测到离线目录，却缺少 "+Pin.Name+"。请把三项配套资料放在一起。");
            j.Say(0,"匿名连接 GitHub，核对运行包。");
            raw=GitFetch.Memory("双盘引导助手 "+Pin.Version,ReleaseInstaller.Urls,Pin.Bytes,Pin.Digest,false,j);
        }
        ReleaseInstaller.UnpackBytes(raw);j.Say(100,"运行包已核验。");return raw;
    }
    // Keep verified Apple originals open read-only until provisioning completes.
    FileStream Hold(string dir,string name,long size){
        var p=Path.Combine(dir,name);Util.CheckDir(dir);Util.NoLink(p);
        Util.Require(File.Exists(p)&&new FileInfo(p).Length==size,"离线文件不完整 · "+name+"。请检查是否使用了 FAT32 介质，或重新复制。");
        var f=Util.Read(p);held.Add(f);Util.Require(f.Length==size,"文件大小已改变。");return f;
    }
    internal void CheckApple(string pack,Job j){
        string dir=Path.Combine(pack,SystemDir);Util.CheckDir(dir);
        var list=Hold(dir,Apple.ListFile,3352);var dmg=Hold(dir,Apple.DmgFile,Apple.RecoveryBytes);var pkg=Hold(dir,Apple.FullFile,Apple.PackageBytes);
        j.Say(0,"离线核验恢复签名、整包签名和全部分段。");
        Manifest.Recovery(Util.Bytes(list,3352),Apple.Modulus()).Verify(dmg,j.Range(0,6));
        Apple.Package().Verify(pkg,j.Range(6,100));
        j.Say(100,"完整包和恢复环境已逐段核验。");
    }
    internal void GetGroups(Hardware h,Job j){
        string where=Local==null?null:Path.Combine(Local,PartsDir);
        var groups=FixedGroup.All().Where(g=>Local!=null||g.Needed(h,Preference)).ToArray();
        int done=0;
        j.Say(0,(Local==null?"预取":"核验")+" "+groups.Length+" 组固定组件。");
        try{
            Parallel.ForEach(groups,new ParallelOptions{MaxDegreeOfParallelism=3,CancellationToken=j.Token},g=>{
                var r=g.Read(where,new Job{Token=j.Token,Guard=j.Guard});
                lock(Drivers){
                    Drivers.Add(g.Name,r);done++;
                    j.Say(done*100/groups.Length,g.Label+" 通过    "+done+" / "+groups.Length);
                }
            });
        }catch(AggregateException e){j.Poll();throw e.Flatten().InnerExceptions.First();}
    }
    internal void Check(string home,Hardware h,Job j,bool? expected=null){
        Local=Chosen(home,expected);
        Runtime=Archive(home,j.Range(0,6),Local!=null);
        GetGroups(h,j.Range(6,Local==null?73:14));
        if(Local==null)Apple.Probe(j.Range(73,100));else CheckApple(Local,j.Range(14,100));
        j.Poll();
    }
    // A separate, already validated new volume receives this cache. These
    // newly-created files are never executed here. The worker checks them again.
    internal void Seed(string kit,Job j,Action validate){
        j.Poll();validate();ConfirmLocation();Util.CheckDir(kit);
        Util.Require(!File.Exists(kit)&&Runtime!=null&&Util.Sha(Runtime)==Pin.Digest,"没有可复用的预检资料。");
        // On a newly formatted target the kit folder does not exist yet.
        Util.Require(Directory.Exists(Path.GetDirectoryName(kit)),"安装卷不可用。");
        j.Poll();validate();Directory.CreateDirectory(kit);Util.CheckDir(kit);
        validate();Store(kit,Pin.Name,Runtime,Pin.Digest);
        if(Local!=null){ConfirmLocation();return;}
        var folder=Path.Combine(kit,PartsDir);Util.CheckDir(folder);
        j.Poll();validate();Directory.CreateDirectory(folder);Util.CheckDir(folder);
        int n=0;
        foreach(var pair in Drivers){
            j.Poll();validate();
            Store(folder,pair.Key,pair.Value,Path.GetFileNameWithoutExtension(pair.Key));
            j.Tick(++n*100/Drivers.Count,"复用预检的组件 "+n+" / "+Drivers.Count);
        }
        validate();ConfirmLocation();
    }
    internal static void Store(string root,string file,byte[] data,string digest){
        Util.Require(Path.GetFileName(file)==file&&!file.Contains(":")&&Util.Sha(data)==digest,"暂存材料校验有误。");
        string dest=Path.Combine(root,file);Util.CheckDir(root);Util.NoLink(dest);
        if(!File.Exists(dest)){
            var temp=dest+"."+Util.Id().Substring(0,10)+".new";
            Util.Save(temp,data);
            Util.Require(Util.ShaFile(temp)==digest,"新文件回读失败。");File.Move(temp,dest);
        }
        Util.Require(new FileInfo(dest).Length==data.Length&&Util.ShaFile(dest)==digest,"发现不同版本的同名文件 · "+file+"。已原样保留。");
    }
    public void Dispose(){foreach(var s in held)s.Dispose();held.Clear();Drivers.Clear();Runtime=null;}
 }
}
