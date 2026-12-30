using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.IO;

namespace TwinBoot {
 // Only the IOKit matching dictionaries of three unsigned extensions are generated.
 // Keep executable, bundle ID, firmware, dependency and OS declarations intact.
 internal static class DriverRules {
    internal const string Gpu="HackbookRadeon", Wlan="AirportRTW", Bt="RealtekBluetoothFirmware";
    internal const string Lan="RTL812xLucy", Old="LucyRTL8125Ethernet";
    internal const string Sensors=" -amdzenro amdzen.gov=none amdzen.idle=0";
    internal const string Delay=" alcdelay=500";
    // J suppresses only the patcher's own 2000 ms USB idle request.
    // Y requests conservative HT/VHT capabilities from the WLAN extension.
    internal const string BtIdle=" rtbtidle=0", WifiCompat=" -novht -noht40";
    internal const string NewModes="VGEDPNJY";
    internal const string FullMenu="ABRTWFSMCLKHVGEDPNJY";
    internal static readonly string[] Modes={"OC","N24B","N24R","N24T","N24W","N24F","N24S","N24M","N24C","N24L","N24K","N24H","N24V","N24G","N24E","N24D","N24P","N24N","N24J","N24Y"};
    internal static bool Wired(IEnumerable<string> list){return list.Contains(Lan)||list.Contains(Old);}
    internal static bool LegacyLan(string mode){return mode=="OC"||mode=="N24C"||mode=="N24V"||mode=="N24E";}
    internal static bool Hd(string mode){return mode=="N24V"||mode=="N24G";}
    internal static string Info(string name){return "Kexts/"+name+".kext/Contents/Info.plist";}
    internal static readonly string[] Radios={"0489:E130","0BDA:8922","0BDA:D922","0BDA:D923","13D3:3616","13D3:3617"};
    internal static readonly string[] Wlans={"8922","892B"};
    internal static readonly Dictionary<string,string> Original=new Dictionary<string,string>(StringComparer.Ordinal){
        {Gpu,"10e4948fd1522a43a2cd00f23cd9ee576f34d50b078dcc96a0328c86a58ad162"},
        {Wlan,"d305aff56332dfbf6c317acad6d508f6a4ea9a6ed7b91f4996ae749b8ba9517f"},
        {Bt,"18b88e4ff270aee82262ac11a489f8d3b6c65abc8fedb5878e997c163d97c57b"}
    };
    static readonly Dictionary<string,string> Targets=new Dictionary<string,string>(StringComparer.Ordinal){
        {"HackbookRadeon/743F","5461835f752d3fc45d8f075260dfaee4158fd88f906443ce36009ce0f53f1d75"},
        {"AirportRTW/board","3a755009c941cdbdf6da8e636ecbcde60ab9753ffcaea3ea1a62c01bbc5e5493"},
        {"AirportRTW/8922","55329b77e5e7168583fe01f58c0770cb6244142208a41bde5ff08f2651b3fbb1"},
        {"AirportRTW/892B","03f58ebfae1de8fe35519e71e58e5a6ab152724bfd3272ee0a1044bded8ce436"},
        {"RealtekBluetoothFirmware/board","9cfe92d3369ab7e66f954a3355168e2494938e4268388819998eb608bced6264"},
        {"RealtekBluetoothFirmware/0489:E130","10524b5b0e73b4fea924b0f91544b1a4f4bfeaab9ccb09df3cd762f285691c48"},
        {"RealtekBluetoothFirmware/0BDA:8922","1740ad3ad9baa443eecd01ed4babfc473065e86333c236171b60feb83e6edd58"},
        {"RealtekBluetoothFirmware/0BDA:D922","17ceb16660684512edade41e940047f6dac8f1eade2aa09d00ed39c61f1f8cde"},
        {"RealtekBluetoothFirmware/0BDA:D923","083c46a617cd423ceeed991d1faa9fdf1d1f0ec50bace975d8fe4e90a71d052c"},
        {"RealtekBluetoothFirmware/13D3:3616","dff80ad9d370ea16c5c5101c15269009530d7cd5360098679c7f66b70382c800"},
        {"RealtekBluetoothFirmware/13D3:3617","5348d3fb99d83b9cf6be4234646beb03223f18ee86d240d62daaa3ab7824f9d2"}
    };
    // The emitter, privileged verifier and USB image verifier never accept a
    // new hardware ID or target digest from the writable media.
    internal static string Selection(string name,Hardware hw){
        if(name==Gpu){
            Util.Require(hw==null||hw.GpuOK,"独显未匹配 1002:743F，停止生成专用驱动。");
            return "743F";
        }
        Util.Require(name==Bt||name==Wlan,"没有指定这个驱动的匹配规则。");
        if(hw==null)return "board"; // portable, limited to the board family
        Util.Require(hw.Exact&&hw.Wifi,"无线模块或主板不匹配。");
        if(name==Wlan){
            var ids=hw.Devices.Where(x=>x.StartsWith("PCI 10EC:8922 ",StringComparison.Ordinal)||x.StartsWith("PCI 10EC:892B ",StringComparison.Ordinal)).ToArray();
            Util.Require(ids.Length==1,"检测到多个无线模块，请先移除额外设备。");
            return ids[0].Substring(9,4);
        }
        var radios=hw.Devices.Where(x=>x.StartsWith("USB ",StringComparison.Ordinal)&&Hardware.IsRadio(x.Substring(4)))
            .Select(x=>x.Split(' ')[1]).Distinct().ToList();
        Util.Require(hw.Bt&&radios.Count==1&&Radios.Contains(radios[0]),"无法确认板载蓝牙 USB 型号。");
        return radios[0];
    }
    // Keep the Windows preview and the companion plain text on the installer
    // consistent. Never put a serial, PCI route, user path or MAC into the text.
    internal static string Preview(Hardware h,bool lan,int layout,int alt,bool map,bool radio,bool wlan){
        string menu=SataReview.Menu(radio,wlan,layout!=0);
        var lines=new List<string>();
        lines.Add("共 "+menu.Length+" 项    "+String.Join("  ",menu.Select(k=>k.ToString())));
        lines.Add("显卡    B 限定 RX 6500 XT 743F，E 保留原始匹配表。黑屏先试 A 或 V。");
        if(lan)lines.Add("有线    RTL812xLucy 1.1.4，A / V / E"+(layout!=0?" / C":"")+" 用旧版 1.2.5。");
        else lines.Add("有线    未启用 RTL8125 扩展。");
        if(layout!=0)lines.Add("音频    AppleALC 1.9.8，主布局 "+layout+"，C / L 换 "+alt+"，D 延迟 500 毫秒。");
        else lines.Add("音频    省略板载声卡扩展，可优先试兼容的 USB 声卡。");
        lines.Add("USB     "+(map?"采用所选端口表，A / V 保留系统枚举。":"使用系统枚举。"));
        if(radio)lines.Add("蓝牙    "+(h==null?"主板系列 6 组候选":Selection(Bt,h))+"，R / T 常规，H / K 键鼠，J 排查空闲掉线。");
        else lines.Add("蓝牙    本次不加载蓝牙扩展。");
        if(wlan)lines.Add("无线    "+(h==null?"8922 / 892B":("10EC:"+Selection(Wlan,h)))+"，W / F 试用，"+(radio?"N 单测，":"")+"Y 保守协商。");
        else lines.Add("无线    本次不加载 Wi-Fi 扩展。");
        return String.Join("\r\n",lines);
    }
    static string Key(string name,string choice){return name+"/"+choice;}
    static string TargetHash(string name,Hardware hw){
        string hash;
        Util.Require(Targets.TryGetValue(Key(name,Selection(name,hw)),out hash),"当前设备没有通过审核的匹配表。");
        return hash;
    }
    static void Keep(XElement dict,params string[] names){
        var trimmed=Pl.Dict();
        foreach(var key in names){
            var value=dict.At(key);Util.Require(value.Name=="dict","匹配表结构异常。");
            trimmed.Add(new XElement("key",key),new XElement(value));
        }
        dict.ReplaceWith(trimmed);
    }
    internal static byte[] Derive(byte[] source,string name,string choice){
        string pin;
        Util.Require(Original.TryGetValue(name,out pin)&&source!=null&&source.Length<=262144&&Util.Sha(source)==pin,
            "拒绝改写来源不明或不匹配的驱动描述文件。");
        var root=Pl.Parse(source);
        var table=root.At("IOKitPersonalities");
        if(name==Gpu){
            Util.Require(choice=="743F"&&root.At("CFBundleVersion").Value=="0.2.2","显卡目标错误。");
            foreach(string personality in new[]{"Controller24","Accelerator24","Library","Wrangler"}){
                var match=table.At(personality);
                Util.Require(match.On("IOPropertyMatch/HackbookRadeon")&&match.At("IOPCIMatch").Value.Split(' ').Contains("0x743F1002"),"显卡匹配表不完整。");
                match.Set("IOPCIMatch","0x743F1002");
            }
            Keep(table,"Accelerator24","Controller24","Library","Service","Wrangler");
        }else if(name==Bt){
            Util.Require((choice=="board"||Radios.Contains(choice))&&root.At("CFBundleVersion").Value=="1.0.3","蓝牙目标错误。");
            var ids=choice=="board"?Radios:new[]{choice};
            var keys=ids.Select(id=>"RealtekBluetoothFirmware_"+id.Replace(':','_').ToLowerInvariant()).ToArray();
            for(int i=0;i<keys.Length;i++){
                var row=table.At(keys[i]);string[] pair=ids[i].Split(':');
                Util.Require(row.At("IOProviderClass").Value=="IOUSBHostDevice"&&
                    row.At("idVendor").Value==Convert.ToInt32(pair[0],16).ToString()&&
                    row.At("idProduct").Value==Convert.ToInt32(pair[1],16).ToString(),"蓝牙 ID 不匹配。");
            }
            Keep(table,keys);
        }else{
            Util.Require((choice=="board"||Wlans.Contains(choice))&&root.At("CFBundleVersion").Value=="2.3.3","无线目标错误。");
            var ids=choice=="board"?Wlans:new[]{choice};
            var pci=ids.Select(x=>"0x"+x.ToLowerInvariant()+"10ec").ToArray();
            var known=table.At("AirportRTW/IOPCIMatch").Value.Split(' ');
            Util.Require(pci.All(x=>known.Contains(x))&&table.At("NetworkController/IOProviderClass").Value=="IOPCIEDeviceWrapper","无线 ID 或控制器不匹配。");
            table.Set("AirportRTW/IOPCIMatch",String.Join(" ",pci));
        }
        return Pl.Export(root);
    }
    static string NameOf(string path,string mode){
        if(path==Info(Gpu)&&mode!="N24E")return Gpu;
        if(path==Info(Bt))return Bt;
        if(path==Info(Wlan))return Wlan;
        return null;
    }
    internal static byte[] Prepare(string path,byte[] source,string mode,Hardware hw){
        var name=NameOf(path,mode);if(name==null)return source;
        var file=Derive(source,name,Selection(name,hw));
        Util.Require(Util.Sha(file)==TargetHash(name,hw),"生成的设备匹配描述与固化摘要不符。");
        return file;
    }
    internal static string Expected(string path,string original,string mode,Hardware hw){
        string name=NameOf(path,mode);if(name==null)return original;
        Util.Require(original==Original[name],"驱动来源记录不一致。");
        return TargetHash(name,hw);
    }
 }
}
