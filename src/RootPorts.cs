using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace TwinBoot {
 // A read-only USB hub snapshot, separate from storage inventory. Only a
 // direct PCI xHCI parent and a unique controller ID can become a map.
 internal sealed class RootPort {
    public int Number,Protocol,Flags,Companion;
    // null when unsupported, empty for unoccupied, '-' for unrelated or
    // unready. Only the six board-qualified radio identifiers are retained.
    internal string Attached;
    public bool IsC { get {return (Flags&8)!=0;} }
    public bool Multi { get {return (Flags&4)!=0;} }
    public bool Super { get {return (Protocol&4)!=0;} }
    public bool External {get{return (Flags&1)!=0;}}
    public int Kind{get{return IsC?(Multi?10:9):Super||Companion>0?3:0;}}
 }
 internal sealed class HubView {
    internal string Controller;
    internal int Count;
    internal readonly List<RootPort> Ports=new List<RootPort>();
 }
 internal sealed class PortSurvey {
    internal readonly List<HubView> Roots=new List<HubView>();
    internal readonly List<UsbPort> Proposed=new List<UsbPort>();
    internal bool InputConflict;
    internal int Valid,Ignored,Radio,Mirrors,CPorts,Confirmed,Direct,Recovered,Conflict;
    internal int Responses {get{return Roots.SelectMany(x=>x.Ports).Count(p=>p.Attached!=null);}}
    internal bool Ready{get{return !InputConflict&&Valid>0&&Proposed.Count>0;}}
    internal string Fingerprint(){
        return Util.Sha(Util.Utf8.GetBytes(String.Join("\n",Proposed.OrderBy(p=>p.Location,StringComparer.Ordinal)
          .Select(p=>p.Location+"/"+p.Kind+"/"+(p.Kind==255?p.Device:"")))));
    }
    internal string Summary(){
        if(Conflict>0)return "蓝牙位置与根端口记录有冲突。请拔下额外的蓝牙适配器后重查，当前保留系统枚举。";
        if(InputConflict)return "键鼠所在端口不明确，保留系统枚举。请直连键鼠或接收器后重新检查。";
        if(!Ready)return "未获得唯一且完整的 USB 根集线器资料。保留系统枚举。";
        return "可映射 "+Valid+" 个控制器、"+Proposed.Count+" 个逻辑端口，含 "+Radio+" 个内置蓝牙候选。"+
            (Recovered>0?"已从主板内部连接补齐位置。":Direct>0?"已与 USB 设备描述符核对。":"")+
            (Ignored==0?"":"另有 "+Ignored+" 个控制器保持原状。");
    }
    static bool Eligible(Hardware h,HubView hub,int peers){
        string id=hub.Controller;
        if(peers!=1||id==null||h.Controllers.Count(x=>x==id||x.StartsWith(id+" ",StringComparison.Ordinal)||id.StartsWith(x+" ",StringComparison.Ordinal))!=1||
           !Regex.IsMatch(id,@"\A1022:[A-F0-9]{4}(?: [A-F0-9]{8})?\z")||
           hub.Count<1||hub.Count>15||hub.Ports.Count!=hub.Count)return false;
        var ports=hub.Ports;
        if(!ports.Select(x=>x.Number).OrderBy(n=>n).SequenceEqual(Enumerable.Range(1,hub.Count)))return false;
        if(h.Ports.Any(p=>p.Controller==id&&(p.Port<1||p.Port>hub.Count)))return false;
        foreach(var p in ports){
            if(p.Protocol<=0||(p.Protocol&~7)!=0||p.Flags<0||(p.Flags&~15)!=0)return false;
            if(p.Companion==0)continue;
            var peer=ports.FirstOrDefault(x=>x.Number==p.Companion);
            if(peer==null||peer.Super==p.Super||peer.IsC!=p.IsC||(!p.Multi&&!peer.Multi&&peer.Companion!=p.Number))return false;
        }
        return true;
    }
    internal void Evaluate(Hardware h){
        InputConflict=h.InputUnsafe;
        Proposed.Clear();Valid=Ignored=Radio=Mirrors=CPorts=Confirmed=Direct=Recovered=Conflict=0;
        int matching=Roots.SelectMany(u=>u.Ports).Count(x=>Hardware.IsRadio(x.Attached));
        var known=h.Ports.Where(x=>Hardware.IsRadio(x.Device)).ToArray();
        var ids=h.Devices.Where(k=>k.StartsWith("USB ")&&Hardware.IsRadio(k.Substring(4)))
            .Select(k=>k.Split(' ')[1]).Distinct().ToArray();
        if(matching>1||known.Length>1||ids.Length>1)Conflict++;
        foreach(var hub in Roots){
            if(!Eligible(h,hub,Roots.Count(r=>r.Controller==hub.Controller)))continue;
            var entry=new List<UsbPort>();
            bool ambiguous=false;int direct=0,found=0;
            foreach(var port in hub.Ports){
                var observed=h.Ports.FirstOrDefault(x=>x.Controller==hub.Controller&&x.Port==port.Number);
                bool listed=observed!=null&&Hardware.IsRadio(observed.Device);
                bool live=Hardware.IsRadio(port.Attached);
                bool expected=h.Exact&&h.Wifi&&h.Bt&&ids.Length==1;
                bool onboard=listed&&expected;
                string id=onboard?observed.Device.Split(' ')[0]:"";
                if(onboard&&id!=ids[0]){Conflict++;ambiguous=true;break;}
                // Do not infer a location from a root socket alone. Only repair
                // missing PnP locations when the known ID, physical connection,
                // internal bit and unique direct controller all agree.
                if(listed&&port.Attached!=null&&port.Attached!=observed.Device.Split(' ')[0]){
                    Conflict++;ambiguous=true;break;
                }
                if(live&&expected){
                    if(port.Attached!=ids[0]||(!listed&&(observed!=null||known.Length!=0))){
                        Conflict++;ambiguous=true;break;
                    }
                    if(listed)direct++;
                    else if(matching==1&&!port.External&&!port.Super&&port.Companion==0&&!port.IsC){
                        onboard=true;id=port.Attached;found++;
                    }
                }
                // A matching USB radio on a SuperSpeed or paired external jack
                // is ambiguous. Never silently label such a port internal.
                if(observed!=null&&observed.Input!=0&&(onboard||live||port.Attached=="")){
                    InputConflict=true;ambiguous=true;break;
                }
                if(onboard&&(port.Super||port.Companion!=0||port.IsC)){ambiguous=true;break;}
                entry.Add(new UsbPort{Controller=hub.Controller,Port=port.Number,Kind=onboard?255:port.Kind,
                    Selected=true,Input=observed==null?0:observed.Input,Device=onboard?id:port.Super?"USB 3":"USB 2"});
            }
            if(ambiguous||entry.Count(x=>x.Kind==255)>1)continue;
            Valid++;Direct+=direct;Recovered+=found;Proposed.AddRange(entry);
            Confirmed+=entry.Count(x=>x.Kind==255&&!hub.Ports.Single(p=>p.Number==x.Port).External);
            Mirrors+=hub.Ports.Count(x=>x.Companion>0);CPorts+=hub.Ports.Count(x=>x.IsC);
        }
        foreach(var used in h.Ports.Where(p=>p.Input!=0)){
            if(!Proposed.Any(p=>p.Location==used.Location&&p.Input==used.Input&&p.Kind!=255)){
                InputConflict=true;break;
            }
        }
        Ignored=Math.Max(0,h.Controllers.Count-Valid);
        Radio=Proposed.Count(x=>x.Kind==255);
        // Do not guess which of multiple internal Realtek radios is onboard.
        if(Radio>1||Conflict!=0){Proposed.Clear();Valid=Radio=Mirrors=CPorts=Confirmed=Direct=Recovered=0;Ignored=h.Controllers.Count;}
    }
 }
 internal static class RootPorts {
    // SetupAPI device interfaces for USB hubs only. No input path is accepted.
    static Guid HubClass=new Guid("f18a0e88-c30c-11d0-8815-00a0c906bed8");
    [StructLayout(LayoutKind.Sequential)]struct Iface {public int Size;public Guid Type; public int Flags;public IntPtr Reserved;}
    [StructLayout(LayoutKind.Sequential)]struct Dev {public int Size;public Guid Type;public uint Id;public IntPtr Reserved;}
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr SetupDiGetClassDevs(ref Guid g,IntPtr filter,IntPtr win,uint flags);
    [DllImport("setupapi.dll",SetLastError=true)]static extern bool SetupDiEnumDeviceInterfaces(IntPtr set,IntPtr dev,ref Guid g,int i,ref Iface face);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set,ref Iface face,IntPtr data,int bytes,out int need,ref Dev d);
    [DllImport("setupapi.dll")]static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("cfgmgr32.dll")]static extern int CM_Get_Parent(out uint parent,uint node,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern int CM_Get_Device_ID(uint node,StringBuilder text,int length,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr sa,int mode,int flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool DeviceIoControl(SafeFileHandle f,uint code,byte[] input,int inSize,[Out]byte[] output,int outSize,out int got,IntPtr ov);
    // usbioctl.h, FILE_DEVICE_USB, METHOD_BUFFERED, FILE_ANY_ACCESS.
    const uint Info=0x220454,Connector=0x220458,Protocol=0x22045C,Connection=0x220448;
    static int Read(SafeFileHandle hub,uint query,byte[] input,byte[] output){
        if(query!=Info&&query!=Connector&&query!=Protocol&&query!=Connection)throw new InvalidOperationException();
        int n;
        return DeviceIoControl(hub,query,input,input.Length,output,output.Length,out n,IntPtr.Zero)?n:-1;
    }
    static void Put(byte[] dst,int index,int value){Array.Copy(BitConverter.GetBytes(value),0,dst,index,4);}
    internal static RootPort Decode(int number,byte[] proto,int used,byte[] plug,int got){
        if(used!=16||got<18||used>proto.Length||got>plug.Length||number<1||number>255||
            BitConverter.ToInt32(proto,0)!=number||BitConverter.ToInt32(plug,0)!=number||
            BitConverter.ToInt32(proto,4)!=16||BitConverter.ToInt32(plug,4)<18||BitConverter.ToInt32(plug,4)>got||
            BitConverter.ToUInt16(plug,12)!=0)return null;
        return new RootPort{Number=number,Protocol=BitConverter.ToInt32(proto,8),
            Flags=BitConverter.ToInt32(plug,8),Companion=BitConverter.ToUInt16(plug,14)};
    }
    // USB_NODE_CONNECTION_INFORMATION_EX is byte-packed. Query the binary
    // device descriptor only. Never request serial or other string descriptors.
    internal static string Attachment(int number,byte[] data,int size){
        if(data==null||size<35||size>data.Length||number<1||number>255||
           BitConverter.ToInt32(data,0)!=number)return null;
        uint state=BitConverter.ToUInt32(data,31);
        if(state==0)return "";
        if(state!=1||data[4]!=18||data[5]!=1||data[24]!=0||data[8]==9||data[23]>3||
           data[21]==0||BitConverter.ToUInt32(data,27)>32)return "-";
        string id=BitConverter.ToUInt16(data,12).ToString("X4")+":"+BitConverter.ToUInt16(data,14).ToString("X4");
        return Hardware.IsRadio(id)?id:"-";
    }
    static RootPort ReadPort(SafeFileHandle hub,int number){
        var input=new byte[16];var proto=new byte[16];Put(input,0,number);Put(input,4,16);Put(input,8,4);
        int n=Read(hub,Protocol,input,proto);
        var request=new byte[4096];var conn=new byte[request.Length];Put(request,0,number);
        int got=Read(hub,Connector,request,conn);
        var parsed=Decode(number,proto,n,conn,got);
        if(parsed!=null){
            var query=new byte[1024];var data=new byte[query.Length];Put(query,0,number);
            int bytes=Read(hub,Connection,query,data);
            parsed.Attached=Attachment(number,data,bytes);
        }
        return parsed;
    }
    static HubView Query(IntPtr set,ref Iface face){
        var dev=new Dev{Size=Marshal.SizeOf(typeof(Dev))};
        int n;SetupDiGetDeviceInterfaceDetail(set,ref face,IntPtr.Zero,0,out n,ref dev);
        if(n<8||n>16384||n%2!=0)return null;
        string path;
        IntPtr buffer=Marshal.AllocHGlobal(n);
        try{
            Marshal.WriteInt32(buffer,IntPtr.Size==8?8:6);
            int used;
            if(!SetupDiGetDeviceInterfaceDetail(set,ref face,buffer,n,out used,ref dev)||used<8||used>n)return null;
            path=Marshal.PtrToStringUni(IntPtr.Add(buffer,4),(used-4)/2).TrimEnd('\0');
        }finally{Marshal.FreeHGlobal(buffer);}
        if(!path.StartsWith(@"\\?\usb#root_hub30#",StringComparison.OrdinalIgnoreCase)||
            !path.EndsWith("#"+HubClass.ToString("B"),StringComparison.OrdinalIgnoreCase)||path.Contains("\0"))return null;
        uint parent;var id=new StringBuilder(1024);
        if(CM_Get_Parent(out parent,dev.Id,0)!=0||CM_Get_Device_ID(parent,id,id.Capacity,0)!=0)return null;
        var m=Regex.Match(id.ToString().ToUpperInvariant(),@"\APCI\\VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})(?:&SUBSYS_([0-9A-F]{8}))?");
        if(!m.Success)return null;
        var view=new HubView{Controller=m.Groups[1].Value+":"+m.Groups[2].Value+(m.Groups[3].Success?" "+m.Groups[3].Value:"")};
        using(var hub=CreateFile(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero)){
            if(hub.IsInvalid)return view;
            var info=new byte[512];
            if(Read(hub,Info,new byte[info.Length],info)<6||BitConverter.ToInt32(info,0)!=1)return view;
            view.Count=BitConverter.ToUInt16(info,4);if(view.Count>64)return view;
            for(int i=1;i<=view.Count;i++){
                var p=ReadPort(hub,i);if(p!=null)view.Ports.Add(p);
            }
        }
        return view;
    }
    internal static PortSurvey TryCapture(Hardware h){
        try{return Capture(h);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        catch(UnauthorizedAccessException){}catch(IOException){}catch(System.Security.SecurityException){}
        return new PortSurvey();
    }
    internal static PortSurvey Capture(Hardware h){
        var snapshot=new PortSurvey();
        IntPtr set=SetupDiGetClassDevs(ref HubClass,IntPtr.Zero,IntPtr.Zero,0x12);
        if(set!=new IntPtr(-1)){
            try{
                for(int i=0;i<256;i++){
                    var face=new Iface{Size=Marshal.SizeOf(typeof(Iface))};
                    if(!SetupDiEnumDeviceInterfaces(set,IntPtr.Zero,ref HubClass,i,ref face))break;
                    var hub=Query(set,ref face);if(hub!=null)snapshot.Roots.Add(hub);
                }
            }finally{SetupDiDestroyDeviceInfoList(set);}
        }
        snapshot.Evaluate(h);return snapshot;
    }
 }
}
