using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TwinBoot {
 internal static class Drivers {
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
        j.Say(100,all.Count+" 组组件验证完毕。"+(pending.Count==0||local!=null?"来自本地包。":"已缓存，可离线再次使用。"));
    }
 }
}
