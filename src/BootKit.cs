using System;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Linq;
using System.Xml;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace TwinBoot {
 internal sealed class Assets {
    readonly Dictionary<string,byte[]> files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    public bool Has(string name){return files.ContainsKey(name);}
    public void Include(string name,byte[] b){
        Util.Require(!name.Contains("..")&&!name.StartsWith("/")&&!name.Contains(":")&&!name.Contains("\\")&&!Has(name),"非预期的组件路径。");
        files.Add(name,b);
    }
    public byte[] Get(string name){Util.Require(files.ContainsKey(name),"组件不全："+name);return files[name];}
    public string Text(string name){return Util.Utf8.GetString(Get(name)).TrimStart('\uFEFF');}
    public IEnumerable<string> Keys {get{return files.Keys;}}
    public Assets(){
        var raw=Util.Resource("Components");
        Util.Require(Util.Sha(raw)==BuildInfo.Sha,"内置组件包损坏，请核对 EXE 的 SHA-256。");
        using(var zip=new ZipArchive(new MemoryStream(raw),ZipArchiveMode.Read)){
            foreach(var entry in zip.Entries){
                string k=entry.FullName.Replace('\\','/');
                if(k.EndsWith("/"))continue;
                Util.Require(!k.StartsWith("/")&&!k.Contains("..")&&!k.Contains(":")&&entry.Length<33554432,"组件路径异常。");
                using(var s=entry.Open())files.Add(k,Util.Bytes(s,checked((int)entry.Length)));
            }
        }
    }
 }
 internal static class Pl {
    public static XElement Parse(byte[] b){
        using(var mem=new MemoryStream(b))using(var reader=XmlReader.Create(mem,new XmlReaderSettings{DtdProcessing=DtdProcessing.Ignore,XmlResolver=null,MaxCharactersInDocument=2400000})){
            var p=XDocument.Load(reader).Root;
            Util.Require(p!=null && p.Name=="plist" && p.Elements().Count()==1 && p.Element("dict")!=null,"plist 结构有误。");
            return p.Element("dict");
        }
    }
    public static byte[] Export(XElement d) {
        var doc=new XDocument(new XDeclaration("1.0","UTF-8",null),new XDocumentType("plist","-//Apple//DTD PLIST 1.0//EN","http://www.apple.com/DTDs/PropertyList-1.0.dtd",null),new XElement("plist",new XAttribute("version","1.0"),d));
        using(var ms=new MemoryStream()){
            using(var w=XmlWriter.Create(ms,new XmlWriterSettings{Indent=true,IndentChars="\t",NewLineChars="\n",Encoding=Util.Utf8}))doc.Save(w);
            return ms.ToArray();
        }
    }
    public static XElement Val(object o) {
        if(o is XElement)return (XElement)o;
        if(o is byte[])return new XElement("data",Convert.ToBase64String((byte[])o));
        if(o is bool)return new XElement((bool)o?"true":"false");
        if(o is int||o is long)return new XElement("integer",o);
        return new XElement("string",o.ToString());
    }
    public static XElement Dict(params object[] p) {
        var d=new XElement("dict");for(int i=0;i<p.Length;i+=2)d.Add(new XElement("key",p[i]),Val(p[i+1]));return d;
    }
    public static XElement List(params object[] items){return new XElement("array",items.Select(Val));}
    public static XElement At(this XElement d,string path) {
        foreach(string k in path.Split('/')){
            var keys=d.Elements("key").Where(x=>x.Value==k).ToList();
            Util.Require(keys.Count==1,"配置键缺失或重复："+k);
            d=keys[0].ElementsAfterSelf().FirstOrDefault();Util.Require(d!=null&&d.Name!="key","配置值缺失："+k);
        }
        return d;
    }
    public static void Set(this XElement d,string path,object value){d.At(path).ReplaceWith(Val(value));}
    public static void SetMany(this XElement d,string path,params object[] args){
        var p=d.At(path); for(int i=0;i<args.Length;i+=2)p.Set((string)args[i],args[i+1]);
    }
    public static byte[] Data(this XElement d,string path){return Convert.FromBase64String(d.At(path).Value);}
    public static bool On(this XElement d,string path){return d.At(path).Name=="true";}
 }
 internal sealed class Options {
    public bool Direct,Experimental,UseNetwork=true,UseSound=true,Rebar,VirtualMap,Map,DebugGpu;
    public bool WantBluetooth=true,WantWifi=true;
    public bool Wireless {get{return WantWifi&&(Hw==null||(Hw.Exact&&Hw.Wifi));}}
    public bool Radio {get{return WantBluetooth&&(Hw==null||(Hw.Exact&&Hw.Wifi&&Hw.Bt&&(!Map||Hw.Ports.Any(x=>x.Selected&&x.Kind==255&&Hardware.IsRadio(x.Device)))));}}
    public int Layout=1;
    public Hardware Hw;
    public string Destination,RecoveryFolder,PackagePath;
    public int Mode; // 0 EFI, 1 Apple recovery, 2 full
    public bool Download,Image=true;
    public string Profile {get{return Experimental?"B-Navi24":"A-Basic";}}
    public void Check() {
        Util.Require(new[]{1,2,3,5,7,11}.Contains(Layout),"请选择适用于 ALC1220 的布局。");
        Util.Require(Mode>=0 && Mode<=2,"系统来源无效。");
        if(Hw!=null){
            Hw.Validate();
            Util.Require(Hw.CpuOK && Hw.BoardOK && Hw.GpuOK,"与目标硬件不符。请检查 5600XT、B550M WiFi 7、唯一 6500 XT。跨机制备可改选固定参考配置。");
            Util.Require(!UseNetwork || Hw.Lan,"实测报告没有识别到 10EC:8125，拒绝套用网卡驱动。");
            Util.Require(!UseSound || Hw.Audio,"未识别 ALC1220 系列，拒绝套用声卡布局。");
        }
        if(Map){
            Util.Require(Hw!=null && Hw.Ports.Any(p=>p.Selected),"没有选中的 USB 实测记录。");
            Util.Require(Hw.Ports.Where(p=>p.Selected).GroupBy(p=>p.Controller).All(g=>g.Count()<=15&&Hw.Controllers.Count(c=>c==g.Key)==1),"单个控制器最多 15 个逻辑端口，重复控制器 ID 暂不能自动映射。");
        }
    }
 }
 internal sealed class BootKit {
    public const string Basic="A-Basic",Test="B-Navi24";
    public const int Scan=0x00210002; // lock device type, allow SATA + USB. FAT32 may use Microsoft Basic Data.
    public const string Model="MacPro7,1",Nv="7C436110-AB2A-4BBB-A880-FE41995C9F82";
    public static readonly string[] Aml={"SSDT-EC-USBX-DESKTOP.aml","SSDT-CPUR.aml"};
    static readonly string[] Drivers={"OpenRuntime.efi","OpenHfsPlus.efi"};
    public static readonly string[] CpuExpected={"b80600000000","ba0600000000","ba0600000090","ba06000000"};
    readonly Assets kit;
    readonly string serial,mlb,uuid,validate;
    readonly byte[] rom;
    public BootKit(Assets assets,string dir) {
        kit=assets;
        string aux=Path.Combine(dir,"Checks");
        Directory.CreateDirectory(aux);
        validate=Path.Combine(aux,"ocvalidate.exe");
        string generator=Path.Combine(aux,"macserial.exe");
        Util.Save(validate,kit.Get("ocvalidate.exe"));Util.Save(generator,kit.Get("macserial.exe"));
        using(var handle=Util.Read(generator)){
            Util.Require(Util.ShaFile(generator)==Util.Sha(kit.Get("macserial.exe")),"身份工具校验失败。");
            string result=Util.Exec(generator,"-g -m "+Model+" -n 1",15000);
            var pair=Regex.Match(result,@"(?m)^\s*([A-Z0-9]{11,12})\s*\|\s*([A-Z0-9]{17})\s*$");
            Util.Require(pair.Success,"生成本地平台标识失败。请检查 macserial 组件。");
            serial=pair.Groups[1].Value;mlb=pair.Groups[2].Value;
        }
        uuid=Guid.NewGuid().ToString("D").ToUpperInvariant();rom=Util.RandomBytes(6);rom[0]=(byte)((rom[0]&252)|2);
    }
    public static XElement Zen(byte[] b) {
        var patches=Pl.Parse(b).At("Kernel/Patch");
        var cores=patches.Elements("dict").Where(x=>x.At("Comment").Value.Contains("Force cpuid_cores_per_package")).ToList();
        Util.Require(cores.Count==4,"AMD 核心数补丁数量异常。");
        for(int i=0;i<4;i++){
            byte[] r=cores[i].Data("Replace");
            Util.Require(cores[i].On("Enabled") && r.Length>=5 && r[1]==0,"AMD 补丁模板与版本不符。");
            r[1]=6;
            Util.Require(Util.Hex(r)==CpuExpected[i],"AMD 核心数替换值异常。");cores[i].Set("Replace",r);
        }
        return new XElement(patches);
    }
    public static XElement Usb(Hardware h){
        h.Validate();
        XElement personalities=Pl.Dict();int index=0;
        foreach(var group in h.Ports.Where(p=>p.Selected).GroupBy(p=>p.Controller).OrderBy(p=>p.Key)){
            Util.Require(group.Count()<=15 && h.Controllers.Count(x=>x==group.Key)==1,"同控制器超过 15 个逻辑端口或控制器 ID 重复。请减少端口，或暂不应用映射。");
            var ids=group.Key.Split(' ');var pair=ids[0].Split(':');
            var match=Pl.Dict("IOPCIPrimaryMatch","0x"+pair[1]+pair[0]);
            if(ids.Length>1)match.Add(new XElement("key","IOPCISecondaryMatch"),Pl.Val("0x"+ids[1]));
            var ports=Pl.Dict();
            foreach(var p in group.OrderBy(x=>x.Port)) {
                ports.Add(new XElement("key","P"+p.Port.ToString("D3")),Pl.Dict("UsbConnector",p.Kind,"port",BitConverter.GetBytes(p.Port)));
            }
            string name="B550-XHC-"+(++index);
            var per=Pl.Dict("CFBundleIdentifier","com.apple.driver.AppleUSBHostMergeProperties","IOClass","AppleUSBHostMergeProperties","IOProviderClass","AppleUSBHostController","IOParentMatch",match,"model",Model,"IOProviderMergeProperties",Pl.Dict("port-count",BitConverter.GetBytes(group.Max(p=>p.Port)),"ports",ports));
            personalities.Add(new XElement("key",name),per);
        }
        Util.Require(index>0,"未选择 USB 端口。");
        return Pl.Dict("CFBundleDevelopmentRegion","en","CFBundleIdentifier","org.navi24lab.B550Ports","CFBundleName","B550Ports","CFBundleInfoDictionaryVersion","6.0",
            "CFBundlePackageType","KEXT","CFBundleVersion","1.0.0","CFBundleShortVersionString","1.0.0","IOKitPersonalities",personalities,"OSBundleRequired","Root");
    }
    static XElement Kext(string name,bool executable){
        return Pl.Dict("Arch","x86_64","BundlePath",name+".kext","Comment",name,"Enabled",true,"ExecutablePath",executable?"Contents/MacOS/"+name:"",
            "MaxKernel","24.99.99","MinKernel","24.0.0","PlistPath","Contents/Info.plist");
    }
    XElement Config(Options o,bool trial,List<string> extensions){
        var c=Pl.Parse(kit.Get("Sample.plist"));
        foreach(var k in c.Elements("key").Where(k=>k.Value.StartsWith("#")).ToList()){k.ElementsAfterSelf().First().Remove();k.Remove();}
        foreach(string path in new[]{"ACPI/Add","ACPI/Delete","ACPI/Patch","Booter/MmioWhitelist","Booter/Patch","Kernel/Add","Kernel/Block","Kernel/Force","Misc/Entries","Misc/Tools","UEFI/Drivers","UEFI/ReservedMemory"})c.Set(path,Pl.List());
        foreach(string a in Aml)c.At("ACPI/Add").Add(Pl.Dict("Comment","B550 desktop","Enabled",true,"Path",a));
        c.SetMany("Booter/Quirks","EnableWriteUnprotector",false,"RebuildAppleMemoryMap",true,"SyncRuntimePermissions",true,"SetupVirtualMap",o.VirtualMap,"ResizeAppleGpuBars",o.Rebar?0:-1);
        c.Set("DeviceProperties/Add",Pl.Dict());
        c.Set("Kernel/Emulate/DummyPowerManagement",true);
        c.Set("Kernel/Patch",Zen(kit.Get("AMD.plist")));
        c.SetMany("Kernel/Quirks","ProvideCurrentCpuInfo",true,"PanicNoKextDump",true,"PowerTimeoutKernelPanic",true,"XhciPortLimit",false);
        c.At("Kernel/Block").Add(Pl.Dict("Arch","x86_64","Comment","Avoid Intel MCE reporter on AMD","Enabled",true,"Identifier","com.apple.driver.AppleIntelMCEReporter","MaxKernel","24.99.99","MinKernel","24.0.0","Strategy","Disable"));
        c.SetMany("Misc/Boot","LauncherOption","Disabled","HideAuxiliary",o.Direct,"ShowPicker",true,"Timeout",o.Direct?6:8,"PickerMode","Builtin","PollAppleHotKeys",true);
        c.SetMany("Misc/Debug","AppleDebug",false,"ApplePanic",false,"DisableWatchDog",true,"Target",3,"SysReport",false);
        c.SetMany("Misc/Security","AllowSetDefault",false,"ScanPolicy",Scan,"Vault","Optional","DmgLoading","Signed","SecureBootModel","Default","ExposeSensitiveData",2);
        // These profiles never boot macOS from an NVMe drive. Do not remove any files.
        c.At("Kernel/Block").Add(Pl.Dict("Arch","x86_64","Comment","SATA only - disable native NVMe attachment in macOS","Enabled",true,"Identifier","com.apple.iokit.IONVMeFamily","MaxKernel","24.99.99","MinKernel","24.0.0","Strategy","Disable"));
        string args="-v keepsyms=1 debug=0x100"+(o.UseSound?" alcid="+o.Layout:"")+(trial?(o.DebugGpu?" -radeondbg":""):" -radvesa");
        var boot=c.At("NVRAM/Add/"+Nv);
        foreach(var k in boot.Elements("key").Where(k=>k.Value.StartsWith("#")).ToList()){k.ElementsAfterSelf().First().Remove();k.Remove();}
        boot.Set("boot-args",args);boot.Set("prev-lang:kbd",Encoding.ASCII.GetBytes("zh-Hans:252"));
        boot.Set("csr-active-config",new byte[4]);
        c.Set("NVRAM/WriteFlash",false);
        c.Set("NVRAM/Delete",Pl.Dict(Nv,Pl.List("boot-args")));
        if(extensions.Contains("RealtekBluetoothFirmware")){
            // Volatile defaults. Preserve pre-existing settings instead of deleting controller state.
            boot.Add(new XElement("key","bluetoothExternalDongleFailed"),Pl.Val(new byte[1]));
            boot.Add(new XElement("key","bluetoothInternalControllerInfo"),Pl.Val(new byte[14]));
        }
        c.SetMany("PlatformInfo/Generic","SystemProductName",Model,"SystemSerialNumber",serial,"SystemUUID",uuid,"MLB",mlb,"ROM",rom,"SystemMemoryStatus","Upgradable");
        c.Set("UEFI/Quirks/RequestBootVarRouting",true);
        foreach(var name in Drivers)c.At("UEFI/Drivers").Add(Pl.Dict("Arguments","","Comment","","Enabled",true,"HideVerbose",false,"LoadEarly",false,"Path",name));
        foreach(var ext in extensions)c.At("Kernel/Add").Add(Kext(ext,ext!="B550Ports"));
        return c;
    }
    public string Create(string folder, Options options, bool trial, bool radio=false, bool wireless=false){
        options.Check();
        var extensions=new List<string>{"Lilu","VirtualSMC",trial?"HackbookRadeon":"WhateverGreen"};
        if(options.UseNetwork)extensions.Add("LucyRTL8125Ethernet");
        if(options.UseSound)extensions.Add("AppleALC");
        if(options.Map)extensions.Add("B550Ports");
        if(radio){
            Util.Require(options.Radio,"无线扩展入口需要已匹配的模块和端口。");
            extensions.AddRange(new[]{"RealtekBluetoothFirmware","BlueToolFixup","RealtekBTPatcher"});
        }
        if(wireless){
            Util.Require(options.Wireless,"无线入口只适用于目标 RTL8922AE 模块。");
            extensions.Add("AirportRTW");
        }
        foreach(string f in kit.Keys.Where(k=>k.StartsWith("EFI/"))) Util.Save(Path.Combine(folder,f),kit.Get(f));
        string path=Path.Combine(folder,"EFI","OC");
        foreach(string ext in extensions){
            if(ext=="B550Ports"){ Util.Save(Path.Combine(path,"Kexts/B550Ports.kext/Contents/Info.plist"),Pl.Export(Usb(options.Hw)));continue;}
            foreach(string f in kit.Keys.Where(k=>k.StartsWith("Kexts/"+ext+".kext/"))) Util.Save(Path.Combine(path,f),kit.Get(f));
        }
        string cfg=Path.Combine(path,"config.plist");
        Util.Save(cfg,Pl.Export(Config(options,trial,extensions)));
        Audit(folder,trial,kit);
        string proof;
        using(var lockFile=Util.Read(validate)){
            Util.Require(Util.ShaFile(validate)==Util.Sha(kit.Get("ocvalidate.exe")),"ocvalidate 完整性检查失败。");
            proof=Util.Exec(validate,Util.Q(cfg),25000);
        }
        Util.Require(proof.Contains("1.0.8") && proof.IndexOf("No issues found",StringComparison.OrdinalIgnoreCase)>=0,"ocvalidate 未确认通过。");
        string result=String.Join("\r\n",new[]{"OpenCore 1.0.8 · "+(wireless?(trial?"W-Wireless":"F-BasicWiFi"):radio?(trial?"R-Realtek":"T-BasicBT"):trial?Test:Basic),"ocvalidate 1.0.8 · No issues found.","配置结构、路径、加载顺序、AMD 六核补丁和组件摘要均通过。","启用项 · "+String.Join("  /  ",extensions),"SATA + USB · 禁止自动登记启动项。Windows 由固件启动。","硬件状态 · 待实机验证。"});
        Util.Text(Path.Combine(folder,"检查.txt"),result);
        // Manifest uses relative ASCII paths, suitable for shasum -c on macOS.
        var files=Directory.GetFiles(Path.Combine(folder,"EFI"),"*",SearchOption.AllDirectories).OrderBy(x=>x,StringComparer.Ordinal);
        Util.Text(Path.Combine(folder,"EFI.SHA256"),String.Join("\n",files.Select(f=>Util.ShaFile(f)+"  "+f.Substring(folder.Length+1).Replace('\\','/')))+"\n");
        return result;
    }
    public static void Audit(string root,bool trial,Assets kit){
        string path=Path.Combine(root,"EFI","OC");
        var cfg=Pl.Parse(File.ReadAllBytes(Path.Combine(path,"config.plist")));
        var core=cfg.At("Kernel/Patch").Elements().Where(d=>d.At("Comment").Value.Contains("Force cpuid_cores_per_package"));
        Util.Require(core.Where(c=>c.On("Enabled")).Select(c=>Util.Hex(c.Data("Replace"))).SequenceEqual(CpuExpected),"六核补丁验证失败。");
        Util.Require(XNode.DeepEquals(cfg.At("Kernel/Patch"),Zen(kit.Get("AMD.plist"))),"AMD 补丁清单不一致。");
        Util.Require(cfg.On("Kernel/Quirks/ProvideCurrentCpuInfo") && cfg.On("Kernel/Emulate/DummyPowerManagement") && !cfg.On("Kernel/Quirks/XhciPortLimit") && cfg.At("PlatformInfo/Generic/SystemProductName").Value==Model,"关键引导设置异常。");
        Util.Require(cfg.At("Misc/Security/ScanPolicy").Value==Scan.ToString() && cfg.At("Misc/Boot/LauncherOption").Value=="Disabled" && !cfg.On("Misc/Security/AllowSetDefault") && !cfg.On("NVRAM/WriteFlash"),"双盘保护设置不完整。");
        Util.Require(!cfg.At("DeviceProperties/Add").Elements().Any() && cfg.At("Misc/Security/DmgLoading").Value=="Signed" && cfg.Data("NVRAM/Add/"+Nv+"/csr-active-config").SequenceEqual(new byte[4]),"属性或验证配置异常。");
        string args=cfg.At("NVRAM/Add/"+Nv+"/boot-args").Value;
        Util.Require(cfg.At("Kernel/Block").Elements().Any(v=>v.On("Enabled")&&v.At("Identifier").Value=="com.apple.iokit.IONVMeFamily"&&v.At("Strategy").Value=="Disable"&&v.At("MinKernel").Value=="24.0.0"&&v.At("MaxKernel").Value=="24.99.99"),"缺少双盘 SATA 模式的 NVMe 驱动停用规则。");
        Util.Require(args.Contains("-radvesa")!=trial && !Regex.IsMatch(args,@"radeontrial|radeonoff|radeonbeta|wegnoegpu|agdpmod"),"显卡实验与回退配置混用。");
        var list=cfg.At("Kernel/Add").Elements().Where(x=>x.On("Enabled")).ToList();
        var names=list.Select(x=>x.At("BundlePath").Value).ToArray();
        Util.Require(names.Length>=3 && names[0]=="Lilu.kext" && names[1]=="VirtualSMC.kext" && names[2]==(trial?"HackbookRadeon.kext":"WhateverGreen.kext") && !names.Contains(trial?"WhateverGreen.kext":"HackbookRadeon.kext") && names.Distinct().Count()==names.Length,"显卡驱动冲突或顺序错误。");
        Util.Require(cfg.At("Kernel/Block").Elements().Any(v=>v.On("Enabled")&&v.At("Identifier").Value=="com.apple.driver.AppleIntelMCEReporter"),"AMD 的 MCE Reporter 设置错误。");
        string[] radioNames={"RealtekBluetoothFirmware.kext","BlueToolFixup.kext","RealtekBTPatcher.kext"};
        bool hasBt=names.Any(t=>radioNames.Contains(t));
        Util.Require(!names.Contains("RealtekBluetoothInjector.kext")&&(!hasBt||(names.Where(t=>radioNames.Contains(t)).SequenceEqual(radioNames)&&cfg.Data("NVRAM/Add/"+Nv+"/bluetoothInternalControllerInfo").Length==14&&cfg.Data("NVRAM/Add/"+Nv+"/bluetoothExternalDongleFailed").Length==1)),"板载蓝牙依赖或加载顺序不正确。");
        var seen=new HashSet<string>();
        foreach(var f in list){
            string bn=f.At("BundlePath").Value;
            Util.Require(Regex.IsMatch(bn,@"^[a-zA-Z0-9]+\.kext$"),"驱动路径异常。");
            string kext=Path.Combine(path,"Kexts",bn),info=f.At("PlistPath").Value,exe=f.At("ExecutablePath").Value;
            Util.Require(info=="Contents/Info.plist" && File.Exists(Path.Combine(kext,info)),"驱动描述文件缺失。");
            XElement item=Pl.Parse(File.ReadAllBytes(Path.Combine(kext,info)));
            if(exe!="") {
                Util.Require(exe=="Contents/MacOS/"+item.At("CFBundleExecutable").Value && File.Exists(Path.Combine(kext,exe)),"驱动主文件或名称不符。");
                foreach(string dep in item.At("OSBundleLibraries").Elements("key").Select(x=>x.Value))
                    Util.Require(dep.StartsWith("com.apple.") || seen.Contains(dep),"缺少依赖 "+dep);
            } else Util.Require(bn=="B550Ports.kext","驱动主文件为空。");
            Util.Require(seen.Add(item.At("CFBundleIdentifier").Value),"重复驱动标识。");
            if(bn=="AirportRTW.kext"){
                string ids=item.At("IOKitPersonalities/AirportRTW/IOPCIMatch").Value.ToLowerInvariant();
                Util.Require(ids.Contains("0x892210ec")&&ids.Contains("0x892b10ec")&&item.At("CFBundleVersion").Value=="2.3.3"&&cfg.At("Misc/Security/SecureBootModel").Value=="Default","无线驱动、内核或策略异常。");
            }
            if(bn=="RealtekBluetoothFirmware.kext"){
                var usb=item.At("IOKitPersonalities/RealtekBluetoothFirmware_0bda_8922");
                Util.Require(usb.At("idVendor").Value==0x0bda.ToString()&&usb.At("idProduct").Value==0x8922.ToString(),"缺少板载蓝牙匹配。");
            }
            if(bn=="HackbookRadeon.kext"){
                Util.Require(item.At("CFBundleVersion").Value=="0.2.2" && f.At("MinKernel").Value=="24.0.0" && f.At("MaxKernel").Value=="24.99.99","实验驱动版本或内核范围错误。");
                foreach(string p in new[]{"Controller24","Accelerator24","Library","Wrangler"})Util.Require(item.At("IOKitPersonalities/"+p+"/IOPCIMatch").Value.ToUpperInvariant().Contains("0X743F1002"),"缺少 Navi 24 匹配路径。");
            }
        }
        Util.Require(cfg.At("ACPI/Add").Elements().Where(e=>e.On("Enabled")).Select(e=>e.At("Path").Value).SequenceEqual(Aml) &&
          cfg.At("UEFI/Drivers").Elements().Where(e=>e.On("Enabled")).Select(e=>e.At("Path").Value).SequenceEqual(Drivers),"ACPI 或 UEFI 驱动条目异常。");
        foreach(string name in kit.Keys.Where(k=>k.StartsWith("EFI/") || names.Any(v=>k.StartsWith("Kexts/"+v+"/")))){
            string file=Path.Combine(name.StartsWith("EFI/")?root:path,name);
            Util.Require(File.Exists(file) && Util.ShaFile(file)==Util.Sha(kit.Get(name)),"引导组件缺失或内容变化。");
        }
    }
 }
}
