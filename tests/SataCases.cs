using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Management;

namespace TwinBoot {
 internal static class SataCases {
    // A test-only provider. No user-provided disk identifiers or write APIs.
    internal sealed class Memory:ISataActions {
        public readonly List<string> Calls=new List<string>();
        public int Stop=-1,Change=-1;
        public int Step;
        public bool BootFat,SetupFat,Activated,APFS;
        public Action<Disk,Disk> Mutate;
        public string Media="E",Efi="F";
        static Guid U(int i){return new Guid("8f7c6611-436a-471d-8d2b-"+i.ToString("D12"));}
        static Part Part(int i,string type,long a,long n){return new Part{GptId=U(i+10),Number=i,GptType=type,Type=type==SataPlan.Esp?"EFI":"模拟",Offset=a,Bytes=n,Letter=""};}
        public List<Disk> Disks(){
            var w=new Disk{Number=0,Bytes=1024209543168,Bus="NVMe",Model="Samsung PM9A1",Boot=true,System=true,Checked=true,Sector=512,Key=new string('a',64),DiskId=U(1),Style=2};
            w.Parts.Add(Part(11,SataPlan.Esp,1048576,104857600));
            var s=new Disk{Number=2,Bytes=1000204886016,Bus="SATA",Model="Samsung SSD 870 EVO 1TB",Checked=true,Sector=512,Key=new string('b',64),Style=0,Provisionable=true};
            if(Step>=1){s.Style=2;s.DiskId=U(2);s.Parts.Add(Part(1,SataPlan.Msr,1048576,16777216));}
            if(Step>=2){
                var x=Part(2,Activated?SataPlan.Esp:SataPlan.Data,SataPlan.BootOffset,SataPlan.BootSize);
                if(BootFat){x.Fs="FAT32";if(!Activated)x.Letter=Efi;}
                s.Parts.Add(x);
            }
            if(Step>=3){
                var x=Part(3,SataPlan.Data,SataPlan.SetupOffset,SataPlan.SetupSize);if(SetupFat){x.Fs="FAT32";x.Letter=Media;}s.Parts.Add(x);
            }
            if(Step>=4)s.Parts.Add(Part(4,APFS?SataPlan.Apfs:SataPlan.Apple,SataPlan.OsOffset,(s.Bytes-SataPlan.OsOffset-256*SataPlan.MiB)/SataPlan.MiB*SataPlan.MiB));
            if(Calls.Count==Change)s.Key=new string('c',64);
            if(Mutate!=null)Mutate(s,w);
            return new List<Disk>{w,s};
        }
        public SataPlan Scan(){return SataPlan.Read(Disks());}
        void AddCall(string s){if(Calls.Count==Stop)throw new InvalidDataException("simulated failure");Calls.Add(s);}
        public void Initialize(SataPlan p){if(!p.Empty||Step!=0)throw new Exception("unexpected initialize");AddCall("init");Step++;}
        public void Add(SataPlan p,int stage,long offset,long size,string type){
            if(stage!=Step||offset!=new[]{SataPlan.BootOffset,SataPlan.SetupOffset,SataPlan.OsOffset}[stage-1]||size!=new[]{SataPlan.BootSize,SataPlan.SetupSize,p.OsSize}[stage-1]||type!=(stage==3?SataPlan.Apple:SataPlan.Data))throw new Exception("wrong size or step");
            AddCall("create"+stage);Step++;
        }
        public void FormatFresh(SataPlan p,Part x,string label){
            if(x==p.Loader&&!BootFat&&Step==2&&label==SataPlan.BootLabel){AddCall("fat1");BootFat=true;return;}
            if(x==p.Setup&&!SetupFat&&Step==3&&label==SataPlan.TargetLabel){AddCall("fat2");SetupFat=true;return;}
            throw new Exception("attempt to format existing partition or OS");
        }
        public void Mark(SataPlan p){if(!p.Complete||p.Activated||!BootFat||!SetupFat)throw new Exception("unready");AddCall("mark");}
    }
    static int tests;
    static void Pass(bool x,string s){if(!x)throw new Exception("test failed: "+s);tests++;Console.WriteLine("PASS  "+s);}
    static void Refuse(Action f,string s){
        try{f();}catch(InvalidDataException){Pass(true,s);return;}throw new Exception("unexpected acceptance: "+s);
    }
    static void Bad(string title,Action<Disk,Disk> m){Refuse(()=>new Memory{Mutate=m}.Scan(),title);}
    public static int Run(){
        var v=new Memory();var orig=v.Scan();
        var p=SataProvision.Execute(v,orig,"SATA 2 870",q=>{});
        Pass(String.Join(",",v.Calls)=="init,create1,fat1,create2,fat2,create3,mark","RAW: initialize once, only two new small FAT volumes, no format of OS area");
        Pass(p.OsSize>900*SataPlan.GiB && p.OsSize+SataPlan.OsOffset+256*SataPlan.MiB<=p.Target.Bytes,"system reservation bounded by GPT tail");
        Pass(p.Receipt().Split('\n').Length==8&&p.Receipt()==v.Scan().Receipt(),"SATA receipt stable with distinct partition GUIDs");
        var g=new Memory{Step=1};var g0=g.Scan();SataProvision.Execute(g,g0,g0.Challenge,t=>{});
        Pass(!g.Calls.Contains("init")&&g.Calls.Count==6,"empty GPT with MSR is not re-initialized");
        var q0=new Memory();Refuse(()=>SataProvision.Execute(q0,q0.Scan(),"SATA 0 870",t=>{}),"wrong confirmation");
        Pass(q0.Calls.Count==0,"no writes on wrong phrase");
        Refuse(()=>SataProvision.Execute(v,p,p.Challenge,t=>{}),"existing full layout never formatted again");
        foreach(int k in new[]{2,3,4}){
            var b=new Memory{Step=k};Refuse(()=>SataProvision.Execute(b,b.Scan(),"SATA 2 870",t=>{}),"do not reuse partial layout "+k);
        }
        Bad("disk is Windows boot",(s,w)=>s.Boot=true);
        Bad("disk is Windows system",(s,w)=>s.System=true);
        Bad("foreign NVMe",(s,w)=>s.Bus="NVMe");
        Bad("870 on USB bridge",(s,w)=>s.Bus="USB");
        Bad("870 on RAID",(s,w)=>s.Bus="RAID");
        Bad("970 EVO Plus",(s,w)=>s.Model="Samsung SSD 970 EVO Plus 1TB");
        Bad("870 QVO",(s,w)=>s.Model="Samsung SSD 870 QVO 1TB");
        Bad("unknown suffix",(s,w)=>s.Model="Samsung SSD 870 EVO 1TB copy");
        Bad("ambiguous 870 EVO Plus",(s,w)=>s.Model="Samsung SSD 870 EVO Plus 1TB");
        Bad("wrong capacity",(s,w)=>s.Bytes=500000000000L);
        Bad("larger capacity",(s,w)=>s.Bytes=2000000000000L);
        Bad("empty disk ID",(s,w)=>s.Key=null);
        Bad("identical physical keys",(s,w)=>s.Key=w.Key);
        Bad("locked target",(s,w)=>s.Locked=true);
        Bad("unhealthy or clustered",(s,w)=>s.Provisionable=false);
        Bad("unknown storage fields",(s,w)=>s.Checked=false);
        Bad("unknown sector size",(s,w)=>s.Sector=0);
        Bad("MBR disk",(s,w)=>s.Style=1);
        Bad("GPT without GUID",(s,w)=>s.Style=2);
        Bad("unrelated Windows disk",(s,w)=>w.Model="Other Windows Drive");
        Bad("missing Windows ESP",(s,w)=>w.Parts.Clear());
        Bad("unknown Windows boot",(s,w)=>w.Boot=false);
        Bad("Windows system on different device",(s,w)=>w.System=false);
        Bad("duplicate disk number",(s,w)=>s.Number=w.Number);
        Bad("existing data partition",(s,w)=>{s.Style=2;s.DiskId=Guid.NewGuid();s.Parts.Add(new Part{GptType=SataPlan.Data,GptId=Guid.NewGuid(),Number=1,Bytes=300000000L,Offset=1048576});});
        var duo=new Memory().Disks();var d=new Memory().Disks()[1];d.Number=5;d.Key=new string('c',64);duo.Add(d);
        Refuse(()=>SataPlan.Read(duo),"two valid 870s");
        Refuse(()=>new Memory{Step=4,APFS=true}.Scan(),"APFS exists");
        Refuse(()=>new Memory{Step=4,Mutate=(s,w)=>s.Parts[2].Offset+=512}.Scan(),"offset mismatch");
        Refuse(()=>new Memory{Step=4,Mutate=(s,w)=>s.Parts[3].GptId=s.Parts[2].GptId}.Scan(),"duplicate partition GUID");
        Refuse(()=>new Memory{Step=4,Mutate=(s,w)=>s.Parts[3].Letter="G"}.Scan(),"unexpected target drive letter");
        Refuse(()=>new Memory{Step=2,Activated=true}.Scan(),"premature ESP");
        Refuse(()=>new Memory{Step=4,BootFat=true,SetupFat=true,Efi="E"}.Scan(),"staging letter alias");
        for(int k=0;k<7;k++){
            var fake=new Memory{Stop=k};Refuse(()=>SataProvision.Execute(fake,orig,orig.Challenge,t=>{}),"fault at step "+k);
            Pass(fake.Calls.Count==k,"no further operations "+k);
        }
        for(int k=0;k<7;k++){
            var fake=new Memory{Change=k};Refuse(()=>SataProvision.Execute(fake,orig,orig.Challenge,t=>{}),"physical substitution at step "+k);
            Pass(fake.Calls.Count==k,"no action on changed disk "+k);
        }
        v.Activated=true;var fin=v.Scan();fin.VerifyPrepared(true);Pass(fin.Receipt()==p.Receipt()&&fin.LayoutKey!=p.LayoutKey,"only the new boot type changed");
        Refuse(()=>p.Unchanged(fin),"no reuse after seal");
        Console.WriteLine("Passed "+tests+" memory-only provisioning checks. No physical provider invoked.");return 0;
    }
 }
}
