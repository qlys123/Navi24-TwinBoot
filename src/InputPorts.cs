using System;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;

namespace TwinBoot {
 // Only SetupAPI device classes and parent links. Never open a HID handle,
 // inspect reports, store a device instance path or consume input.
 internal sealed class InputPorts {
    internal const int Key=1,Pointer=2,ViaHub=4;
    internal static readonly Guid Keyboard=new Guid("4d36e96b-e325-11ce-bfc1-08002be10318");
    internal static readonly Guid Mouse=new Guid("4d36e96f-e325-11ce-bfc1-08002be10318");
    readonly Dictionary<uint,int> endpoints=new Dictionary<uint,int>();
    readonly Dictionary<uint,string> paths=new Dictionary<uint,string>();
    readonly HashSet<uint> other=new HashSet<uint>();
    readonly HashSet<uint> wireless=new HashSet<uint>();
    [DllImport("cfgmgr32.dll",ExactSpelling=true)]static extern int CM_Get_Parent(out uint parent,uint node,uint flags);
    static uint? Parent(uint node){
        uint parent;return CM_Get_Parent(out parent,node,0)==0?(uint?)parent:null;
    }
    internal void Observe(uint id,Guid cls,string raw){
        bool hid=raw.StartsWith(@"HID\",StringComparison.Ordinal);
        bool usb=raw.StartsWith(@"USB\VID_",StringComparison.Ordinal);
        if((hid||usb)&&(cls==Keyboard||cls==Mouse))endpoints[id]=cls==Keyboard?Key:Pointer;
        if(raw.StartsWith(@"BTH",StringComparison.Ordinal))wireless.Add(id);
        if(raw.StartsWith(@"ACPI\",StringComparison.Ordinal)||raw.StartsWith(@"I2C\",StringComparison.Ordinal)||
           raw.StartsWith(@"ROOT\",StringComparison.Ordinal)||raw.StartsWith(@"PCI\",StringComparison.Ordinal)||
           raw.StartsWith(@"VMBUS\",StringComparison.Ordinal)||raw.StartsWith(@"RDP",StringComparison.Ordinal))
            other.Add(id);
    }
    internal void Plug(uint id,string path,bool bluetooth){
        if(bluetooth)wireless.Add(id);
        else paths[id]=path??"";
    }
    internal static bool Socket(string path,out string host,out int port,out bool hub){
        host="";port=0;hub=false;
        if(String.IsNullOrEmpty(path)||path.Length>512)return false;
        var m=Regex.Match(path,@"\A(PCIROOT\([A-F0-9]{1,8}\)(?:#PCI\([A-F0-9]{4}\)){1,24})#USBROOT\([0-9]{1,3}\)(?:#USB\(([1-9][0-9]{0,2})\)){1,6}\z");
        if(!m.Success)return false;
        var tokens=m.Groups[2].Captures;
        foreach(Capture token in tokens)if(Int32.Parse(token.Value)>255)return false;
        host=m.Groups[1].Value;port=Int32.Parse(tokens[0].Value);hub=tokens.Count>1;
        return true;
    }
    internal void Attach(Hardware h,Dictionary<string,string> controllers,bool complete,Func<uint,uint?> up=null){
        h.InputUnsafe=true;
        if(!complete)return;
        if(up==null)up=Parent;
        bool unresolved=false;
        foreach(var e in endpoints){
            uint node=e.Key;
            var seen=new HashSet<uint>();bool found=false;
            for(int depth=0;depth<16&&seen.Add(node);depth++){
                if(wireless.Contains(node)){h.BluetoothInput|=e.Value;found=true;break;}
                if(other.Contains(node)){found=true;break;}
                string path;
                if(paths.TryGetValue(node,out path)){
                    string root,ctrl;int port;bool hub;
                    if(!Socket(path,out root,out port,out hub)||!controllers.TryGetValue(root,out ctrl)||
                       h.Controllers.Count(x=>x==ctrl)!=1)break;
                    var p=h.Ports.FirstOrDefault(x=>x.Controller==ctrl&&x.Port==port);
                    if(p==null||p.Kind==255||Hardware.IsRadio(p.Device))break;
                    p.Input|=e.Value|(hub?ViaHub:0);
                    p.Device="USB 输入";
                    found=true;break;
                }
                var next=up(node);
                if(!next.HasValue)break;
                node=next.Value;
            }
            if(!found)unresolved=true;
        }
        h.InputUnsafe=unresolved;
    }
    internal static string Label(int mask){
        return (mask&3)==0?"":((mask&3)==3?"键鼠":(mask&Key)!=0?"键盘":"鼠标")+((mask&ViaHub)!=0?" · 经集线器":"");
    }
    internal static string Status(Hardware h) {
        int keys=h.Ports.Count(p=>(p.Input&Key)!=0),mice=h.Ports.Count(p=>(p.Input&Pointer)!=0);
        bool hubs=h.Ports.Any(p=>(p.Input&ViaHub)!=0);
        return "USB 键盘接口 "+keys+"，鼠标接口 "+mice+(hubs?"，含集线器":"")+
            (h.BluetoothInput!=0?"。蓝牙"+Label(h.BluetoothInput)+"需进系统后配对":"")+
            (h.InputUnsafe?"。位置未核实，停用自定义映射。":keys==0?"。开机前请接有线键盘或 USB 接收器。":"。首次启动建议直连主板。");
    }
 }
}
