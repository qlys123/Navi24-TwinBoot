using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Management;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace TwinBoot {
 public sealed class Part {
    public int Number {get;set;}
    public long Bytes {get;set;}
    public string Type {get;set;}
    public bool Protected {get;set;}
    [ScriptIgnore] public string Letter,Fs;
    [ScriptIgnore] public string GptType;
    [ScriptIgnore] public long Offset;
    [ScriptIgnore] public Guid GptId;
 }
 public sealed class Disk {
    public int Number {get;set;}
    public string Model {get;set;}
    public string Bus {get;set;}
    public long Bytes {get;set;}
    public bool Boot {get;set;}
    public bool System {get;set;}
    public bool Locked {get;set;}
    public bool Checked {get;set;}
    public List<Part> Parts {get;set;}
    [ScriptIgnore] public string Key;
    [ScriptIgnore] public int Sector;
    [ScriptIgnore] public int Style=-1;
    [ScriptIgnore] public Guid DiskId;
    [ScriptIgnore] public bool Provisionable;
    public Disk(){ Parts=new List<Part>();Model=Bus=""; }
    [ScriptIgnore] public bool IsWindows {get{return Boot||System||Parts.Any(p=>p.Protected);}}
    [ScriptIgnore] public bool IsPm {get{return Regex.IsMatch(Model??"", @"PM\s*9A1|MZVL2|MZVL21|MZVL22",RegexOptions.IgnoreCase);}}
    [ScriptIgnore] public bool IsEvo {get{return Regex.IsMatch(Model??"", @"(?i)(?:\b870[\s_-]*EVO(?:[\s_-]*PLUS)?(?:\s*1\s*TB)?\b|MZ[-_ ]?77E1T0)") && !Regex.IsMatch(Model??"", @"(?i)\b(970|980|990|NVME|USB|QVO)\b");}}
    [ScriptIgnore] public bool Is1T {get{return Bytes>=990000000000L && Bytes<=1010000000000L;}}
    [ScriptIgnore] public bool Candidate {get{return Checked && Bus=="SATA" && !IsWindows && !Locked && !IsPm && IsEvo && Is1T && !Parts.Any(p=>p.Type=="EFI");}}
    [ScriptIgnore] public bool Thumb {get{return Checked && !Locked && !IsWindows && Bus=="USB" && !IsPm && !IsEvo && Parts.Count>0 && Parts.Count<=2 && Parts.All(p=>p.Type=="数据") && !String.IsNullOrEmpty(Key);}}
    [ScriptIgnore] public string Role {get{
        if(IsWindows || IsPm)return "保护 · "+(IsWindows?"Windows 启动或系统分区":"PM9A1 系列候选");
        if(!Checked)return "信息不全 · 禁止选用";
        if(Locked)return "离线或只读 · 排除";
        if(Parts.Any(p=>p.Type=="EFI"))return "已有 EFI · 保护";
        if(Candidate)return "SATA 候选 · "+(Parts.Count==0?"核对铭牌":"已有分区，先核对与备份");
        if(Bus=="USB")return "USB 外设 · 排除系统目标";
        if(Bus=="NVMe")return "NVMe · 保护";
        if(IsEvo || (Is1T && Bus=="SATA")) return "型号、容量或接口未齐 · 复核";
        return "其他磁盘 · 保护";
    }}
    [ScriptIgnore] public string Title {get{return "磁盘 "+Number+"  "+Model+"  ·  "+Bus+"  ·  "+Util.Size(Bytes);}}
    [ScriptIgnore] public string Layout {get{return Parts.Count==0?(Checked?"无已报告分区":"未取得分区表"):String.Join("   ",Parts.Select(p=>"P"+p.Number+" "+p.Type+" "+Util.Size(p.Bytes)+(p.Protected?"（保护）":"")));}}
 }
 public sealed class Card {
    public string Name {get;set;}
    public string Id {get;set;}
    public int VRamMiB {get;set;}
    [ScriptIgnore] public bool IsNavi24 {get{return Regex.IsMatch(Id??"", @"^1002:743F\b",RegexOptions.IgnoreCase);}}
    [ScriptIgnore] public bool Target {get{return IsNavi24 && Regex.IsMatch(Name??"", @"(?i)\b6500\s*XT\b") && (VRamMiB==0 || (VRamMiB>=3900 && VRamMiB<=4352));}}
 }
 public sealed class UsbPort {
    public string Controller {get;set;}
    public int Port {get;set;}
    public string Device {get;set;}
    public int Kind {get;set;}
    public bool Selected {get;set;}
    public int Input {get;set;}
    [ScriptIgnore] public string Location {get{return Controller+"  /  "+Port;}}
 }
 public sealed class Hardware {
    public string Schema {get;set;}
    public string Cpu {get;set;}
    public int Cores {get;set;}
    public int Threads {get;set;}
    public string Brand {get;set;}
    public string Board {get;set;}
    public string Revision {get;set;}
    public string Cable {get;set;}
    public string GpuMaker {get;set;}
    // Transient readiness hints only. Never accept them from imported JSON.
    // Only a locally observed 8125 on this Gigabyte board is eligible. Never
    // store a PCI route in JSON, take one from the CLI or assume a slot number.
    internal string LanLocation="";
    internal int BluetoothInput;
    public bool InputUnsafe {get;set;}
    internal string BuiltInPath {get{
        if(!Exact||!Lan||Devices.Count(n=>n.StartsWith("PCI 10EC:8125 "))!=1||
           !Devices.Any(n=>Regex.IsMatch(n,@"\APCI 10EC:8125 SUBSYS [A-F0-9]{4}1458(?: |\z)")))return "";
        return ToEthernetPath(LanLocation);
    }}
    internal static string ToEthernetPath(string observed){
        if(String.IsNullOrEmpty(observed)||observed.Length>99||
           !Regex.IsMatch(observed,@"\APCIROOT\(0\)(?:#PCI\([01][0-9A-F]0[0-7]\)){2,8}\z",RegexOptions.CultureInvariant))return "";
        var route=new StringBuilder("PciRoot(0x0)");
        foreach(Match m in Regex.Matches(observed,@"#PCI\(([01][0-9A-F])(0[0-7])\)")){
            int device=Convert.ToInt32(m.Groups[1].Value,16),function=Convert.ToInt32(m.Groups[2].Value,16);
            route.Append("/Pci(0x"+device.ToString("X")+",0x"+function.ToString("X")+")");
        }
        return route.ToString();
    }
    internal int ApertureMiB;
    // Raw live counts precede duplicate label removal. Exclude composite MI
    // interfaces from the physical Bluetooth count.
    internal int WifiFunctions=-1,RadioDevices=-1;
    // Persist vetoes, never raw paths or an assertion that a device is trusted.
    // This keeps identical IDs ambiguous after report de-duplication and export.
    public bool WifiAmbiguous {get;set;}
    public bool BluetoothAmbiguous {get;set;}
    internal int FastBootSetting=-1;
    internal int Hdmi,Dp,OtherDisplay;
    internal bool WideWindow {get{return new[]{512,1024,2048,4096}.Contains(ApertureMiB);}}
    public List<Card> Cards {get;set;}
    public List<string> Devices {get;set;}
    public List<string> Controllers {get;set;}
    public List<UsbPort> Ports {get;set;}
    public List<Disk> Disks {get;set;}
    public Hardware(){ Schema="TwinBoot/HW1";Cpu=Brand=Board=Revision="";Cable="未记录";Cards=new List<Card>();Devices=new List<string>();Controllers=new List<string>();Ports=new List<UsbPort>();Disks=new List<Disk>();}
    [ScriptIgnore] public bool CpuOK {get{return Regex.IsMatch(Cpu,@"(?i)\bRyzen\s+5\s+5600\s*XT\b") && Cores==6 && Threads==12;}}
    [ScriptIgnore] public bool BoardOK {get{return Regex.IsMatch(Brand,@"(?i)GIGA[\s-]*BYTE")&&Regex.IsMatch(Board,@"(?i)\bB550M\b.*WI[\s-]*FI\s*7\b");}}
    [ScriptIgnore] public bool Exact {get{return BoardOK && Regex.IsMatch(Board,@"(?i)\bB550M\s+X\s+AORUS\s+ELITE\s+WI[\s-]*FI\s*7\b");}}
    [ScriptIgnore] public bool GpuOK {get{return Cards.Count==1 && Cards[0].Target;}}
    [ScriptIgnore] public bool Lan {get{return Devices.Any(x=>x.StartsWith("PCI 10EC:8125 "));}}
    [ScriptIgnore] public bool Wifi {get{return !WifiAmbiguous&&(WifiFunctions<0||WifiFunctions==1)&&Devices.Count(x=>x.StartsWith("PCI 10EC:8922 ",StringComparison.Ordinal)||x.StartsWith("PCI 10EC:892B ",StringComparison.Ordinal))==1;}}
    public static readonly string[] BtKeys={"0BDA:8922","0BDA:D922","0BDA:D923","13D3:3616","13D3:3617","0489:E130"};
    public static bool IsRadio(string s){return s!=null && BtKeys.Any(x=>s==x||s.StartsWith(x+" ",StringComparison.Ordinal));}
    [ScriptIgnore] public bool Bt {get{return !BluetoothAmbiguous&&(RadioDevices<0||RadioDevices==1)&&Devices.Any(x=>x.StartsWith("USB ")&&IsRadio(x.Substring(4)));}}
    [ScriptIgnore] public bool Audio {get{return Devices.Any(x=>x.StartsWith("HDA 10EC:1220 ")||x.StartsWith("HDA 10EC:1168 "));}}
    [ScriptIgnore] public bool Pair {
      get {return Disks.Count(x=>x.Candidate)==1 && Disks.Any(x=>x.Checked && x.Bus=="NVMe" && x.IsPm && x.Boot) && !Disks.Any(x=>x.System && (!x.IsPm || !x.Boot)) && Disks.Any(x=>x.System && x.IsPm);}
    }
    // Reports are descriptive. Never turn imported disk numbers or labels into write targets.
    public void Validate() {
        Util.Require(Schema=="TwinBoot/HW1" && Cards!=null && Cards.Count<=16 && Disks!=null && Disks.Count<=80 && Controllers!=null && Controllers.Count<=48 && Ports!=null && Ports.Count<=512 && Devices!=null && Devices.Count<=640,"报告不是有效的双盘助手硬件报告。");
        Util.Require(Cores>=0 && Cores<=256 && Threads>=0 && Threads<=512,"处理器信息异常。");
        Cpu=Util.Clean(Cpu,100);Brand=Util.Clean(Brand,60);Board=Util.Clean(Board,80);Revision=Util.Clean(Revision,40);
        GpuMaker=Util.Clean(GpuMaker,24);
        if(!Util.AllowedLabels.Contains(Cable))Cable="未记录";
        foreach(var c in Cards){Util.Require(c!=null && c.VRamMiB>=0 && c.VRamMiB<1024*1024,"显存字段异常。");c.Name=Util.Clean(c.Name,80); c.Id=Util.Clean(c.Id,64).ToUpperInvariant();}
        foreach(var d in Disks){
            Util.Require(d!=null && d.Number>=0 && d.Number<65536 && d.Bytes>=0 && d.Parts!=null && d.Parts.Count<=128,"磁盘字段异常。");
            d.Model=Util.Clean(d.Model,80); d.Bus=Util.Clean(d.Bus,12);
            foreach(var p in d.Parts) {Util.Require(p!=null && p.Number>0 && p.Number<=1024 && p.Bytes>=0,"分区字段异常。");p.Type=Util.Clean(p.Type,16);}
        }
        Util.Require(Disks.Select(d=>d.Number).Distinct().Count()==Disks.Count,"报告中的磁盘号重复。");
        var clean=Devices.Select(x=>Util.Clean(x,118)).ToList();
        int radios=clean.Count(x=>x.StartsWith("USB ",StringComparison.Ordinal)&&IsRadio(x.Substring(4)));
        int wlan=clean.Count(x=>x.StartsWith("PCI 10EC:8922 ",StringComparison.Ordinal)||x.StartsWith("PCI 10EC:892B ",StringComparison.Ordinal));
        if(wlan>1||(wlan>0&&WifiFunctions>=0&&WifiFunctions!=1))WifiAmbiguous=true;
        if((RadioDevices<0?radios>1:RadioDevices>1)||(radios>0&&RadioDevices==0))BluetoothAmbiguous=true;
        Devices=clean.Distinct().ToList();
        foreach(string x in Controllers) Util.Require(Regex.IsMatch(x??"",@"\A[0-9A-F]{4}:[0-9A-F]{4}(?: [0-9A-F]{8})?\z"),"USB 控制器标识无效。");
        foreach(var p in Ports){
            Util.Require(p!=null && Controllers.Contains(p.Controller) && p.Port>=1 && p.Port<=255 && new[]{0,3,8,9,10,255}.Contains(p.Kind),"USB 端口信息无效。");
            Util.Require(p.Input>=0&&p.Input<=7&&p.Input!=4&&(p.Input==0||!IsRadio(p.Device)),"键鼠连接信息无效。");
            p.Device=p.Input==0?Util.Clean(p.Device,40):"USB 输入";
        }
        Util.Require(Ports.Select(p=>p.Location).Distinct().Count()==Ports.Count,"USB 端口重复，请重新采集。");
    }
    public void Save(string file){ Validate(); Util.Text(file,new JavaScriptSerializer().Serialize(this)); }
    public static Hardware Load(string file){
        Util.Require(new FileInfo(file).Length<512000,"报告过大。请导入原始 JSON。");
        try{var hw=new JavaScriptSerializer{RecursionLimit=12,MaxJsonLength=512000}.Deserialize<Hardware>(File.ReadAllText(file,Util.Utf8));hw.Validate();return hw;}
        catch(InvalidDataException){throw;}catch{throw new InvalidDataException("无法解析报告，请使用配套采集器导出的 JSON。");}
    }
    public string Summary() {
        var s=new StringBuilder();
        s.AppendLine("处理器    "+Cpu+"   ·   "+Cores+" 核 / "+Threads+" 线程   ·   "+(CpuOK?"符合":"请复核"));
        s.AppendLine("主　板    "+Brand+"  "+Board+"  "+Revision+"   ·   "+(Exact?"型号符合，修订号以丝印为准":BoardOK?"同系列，按 ID 配置":"与参考主板不符或未知"));
        foreach(var c in Cards) s.AppendLine("显　卡    "+c.Name+"   "+c.Id+"   "+(c.VRamMiB==0?"显存待核":c.VRamMiB+" MiB"));
        if(Cards.Count==0)s.AppendLine("显　卡    未读到物理显卡。请检查 Windows 驱动。");
        s.AppendLine("显卡厂商    "+(String.IsNullOrEmpty(GpuMaker)?"未填，核对卡身与 SUBSYS":GpuMaker));
        s.AppendLine("显示输出    "+Cable+"   ·   "+(GpuOK?"型号与 ID 初步吻合，仍需核对实卡及输出口":"未核实唯一 6500 XT 4GB"));
        if(WifiAmbiguous||BluetoothAmbiguous)s.AppendLine("检测到重复或无法确认的无线设备。本次停用有歧义的匹配，请先拔下外接无线设备。");
        s.AppendLine("板载设备    "+(Lan?"RTL8125 已识别":"8125 未核实")+"   ·   "+(Wifi?"RTL8922AE 候选":"8922AE 未核实")+"   ·   "+(Audio?"ALC1220 系列候选":"ALC1220 未核实"));
        s.AppendLine("蓝牙    "+(Bt?"USB 匹配板载候选与固件表 · 待测配对":"未匹配到已核对的板载 USB ID"));
        s.AppendLine("键鼠    "+InputPorts.Status(this));
        s.AppendLine("USB    "+Controllers.Count+" 个 xHCI 控制器   ·   已观察 "+Ports.Count+" 个逻辑端口");
        s.AppendLine();s.AppendLine("双盘核对    "+(Pair?"已找到保护盘与唯一 SATA 候选，仍须人工核对":"未建立唯一安全对应，禁止按盘号操作"));
        foreach(var disk in Disks){s.AppendLine(disk.Title);s.AppendLine("    "+disk.Role+"    "+disk.Layout);}
        if(Disks.Count==0)s.AppendLine("未取得存储信息，仅可跨机制备。请在目标机重试采集。");
        s.AppendLine();s.AppendLine("已连接的相关硬件 ID（不包含实例序列号）");
        foreach(string v in Devices)s.AppendLine(v);
        return s.ToString();
    }
 }
 internal static class Inventory {
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetLogicalProcessorInformationEx(int type,IntPtr ptr,ref uint len);
    static int Cores() {
        uint len=0;GetLogicalProcessorInformationEx(0,IntPtr.Zero,ref len);if(len==0||len>1000000)return 0;
        IntPtr b=Marshal.AllocHGlobal((int)len);
        try {if(!GetLogicalProcessorInformationEx(0,b,ref len))return 0; int count=0;for(int i=0;i<len;){int n=Marshal.ReadInt32(b,i+4);if(n<8 || n>len-i)return 0;count++;i+=n;}return count;}finally{Marshal.FreeHGlobal(b);}
    }
    const int MAX=8192;
    [StructLayout(LayoutKind.Sequential)]struct DevInfo {public int size; public Guid cls; public uint id;public IntPtr pad;}
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode)]static extern IntPtr SetupDiGetClassDevs(IntPtr g,string enumId,IntPtr win,uint flags);
    [DllImport("setupapi.dll",SetLastError=true)]static extern bool SetupDiEnumDeviceInfo(IntPtr set,uint i,ref DevInfo info);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode)]static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set,ref DevInfo info,uint prop,out uint type,byte[] data,uint len,out uint written);
    [DllImport("setupapi.dll")]static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    static string Prop(IntPtr set,DevInfo info,uint prop){
        uint type,n;var b=new byte[MAX];if(!SetupDiGetDeviceRegistryProperty(set,ref info,prop,out type,b,MAX,out n)||n<2 || n>MAX)return "";
        return Encoding.Unicode.GetString(b,0,(int)n).TrimEnd('\0');
    }
    static string Reg(string path,string key){return Util.Clean(Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\"+path,key,"")),100);}
    static string Str(ManagementBaseObject o,string k){try{return Convert.ToString(o[k]).Trim();}catch{return "";}}
    static bool Yes(ManagementBaseObject o,string k){return Str(o,k).Equals("True",StringComparison.OrdinalIgnoreCase);}
    static long Num(ManagementBaseObject o,string k){long v;return long.TryParse(Str(o,k),out v)?v:0;}
    static void Wmi(string scope,string q,Action<ManagementBaseObject> f) {
        using(var s=new ManagementObjectSearcher(scope,q,new EnumerationOptions{Timeout=TimeSpan.FromSeconds(8),Rewindable=false,ReturnImmediately=true}))
        using(var items=s.Get()) foreach(ManagementBaseObject x in items)using(x) f(x);
    }
    public static List<Disk> Storage(){
        var list=new List<Disk>();
        string ns=@"root\Microsoft\Windows\Storage";
        try{
            Wmi(ns,"SELECT Number,FriendlyName,Size,IsBoot,IsSystem,IsOffline,IsReadOnly,BusType,NumberOfPartitions,UniqueId,Path,LogicalSectorSize,Guid,PartitionStyle,HealthStatus,IsClustered FROM MSFT_Disk",d=>{
                int bn=(int)Num(d,"BusType");
                var row=new Disk{Sector=(int)Num(d,"LogicalSectorSize"),Number=(int)Num(d,"Number"),Model=Util.Clean(Str(d,"FriendlyName"),80),Bytes=Num(d,"Size"),Boot=Yes(d,"IsBoot"),System=Yes(d,"IsSystem"),Locked=Yes(d,"IsOffline")||Yes(d,"IsReadOnly"),
                    Bus=bn==17?"NVMe":bn==11?"SATA":bn==7?"USB":bn==8?"RAID":bn==3?"ATA":bn==14||bn==15?"虚拟":"其他"};
                Guid.TryParse(Str(d,"Guid"),out row.DiskId);
                if(Str(d,"PartitionStyle")!="")row.Style=(int)Num(d,"PartitionStyle");
                row.Provisionable=Str(d,"HealthStatus")=="0" && Str(d,"IsClustered").Equals("False",StringComparison.OrdinalIgnoreCase);
                bool fields=new[]{"Number","Size","BusType","IsBoot","IsSystem","IsReadOnly","IsOffline","NumberOfPartitions"}.All(k=>Str(d,k)!="");
                if(Str(d,"UniqueId")!="" && Str(d,"Path")!="")row.Key=Util.Sha(Util.Utf8.GetBytes(Str(d,"Path")+"\n"+Str(d,"UniqueId")));
                Wmi(ns,"SELECT PartitionNumber,Offset,Size,IsBoot,IsSystem,IsReadOnly,IsHidden,GptType,MbrType,DriveLetter,Guid FROM MSFT_Partition WHERE DiskNumber="+row.Number,p=>{
                    string g=Str(p,"GptType").Trim('{','}').ToLowerInvariant(),letter=Str(p,"DriveLetter").Trim('\0');
                    int ch;if(int.TryParse(letter,out ch)&&ch>=65&&ch<=90)letter=((char)ch).ToString();
                    if(!Regex.IsMatch(letter,"^[A-Z]$"))letter="";
                    long m=Num(p,"MbrType");
                    string type=g.StartsWith("c12a7328")||m==239?"EFI":g.StartsWith("e3c9e316")?"MSR":g.StartsWith("de94bba4")?"恢复":g=="7c3457ef-0000-11aa-aa11-00306543ecac"?"APFS":g.StartsWith("ebd0a0a2")||new long[]{6,7,11,12,14}.Contains(m)?"数据":"其他";
                    var x=new Part{Number=(int)Num(p,"PartitionNumber"),Bytes=Num(p,"Size"),Offset=Num(p,"Offset"),Type=type,Letter=letter,GptType=g,
                        Protected=Yes(p,"IsBoot")||Yes(p,"IsSystem")||Yes(p,"IsReadOnly")||Yes(p,"IsHidden")||letter==Path.GetPathRoot(Environment.SystemDirectory).Substring(0,1)};
                    Guid.TryParse(Str(p,"Guid"),out x.GptId);
                    if(Str(p,"IsBoot")==""||Str(p,"IsSystem")==""||x.Number<1||x.Bytes<1)fields=false;
                    if(letter!="" && (bn==7||bn==11)){try{ x.Fs=new DriveInfo(letter).DriveFormat;}catch{x.Fs="";}}
                    row.Parts.Add(x);
                });
                row.Checked=fields && row.Bytes>0 && row.Parts.Count==Num(d,"NumberOfPartitions");
                row.Parts.Sort((a,b)=>a.Number.CompareTo(b.Number));list.Add(row);
            });
        }catch{list.Clear();}
        if(list.Count==0)try{Wmi(@"root\cimv2","SELECT Index,Model,Size FROM Win32_DiskDrive",d=>{
             list.Add(new Disk{Number=(int)Num(d,"Index"),Model=Util.Clean(Str(d,"Model"),80),Bytes=Num(d,"Size"),Bus="未知",Checked=false});
        });}catch{}
        return list.OrderBy(d=>d.Number).ToList();
    }
    static void Pnp(Hardware h) {
        var controllers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var plugs=new List<Tuple<string,string,bool>>();
        var inputs=new InputPorts();h.InputUnsafe=true;
        int lanCount=0,wlanCount=0;h.WifiFunctions=0;h.RadioDevices=0;string lanLocation="";bool allDevices=false;
        IntPtr set=SetupDiGetClassDevs(IntPtr.Zero,null,IntPtr.Zero,6);if(set==new IntPtr(-1))return;
        try{
            for(uint i=0;i<32768;i++){
                var di=new DevInfo{size=Marshal.SizeOf(typeof(DevInfo))};
                if(!SetupDiEnumDeviceInfo(set,i,ref di)){allDevices=Marshal.GetLastWin32Error()==259;break;}
                string raw=Prop(set,di,1).Split('\0')[0].ToUpperInvariant();
                inputs.Observe(di.id,di.cls,raw);
                bool usb=raw.StartsWith(@"USB\VID_"),pci=raw.StartsWith(@"PCI\VEN_"),audio=raw.StartsWith(@"HDAUDIO\");
                if(!(pci||audio||usb))continue;
                var m=Regex.Match(raw,usb?@"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})":@"VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})");
                if(!m.Success)continue;
                string id=m.Groups[1].Value+":"+m.Groups[2].Value;
                string sub=Regex.Match(raw,@"SUBSYS_([0-9A-F]{8})").Groups[1].Value;
                string rev=Regex.Match(raw,@"REV_([0-9A-F]{2,4})").Groups[1].Value;
                string full=id+(sub==""?"":" SUBSYS "+sub)+(rev==""?"":" REV "+rev);
                string cls=Prop(set,di,7),compat=Prop(set,di,2).ToUpperInvariant();
                string loc=Prop(set,di,35).Split('\0')[0].ToUpperInvariant();
                if(pci&&(id=="10EC:8922"||id=="10EC:892B"))wlanCount++;
                if(pci&&id=="10EC:8125"){
                    lanCount++;
                    if(compat.Contains("CC_0200")&&sub.Length==8&&sub.EndsWith("1458",StringComparison.Ordinal))
                        lanLocation=loc;
                }
                if(pci&&compat.Contains("CC_0C0330")){
                    string ctrl=id+(sub==""?"":" "+sub);
                    h.Controllers.Add(ctrl);if(loc!="")controllers[loc]=ctrl;
                }
                if(pci&&(di.cls.ToString().Equals("4d36e968-e325-11ce-bfc1-08002be10318") || compat.Contains("CC_03"))){
                    string title=Prop(set,di,12);if(title=="")title=Prop(set,di,0);h.Cards.Add(new Card{Name=title,Id=full});
                }
                if(usb){
                    bool bt=Hardware.IsRadio(id)||cls.Equals("Bluetooth",StringComparison.OrdinalIgnoreCase)||compat.Contains("CLASS_E0&SUBCLASS_01");
                    if(!raw.Contains("&MI_")){plugs.Add(Tuple.Create(loc,id,bt));inputs.Plug(di.id,loc,bt);}
                    if(bt || id.StartsWith("0BDA:"))h.Devices.Add("USB "+id+(bt?" 蓝牙":" Realtek"));
                }else if(audio || Regex.IsMatch(compat,@"CC_(01|02|03|04|0C03)")||id.StartsWith("10EC:")){
                    h.Devices.Add((pci?"PCI ":"HDA ")+full+" "+Util.Clean(cls,18));
                }
            }
        }finally{SetupDiDestroyDeviceInfoList(set);}
        if(allDevices&&lanCount==1)h.LanLocation=lanLocation;
        if(allDevices){h.WifiFunctions=wlanCount;h.RadioDevices=plugs.Count(x=>Hardware.IsRadio(x.Item2));}
        foreach(var item in plugs){
            var match=Regex.Match(item.Item1,@"^(.+)#USBROOT\(\d+\)#USB\((\d+)\)$");
            string ctrl;int port;
            if(!match.Success || !controllers.TryGetValue(match.Groups[1].Value,out ctrl)||!int.TryParse(match.Groups[2].Value,out port)||port<1||port>255)continue;
            if(!h.Ports.Any(x=>x.Controller==ctrl&&x.Port==port))h.Ports.Add(new UsbPort{Controller=ctrl,Port=port,Device=item.Item2+(item.Item3?" 蓝牙候选":""),Kind=item.Item3?255:3,Selected=true});
        }
        inputs.Attach(h,controllers,allDevices);
    }
    [DllImport("dxgi.dll")]static extern int CreateDXGIFactory1(ref Guid iid,out IntPtr factory);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int EnumOne(IntPtr self,uint n,out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int GetDesc(IntPtr self,IntPtr desc);
    static T Method<T>(IntPtr obj,int index){return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),index*IntPtr.Size),typeof(T));}
    static void VideoRam(Hardware h) {
        Guid guid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");IntPtr f;
        if(CreateDXGIFactory1(ref guid,out f)<0 || f==IntPtr.Zero)return;
        var b=Marshal.AllocHGlobal(512);
        try{
            var next=Method<EnumOne>(f,12);
            for(uint i=0;i<16;i++){IntPtr a;if(next(f,i,out a)<0 || a==IntPtr.Zero)break;
                try{
                    if(Method<GetDesc>(a,10)(a,b)<0 || (Marshal.ReadInt32(b,304)&2)!=0)continue;
                    string id=Marshal.ReadInt32(b,256).ToString("X4")+":"+Marshal.ReadInt32(b,260).ToString("X4");
                    var c=h.Cards.FirstOrDefault(x=>x.Id.StartsWith(id)&&x.VRamMiB==0);
                    if(c==null)continue;
                    long v=Marshal.ReadInt64(b,272);if(v>0 && v<1099511627776L)c.VRamMiB=(int)(v/1048576);
                    string t=Util.Clean(Marshal.PtrToStringUni(b,128).TrimEnd('\0'),80);if(t.Length>0)c.Name=t;
                }finally{Marshal.Release(a);}
            }
        }finally{Marshal.FreeHGlobal(b);Marshal.Release(f);}
    }
    // Windows may resize a PCI window at run time. Record only its length, not
    // an address or PnP path. The observation is a suggestion, not a BIOS read.
    internal static int Aperture(ulong start,ulong end){
        if(start<0x100000UL||end<start||end==UInt64.MaxValue)return 0;
        ulong size=end-start+1;
        if(size<128UL*1048576||size>4096UL*1048576||(size&(size-1))!=0||start%size!=0)return 0;
        if(size>256UL*1048576&&start<0x100000000UL)return 0;
        return (int)(size/1048576);
    }
    internal static void DisplayHints(Hardware h){
        try{
            object value=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Power","HiberbootEnabled",null);
            if(value is int&&((int)value==1||(int)value==0))h.FastBootSetting=(int)value;
        }catch{}
        try{
            int hdmi=0,dp=0,other=0;
            Wmi(@"root\wmi","SELECT Active,VideoOutputTechnology FROM WmiMonitorConnectionParams",d=>{
                if(!Yes(d,"Active"))return;
                int code=(int)Num(d,"VideoOutputTechnology");
                if(code==5)hdmi++;else if(code==10)dp++;else other++;
            });
            h.Hdmi=hdmi;h.Dp=dp;h.OtherDisplay=other;
        }catch{}
        if(!h.GpuOK)return;
        try{
            var matches=new List<string>();
            Wmi(@"root\cimv2","SELECT DeviceID FROM Win32_PnPEntity WHERE ClassGuid='{4d36e968-e325-11ce-bfc1-08002be10318}'",d=>{
                string id=Str(d,"DeviceID").ToUpperInvariant();
                if(Regex.IsMatch(id,@"\APCI\\VEN_1002&DEV_743F[0-9A-Z_&\\]{1,180}\z"))matches.Add(id);
            });
            if(matches.Count!=1)return;
            string q="ASSOCIATORS OF {Win32_PnPEntity.DeviceID=\""+matches[0].Replace("\\","\\\\")+"\"} WHERE AssocClass=Win32_PnPAllocatedResource ResultClass=Win32_DeviceMemoryAddress";
            int largest=0;
            Wmi(@"root\cimv2",q,d=>{
                ulong a,z;
                if(UInt64.TryParse(Str(d,"StartingAddress"),out a)&&UInt64.TryParse(Str(d,"EndingAddress"),out z))
                    largest=Math.Max(largest,Aperture(a,z));
            });
            h.ApertureMiB=largest;
        }catch{}
    }
    public static Hardware Scan(bool disks=true){
        var h=new Hardware();
        try{h.Cpu=Reg(@"CentralProcessor\0","ProcessorNameString");h.Board=Reg("BIOS","BaseBoardProduct");h.Brand=Reg("BIOS","BaseBoardManufacturer");h.Revision=Reg("BIOS","BaseBoardVersion");}catch{}
        h.Cores=Cores();h.Threads=Environment.ProcessorCount;
        try{Pnp(h);}catch{h.InputUnsafe=true;}
        try{VideoRam(h);}catch{}
        if(disks)h.Disks=Storage();h.Validate();return h;
    }
    public static void MergePorts(Hardware into,Hardware now) {
        Util.Require(now.Cpu==into.Cpu && now.Board==into.Board && String.Join(";",now.Controllers.OrderBy(x=>x))==String.Join(";",into.Controllers.OrderBy(x=>x)),"控制器与上次采集不符，不合并不同电脑的数据。");
        into.InputUnsafe|=now.InputUnsafe;into.BluetoothInput|=now.BluetoothInput;
        foreach(var p in now.Ports){
            var old=into.Ports.FirstOrDefault(slot=>slot.Location==p.Location);
            if(old==null){into.Ports.Add(p);continue;}
            if((old.Input!=0&&IsInternal(p))||(p.Input!=0&&IsInternal(old))){into.InputUnsafe=true;continue;}
            old.Input|=p.Input;
            if(old.Input!=0){old.Selected=true;old.Device="USB 输入";}
        }
    }
    static bool IsInternal(UsbPort p){
        return p.Kind==255||Hardware.IsRadio(p.Device);
    }
 }
}
