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
 internal sealed class Options {
    public bool Direct,Experimental,UseNetwork=true,UseSound=true,Rebar,VirtualMap,Map,DebugGpu;
    public bool WantBluetooth=true,WantWifi=true;
    public bool HidTrial;
    // Derive from the same hardware and platform. Do not mutate the primary options.
    internal Options Minimal(bool invert){
        var x=(Options)MemberwiseClone();
        x.UseNetwork=x.UseSound=x.WantBluetooth=x.WantWifi=x.Map=x.DebugGpu=x.HidTrial=false;
        x.LanPath="";x.Layout=0;x.VirtualMap=VirtualMap!=invert;x.Check();return x;
    }
    internal Options AlternateAudio(){
        Util.Require(UseSound,"未启用板载声卡。");
        var x=(Options)MemberwiseClone();
        x.Layout=BoardFit.Alternate(Hw,Layout);x.Check();return x;
    }
    internal Options Hid(){
        Util.Require(Radio,"未启用匹配的蓝牙。");
        var x=(Options)MemberwiseClone();x.HidTrial=true;x.Check();return x;
    }
    public bool Wireless {get{return WantWifi&&(Hw==null||(Hw.Exact&&Hw.Wifi));}}
    public bool Radio {get{return WantBluetooth&&(Hw==null||(BoardFit.CanBt(Hw)&&(!Map||Hw.Ports.Any(x=>x.Selected&&x.Kind==255&&Hardware.IsRadio(x.Device)))));}}
    public int Layout=3;
    public string BoardChoice;
    internal DriverPlan Selection;
    internal string LanPath="";
    public Hardware Hw;
    public string Destination,RecoveryFolder,PackagePath,OfflineComponents;
    public int Mode; // 0 EFI, 1 Apple recovery, 2 full
    public bool Download,Image=true;
    public string Profile {get{return Experimental?"B-Navi24":"A-Basic";}}
    public void Check() {
        Util.Require(!UseSound||Layout!=0&&BoardFit.Layouts(Hw).Contains(Layout),"请选择适用于 ALC1220 的布局。");
        Util.Require(LanPath==""||(Direct&&UseNetwork&&Hw!=null&&LanPath==Hw.BuiltInPath),"内置网卡属性必须来自匹配的本机有线接口。");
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
#if N24_TESTS
    // Optional sharing of identical read-only fixture bytes in BoardMatrix only.
    internal Action<string,byte[]> SaveModule=Util.Save;
#else
    static void SaveModule(string p,byte[] b){ Util.Save(p,b); }
#endif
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
    public static XElement Usb(Hardware h){return PortMap.Render(h);}
    static XElement Kext(string name,bool executable){
        return Pl.Dict("Arch","x86_64","BundlePath",name+".kext","Comment",name,"Enabled",true,"ExecutablePath",executable?"Contents/MacOS/"+name:"",
            "MaxKernel","24.99.99","MinKernel","24.0.0","PlistPath","Contents/Info.plist");
    }
    XElement Config(Options o,bool trial,List<string> extensions,string mode){
        var c=Pl.Parse(kit.Get("Sample.plist"));
        foreach(var k in c.Elements("key").Where(k=>k.Value.StartsWith("#")).ToList()){k.ElementsAfterSelf().First().Remove();k.Remove();}
        foreach(string path in new[]{"ACPI/Add","ACPI/Delete","ACPI/Patch","Booter/MmioWhitelist","Booter/Patch","Kernel/Add","Kernel/Block","Kernel/Force","Misc/Entries","Misc/Tools","UEFI/Drivers","UEFI/ReservedMemory"})c.Set(path,Pl.List());
        foreach(string a in Aml)c.At("ACPI/Add").Add(Pl.Dict("Comment","B550 desktop","Enabled",true,"Path",a));
        c.SetMany("Booter/Quirks","EnableWriteUnprotector",false,"RebuildAppleMemoryMap",true,"SyncRuntimePermissions",true,"SetupVirtualMap",o.VirtualMap,"ResizeAppleGpuBars",o.Rebar?0:-1);
        c.Set("DeviceProperties/Add",ProfileGate.Properties(o.LanPath,DriverRules.Wired(extensions)&&extensions.Contains("RestrictEvents")));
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
        if(o.HidTrial)args+=" -rtbtlefix";
        if(mode=="N24D")args+=DriverRules.Delay;
        if(mode=="N24J")args+=DriverRules.BtIdle;
        if(mode=="N24Y")args+=DriverRules.WifiCompat;
        if(mode=="N24Q")args+=DriverRules.AirCompat;
        if(extensions.Contains(DriverRules.Air)&&extensions.Contains(DriverRules.BtNew))args+=DriverRules.Share;
        if(mode=="N24P")args+=DriverRules.Sensors;
        if(DriverRules.Hd(mode))c.Set("UEFI/Output/Resolution","1920x1080");
        if(extensions.Contains("RestrictEvents"))args+=" revpatch=cpuname,pci revblock=pci";
        var boot=c.At("NVRAM/Add/"+Nv);
        foreach(var k in boot.Elements("key").Where(k=>k.Value.StartsWith("#")).ToList()){k.ElementsAfterSelf().First().Remove();k.Remove();}
        boot.Set("boot-args",args);boot.Set("prev-lang:kbd",Encoding.ASCII.GetBytes("zh-Hans:252"));
        boot.Set("csr-active-config",new byte[4]);
        c.Set("NVRAM/WriteFlash",false);
        c.Set("NVRAM/Delete",Pl.Dict(Nv,Pl.List("boot-args")));
        if(extensions.Contains(DriverRules.BtFor(mode))){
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
    public string Create(string folder, Options options, bool trial, bool radio=false, bool wireless=false,string extra=""){
        options.Check();
        Util.Require(extra==""||(extra!=null&&extra.Length==1&&DriverRules.NewModes.Contains(extra)&&radio==(extra=="J"||extra=="U"||(extra=="Z"&&options.Radio))&&wireless==(extra=="N"||extra=="Y"||DriverRules.IsAir("N24"+extra))&&trial==(extra!="V"&&extra!="I")&&
            (extra!="D"||options.UseSound)&&(extra!="N"||(options.Radio&&options.Wireless))),"扩展配置与主板条件不符。");
        string mode=extra!=""?"N24"+extra:wireless?(trial?"N24W":"N24F"):radio?(trial?"N24R":"N24T"):trial?"N24B":"OC";
        Util.Require(!options.HidTrial||(extra==""&&radio&&!wireless),"蓝牙键鼠兼容参数仅允许在 K / H 中使用。");
        var extensions=new List<string>{"Lilu","VirtualSMC",trial?DriverRules.GpuFor(mode):"WhateverGreen"};
        // No optional CPU / slot UI plugin on A, which is the recovery path.
        if(trial||radio||wireless)extensions.Add("RestrictEvents");
        if(options.UseNetwork)extensions.Add(DriverRules.LanFor(mode));
        if(options.UseSound)extensions.Add(DriverRules.AudioFor(mode));
        if(mode=="N24P")extensions.AddRange(new[]{"AMDZenPM","AMDZenSMC"});
        // The base A profile always retains the firmware/system USB path.
        if(options.Map&&(trial||radio||wireless))extensions.Add("B550Ports");
        if(radio){
            Util.Require(options.Radio,"无线扩展入口需要已匹配的模块和端口。");
            extensions.AddRange(new[]{DriverRules.BtFor(mode),"BlueToolFixup","RealtekBTPatcher"});
        }
        if(wireless){
            Util.Require(options.Wireless,"无线入口只适用于目标 RTL8922AE 模块。");
            extensions.Add(DriverRules.IsAir(mode)?DriverRules.Air:DriverRules.Wlan);
        }
        if(mode=="N24Z")extensions.Add(DriverRules.Meter);
        foreach(string f in kit.Keys.Where(k=>k.StartsWith("EFI/"))) SaveModule(Path.Combine(folder,f),kit.Get(f));
        string path=Path.Combine(folder,"EFI","OC");
        foreach(string ext in extensions){
            if(ext=="B550Ports"){
                var map=Pl.Export(Usb(options.Hw));if(options.Direct)PortMap.Check(map);
                Util.Save(Path.Combine(path,PortMap.Item),map);continue;
            }
            foreach(string f in kit.Keys.Where(k=>k.StartsWith("Kexts/"+ext+".kext/"))) SaveModule(Path.Combine(path,f),DriverRules.Prepare(f,kit.Get(f),mode,options.Hw));
        }
        string cfg=Path.Combine(path,"config.plist");
        Util.Save(cfg,Pl.Export(Config(options,trial,extensions,mode)));
        Audit(folder,trial,kit,options.LanPath,options.UseNetwork&&(trial||radio||wireless),mode,options.Hw);
        string proof;
        using(var lockFile=Util.Read(validate)){
            Util.Require(Util.ShaFile(validate)==Util.Sha(kit.Get("ocvalidate.exe")),"ocvalidate 完整性检查失败。");
            proof=Util.Exec(validate,Util.Q(cfg),25000);
        }
        Util.Require(proof.Contains("1.0.8") && proof.IndexOf("No issues found",StringComparison.OrdinalIgnoreCase)>=0,"ocvalidate 未确认通过。");
        string result=String.Join("\r\n",new[]{"OpenCore 1.0.8 · "+Path.GetFileName(folder),"ocvalidate 1.0.8 · No issues found.","配置结构、路径、加载顺序、AMD 六核补丁和组件摘要均通过。","启用项 · "+String.Join("  /  ",extensions),"SATA + USB · 禁止自动登记启动项。Windows 由固件启动。","硬件状态 · 待实机验证。"});
        Util.Text(Path.Combine(folder,"检查.txt"),result);
        // Manifest uses relative ASCII paths, suitable for shasum -c on macOS.
        var files=Directory.GetFiles(Path.Combine(folder,"EFI"),"*",SearchOption.AllDirectories).OrderBy(x=>x,StringComparer.Ordinal);
        Util.Text(Path.Combine(folder,"EFI.SHA256"),String.Join("\n",files.Select(f=>Util.ShaFile(f)+"  "+f.Substring(folder.Length+1).Replace('\\','/')))+"\n");
        return result;
    }
    public static void Audit(string root,bool trial,Assets kit,string lanPath="",bool tag=false,string mode="OC",Hardware hw=null){
        string path=Path.Combine(root,"EFI","OC");
        var cfg=Pl.Parse(File.ReadAllBytes(Path.Combine(path,"config.plist")));
        var core=cfg.At("Kernel/Patch").Elements().Where(d=>d.At("Comment").Value.Contains("Force cpuid_cores_per_package"));
        Util.Require(core.Where(c=>c.On("Enabled")).Select(c=>Util.Hex(c.Data("Replace"))).SequenceEqual(CpuExpected),"六核补丁验证失败。");
        Util.Require(XNode.DeepEquals(cfg.At("Kernel/Patch"),Zen(kit.Get("AMD.plist"))),"AMD 补丁清单不一致。");
        Util.Require(cfg.On("Kernel/Quirks/ProvideCurrentCpuInfo") && cfg.On("Kernel/Emulate/DummyPowerManagement") && !cfg.On("Kernel/Quirks/XhciPortLimit") && cfg.At("PlatformInfo/Generic/SystemProductName").Value==Model,"关键引导设置异常。");
        Util.Require(cfg.At("Misc/Security/ScanPolicy").Value==Scan.ToString() && cfg.At("Misc/Boot/LauncherOption").Value=="Disabled" && !cfg.On("Misc/Security/AllowSetDefault") && !cfg.On("NVRAM/WriteFlash"),"双盘保护设置不完整。");
        Util.Require(XNode.DeepEquals(cfg.At("DeviceProperties/Add"),ProfileGate.Properties(lanPath,tag)) && cfg.At("Misc/Security/DmgLoading").Value=="Signed" && cfg.Data("NVRAM/Add/"+Nv+"/csr-active-config").SequenceEqual(new byte[4]),"属性或验证配置异常。");
        string args=cfg.At("NVRAM/Add/"+Nv+"/boot-args").Value;
        Util.Require(cfg.At("Kernel/Block").Elements().Any(v=>v.On("Enabled")&&v.At("Identifier").Value=="com.apple.iokit.IONVMeFamily"&&v.At("Strategy").Value=="Disable"&&v.At("MinKernel").Value=="24.0.0"&&v.At("MaxKernel").Value=="24.99.99"),"缺少双盘 SATA 模式的 NVMe 驱动停用规则。");
        Util.Require(args.Contains("-radvesa")!=trial && !Regex.IsMatch(args,@"radeontrial|radeonoff|radeonbeta|wegnoegpu|agdpmod"),"显卡实验与回退配置混用。");
        var list=cfg.At("Kernel/Add").Elements().Where(x=>x.On("Enabled")).ToList();
        var names=list.Select(x=>x.At("BundlePath").Value).ToArray();
        var audio=Regex.Matches(args,@"(?:^| )alcid=([0-9]+)(?= |$)");
        Util.Require(!names.Contains((DriverRules.AudioFor(mode)==DriverRules.Audio?"AppleALC":DriverRules.Audio)+".kext")&&
            names.Contains("N24Zen.kext")== (mode=="N24Z"),"声卡或处理器驱动与配置不符。");
        Util.Require(names.Contains(DriverRules.AudioFor(mode)+".kext")?audio.Count==1&&new[]{"1","2","3","5","7","11","20","69"}.Contains(audio[0].Groups[1].Value):audio.Count==0,"注入的声卡布局不符合本次配置。");
        Util.Require(names.Length>=3 && names[0]=="Lilu.kext" && names[1]=="VirtualSMC.kext" && names[2]==(trial?DriverRules.GpuFor(mode)+".kext":"WhateverGreen.kext") && names.Count(n=>n=="WhateverGreen.kext"||n=="HackbookRadeon.kext"||n=="N24Radeon.kext")==1 && names.Distinct().Count()==names.Length,"显卡驱动冲突或顺序错误。");
        Util.Require(cfg.At("Kernel/Block").Elements().Any(v=>v.On("Enabled")&&v.At("Identifier").Value=="com.apple.driver.AppleIntelMCEReporter"),"AMD 的 MCE Reporter 设置错误。");
        Util.Require(DriverRules.Modes.Contains(mode)&&cfg.At("UEFI/Output/Resolution").Value==(DriverRules.Hd(mode)?"1920x1080":"Max")&&!cfg.At("UEFI/Output").On("ForceResolution"),"引导显示模式异常。");
        Util.Require(new[]{DriverRules.Lan,DriverRules.Old,DriverRules.Ether}.All(n=>n==DriverRules.LanFor(mode)||!names.Contains(n+".kext")),"有线网卡配置混用。");
        Util.Require(args.Contains(DriverRules.Delay)==(mode=="N24D")&&args.Contains(DriverRules.Sensors)==(mode=="N24P")&&
            names.Contains("AMDZenPM.kext")== (mode=="N24P")&&names.Contains("AMDZenSMC.kext")== (mode=="N24P"),"声卡或传感器选项混用。");
        string firmware=DriverRules.BtFor(mode);
        Util.Require(!names.Contains((firmware==DriverRules.Bt?DriverRules.BtNew:DriverRules.Bt)+".kext"),"蓝牙固件驱动混用。");
        string[] radioNames={firmware+".kext","BlueToolFixup.kext","RealtekBTPatcher.kext"};
        bool hasBt=names.Any(t=>radioNames.Contains(t));
        bool air=names.Contains("N24Air.kext");
        Util.Require(args.Split(' ').Count(v=>v=="-n24btshare")== (air&&names.Contains("N24BT.kext")?1:0),
            "蓝牙与无线共存参数不符合启用的驱动。");
        Util.Require(air==DriverRules.IsAir(mode)&&args.Split(' ').Contains("-nohe")== (mode=="N24Q")&&
            (!air||(!names.Contains("AirportRTW.kext")&&(mode=="N24Z"||hasBt==(mode=="N24U"))&&trial==(mode!="N24I"))),
            "独立无线扩展、显卡模式或蓝牙组合不符。");
        Util.Require(args.Contains(DriverRules.BtIdle)==(mode=="N24J")&&args.Contains(DriverRules.WifiCompat)==(mode=="N24Y")&&
            (mode!="N24J"||(hasBt&&!names.Contains("AirportRTW.kext")&&!args.Contains("-rtbtlefix")))&&
            ((mode!="N24Y"&&mode!="N24N")||(!hasBt&&names.Contains("AirportRTW.kext"))),"无线和蓝牙兼容参数超出范围。");
        Util.Require(!args.Contains("-rtbtlefix")||(hasBt&&!names.Contains("AirportRTW.kext")),"蓝牙键鼠兼容入口混入其他配置。");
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
            if(bn=="N24Air.kext"){
                string wlan=DriverRules.Selection(DriverRules.Air,hw);
                string match=item.At("IOKitPersonalities/N24Air/IOPCIMatch").Value;
                Util.Require(match==(wlan=="board"?"0x892210ec 0x892b10ec":"0x"+wlan.ToLowerInvariant()+"10ec")&&
                    item.At("CFBundleVersion").Value=="1.1.0"&&item.At("CFBundleIdentifier").Value=="org.navi24lab.N24Air"&&
                    item.At("IOKitPersonalities/N24Air/IOClass").Value=="N24AirController"&&
                    cfg.At("Misc/Security/SecureBootModel").Value=="Default","N24Air 设备或安全策略不符。");
            }
            if(bn=="AirportRTW.kext"){
                string ids=item.At("IOKitPersonalities/AirportRTW/IOPCIMatch").Value.ToLowerInvariant();
                string wlan=DriverRules.Selection(DriverRules.Wlan,hw);
                Util.Require(ids==(wlan=="board"?"0x892210ec 0x892b10ec":"0x"+wlan.ToLowerInvariant()+"10ec")&&item.At("CFBundleVersion").Value=="2.3.3"&&cfg.At("Misc/Security/SecureBootModel").Value=="Default","无线驱动、内核或策略异常。");
            }
            if(bn=="RestrictEvents.kext"){
                Util.Require(item.At("CFBundleVersion").Value=="1.1.6"&&args.EndsWith(" revpatch=cpuname,pci revblock=pci",StringComparison.Ordinal),"处理器名称或插槽兼容选项异常。");
            }
            if(bn=="RealtekBluetoothFirmware.kext"||bn=="RealtekBTPatcher.kext")
                Util.Require(item.At("CFBundleVersion").Value=="1.0.3","未知版本的蓝牙配套扩展。");
            if(bn=="N24BT.kext")Util.Require(item.At("CFBundleIdentifier").Value=="org.navi24lab.N24BT"&&item.At("CFBundleVersion").Value=="1.1.0","蓝牙加载驱动不匹配。");
            if(bn==firmware+".kext"){
                string bt=DriverRules.Selection(DriverRules.Bt,hw);
                var ids=bt=="board"?DriverRules.Radios:new[]{bt};
                var table=item.At("IOKitPersonalities");
                Util.Require(table.Elements("key").Count()==ids.Length&&ids.All(id=>table.Elements("key").Any(key=>key.Value=="RealtekBluetoothFirmware_"+id.Replace(':','_').ToLowerInvariant())),"板载蓝牙匹配错误。");
            }
            if(bn=="N24ALC.kext"||bn=="N24Zen.kext"){
                string module=bn.Split('.')[0],id="org.navi24lab."+module;
                var service=item.At("IOKitPersonalities").At(id);
                Util.Require(item.At("CFBundleIdentifier").Value==id&&item.At("CFBundleVersion").Value=="1.0.0"&&
                    item.At("CFBundleExecutable").Value==module&&item.At("IOKitPersonalities").Elements("key").Count()==1&&
                    service.At("IOClass").Value==module&&service.At("IOProviderClass").Value=="IOResources"&&
                    service.At("IOResourceMatch").Value=="IOKit"&&f.At("MinKernel").Value=="24.0.0"&&f.At("MaxKernel").Value=="24.99.99",
                    "板载驱动标识或系统范围异常。");
                if(bn=="N24ALC.kext"){
                    var pinsets=service.At("HDAConfigDefault").Elements("dict").ToArray();
                    Util.Require(pinsets.Length==15&&audio.Count==1&&
                        pinsets.Any(p=>p.At("LayoutID").Value==audio[0].Groups[1].Value)&&
                        item.At("OSBundleLibraries").At("as.vit9696.Lilu").Value=="1.7.2","声卡布局或依赖异常。");
                }
            }
            if(bn=="N24Ether.kext"){
                var match=item.At("IOKitPersonalities/N24Ether");
                Util.Require(item.At("CFBundleIdentifier").Value=="org.navi24lab.N24Ether"&&
                    item.At("CFBundleVersion").Value=="1.0.0"&&match.At("IOClass").Value=="N24Ether"&&
                    match.At("IOPCIPrimaryMatch").Value=="0x812510ec"&&item.At("IOKitPersonalities").Elements("key").Count()==1&&
                    match.At("Driver Parameters/fallbackMAC").Value==""&&!match.On("IOPCITunnelCompatible")&&
                    f.At("MinKernel").Value=="24.0.0"&&f.At("MaxKernel").Value=="24.99.99","N24Ether 有线设备范围异常。");
            }
            if(bn=="RTL812xLucy.kext"||bn=="LucyRTL8125Ethernet.kext")
                Util.Require(item.At("CFBundleVersion").Value==(DriverRules.LegacyLan(mode)?"1.2.500":"1.1.402"),"有线网卡版本错误。");
            if(bn=="AMDZenPM.kext"||bn=="AMDZenSMC.kext")
                Util.Require(item.At("CFBundleVersion").Value=="0.0.4"&&args.Contains(DriverRules.Sensors),"传感器扩展版本或只读参数错误。");
            if(bn=="N24Radeon.kext"){
                Util.Require(DriverRules.Selection(DriverRules.Gpu,hw)=="743F"&&item.At("CFBundleIdentifier").Value=="org.navi24lab.N24Radeon"&&
                    item.At("CFBundleVersion").Value=="1.1.0"&&item.At("IOKitPersonalities/Service/IOClass").Value=="N24Radeon"&&
                    item.At("IOKitPersonalities").Elements("key").Count()==5&&f.At("MinKernel").Value=="24.0.0"&&f.At("MaxKernel").Value=="24.99.99","单卡显卡组件不符。");
                foreach(string id in new[]{"Controller24","Accelerator24","Library","Wrangler"}){
                    var target=item.At("IOKitPersonalities/"+id);
                    Util.Require(target.At("IOPCIMatch").Value=="0x743F1002"&&target.On("IOPropertyMatch/HackbookRadeon"),"显卡范围不符。");
                }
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
            Util.Require(File.Exists(file) && Util.ShaFile(file)==DriverRules.Expected(name,Util.Sha(kit.Get(name)),mode,hw),"引导组件缺失或内容变化。");
        }
    }
 }
}
