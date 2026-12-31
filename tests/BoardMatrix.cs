using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace TwinBoot {
 internal static class BoardMatrix {
    internal static PortSurvey Ports(Hardware hw){
        var scan=new PortSurvey();int index=0;
        foreach(var id in new[]{"1022:149C 50071458","1022:43EE 50071458"}){
            index++;hw.Controllers.Add(id);
            var hub=new HubView{Controller=id,Count=index==1?8:10};
            scan.Roots.Add(hub);
            for(int n=1;n<=hub.Count;n++){
                int span=hub.Count==8?4:3;
                int pair=n<=span?n+span:n<=span*2?n-span:0;
                hub.Ports.Add(new RootPort{Number=n,Flags=n==10?0:n==1||n==1+span?9:1,
                    Companion=pair,Protocol=n>span&&n<=2*span?4:3});
            }
            if(index==2)hw.Ports.Add(new UsbPort{Controller=id,Port=10,Kind=255,Selected=true,Device="0BDA:8922 蓝牙候选"});
        }
        scan.Evaluate(hw);
        Util.Require(scan.Ready&&scan.Radio==1&&scan.Confirmed==1&&scan.Valid==2&&scan.Proposed.Count==18,"synthetic topology");
        return scan;
    }
    public static int Run(string dest,string inputs){
        string lab=Util.Fresh(dest,"Profiles");var kit=new Assets();
        Drivers.Complete(kit,Path.Combine(lab,"Components"),new Options(),new Job(),inputs);
        DriverCases.Check(kit);
        var boot=new BootKit(kit,lab);var keys=new HashSet<string>();
        if(Environment.GetEnvironmentVariable("N24_TEST_SHARED")=="1")
            boot.SaveModule=new SharedCases(lab).Write;
        int n=0,usb=0,radios=0,wifi=0;
        ProfileGate gate=null;string group="";Options normal=null;int checkedShapes=0,negative=0;
        Action<Options,bool,bool,bool> one=(o,trial,radio,wire)=>{
            string folder=Path.Combine(lab,"P"+(++n).ToString("D3"));boot.Create(folder,o,trial,radio,wire,group.Length==4&&DriverRules.NewModes.Contains(group.Substring(3))?group.Substring(3):"");
            string root=Path.Combine(folder,"EFI","OC");
            var c=Pl.Parse(File.ReadAllBytes(Path.Combine(root,"config.plist")));
            keys.Add(c.At("PlatformInfo/Generic/SystemUUID").Value);
            var list=c.At("Kernel/Add").Elements("dict").Select(x=>x.At("BundlePath").Value).ToArray();
            var args=c.At("NVRAM/Add/"+BootKit.Nv+"/boot-args").Value;
            Util.Require(list.Contains("RestrictEvents.kext")==(trial||radio||wire)&&args.Contains("revpatch=cpuname,pci")==list.Contains("RestrictEvents.kext"),"CPU naming and slot fix");
            bool map=o.Map&&(trial||radio||wire);
            Util.Require(c.On("Booter/Quirks/SetupVirtualMap")==o.VirtualMap&&
                c.At("Booter/Quirks/ResizeAppleGpuBars").Value==(o.Rebar?"0":"-1"),"UEFI flags");
            Util.Require(args.Contains(" -radeondbg")== (o.DebugGpu&&trial)&&args.Contains("-radvesa")==!trial,"graphics flags");
            Util.Require(args.Split(' ').Contains("-rtbtlefix")==o.HidTrial&&(!o.HidTrial||(radio&&!wire)),"keyboard workaround isolated");
            bool ownAudio=group=="N24D"||group=="N24Z";
            Util.Require(list.Contains("N24Zen.kext")== (group=="N24Z")&&list.Contains("N24ALC.kext")== (o.UseSound&&ownAudio)&&
                list.Contains("AppleALC.kext")== (o.UseSound&&!ownAudio)&&args.Split(' ').Contains("alcid="+o.Layout)==o.UseSound,"audio layout");
            Util.Require(list.Contains(DriverRules.BtFor(group)+".kext")==radio&&list.Contains("N24BT.kext")==(radio&&(group=="N24J"||group=="N24U"||group=="N24Z"))&&list.Contains("AirportRTW.kext")==(wire&&!DriverRules.IsAir(group))&&list.Contains("N24Air.kext")==DriverRules.IsAir(group),"radio dependency grouping");
            Util.Require(list.Contains("N24Radeon.kext")== (group=="N24X"||group=="N24U"||group=="N24Z")&&list.Count(s=>new[]{"HackbookRadeon.kext","N24Radeon.kext","WhateverGreen.kext"}.Contains(s))==1,"GPU variants");
            string plist=Path.Combine(root,PortMap.Item);Util.Require(list.Contains("B550Ports.kext")==map&&File.Exists(plist)==map,"map/fallback");
            if(map){var data=File.ReadAllBytes(plist);PortMap.Check(data);usb++;}
            string mode=group;
            if(mode.Length==0)mode=wire?(trial?"N24W":"N24F"):radio?(trial?"N24R":"N24T"):trial?"N24B":"OC";
            bool legacy=new[]{"OC","N24C","N24E"}.Contains(mode), rebuilt=mode=="N24V"||mode=="N24Z";
            Util.Require(list.Contains("LucyRTL8125Ethernet.kext")== (o.UseNetwork&&legacy)&&list.Contains("RTL812xLucy.kext")== (o.UseNetwork&&!legacy&&!rebuilt)&&list.Contains("N24Ether.kext")== (o.UseNetwork&&rebuilt),"isolated LAN");
            bool low=mode=="N24G"||mode=="N24V";
            Util.Require(c.At("UEFI/Output/Resolution").Value==(low?"1920x1080":"Max")&&!c.On("UEFI/Output/ForceResolution"),"GOP");
            Util.Require(args.Contains(" alcdelay=500")== (mode=="N24D")&&(!args.Contains("alcdelay")||o.UseSound),"codec delay");
            Util.Require(args.Contains(" -amdzenro amdzen.gov=none amdzen.idle=0")== (mode=="N24P")&&
                list.Contains("AMDZenPM.kext")== (mode=="N24P")&&list.Contains("AMDZenSMC.kext")== (mode=="N24P"),"telemetry isolated");
            Util.Require(args.Contains(" rtbtidle=0")== (mode=="N24J")&&(mode!="N24J"||(radio&&!wire&&!o.HidTrial)),"radio idle test");
            Util.Require(args.Contains(" -novht -noht40")== (mode=="N24Y")&&(mode!="N24Y"||(!radio&&wire)),"WLAN constraints");
            Util.Require(args.Split(' ').Count(s=>s=="-n24btshare")== ((mode=="N24U" || (mode=="N24Z"&&o.Radio))?1:0),"shared antenna requires both drivers");
            Util.Require(args.Split(' ').Contains("-nohe")== (mode=="N24Q")&&(!DriverRules.IsAir(mode)||(wire&&radio==(mode=="N24U"||(mode=="N24Z"&&o.Radio))&&trial==(mode!="N24I"))),"air isolation");
            Util.Require(mode!="N24N"||(wire&&!radio&&!list.Contains("BlueToolFixup.kext")),"wireless without BT");
            if(mode=="OC"){normal=o;gate=new ProfileGate(o.LanPath);}
            var modules=SataReview.Components(mode,normal.UseNetwork,normal.UseSound,normal.Radio,normal.Map);
            var bytes=File.ReadAllBytes(Path.Combine(root,"config.plist"));
            gate.Inspect(mode,bytes,modules);checkedShapes++;
            var properties=c.At("DeviceProperties/Add");
            bool tagged=normal.LanPath!=""&&(trial||radio||wire);
            Util.Require(properties.Elements().Any()==tagged,"LAN fallback scope");
            if(tagged)Util.Require(properties.Elements().First().Value==normal.LanPath&&
                properties.Elements("dict").Single().Data("built-in").SequenceEqual(new byte[]{1}),"built-in LAN");
            if(n==1){
                Action<Action<System.Xml.Linq.XElement>> reject=edit=>{
                    var v=Pl.Parse(bytes);edit(v);
                    try{new ProfileGate().Inspect("OC",Pl.Export(v),modules);}
                    catch(InvalidDataException){negative++;return;}
                    throw new Exception("changed profile accepted");
                };
                reject(x=>x.Set("Misc/Security/ScanPolicy",0));
                reject(x=>x.Set("Misc/Security/SecureBootModel","Changed"));
                reject(x=>x.Set("Kernel/Block",Pl.List()));
                reject(x=>x.Set("UEFI/Drivers",Pl.List()));
                reject(x=>x.Set("UEFI/Output/Resolution","1920x1080"));
                reject(x=>x.Set("UEFI/Output/ForceResolution",true));
                reject(x=>x.Set("Kernel/Patch",Pl.List()));
                reject(x=>x.Set("Kernel/Add",Pl.List()));
                reject(x=>x.Set("PlatformInfo/Generic/ROM",new byte[6]));
                reject(x=>x.Set("PlatformInfo/Generic/SystemUUID","invalid"));
                reject(x=>x.Set("Booter/Quirks/ResizeAppleGpuBars",2));
                reject(x=>x.Set("Booter/Quirks/SetupVirtualMap","false"));
                reject(x=>x.Set("NVRAM/Add/"+BootKit.Nv+"/boot-args",args+" unrecognized"));
                reject(x=>x.At("NVRAM/Add/"+BootKit.Nv).Add(Pl.Dict()));
                reject(x=>x.Set("Misc/Boot/Timeout",42));
                reject(x=>x.Set("DeviceProperties/Add",Pl.Dict("PciRoot(0x0)",Pl.Dict("built-in",new byte[]{1}))));
                reject(x=>x.At("Kernel/Add").Elements().First().Set("ExecutablePath","unmatched"));
                reject(x=>x.At("Kernel/Add").Elements().First().Set("Enabled",false));
                reject(x=>x.At("ACPI/Add").Elements().First().Set("Path","Other.aml"));
            }
            if(radio)radios++;if(wire)wifi++;
        };
        Action<Options> compatibility=o=>{
            var s=o.Minimal(false);var m=o.Minimal(true);
            Util.Require(!s.Map&&!s.UseSound&&!s.UseNetwork&&!s.Radio&&!s.Wireless&&!s.DebugGpu&&s.VirtualMap==o.VirtualMap&&m.VirtualMap!=s.VirtualMap,"minimal and alternate map");
            group="N24S";one(s,false,false,false);group="N24M";one(m,false,false,false);
            if(o.UseSound){
                var alt=o.AlternateAudio();Util.Require(alt.Layout!=o.Layout&&BoardFit.Layouts(o.Hw).Contains(alt.Layout),"alternate codec");
                group="N24C";one(alt,false,false,false);group="N24L";one(alt,true,false,false);
            }
            if(o.Radio){
                var hid=o.Hid();group="N24H";one(hid,true,true,false);group="N24K";one(hid,false,true,false);
            }
            foreach(var key in new[]{"V","G","E","D","P","N","J","Y","I","O","Q","U","X","Z"}){
                if((key=="D"&&!o.UseSound)||(key=="N"&&!(o.Radio&&o.Wireless))||(key=="J"&&!o.Radio)||(key=="Y"&&!o.Wireless)||
                    (DriverRules.IsAir("N24"+key)&&(!o.Wireless||(key=="U"&&!o.Radio))))continue;
                group="N24"+key;one(o,key!="V"&&key!="I",key=="J"||key=="U"||(key=="Z"&&o.Radio),key=="N"||key=="Y"||DriverRules.IsAir(group));
            }
            group="";Util.Require(!o.HidTrial&&o.UseSound==(o.Layout>0),"preserve default settings");
        };
        foreach(int id in BoardFit.Layouts(SataMedia.Sample())){
            var hw=SataMedia.Sample();var survey=Ports(hw);var fit=BoardFit.Auto(hw,survey);
            fit.AudioId=id;fit.Debug=id==5;fit.VirtualMap=id==1;
            fit.Rebar=id==69;var o=SataFiles.OptionsFor(hw,survey,fit);Util.Require(o.Rebar==fit.Rebar,"stored ReBAR");
            one(o,false,false,false);one(o,true,false,false);compatibility(o);
            if(id==3||id==69||id==0){one(o,true,true,false);one(o,false,true,false);one(o,true,true,true);one(o,false,true,true);}
        }
        foreach(var mode in new[]{"no-net","no-audio","no-bt","no-wifi","unknown-codec","1168","mixed","892B","wired-only"}){
            var h=SataMedia.Sample();
            if(mode=="no-net")h.Devices.RemoveAt(0);
            if(mode=="no-audio")h.Devices.RemoveAt(1);
            if(mode=="no-bt")h.Devices.RemoveAt(3);
            if(mode=="no-wifi")h.Devices.RemoveAt(2);
            if(mode=="unknown-codec")h.Devices[1]="HDA 10EC:0897 Audio";
            if(mode=="1168")h.Devices[1]="HDA 10EC:1168 Audio";
            if(mode=="mixed")h.Devices.Add("USB 13D3:3617 Bluetooth");
            if(mode=="892B")h.Devices[2]="PCI 10EC:892B Wireless";
            if(mode=="wired-only")h.Devices.RemoveRange(1,3);
            var opt=SataFiles.OptionsFor(h);
            if(mode=="mixed"||mode=="no-bt"||mode=="no-wifi")Util.Require(!opt.Radio,"ambiguous radio");
            if(mode=="unknown-codec"||mode=="no-audio")Util.Require(!opt.UseSound,"unknown codec");
            one(opt,false,false,false);one(opt,true,opt.Radio,opt.Wireless);compatibility(opt);
        }
        foreach(bool want in new[]{false,true}){
            var hw=SataMedia.Sample();
            hw.Devices[0]="PCI 10EC:8125 SUBSYS E0001458 REV 05 Net";
            hw.LanLocation="PCIROOT(0)#PCI(0102)#PCI(0000)#PCI(0800)#PCI(0000)";
            var survey=Ports(hw);var fit=BoardFit.Auto(hw,survey);fit.InternalLan=want;
            var o=SataFiles.OptionsFor(hw,survey,fit);
            Util.Require((o.LanPath!="")==want,"real endpoint option");
            one(o,false,false,false);one(o,true,false,false);
            if(want){
                var b=File.ReadAllBytes(Path.Combine(lab,"P"+n.ToString("D3"),"EFI","OC","config.plist"));
                var l=SataReview.Components("N24B",true,true,true,true);
                foreach(var change in new[]{Pl.Dict(),Pl.Dict(o.LanPath,Pl.Dict("built-in","01")),
                  Pl.Dict(o.LanPath,Pl.Dict("built-in",new byte[]{2})),Pl.Dict(o.LanPath,Pl.Dict("another",1)),
                  Pl.Dict(o.LanPath.Replace("0x8","0xA"),Pl.Dict("built-in",new byte[]{1}))}){
                    var bad=Pl.Parse(b);bad.Set("DeviceProperties/Add",change);
                    try{gate.Inspect("N24B",Pl.Export(bad),l);}
                    catch(InvalidDataException){negative++;continue;}
                    throw new Exception("unrecognized built-in property accepted");
                }
            }
            one(o,true,true,false);one(o,false,true,false);
            one(o,true,true,true);one(o,false,true,true);compatibility(o);
        }
        Util.Require(checkedShapes==n&&negative==24,"profile template checks");
        Console.WriteLine("PASS structural validation of "+checkedShapes+" generated OC configs, "+negative+" altered templates rejected");
        Util.Require(keys.Count==1,"identity split");
        Console.WriteLine("PASS "+n+" real OpenCore configurations accepted by bundled ocvalidate, one shared local identity");
        Console.WriteLine("Mapped "+usb+" Bluetooth "+radios+" Wi-Fi "+wifi+"; fallback A has no map; codec checks, ReBAR, debug and VM choices verified.");
        Console.WriteLine("Only files were created. No physical disks, firmware or network.");
        return 0;
    }
 }
}
