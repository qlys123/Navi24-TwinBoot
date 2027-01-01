using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.IO;

namespace TwinBoot {
 // IOKit matching dictionaries are generated separately from binary assembly.
 // Keep executable, bundle ID, firmware, dependency and OS declarations intact.
 internal static class DriverRules {
    internal const string Gpu="HackbookRadeon", Wlan="AirportRTW", Bt="RealtekBluetoothFirmware";
    internal const string Lan="RTL812xLucy", Old="LucyRTL8125Ethernet";
    internal const string Air="N24Air",AirPath="Kexts/N24Air.kext/Contents/",AirCompat=" -nohe",Share=" -n24btshare";
    internal const string AirDigest="eda3d341de182e14f6dbefcd62efa6ce7020793b67b4336715a6498433895ff7";
    internal static bool IsAir(string mode){return mode=="N24I"||mode=="N24O"||mode=="N24Q"||mode=="N24U"||mode=="N24Z";}
    internal static void AddAirPins(IDictionary<string,string> pins){
        pins.Add(AirPath+"Info.plist",Original[Air]);
        pins.Add(AirPath+"MacOS/N24Air",AirDigest);
        pins.Add(AirPath+"Resources/LICENCE.rtlwifi_firmware.txt","f0f60e6d425b98fc1cb25eaf0668e3a3aa972c1b6b13d8cd1d365cd52d0c71d3");
        pins.Add(AirPath+"Resources/NOTICE.txt","1a11e369362156a5c4206645d6ce5fe4ed7f7d98b0cb755a9433c249bf08c15e");
        pins.Add(AirPath+"Resources/GPL-2.0.txt","8177f97513213526df2cf6184d8ff986c675afb514d4e68a404010521b880643");
    }
    internal const string BtNew="N24BT",BtPath="Kexts/N24BT.kext/Contents/";
    internal const string BtDigest="afb8c760f0aa0e00923c4dcc6a130afff6d75b2c1cc816e1a58c4424f88caf6d";
    internal static string BtFor(string mode){return mode=="N24J"||mode=="N24U"||mode=="N24Z"?BtNew:Bt;}
    internal static void AddBtPins(IDictionary<string,string> pins){
        pins.Add(BtPath+"Info.plist",Original[BtNew]);
        pins.Add(BtPath+"MacOS/N24BT",BtDigest);
        pins.Add(BtPath+"Resources/LICENCE.rtlwifi_firmware.txt","a61351665b4f264f6c631364f85b907d8f8f41f8b369533ef4021765f9f3b62e");
        pins.Add(BtPath+"Resources/GPL-3.0.txt","3972dc9744f6499f0f9b2dbf76696f2ae7ad8af9b23dde66d6af86c9dfb36986");
    }
    internal const string Card="N24Radeon",CardPath="Kexts/N24Radeon.kext/Contents/";
    internal const string CardDigest="a3ee15005eeafd5f842a566c89a7c409e02bcea5d2c8b9052d4762715558abd7";
    internal static string GpuFor(string mode){return mode=="N24X"||mode=="N24U"||mode=="N24Z"?Card:Gpu;}
    internal static void AddCardPins(IDictionary<string,string> pins){
        pins.Add(CardPath+"Info.plist","660dd28733f0778c7ac76735b1a9661fa8f2e4f5b95f687a9146faba93903fd8");
        pins.Add(CardPath+"MacOS/N24Radeon",CardDigest);
        pins.Add(CardPath+"Resources/LICENSE","cce8587d54b22332c3d1150c43813e88171d8aae905436e58d38707cd94404cd");
        pins.Add(CardPath+"Resources/LICENSE-AMD.txt","95944ca788030e856a8f425e7f2de78354897a01c52964e045d07af944ec7b63");
        pins.Add(CardPath+"Resources/Lilu-LICENSE.txt","74c3ca48189b796b0d262866e67de8efba77a71516667ce68dc3a8f13c2a3c57");
    }
    internal const string Ether="N24Ether",EtherPath="Kexts/N24Ether.kext/Contents/";
    internal const string EtherDigest="575ea952a35c2e2b9ef4e2ac6c68ab6310a2dac8b0cbec9ffad20dd1933baed9";
    internal static string LanFor(string mode){
        if(mode=="N24V"||mode=="N24Z")return Ether;
        return LegacyLan(mode)?Old:Lan;
    }
    internal static void AddEtherPins(IDictionary<string,string> pins){
        pins.Add(EtherPath+"Info.plist","47afedef8f843888d31f6d7dd8fbf3451dae461aa62ecabf45e9ead231da2ee2");
        pins.Add(EtherPath+"MacOS/N24Ether",EtherDigest);
        pins.Add(EtherPath+"Resources/GPL-2.0.txt","e6d6a009505e345fe949e1310334fcb0747f28dae2856759de102ab66b722cb4");
    }
    internal const string Audio="N24ALC",Meter="N24Zen";
    internal static string AudioFor(string mode){return mode=="N24D"||mode=="N24Z"?Audio:"AppleALC";}
    internal static void AddBoardPins(IDictionary<string,string> pins){
        pins.Add("Kexts/N24ALC.kext/Contents/Info.plist","8eecfb1b702c3cedb2c101eeb434f677bfa33d926e2b2b8220cb524f147dcef5");
        pins.Add("Kexts/N24ALC.kext/Contents/MacOS/N24ALC","36a665dd99bf8aae22faf9514db17c3780941754d894aa94ef417da75afbcf46");
        pins.Add("Kexts/N24ALC.kext/Contents/Resources/AppleALC-LICENSE.txt","49f8ba3af70ae3fe5883f68759f7ddab40bd665b35439ea6b3f72f1b5b3229f7");
        pins.Add("Kexts/N24ALC.kext/Contents/Resources/Lilu-LICENSE.txt","74c3ca48189b796b0d262866e67de8efba77a71516667ce68dc3a8f13c2a3c57");
        pins.Add("Kexts/N24Zen.kext/Contents/Info.plist","903c608d9cecb9c74298b4b1505d93e93bb89e16a71d0838b55179377392158e");
        pins.Add("Kexts/N24Zen.kext/Contents/MacOS/N24Zen","3bd953113ab724f81978f91b91d70d5bc31b3023b596606a3b32ecdcdab4893f");
    }
    internal const string Sensors=" -amdzenro amdzen.gov=none amdzen.idle=0";
    internal const string Delay=" alcdelay=500";
    // J suppresses only the patcher's own 2000 ms USB idle request.
    // Y requests conservative HT/VHT capabilities from the WLAN extension.
    internal const string BtIdle=" rtbtidle=0", WifiCompat=" -novht -noht40";
    internal const string NewModes="VGEDPNJYIOQUXZ";
    internal const string FullMenu="ABRTWFSMCLKHVGEDPNJYIOQUXZ";
    internal static readonly string[] Modes={"OC","N24B","N24R","N24T","N24W","N24F","N24S","N24M","N24C","N24L","N24K","N24H","N24V","N24G","N24E","N24D","N24P","N24N","N24J","N24Y","N24I","N24O","N24Q","N24U","N24X","N24Z"};
    internal static bool Wired(IEnumerable<string> list){return list.Contains(Lan)||list.Contains(Old)||list.Contains(Ether);}
    internal static bool LegacyLan(string mode){return mode=="OC"||mode=="N24C"||mode=="N24E";}
    internal static bool Hd(string mode){return mode=="N24V"||mode=="N24G";}
    internal static string Info(string name){return "Kexts/"+name+".kext/Contents/Info.plist";}
    internal static readonly string[] Radios={"0489:E130","0BDA:8922","0BDA:D922","0BDA:D923","13D3:3616","13D3:3617"};
    internal static readonly string[] Wlans={"8922","892B"};
    internal static readonly Dictionary<string,string> Original=new Dictionary<string,string>(StringComparer.Ordinal){
        {BtNew,"cbf7ed526c15948e13fae17169e04e20075aa800d7aeb38b407da60485444c0c"},
        {Gpu,"10e4948fd1522a43a2cd00f23cd9ee576f34d50b078dcc96a0328c86a58ad162"},
        {Air,"7c4bad7b2a39d2cb056a58512084b92c7d8d839d45d9e05df7f97026367e70a0"},
        {Wlan,"d305aff56332dfbf6c317acad6d508f6a4ea9a6ed7b91f4996ae749b8ba9517f"},
        {Bt,"18b88e4ff270aee82262ac11a489f8d3b6c65abc8fedb5878e997c163d97c57b"}
    };
    static readonly Dictionary<string,string> Targets=new Dictionary<string,string>(StringComparer.Ordinal){
        {"N24BT/board","94337a2343938f0fcab0555d197e00bc688f4d4fd385d6ae21b5e8666b9a53d1"},
        {"N24BT/0489:E130","f09275f037189f720b1ad6b5294a39b7f5c2ce42bd522fbe922fd6f12925b6e1"},
        {"N24BT/0BDA:8922","cdb82d9620f7db97fe780c11447095b2b45d6e6fea849c31b952e742fc7ec7d2"},
        {"N24BT/0BDA:D922","3bb96e8a5d1a151faf1d6eaa9103a97a989c9237a438f275a0a3020c630bfce6"},
        {"N24BT/0BDA:D923","73deef9c53467705d76ab4b224da9cc6a7750db5434b7c0dee857b41078da930"},
        {"N24BT/13D3:3616","6f10b228c6903b5676368cb5b88480e593fcc2ccf1e73bd39308bcf0deb15d35"},
        {"N24BT/13D3:3617","c427b775619a28b6685eab8f6b491fd2fa7247e049b72b9276d902374c3bf0fb"},
        {"HackbookRadeon/743F","5461835f752d3fc45d8f075260dfaee4158fd88f906443ce36009ce0f53f1d75"},
        {"N24Air/board","7c4bad7b2a39d2cb056a58512084b92c7d8d839d45d9e05df7f97026367e70a0"},
        {"N24Air/8922","97176d0deca180653240bc970bda9274fdcda0eef8188ea11764cc62b43707bc"},
        {"N24Air/892B","0399f62d4058b204e0b1448d2c80371fd825d5ffc4ac16828f63d68db07424e8"},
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
        Util.Require(name==Bt||name==BtNew||name==Wlan||name==Air,"没有指定这个驱动的匹配规则。");
        if(hw==null)return "board"; // portable, limited to the board family
        Util.Require(hw.Exact&&hw.Wifi,"无线模块或主板不匹配。");
        if(name==Wlan||name==Air){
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
        lines.Add("显卡    B 试验版，X 改用 N24Radeon 单卡版，E 上游原包。黑屏先试 A 或 V。");
        if(lan)lines.Add("有线    V / Z 用 N24Ether，B 用 RTL812xLucy 1.1.4，A / E"+(layout!=0?" / C":"")+" 用旧版 1.2.5。");
        else lines.Add("有线    未启用 RTL8125 扩展。");
        if(layout!=0)lines.Add("音频    AppleALC 1.9.8，主布局 "+layout+"，C / L 换 "+alt+"，D 用 N24ALC，板载延迟 500 毫秒。");
        else lines.Add("音频    省略板载声卡扩展，可优先试兼容的 USB 声卡。");
        lines.Add("USB     "+(map?"采用所选端口表，A / V 保留系统枚举。":"使用系统枚举。"));
        if(radio)lines.Add("蓝牙    "+(h==null?"主板系列 6 组候选":Selection(Bt,h))+"，R / T 原版，H / K 键鼠，J 用 N24BT 关闭空闲请求。");
        else lines.Add("蓝牙    本次不加载蓝牙扩展。");
        if(wlan)lines.Add("无线    "+(h==null?"8922 / 892B":("10EC:"+Selection(Wlan,h)))+"，W / F 试用，"+(radio?"N 单测，":"")+"Y 保守协商。");
        else lines.Add("无线    本次不加载 Wi-Fi 扩展。");
        if(wlan)lines.Add("N24Air  I 基础显示，O 实验显卡，Q 关闭 802.11ax"+(radio?"，U 同时试 N24Radeon 与 N24BT，匹配共享天线时启用共存策略":"")+"。进桌面后用无线助手。");
        if(wlan)lines.Add("组合    Z 同时启用 N24Radeon、N24Air"+(radio?"、N24BT":"")+(lan?"、N24Ether":"")+(layout!=0?"、N24ALC":"")+"、N24Zen。排查先测 X 和 I。");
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
        if(name==Air){
            Util.Require(choice=="board"||Wlans.Contains(choice),"N24Air 无线目标错误。");
            if(choice=="board")return source;
            return Util.Utf8.GetBytes(Util.Utf8.GetString(source).Replace("0x892210ec 0x892b10ec","0x"+choice.ToLowerInvariant()+"10ec"));
        }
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
        }else if(name==Bt||name==BtNew){
            Util.Require((choice=="board"||Radios.Contains(choice))&&root.At("CFBundleVersion").Value==(name==Bt?"1.0.3":"1.2.0"),"蓝牙目标错误。");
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
        if(path==Info(BtNew))return BtNew;
        if(path==Info(Wlan))return Wlan;
        if(path==Info(Air))return Air;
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
