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
        foreach(string name in new[]{"HackbookRadeon","RealtekBluetoothFirmware","AirportRTW","N24Air","N24BT"}){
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
            foreach(string value in (name==DriverRules.Bt||name==DriverRules.BtNew)?new[]{"board","0489:E130","0BDA:8922","0BDA:D922","0BDA:D923","13D3:3616","13D3:3617"}:
                (name==DriverRules.Wlan||name==DriverRules.Air)?new[]{"board","8922","892B"}:new[]{"743F"}){
                var h=SataMedia.Sample();
                if(value=="board")h=null;
                else if((name==DriverRules.Bt||name==DriverRules.BtNew))h.Devices[3]="USB "+value+" Bluetooth";
                else if((name==DriverRules.Wlan||name==DriverRules.Air))h.Devices[2]="PCI 10EC:"+value+" WLAN";
                var b=DriverRules.Prepare(path,info,"N24W",h);
                string expected=DriverRules.Expected(path,raw,"N24W",h);
                Util.Require(expected==Util.Sha(b)&&(raw!=expected||(name==DriverRules.Air&&value=="board"))&&seen.Add(expected)&&Util.Sha(info)==raw,"unstable match ");
                var table=Pl.Parse(b).At("IOKitPersonalities");
                if((name==DriverRules.Bt||name==DriverRules.BtNew)){
                    Util.Require(table.Elements("key").Count()==(value=="board"?6:1),"USB scope");
                    Util.Require(!table.Elements("key").Any(k=>k.Value.ToLowerInvariant().Contains("generic")),"generic USB match");
                }else if((name==DriverRules.Wlan||name==DriverRules.Air)){
                    string ids=table.At(name+"/IOPCIMatch").Value.ToUpperInvariant();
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
        var template=kit.Get("N24Air.template");var source=kit.Get("Kexts/AirportRTW.kext/Contents/MacOS/AirportRTW");
        var badT=(byte[])template.Clone();badT[badT.Length-1]^=1;
        var badS=(byte[])source.Clone();badS[21770272]^=1;
        no(()=>Drivers.AssembleAir(badT,source));no(()=>Drivers.AssembleAir(template,badS));
        no(()=>Drivers.AssembleAir(template,new byte[2]));no(()=>Drivers.AssembleAir(null,source));
        Util.Require(Util.Sha(Drivers.AssembleAir(template,source))==DriverRules.AirDigest,"RTL8922A firmware binding");
        var btTemplate=kit.Get("N24BT.template");var btSource=kit.Get("Kexts/RealtekBluetoothFirmware.kext/Contents/MacOS/RealtekBluetoothFirmware");
        foreach(int pos in new[]{749248,96028,0}){
            var wrong=(byte[])btSource.Clone();wrong[pos]^=1;
            no(()=>Drivers.AssembleBt(btTemplate,wrong));
        }
        var corrupt=(byte[])btTemplate.Clone();corrupt[0]^=1;
        no(()=>Drivers.AssembleBt(corrupt,btSource));no(()=>Drivers.AssembleBt(btTemplate,null));
        Util.Require(Util.Sha(Drivers.AssembleBt(btTemplate,btSource))==DriverRules.BtDigest,"N24BT firmware binding");
        var card=kit.Get("N24Radeon.template");var driver=kit.Get("Kexts/HackbookRadeon.kext/Contents/MacOS/HackbookRadeon");
        var wrongGpu=(byte[])driver.Clone();wrongGpu[1744896]^=1;
        no(()=>Drivers.AssembleCard(card,wrongGpu));no(()=>Drivers.AssembleCard(card,new byte[0]));
        var wrongT=(byte[])card.Clone();wrongT[28672]^=1;
        no(()=>Drivers.AssembleCard(wrongT,driver));no(()=>Drivers.AssembleCard(null,driver));
        Util.Require(Util.Sha(Drivers.AssembleCard(card,driver))==DriverRules.CardDigest,"N24Radeon firmware");
        var ether=kit.Get("N24Ether.template");var lucy=kit.Get("Kexts/RTL812xLucy.kext/Contents/MacOS/RTL812xLucy");
        var result=Drivers.AssembleEther(ether,lucy);
        Util.Require(Util.Sha(result)==DriverRules.EtherDigest&&Util.Sha(ether)=="29ed3e7d1ec6c0e0ea7b2929e3320139c72b1070b0c8e9fed54ffa8a41e369c6","N24Ether firmware and immutable input");
        foreach(int off in new[]{269680,178496,178688,178944,179200,180736,182272,182416,182560,183008,183696,193408,197248,198048,198208,207824,208336,211200,216288,218496,219184,226704,227264,227744,255712,256464}){
            var broken=(byte[])lucy.Clone();broken[off]^=1;
            no(()=>Drivers.AssembleEther(ether,broken));
        }
        no(()=>Drivers.AssembleEther(ether,null));no(()=>Drivers.AssembleEther(null,lucy));
        var damaged=(byte[])ether.Clone();damaged[245840]=7;
        no(()=>Drivers.AssembleEther(damaged,lucy));
        Util.Require(seen.Count==21&&rejects==62,"driver case count");
        Console.WriteLine("PASS 21 pinned IOKit match tables, exact Wi-Fi, Bluetooth, RTL8125 and GPU assembly and 62 rejected changes or ambiguous matches.");
    }
 }
}
