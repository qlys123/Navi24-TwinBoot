using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;

namespace TwinBoot {
 // Only the Windows Storage provider performs provisioning. All decisions can be
 // exercised on in-memory snapshots with no drive letter or device handle.
 internal sealed class SataPlan {
    public const long MiB=1048576L, GiB=1024L*MiB;
    public const long BootOffset=256*MiB, BootSize=512*MiB;
    public const long SetupOffset=BootOffset+BootSize, SetupSize=24*GiB;
    public const long OsOffset=SetupOffset+SetupSize;
    public const string Data="ebd0a0a2-b9e5-4433-87c0-68b6b72699c7";
    public const string Esp="c12a7328-f81f-11d2-ba4b-00a0c93ec93b";
    public const string Msr="e3c9e316-0b5c-4db8-817d-f92df00215ae";
    public const string Apple="48465300-0000-11aa-aa11-00306543ecac";
    public const string Apfs="7c3457ef-0000-11aa-aa11-00306543ecac";
    public const string TargetLabel="NAVI24", BootLabel="N24EFI", Kit="N24Kit";
    public const string Stamp="N24DISK.TXT";
    public readonly Disk Target, Windows;
    public readonly Part Loader, Setup, SystemArea;
    internal static long SystemBytes(long capacity){return (capacity-OsOffset-256*MiB)/MiB*MiB;}
    public long OsSize {get{return SystemBytes(Target.Bytes);}}
    public string Challenge {get{return "SATA "+Target.Number+" 870";}}
    public string Fingerprint {get{return Util.Sha(Util.Utf8.GetBytes("N24/11\n"+Target.Key+"\n"+Target.Number+"\n"+Target.Bytes+"\n"+Target.Sector+"\n"+Windows.Key+"\n"+Windows.Number));}}
    public string LayoutKey {get{
        return Util.Sha(Util.Utf8.GetBytes(Fingerprint+"\n"+Target.DiskId+"\n"+String.Join("\n",Target.Parts.OrderBy(x=>x.Offset).Select(x=>x.GptId+" "+x.Number+" "+x.Offset+" "+x.Bytes+" "+x.GptType))));
    }}
    public string StageRoot {get{return Root(Setup);}}
    public string LoaderRoot {get{return Root(Loader);}}
    public bool Activated { get{return Loader!=null && Loader.GptType==Esp;} }
    public bool Empty {get{return !Target.Parts.Any(x=>x.GptType!=Msr);}}
    public bool Complete {get{return Loader!=null && Setup!=null && SystemArea!=null;}}
    static string Root(Part p){
        Util.Require(p!=null && Regex.IsMatch(p.Letter??"",@"^[A-Z]$") && !String.Equals(p.Letter,Path.GetPathRoot(Environment.SystemDirectory).Substring(0,1),StringComparison.OrdinalIgnoreCase),"没有取得安全的分区盘符。请等待自动挂载。");
        return p.Letter+@":\";
    }
    public string Receipt(){
        Util.Require(Complete,"空盘尚未完成布局，不能签收。");
        // Partition identifiers are local to this SATA. Never upload the receipt.
        return "N24-SATA-11\n"+Target.DiskId.ToString("D")+"\n"+Loader.GptId.ToString("D")+"\n"+Setup.GptId.ToString("D")+"\n"+SystemArea.GptId.ToString("D")+"\n"+Target.Bytes.ToString(CultureInfo.InvariantCulture)+"\n"+OsSize.ToString(CultureInfo.InvariantCulture)+"\n";
    }
    public static void CheckHardware(Hardware hw){
        hw.Validate();
        Util.Require(hw.CpuOK&&hw.Exact&&hw.GpuOK,"SATA 直装仅接受实测 5600XT 六核、技嘉 B550M X AORUS ELITE WIFI7 和唯一 RX 6500 XT。请核对型号和 Windows 显卡驱动。跨机请使用镜像模式。");
        Util.Require(hw.Cards[0].VRamMiB>=3900&&hw.Cards[0].VRamMiB<=4352,"请安装 Windows 显卡驱动，核实独显为 4 GB 版本后重试。");
    }
    static bool Id(Disk d){return d.Checked&&!d.Locked&&d.Sector==512&&Regex.IsMatch(d.Key??"","^[a-f0-9]{64}$")&&d.Number>=0&&d.Number<65536;}
    public static bool Model(Disk d){
        return d.Bus=="SATA" && d.Is1T && d.IsEvo && !d.IsPm && Regex.IsMatch(d.Model??"", @"(?i)^(?:(?:SAMSUNG[ _-]+)?(?:SSD[ _-]+)?870[ _-]+EVO[ _-]+1[ _-]*TB|(?:SAMSUNG[ _-]+)?MZ[ _-]?77E1T0[A-Z0-9_-]*)(?: ATA Device)?$");
    }
    public static SataPlan Read(List<Disk> disks){return ReadCore(disks,false);}
    // Existing APFS belongs to service inspection only. Provisioning always
    // enters through Read(), which continues to reject any APFS partition.
    internal static SataPlan Installed(List<Disk> disks){
        var p=ReadCore(disks,true);p.VerifyPrepared(true);return p;
    }
    static SataPlan ReadCore(List<Disk> disks,bool service){
        Util.Require(disks!=null&&disks.Count>=2 && disks.All(x=>x!=null && x.Checked&&x.Parts!=null)&&disks.Select(x=>x.Number).Distinct().Count()==disks.Count,"未取得唯一完整的存储信息。请确认磁盘管理服务和存储读取权限。");
        var win=disks.Where(d=>d.Boot||d.System).ToArray();
        Util.Require(win.Length==1 && win[0].Boot&&win[0].System && win[0].IsPm && win[0].Bus=="NVMe" && win[0].Style==2 && Id(win[0])&&win[0].Parts.Count(p=>p.GptType==Esp)==1,"要求 Windows 和唯一的 Windows EFI 位于当前 PM9A1 NVMe。未改变任何启动设置。");
        var all=disks.Where(Model).ToArray();
        Util.Require(all.Length==1,"未找到唯一的三星 870 EVO 1 TB 直连 SATA 盘。请核对铭牌、容量与 AHCI 接口。");
        var dsk=all[0];
        Util.Require(Id(dsk)&&dsk.Provisionable && !dsk.Boot && !dsk.System && !dsk.IsPm && dsk.Number!=win[0].Number && dsk.Key!=win[0].Key,
            "目标磁盘只读、离线、健康状态不明或属于 Windows。要求健康的 512 字节逻辑扇区 SATA 盘。");
        Util.Require(disks.Count(x=>x.Key==dsk.Key)==1&&disks.Count(x=>x.Key==win[0].Key)==1,"物理设备标识重复，拒绝按盘号猜测。");
        Util.Require(dsk.Style==0||dsk.Style==2,"仅接受未初始化的 RAW 新盘或无数据分区的 GPT 盘。不会转换 MBR 或清盘。");
        Util.Require((dsk.Style==0 && dsk.Parts.Count==0 && dsk.DiskId==Guid.Empty) || (dsk.Style==2 && dsk.DiskId!=Guid.Empty && disks.Count(d=>d.DiskId==dsk.DiskId)==1),"目标分区表信息异常或磁盘 GUID 重复。");
        var ids=disks.SelectMany(d=>d.Parts).Where(p=>p.GptId!=Guid.Empty).Select(p=>p.GptId).ToList();
        Util.Require(ids.Count==ids.Distinct().Count(),"发现重复分区 GUID。");
        return new SataPlan(dsk,win[0],service);
    }
    SataPlan(Disk d,Disk win,bool service){
        Windows=win;Target=d;
        Util.Require(d.Parts.Count<=4 && d.Parts.Select(x=>x.Number).Distinct().Count()==d.Parts.Count && d.Parts.Select(x=>x.Offset).Distinct().Count()==d.Parts.Count,"目标已有多余或重复的分区。");
        int msr=0;
        foreach(var p in d.Parts){
            Util.Require(p.Number>=1 && p.Number<=128 && p.GptId!=Guid.Empty && p.Offset>=17408 && p.Bytes>0 && p.Bytes<d.Bytes && p.Offset<=d.Bytes-p.Bytes,"分区地址、长度或标识无效。");
            if(p.GptType==Msr){
                Util.Require(++msr==1&&p.Offset+p.Bytes<=BootOffset&&p.Bytes<=128*MiB&&String.IsNullOrEmpty(p.Letter),"保留分区不符合预期。");
            }else if(p.Offset==BootOffset && p.Bytes==BootSize && (p.GptType==Data||p.GptType==Esp)){
                Util.Require(p.GptType==Esp||!p.Protected,"引导暂存区受保护。");Loader=p;
            }else if(p.Offset==SetupOffset && p.Bytes==SetupSize && p.GptType==Data&&!p.Protected)Setup=p;
            else if(p.Offset==OsOffset && p.Bytes==OsSize && (p.GptType==Apple||(service&&p.GptType==Apfs)) && String.IsNullOrEmpty(p.Letter))SystemArea=p;
            else throw new InvalidDataException("磁盘 "+d.Number+" 已有分区或布局不符合本版本。已有数据、EFI、APFS 均不清除、不缩容。");
        }
        Util.Require((Loader!=null||Setup==null)&&(Setup!=null||SystemArea==null)&&(!Activated||Complete),"已有布局不完整或不属于本次流程，禁止继续写入。");
        if(Loader!=null&&Setup!=null && !String.IsNullOrEmpty(Loader.Letter))Util.Require(Loader.Letter!=Setup.Letter,"两个分区意外共用盘符。");
    }
    public void Unchanged(SataPlan n){
        Util.Require(n!=null&&LayoutKey==n.LayoutKey && Fingerprint==n.Fingerprint && Target.Model==n.Target.Model && Target.Style==n.Target.Style,"硬盘、盘号或分区表已发生变化。已停止。");
    }
    public void SamePhysical(SataPlan n){
        Util.Require(n!=null&&Fingerprint==n.Fingerprint && Target.Model==n.Target.Model && (Target.DiskId==Guid.Empty || Target.DiskId==n.Target.DiskId),"物理盘身份有变化，操作停止。");
    }
    public void ValidateNext(SataPlan n,int stage){
        SamePhysical(n);
        Util.Require(n.Target.Style==2 && n.Target.DiskId!=Guid.Empty && !n.Activated,"不是预期的新 GPT 分区表。");
        foreach(var p in Target.Parts){
            Util.Require(n.Target.Parts.Count(x=>x.GptId==p.GptId&&x.Number==p.Number&&x.Offset==p.Offset&&x.Bytes==p.Bytes&&x.GptType==p.GptType)==1,"已有分区发生变化。");
        }
        Util.Require((stage==0 && n.Empty)||(stage==1&&n.Loader!=null&&n.Setup==null)||(stage==2&&n.Setup!=null&&n.SystemArea==null)||(stage==3&&n.Complete),"分区步骤与实际磁盘不一致。");
        if(stage>0)Util.Require(n.Target.Parts.Count==Target.Parts.Count+1,"发现非本次创建的分区。");
    }
    public void VerifyPrepared(bool active){
        Util.Require(Complete && Activated==active && Setup.Fs=="FAT32" && (active || Loader.Fs=="FAT32"),"SATA 的 EFI 或安装区尚未准备好。");
        string store=StageRoot;
        if(!active)Util.Require(LoaderRoot!=store,"安装与引导区不能相同。");
    }
    public string Description(){
        return "保护   "+Windows.Title+"\n目标   "+Target.Title+"\n"+
           (Empty?"空盘   ":"已识别专用布局   ")+(Target.Style==0?"RAW，新建 GPT":"GPT，保留系统保留区")+
           "\n独立引导   512 MiB      安装资料   24 GiB      系统预留   "+Util.Size(OsSize);
    }
 }
 internal interface ISataActions {
    SataPlan Scan();
    void Initialize(SataPlan p);
    void Add(SataPlan p,int stage,long offset,long size,string type);
    void FormatFresh(SataPlan p,Part part,string label);
    void Mark(SataPlan p);
 }
 internal static class SataProvision {
    public static SataPlan Execute(ISataActions provider,SataPlan chosen,string phrase,Action<string> status){
        Util.Require(phrase==chosen.Challenge,"确认短语与当前盘号不一致。");
        var p=provider.Scan();chosen.Unchanged(p);
        Util.Require(p.Empty,"目标已有分区。不会重新初始化或重复格式化。");
        if(p.Target.Style==0){
            status("初始化空白 870 EVO 的 GPT 分区表…");provider.Initialize(p);
            var next=provider.Scan();p.ValidateNext(next,0);p=next;
        }
        var sizes=new[]{SataPlan.BootSize,SataPlan.SetupSize,p.OsSize};
        var starts=new[]{SataPlan.BootOffset,SataPlan.SetupOffset,SataPlan.OsOffset};
        for(int k=0;k<3;k++){
            status(new[]{"新建 512 MiB 引导区…","新建 24 GiB FAT32 安装区…","为 APFS 新建独立的无文件系统分区…"}[k]);
            p.Unchanged(provider.Scan());
            provider.Add(p,k+1,starts[k],sizes[k],k==2?SataPlan.Apple:SataPlan.Data);
            var next=provider.Scan();p.ValidateNext(next,k+1);
            if(k<2){
                var fresh=k==0?next.Loader:next.Setup;
                Util.Require(fresh!=null&&!p.Target.Parts.Any(x=>x.GptId==fresh.GptId) && !fresh.Protected && fresh.GptType==SataPlan.Data,"只允许格式化刚刚创建的两个无文件系统小分区。");
                provider.FormatFresh(next,fresh,k==0?SataPlan.BootLabel:SataPlan.TargetLabel);
                var check=provider.Scan();next.Unchanged(check);
                Util.Require((k==0?check.Loader:check.Setup).Fs=="FAT32","新卷未能确认为 FAT32，停止。");next=check;
            }
            p=next;
        }
        p.Unchanged(provider.Scan());p.VerifyPrepared(false);provider.Mark(p);
        status("SATA 分区准备就绪。");return p;
    }
 }
}
