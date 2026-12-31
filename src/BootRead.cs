using System;
using System.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Diagnostics;
namespace TwinBoot {
    internal sealed class BootRecord {
        public ushort Id;
        public string Path;
        public Guid Partition;
        public ulong Number,StartLba,Sectors;
        public bool Active;
        public string Fingerprint;
        public static BootRecord Parse(ushort number,byte[] data) {
            if(data==null||data.Length<12||data.Length>65536)return null;
            uint attr=BitConverter.ToUInt32(data,0);
            int length=BitConverter.ToUInt16(data,4),off=6;
            while(off+1<data.Length&&BitConverter.ToUInt16(data,off)!=0)off+=2;
            off+=2;
            if(off+length>data.Length || length<4)return null;
            int end=off+length;
            var record=new BootRecord{Id=number,Path="",Active=(attr&1)!=0&&(attr&0x1f00)==0,Fingerprint=Util.Sha(data)};
            bool done=false;
            while(off+4<=end) {
                int size=BitConverter.ToUInt16(data,off+2);
                if(size<4||off+size>end)return null;
                byte type=data[off],sub=data[off+1];
                if(type==127){
                    if(sub!=255||size!=4||off+size!=end)return null;
                    done=true;break;
                }
                if(type==4&&sub==1){
                    if(size!=42||record.Partition!=Guid.Empty||data[off+40]!=2||data[off+41]!=2)return null;
                    var g=new byte[16];Buffer.BlockCopy(data,off+24,g,0,16);
                    record.Partition=new Guid(g);if(record.Partition==Guid.Empty)return null;
                    record.Number=BitConverter.ToUInt32(data,off+4);
                    record.StartLba=BitConverter.ToUInt64(data,off+8);
                    record.Sectors=BitConverter.ToUInt64(data,off+16);
                }else if(type==4&&sub==4){
                    if(record.Partition==Guid.Empty || size<6 || size%2!=0 || BitConverter.ToUInt16(data,off+size-2)!=0)return null;
                    record.Path+=Encoding.Unicode.GetString(data,off+4,size-6);
                    if(record.Path.IndexOf('\0')>=0||record.Path.Contains(".."))return null;
                }else if(type==4||record.Partition!=Guid.Empty||type==5)return null;
                off+=size;
            }
            if(!done||record.Partition==Guid.Empty||record.Number==0||record.Sectors==0||record.StartLba==0)return null;
            record.Path=record.Path.Replace('/','\\').ToUpperInvariant();
            return record;
        }
        public bool Matches(Disk d){
            return Active && d.Checked && !d.Locked && (d.Sector==512||d.Sector==4096) && d.Parts.Count(p=>p.Type=="EFI")==1 &&
              d.Parts.Any(p=>p.Type=="EFI"&&p.GptId==Partition&&p.Number==(long)Number&&p.Offset>0&&p.Bytes>0&&
                p.Offset%d.Sector==0 && p.Bytes%d.Sector==0 && (ulong)(p.Offset/d.Sector)==StartLba&&(ulong)(p.Bytes/d.Sector)==Sectors);
        }
    }
    internal sealed class SwitchPlan {
        public BootRecord Mac,Win;
        public Disk Sata,Windows;
        public bool Pending;
        public string OrderDigest;
        public static SwitchPlan Resolve(List<Disk> disks,byte[] order,byte[] current,byte[] next,Func<ushort,byte[]> get,Func<Disk,bool> prepared=null){
            Util.Require(order!=null && order.Length>=4 && order.Length<=512 && order.Length%2==0 && current!=null && current.Length==2,"缺少可验证的 UEFI 启动顺序或当前启动记录。");
            var sata=disks.Where(d=>d.Checked&&SataPlan.Model(d)&&!d.Boot&&!d.System&&!d.Locked&&(d.Parts.Any(p=>p.Type=="APFS")||(prepared!=null&&prepared(d)))).ToList();
            var pm=disks.Where(d=>d.Checked&&d.Bus=="NVMe"&&d.IsPm&&d.Boot&&d.System).ToList();
            Util.Require(sata.Count==1&&pm.Count==1,"需要已装好 macOS 或已完成直装准备的 1 TB 870 EVO SATA，以及当前启动的 PM9A1 Windows 盘。未改动启动设置。");
            Util.Require(disks.SelectMany(d=>d.Parts).Where(p=>p.Type=="EFI"&&p.GptId!=Guid.Empty).GroupBy(p=>p.GptId).All(g=>g.Count()==1),"存在重复 EFI 分区标识，请先排查克隆盘。");
            var seen=new HashSet<ushort>();var matches=new List<BootRecord>();BootRecord win=null;
            for(int k=0;k<order.Length;k+=2) {
                ushort id=BitConverter.ToUInt16(order,k);
                Util.Require(seen.Add(id),"启动顺序中有重复条目。");
                var rec=BootRecord.Parse(id,get(id));
                if(k==0){
                    Util.Require(rec!=null&&rec.Matches(pm[0])&&rec.Path==@"\EFI\MICROSOFT\BOOT\BOOTMGFW.EFI"&&rec.Id==BitConverter.ToUInt16(current,0),
                         "固件第一项和本次启动项必须同为 PM9A1 上的 Windows Boot Manager。请先用 F12 核对。");
                    win=rec;
                }
                if(rec!=null && rec.Matches(sata[0]) && (rec.Path==@"\EFI\BOOT\BOOTX64.EFI" || rec.Path=="" ||
                   rec.Path==@"\EFI\N24B\OPENCORE.EFI"||rec.Path==@"\EFI\N24R\OPENCORE.EFI"||rec.Path==@"\EFI\N24W\OPENCORE.EFI"||rec.Path==@"\EFI\N24F\OPENCORE.EFI"||rec.Path==@"\EFI\N24T\OPENCORE.EFI"||rec.Path==@"\EFI\OC\OPENCORE.EFI"||
                   new[]{"S","M","C","L","K","H","V","G","E","D","P","N","J","Y","I","O","Q","U","X","Z"}.Any(profileKey=>rec.Path==@"\EFI\N24"+profileKey+@"\OPENCORE.EFI")))
                    matches.Add(rec);
            }
            var core=matches.Where(x=>x.Path==@"\EFI\BOOT\BOOTX64.EFI").ToList();
            if(core.Count==1)matches=core;
            Util.Require(matches.Count==1,"没有找到唯一的 870 EVO 引导项。请使用技嘉 F12 菜单，选择 870 EVO 的 UEFI 项。程序不创建或重排固件项。");
            Util.Require(next==null || (next.Length==2&&BitConverter.ToUInt16(next,0)==matches[0].Id),"已有其他一次性启动任务，保留原任务并停止。");
            return new SwitchPlan{Mac=matches[0],Win=win,OrderDigest=Util.Sha(order),Sata=sata[0],Windows=pm[0],Pending=next!=null};
        }
        public bool Same(SwitchPlan p){
            return p!=null&&OrderDigest==p.OrderDigest&&Pending==p.Pending&&Mac.Id==p.Mac.Id&&Win.Id==p.Win.Id&&Mac.Fingerprint==p.Mac.Fingerprint&&Win.Fingerprint==p.Win.Fingerprint&&
            Sata.Number==p.Sata.Number && Windows.Number==p.Windows.Number && Sata.Key==p.Sata.Key && Windows.Key==p.Windows.Key;
        }
    }
    internal static class BootRead {
        const string Namespace="{8BE4DF61-93CA-11D2-AA0D-00E098032B8C}";
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)] static extern uint GetFirmwareEnvironmentVariableExW(string k,string ns,byte[] b,uint n,out uint attr);
        [StructLayout(LayoutKind.Sequential)]struct Priv {public uint count,low,high,flags;}
        [StructLayout(LayoutKind.Sequential)]struct Luid {public uint low,high;}
        [DllImport("advapi32.dll",SetLastError=true)]static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
        [DllImport("advapi32.dll",SetLastError=true,CharSet=CharSet.Unicode)]static extern bool LookupPrivilegeValue(string server,string name,out Luid result);
        [DllImport("advapi32.dll",SetLastError=true)]static extern bool AdjustTokenPrivileges(IntPtr token,bool disable,ref Priv val,uint len,IntPtr prev,IntPtr written);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
        internal static void FirmwareAccess() {
            IntPtr token;
            Util.Require(OpenProcessToken(Process.GetCurrentProcess().Handle,40,out token),"无法打开当前进程的访问令牌。");
            try{
                Luid a;
                Util.Require(LookupPrivilegeValue(null,"SeSystemEnvironmentPrivilege",out a),"当前 Windows 不支持固件访问。");
                var p=new Priv{count=1,low=a.low,high=a.high,flags=2};
                Util.Require(AdjustTokenPrivileges(token,false,ref p,0,IntPtr.Zero,IntPtr.Zero) && Marshal.GetLastWin32Error()==0,"当前进程没有读取固件启动记录所需的权限。");
            }finally{CloseHandle(token);}
        }
        internal static byte[] Get(string name){
            uint attr;byte[] raw=new byte[65536];
            uint n=GetFirmwareEnvironmentVariableExW(name,Namespace,raw,(uint)raw.Length,out attr);
            if(n==0){
                int err=Marshal.GetLastWin32Error();
                if(err==203 && name!="BootOrder"&&name!="BootCurrent")return null;
                throw new InvalidDataException("无法读取 UEFI（错误 "+err+"）。使用主板 F12 启动菜单。");
            }
            return raw.Take((int)n).ToArray();
        }
        internal static SwitchPlan Read(){
            var disks=Inventory.Storage();
            return SwitchPlan.Resolve(disks,Get("BootOrder"),Get("BootCurrent"),Get("BootNext"),i=>Get("Boot"+i.ToString("X4")),d=>{
                var p=SataPlan.Read(disks);
                if(d!=p.Target||!p.Complete||!p.Activated)return false;
                SataBind.Preflight();SataReview.ActiveStamp(p);
                return true;
            });
        }
        // One read-only path shared by the launcher and switcher. The caller
        // injects the source so QA never needs firmware access or elevation.
        internal static string Preview(Func<SwitchPlan> source){
            var first=source();
            Util.Require(first!=null&&first.Same(source()),"磁盘或两次读取的固件记录不同，请关闭后重试。");
            string path=first.Mac.Path,route=path==@"\EFI\BOOT\BOOTX64.EFI"?"常规 SATA 菜单":
                path==""?"整分区的默认 UEFI 路径，需用 F12 实测":"直达 OpenCore，首层首选项可能不生效";
            return "两次读取一致。只读检查没有修改固件，也不会重启。\n\n"+
              "Windows 盘    PM9A1    Boot"+first.Win.Id.ToString("X4")+"    当前并且默认\n"+
              "macOS 盘    870 EVO    Boot"+first.Mac.Id.ToString("X4")+"    "+route+"\n"+
              (first.Pending?"已存在指向这块 SATA 的一次性任务。本次保持不变。":"尚未安排一次性启动。")+
              "\n\n请保存工作并保管好 BitLocker 恢复密钥。实际切换需运行进入macos.exe 并再次确认。"+
              "这里只验证现有记录，仍需实测固件启动和系统回切。";
        }
    }
}
