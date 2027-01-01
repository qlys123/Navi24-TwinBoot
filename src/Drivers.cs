using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TwinBoot {
 internal static class Drivers {
    // The aggregate ships a source-built, empty firmware slot. Use only the
    // intact, hash-pinned firmware from the same upstream AirportRTW archive.
    internal static byte[] AssembleAir(byte[] template,byte[] vendor){
        const int offset=1046496,source=21770272,size=789572;
        Util.Require(template!=null&&template.Length==2204008&&Util.Sha(template)=="bb3dc72813aebb2b741989b4b28cb5fda7998d1cddcafbdd960a3175cda2d86e",
            "无线模板校验未通过。");
        Util.Require(vendor!=null&&vendor.Length==24127368&&Util.Sha(vendor)=="a7a9a938ce6be98ec7a7e0c7eb1d54f3411464a81ad1e5f8f954ab482135a549",
            "无线固件来源与核验的上游版本不同。");
        var fw=new byte[size];Buffer.BlockCopy(vendor,source,fw,0,size);
        Util.Require(Util.Sha(fw)=="199caab7dd24dc3deb3e0c5b42e45022950928781b6905b26401545499470ce3","RTL8922A 固件段校验未通过。");
        var output=(byte[])template.Clone();Buffer.BlockCopy(fw,0,output,offset,size);
        Util.Require(Util.Sha(output)==DriverRules.AirDigest,"无线成品校验失败。");
        return output;
    }
    static void CompleteAir(Assets kit){
        const string original="Kexts/AirportRTW.kext/Contents/";
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal){
            {"Info.plist",kit.Get("N24Air.plist")},
            {"MacOS/N24Air",AssembleAir(kit.Get("N24Air.template"),kit.Get(original+"MacOS/AirportRTW"))},
            {"Resources/LICENCE.rtlwifi_firmware.txt",kit.Get(original+"Resources/LICENCE.rtlwifi_firmware.txt")},
            {"Resources/NOTICE.txt",kit.Get(original+"Resources/NOTICE.txt")},
            {"Resources/GPL-2.0.txt",kit.Get("notices/N24Air-GPL-2.0.txt")}
        };
        var known=new Dictionary<string,string>();DriverRules.AddAirPins(known);
        Util.Require(known.Count==files.Count,"无线文件集合异常。");
        foreach(var item in files){
            string name=DriverRules.AirPath+item.Key;
            Util.Require(Util.Sha(item.Value)==known[name]&&(!kit.Has(name)||Util.Sha(kit.Get(name))==known[name]),"无线文件已变化。");
            if(!kit.Has(name))kit.Include(name,item.Value);
        }
    }
    static void BtPart(byte[] output,int target,byte[] origin,int from,int size,string hash){
        var bytes=new byte[size];Buffer.BlockCopy(origin,from,bytes,0,size);
        Util.Require(Util.Sha(bytes)==hash,"蓝牙固件或配置来源错误。");
        Buffer.BlockCopy(bytes,0,output,target,size);
    }
    internal static byte[] AssembleBt(byte[] template,byte[] vendor){
        Util.Require(template!=null&&template.Length==128864&&Util.Sha(template)=="889f351c0980a7664220201f402bfefe146224e435ee5eeba3c2b753a9697541","蓝牙模板校验失败。");
        Util.Require(vendor!=null&&vendor.Length==863648&&Util.Sha(vendor)=="d97ffc0b38fae3a44e4c2a906e229f5effb9a236206a920371696a31f8653d78","原版蓝牙组件校验失败。");
        var output=(byte[])template.Clone();
        BtPart(output,35872,vendor,749248,51158,"07882f2c9e1bac8993362df0562660ef08087291235b31d65cec1ccbb0bfcfb9");
        BtPart(output,87040,vendor,96028,14,"cf45bd763271b89e99b50750c11a019df220d456d551c11b87fbb9e2a3a9b9a7");
        Util.Require(Util.Sha(output)==DriverRules.BtDigest,"蓝牙固件组装结果错误。");
        return output;
    }
    static void CompleteBt(Assets kit){
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal){
            {"Info.plist",kit.Get("N24BT.plist")},
            {"MacOS/N24BT",AssembleBt(kit.Get("N24BT.template"),kit.Get("Kexts/RealtekBluetoothFirmware.kext/Contents/MacOS/RealtekBluetoothFirmware"))},
            {"Resources/LICENCE.rtlwifi_firmware.txt",kit.Get("notices/LICENCE.rtlwifi_firmware.txt")},
            {"Resources/GPL-3.0.txt",kit.Get("notices/RealtekBluetoothFirmware-GPL-3.0.txt")}
        };
        var expected=new Dictionary<string,string>();DriverRules.AddBtPins(expected);
        Util.Require(files.Count==expected.Count,"蓝牙组件数量异常。");
        foreach(var item in files){
            string key=DriverRules.BtPath+item.Key;
            Util.Require(Util.Sha(item.Value)==expected[key]&&(!kit.Has(key)||Util.Sha(kit.Get(key))==expected[key]),"蓝牙组件摘要不符。");
            if(!kit.Has(key))kit.Include(key,item.Value);
        }
    }
    internal static byte[] AssembleCard(byte[] template,byte[] vendor){
        Util.Require(template!=null&&template.Length==1764680&&Util.Sha(template)=="a2d2474fa7e95f80edf04b4c5f2b4176994976e2c0201f7189cd36461278bf0e","显卡模板校验失败。");
        Util.Require(vendor!=null&&vendor.Length==3466360&&Util.Sha(vendor)=="f629656beae2e4cd555edbb6fa6a1010b0d35772651763f47488d65c05edc58d","显卡原始组件版本不同。");
        const int size=1688400;
        var bytes=new byte[size];Buffer.BlockCopy(vendor,1744896,bytes,0,size);
        Util.Require(Util.Sha(bytes)=="751c734a4fd7a86faf77de8120ec6c25a9fb8333fd42c6dd9b32d5df55b3f318","Navi 24 固件来源不符。");
        var output=(byte[])template.Clone();
        Buffer.BlockCopy(bytes,0,output,40960,size);
        Util.Require(Util.Sha(output)==DriverRules.CardDigest,"Navi 24 成品校验失败。");
        return output;
    }
    static void CompleteCard(Assets kit){
        const string original="Kexts/HackbookRadeon.kext/Contents/";
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal){
            {"Info.plist",kit.Get("N24Radeon.plist")},
            {"MacOS/N24Radeon",AssembleCard(kit.Get("N24Radeon.template"),kit.Get(original+"MacOS/HackbookRadeon"))},
            {"Resources/LICENSE",kit.Get(original+"Resources/LICENSE")},
            {"Resources/LICENSE-AMD.txt",kit.Get(original+"Resources/LICENSE-AMD.txt")},
            {"Resources/Lilu-LICENSE.txt",kit.Get("notices/Lilu-LICENSE.txt")}
        };
        var expected=new Dictionary<string,string>();DriverRules.AddCardPins(expected);
        Util.Require(files.Count==expected.Count,"显卡组件数量异常。");
        foreach(var item in files){
            string key=DriverRules.CardPath+item.Key;
            Util.Require(Util.Sha(item.Value)==expected[key]&&(!kit.Has(key)||Util.Sha(kit.Get(key))==expected[key]),"显卡组件摘要不符。");
            if(!kit.Has(key))kit.Include(key,item.Value);
        }
    }
    // Pinned offsets in RTL812xLucy v.1.1.4. No Realtek tables are in the template.
    internal static byte[] AssembleEther(byte[] template,byte[] vendor){
        Util.Require(template!=null&&template.Length==433672&&Util.Sha(template)=="29ed3e7d1ec6c0e0ea7b2929e3320139c72b1070b0c8e9fed54ffa8a41e369c6","N24Ether 模板错误。");
        Util.Require(vendor!=null&&vendor.Length==412128&&Util.Sha(vendor)=="6875e9dcd9e97f4b5987b2c56bc43eaf4979e44eaf740f54451e6c0d1d4ed297","有线驱动原始文件校验失败。");
        var output=(byte[])template.Clone();
        int[,] ranges={
            {269680,245840,426},
            {178496,246272,190},
            {178688,246464,244},
            {178944,246720,248},
            {179200,246976,1536},
            {180736,248512,1536},
            {182272,250048,140},
            {182416,250192,142},
            {182560,250336,434},
            {183008,250784,678},
            {183696,251472,9708},
            {193408,261184,3840},
            {197248,265024,796},
            {198048,265824,160},
            {198208,265984,9616},
            {207824,275600,504},
            {208336,276112,2856},
            {211200,278976,5080},
            {216288,284064,2200},
            {218496,286272,688},
            {219184,286960,7508},
            {226704,294480,556},
            {227264,295040,480},
            {227744,295520,27960},
            {255712,323488,740},
            {256464,324240,9800}
        };
        int end=245808+32,count=0;
        for(int i=0;i<ranges.GetLength(0);i++){
            int a=ranges[i,0],b=ranges[i,1],n=ranges[i,2];
            Util.Require(a>=0&&n>0&&b>=end&&n<=vendor.Length-a&&n<=output.Length-b,"网卡数据范围不符。");
            for(int k=0;k<n;k++)Util.Require(output[b+k]==0,"有线模板包含预填资料。");
            Buffer.BlockCopy(vendor,a,output,b,n);end=b+n;count+=n;
        }
        Util.Require(count==88066&&Util.Sha(output)==DriverRules.EtherDigest,"有线驱动组装结果错误。");
        return output;
    }
    static void CompleteEther(Assets kit){
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal){
            {"Info.plist",kit.Get("N24Ether.plist")},
            {"MacOS/N24Ether",AssembleEther(kit.Get("N24Ether.template"),kit.Get("Kexts/RTL812xLucy.kext/Contents/MacOS/RTL812xLucy"))},
            {"Resources/GPL-2.0.txt",kit.Get("notices/RTL812xLucy-GPL-2.0.txt")}
        };
        var expected=new Dictionary<string,string>();DriverRules.AddEtherPins(expected);
        Util.Require(files.Count==expected.Count,"有线驱动文件集合错误。");
        foreach(var item in files){
            string key=DriverRules.EtherPath+item.Key;
            Util.Require(Util.Sha(item.Value)==expected[key]&&(!kit.Has(key)||Util.Sha(kit.Get(key))==expected[key]),"有线驱动摘要不符。");
            if(!kit.Has(key))kit.Include(key,item.Value);
        }
    }
    static void CompleteBoard(Assets kit,Options o){
        var hashes=new Dictionary<string,string>(StringComparer.Ordinal);
        DriverRules.AddBoardPins(hashes);
        foreach(var item in hashes){
            string key=item.Key;
            bool audio=key.StartsWith("Kexts/N24ALC.",StringComparison.Ordinal);
            if(audio?!o.UseSound:!o.Wireless)continue;
            string module=audio?DriverRules.Audio:DriverRules.Meter;
            string source=key.EndsWith("Info.plist",StringComparison.Ordinal)?module+".plist":
                key.Contains("/MacOS/")?module+".driver":"notices/"+Path.GetFileName(key);
            var bytes=kit.Get(source);
            Util.Require(Util.Sha(bytes)==item.Value&&(!kit.Has(key)||Util.Sha(kit.Get(key))==item.Value),
                "板载设备驱动文件已变化，请重新取得本版程序。");
            if(!kit.Has(key))kit.Include(key,bytes);
        }
    }
    sealed class Need {
        public string Label,Hash;
        public long Size;
        public bool Zip;
        public string[] Urls;
        public List<string[]> Files=new List<string[]>();
    }
    public static void Complete(Assets kit,string path,Options o,Job j,string local=null){
        var all=new List<Need>();
        foreach(var line in kit.Text("Pinned.tsv").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
            var x=line.Split('\t');
            if(x[0]=="G"&&x.Length==7){
                all.Add(new Need{Label=x[1],Size=long.Parse(x[2]),Hash=x[3],Zip=x[6]=="zip",Urls=new[]{x[5],x[4]}});
            }else{
                Util.Require(x.Length==4&&x[0]=="F"&&all.Count>0,"组件索引损坏。");
                all.Last().Files.Add(x);
            }
        }
        Util.Require(all.Count==16 && all.All(x=>x.Files.Count>0),"组件索引不完整。");
        all.RemoveAll(g=>(g.Label=="AirportRTW"&&!o.Wireless)||
            ((g.Label=="RealtekBluetoothFirmware"||g.Label=="BrcmPatchRAM")&&!o.Radio)||
            ((g.Label==DriverRules.Lan||g.Label==DriverRules.Old)&&!o.UseNetwork)||(g.Label=="AppleALC"&&!o.UseSound));
        var pending=new List<Need>();
        foreach(var g in all){
            if(!g.Files.All(x=>kit.Has(x[1])))pending.Add(g);
            else foreach(var x in g.Files)Util.Require(Util.Sha(kit.Get(x[1]))==x[2],g.Label+" 内置文件校验失败。");
        }
        if(pending.Count>0){
            int[] state=new int[pending.Count];int last=0;
            object gate=new object();
            Parallel.For(0,pending.Count,new ParallelOptions{MaxDegreeOfParallelism=3,CancellationToken=j.Token},i=>{
                var g=pending[i];
                Job part=new Job{Token=j.Token,Guard=j.Guard,Progress=(p,msg)=>{
                    lock(gate){
                        state[i]=p;
                        int v=Math.Max(last,state.Sum()/pending.Count);
                        j.Tick(v,"组件 "+state.Count(t=>t>=100)+" / "+pending.Count+"    "+msg);last=v;
                    }
                }};
                string source=local==null?null:GitFetch.FilePath(local,g.Hash);
                if(source!=null){
                    Util.CheckDir(local);Util.NoLink(source);
                    Util.Require(File.Exists(source)&&new FileInfo(source).Length==g.Size,g.Label+" 离线来源不完整。如需联网，请将启动器单独放到空目录。");
                }else source=GitFetch.Download(path,g.Label,g.Urls,g.Size,g.Hash,!g.Zip,part);
                var raw=File.ReadAllBytes(source);
                Util.Require(raw.Length==g.Size && Util.Sha(raw)==g.Hash,"缓存内容已变化，请重新制作。");
                using(var ms=new MemoryStream(raw))
                using(var zip=g.Zip?new ZipArchive(ms,ZipArchiveMode.Read):null){
                    foreach(var file in g.Files){
                        byte[] b=raw;
                        if(g.Zip){
                            var entry=zip.GetEntry(file[3]);
                            Util.Require(entry!=null&&entry.Length>0&&entry.Length<33554432,g.Label+" 压缩包缺少指定组件。");
                            using(var f=entry.Open())b=Util.Bytes(f,(int)entry.Length);
                        }
                        Util.Require(Util.Sha(b)==file[2],"组件内容 SHA-256 不符 · "+g.Label);
                        lock(gate){kit.Include(file[1],b);}
                    }
                }
                lock(gate){j.Say(last,g.Label+" · 已验证上游文件及选定内容。");}
            });
        }
        CompleteBoard(kit,o);
        CompleteCard(kit);
        if(o.UseNetwork)CompleteEther(kit);
        if(o.Wireless)CompleteAir(kit);
        if(o.Radio)CompleteBt(kit);
        j.Say(100,all.Count+" 组组件验证完毕。"+(pending.Count==0||local!=null?"来自本地包。":"已缓存，可离线再次使用。"));
    }
 }
}
