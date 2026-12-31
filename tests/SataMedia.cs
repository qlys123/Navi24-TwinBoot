using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
namespace TwinBoot {
 internal static class SataMedia {
    const string FakeRoute="PCIROOT(0)#PCI(0102)#PCI(0000)#PCI(0800)#PCI(0000)";
    internal static Options Fixture(bool mapped){
        var hw=Sample();if(!mapped)return SataFiles.OptionsFor(hw);
        hw.Devices[0]="PCI 10EC:8125 SUBSYS E0001458 REV 05 Net";hw.LanLocation=FakeRoute;
        var survey=BoardMatrix.Ports(hw);
        var o=SataFiles.OptionsFor(hw,survey,BoardFit.Auto(hw,survey));
        Util.Require(o.Map&&o.Radio&&o.Wireless&&o.Layout==3&&o.LanPath!="","board path");
        return o;
    }
    internal static int CheckFiles(string lab){
        Util.CheckDir(lab);
        var loader=Path.Combine(lab,"Loader");string root=Path.Combine(lab,"Installer");
        var assets=new Assets();string digest=SataFiles.ReadDigest(loader);
        var expected=Fixture(File.Exists(Path.Combine(loader,"EFI","N24B",PortMap.Item)));
        SataFiles.Review(loader,digest,assets,expected.Selection);SataReview.Ready(root,digest);
        var data=File.ReadAllLines(Path.Combine(loader,SataReview.Sums),Util.Utf8).ToDictionary(line=>line.Substring(66),line=>line.Substring(0,64),StringComparer.OrdinalIgnoreCase);
        string map;data.TryGetValue("EFI/N24B/"+PortMap.Item,out map);
        Action validate=()=>SataReview.ValidatePins(data,Util.Sha(assets.Get("selector.efi")),assets.Get("Pinned.tsv"),map,Sample());
        validate();
        foreach(string air in new[]{"N24I","N24O","N24Q","N24U","N24Z"}){
            string key="EFI/"+air+"/"+DriverRules.AirPath+"MacOS/N24Air";
            var wanted=data[key];data[key]=new string('0',64);bool refused=false;
            try{validate();}catch(InvalidDataException){refused=true;}
            data[key]=wanted;Util.Require(refused,"bad N24Air binary accepted in "+air);
        }
        foreach(var badHw in new[]{"wifi","bt","gpu","unconfirmed"}){
            var hw=Sample();
            if(badHw=="wifi")hw.Devices[2]="PCI 10EC:892B WLAN";
            if(badHw=="bt")hw.Devices[3]="USB 13D3:3616 Bluetooth";
            if(badHw=="gpu")hw.Cards.Clear();
            bool refused=false;
            try{SataReview.ValidatePins(data,Util.Sha(assets.Get("selector.efi")),assets.Get("Pinned.tsv"),map,badHw=="unconfirmed"?null:hw);}
            catch(InvalidDataException){refused=true;}
            Util.Require(refused,"inconsistent device accepted "+badHw);
        }
        var saved=expected.Selection;
        foreach(string mutation in new[]{"audio","alternate","map","debug","bars","vm","wlan","bt","internal"}){
            if(mutation=="internal"&&saved.LanPath.Length==0)continue;
            var changed=new DriverPlan(saved.Hw,mutation=="internal"?"":saved.LanPath,mutation=="map"?new string('a',64):saved.MapHash,
                mutation=="audio"?1:3,mutation=="alternate"?1:69,mutation!="bt",mutation!="wlan",mutation=="bars",mutation=="debug",mutation=="vm");
            bool refused=false;
            try{SataFiles.Review(loader,digest,assets,changed);}
            catch(InvalidDataException){refused=true;}
            Util.Require(refused,"inconsistent hardware plan accepted "+mutation);
        }
        Console.WriteLine("PASS changed hardware selections, PCI or USB IDs, map or missing inventory rejected.");
        int checkedPins=0;
        foreach(string k in data.Keys.Where(k=>!k.EndsWith("/config.plist",StringComparison.Ordinal)).ToArray()){
            string value=data[k];data[k]=new string('0',64);bool bad=false;
            try{validate();}catch(InvalidDataException){bad=true;}
            Util.Require(bad,"unverified "+k);checkedPins++;data[k]=value;
        }
        validate();
        Console.WriteLine("PASS checked "+data.Count+" EFI records, rejected changes to all "+checkedPins+" non-generated digests, no writes.");return 0;
    }
    internal static Hardware Sample(){
        var hw=new Hardware{Cpu="AMD Ryzen 5 5600XT 6-Core Processor",Cores=6,Threads=12,Brand="Gigabyte Technology Co., Ltd.",Board="B550M X AORUS ELITE WIFI7",Revision="1.0",Cable="HDMI"};
        hw.Cards.Add(new Card{Name="AMD Radeon RX 6500 XT",Id="1002:743F SUBSYS 00001458 REV C1",VRamMiB=4096});
        hw.Devices.AddRange(new[]{"PCI 10EC:8125 Ethernet","HDA 10EC:1220 Audio","PCI 10EC:8922 WLAN","USB 0BDA:8922 Bluetooth"});
        hw.Disks=new SataCases.Memory().Disks();
        return hw;
    }
    public static int Run(string dest,string src,string cache=null,string portable=null,bool mapped=false,string complete=null){
        Util.CheckDir(dest);Util.CheckDir(src);
        string lab=Util.Fresh(dest,"Twin");
        string root=Path.Combine(lab,"Installer"),loader=Path.Combine(lab,"Loader");
        Directory.CreateDirectory(loader);Directory.CreateDirectory(root);
        var m=new SataCases.Memory();var plan=SataProvision.Execute(m,m.Scan(),"SATA 2 870",line=>Console.WriteLine("SIM "+line));
        foreach(var path in new[]{loader,root})Util.Text(Path.Combine(path,SataPlan.Stamp),plan.Receipt());
        using(var locked=new SharedCases.CompletePieces()){
        if(complete!=null){
            Util.Require(portable!=null&&mapped,"Only the offline test fixture can re-use validated pieces.");
            locked.Attach(complete,root,plan);
            Console.WriteLine("Read-only QA input reuse from a completed synthetic installer.");
        }
        var rec=Path.Combine(root,SataPlan.Kit,"Temp-24H350","com.apple.recovery.boot");
        if(portable==null){
            Directory.CreateDirectory(rec);
            foreach(var f in new[]{Apple.ListFile,Apple.DmgFile})File.Copy(Path.Combine(src,f),Path.Combine(rec,f));
        }
        if(cache!=null){
            Util.CheckDir(cache);var dir=Path.Combine(root,SataPlan.Kit,"Components");
            Directory.CreateDirectory(dir);
            foreach(string f in Directory.GetFiles(cache)){Util.NoLink(f);File.Copy(f,Path.Combine(dir,Path.GetFileName(f)));}
        }
        int calls=0,pulls=0,last=-1;
        Action validate=()=>{plan.Unchanged(m.Scan());foreach(var path in new[]{loader,root})SataBind.VerifyNote(path,plan);calls++;};
        var j=new Job{Progress=(p,msg)=>{if(p>=last+8||p==100){Console.WriteLine(p+" "+msg);last=p;}}};
        var o=Fixture(mapped);
        using(var pkg=portable==null?Util.Read(Path.Combine(src,Apple.FullFile)):null){
            string digest=SataFiles.Prepare(root,loader,o,j,validate,(i,c,b,r)=>{lock(pkg){pkg.Position=c.Start;Util.ReadAll(pkg,b,c.Length);pulls++;}},portable);
            Util.Require(SataFiles.ReadDigest(loader)==digest&&pulls==(portable==null?1493:0)&&calls>=8,"readback or packet count");
            if(portable!=null)Console.WriteLine("PASS standalone portable Apple and driver reader, all 1493 Apple pieces; no custom packet reader or network fetch");
            Util.Require(Directory.GetFiles(Path.Combine(loader,"EFI"),"*",SearchOption.AllDirectories).Length==(mapped?648:627),"EFI element count");
            Util.Require(!Directory.Exists(Path.Combine(root,"EFI"))&&!Directory.Exists(Path.Combine(loader,"N24FULL")),"mixed locations");
            Util.Require(File.ReadAllText(Path.Combine(root,"N24MENU.TXT"),Util.Utf8)=="ABRTWFSMCLKHVGEDPNJYIOQUXZ\n","menu");
            Console.WriteLine("PASS release file flow, 26 profiles, four 24H350 pieces, "+(mapped?648:627)+" EFI files, stage receipt");
            Console.WriteLine("PASS "+calls+" layout checks, "+pulls+" injected source chunks, file-only mock");
            Console.WriteLine("FOLDER "+Path.GetFileName(lab));
            var a=new Assets();bool bad=false;
            try{SataFiles.Review(loader,new string('0',64),a,o.Selection);}catch(InvalidDataException){bad=true;}Util.Require(bad,"injected manifest");
            string fake=Path.Combine(loader,"EFI","EXTRA.test");Util.Text(fake,"fixture\n");bad=false;
            try{SataFiles.Review(loader,digest,a,o.Selection);}catch(InvalidDataException){bad=true;}Util.Require(bad,"unexpected file");
            // Leave the negative fixture outside EFI for inspection.
            File.Move(fake,Path.Combine(lab,"negative-case.txt"));SataFiles.Review(loader,digest,a,o.Selection);
            Console.WriteLine("PASS extra file and changed manifest refused. No actual formatting or firmware operation.");
            SataReview.Ready(root,digest);bad=false;
            try{SataReview.Ready(root,new string('a',64));}catch(InvalidDataException){bad=true;}
            Util.Require(bad,"wrong finish marker accepted");
            // Simulate an interruption immediately before the EFI directory move.
            // Only files in this new test folder can be moved. No physical API.
            var temp=Directory.GetDirectories(loader,"N24TMP-*").Single();
            Directory.Move(Path.Combine(loader,"EFI"),Path.Combine(temp,"EFI"));
            var ready=Path.Combine(root,SataReview.Done);
            File.Move(ready,Path.Combine(lab,"sim-complete.txt"));
            string another=SataFiles.Prepare(root,loader,o,new Job(),validate,(i,c,b,r)=>{throw new Exception("unexpected network pull");});
            Util.Require(another==digest&&Directory.Exists(Path.Combine(loader,"EFI"))&&File.Exists(ready),"resume failed");
            SataReview.Ready(root,digest);
            Console.WriteLine("PASS resume after manifest placement, no second partitioning, no second transfer or changed identity.");
        }
        }
        return 0;
    }
 }
}
