using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using System.Collections.Generic;
using System.Threading;

namespace TwinBoot {
 // This provider contains no Clear, Delete, Resize, physical writes, generic command
 // evaluator, BIOS or BCD methods. It accepts only validated fixed-size plans.
 internal sealed class SataStorage:ISataActions {
    const string Ns=@"root\Microsoft\Windows\Storage";
    readonly HashSet<Guid> created=new HashSet<Guid>();
    readonly HashSet<Guid> formatted=new HashSet<Guid>();
    public SataPlan Scan(){return SataBind.Current();}
    static string Str(ManagementBaseObject x,string k){return Convert.ToString(x[k]).Trim().TrimEnd('\0');}
    static bool No(ManagementBaseObject x,string k){return String.Equals(Str(x,k),"False",StringComparison.OrdinalIgnoreCase);}
    static ManagementObject One(string query){
        using(var wmi=new ManagementObjectSearcher(Ns,query))
        using(var rows=wmi.Get()){
            ManagementObject answer=null;
            foreach(ManagementObject row in rows){
                using(row){
                    Util.Require(answer==null,"Windows 存储对象出现多个匹配。");
                    answer=new ManagementObject(row.Scope,new ManagementPath(row.Path.Path),null);
                }
            }
            Util.Require(answer!=null,"未找到指定的存储对象。");answer.Get();return answer;
        }
    }
    static ManagementObject DiskObject(SataPlan p){
        var t=p.Target;
        var o=One("SELECT * FROM MSFT_Disk WHERE Number="+t.Number);
        string key=Util.Sha(Util.Utf8.GetBytes(Str(o,"Path")+"\n"+Str(o,"UniqueId")));
        Util.Require(t.Key==key && !String.IsNullOrEmpty(Str(o,"Path"))&&Str(o,"UniqueId")!="" && Str(o,"BusType")=="11" &&
            Str(o,"Size")==t.Bytes.ToString()&&Str(o,"Number")==t.Number.ToString()&&No(o,"IsBoot")&&No(o,"IsSystem")&&No(o,"IsOffline")&&No(o,"IsReadOnly")&&No(o,"IsClustered")&&Str(o,"HealthStatus")=="0"&&Str(o,"PartitionStyle")==t.Style.ToString()&&Str(o,"NumberOfPartitions")==t.Parts.Count.ToString(),"磁盘在操作前已变化。");
        if(t.Style==2)Util.Require(Guid.Parse(Str(o,"Guid"))==t.DiskId,"GPT 唯一标识不匹配。");
        return o;
    }
    static ManagementObject Partition(SataPlan p,Part x){
        var o=One("SELECT * FROM MSFT_Partition WHERE DiskNumber="+p.Target.Number+" AND PartitionNumber="+x.Number);
        Util.Require(Str(o,"DiskNumber")==p.Target.Number.ToString()&&Str(o,"PartitionNumber")==x.Number.ToString()&&Str(o,"Size")==x.Bytes.ToString()&&Str(o,"Offset")==x.Offset.ToString()&&
            Guid.Parse(Str(o,"Guid"))==x.GptId&&Guid.Parse(Str(o,"GptType")).ToString("D")==x.GptType&&No(o,"IsBoot")&&No(o,"IsSystem")&&No(o,"IsReadOnly")&&No(o,"IsHidden"),"该分区并非预期的新建分区。");return o;
    }
    static ManagementObject Associated(ManagementObject part){
        // Resolve the volume from the verified partition, never from a drive letter.
        var q="ASSOCIATORS OF {"+part.Path.RelativePath+"} WHERE AssocClass=MSFT_PartitionToVolume ResultClass=MSFT_Volume";
        return One(q);
    }
    static void Invoke(ManagementObject obj,string name,params object[] pairs){
        SataBind.RequireAdmin();
        StorageContract.CheckArgs(obj.ClassPath.ClassName,name,pairs);
        using(var input=obj.GetMethodParameters(name)){
            for(int i=0;i<pairs.Length;i+=2)input[(string)pairs[i]]=pairs[i+1];
            using(var output=obj.InvokeMethod(name,input,new InvokeMethodOptions{Timeout=TimeSpan.FromMinutes(3)})){
                Util.Require(output!=null&&output["ReturnValue"]!=null,"存储接口未确认结果，停止。");
                uint code=Convert.ToUInt32(output["ReturnValue"]);
                Util.Require(code==0,"存储操作 "+name+" 返回 "+code+"。已停止，保留现有布局。请勿清盘或改用 Windows 盘。");
            }
        }
    }
    static void WaitFor(Func<bool> match,string step){
        for(int n=0;n<30;n++){
            Thread.Sleep(n==0?450:600);
            try{if(match())return;}catch(InvalidDataException){}catch(ManagementException){}catch(IOException){}
        }
        throw new InvalidDataException("等待 "+step+" 超时。不会重复分区或格式化，请检查磁盘管理中的实际结果。");
    }
    public void Initialize(SataPlan p){
        SataBind.RequireAdmin();Util.Require(p.Empty&&p.Target.Style==0&&p.Target.Parts.Count==0,"仅初始化 RAW 空盘。");
        p.Unchanged(Scan());
        using(var d=DiskObject(p))Invoke(d,"Initialize","PartitionStyle",(ushort)2);
        WaitFor(()=>{var n=Scan();p.ValidateNext(n,0);return true;},"GPT 初始化");
        Thread.Sleep(900);p.ValidateNext(Scan(),0);
    }
    public void Add(SataPlan p,int stage,long off,long length,string type){
        SataBind.RequireAdmin();p.Unchanged(Scan());
        Util.Require(p.Target.Style==2 && !p.Activated && !p.Complete && (
            (stage==1&&p.Empty&&off==SataPlan.BootOffset&&length==SataPlan.BootSize&&type==SataPlan.Data)||
            (stage==2&&p.Loader!=null&&created.Contains(p.Loader.GptId)&&p.Setup==null&&off==SataPlan.SetupOffset&&length==SataPlan.SetupSize&&type==SataPlan.Data)||
            (stage==3&&p.Setup!=null&&created.Contains(p.Setup.GptId)&&off==SataPlan.OsOffset&&length==p.OsSize&&type==SataPlan.Apple)),"不允许创建计划外分区。");
        using(var disk=DiskObject(p))Invoke(disk,"CreatePartition","Size",(ulong)length,"Offset",(ulong)off,"AssignDriveLetter",false,"GptType","{"+type+"}");
        WaitFor(()=>{var n=Scan();p.ValidateNext(n,stage);return true;},"新分区");
        var next=Scan();p.ValidateNext(next,stage);
        var part=next.Target.Parts.Single(x=>x.Offset==off);
        Util.Require(created.Add(part.GptId),"发现重复的分区标识。");
    }
    public void FormatFresh(SataPlan p,Part x,string label){
        SataBind.RequireAdmin();p.Unchanged(Scan());
        Util.Require(created.Contains(x.GptId)&&!formatted.Contains(x.GptId)&&x.GptType==SataPlan.Data&&!x.Protected&&
         ((x==p.Loader&&x.Bytes==SataPlan.BootSize&&label==SataPlan.BootLabel)||(x==p.Setup&&x.Bytes==SataPlan.SetupSize&&label==SataPlan.TargetLabel)),"拒绝格式化任何已有分区或超出计划的卷。");
        string volume=null;
        WaitFor(()=>{
            using(var part=Partition(p,x))using(var vol=Associated(part)){
                volume=Str(vol,"Path");return !String.IsNullOrEmpty(volume);
            }
        },"新卷枚举");
        p.Unchanged(Scan());
        using(var obj=Partition(p,x))using(var v=Associated(obj)){
            var format=Str(v,"FileSystem").ToUpperInvariant();
            Util.Require((format==""||format=="RAW"||format=="UNKNOWN")&&Str(v,"FileSystemLabel")==""&&volume==Str(v,"Path")&&volume.StartsWith(@"\\?\Volume{",StringComparison.OrdinalIgnoreCase)&&
                !String.Equals(volume,SataBind.Volume(Path.GetPathRoot(Environment.SystemDirectory)),StringComparison.OrdinalIgnoreCase),"卷已有内容或枚举身份不确定，拒绝格式化。");
            var paths=obj["AccessPaths"] as string[];
            Util.Require(paths!=null&&paths.Any(k=>String.Equals(k,volume,StringComparison.OrdinalIgnoreCase)),"新卷挂载关系不匹配。");
            p.Unchanged(Scan());formatted.Add(x.GptId);
            Invoke(v,"Format","FileSystem","FAT32","FileSystemLabel",label,"AllocationUnitSize",(uint)(x==p.Loader?4096:16384),"Full",false,"Force",false);
        }
        WaitFor(()=>{using(var o=Partition(p,x))using(var v=Associated(o))return Str(v,"FileSystem")=="FAT32"&&Str(v,"FileSystemLabel")==label;},"FAT32 挂载");
        var follow=Scan();p.Unchanged(follow);
        if(String.IsNullOrEmpty(follow.Target.Parts.Single(r=>r.GptId==x.GptId).Letter)){
            using(var o=Partition(p,x))Invoke(o,"AddAccessPath","AssignDriveLetter",true);
        }
        WaitFor(()=>{var n=Scan();p.Unchanged(n);var q=n.Target.Parts.Single(r=>r.GptId==x.GptId);return !String.IsNullOrEmpty(q.Letter)&&q.Fs=="FAT32"&&new DriveInfo(q.Letter).VolumeLabel==label;},"系统自动分配盘符");
    }
    public void Mark(SataPlan p){
        SataBind.RequireAdmin();p.Unchanged(Scan());SataBind.VolumeCheck(p);
        Util.Require(created.Count==3&&formatted.Count==2&&created.Contains(p.SystemArea.GptId)&&formatted.Contains(p.Loader.GptId)&&formatted.Contains(p.Setup.GptId),"无权标记未由本次会话创建的布局。");
        foreach(string root in new[]{p.StageRoot,p.LoaderRoot}) {
            Util.Require(Directory.EnumerateFileSystemEntries(root).All(SataBind.SystemFile),"刚创建的卷已有其他文件，停止。");
        }
        foreach(string root in new[]{p.StageRoot,p.LoaderRoot}) {
            p.Unchanged(Scan());SataBind.VolumeCheck(p);
            Util.Text(Path.Combine(root,SataPlan.Stamp),p.Receipt());SataBind.VerifyNote(root,p);
        }
    }
    // Change the type of the checked 512 MiB staging volume once, only after file readback.
    public void Activate(SataPlan p,Action review){
        SataBind.RequireAdmin();p.Unchanged(SataBind.Reopen(p.LayoutKey));review();
        var z=SataBind.Reopen(p.LayoutKey);p.Unchanged(z);
        Util.Require(z.Loader.GptType==SataPlan.Data && z.Loader.Bytes==SataPlan.BootSize && z.Loader.Offset==SataPlan.BootOffset&&z.LoaderRoot==p.LoaderRoot,"拒绝更改不属于本任务的分区。");
        using(var part=Partition(z,z.Loader))using(var vol=Associated(part)){
            Util.Require(Str(vol,"FileSystem")=="FAT32"&&Str(vol,"FileSystemLabel")==SataPlan.BootLabel&&
               String.Equals(Str(vol,"Path"),SataBind.Volume(z.LoaderRoot),StringComparison.OrdinalIgnoreCase),"引导卷标识发生变化。");
            z.Unchanged(Scan());
            Invoke(part,"SetAttributes","GptType","{"+SataPlan.Esp+"}");
        }
        WaitFor(()=>{var n=Scan();p.SamePhysical(n);return n.Activated&&n.Complete&&n.Receipt()==p.Receipt();},"EFI 类型回读");
    }
 }
}
