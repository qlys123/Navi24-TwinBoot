using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.IO;
using System.Text;
using System.Collections.Generic;

namespace TwinBoot {
 internal static class BoardCases {
    const string Id="1022:149C 50071458";
    internal static PortSurvey Populate(Hardware h){
        h.Controllers.Add(Id);
        h.Ports.Add(new UsbPort{Controller=Id,Port=1,Device="0BDA:8922 蓝牙候选",Kind=255,Selected=true});
        var snap=new PortSurvey();var hub=new HubView{Controller=Id,Count=6};snap.Roots.Add(hub);
        int[] paired={0,5,6,0,2,3};
        for(int i=0;i<6;i++){
            hub.Ports.Add(new RootPort{Number=i+1,Flags=i==0?0:i==2||i==5?9:1,
                Companion=paired[i],Protocol=i<4?3:4});
        }
        snap.Evaluate(h);return snap;
    }
    static int count;
    static void Expect(bool ok,string label){if(!ok)throw new Exception("board failed "+label);count++;Console.WriteLine("PASS "+label);}
    static void Bad(Action run,string label){try{run();}catch(InvalidDataException){Expect(true,label);return;}throw new Exception("allowed "+label);}
    static void Case(Action<Hardware,PortSurvey,HubView> breakIt,string label){
        var hw=LabChecks.Sample();var snap=Populate(hw);breakIt(hw,snap,snap.Roots[0]);snap.Evaluate(hw);
        Expect(!BoardFit.CanMap(hw,snap)&&!BoardFit.Auto(hw,snap).Map,label);
    }
    internal static void View(Action<Window,string,int,int> shot){
        var h=LabChecks.Sample();var ports=Populate(h);
        h.Devices[0]="PCI 10EC:8125 SUBSYS E0001458 REV 05 Net";h.LanLocation=LanTest;
        ports.Roots[0].Ports[0].Attached="0BDA:8922";ports.Evaluate(h);
        h.Hdmi=1;h.ApertureMiB=4096;h.FastBootSetting=1;
        var screen=new Bench(PageKind.Check);screen.Describe(Assessment.Inspect(h,null,ports));
        shot(screen.Window,"Check",784,865);
        ((Expander)screen.Window.FindName("BoardOpen")).IsExpanded=true;
        shot(screen.Window,"Board",790,1500);
        shot(screen.Window,"BoardCompact",574,515);
    }
    const string LanTest="PCIROOT(0)#PCI(0102)#PCI(0000)#PCI(1C07)#PCI(0000)";
    const string LanTarget="PciRoot(0x0)/Pci(0x1,0x2)/Pci(0x0,0x0)/Pci(0x1C,0x7)/Pci(0x0,0x0)";
    static void NetworkCases(){
        var h=LabChecks.Sample();var scan=Populate(h);h.LanLocation=LanTest;
        Expect(h.BuiltInPath==""&&!BoardFit.Auto(h,scan).InternalLan,"unknown subsystem keeps standard LAN driver");
        h.Devices[0]="PCI 10EC:8125 SUBSYS E0001458 REV 05 Net";
        Expect(h.BuiltInPath==LanTarget,"location path to bounded PCI device and function pairs");
        var chosen=BoardFit.Auto(h,scan);var token=chosen.Encode(h,scan);
        Expect(chosen.InternalLan&&BoardFit.Decode(token,h,scan).InternalLan&&!token.Contains("Pci"),"sealed local onboard Ethernet selection");
        string snapshot=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(h);
        Expect(!snapshot.Contains("PCIROOT(")&&!snapshot.Contains("PciRoot("),"no physical route in exported reports");
        var properties=ProfileGate.Properties(h.BuiltInPath,true);
        Expect(properties.Elements("key").Single().Value==LanTarget&&properties.Elements("dict").Single().Data("built-in").SequenceEqual(new byte[]{1}),"exact one-byte built-in marker");
        Expect(!ProfileGate.Properties(h.BuiltInPath,false).Elements().Any(),"fallback profiles have no PCI properties");
        chosen.InternalLan=false;Expect(!BoardFit.Decode(chosen.Encode(h,scan),h,scan).InternalLan,"LAN tagging optional");
        h.LanLocation=LanTest.Replace("1C07","1D07");Bad(()=>BoardFit.Decode(token,h,scan),"changed PCI location invalidates previous selection");
        h.LanLocation=LanTest;h.Devices.Add("PCI 10EC:8125 SUBSYS FFFF1458 Net");
        Expect(h.BuiltInPath=="","ambiguous Ethernet kept untagged");
        foreach(string invalid in new[]{null,"",LanTest.Replace("ROOT(0)","ROOT(1)"),LanTest.Replace("0102","2000"),
                LanTest.Replace("1C07","1C08"),LanTest+"#USB(1)",LanTest+"\n",LanTest+" ",LanTest.ToLowerInvariant(),
                "PCIROOT(0)#PCI(0100)","PCIROOT(0)"+String.Concat(Enumerable.Repeat("#PCI(0000)",9))})
            Expect(Hardware.ToEthernetPath(invalid)=="","unsupported location ignored");
        foreach(var malformed in new[]{null,LanTarget+"/bad",LanTarget.Replace("0x1C","0x20"),LanTarget.Replace("0x7","0x8"),
               LanTarget.Replace("0x1C","0x01"),LanTarget+"\n",LanTarget.Replace("Root(0x0)","Root(0x1)")})
            Bad(()=>ProfileGate.Properties(malformed,true),"invalid OC path rejected");
    }
    static void DescriptorCases(){
        foreach(string id in Hardware.BtKeys){
            var parts=id.Split(':');var b=new byte[64];
            b[0]=1;b[4]=18;b[5]=1;b[8]=224;b[21]=1;b[23]=2;b[31]=1;
            Array.Copy(BitConverter.GetBytes(Convert.ToUInt16(parts[0],16)),0,b,12,2);
            Array.Copy(BitConverter.GetBytes(Convert.ToUInt16(parts[1],16)),0,b,14,2);
            Expect(RootPorts.Attachment(1,b,35)==id,"mapped radio descriptor "+id);
            for(int len=0;len<35;len++)if(RootPorts.Attachment(1,b,len)!=null)throw new Exception("short descriptor accepted");
            Expect(RootPorts.Attachment(1,b,65)==null&&RootPorts.Attachment(2,b,35)==null,"descriptor size and requested index");
            var h=LabChecks.Sample();var survey=Populate(h);
            var root=survey.Roots[0].Ports[0];h.Devices[3]="USB "+id+" Bluetooth";h.Ports[0].Device=id+" BT";
            root.Attached=RootPorts.Attachment(1,b,35);survey.Evaluate(h);
            Expect(survey.Direct==1&&survey.Recovered==0&&survey.Radio==1&&survey.Confirmed==1,"live descriptor matches SetupAPI "+id);
            var token=BoardFit.Auto(h,survey).Encode(h,survey);
            h.Ports.Clear();survey.Evaluate(h);
            var fit=BoardFit.Auto(h,survey);
            Expect(survey.Recovered==1&&survey.Radio==1&&fit.Map&&fit.Bt&&fit.Encode(h,survey)==token&&
              survey.Proposed.Single(x=>x.Kind==255).Device==id,"restore internal port without inventing a radio or changing user identity");
            root.Flags=1;survey.Evaluate(h);
            Expect(survey.Recovered==0&&survey.Radio==0&&!BoardFit.CanMap(h,survey),"external socket cannot fill a missing path");
            root.Flags=0;survey.Roots[0].Ports[3].Attached=id;survey.Evaluate(h);
            Expect(survey.Conflict>0&&!BoardFit.Auto(h,survey).Bt&&!BoardFit.CanMap(h,survey),"conflicting identical USB radios");
            survey.Roots[0].Ports[3].Attached=null;h.Devices[3]="USB FFFF:1234 Other";survey.Evaluate(h);
            Expect(survey.Recovered==0&&!BoardFit.Auto(h,survey).Bt,"no descriptor-only inference");
            foreach(int index in new[]{4,5,8,12,14,21,23,24,27,31}){
                var tamper=(byte[])b.Clone();tamper[index]=(byte)(index==8?9:index==21?0:255);
                if(Hardware.IsRadio(RootPorts.Attachment(1,tamper,35)))throw new Exception("malformed descriptor "+index);
            }
            b[31]=0;Expect(RootPorts.Attachment(1,b,35)=="","disconnected socket is not a descriptor");
        }
        Case((h,v,r)=>r.Ports[0].Attached="-","device disappeared during scan");
        Case((h,v,r)=>r.Ports[0].Attached="13D3:3616","changed radio identifier");
        Case((h,v,r)=>r.Ports[3].Attached="0BDA:8922","reported socket moved");
        Case((h,v,r)=>{h.Ports.Clear();r.Ports[1].Flags=0;r.Ports[1].Attached="0BDA:8922";},"paired external root socket is not internal");
        Case((h,v,r)=>{h.Ports.Clear();r.Ports[0].Flags=8;r.Ports[0].Attached="0BDA:8922";},"Type-C root is not an internal radio");
        Case((h,v,r)=>{h.Ports[0].Device="1234:5678";r.Ports[0].Attached="0BDA:8922";},"reused physical location");
    }
    static void InputCases(){
        const string Host="PCIROOT(0)#PCI(0801)#PCI(0003)",Root=Host+"#USBROOT(0)";
        string id;int port;bool via;
        for(int p=0;p<=256;p++)for(int n=0;n<8;n++){
            bool ok=InputPorts.Socket(Root+"#USB("+p+")"+String.Concat(Enumerable.Repeat("#USB(3)",n)),out id,out port,out via);
            if(ok!=(p>0&&p<=255&&n<6)||(ok&&(via!=(n!=0)||id!=Host||port!=p)))throw new Exception("path parser");
        }
        Expect(new[]{"",Root,"X"+Root+"#USB(3)",Root+"#USB(02)",Root+"#USB(4)#USB(256)",Root+"#USB(4)#USBMI(1)",Root+"#USB(3)\n"}
            .All(s=>!InputPorts.Socket(s,out id,out port,out via)),"2,056 USB path boundaries and malformed inputs");
        for(int i=0;i<12;i++){
            var hw=LabChecks.Sample();var survey=Populate(hw);
            var usb=new InputPorts();
            var c=new Dictionary<string,string>{{Host,Id}};
            var first=new UsbPort{Controller=Id,Port=2,Selected=true,Device="FADE:BABE",Kind=3};
            hw.Ports.Add(first);
            var trace=new Dictionary<uint,uint>{{10,30},{11,30},{30,40},{40,50}};
            usb.Observe(10,InputPorts.Keyboard,@"HID\VID_DDDD&PID_1111");
            usb.Observe(11,InputPorts.Mouse,@"HID\VID_DDDD&PID_2222");
            usb.Observe(30,Guid.Empty,@"USB\VID_0000&PID_0000&MI_02");
            usb.Observe(12,InputPorts.Keyboard,@"ROOT\VIRTUAL");
            usb.Observe(13,Guid.Empty,@"HID\UNKNOWN");
            usb.Plug(40,Root+"#USB(2)"+(i==1?"#USB(3)#USB(7)":""),false);
            if(i==2){usb.Observe(30,Guid.Empty,@"BTHLE\DEV_0000");}
            if(i==3){trace[30]=10;}
            if(i==4){usb.Plug(40,"bad",false);}
            if(i==5){c.Clear();}
            if(i==6){hw.Controllers.Add(Id);}
            if(i==7){trace.Remove(10);}
            if(i==8){usb.Plug(40,Root+"#USB(1)",false);}
            if(i==9){survey.Roots[0].Ports[1].Attached="";}
            if(i==10){hw.Controllers.Add("1022:149C");}
            usb.Attach(hw,c,i!=11,p=>trace.ContainsKey(p)?(uint?)trace[p]:null);
            survey.Evaluate(hw);var fit=BoardFit.Auto(hw,survey);
            if(i==2){
                Expect(fit.Map&&hw.BluetoothInput==3&&first.Input==0,"Bluetooth stops before the USB radio");
            }else if(i>2){
                Expect(survey.InputConflict&&!fit.Map&&!BoardFit.CanMap(hw,survey),"ambiguous or disconnected input "+i);
            }else{
                int role=i==0?3:7;
                Expect(fit.Map&&first.Input==role&&survey.Proposed.Single(p=>p.Port==2).Input==role&&first.Device=="USB 输入","protect USB composite receiver on root "+i);
                var copy=new Hardware{Controllers=hw.Controllers,Ports=survey.Proposed.ToList()};
                var raw=Pl.Export(PortMap.Render(copy));PortMap.Check(raw);
                Expect(!Util.Utf8.GetString(raw).Contains("输入")&&!hw.Summary().Contains("FADE:BABE"),"do not embed receiver name or usage in EFI");
                var change=copy.Ports.First(p=>p.Port==2);change.Selected=false;
                Bad(()=>PortMap.Render(copy),"cannot omit active receiver");
                change.Selected=true;change.Kind=255;
                Bad(()=>PortMap.Render(copy),"cannot classify input as internal Bluetooth");
                change.Kind=3;change.Input=4;
                Bad(()=>copy.Validate(),"invalid hub flag");
                var prior=new Hardware{Controllers=hw.Controllers.ToList(),Board=hw.Board,Cpu=hw.Cpu};
                prior.Ports.Add(new UsbPort{Controller=Id,Port=2,Selected=false,Kind=3});
                Inventory.MergePorts(prior,hw);
                Expect(prior.Ports[0].Input==role&&prior.Ports[0].Selected,"keep newly discovered receiver in rescans");
            }
        }
    }
    internal static int Run(string path){
        DescriptorCases();NetworkCases();InputCases();
        var hw=LabChecks.Sample();var snap=Populate(hw);
        var fit=BoardFit.Auto(hw,snap);string stamp=fit.Encode(hw,snap);var decoded=BoardFit.Decode(stamp,hw,snap);
        const ulong high=0x100000000UL;
        foreach(ulong n in new ulong[]{128,256,512,1024,2048,4096}){
            int len=Inventory.Aperture(high,high+n*1048576-1);
            var t=LabChecks.Sample();t.ApertureMiB=len;
            Expect((ulong)len==n&&BoardFit.Auto(t,null).Rebar==(n>256),"GPU window "+n+" MiB");
        }
        Expect(Inventory.Aperture(0,UInt64.MaxValue)==0&&Inventory.Aperture(153,12)==0&&
          Inventory.Aperture(high,high+7)==0&&Inventory.Aperture(high+1,high+high)==0&&
          Inventory.Aperture(0x80000000UL,0xffffffffUL)==0&&Inventory.Aperture(high,high+0x187ffff)==0,
          "invalid, low, tiny and misaligned resources do not enable ReBAR");
        var wide=LabChecks.Sample();wide.ApertureMiB=4096;wide.Hdmi=1;wide.Dp=1;wide.FastBootSetting=1;
        var sign=BoardFit.Auto(wide,null).Encode(wide,null);
        wide.ApertureMiB=0;
        Expect(BoardFit.Decode(sign,wide,null).Rebar,"selected memory quirk survives a new scan with no WMI range");
        var message=Assessment.Inspect(wide,null).Redacted();
        Expect(message.Contains("一块显示器")&&message.Contains("快速启动")&&!message.Contains("VEN_"),"power and dual monitor hints, no raw IDs");
        var sources=FixedGroup.All();
        for(int mask=0;mask<8;mask++){
            var chosen=new BoardFit{AudioId=(mask&1)!=0?3:0,Wifi=(mask&2)!=0,Bt=(mask&4)!=0};
            var labels=sources.Where(g=>g.Needed(hw,chosen)).Select(g=>g.Label).ToArray();
            Expect(labels.Contains("AppleALC")==chosen.AudioId.Equals(3)&&labels.Contains("AirportRTW")==chosen.Wifi&&
                labels.Contains("RealtekBluetoothFirmware")==chosen.Bt&&labels.Contains("BrcmPatchRAM")==chosen.Bt&&
                labels.Contains(DriverRules.Lan)&&labels.Contains("AMDZen")&&labels.Contains(DriverRules.Old)&&labels.Contains("RestrictEvents")&&
                labels.Length==12+(chosen.AudioId>0?1:0)+(chosen.Wifi?1:0)+(chosen.Bt?2:0),"only prefetch enabled component sets "+mask);
        }
        Expect(sources.All(g=>g.Needed(null)),"complete portable package includes all components");
        Expect(snap.Ready&&snap.Valid==1&&snap.Confirmed==1&&snap.Radio==1&&snap.Mirrors==4&&snap.CPorts==2,"one direct xHCI controller, confirmed internal radio and two paired sockets");
        Expect(snap.Proposed.Select(t=>t.Kind).SequenceEqual(new[]{255,3,9,0,3,9}),"internal, paired USB-A, USB-C and USB 2 types");
        Expect(decoded.AudioId==3&&decoded.Map&&decoded.Bt&&decoded.Wifi&&!decoded.VirtualMap&&!decoded.Debug,"automatic three-jack audio and non-debug defaults");
        Expect(!stamp.Contains(Id)&&!stamp.Contains("0BDA:8922")&&stamp.StartsWith("B19/")&&stamp.Length<128,"bounded settings without raw identifiers");
        foreach(var id in BoardFit.Layouts(hw)){
            fit.AudioId=id;Expect(BoardFit.Decode(fit.Encode(hw,snap),hw,snap).AudioId==id,"audio selection "+id);
        }
        fit.AudioId=3;
        var other=LabChecks.Sample();other.Devices[1]="HDA 10EC:1168 Audio";
        Expect(BoardFit.Auto(other,null).AudioId==1&&!BoardFit.Layouts(other).Contains(69),"S1220A uses a different layout list");
        other.Devices.Add("HDA 10EC:1220 Audio");Expect(BoardFit.Auto(other,null).AudioId==0,"ambiguous audio disabled");
        other.Devices.Clear();
        Expect(!BoardFit.Auto(other,null).Wifi&&!BoardFit.Auto(other,null).Bt&&BoardFit.Auto(other,null).AudioId==0,"unknown peripherals not injected");
        Bad(()=>BoardFit.Decode(stamp,other,null),"settings from another hardware inventory refused");
        foreach(string bad in new[]{null,"",stamp+"\n",stamp+"/x",stamp.Replace("B19/","B13/"),stamp.Replace("B19/","B14/"),stamp.Replace("B19/","B15/"),stamp.Replace("B19/","B16/"),stamp.Replace("B19/","B17/"),stamp.Replace("B19/","B18/"),stamp.Replace("/3/","/03/"),stamp.Replace("/3/","/99/"),stamp.Substring(0,8)+"7"+stamp.Substring(9),stamp.Substring(0,stamp.Length-1)+"z",stamp.Replace("/3/","/../")})
            Bad(()=>BoardFit.Decode(bad,hw,snap),"invalid settings");
        foreach(bool includeBt in new[]{false,true})foreach(bool includeWifi in new[]{false,true})foreach(bool sound in new[]{false,true}){
            string preview=DriverRules.Preview(hw,true,sound?3:0,sound?69:0,true,includeBt,includeWifi);
            string letters=SataReview.Menu(includeBt,includeWifi,sound);
            Expect(preview.StartsWith("共 "+letters.Length+" 项    "+String.Join("  ",letters.Select(k=>k.ToString())))&&
                preview.Contains("0BDA:8922")==includeBt&&preview.Contains("10EC:8922")==includeWifi&&preview.Contains("AppleALC")==sound&&
                !preview.Contains("PciRoot")&&!preview.Contains("PCIROOT")&&!preview.Contains(hw.Cpu),"preview matches selected devices, omits raw details "+letters);
        }
        var before=hw.Revision;hw.Revision="1.1";Bad(()=>BoardFit.Decode(stamp,hw,snap),"changed board revision");hw.Revision=before;
        foreach(bool pci in new[]{true,false}){
            var dup=LabChecks.Sample();
            if(pci)dup.WifiFunctions=2;else dup.RadioDevices=2;
            var pathToReport=Path.Combine(Util.Fresh(path,"Conflict"),"hardware.json");
            dup.Save(pathToReport);var again=Hardware.Load(pathToReport);
            Expect(!again.Bt||!again.Wifi,"ambiguous radio stayed disabled after hardware report reload");
            Expect(!BoardFit.CanBt(again)&&again.Wifi==!pci,"no enabled duplicate module");
            var text=File.ReadAllText(pathToReport);
            Expect(!text.Contains("WifiFunctions")&&!text.Contains("RadioDevices")&&!text.Contains("LanLocation"),"no raw route or transient counters");
            var repeated=LabChecks.Sample();repeated.Devices.Add(repeated.Devices[pci?2:3]);repeated.Validate();
            Expect(!BoardFit.CanBt(repeated)&&repeated.Wifi==!pci,"identical device names before normalization");
        }
        var cached=Util.Fresh(path,"Config");
        string prior18=Util.Fresh(path,"Before19");
        Util.Save(Path.Combine(prior18,"Board-18.txt"),Util.Utf8.GetBytes(stamp.Replace("B19/","B18/")));
        Bad(()=>BoardFit.Load(prior18,hw,snap),"1.8 unfinished configuration not reusable");
        string prior17=Util.Fresh(path,"Before18");
        Util.Save(Path.Combine(prior17,"Board-17.txt"),Util.Utf8.GetBytes(stamp.Replace("B19/","B17/")));
        Bad(()=>BoardFit.Load(prior17,hw,snap),"reject a prior release's radio binding");
        string prior16=Util.Fresh(path,"Before17");
        Util.Save(Path.Combine(prior16,"Board-16.txt"),Util.Utf8.GetBytes(stamp.Replace("B19/","B16/")));
        Bad(()=>BoardFit.Load(prior16,hw,snap),"1.6 settings never re-used for new drivers");
        string otherTask=Util.Fresh(path,"PriorTask");
        Util.Save(Path.Combine(otherTask,"Board-15.txt"),Util.Utf8.GetBytes(stamp.Replace("B19/","B15/")));
        Bad(()=>BoardFit.Load(otherTask,hw,snap),"previous version task not overwritten");
        for(int rev=13;rev<=18;rev++){
            string occupied=Util.Fresh(path,"Legacy"+rev);
            string priorPath=Path.Combine(occupied,"Board-"+rev+".txt");
            Directory.CreateDirectory(priorPath);
            Bad(()=>BoardFit.Load(occupied,hw,snap),"legacy directory refused "+rev);
            string mixed=Util.Fresh(path,"Mixed"+rev);
            Util.Save(Path.Combine(mixed,BoardFit.Settings),Util.Utf8.GetBytes(stamp));
            Util.Save(Path.Combine(mixed,"Board-"+rev+".txt"),Util.Utf8.GetBytes(stamp.Replace("B19/","B"+rev+"/")));
            Bad(()=>BoardFit.Load(mixed,hw,snap),"mixed versions refused "+rev);
        }
        Expect(!BoardFit.Load(cached,hw,snap).Locked,"empty cache available for new choices");
        Util.Save(Path.Combine(cached,BoardFit.Settings),Util.Utf8.GetBytes(stamp));
        var locked=BoardFit.Load(cached,hw,snap);Expect(locked.Locked&&locked.Stamp==stamp,"verified choices retained during resume");
        snap.Proposed[1].Kind=0;Bad(()=>BoardFit.Load(cached,hw,snap),"changed topology cannot resume mapped job");snap.Evaluate(hw);
        var otherHub=snap.Roots[0];otherHub.Ports[0].Flags=1;snap.Evaluate(hw);
        Expect(!BoardFit.Auto(hw,snap).Map&&BoardFit.CanMap(hw,snap),"firmware external radio needs manual confirmation");
        otherHub.Ports[0].Flags=0;snap.Evaluate(hw);
        Case((h,v,r)=>h.Controllers.Add(Id),"duplicate PCI identifier");
        Case((h,v,r)=>v.Roots.Add(r),"duplicate root");
        Case((h,v,r)=>r.Count=0,"unknown count");
        Case((h,v,r)=>r.Count=16,"controller above limit");
        Case((h,v,r)=>r.Ports.RemoveAt(1),"missing descriptor");
        Case((h,v,r)=>r.Ports[0].Number=2,"duplicate port");
        Case((h,v,r)=>r.Ports[1].Protocol=0,"protocol missing");
        Case((h,v,r)=>r.Ports[1].Protocol=8,"unknown protocol");
        Case((h,v,r)=>r.Ports[1].Flags=32,"unknown connector bits");
        Case((h,v,r)=>r.Ports[1].Companion=44,"pair outside hub");
        Case((h,v,r)=>r.Ports[1].Companion=3,"same-speed pair");
        Case((h,v,r)=>r.Ports[4].Companion=0,"non-reciprocal pair");
        Case((h,v,r)=>r.Ports[4].Flags=9,"type-C flag conflict");
        Case((h,v,r)=>h.Ports[0].Port=9,"observed device out of range");
        Case((h,v,r)=>h.Ports[0].Port=5,"radio at SuperSpeed is ambiguous");
        Case((h,v,r)=>h.Ports.Clear(),"radio missing from map");
        Case((h,v,r)=>h.Ports.Add(new UsbPort{Controller=Id,Port=4,Device="0BDA:8922"}),"two possible onboard radios");
        Case((h,v,r)=>r.Controller="8086:A36D","non-target controller");
        var proto=new byte[16];var con=new byte[18];proto[0]=con[0]=1;proto[4]=16;proto[8]=3;con[4]=18;
        Expect(RootPorts.Decode(1,proto,16,con,18).Protocol==3,"USB descriptor decode");
        Expect(RootPorts.Decode(1,proto,15,con,18)==null&&RootPorts.Decode(1,proto,16,con,17)==null&&RootPorts.Decode(2,proto,16,con,18)==null,"short or swapped replies rejected");
        hw.Ports=snap.Proposed.ToList();var plist=Pl.Export(PortMap.Render(hw));PortMap.Check(plist);
        Expect(true,"canonical generated port plist");
        string raw=Util.Utf8.GetString(plist);
        Action<string,string> tamper=(a,b)=>{
            if(!raw.Contains(a))throw new Exception("fixture missing "+a);
            Bad(()=>PortMap.Check(Util.Utf8.GetBytes(raw.Replace(a,b))),"reject non-canonical "+a);
        };
        tamper("P001","P016");tamper("AppleUSBHostController","OtherProvider");tamper("0x149C1022","0x149C1234");
        tamper("B550-XHC-1","Custom-XHC-1");tamper("org.navi24lab.B550Ports","other.kext");
        tamper("<integer>255</integer>","<integer>555</integer>");
        tamper("MacPro7,1","iMac20,1");tamper("</plist>","</plist>\n");
        Bad(()=>PortMap.Check(new byte[65537]),"oversize port plist");
        new Application();
        var dialog=new Bench(PageKind.Check);var tested=LabChecks.Sample();var ports=Populate(tested);
        dialog.Describe(Assessment.Inspect(tested,null,ports));
        Expect(dialog.Settings().Encode(tested,ports)==stamp,"UI picks same auto profile as worker");
        var consent=(CheckBox)dialog.Window.FindName("Consent");consent.IsChecked=true;
        var audio=(ComboBox)dialog.Window.FindName("BoardAudio");audio.SelectedIndex=2;
        Expect(consent.IsChecked==false&&dialog.Settings().AudioId==69,"changing audio revokes previous confirmation");
        var bar=(CheckBox)dialog.Window.FindName("BoardBar");bar.IsChecked=true;
        Expect(dialog.Settings().Rebar,"ReBAR stays in the same options snapshot as audio and USB");
        var assessed=Assessment.Inspect(tested,null,ports);assessed.Fit=locked;dialog.Describe(assessed);
        Expect(!((StackPanel)dialog.Window.FindName("BoardControls")).IsEnabled&&dialog.Settings().Stamp==stamp,"resume controls locked");
        Console.WriteLine("Passed "+count+" settings, USB, audio and resume checks. Synthetic topology, no physical devices.");
        return 0;
    }
 }
}
