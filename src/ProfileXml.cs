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
 internal static class Pl {
    public static XElement Parse(byte[] b){
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Ignore,XmlResolver=null,MaxCharactersInDocument=2400000};
        using(var input=new MemoryStream(b))using(var scan=XmlReader.Create(input,settings)){
            while(scan.Read())Util.Require(scan.Depth<=48,"plist 嵌套过深。");
        }
        using(var mem=new MemoryStream(b))using(var reader=XmlReader.Create(mem,settings)){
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
 // Direct SATA only. A receipt alone is not sufficient for locally generated
 // files. Check each variable field, then pin the remaining OC configuration.
 // Snapshot rebuilt from the selected board options and the live inventory.
 // No mode, component or USB table is inferred solely from the finished media.
 internal sealed class DriverPlan {
    internal readonly Hardware Hw;
    internal readonly string LanPath,MapHash,Layout,AltLayout;
    internal readonly bool Wired,Radio,Wifi,Rebar,Debug,VirtualMap;
    internal DriverPlan(Hardware hw,string path,string map,int layout,int alternate,bool bt,bool wlan,bool rebar,bool debug,bool vm){
        Hw=hw;LanPath=path;MapHash=map;Wired=hw.Lan;Radio=bt;Wifi=wlan;
        Layout=layout==0?null:layout.ToString(System.Globalization.CultureInfo.InvariantCulture);
        AltLayout=alternate==0?null:alternate.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Rebar=rebar;Debug=debug;VirtualMap=vm;
    }
    internal void Check(bool wired,bool audio,bool radio,bool wlan,string map){
        Util.Require(wired==Wired&&audio==(Layout!=null)&&radio==Radio&&wlan==Wifi&&map==MapHash,
            "已生成的驱动组合或 USB 映射与本次硬件选项不一致。");
    }
 }
 internal sealed class ProfileGate {
    const string Expected="d66dfda1dab87e6f09e24689ea27d266fb9aa54ebf8954e140471b93743e8e3b";
    string machine,bars,primary,alternate,diagnostics;
    bool map,hasA;
    readonly string lanPath;
    internal ProfileGate(string ethernet=""){lanPath=ethernet;}
    // The only optional property is the real board's integrated RTL8125.
    // Reconstruct the entire dictionary, including key, type, value and order.
    internal static XElement Properties(string path,bool use){
        Util.Require(path!=null&&(path==""||(path.Length<=150&&Regex.IsMatch(path,@"\APciRoot\(0x0\)(?:/Pci\(0x(?:[0-9A-F]|1[0-9A-F]),0x[0-7]\)){2,8}\z"))),
            "有线网卡 PCI 路径无效。");
        return !use||path.Length==0?Pl.Dict():Pl.Dict(path,Pl.Dict("built-in",new byte[]{1}));
    }
    const string PathNv="NVRAM/Add/7C436110-AB2A-4BBB-A880-FE41995C9F82";
    static void Same(XElement a,XElement b){
        Util.Require(XNode.DeepEquals(a,b),"引导变量类型、内容或位置错误。");
    }
    static string Value(XElement x,string key,string type,string pattern){
        var elem=x.At(key);string value=elem.Value;
        Util.Require(value.Length<=160&&Regex.IsMatch(value,@"\A(?:"+pattern+@")\z",RegexOptions.CultureInvariant),"引导变量取值异常。");
        Same(elem,new XElement(type,value));return value;
    }
    static void Pair(ref string first,string second){
        if(first==null)first=second;
        Util.Require(first==second,"引导选项与本盘其他入口不一致。");
    }
    internal void Finish(DriverPlan plan){
        Util.Require(hasA&&map==plan.VirtualMap&&bars==(plan.Rebar?"0":"-1")&&
            primary==plan.Layout&&alternate==plan.AltLayout&&diagnostics==(plan.Debug?" -radeondbg":""),
            "布局、显存窗口、日志或内存映射与本次硬件选项不一致。");
    }
    internal void Inspect(string mode,byte[] raw,List<string> modules){
        Util.Require(raw!=null&&raw.Length>=16384&&raw.Length<=512*1024,"引导配置长度异常。");
        var c=Pl.Parse(raw);
        Util.Require(Pl.Export(c).SequenceEqual(raw),"引导配置与标准格式不符。");
        var gen=c.At("PlatformInfo/Generic");
        Value(gen,"SystemSerialNumber","string","[A-Z0-9]{11,12}");
        Value(gen,"MLB","string","[A-Z0-9]{17}");
        Value(gen,"SystemUUID","string","[A-F0-9]{8}-[A-F0-9]{4}-4[A-F0-9]{3}-[89AB][A-F0-9]{3}-[A-F0-9]{12}");
        var rom=gen.Data("ROM");
        Util.Require(rom.Length==6&&(rom[0]&3)==2,"不符合本机平台字段规范。");
        Same(gen.At("ROM"),Pl.Val(rom));
        Pair(ref machine,Util.Sha(Pl.Export(new XElement(gen))));
        var quirks=c.At("Booter/Quirks");
        Pair(ref bars,Value(quirks,"ResizeAppleGpuBars","integer","-1|0"));
        bool vm=quirks.On("SetupVirtualMap");
        Same(quirks.At("SetupVirtualMap"),Pl.Val(vm));
        if(mode=="OC"){Util.Require(!hasA,"基础入口重复。");map=vm;hasA=true;}
        Util.Require(hasA&&vm==(mode=="N24M"?!map:map),"备用内存映射异常。");
        var add=Pl.List();
        foreach(string ext in modules){
            add.Add(Pl.Dict("Arch","x86_64","BundlePath",ext+".kext","Comment",ext,"Enabled",true,
                "ExecutablePath",ext=="B550Ports"?"":"Contents/MacOS/"+ext,
                "MaxKernel","24.99.99","MinKernel","24.0.0","PlistPath","Contents/Info.plist"));
        }
        Same(c.At("Kernel/Add"),add);
        Same(c.At("DeviceProperties/Add"),Properties(lanPath,DriverRules.Wired(modules)&&modules.Contains("RestrictEvents")));
        var boot=c.At(PathNv);
        bool radio=modules.Contains(DriverRules.Bt)||modules.Contains(DriverRules.BtNew);
        if(radio){
            Same(boot.At("bluetoothExternalDongleFailed"),Pl.Val(new byte[1]));
            Same(boot.At("bluetoothInternalControllerInfo"),Pl.Val(new byte[14]));
        }
        var args=boot.At("boot-args").Value;
        string expected="-v keepsyms=1 debug=0x100";
        if(modules.Contains(DriverRules.AudioFor(mode))){
            var id=Regex.Match(args,@" alcid=(1|2|3|5|7|11|20|69)(?= |$)");
            Util.Require(id.Success,"音频布局编号异常。");
            expected+=id.Value;
            if(mode=="N24C"||mode=="N24L"){
                Pair(ref alternate,id.Groups[1].Value);
                Util.Require(primary!=null&&primary!=alternate&&
                    (alternate==(primary=="69"?"3":"69")||(primary!="69"&&alternate==(primary=="3"?"1":"3"))),"备用声卡布局异常。");
            }else Pair(ref primary,id.Groups[1].Value);
        }
        if(SataReview.Basic(mode))expected+=" -radvesa";
        else {
            string flag=args.Contains(" -radeondbg")?" -radeondbg":"";
            Pair(ref diagnostics,flag);expected+=flag;
        }
        if(mode=="N24K"||mode=="N24H")expected+=" -rtbtlefix";
        Same(c.At("UEFI/Output/Resolution"),Pl.Val(DriverRules.Hd(mode)?"1920x1080":"Max"));
        Same(c.At("UEFI/Output/ForceResolution"),Pl.Val(false));
        if(mode=="N24D")expected+=DriverRules.Delay;
        if(mode=="N24J")expected+=DriverRules.BtIdle;
        if(mode=="N24Y")expected+=DriverRules.WifiCompat;
        if(mode=="N24Q")expected+=DriverRules.AirCompat;
        if(modules.Contains(DriverRules.Air)&&modules.Contains(DriverRules.BtNew))expected+=DriverRules.Share;
        if(mode=="N24P")expected+=DriverRules.Sensors;
        if(modules.Contains("RestrictEvents"))expected+=" revpatch=cpuname,pci revblock=pci";
        Same(boot.At("boot-args"),Pl.Val(expected));
        Util.Require(Template(c,radio)==Expected,"引导模板或固定补丁不属于本版本。");
    }
    // Every variable field is validated separately before this pinned static
    // template is compared. Keep AMD patches, ACPI, firmware and security intact.
    internal static string Template(XElement source,bool bluetooth){
        var c=new XElement(source);
        c.Set("UEFI/Output/Resolution","Max");
        c.Set("Kernel/Add",Pl.List());
        c.Set("DeviceProperties/Add",Pl.Dict());
        c.SetMany("Booter/Quirks","SetupVirtualMap",false,"ResizeAppleGpuBars",-1);
        c.SetMany("PlatformInfo/Generic","SystemSerialNumber","LOCAL","MLB","LOCAL","SystemUUID","LOCAL","ROM",new byte[6]);
        var boot=c.At("NVRAM/Add/7C436110-AB2A-4BBB-A880-FE41995C9F82");
        boot.Set("boot-args","LOCAL");
        if(bluetooth){
            foreach(string name in new[]{"bluetoothExternalDongleFailed","bluetoothInternalControllerInfo"}){
                var item=boot.At(name);
                var key=item.ElementsBeforeSelf().Last();
                Util.Require(key.Name=="key"&&key.Value==name,"蓝牙参数位置异常。");
                item.Remove();key.Remove();
            }
        }
        return Util.Sha(Pl.Export(c));
    }
 }
 internal static class PortMap {
    internal const string Item="Kexts/B550Ports.kext/Contents/Info.plist";
    private const string Model="MacPro7,1";
    public static XElement Render(Hardware h){
        h.Validate();
        Util.Require(!h.InputUnsafe&&h.Ports.All(p=>p.Input==0||(p.Selected&&p.Kind!=255)),"不可排除键鼠所在端口或标为内置。请保留端口或关闭自定义映射。");
        XElement personalities=Pl.Dict();int index=0;
        foreach(var group in h.Ports.Where(p=>p.Selected).GroupBy(p=>p.Controller).OrderBy(p=>p.Key,StringComparer.Ordinal)){
            Util.Require(group.Count()<=15 && h.Controllers.Count(x=>x==group.Key||x.StartsWith(group.Key+" ",StringComparison.Ordinal)||group.Key.StartsWith(x+" ",StringComparison.Ordinal))==1,"同控制器超过 15 个逻辑端口或控制器 ID 重复。请减少端口，或暂不应用映射。");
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

    // Direct SATA only permits our bounded, generated data-only map. Rebuild
    // the entire plist and compare bytes, including every fixed key. No path,
    // driver code, extra key, matching expression or unbounded set is accepted.
    internal static void Check(byte[] bytes){
        Util.Require(bytes!=null&&bytes.Length>128&&bytes.Length<=65536,"USB 映射大小无效。");
        var root=Pl.Parse(bytes).At("IOKitPersonalities");
        var hw=new Hardware();int count=0,internalCount=0;
        foreach(var key in root.Elements("key")){
            Util.Require(++count<=8&&key.Value=="B550-XHC-"+count,"映射控制器名称异常。");
            var node=root.At(key.Value);var parent=node.At("IOParentMatch");
            string pci=parent.At("IOPCIPrimaryMatch").Value;
            Util.Require(Regex.IsMatch(pci,@"\A0x[A-F0-9]{4}1022\z"),"映射需要明确的 AMD 控制器。");
            string ctrl="1022:"+pci.Substring(2,4);
            if(parent.Elements("key").Any(k=>k.Value=="IOPCISecondaryMatch")){
                string sub=parent.At("IOPCISecondaryMatch").Value;
                Util.Require(Regex.IsMatch(sub,@"\A0x[A-F0-9]{8}\z"),"USB 子系统标识缺失。");ctrl+=" "+sub.Substring(2);
            }
            hw.Controllers.Add(ctrl);int local=0;
            var ports=node.At("IOProviderMergeProperties/ports");
            foreach(var item in ports.Elements("key")){
                Util.Require(++local<=15&&item.Value=="P"+local.ToString("D3"),"端口数量或顺序异常。");
                int kind;
                Util.Require(Int32.TryParse(ports.At(item.Value+"/UsbConnector").Value,out kind)&&new[]{0,3,9,10,255}.Contains(kind),"端口类型异常。");
                if(kind==255)internalCount++;
                hw.Ports.Add(new UsbPort{Controller=ctrl,Port=local,Kind=kind,Selected=true,Device=""});
            }
            Util.Require(local>0,"空的 USB 映射。");
        }
        Util.Require(internalCount<=1&&count>0&&Pl.Export(Render(hw)).SequenceEqual(bytes),"USB 配置含附加内容或不符合生成规则。");
    }
 }
}
