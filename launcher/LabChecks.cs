using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;

namespace TwinBoot {
 internal static class LabChecks {
    static int checks;
    static void Yes(bool c,string n){if(!c)throw new Exception(n);Console.WriteLine("PASS "+n);checks++;}
    static void No(Action run,string n){
        try{run();}catch(InvalidDataException){Yes(true,n);return;}
        throw new Exception("unexpected acceptance "+n);
    }
    internal static Hardware Sample(bool active=false){
        var p=LauncherTests.Mock(active);
        var h=new Hardware{Cpu="AMD Ryzen 5 5600XT 6-Core Processor",Cores=6,Threads=12,Brand="Gigabyte Technology Co., Ltd.",Board="B550M X AORUS ELITE WIFI7",Revision="1.0"};
        h.Cards.Add(new Card{Name="AMD Radeon RX 6500 XT",Id="1002:743F SUBSYS 00001458 REV C1",VRamMiB=4096});
        h.Devices.AddRange(new[]{"PCI 10EC:8125 Ethernet","HDA 10EC:1220 Audio","PCI 10EC:8922 WLAN","USB 0BDA:8922 Bluetooth"});
        h.Disks.Add(p.Windows);h.Disks.Add(p.Target);return h;
    }
    static void Gates(){
        var h=Sample();var a=Assessment.Inspect(h,null);
        Yes(a.CanPrepare&&a.Plan.Empty,"read-only inventory allows target only");
        string report=a.Redacted();
        Yes(!report.Contains(h.Disks[0].Key)&&!report.Contains("SUBSYS")&&!report.Contains("00001458")&&!report.Contains("8f7c6611"),"report omits device identifiers");
        string key=Assessment.Bind(a.Plan,h);h.Devices.RemoveAt(3);
        Yes(Assessment.Bind(a.Plan,h)!=key,"changed radio flags invalidate binding");
        h=Sample();h.Cards[0].VRamMiB=8192;
        Yes(!Assessment.Inspect(h,null).CanPrepare,"non-target VRAM");
        h=Sample();h.Cards.Clear();h.Board="B550M DS3H";h.Cpu="other";
        var fail=Assessment.Inspect(h,"UEFI unknown");
        Yes(!fail.CanPrepare&&fail.Issues.Count==4,"collect all blockers in one read-only pass");
        h=Sample();h.Disks[1].Number=1;
        Yes(key!=Assessment.Bind(SataPlan.Read(h.Disks),h),"changed physical number invalidates binding");
        h=Sample(true);a=Assessment.Inspect(h,null);
        Yes(!a.CanPrepare&&a.Plan.Activated,"sealed layout cannot provision");
        var p=a.Plan;p.SystemArea.GptType=SataPlan.Apfs;
        No(()=>SataPlan.Read(h.Disks),"APFS still rejected by the provisioner");
        Yes(SataPlan.Installed(h.Disks).SystemArea.GptType==SataPlan.Apfs,"service only accepts verified existing layout");
        string originalReceipt=p.Receipt();
        Guid former=p.SystemArea.GptId;p.SystemArea.GptId=Guid.NewGuid();
        string map="N24-24H350/"+p.Setup.GptId+"/"+p.Loader.GptId+"/"+former+"/"+p.SystemArea.GptId+"/"+Guid.NewGuid()+"\n";
        Yes(SataReview.Converted(p,originalReceipt,map),"converted store remains eligible for service only");
        No(()=>SataPlan.Read(h.Disks),"conversion receipt cannot authorize provisioning");
        foreach(var id in new[]{p.Setup.GptId,p.Loader.GptId,former,p.SystemArea.GptId}){
            Yes(!SataReview.Converted(p,originalReceipt,map.Replace(id.ToString(),Guid.NewGuid().ToString())),"reject changed conversion identity");
        }
        Yes(!SataReview.Converted(p,originalReceipt,map+"more")&&!SataReview.Converted(p,p.Receipt(),map),"reject damaged conversion or contradictory plan");
        p.SystemArea.GptType=SataPlan.Apple;
        Yes(!SataReview.Converted(p,originalReceipt,map),"unconverted target cannot use conversion identity");
        p.SystemArea.GptType=SataPlan.Apfs;p.SystemArea.GptId=former;
        p.SystemArea.Bytes-=512;No(()=>SataPlan.Installed(h.Disks),"unexpected extent");p.SystemArea.Bytes+=512;
        p.Target.Locked=true;No(()=>SataPlan.Installed(h.Disks),"read-only target");p.Target.Locked=false;
        p.Loader.GptType=SataPlan.Data;No(()=>SataPlan.Installed(h.Disks),"unsealed layout not a service target");
        No(()=>Portable.CheckDestination(h.Disks,@"E:\Ready"),"installed 870 cannot hold portable download");
        var usb=new Disk{Number=8,Bus="USB",Model="LAB storage",Checked=true};
        usb.Parts.Add(new Part{Letter="U",Number=1});h.Disks.Add(usb);
        Portable.CheckDestination(h.Disks,@"U:\Ready");Yes(true,"independent portable disk");
        usb.Parts[0].Protected=true;No(()=>Portable.CheckDestination(h.Disks,@"U:\Ready"),"protected work volume");
        usb.Parts[0].Protected=false;usb.Model="Samsung PM9A1";No(()=>Portable.CheckDestination(h.Disks,@"U:\Ready"),"PM9A1 remains protected");
        var all=FixedGroup.All();
        Yes(all.Count==16&&all.All(g=>g.Needed(h)),"full driver list");
        h.Devices.Clear();Yes(all.Count(g=>g.Needed(h))==10,"unmatched optional drivers omitted");
        Yes(Apple.Package().Chunks.Count==1493&&Apple.Package().Total==Apple.PackageBytes,"preflight uses fixed Apple chunk map");
    }
    static void Pref(string where){
        string dir=Util.Fresh(where,"Preferences"),file=Path.Combine(dir,Support.Preference);
        Util.Text(Path.Combine(dir,Support.Available),"ABRTWFSMCLKHVGEDPNJYIOQUXZ\n");
        Action pass=()=>{};
        Yes(Support.ReadMode(dir,"ABRTWFSMCLKHVGEDPNJYIOQUXZ")=="","absent mode uses firmware default");
        string old="";
        foreach(var letter in new[]{"A","B","R","W","F","T","S","M","C","L","K","H","V","G","E","D","P","N","J","Y","I","O","Q","U","X","Z","A"}){
            byte[] before=File.Exists(file)?File.ReadAllBytes(file):null;
            Support.Commit(dir,"ABRTWFSMCLKHVGEDPNJYIOQUXZ",old,letter,pass);var data=File.ReadAllBytes(file);
            Yes(data.Length==10&&Support.ReadMode(dir,"ABRTWFSMCLKHVGEDPNJYIOQUXZ")==letter&&(before==null||Enumerable.Range(0,10).Count(k=>before[k]!=data[k])==1),"only selection byte changed or created "+letter);
            old=letter;
        }
        string hash=Util.ShaFile(file);
        No(()=>Support.Commit(dir,"ABRTWFSMCLKHVGEDPNJYIOQUXZ","A","1",pass),"unknown choice");
        No(()=>Support.Commit(dir,"ABRTWFSMCLKHVGEDPNJYIOQUXZ","W","T",pass),"concurrent update");
        No(()=>Support.Commit(dir,"AB","A","F",pass),"unsupported radio");
        No(()=>Support.Commit(dir,"ABRTWFSMCLKHVGEDPNJYIOQUXZ","A","A\n",pass),"multicharacter choice");
        int tick=0;No(()=>Support.Commit(dir,"ABRTWFSMCLKHVGEDPNJYIOQUXZ","A","F",()=>{if(++tick==2)throw new InvalidDataException("changed");}),"changed device before commit");
        Yes(hash==Util.ShaFile(file),"old preference retained after rejection");
        var foreign=Util.Fresh(where,"Unreadable");
        Util.Text(Path.Combine(foreign,Support.Available),"AB\n");Util.Text(Path.Combine(foreign,Support.Preference),"N24MODE=R\n");
        No(()=>Support.ReadMode(foreign,"AB"),"previous choice invalid");
        foreach(bool wired in new[]{false,true})foreach(bool wifi in new[]{false,true})foreach(bool audio in new[]{false,true}){
            string v=SataReview.Menu(wired,wifi,audio);
            Yes(Support.Values.Contains(v)&&v.Contains("SM")&&v.Contains("CL")==audio&&v.Contains("KH")==wired&&v.Contains("VGE")&&v.Contains("P")&&v.Contains("D")==audio&&v.Contains("J")==wired&&v.Contains("YIOQ")==wifi&&v.Contains("X")&&v.Contains("Z")==wifi&&v.Contains("U")==(wired&&wifi)&&v.Contains("N")==(wired&&wifi),"menu "+v);
        }
        var badmenu=Util.Fresh(where,"ForeignMenu");Util.Text(Path.Combine(badmenu,Support.Available),"ABW\n");
        No(()=>Support.ReadAllowed(badmenu),"unknown menu");
        No(()=>Support.ReadBack(dir,new Job()),"missing recovery scripts");
    }
    static void SourceTests(string where){
        var root=Util.Fresh(where,"Incomplete");
        No(()=>SourceSet.Chosen(root,true),"offline selection cannot silently fall back to network");
        No(()=>SourceSet.Archive(root,new Job(),true),"missing offline archive cannot trigger network");
        var pack=Directory.CreateDirectory(Path.Combine(root,SourceSet.LocalName)).FullName;
        No(()=>SourceSet.Chosen(root,false),"online selection refuses newly appeared offline directory");
        Yes(SourceSet.Chosen(root,true)==pack,"unchanged offline selection");
        No(()=>SourceSet.Archive(root,new Job()),"local kit without exact runtime never falls through to network");
        using(var src=new SourceSet()){
            src.Local=pack;
            No(()=>src.GetGroups(null,new Job()),"partial driver pack rejected");
            No(()=>src.CheckApple(pack,new Job()),"partial Apple archive rejected");
            var apple=Directory.CreateDirectory(Path.Combine(pack,SourceSet.SystemDir)).FullName;
            Util.Save(Path.Combine(apple,Apple.ListFile),new byte[3352]);
            No(()=>Apple.ReadCnk(Path.Combine(apple,Apple.ListFile)),"forged recovery manifest rejected");
        }
        var g=FixedGroup.All().OrderBy(x=>x.Size).First();var bad=new byte[checked((int)g.Size)];
        Util.Save(Path.Combine(root,g.Name),bad);
        No(()=>g.Read(root,new Job()),"same-length invalid driver");
        var c=new CancellationTokenSource();c.Cancel();
        try{g.Read(root,new Job{Token=c.Token});throw new Exception("cancel ignored");}catch(OperationCanceledException){Yes(true,"source precheck canceled");}
        c.Dispose();
        var data=Util.Utf8.GetBytes("own");
        SourceSet.Store(root,"known.txt",data,Util.Sha(data));SourceSet.Store(root,"known.txt",data,Util.Sha(data));
        var other=Util.Utf8.GetBytes("foreign");
        No(()=>SourceSet.Store(root,"known.txt",other,Util.Sha(other)),"different existing file preserved");
        No(()=>SourceSet.Store(root,@"..\other.bin",other,Util.Sha(other)),"invalid staging member");
        No(()=>ReleaseInstaller.UnpackBytes(new byte[checked((int)Pin.Bytes)]),"forged in-memory runtime");
        No(()=>Support.CheckSwitcher(root,false),"switcher absent");
        Util.Save(Path.Combine(root,"进入macos.exe"),new byte[128]);
        No(()=>Support.CheckSwitcher(root,false),"switcher altered");
        No(()=>Support.CheckSwitcher(root,true),"old switcher altered");
        string fresh=Path.Combine(root,"FreshKit");
        using(var src=new SourceSet()){
            src.Local=pack;No(()=>src.ConfirmLocation(),"source location changed");
            src.Local=SourceSet.Offline(SourceSet.Home);
            src.Runtime=SourceSet.Archive(SourceSet.Home,new Job());
            No(()=>src.Seed(fresh,new Job(),()=>{throw new InvalidDataException("volume changed");}),"volume changed before directory creation");
            Yes(!Directory.Exists(fresh),"no cache on unverified volume");
            src.Seed(fresh,new Job(),()=>{});
            Yes(Util.ShaFile(Path.Combine(fresh,Pin.Name))==Pin.Digest,"empty stage receives verified runtime in new folder");
            src.Seed(fresh,new Job(),()=>{});
            Yes(Directory.GetFiles(fresh).Length==1,"cache restart reuses runtime");
        }
        var child=Path.Combine(Path.GetPathRoot(root),new string('x',75));
        No(()=>Portable.Choose(child),"reject path longer than final folder limit");
        string shorter=Path.Combine(Path.GetPathRoot(root),"short");
        string chosen=Portable.Choose(shorter);
        Yes(Portable.Choose(chosen)==chosen&&Portable.Choose(Path.Combine(shorter,Portable.Label.ToLowerInvariant()))==chosen,"portable path is stable");
        string version=Directory.CreateDirectory(Path.Combine(root,Portable.Label)).FullName;
        No(()=>Portable.Build(version,root,"missing",new Job()),"refuse foreign unmarked directory");
    }
    static void Renewal(){
        var c=new Chunk{Start=14000000000L,Length=416789};
        var correct=new byte[c.Length];new Random(213).NextBytes(correct);
        var data=new byte[c.Length];
        int calls=0,refreshes=0;var delays=new List<int>();
        long total=c.Start+c.Length;
        Apple.Transfer(c,total,1048576,data,new Job(),(offset,n,b,p)=>{
            calls++;
            if(calls>1&&refreshes==0)return 0;
            if(offset!=c.Start+p||calls==7&&(p!=63713||n!=c.Length-63713))throw new Exception("lost position");
            int len=calls==1?63713:n;Array.Copy(correct,p,b,p,len);return len;
        },ms=>delays.Add(ms),()=>{refreshes++;return true;});
        Yes(data.SequenceEqual(correct)&&calls==7&&refreshes==1,"revalidated connection resumes partial 64-bit range exactly");
        Yes(delays.SequenceEqual(new[]{300,600,1200,2400,6000}),"renewal uses bounded backoff");
        calls=0;refreshes=0;
        Apple.RangeRead empty=(a,n,b,p)=>{calls++;return 0;};
        Func<bool> again=()=>{refreshes++;return true;};
        delays.Clear();No(()=>Apple.Transfer(c,total,1048576,data,new Job(),empty,ms=>delays.Add(ms),again),"persistent outage stops");
        Yes(calls==14&&refreshes==2&&delays.Sum()==193000,"two renewals maximum, 193 seconds backoff for prolonged outage");
        calls=0;refreshes=0;int waited=0;Array.Clear(data,0,data.Length);
        var live=new Job{Progress=(v,m)=>{}};
        Apple.Transfer(c,total,1048576,data,live,(a,n,b,p)=>{
            calls++;
            if(calls==1){Array.Copy(correct,b,31290);return 31290;}
            if(waited<145000)return 0;
            if(a!=c.Start+p)throw new Exception("misplaced range");
            Array.Copy(correct,p,b,p,n);return n;
        },ms=>{if(ms>1000)throw new Exception("slow cancel");waited+=ms;},again);
        Yes(data.SequenceEqual(correct)&&refreshes==2&&waited==193000,"recover after 145 seconds of HTTP 206 headers with no further body");
        using(var cts=new CancellationTokenSource()){
            int elapsed=0;bool cancelled=false;
            try{Apple.Transfer(c,total,1048576,data,new Job{Token=cts.Token,Progress=(v,m)=>{}},empty,ms=>{elapsed+=ms;if(elapsed>=82000)cts.Cancel();},again);}
            catch(OperationCanceledException){cancelled=true;}
            Yes(cancelled&&elapsed<83000,"cancellation during long countdown before another network request");
        }
        refreshes=0;
        No(()=>Apple.Transfer(c,total,1048576,data,new Job(),(a,n,b,p)=>{Apple.CheckRange(a,n,total,206,"bytes 1-2/3",n);return n;},ms=>{},again),"invalid metadata after read");
        Yes(refreshes==0,"no renewal on invalid Content-Range");
        using(var cancel=new CancellationTokenSource()){
            bool stopped=false;
            try{Apple.Transfer(c,total,1048576,data,new Job{Token=cancel.Token},empty,ms=>{if(ms==6000)cancel.Cancel();},again);}
            catch(OperationCanceledException){stopped=true;}
            Yes(stopped&&refreshes==0,"cancel before refresh");
        }
        bool changed=false;
        No(()=>Apple.Transfer(c,total,65536,data,new Job{Guard=()=>{if(changed)throw new InvalidDataException();}},empty,
           ms=>{if(ms==6000)changed=true;},again),"disk changed before renewal");
        Yes(changed&&refreshes==0,"disk guard has priority over renewal");
        Yes(Enumerable.Range(100,500).Where(n=>Apple.RetryableStatus(n,null)).SequenceEqual(new[]{408,500,502,503,504}),"exhaustive HTTP status classification");
        Yes(!Apple.RetryableStatus(503,"30")&&!Apple.RetryableStatus(503,"Wed, 30 Dec 2026 15:10:00 GMT")&&!Apple.RetryableStatus(429,""),"no retry against explicit backpressure");
        var first=new object();var second=new object();var third=new object();int sessions=0;
        var group=new Apple.Sessions<object>(first,j=>Interlocked.Increment(ref sessions)==1?second:third);
        var j1=new Job();
        for(int r=0;r<2;r++){
            object start=group.Snapshot(),end=r==0?second:third;
            System.Threading.Tasks.Parallel.For(0,48,k=>{
                var seen=start;
                if(!group.Renew(ref seen,j1)||seen!=end)throw new Exception("parallel refresh");
            });
            Yes(sessions==r+1&&group.Snapshot()==end,"48 simultaneous readers share generation "+(r+1));
        }
        object recent=third;
        Yes(!group.Renew(ref recent,j1)&&sessions==2,"bounded session refresh count");
        sessions=0;
        var failed=new Apple.Sessions<object>(first,j=>{sessions++;throw new InvalidDataException("manifest mismatch");});
        object initial=first;
        No(()=>failed.Renew(ref initial,j1),"invalid second manifest stops first reader");
        No(()=>failed.Renew(ref initial,j1),"invalid second manifest stops waiting reader");
        No(()=>failed.Snapshot(),"failed generation never published");
        Yes(sessions==1&&initial==first,"no second attempt on invalid manifest");
        changed=false;
        var guarded=new Apple.Sessions<object>(first,j=>{changed=true;return second;});
        No(()=>guarded.Renew(ref initial,new Job{Guard=()=>{if(changed)throw new InvalidDataException();}}),"guard changed while obtaining metadata");
        Yes(initial==first,"no new generation on identity failure");
    }
    static void Ranges(){
        Renewal();
        const int size=1835573;
        var c=new Chunk{Start=11990000000L,Length=size};
        long total=c.Start+size;
        var target=new byte[size];
        byte[] good=new byte[size];new Random(19).NextBytes(good);
        var wait=new List<int>();var counts=new List<int>();int offset=0;
        Apple.Transfer(c,total,1048576,target,new Job(),(p,n,b,o)=>{
            if(p!=c.Start+offset||o!=offset||p+n>total)throw new Exception("offset lost");
            counts.Add(n);
            if(counts.Count==1||counts.Count==3||counts.Count==4)return 0;
            int k=counts.Count==2?8473:n;
            Array.Copy(good,o,b,o,k);offset+=k;return k;
        },wait.Add);
        Yes(good.SequenceEqual(target),"empty responses and a short range resume at the first missing byte");
        Yes(counts.Take(6).SequenceEqual(new[]{1048576,524288,262144,131072,65536,131072}),"window reduction and gradual recovery");
        Yes(wait.SequenceEqual(new[]{300,300,600}),"stall backoff resets on actual progress");
        int calls=0;Apple.RangeRead zero=(p,n,b,o)=>{calls++;return 0;};
        No(()=>Apple.Transfer(c,total,1048576,target,new Job(),zero,ms=>{}),"stalls capped");
        Yes(calls==5,"one request plus four retries for zero-length body");
        calls=0;
        No(()=>Apple.Transfer(c,total,1048576,target,new Job(),(p,n,b,o)=>{calls++;return 1;},ms=>{}),"trickle bounded");
        Yes(calls==49,"bounded short responses");
        No(()=>Apple.Transfer(c,total,1048576,target,new Job(),(p,n,b,o)=>n+1,ms=>{}),"long chunk refused");
        No(()=>Apple.Transfer(c,total,1048576,target,new Job(),(p,n,b,o)=>-2,ms=>{}),"negative count refused");
        No(()=>Apple.Transfer(c,total-1,1048576,target,new Job(),zero,ms=>{}),"range beyond package");
        No(()=>Apple.Transfer(c,total,1048576,new byte[2],new Job(),zero,ms=>{}),"short buffer");
        No(()=>Apple.Transfer(c,total,0,target,new Job(),zero,ms=>{}),"invalid window");
        calls=0;
        No(()=>Apple.Transfer(c,total,1048576,target,new Job(),(p,n,b,o)=>{calls++;Apple.CheckRange(p,n,total,200,"",n);return n;},ms=>{}),"HTTP 200 instead of 206");
        Yes(calls==1,"incorrect Content-Range does not advance or retry here");
        calls=0;
        using(var ct=new CancellationTokenSource()){
            bool stopped=false;
            try{Apple.Transfer(c,total,1048576,target,new Job{Token=ct.Token},zero,ms=>ct.Cancel());}
            catch(OperationCanceledException){stopped=true;}
            Yes(stopped&&calls==1,"cancel during backoff prevents all remaining requests");
        }
        calls=0;
        No(()=>Apple.Transfer(c,total,65536,target,new Job{Guard=()=>{if(calls==1)throw new InvalidDataException("disk changed");}},zero,ms=>{}),"disk guard stops retry");
        Yes(calls==1,"guard cannot be bypassed by retry");
        var random=new Random(47);
        for(int t=0;t<172;t++){
            int count=random.Next(1,630000);var section=new Chunk{Start=4294967297L,Length=count};int ncall=0;
            var bytes=new byte[count];
            Apple.Transfer(section,section.Start+count,t%2==0?1048576:10485760,bytes,new Job(),(p,n,b,o)=>{
                if(p!=section.Start+o)throw new Exception("bad offset");
                ncall++;
                if(ncall%3==0)return 0;
                int sizeHere=ncall%4==0?n:random.Next(n/2,n+1);Array.Copy(good,o,b,o,sizeHere);return sizeHere;
            },ms=>{});
            if(!bytes.SequenceEqual(good.Take(count)))throw new Exception("random transfer mismatch");
        }
        Yes(true,"172 seeded fragmentation patterns including tails above 4 GiB");
    }
    public static bool Handles(string action){
        return new[]{"contract","classinfo","hardware","usbhost","gates","ranges","sources","checkpack","makepack","checkstage","probeapple","getrecovery","localstatus","autokit","stagesample"}.Contains(action);
    }
    internal static int Run(string path,string action){
        int last=-10;
        var job=new Job{Progress=(p,msg)=>{if(p>=last+5||p==100){Console.WriteLine(p+" "+msg);last=p;}}};
        if(action=="contract")return StorageCases.Run(path);
        if(action=="classinfo"){StorageContract.Inspect(true,true);Console.WriteLine("PASS three storage classes, five methods and 12 exact scalar parameters. No disk instances or method invocation.");return 0;}
        if(action=="hardware")return BoardCases.Run(path);
        if(action=="gates"){Gates();Pref(path);SourceTests(path);}
        else if(action=="usbhost"){
            var hw=Inventory.Scan(false);
            var v=RootPorts.Capture(hw);
            Console.WriteLine("Described root connections={0}, internal cross-checks={1}, resolved missing paths={2}, conflicts={3}.",v.Responses,v.Direct,v.Recovered,v.Conflict);
            Console.WriteLine("Read-only USB root queries, no storage inventory. PCI controller count="+hw.Controllers.Count);
            foreach(var hub in v.Roots){
                Console.WriteLine("root ports="+hub.Count+" complete responses="+hub.Ports.Count+" paired="+hub.Ports.Count(p=>p.Companion!=0)+" type-c="+hub.Ports.Count(p=>p.IsC)+" internal-flag="+hub.Ports.Count(p=>!p.External));
            }
            Console.WriteLine("Policy-eligible controllers="+v.Valid+" logical ports="+v.Proposed.Count+" observed devices="+hw.Ports.Count);
            Yes(v.Roots.Any(m=>m.Count>0&&m.Count==m.Ports.Count),"system reported at least one complete xHCI root");
        }
        else if(action=="ranges")Ranges();
        else if(action=="getrecovery"){
            var folder=Util.Fresh(path,"Recovery");
            Apple.Acquire(folder,false,job);
            Yes(Util.ShaFile(Path.Combine(folder,Apple.DmgFile))==Apple.DmgSha,"entire fresh recovery via production reader");
        }
        else if(action=="probeapple"){long bytes=Apple.Probe(job);Yes(bytes>0&&bytes<25000000,"verified sample ranges "+bytes);}
        else if(action=="localstatus"){
            var a=Assessment.Current();Console.WriteLine("Only counts: checks "+a.Lines.Count+" unmet "+a.Issues.Count);
            Yes(a.Lines.Count>=10,"local inventory completed without provisioning or machine report");
        }
        else if(action=="sources"){
            using(var src=new SourceSet()){
                src.GetGroups(Sample(),job);
                Yes(src.Drivers.Count==16,"all 16 anonymous upstream driver archives held in memory");
                var kit=Path.Combine(Util.Fresh(path,"SimCache"),SataPlan.Kit);src.Runtime=SourceSet.Archive(SourceSet.Home,job);
                src.Seed(kit,job,()=>{});Yes(Directory.GetFiles(Path.Combine(kit,"Components"),"*.blob").Length==16,"preflight seed readback");
            }
        }else if(action=="checkpack"){
            using(var src=new SourceSet()){
                src.Local=path;src.GetGroups(null,job.Range(0,10));src.CheckApple(path,job.Range(10,100));
                Yes(src.Drivers.Count==16,"offline SHA, CNKL and XAR plus all 16 driver groups");
            }
        }else if(action=="checkstage"){
            Support.ReadBack(path,job);Yes(true,"post-provision readback of complete file-only test media");
        }else if(action=="stagesample"){
            using(var src=new SourceSet()){
                src.Check(path,null,job);
                Yes(src.Drivers.Count==16&&src.Runtime.Length==Pin.Bytes,"launcher preflight received fully verified payload");
            }
        }else{
            var sub=Path.Combine(path,"output");
            var dest=Portable.Choose(sub);
            string exe=Path.Combine(SourceSet.Home,"Navi24-Launcher.exe");
            var home=action=="autokit"?SourceSet.Home:Path.Combine(path,"input");
            Portable.Build(dest,home,exe,job);
            Yes(Util.ShaFile(Path.Combine(dest,Portable.LauncherName))==Util.ShaFile(exe),"reusable launcher is exact copy");
        }
        Console.WriteLine("Passed "+checks+" checks. No physical provider, UEFI-variable write, APFS or reboot.");return 0;
    }
    internal static void Views(string folder){
        Action<Window,string,int,int> shot=(w,n,x,y)=>LauncherTests.Shot(w,Path.Combine(folder,n+".png"),x,y);
        BoardCases.View(shot);
        var bad=Sample();bad.Cards[0].VRamMiB=0;
        var failed=new Bench(PageKind.Check);failed.Describe(Assessment.Inspect(bad,"未确认固件处于兼容模式。"));shot(failed.Window,"Blocked",780,700);
        var pack=new Bench(PageKind.Portable);shot(pack.Window,"Portable",760,653);
        var mgr=new Bench(PageKind.Service);mgr.Describe(new Support{Plan=LauncherTests.Mock(true),Modes="ABRTWFSMCLKHVGEDPNJYIOQUXZ",Mode="W"});
        shot(mgr.Window,"Manage",784,672);shot(mgr.Window,"ManageSmall",576,520);
    }
 }
}
