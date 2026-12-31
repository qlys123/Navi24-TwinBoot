using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace TwinBoot {
 internal static class SataReview {
    public const string Sums="EFI.SHA256",Done="N24READY.TXT";
    public static string Menu(bool radio,bool wifi,bool audio){
        return "AB"+(radio?"RT":"")+(wifi?"WF":"")+"SM"+(audio?"CL":"")+(radio?"KH":"")+"VGE"+(audio?"D":"")+"P"+(radio&&wifi?"N":"")+(radio?"J":"")+(wifi?"YIOQ":"")+(wifi&&radio?"U":"")+"X"+(wifi?"Z":"");
    }
    public static void Ready(string root,string digest){
        string path=Path.Combine(root,Done);Util.NoLink(path);
        Util.Require(Regex.IsMatch(digest??"",@"\A[a-f0-9]{64}\z")&&File.Exists(path)&&new FileInfo(path).Length<128&&
            File.ReadAllText(path,Util.Utf8)=="N24-SATA-11\n"+digest+"\n","安装资料核验标记不符。");
    }
    // Service only. The raw provisioner still requires the exact original
    // receipt. A converted slice never becomes eligible for another format.
    internal static bool Converted(SataPlan p,string original,string note){
        if(!p.Complete||!p.Activated||p.SystemArea.GptType!=SataPlan.Apfs||original==null||note==null)return false;
        string[] ids=note.Split('/');
        if(ids.Length!=6||ids[0]!="N24-24H350"||ids[1]!=p.Setup.GptId.ToString("D")||ids[2]!=p.Loader.GptId.ToString("D")||
           ids[4]!=p.SystemArea.GptId.ToString("D")||ids[5].Length!=37||ids[5][36]!='\n')return false;
        Guid former,volume;
        if(!Guid.TryParseExact(ids[3],"D",out former)||ids[3]!=former.ToString("D")||
           !Guid.TryParseExact(ids[5].Substring(0,36),"D",out volume)||ids[5]!=volume.ToString("D")+"\n")return false;
        var distinct=new[]{p.Target.DiskId,p.Loader.GptId,p.Setup.GptId,p.SystemArea.GptId,former,volume};
        if(distinct.Contains(Guid.Empty)||distinct.Distinct().Count()!=distinct.Length)return false;
        var fields=p.Receipt().Split('\n');fields[4]=ids[3];
        return original==String.Join("\n",fields);
    }
    static void ActiveReceipt(SataPlan p){
        if(p.SystemArea.GptType!=SataPlan.Apfs){SataBind.VerifyNote(p.StageRoot,p);return;}
        string a=Path.Combine(p.StageRoot,SataPlan.Stamp);Util.NoLink(a);
        Util.Require(File.Exists(a)&&new FileInfo(a).Length<512,"缺少原始 SATA 凭据。请保留磁盘，勿重新分区。");
        string original=File.ReadAllText(a,Util.Utf8);
        if(original==p.Receipt())return;
        string r=Path.Combine(p.StageRoot,"N24APFS.TXT");Util.NoLink(r);
        Util.Require(File.Exists(r)&&new FileInfo(r).Length<256&&Converted(p,original,File.ReadAllText(r,Util.Utf8)),
            "无法确认 APFS 转换后的磁盘标识。保留现有布局，使用 F12 或在 macOS 运行 POST。");
    }
    public static string ActiveStamp(SataPlan p){
        p.VerifyPrepared(true);ActiveReceipt(p);
        string path=Path.Combine(p.StageRoot,Done);Util.NoLink(path);
        var vol=new DriveInfo(p.StageRoot);
        Util.Require(vol.IsReady&&vol.DriveFormat=="FAT32"&&vol.VolumeLabel==SataPlan.TargetLabel&&vol.DriveType==DriveType.Fixed&&
            File.Exists(path)&&new FileInfo(path).Length<128,"找不到已完成的专用 SATA 安装区。");
        string digest=File.ReadAllText(path,Util.Utf8).Split('\n').Skip(1).FirstOrDefault();
        Ready(p.StageRoot,digest);
        string marker=Path.Combine(p.StageRoot,"com.apple.recovery.boot","BaseSystem.dmg");
        Util.CheckDir(Path.GetDirectoryName(marker));Util.NoLink(marker);
        Util.Require(File.Exists(marker)&&new FileInfo(marker).Length==888615275L,"SATA 安装盘缺失恢复镜像。");
        return digest;
    }
    static string FileKey(string parent,string file){return file.Substring(parent.TrimEnd('\\').Length+1).Replace('\\','/');}
    static IEnumerable<string> Members(string parent,int depth=0){
        Util.Require(depth<=12,"引导目录嵌套异常。");
        Util.NoLink(parent);
        foreach(string p in Directory.GetFileSystemEntries(parent)){
            Util.NoLink(p);if(Directory.Exists(p)){foreach(string k in Members(p,depth+1))yield return k;}
            else yield return p;
        }
    }
    internal static bool Basic(string mode){return mode=="OC"||new[]{"N24T","N24F","N24S","N24M","N24C","N24K","N24V","N24I"}.Contains(mode);}
    internal static List<string> Components(string mode,bool lan,bool audio,bool radio,bool map){
        var names=new List<string>{"Lilu","VirtualSMC",Basic(mode)?"WhateverGreen":DriverRules.GpuFor(mode)};
        if(mode=="N24S"||mode=="N24M")return names;
        if(UsesMap(mode))names.Add("RestrictEvents");
        if(lan)names.Add(DriverRules.LanFor(mode));
        if(audio)names.Add(DriverRules.AudioFor(mode));
        if(mode=="N24P")names.AddRange(new[]{"AMDZenPM","AMDZenSMC"});
        if(map&&UsesMap(mode))names.Add("B550Ports");
        if(radio&&new[]{"N24R","N24T","N24W","N24F","N24K","N24H","N24J","N24U","N24Z"}.Contains(mode))
            names.AddRange(new[]{DriverRules.BtFor(mode),"BlueToolFixup","RealtekBTPatcher"});
        if(mode=="N24W"||mode=="N24F"||mode=="N24N"||mode=="N24Y")names.Add("AirportRTW");
        if(DriverRules.IsAir(mode))names.Add(DriverRules.Air);
        if(mode=="N24Z")names.Add(DriverRules.Meter);
        return names;
    }
    static bool UsesMap(string mode){
        return mode!="OC"&&mode!="N24S"&&mode!="N24M"&&mode!="N24C"&&mode!="N24V";
    }
    internal static void ValidatePins(Dictionary<string,string> files,string selectorHash,byte[] pins, string mapped=null,Hardware hw=null){
        var known=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(string line in Util.Utf8.GetString(pins).Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries)){
            var x=line.Split('\t');
            if(x.Length==4&&x[0]=="F")known.Add(x[1],x[2]);
        }
        DriverRules.AddAirPins(known);DriverRules.AddBtPins(known);DriverRules.AddCardPins(known);DriverRules.AddEtherPins(known);DriverRules.AddBoardPins(known);
        Util.Require(known.Count>30,"内置组件约束缺失。");
        var fixedFiles=new Dictionary<string,string>(StringComparer.Ordinal){
            {"EFI/BOOT/BOOTX64.EFI",selectorHash},
            {"EFI/BOOT/.contentVisibility",Util.Sha(Util.Utf8.GetBytes("Disabled"))},
            {"EFI/BOOT/DEFAULT.B",Util.Sha(Util.Utf8.GetBytes("N24-B\r\n"))}
        };
        foreach(var pair in fixedFiles)
            Util.Require(files.ContainsKey(pair.Key)&&files[pair.Key]==pair.Value,"缺少匹配的启动菜单或引导默认项。");
        var modes=new HashSet<string>(StringComparer.Ordinal);
        foreach(var pair in files){
            if(fixedFiles.ContainsKey(pair.Key))continue;
            var match=Regex.Match(pair.Key,@"\AEFI/(OC|N24[BRWTFSMCLKHVGEDPNJYIOQUXZ])/(.+)\z");
            Util.Require(match.Success,"清单中有未授权的引导目录。");
            string mode=match.Groups[1].Value,child=match.Groups[2].Value;
            modes.Add(mode);
            if(child==PortMap.Item){
                Util.Require(mapped!=null&&UsesMap(mode)&&pair.Value==mapped,"USB 映射未通过本机数据验证，或污染了 A 回退入口。");
                continue;
            }
            if(child=="config.plist")continue; // generated locally and bound to this receipt
            string hash,k=child.StartsWith("Kexts/",StringComparison.Ordinal)?child:"EFI/OC/"+child;
            Util.Require(known.TryGetValue(k,out hash)&&DriverRules.Expected(k,hash,mode,hw)==pair.Value,"EFI 中的上游组件不属于固定版本。");
        }
        Util.Require(modes.Contains("OC")&&modes.Contains("N24B")&&modes.Contains("N24R")==modes.Contains("N24T")&&modes.Contains("N24W")==modes.Contains("N24F"),"缺少对应的回退入口。");
        bool radio=modes.Contains("N24R"),audio=modes.Contains("N24C");
        Util.Require(modes.Contains("N24M")&&modes.Contains("N24S")&&modes.Contains("N24L")==audio&&
            modes.Contains("N24K")==radio&&modes.Contains("N24H")==radio,"缺少备用硬件配置或配对入口。");
        Util.Require(new[]{"N24V","N24G","N24E","N24P","N24X"}.All(modes.Contains)&&modes.Contains("N24D")==audio&&
            modes.Contains("N24J")==radio&&modes.Contains("N24Y")==modes.Contains("N24W")&&modes.Contains("N24N")==(radio&&modes.Contains("N24W")),"专用驱动入口不完整。");
        Util.Require(new[]{"N24I","N24O","N24Q","N24Z"}.All(s=>modes.Contains(s)==modes.Contains("N24W"))&&
            modes.Contains("N24U")== (radio&&modes.Contains("N24W")),"N24Air 与本次无线组合不一致。");
        Util.Require(hw!=null||(!radio&&!modes.Contains("N24W")),"未提供本机无线模块核验记录。");
        bool wired=files.ContainsKey("EFI/OC/Kexts/LucyRTL8125Ethernet.kext/Contents/MacOS/LucyRTL8125Ethernet");
        foreach(string mode in modes){
            string prefix="EFI/"+mode+"/";
            Util.Require(files.ContainsKey(prefix+PortMap.Item)==(mapped!=null&&UsesMap(mode)),"各入口的 USB 映射不一致。");
            string gpu=Basic(mode)?"WhateverGreen":DriverRules.GpuFor(mode);
            var modules=Components(mode,wired,audio,radio,mapped!=null);
            var list=known.Keys.Where(path=>path.StartsWith("Kexts/",StringComparison.Ordinal)&&
                modules.Any(ext=>path.StartsWith("Kexts/"+ext+".kext/",StringComparison.Ordinal))).ToList();
            if(modules.Contains("B550Ports"))list.Add(PortMap.Item);
            Util.Require(list.All(path=>files.ContainsKey(prefix+path))&&
                files.Keys.Count(path=>path.StartsWith(prefix+"Kexts/",StringComparison.Ordinal))==list.Count,
                "驱动文件与对应的显卡、声卡或无线配置不符。");
            foreach(string key in new[]{"OpenCore.efi","config.plist","ACPI/SSDT-CPUR.aml","ACPI/SSDT-EC-USBX-DESKTOP.aml",
                "Drivers/OpenRuntime.efi","Drivers/OpenHfsPlus.efi","Kexts/Lilu.kext/Contents/MacOS/Lilu","Kexts/VirtualSMC.kext/Contents/MacOS/VirtualSMC","Kexts/"+gpu+".kext/Contents/MacOS/"+gpu})
                Util.Require(files.ContainsKey(prefix+key),"启动配置不完整。");
        }
    }
    public static void Review(string root,string expected,string selectorHash,byte[] pins,DriverPlan plan){
        Util.Require(plan!=null&&plan.Hw!=null,"尚未核对本次硬件选项。");
        string index=Path.Combine(root,Sums);
        Util.NoLink(index);Util.Require(Regex.IsMatch(expected??"",@"\A[0-9a-f]{64}\z")&&File.Exists(index)&&new FileInfo(index).Length<256*1024,"引导索引不存在。");
        var data=File.ReadAllBytes(index);Util.Require(Util.Sha(data)==expected,"引导索引发生变化。");
        var allowed=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var row in Util.Utf8.GetString(data).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
            Util.Require(Regex.IsMatch(row,@"\A[0-9a-f]{64}  EFI/[A-Za-z0-9_./+\-]+\z")&&!row.Contains(".."),"引导清单路径有误。");
            allowed.Add(row.Substring(66),row.Substring(0,64));
        }
        Util.Require(allowed.Count>20&&allowed.Count<768&&allowed.ContainsKey("EFI/BOOT/BOOTX64.EFI")&&allowed["EFI/BOOT/BOOTX64.EFI"]==selectorHash&&allowed.ContainsKey("EFI/OC/OpenCore.efi")&&allowed.ContainsKey("EFI/N24B/OpenCore.efi"),"引导程序不属于本版本。");
        string mapped=null;
        // Only build paths using a fixed directory list, never untrusted index text.
        foreach(string dir in DriverRules.Modes.Where(UsesMap)){
            string key="EFI/"+dir+"/"+PortMap.Item;
            if(!allowed.ContainsKey(key))continue;
            Util.CheckDir(root);
            string path=root;
            foreach(string part in key.Split('/')){path=Path.Combine(path,part);Util.NoLink(path);}
            Util.Require(File.Exists(path)&&new FileInfo(path).Length<=65536,"USB 端口表缺失或过大。");
            using(var f=Util.Read(path)){
                Util.Require(f.Length<=65536,"USB 端口表已变化。");
                byte[] raw=Util.Bytes(f,(int)f.Length);PortMap.Check(raw);string digest=Util.Sha(raw);
                Util.Require(allowed[key]==digest&&(mapped==null||mapped==digest),"不同入口的端口表或摘要不一致。");mapped=digest;
            }
        }
        ValidatePins(allowed,selectorHash,pins,mapped,plan.Hw);
        var gate=new ProfileGate(plan.LanPath);
        bool audio=allowed.ContainsKey("EFI/N24C/config.plist"),radio=allowed.ContainsKey("EFI/N24R/config.plist");
        bool lan=allowed.ContainsKey("EFI/OC/Kexts/LucyRTL8125Ethernet.kext/Contents/MacOS/LucyRTL8125Ethernet");
        plan.Check(lan,audio,radio,allowed.ContainsKey("EFI/N24W/config.plist"),mapped);
        foreach(string mode in DriverRules.Modes){
            string key="EFI/"+mode+"/config.plist";
            if(!allowed.ContainsKey(key))continue;
            Util.CheckDir(root);string local=root;
            foreach(string part in key.Split('/')){local=Path.Combine(local,part);Util.NoLink(local);}
            using(var r=Util.Read(local)){
                Util.Require(r.Length<=512*1024,"本机配置文件过大。");var bytes=Util.Bytes(r,(int)r.Length);
                Util.Require(Util.Sha(bytes)==allowed[key],"本机配置摘要错误。");
                gate.Inspect(mode,bytes,Components(mode,lan,audio,radio,mapped!=null));
            }
        }
        gate.Finish(plan);
        var files=Members(Path.Combine(root,"EFI")).Take(768).ToArray();
        Util.Require(files.Length==allowed.Count,"引导文件数量有变化。");
        foreach(string path in files){
            string key=FileKey(root,path);string digest;
            Util.Require(allowed.TryGetValue(key,out digest)&&new FileInfo(path).Length<32L*1048576&&Util.ShaFile(path)==digest,"引导内容有变化，已停止。");
        }
    }
 }
}
