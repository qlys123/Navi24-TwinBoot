using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace TwinBoot {
 internal static class SataReview {
    public const string Sums="EFI.SHA256",Done="N24READY.TXT";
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
    static IEnumerable<string> Members(string parent){
        Util.NoLink(parent);
        foreach(string p in Directory.GetFileSystemEntries(parent)){
            Util.NoLink(p);if(Directory.Exists(p)){foreach(string k in Members(p))yield return k;}
            else yield return p;
        }
    }
    internal static void ValidatePins(Dictionary<string,string> files,string selectorHash,byte[] pins){
        var known=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(string line in Util.Utf8.GetString(pins).Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries)){
            var x=line.Split('\t');
            if(x.Length==4&&x[0]=="F")known.Add(x[1],x[2]);
        }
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
            var match=Regex.Match(pair.Key,@"\AEFI/(OC|N24[BRWTF])/(.+)\z");
            Util.Require(match.Success,"清单中有未授权的引导目录。");
            string mode=match.Groups[1].Value,child=match.Groups[2].Value;
            modes.Add(mode);
            if(child=="config.plist")continue; // generated locally and bound to this receipt
            string hash,k=child.StartsWith("Kexts/",StringComparison.Ordinal)?child:"EFI/OC/"+child;
            Util.Require(known.TryGetValue(k,out hash)&&hash==pair.Value,"EFI 中的上游组件不属于固定版本。");
        }
        Util.Require(modes.Contains("OC")&&modes.Contains("N24B")&&modes.Contains("N24R")==modes.Contains("N24T")&&modes.Contains("N24W")==modes.Contains("N24F"),"缺少对应的回退入口。");
        foreach(string mode in modes){
            string prefix="EFI/"+mode+"/";
            string gpu=mode=="OC"||mode=="N24T"||mode=="N24F"?"WhateverGreen":"HackbookRadeon";
            foreach(string key in new[]{"OpenCore.efi","config.plist","ACPI/SSDT-CPUR.aml","ACPI/SSDT-EC-USBX-DESKTOP.aml",
                "Drivers/OpenRuntime.efi","Drivers/OpenHfsPlus.efi","Kexts/Lilu.kext/Contents/MacOS/Lilu","Kexts/VirtualSMC.kext/Contents/MacOS/VirtualSMC","Kexts/"+gpu+".kext/Contents/MacOS/"+gpu})
                Util.Require(files.ContainsKey(prefix+key),"启动配置不完整。");
        }
    }
    public static void Review(string root,string expected,string selectorHash,byte[] pins){
        string index=Path.Combine(root,Sums);
        Util.NoLink(index);Util.Require(Regex.IsMatch(expected??"",@"\A[0-9a-f]{64}\z")&&File.Exists(index)&&new FileInfo(index).Length<256*1024,"引导索引不存在。");
        var data=File.ReadAllBytes(index);Util.Require(Util.Sha(data)==expected,"引导索引发生变化。");
        var allowed=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var row in Util.Utf8.GetString(data).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
            Util.Require(Regex.IsMatch(row,@"\A[0-9a-f]{64}  EFI/[A-Za-z0-9_./+\-]+\z")&&!row.Contains(".."),"引导清单路径有误。");
            allowed.Add(row.Substring(66),row.Substring(0,64));
        }
        Util.Require(allowed.Count>20&&allowed.Count<512&&allowed.ContainsKey("EFI/BOOT/BOOTX64.EFI")&&allowed["EFI/BOOT/BOOTX64.EFI"]==selectorHash&&allowed.ContainsKey("EFI/OC/OpenCore.efi")&&allowed.ContainsKey("EFI/N24B/OpenCore.efi"),"引导程序不属于本版本。");
        ValidatePins(allowed,selectorHash,pins);
        var files=Members(Path.Combine(root,"EFI")).ToArray();
        Util.Require(files.Length==allowed.Count,"引导文件数量有变化。");
        foreach(string path in files){
            string key=FileKey(root,path);string digest;
            Util.Require(allowed.TryGetValue(key,out digest)&&new FileInfo(path).Length<32L*1048576&&Util.ShaFile(path)==digest,"引导内容有变化，已停止。");
        }
    }
 }
}
