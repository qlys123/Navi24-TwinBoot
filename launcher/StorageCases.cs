using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Management;

namespace TwinBoot {
 // Pure contract tests. No provider, management instances, physical disk or volume paths.
 internal static class StorageCases {
    static int count;
    static void Good(bool test){if(!test)throw new Exception("contract positive "+count);count++;}
    static void Bad(Action check){
        try{check();}catch(InvalidDataException){count++;return;}
        throw new Exception("unexpected acceptance "+count);
    }
    static void Call(string cls,string method,params object[] pairs){StorageContract.CheckArgs(cls,method,pairs);count++;}
    internal static int Run(string path){
        var rules=StorageContract.Rules;
        Good(rules.Length==5&&rules.Select(r=>r.Name).Distinct().Count()==5);
        Good(StorageContract.For(true,true).Count()==5);
        Good(StorageContract.For(true,false).Count()==4&&!StorageContract.For(true,false).Any(r=>r.Name=="Initialize"));
        Good(StorageContract.For(false,false).Single().Name=="SetAttributes");
        Bad(()=>StorageContract.For(false,true).ToArray());
        foreach(var rule in rules){
            var basis=new Dictionary<string,CimType>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<rule.Fields.Length;i++)basis.Add(rule.Fields[i].ToLowerInvariant(),rule.Types[i]);
            basis.Add("OtherArgument",CimType.Boolean);
            rule.Check(basis);count++;
            for(int i=0;i<rule.Fields.Length;i++){
                var f=rule.Fields[i];
                var missing=new Dictionary<string,CimType>(basis,StringComparer.OrdinalIgnoreCase);
                missing.Remove(f);Bad(()=>rule.Check(missing));missing[f]=CimType.Object;Bad(()=>rule.Check(missing));
            }
            Bad(()=>rule.Check(null));Bad(()=>Call(rule.Class,rule.Name));
        }
        const string disk="MSFT_Disk",part="MSFT_Partition",vol="MSFT_Volume";
        Call(disk,"Initialize","PartitionStyle",(ushort)2);
        Bad(()=>Call(disk,"Initialize","PartitionStyle",(ushort)1));
        Bad(()=>Call(disk,"Initialize","PartitionStyle",(int)2));
        Bad(()=>Call(disk,"Initialize","PartitionStyle",null));
        Bad(()=>Call(disk,"Initialize","PartitionStyle",(ushort)2,"Override",true));
        Bad(()=>Call(disk,"Reset","PartitionStyle",(ushort)2));
        Call(part,"SetAttributes","GptType","{"+SataPlan.Esp+"}");
        Bad(()=>Call(disk,"SetAttributes","GptType","{"+SataPlan.Esp+"}"));
        Bad(()=>Call(part,"SetAttributes","GptType","{"+SataPlan.Data+"}"));
        Bad(()=>Call(part,"SetAttributes","IsHidden",true));
        Call(part,"AddAccessPath","AssignDriveLetter",true);
        Bad(()=>Call(part,"AddAccessPath","AssignDriveLetter",false));
        Bad(()=>Call(part,"AddAccessPath","AccessPath","C"));
        foreach(bool loader in new[]{true,false}){
            object[] args={"FileSystem","FAT32","FileSystemLabel",loader?SataPlan.BootLabel:SataPlan.TargetLabel,"AllocationUnitSize",loader?4096u:16384u,"Full",false,"Force",false};
            Call(vol,"Format",args);
            for(int i=0;i<args.Length;i++){
                object[] changed=(object[])args.Clone();
                if(i%2==0)changed[i]="Unexpected";else if(i<4)changed[i]="NTFS";else if(i==5)changed[i]=loader?16384u:4096u;else changed[i]=true;
                Bad(()=>Call(vol,"Format",changed));
            }
        }
        foreach(long capacity in new long[]{990000000000,1000204886016,1010000000000}){
            for(int k=0;k<3;k++){
                ulong bytes=(ulong)(k==0?SataPlan.BootSize:k==1?SataPlan.SetupSize:SataPlan.SystemBytes(capacity));
                ulong offset=(ulong)(k==0?SataPlan.BootOffset:k==1?SataPlan.SetupOffset:SataPlan.OsOffset);
                string t="{"+(k==2?SataPlan.Apple:SataPlan.Data)+"}";
                object[] args={"Size",bytes,"Offset",offset,"AssignDriveLetter",false,"GptType",t};
                Call(disk,"CreatePartition",args);
                for(int i=1;i<8;i+=2){
                    var change=(object[])args.Clone();
                    if(i==1)change[i]=bytes-512;else if(i==3)change[i]=offset+512;else if(i==5)change[i]=true;else change[i]=SataPlan.Esp;
                    Bad(()=>Call(disk,"CreatePartition",change));
                }
            }
        }
        Console.WriteLine("PASS "+count+" storage schema and argument tests, GPT and RAW, already prepared media, missing or changed parameters.");
        Console.WriteLine("Memory only. No WMI instances, WMI method calls or physical writes.");
        return 0;
    }
 }
}
