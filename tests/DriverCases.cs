using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace TwinBoot {
 internal static class DriverCases {
    public static void Check(Assets kit){
        int rejects=0;var seen=new HashSet<string>();
        Action<Action> no=act=>{
            try{act();}catch(InvalidDataException){rejects++;return;}
            throw new Exception("untrusted match was accepted");
        };
        var hw=SataMedia.Sample();
        foreach(string name in new[]{"HackbookRadeon","RealtekBluetoothFirmware","AirportRTW"}){
            string path=DriverRules.Info(name);
            byte[] info=kit.Get(path);
            string raw=Util.Sha(info);
            var broken=info.ToArray();broken[broken.Length-1]^=1;
            no(()=>DriverRules.Prepare(path,broken,"N24W",hw));
            no(()=>DriverRules.Expected(path,new string('0',64),"N24W",hw));
            no(()=>DriverRules.Derive(info,name,"ffff"));
            string bin="Kexts/"+name+".kext/Contents/MacOS/"+name;
            byte[] binary=kit.Get(bin);
            Util.Require(object.ReferenceEquals(DriverRules.Prepare(bin,binary,"N24W",hw),binary),"binary mutation");
            foreach(string value in name==DriverRules.Bt?new[]{"board","0489:E130","0BDA:8922","0BDA:D922","0BDA:D923","13D3:3616","13D3:3617"}:
                name==DriverRules.Wlan?new[]{"board","8922","892B"}:new[]{"743F"}){
                var h=SataMedia.Sample();
                if(value=="board")h=null;
                else if(name==DriverRules.Bt)h.Devices[3]="USB "+value+" Bluetooth";
                else if(name==DriverRules.Wlan)h.Devices[2]="PCI 10EC:"+value+" WLAN";
                var b=DriverRules.Prepare(path,info,"N24W",h);
                string expected=DriverRules.Expected(path,raw,"N24W",h);
                Util.Require(expected==Util.Sha(b)&&raw!=expected&&seen.Add(expected)&&Util.Sha(info)==raw,"unstable match ");
                var table=Pl.Parse(b).At("IOKitPersonalities");
                if(name==DriverRules.Bt){
                    Util.Require(table.Elements("key").Count()==(value=="board"?6:1),"USB scope");
                    Util.Require(!table.Elements("key").Any(k=>k.Value.ToLowerInvariant().Contains("generic")),"generic USB match");
                }else if(name==DriverRules.Wlan){
                    string ids=table.At("AirportRTW/IOPCIMatch").Value.ToUpperInvariant();
                    Util.Require(ids==(value=="board"?"0X892210EC 0X892B10EC":"0X"+value+"10EC"),"PCI scope");
                }else{
                    Util.Require(table.Elements("key").Count()==5&&table.At("Library/IOPCIMatch").Value=="0x743F1002","GPU scope");
                    Util.Require(DriverRules.Expected(path,raw,"N24E",h)==raw&&object.ReferenceEquals(info,DriverRules.Prepare(path,info,"N24E",h)),"legacy GPU match");
                }
            }
        }
        hw.RadioDevices=2;no(()=>DriverRules.Selection(DriverRules.Bt,hw));
        Util.Require(!BoardFit.CanBt(hw)&&hw.Wifi,"same USB ID twice");
        hw=SataMedia.Sample();hw.WifiFunctions=2;no(()=>DriverRules.Selection(DriverRules.Wlan,hw));
        Util.Require(!BoardFit.CanBt(hw)&&!hw.Wifi,"same PCI ID twice");
        hw=SataMedia.Sample();hw.Devices.Add("PCI 10EC:892B WLAN");no(()=>DriverRules.Selection(DriverRules.Wlan,hw));
        hw=SataMedia.Sample();hw.Devices.Add("USB 13D3:3616 Bluetooth");no(()=>DriverRules.Selection(DriverRules.Bt,hw));
        hw=SataMedia.Sample();hw.Cards.Clear();no(()=>DriverRules.Selection(DriverRules.Gpu,hw));
        Util.Require(seen.Count==11&&rejects==14,"driver case count");
        Console.WriteLine("PASS 11 pinned IOKit match tables, raw GPU fallback, unchanged binaries and 14 rejected changes or ambiguous matches.");
    }
 }
}
