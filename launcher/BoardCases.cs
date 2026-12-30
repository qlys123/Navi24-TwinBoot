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
        h.Hdmi=1;h.ApertureMiB=4096;h.FastBootSetting=1;
        var screen=new Bench(PageKind.Check);screen.Describe(Assessment.Inspect(h,null,ports));
        shot(screen.Window,"Check",784,865);
        ((Expander)screen.Window.FindName("BoardOpen")).IsExpanded=true;
        shot(screen.Window,"Board",790,1190);
        shot(screen.Window,"BoardCompact",574,515);
    }
    internal static int Run(string path){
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
                labels.Contains("LucyRTL8125Ethernet")&&labels.Contains("RestrictEvents")&&
                labels.Length==10+(chosen.AudioId>0?1:0)+(chosen.Wifi?1:0)+(chosen.Bt?2:0),"only prefetch enabled component sets "+mask);
        }
        Expect(sources.All(g=>g.Needed(null)),"complete portable package includes all components");
        Expect(snap.Ready&&snap.Valid==1&&snap.Confirmed==1&&snap.Radio==1&&snap.Mirrors==4&&snap.CPorts==2,"one direct xHCI controller, confirmed internal radio and two paired sockets");
        Expect(snap.Proposed.Select(t=>t.Kind).SequenceEqual(new[]{255,3,9,0,3,9}),"internal, paired USB-A, USB-C and USB 2 types");
        Expect(decoded.AudioId==3&&decoded.Map&&decoded.Bt&&decoded.Wifi&&!decoded.VirtualMap&&!decoded.Debug,"automatic three-jack audio and non-debug defaults");
        Expect(!stamp.Contains(Id)&&!stamp.Contains("0BDA:8922")&&stamp.StartsWith("B13/")&&stamp.Length<128,"bounded settings without raw identifiers");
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
        foreach(string bad in new[]{null,"",stamp+"\n",stamp+"/x",stamp.Replace("B13/","B12/"),stamp.Replace("/3/","/03/"),stamp.Replace("/3/","/99/"),stamp.Substring(0,8)+"7"+stamp.Substring(9),stamp.Substring(0,stamp.Length-1)+"z",stamp.Replace("/3/","/../")})
            Bad(()=>BoardFit.Decode(bad,hw,snap),"invalid settings");
        var before=hw.Revision;hw.Revision="1.1";Bad(()=>BoardFit.Decode(stamp,hw,snap),"changed board revision");hw.Revision=before;
        var cached=Util.Fresh(path,"Config");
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
