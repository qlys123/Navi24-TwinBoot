using System;
using System.Linq;
using System.IO;
using System.Management;
using System.Collections.Generic;

namespace TwinBoot {
 // No instances or drive paths are requested. Check the installed WMI class
 // metadata before changing a blank disk, and the actual argument shape again
 // at the existing provider boundary. An interrupted file stage only needs
 // the final type change. Preflight never invokes a WMI instance method.
 internal static class StorageContract {
    internal sealed class Rule {
        internal readonly string Class,Name;
        internal readonly string[] Fields;
        internal readonly CimType[] Types;
        internal Rule(string cls,string method,params object[] args){
            Class=cls;Name=method;
            Fields=new string[args.Length/2];Types=new CimType[Fields.Length];
            for(int n=0;n<Fields.Length;n++){Fields[n]=(string)args[n*2];Types[n]=(CimType)args[n*2+1];}
        }
        internal void Check(IDictionary<string,CimType> actual){
            for(int i=0;i<Fields.Length;i++){
                CimType value;
                Util.Require(actual!=null&&actual.TryGetValue(Fields[i],out value)&&Types[i]==value,
                    "此 Windows 的存储接口不支持 "+Name+" / "+Fields[i]+"。请保留原分区，改用兼容的 Windows 环境。");
            }
        }
    }
    internal static readonly Rule[] Rules={
        new Rule("MSFT_Disk","Initialize","PartitionStyle",CimType.UInt16),
        new Rule("MSFT_Disk","CreatePartition","Size",CimType.UInt64,"Offset",CimType.UInt64,"AssignDriveLetter",CimType.Boolean,"GptType",CimType.String),
        new Rule("MSFT_Volume","Format","FileSystem",CimType.String,"FileSystemLabel",CimType.String,"AllocationUnitSize",CimType.UInt32,"Full",CimType.Boolean,"Force",CimType.Boolean),
        new Rule("MSFT_Partition","AddAccessPath","AssignDriveLetter",CimType.Boolean),
        new Rule("MSFT_Partition","SetAttributes","GptType",CimType.String)
    };
    internal static IEnumerable<Rule> For(bool empty,bool raw){
        Util.Require(!raw||empty,"RAW 磁盘状态冲突。");
        return Rules.Where(r=>r.Name=="SetAttributes"||(empty&&(raw||r.Name!="Initialize")));
    }
    internal static void Inspect(bool empty,bool raw){
        var scope=new ManagementScope(@"\\.\root\Microsoft\Windows\Storage",new ConnectionOptions{Timeout=TimeSpan.FromSeconds(15)});
        foreach(var group in For(empty,raw).GroupBy(r=>r.Class)){
            using(var type=new ManagementClass(scope,new ManagementPath(group.Key),new ObjectGetOptions{Timeout=TimeSpan.FromSeconds(15)})){
                type.Get();
                foreach(var rule in group){
                    var method=type.Methods.Cast<MethodData>().SingleOrDefault(m=>String.Equals(m.Name,rule.Name,StringComparison.OrdinalIgnoreCase));
                    Util.Require(method!=null,"缺少存储接口 "+rule.Name+"，已停止自动准备。");
                    using(var args=method.InParameters){
                        Util.Require(args!=null,"无法获取存储接口 "+rule.Name+" 的参数。");
                        var fields=args.Properties.Cast<PropertyData>().Where(p=>!p.IsArray).ToDictionary(p=>p.Name,p=>p.Type,StringComparer.OrdinalIgnoreCase);
                        rule.Check(fields);
                    }
                }
            }
        }
    }
    internal static void Preflight(SataPlan p){
        Util.Require(p!=null&&!p.Activated&&(p.Empty||p.Complete),"当前磁盘不是待准备的布局。");
        Inspect(p.Empty,p.Target.Style==0);
    }
    internal static void CheckArgs(string cls,string method,object[] pairs){
        Rule rule=Rules.SingleOrDefault(r=>r.Name==method&&String.Equals(r.Class,cls,StringComparison.OrdinalIgnoreCase));
        Util.Require(rule!=null&&pairs!=null&&pairs.Length==2*rule.Fields.Length,"存储操作或参数数量不符。");
        for(int i=0;i<rule.Fields.Length;i++){
            var value=pairs[i*2+1];
            var type=value is string?CimType.String:value is bool?CimType.Boolean:value is ushort?CimType.UInt16:value is uint?CimType.UInt32:value is ulong?CimType.UInt64:CimType.None;
            Util.Require(rule.Fields[i]==pairs[2*i] as string&&rule.Types[i]==type,"存储参数名或类型不符。");
        }
        if(method=="Initialize")Util.Require((ushort)pairs[1]==2,"只允许 GPT。");
        else if(method=="SetAttributes")Util.Require((string)pairs[1]=="{"+SataPlan.Esp+"}","只允许已核验独立 EFI 的类型变更。");
        else if(method=="AddAccessPath")Util.Require((bool)pairs[1],"仅允许自动分配新卷盘符。");
        else if(method=="Format"){
            string label=(string)pairs[3];uint allocation=(uint)pairs[5];
            Util.Require((string)pairs[1]=="FAT32"&&!(bool)pairs[7]&&!(bool)pairs[9]&&
                ((label==SataPlan.BootLabel&&allocation==4096)||(label==SataPlan.TargetLabel&&allocation==16384)),"禁止其他文件系统、强制或完整格式化。");
        }else if(method=="CreatePartition"){
            ulong bytes=(ulong)pairs[1],start=(ulong)pairs[3];string guid=(string)pairs[7];
            Util.Require(!(bool)pairs[5]&&((guid=="{"+SataPlan.Data+"}"&&
               ((start==SataPlan.BootOffset&&bytes==SataPlan.BootSize)||(start==SataPlan.SetupOffset&&bytes==SataPlan.SetupSize)))||
               (guid=="{"+SataPlan.Apple+"}"&&start==SataPlan.OsOffset&&bytes%SataPlan.MiB==0&&bytes>=(ulong)SataPlan.SystemBytes(990000000000L)&&bytes<=(ulong)SataPlan.SystemBytes(1010000000000L))),"分区参数超出固定布局。");
        }
    }
 }
}
