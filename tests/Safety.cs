using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml.Linq;
namespace TwinBoot {
 internal static class Safety {
    static int checks;
    static void Check(bool good,string label){
        if(!good)throw new Exception("Failed: "+label);
        checks++;Console.WriteLine("PASS   "+label);
    }
    static void Reject(Action task,string label){
        bool refused=false;
        try{task();}catch(InvalidDataException){refused=true;}
        Check(refused,label);
    }
    static Disk D(bool mac,int num){
        var d=new Disk{Number=num,Bus=mac?"SATA":"NVMe",Key=Guid.NewGuid().ToString(),Bytes=1000204886016,Checked=true,Sector=512,
          Model=mac?"Samsung SSD 870 EVO 1TB":"SAMSUNG MZVL21T0HCLR-00B00",Boot=!mac,System=!mac};
        d.Parts.Add(new Part{Number=1,Bytes=209715200,Type="EFI",GptId=Guid.NewGuid(),Offset=1048576,Protected=true});
        d.Parts.Add(new Part{Number=2,Type=mac?"APFS":"数据",Bytes=998000000000,Offset=210763776,Protected=!mac});
        return d;
    }
    static byte[] Entry(Disk d,string path){
        var p=d.Parts[0];byte[] u=Encoding.Unicode.GetBytes(path+"\0");
        var b=new MemoryStream();var w=new BinaryWriter(b);w.Write(1);w.Write((ushort)(42+4+(path.Length==0?0:u.Length+4)));
        w.Write(Encoding.Unicode.GetBytes("Synthetic\0"));
        w.Write(new byte[]{4,1,42,0});w.Write(p.Number);w.Write(p.Offset/d.Sector);w.Write(p.Bytes/d.Sector);
        w.Write(p.GptId.ToByteArray());w.Write((ushort)0x0202);
        if(path.Length>0){w.Write((ushort)0x0404);w.Write((ushort)(u.Length+4));w.Write(u);}
        w.Write(new byte[]{127,255,4,0});w.Flush();return b.ToArray();
    }
    static void Switch(){
        var m=D(true,2);var w=D(false,0);var disks=new List<Disk>{m,w};
        string def=@"\EFI\BOOT\BOOTX64.EFI",win=@"\EFI\Microsoft\Boot\bootmgfw.efi";
        var lst=new Dictionary<ushort,byte[]>{{1,Entry(w,win)},{2,Entry(m,def)}};
        byte[] seq={1,0,2,0}, cur={1,0},next=null;
        Func<SwitchPlan> read=()=>SwitchPlan.Resolve(disks,seq,cur,next,key=>lst.ContainsKey(key)?lst[key]:null);
        var ok=read();
        Check(ok.Mac.Id==2&&ok.Win.Id==1&&ok.Same(read())&&!ok.Pending,"two distinct GPT disks and stable records");
        int calls=0;
        string preview=BootRead.Preview(()=>{calls++;return read();});
        Check(calls==2&&preview.Contains("Boot0001")&&preview.Contains("Boot0002")&&preview.Contains("常规 SATA 菜单")&&
            !preview.Contains(m.Parts[0].GptId.ToString())&&next==null,"read-only preview, two reads, no private identifiers");
        int counter=0;
        Reject(()=>BootRead.Preview(()=>{if(++counter==2)seq=new byte[]{1,0,2,0,9,0};return read();}),"unrelated BootOrder mutation");
        seq=new byte[]{1,0,2,0};counter=0;
        Reject(()=>BootRead.Preview(()=>{if(++counter==2)next=new byte[]{2,0};return read();}),"pending choice changed between reads");
        Check(BootRead.Preview(read).Contains("一次性任务"),"already pending same selection, preview only");next=null;
        lst[2]=Entry(m,@"\EFI\N24B\OpenCore.efi");
        Check(BootRead.Preview(read).Contains("直达 OpenCore"),"explain direct OC route");
        lst[2]=Entry(m,"");Check(BootRead.Preview(read).Contains("默认 UEFI"),"explain whole ESP path");lst[2]=Entry(m,def);
        var b=lst[2];Check(BootRecord.Parse(2,null)==null&&Enumerable.Range(0,b.Length).All(n=>BootRecord.Parse(2,b.Take(n).ToArray())==null),"all truncated UEFI load options rejected");
        next=new byte[]{2,0};Check(read().Pending&&!ok.Same(read()),"detect existing BootNext for same target");
        next=new byte[]{1,0};Reject(()=>read(),"preserve unrelated BootNext");next=null;
        cur[0]=2;Reject(()=>read(),"BootCurrent does not match Windows");cur[0]=1;
        seq=new byte[]{2,0,1,0};Reject(()=>read(),"Windows is not first");
        seq=new byte[]{1,0,2,0,2,0};Reject(()=>read(),"duplicate BootOrder entry");
        seq=new byte[]{1,0,2,0,3,0};lst[3]=Entry(m,def);Reject(()=>read(),"two indistinguishable SATA launchers");
        lst[3]=Entry(m,@"\EFI\N24W\OpenCore.efi");Check(read().Mac.Id==2,"prefer common selector over optional profiles");
        seq=new byte[]{1,0,2,0};
        lst[2]=Entry(m,@"\EFI\unwanted\unknown.efi");Reject(()=>read(),"unexpected executable on target ESP");
        lst[2]=Entry(w,def);Reject(()=>read(),"wrong GPT partition");
        lst[2]=Entry(m,"");Check(read().Mac.Id==2,"whole ESP fallback on exact GPT disk");
        lst[2]=b;b[0]=0;Reject(()=>read(),"inactive boot record");b[0]=1;
        m.Parts[0].Offset+=512;Reject(()=>read(),"partition geometry mismatch");m.Parts[0].Offset-=512;
        m.Parts[1].Type="数据";Reject(()=>read(),"SATA lacks APFS");
        Reject(()=>SwitchPlan.Resolve(disks,seq,cur,next,key=>lst[key],d=>false),"no verified SATA receipt");
        Check(SwitchPlan.Resolve(disks,seq,cur,next,key=>lst[key],d=>d==m).Mac.Id==2,"exact verified SATA preparation may boot before APFS");
        Reject(()=>SwitchPlan.Resolve(disks,seq,cur,new byte[]{1,0},key=>lst[key],d=>d==m),"a prepared disk cannot override existing BootNext");
        Reject(()=>SwitchPlan.Resolve(disks,seq,cur,next,key=>key==2?Entry(w,def):lst[key],d=>d==m),"verified preparation cannot replace an ESP match");
        m.Parts[1].Type="APFS";
        m.Bytes=500107862016;Reject(()=>read(),"wrong capacity");m.Bytes=1000204886016;
        m.Bus="USB";Reject(()=>read(),"USB bridge cannot be the SATA system");m.Bus="SATA";
        m.Locked=true;Reject(()=>read(),"offline or locked disk");m.Locked=false;
        w.Model="Unrelated NVMe";Reject(()=>read(),"Windows on different NVMe");w.Model="PM9A1";
        var other=D(true,3);disks.Add(other);Reject(()=>read(),"two 870 EVO candidates");
        other.Bus="USB";other.Parts[0].GptId=m.Parts[0].GptId;Reject(()=>read(),"cloned ESP GUID");disks.Remove(other);
        m.Sector=w.Sector=4096;lst[2]=Entry(m,def);lst[1]=Entry(w,win);
        Check(read().Mac.StartLba==256,"4096-byte logical sectors");
        m.Model="Samsung SSD 870 EVO Plus 1TB";Reject(()=>read(),"ambiguous PLUS model cannot receive BootNext");
        m.Model="Samsung SSD 870 EVO 1TB Copy";Reject(()=>read(),"lookalike model cannot receive BootNext");
        m.Model="Samsung 870 QVO 1TB";Reject(()=>read(),"QVO is not EVO");m.Model="870 EVO 1TB";
        m.System=true;Reject(()=>read(),"secondary disk also contains system files");m.System=false;
        lst[1]=Entry(w,def);Reject(()=>read(),"Windows first entry is not bootmgfw");
    }
    static void HardwareTests(string root){
        var h=new Hardware{Cpu="AMD Ryzen 5 5600XT 6-Core Processor",Cores=6,Threads=12,Brand="Gigabyte Technology Co., Ltd.",
            Board="B550M X AORUS ELITE WIFI7",Revision="1.0",Cable="DP"};
        h.Cards.Add(new Card{Name="AMD Radeon RX 6500 XT",Id="1002:743F 00001002",VRamMiB=4096});
        h.Devices.AddRange(new[]{"PCI 10EC:8125 Ethernet","HDA 10EC:1220 Analog","PCI 10EC:8922 WLAN","USB 0BDA:8922 Bluetooth"});
        h.Controllers.Add("1022:149C 50071458");
        var sata=D(true,2);sata.Parts.Clear();h.Disks.Add(sata);h.Disks.Add(D(false,0));
        var o=new Options{Hw=h,Mode=2,UseNetwork=true,UseSound=true,Experimental=true};o.Check();
        Check(h.Pair&&h.Exact&&h.Bt&&o.Radio&&o.Wireless,"designated target and RTL8922AE pair");
        h.Cards[0].Name="AMD Radeon RX 6400";Reject(()=>o.Check(),"same PCI ID with wrong GPU");h.Cards[0].Name="RX 6500 XT";
        h.Cards[0].VRamMiB=8192;Reject(()=>o.Check(),"wrong VRAM");h.Cards[0].VRamMiB=4096;
        h.Cards.Add(new Card{Name="AMD Radeon Graphics",Id="1002:9999"});Reject(()=>o.Check(),"second GPU");h.Cards.RemoveAt(1);
        h.Cores=8;Reject(()=>o.Check(),"six core patches never applied to eight cores");h.Cores=6;
        h.Board="B550M WiFi 7";o.Check();Check(!o.Wireless&&!o.Radio,"unexpected board revision family cannot inherit wireless profile");h.Board="B550M X AORUS ELITE WIFI7";
        h.Devices.RemoveAt(3);Check(!o.Radio&&o.Wireless,"unknown Bluetooth ID omits R");h.Devices.Add("USB 0BDA:8922 Bluetooth");
        o.Map=true;Reject(()=>o.Check(),"empty port map blocked");
        for(int p=1;p<=15;p++)h.Ports.Add(new UsbPort{Controller=h.Controllers[0],Port=p,Kind=3,Selected=true,Device="Test device"});
        var map=BootKit.Usb(h);
        Check(map.ToString().Contains("0x149C1022")&&!o.Radio,"15 logical ports and no spurious internal radio");
        h.Ports[3].Kind=255;h.Ports[3].Device="0BDA:8922 蓝牙候选";
        Check(o.Radio&&BootKit.Usb(h).ToString().Contains("255"),"retain confirmed internal Bluetooth port");
        h.Ports.Add(new UsbPort{Controller=h.Controllers[0],Port=16,Kind=3,Selected=true,Device="Test device"});
        Reject(()=>BootKit.Usb(h),"16 ports in a single controller");h.Ports.RemoveAt(15);
        h.Controllers.Add(h.Controllers[0]);Reject(()=>BootKit.Usb(h),"ambiguous controller match");h.Controllers.RemoveAt(1);
        string json=Path.Combine(root,"fixture.json");h.Save(json);
        var got=Hardware.Load(json);
        Check(got.GpuOK&&got.Bt&&got.Ports.Count==15&&!File.ReadAllText(json).Contains(sata.Key)&&!File.ReadAllText(json).Contains("GptId"),"serial and partition IDs excluded from JSON");
        Check(got.Disks.All(d=>!d.Thumb),"report cannot authorize physical writes");
        h.Ports.RemoveAt(6);Inventory.MergePorts(h,got);Check(h.Ports.Count==15,"merge scans from the same USB controllers");
        got.Board="Other";Reject(()=>Inventory.MergePorts(h,got),"no cross-computer port merge");
        h.Devices.Clear();Reject(()=>o.Check(),"unmatched Ethernet and audio do not load");
        h.Disks[0].Parts.Add(new Part{Number=1,Type="EFI",Bytes=104857600});Check(!h.Pair,"existing SATA ESP not an empty target");
    }
    static void MediaTests(string root){
        var d=new Disk{Checked=true,Number=4,Bus="USB",Bytes=32000000000,Key="fake",Model="Removable"};
        d.Parts.Add(new Part{Number=1,Fs="FAT32",Letter="V",Bytes=31900000000,Type="数据",Offset=1048576});
        Check(UsbTarget.Allowed(d),"single removable partition prefilter");
        d.System=true;Check(!UsbTarget.Allowed(d),"Windows system volume excluded");d.System=false;
        d.Boot=true;Check(!UsbTarget.Allowed(d),"boot volume excluded");d.Boot=false;
        d.Parts[0].Protected=true;Check(!UsbTarget.Allowed(d),"hidden or locked partition excluded");d.Parts[0].Protected=false;
        d.Bus="NVMe";Check(!UsbTarget.Allowed(d),"no NVMe writes");d.Bus="SATA";Check(!UsbTarget.Allowed(d),"no SATA unguarded writes");d.Bus="USB";
        d.Model="PM9A1";Check(!UsbTarget.Allowed(d),"PM9A1 behind USB bridge excluded");
        d.Model="Samsung 870 EVO 1TB";Check(!UsbTarget.Allowed(d),"870 behind USB bridge excluded");d.Model="Removable";
        d.Parts[0].Type="EFI";Check(!UsbTarget.Allowed(d),"existing ESP blocked");d.Parts[0].Type="数据";
        d.Parts[0].Fs="exFAT";Check(!UsbTarget.Allowed(d),"non-FAT32 medium blocked");d.Parts[0].Fs="FAT32";
        d.Parts[0].Letter="C";Check(!UsbTarget.Allowed(d),"system letter protected");d.Parts[0].Letter="V";
        d.Parts.Add(new Part{Number=2,Type="数据"});Check(!UsbTarget.Allowed(d),"multiple USB partitions excluded");d.Parts.RemoveAt(1);
        var a=new UsbTarget{Device=d,Part=d.Parts[0],Root="placeholder",VolumeId="one"};
        var b=new UsbTarget{Device=d,Part=d.Parts[0],Root="placeholder",VolumeId="two"};
        Check(!a.Matches(b)&&a.Phrase=="USB 4 V","substituted volume rejected and confirmation uses disk + letter");
        // No Windows API writes or firmware calls are reachable from these tests.
        Reject(()=>new Item("../escape",new byte[]{1}),"block parent traversal");
        Reject(()=>new Item("EFI/BOOT/../BOOTX64.efi",new byte[]{1}),"block nested traversal");
        Reject(()=>new Item("x:y",new byte[]{1}),"block ADS paths");
        Reject(()=>Util.CheckDir(Path.Combine(root,"EFI","nested")),"block protected directories");
        Reject(()=>Maker.Preflight(new Options{Destination=Path.Combine(Path.GetPathRoot(Environment.SystemDirectory),"reserved")}),"Windows system volume excluded as workspace");
        var p=new Product();
        p.Add("EFI/BOOT/BOOTX64.EFI",new byte[]{21,22,23});
        p.Add("com.apple.recovery.boot/BaseSystem.dmg",new byte[]{5,6,7,8});
        p.Add("EFI/OC/config.plist",new byte[]{1,9,3});
        p.Files[0].Offset=4;p.Files[2].Offset=7;
        byte[] bytes={5,6,7,8,21,22,23,1,9,3};
        int ticks=0;var j=new Job();string path=Util.Fresh(root,"copy");
        using(var file=new MemoryStream(bytes))UsbTarget.CopyStream(p,file,path,()=>ticks++,j);
        Check(ticks>=9&&p.Files.All(x=>Util.ShaFile(Path.Combine(path,x.Name))==x.Hash),"copy / reread using regular files only");
        using(var file=new MemoryStream(bytes))Reject(()=>UsbTarget.CopyStream(p,file,path,()=>{},j),"do not merge pre-existing folders");
        bytes[2]=0;path=Util.Fresh(root,"damage");
        using(var file=new MemoryStream(bytes))Reject(()=>UsbTarget.CopyStream(p,file,path,()=>{},j),"changed payload refused");
        Check(!File.Exists(Path.Combine(path,"EFI","BOOT","BOOTX64.EFI")),"do not activate incomplete media");
        string scratch=Util.Fresh(root,"cancel");var cts=new CancellationTokenSource();cts.Cancel();
        try{using(var f=new MemoryStream(bytes))UsbTarget.CopyStream(p,f,scratch,()=>{},new Job{Token=cts.Token});throw new Exception("did not stop");}catch(OperationCanceledException){}
        Check(Directory.GetFileSystemEntries(scratch).Length==0,"cancel before any output");
    }
    static void AppleTests(string root,string path){
        var p=Apple.Package();
        Check(p.Total==15653327810&&p.Chunks.Count==1493,"full 24H350 manifest boundaries");
        Apple.CheckRange(12,10,32,206,"bytes 12-21/32",10);
        Reject(()=>Apple.CheckRange(12,10,32,200,"",10),"no silent full body on range request");
        Reject(()=>Apple.CheckRange(12,10,32,206,"bytes 13-22/32",10),"misaligned CDN range");
        Reject(()=>Apple.CheckRange(12,10,32,206,"bytes 12-21/32",9),"truncated CDN range");
        Reject(()=>Manifest.Recovery(new byte[328],Apple.Modulus()),"malformed chunk list");
        Reject(()=>Manifest.Package(Encoding.ASCII.GetBytes("32\tbad")),"malformed full manifest");
        if(path!=null){
            var file=Path.Combine(path,Apple.ListFile);
            var c=File.ReadAllBytes(file);
            Check(Manifest.Recovery(c,Apple.Modulus()).Total==Apple.RecoveryBytes,"Apple signed CNKL valid");
            c[53]^=1;Reject(()=>Manifest.Recovery(c,Apple.Modulus()),"single changed signed chunk byte refused");
            c[53]^=1;c[c.Length-6]^=1;Reject(()=>Manifest.Recovery(c,Apple.Modulus()),"changed CNKL signature refused");
            using(var f=Util.Read(Path.Combine(path,Apple.FullFile)))Apple.VerifyXar(f);
            Check(true,"XAR envelope and Apple certificate pins");
            var corrupt=Path.Combine(root,"corrupt.dmg");
            using(var f=Util.New(corrupt))f.SetLength(Apple.RecoveryBytes);
            using(var f=Util.Read(corrupt))Reject(()=>Apple.ReadCnk(file).Verify(f,new Job()),"matching length does not validate damaged recovery");
        }
        string input=Path.Combine(root,"dummy");
        var trim=Util.Resource("Hashes").Take(3).ToArray();
        Util.Save(input,trim);
        Reject(()=>Apple.Fetch(input,p,(i,c,b,j)=>{throw new Exception("bad existing cache triggered network");},new Job(),1),"no silent replacement of corrupted completed payload");
        Check(File.ReadAllBytes(input).SequenceEqual(trim),"existing data preserved");
    }
    internal static int Run(string workspace,string appleDir){
        string dest=Util.Fresh(Path.GetFullPath(workspace),"Safety");
        Switch();HardwareTests(dest);MediaTests(dest);AppleTests(dest,appleDir);
        Console.WriteLine("Passed "+checks+" verification cases. Synthetic equipment, file-backed I/O only.");return 0;
    }
    internal static int Media(string root,string path,string expected){
        var p=Bundled.Open(Path.GetFullPath(path),expected);var job=new Job{Progress=(i,s)=>{if(i==100)Console.WriteLine(s);}};
        Reject(()=>Bundled.Open(Path.GetFullPath(path),new string('0',64)),"mismatched release index");
        string dir=Util.Fresh(Path.GetFullPath(root),"copytest");
        int ticks=0;
        using(var src=Util.Read(p.ImageFile)){
            p.CheckFiles(src,job);
            UsbTarget.CopyStream(p,src,dir,()=>ticks++,job);
        }
        Check(ticks>=p.Files.Count*3&&Directory.GetFiles(dir,"*",SearchOption.AllDirectories).Length==p.Files.Count,"verified round trip for "+p.Files.Count+" files without raw devices");
        Console.WriteLine("Total "+p.VolumeBytes+" bytes and "+ticks+" identity callbacks.");return 0;
    }
 }
}
