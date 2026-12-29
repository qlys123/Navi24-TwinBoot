using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TwinBoot {
 // Inputs are generated in this process or slices of a pinned Apple artifact.
 internal sealed class Item {
    public readonly string Name,Hash,Path;
    public readonly long Start,Length;
    public long Offset;
    public readonly byte[] Data;
    public Item(string name,byte[] bytes):this(name,null,0,bytes.Length,Util.Sha(bytes)){Data=bytes;}
    public Item(string name,string file,long start,long n,string sha){
        Util.Require(n>=0 && n<=UInt32.MaxValue && start>=0 && sha.Length==64, "FAT32 文件长度或摘要不合规。");
        Util.Require(name.Length<=175 && name.Split('/').All(x=>x!="."&&x!=".."&&x.Length>=1&&x.Length<=120&&!x.EndsWith(".")&&!x.EndsWith(" ")&&x.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())<0),"拒绝不安全的介质路径。");
        Name=name;Hash=sha;Path=file;Start=start;Length=n;
    }
    public Stream OpenData(){
        if(Data!=null)return new MemoryStream(Data,false);
        Util.NoLink(Path);
        FileStream f=Util.Read(Path);
        if(f.Length<Length+Start){f.Dispose();throw new InvalidDataException("系统文件长度发生变化。");}
        f.Position=Start;return f;
    }
    // Hash while copying. The stream can be a section of a larger file.
    public static string Pump(Stream from, Stream to,long size,Job j,string label,long done,long total,byte[] buffer) {
        using(var h=SHA256.Create()) {
            long p=0;
            while(p<size){
                j.Poll();int n=(int)Math.Min(size-p,buffer.Length);
                Util.ReadAll(from,buffer,n);
                if(to!=null)to.Write(buffer,0,n);
                h.TransformBlock(buffer,0,n,null,0);
                p+=n;
                j.Tick((int)((done+p)*100/Math.Max(1,total)),label+"    "+Util.Size(done+p)+" / "+Util.Size(total));
            }
            h.TransformFinalBlock(buffer,0,0);
            return Util.Hex(h.Hash);
        }
    }
 }
 // GPT and FAT32 serializer. All media creation here is file-only.
 internal sealed partial class FatImage {
    public const int Sector=512,First=2048,Reserved=32;
    public const string Label="NAVI24";
    readonly string volumeLabel=Label;
    public static long Size(int mode){return (mode==2?16384L:mode==1?1152L:384L)*1048576+2L*First*Sector;}
    readonly int spc,cb,fatSectors,clusters,dataStart,partSectors;
    readonly long bytes;
    readonly List<Item> items;
    readonly byte[] fat;
    readonly Dictionary<long,byte[]> records=new Dictionary<long,byte[]>();
    readonly Guid disk=Guid.NewGuid();
    uint next=2;
    static void Put(byte[] b,int p,byte[] src){Buffer.BlockCopy(src,0,b,p,src.Length);}
    static void S(byte[] b,int p,string s){Put(b,p,Encoding.ASCII.GetBytes(s));}
    static void W(byte[] b,int p,long x){Put(b,p,BitConverter.GetBytes((ushort)x));}
    static void D(byte[] b,int p,long x){Put(b,p,BitConverter.GetBytes((uint)x));}
    static void Q(byte[] b,int p,long x){Put(b,p,BitConverter.GetBytes(x));}
    public static uint Crc(byte[] b,int len){
        uint c=UInt32.MaxValue;
        for(int i=0;i<len;i++){c^=b[i];for(int k=0;k<8;k++)c=(c&1)==0?c>>1:(c>>1)^0xedb88320u;}
        return ~c;
    }
    sealed class Node {
        public string Name,Short;
        public Node Parent;
        public bool Long;
        public Item File;
        public uint Cluster;
        public int Count;
        public readonly List<Node> Kids=new List<Node>();
    }
    readonly Node root=new Node{Name=""};
    void Gpt(){
        long last=bytes/Sector-1;
        var m=new byte[Sector];m[447]=0;m[448]=2;m[450]=238;m[451]=m[452]=m[453]=255;
        D(m,454,1);D(m,458,last);W(m,510,0xaa55);records.Add(0,m);
        var t=new byte[128*128];
        // Basic Data keeps macOS automount working. The removable UEFI path is EFI/BOOT/BOOTX64.EFI.
        Put(t,0,new Guid("EBD0A0A2-B9E5-4433-87C0-68B6B72699C7").ToByteArray());
        Put(t,16,Guid.NewGuid().ToByteArray());Q(t,32,First);Q(t,40,First+partSectors-1);
        Put(t,56,Encoding.Unicode.GetBytes(Label));
        uint sum=Crc(t,t.Length);
        foreach(long lba in new[]{1L,last}){
            var h=new byte[Sector];S(h,0,"EFI PART");D(h,8,65536);D(h,12,92);
            Q(h,24,lba);Q(h,32,lba==1?last:1);Q(h,40,34);Q(h,48,last-33);
            Put(h,56,disk.ToByteArray());long array=lba==1?2:last-32;
            Q(h,72,array);D(h,80,128);D(h,84,128);D(h,88,sum);D(h,16,Crc(h,92));
            records.Add(array*Sector,t);records.Add(lba*Sector,h);
        }
    }
    void Boot(){
        var b=new byte[Sector];b[0]=0xeb;b[1]=0x58;b[2]=0x90;S(b,3,"MSWIN4.1");
        W(b,11,Sector);b[13]=(byte)spc;W(b,14,Reserved);b[16]=2;b[21]=248;
        W(b,24,63);W(b,26,255);D(b,28,First);D(b,32,partSectors);D(b,36,fatSectors);
        D(b,44,2);W(b,48,1);W(b,50,6);
        b[64]=128;b[66]=41;D(b,67,BitConverter.ToUInt32(disk.ToByteArray(),0)|1u);
        S(b,71,volumeLabel.PadRight(11));S(b,82,"FAT32   ");b[90]=0xcd;b[91]=0x18;b[92]=0xeb;b[93]=0xfe;
        W(b,510,0xaa55);
        var i=new byte[Sector];D(i,0,0x41615252);D(i,484,0x61417272);
        D(i,488,clusters-next+2);D(i,492,next>=clusters+2?0xffffffff:next);W(i,510,0xaa55);
        var e=new byte[Sector];W(e,510,0xaa55);
        foreach(int pos in new[]{First,First+6}){
            records.Add((long)pos*Sector,b);records.Add((long)(pos+1)*Sector,i);records.Add((long)(pos+2)*Sector,e);
        }
        records.Add((First+Reserved)*Sector,fat);records.Add((First+Reserved+fatSectors)*Sector,fat);
    }
    static string Safe(string n){return Regex.Replace(n.ToUpperInvariant(),@"[^0-9A-Z_$~-]","_");}
    static string ShortName(Node n,HashSet<string> used){
        int dot=n.Name.LastIndexOf('.');
        string x=dot>0?n.Name.Substring(0,dot):n.Name;
        string y=dot>0?n.Name.Substring(dot+1):"";
        string a=Safe(x),b=Safe(y);
        string s=a.PadRight(8)+b.PadRight(3);
        if(a.Length<=8 && b.Length<=3 && a==x.ToUpperInvariant() && b==y.ToUpperInvariant() && used.Add(s)){
            n.Long=x!=a||y!=b;return s;
        }
        n.Long=true;
        for(int k=1;k<100000;k++){
            string tail="~"+k;
            string shortn=(a.Substring(0,Math.Min(a.Length,8-tail.Length))+tail).PadRight(8);
            s=shortn+b.Substring(0,Math.Min(b.Length,3)).PadRight(3);
            if(used.Add(s))return s;
        }
        throw new InvalidDataException("FAT 文件名过多。");
    }
    void Add(Item f){
        var path=f.Name.Split('/');Node parent=root;
        for(int i=0;i<path.Length;i++){
            string k=path[i];bool end=i==path.Length-1;
            Node n=parent.Kids.FirstOrDefault(x=>String.Equals(x.Name,k,StringComparison.OrdinalIgnoreCase));
            if(n==null){n=new Node{Parent=parent,Name=k,File=end?f:null};parent.Kids.Add(n);}
            else Util.Require(n.File==null && !end && n.Name==k,"介质内有重复路径。");
            parent=n;
        }
    }
    uint Alloc(int count){
        if(count==0)return 0;
        Util.Require(count>0 && count+next<=clusters+2,"分区空间不足，请检查组件大小。");
        uint first=next;
        for(int i=0;i<count;i++,next++)D(fat,(int)next*4,i==count-1?0x0fffffff:next+1);
        return first;
    }
    long Where(uint cluster){return ((long)dataStart+(long)(cluster-2)*spc)*Sector;}
    static int Slots(Node n){return n.Long?(n.Name.Length+12)/13:0;}
    void Allocate(Node n){
        if(n.File!=null) {
            n.Count=(int)((n.File.Length+cb-1)/cb);n.Cluster=Alloc(n.Count);
            n.File.Offset=n.Count==0?0:Where(n.Cluster);return;
        }
        var used=new HashSet<string>{volumeLabel.PadRight(11)};
        foreach(var k in n.Kids)k.Short=ShortName(k,used);
        int entries=(n==root?2:3)+n.Kids.Sum(k=>1+Slots(k));
        n.Count=(32*entries+cb-1)/cb;n.Cluster=Alloc(n.Count);
        foreach(Node k in n.Kids)Allocate(k);
        var table=new byte[n.Count*cb];int p=0;
        if(n==root){S(table,p,volumeLabel.PadRight(11));table[p+11]=8;p+=32;}
        else{
            Record(table,p,".          ",n.Cluster,null);p+=32;
            Record(table,p,"..         ",n.Parent==root?0:n.Parent.Cluster,null);p+=32;
        }
        foreach(var k in n.Kids) {
            int slots=Slots(k);
            if(slots>0){
                int sum=0;foreach(char c in k.Short)sum=(((sum&1)<<7)+(sum>>1)+c)&255;
                int[] offsets={1,3,5,7,9,14,16,18,20,22,24,28,30};
                for(int ord=slots;ord>=1;ord--){
                    table[p]=(byte)(ord|(ord==slots?64:0));table[p+11]=15;table[p+13]=(byte)sum;
                    for(int j=0;j<13;j++){
                        int ix=13*(ord-1)+j;
                        W(table,p+offsets[j],ix<k.Name.Length?k.Name[ix]:ix==k.Name.Length?0:65535);
                    }
                    p+=32;
                }
            }
            Record(table,p,k.Short,k.Cluster,k.File);p+=32;
        }
        records.Add(Where(n.Cluster),table);
    }
    readonly DateTime stamp=DateTime.Now;
    void Record(byte[] t,int p,string shortn,uint c,Item f){
        S(t,p,shortn);t[p+11]=(byte)(f==null?16:32);
        int date=(stamp.Year-1980)*512+stamp.Month*32+stamp.Day;
        int time=stamp.Hour*2048+stamp.Minute*32+stamp.Second/2;
        W(t,p+14,time);W(t,p+16,date);W(t,p+18,date);W(t,p+20,c>>16);W(t,p+22,time);W(t,p+24,date);
        W(t,p+26,c);D(t,p+28,f==null?0:f.Length);
    }
    public FatImage(int mode,List<Item> files){
        items=files;bytes=Size(mode);spc=mode==2?32:8;cb=spc*Sector;
        partSectors=(int)(bytes/Sector-2*First);
        fatSectors=((partSectors/spc+2)*4+Sector-1)/Sector;
        dataStart=First+Reserved+2*fatSectors;
        clusters=(partSectors-Reserved-2*fatSectors)/spc;
        Util.Require(clusters>=65525 && clusters<0x0ffffff5,"FAT32 簇数越界。");
        fat=new byte[fatSectors*Sector];D(fat,0,0x0ffffff8);D(fat,4,0xffffffff);
        foreach(Item f in files)Add(f);Allocate(root);Gpt();Boot();
    }
    public void Check(Stream img,Job j) {
        Util.Require(img.Length==bytes,"磁盘镜像不完整。");
        foreach(var pair in records){
            j.Poll();img.Position=pair.Key;
            Util.Require(Util.Sha(Util.Bytes(img,pair.Value.Length))==Util.Sha(pair.Value),"分区或 FAT 元数据回读失败。");
        }
        Transfer(img,items,false,j);
    }
    static void Transfer(Stream img,List<Item> contents,bool write,Job j) {
        byte[] buf=new byte[2097152];long total=contents.Sum(f=>f.Length),done=0;
        foreach(var f in contents.OrderBy(x=>x.Offset)){
            img.Position=f.Offset;
            string label=(write?"写入镜像 · ":"回读比对 · ")+System.IO.Path.GetFileName(f.Name);
            using(Stream from=write?f.OpenData():null) {
                string res=Item.Pump(write?from:img,write?img:null,f.Length,j,label,done,total,buf);
                Util.Require(res==f.Hash,"介质文件校验失败 · "+f.Name);
            }
            done+=f.Length;
        }
    }
    public void Write(string file,Job j){
        Util.Require(!File.Exists(file) && file.EndsWith(".img",StringComparison.OrdinalIgnoreCase),"请使用新的 .img 文件名。");
        Util.CheckDir(Path.GetDirectoryName(file));Util.Space(file,bytes+32*1048576L);
        string work=file+"."+Util.Id().Substring(0,6)+".partial";
        bool mine=false;
        try{
            j.Say(0,"生成 GPT 与 FAT32 镜像 · "+Util.Size(bytes)+"，不写物理盘。");
            using(var img=Util.New(work)) {
                mine=true;img.SetLength(bytes);
                foreach(var pair in records.OrderBy(x=>x.Key)){
                    j.Poll();img.Position=pair.Key;img.Write(pair.Value,0,pair.Value.Length);
                }
                Transfer(img,items,true,j.Range(0,51));
                img.Flush(true);
            }
            j.Say(51,"开始回读 GPT、备份表、目录、双 FAT 及所有文件。");
            using(var img=Util.Read(work)){Check(img,j.Range(51,100));}
            j.Poll();File.Move(work,file);mine=false;
            j.Say(100,"镜像回读通过 · "+items.Count+" 个文件 SHA-256 一致。");
        }finally{if(mine)try{Util.NoLink(work);File.Delete(work);}catch{}}
    }
 }
}
