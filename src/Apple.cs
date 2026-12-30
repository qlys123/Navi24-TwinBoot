using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Xml;
using System.Xml.Linq;
using System.Security.Cryptography.X509Certificates;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;


namespace TwinBoot {
 internal sealed class Chunk {
    internal int Length;
    internal long Start;
    internal byte[] Hash;
 }
 internal sealed class Manifest {
    public List<Chunk> Chunks=new List<Chunk>();
    public long Total;
    public string Title;
    public bool Full;
    public void Append(int size, byte[] hash) {
        Util.Require(size>0 && size<=32*1024*1024 && hash.Length==32 && Total+size<=40000000000L,"分段清单超出许可范围。");
        Chunks.Add(new Chunk{Length=size,Start=Total,Hash=hash});Total+=size;
    }
    public static Manifest Package(byte[] tab) {
        var m=new Manifest{Full=true,Title=Apple.Version};
        foreach(string row in Encoding.ASCII.GetString(tab).Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries)){
            var f=row.Split('\t');Util.Require(f.Length==2,"内置分段表损坏。"); m.Append(int.Parse(f[0]),Util.Unhex(f[1]));
        }
        Util.Require(m.Total==Apple.PackageBytes && m.Chunks.Count==1493,"内置安装包清单不完整。");return m;
    }
    // Signed CNKL v1. Apple stores the RSA signature as little-endian bytes.
    // Trust only the Apple EFI public modulus and a known Sequoia recovery image.
    public static Manifest Recovery(byte[] b,byte[] modulus){
        Util.Require(b.Length>=328 && b.Length<2048*1024 && Encoding.ASCII.GetString(b,0,4)=="CNKL" && BitConverter.ToUInt32(b,4)==36 &&
          b[8]==1 && b[9]==1 && b[10]==1 && b[11]==0 && BitConverter.ToUInt64(b,20)==36,"需要 Apple 签名的 BaseSystem.chunklist，拒绝无签名或畸形清单。");
        ulong n=BitConverter.ToUInt64(b,12);
        Util.Require(n>=1 && n<=8192 && 36+n*36+256==(ulong)b.Length && BitConverter.ToUInt64(b,28)==(ulong)b.Length-256,"恢复清单长度或偏移错误。");
        var sig=b.Skip(b.Length-256).Reverse().ToArray();
        using(var rsa=new RSACryptoServiceProvider(new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey})){
            rsa.PersistKeyInCsp=false;
            rsa.ImportParameters(new RSAParameters{Modulus=modulus,Exponent=new byte[]{1,0,1}});
            using(var h=SHA256.Create()) Util.Require(rsa.VerifyHash(h.ComputeHash(b,0,b.Length-256),CryptoConfig.MapNameToOID("SHA256"),sig),"Apple RSA 签名验证失败，请从官方重新获取。");
        }
        string digest=Util.Sha(b);
        Util.Require(digest==Apple.RecoveryDigest,"Apple 签名有效，但恢复环境不是本版核对过的 Sequoia 093-10615。为避免驱动不匹配，请改用对应本地文件。");
        var m=new Manifest{Title="Sequoia 恢复环境 093-10615"};
        for(int i=36;i<b.Length-256;i+=36){var hash=new byte[32];Array.Copy(b,i+4,hash,0,32);m.Append(BitConverter.ToInt32(b,i),hash);}
        Util.Require(m.Total==Apple.RecoveryBytes,"恢复文件大小不一致。");return m;
    }
    public bool Matches(int index,byte[] data) {
        var c=Chunks[index];using(var sha=SHA256.Create())return data.Length>=c.Length && sha.ComputeHash(data,0,c.Length).SequenceEqual(c.Hash);
    }
    public void Verify(Stream file, Job job) {
        job.Poll();Util.Require(file.Length==Total,"文件大小不符，需要 "+Total+" 字节，实际 "+file.Length+"。");
        file.Position=0; byte[] buf=new byte[Chunks.Max(c=>c.Length)];
        if(Full)Apple.VerifyXar(file);
        using(var extra=SHA256.Create()){
            for(int i=0;i<Chunks.Count;i++){
                job.Tick((int)(Chunks[i].Start*100/Total),"校验 "+Title+"   "+(i+1)+" / "+Chunks.Count);
                int n=Chunks[i].Length;Util.ReadAll(file,buf,n);
                Util.Require(Matches(i,buf),"第 "+(i+1)+" / "+Chunks.Count+" 段 SHA-256 不符。自动下载可修复损坏段，手动导入请重新取得原文件。");
                if(extra!=null)extra.TransformBlock(buf,0,n,buf,0);
            }
            if(extra!=null) { extra.TransformFinalBlock(new byte[0],0,0);Util.Require(Util.Hex(extra.Hash)==(Full?Apple.FullSha:Apple.DmgSha),"文件整体 SHA-256 不符。"); }
        }
        Util.Require(file.Position==file.Length,"文件存在多余数据。"); file.Position=0;
        job.Say(100,Title+" · "+Chunks.Count+" 段 SHA-256 全部通过"+(Full?"，XAR 签名与整包 SHA-256 通过。":"，已核对 Apple 签名。"));
    }
 }
 internal static class Apple {
    public const string Version="macOS Sequoia 15.8.5（24H350）";
    public const long PackageBytes=15653327810L,RecoveryBytes=888615275L;
    public const string CatalogSha1="46cf10e6c3962c2a2fad3458d58fb3bc4192b7c0";
    public const string ManifestSha256="2853ecaf7cb2e40b3c3b49b3ae41ec3ca811eedb989a7142f0af2a74dd98ee8d";
    public const string PackageUrl="https://swcdn.apple.com/content/downloads/22/47/142-82567-A_VLNBW2YORC/8j0gj24j4tvu2yj5flu5uw1989rs4i4yjc/InstallAssistant.pkg";
    public const string RecoveryDigest="a8917a335e9628c2fdbb8b79aa1cbd1fbce3ddae60589d1fa39d86fda30ed07f";
    public const string FullSha="545eaf52ee93ba09f5a6be082736d8f92ee6cd65062fd7a471e1e4434125e4ad";
    public const string DmgSha="c9fff24b410ae134c6be17ebd4194e0ad3d73bb839a65f8d94c93a20fe97cd1e";
    // The catalog Digest is the SHA-1 of the compressed XAR TOC, NOT the whole file.
    // This path is intentionally version-specific. The full-file and all packet SHA-256s are also checked.
    public static void VerifyXar(Stream f) {
        f.Position=0;
        try {
            var header=Util.Bytes(f,28);
            Util.Require(Util.Hex(header)=="78617221001c000100000000000010e900000000000023bb00000001","XAR 头与 24H350 不一致。");
            var toc=Util.Bytes(f,4329);
            var hash=Util.Bytes(f,20);
            using(var h=SHA1.Create())Util.Require(Util.Hex(hash)==CatalogSha1 && h.ComputeHash(toc).SequenceEqual(hash),"Apple 目录与 XAR 目录摘要不符。");
            byte[] signature=Util.Bytes(f,256);
            XDocument doc;
            using(var z=new DeflateStream(new MemoryStream(toc,2,toc.Length-6,false),CompressionMode.Decompress))
            using(var r=XmlReader.Create(z,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=100000})) doc=XDocument.Load(r);
            var certs=doc.Descendants().Where(x=>x.Name.LocalName=="X509Certificate").Select(x=>Convert.FromBase64String(x.Value)).ToArray();
            string[] fingerprints={"e074d204ac2498e9dc904a7bc7ced8464119b79d05668028920583b1e896ebb4",
              "1299e9bfe776a29ff452f8c4f5e55f3b4dfd2934349dd1850b8274f35c71745c",
              "b0b1730ecbc7ff4505142c49f1295e6eda6bcaed7e2c68c5be91b5a11001f024"};
            Util.Require(certs.Select(Util.Sha).SequenceEqual(fingerprints),"Apple Software Update 证书链指纹不符。");
            using(var leaf=new X509Certificate2(certs[0]))
            using(var rsa=leaf.GetRSAPublicKey()){
                Util.Require(rsa!=null && rsa.VerifyHash(hash,signature,HashAlgorithmName.SHA1,RSASignaturePadding.Pkcs1),"Apple XAR 目录签名不匹配。");
            }
        }finally{f.Position=0;}
    }
    public const string FullFile="InstallAssistant.pkg", DmgFile="BaseSystem.dmg", ListFile="BaseSystem.chunklist";
    public const string RecoveryHost="https://osrecovery.apple.com/";
    public const string Board="Mac-937A206F2EE63C01";
    internal static byte[] Modulus(){return Util.Unhex(Encoding.ASCII.GetString(Util.Resource("PublicKey")).Trim());}
    public static Manifest Package(){return Manifest.Package(Util.Resource("Hashes"));}
    public static Manifest ReadCnk(string p) {
        Util.Require(File.Exists(p) && new FileInfo(p).Length<2048*1024,"请把同名 BaseSystem.chunklist 与 BaseSystem.dmg 放在一起。");
        return Manifest.Recovery(File.ReadAllBytes(p),Modulus());
    }
    static Apple() {
        ServicePointManager.DefaultConnectionLimit=12;ServicePointManager.Expect100Continue=false;
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
    }
    sealed class Link {public readonly string Pool=Util.Id();public string Url,Ticket; public Link(string u,string t){Url=u;Ticket=t;}}
    static HttpWebRequest Request(string url,string ticket,int timeout) {
        var uri=new Uri(url);
        bool ok=(uri.Scheme=="https" && (uri.Host=="osrecovery.apple.com"||uri.Host=="swcdn.apple.com")) ||
          ((uri.Scheme=="https" || uri.Scheme=="http") && uri.Host=="oscdn.apple.com");
        Util.Require(ok && uri.IsDefaultPort && uri.UserInfo=="" && uri.Fragment=="","Apple 返回了未授权的地址，已停止。");
        var req=(HttpWebRequest)WebRequest.Create(uri);req.Timeout=timeout;req.ReadWriteTimeout=timeout;
        req.UserAgent="InternetRecovery/1.0";req.AllowAutoRedirect=false;req.AutomaticDecompression=DecompressionMethods.None;
        req.Credentials=null;req.KeepAlive=true;
        req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        if(!String.IsNullOrEmpty(ticket)) {
            Util.Require(ticket.Length<6000 && ticket.All(c=>c>32 && c<127 && c!=';'),"服务票据格式有误。");
            req.Headers[HttpRequestHeader.Cookie]=ticket;
        }
        return req;
    }
    static byte[] Small(HttpWebRequest req,int limit,out string cookie,Job job) {
        job.Poll();
        using(job.Token.Register(()=>req.Abort()))
        using(var rsp=(HttpWebResponse)req.GetResponse()){
            Util.Require((int)rsp.StatusCode==200,"Apple 元数据请求状态异常，未跟随外部重定向。");
            cookie=rsp.Headers[HttpResponseHeader.SetCookie]??"";
            using(var s=rsp.GetResponseStream())using(var m=new MemoryStream()){
                var b=new byte[8192];int n;
                while((n=s.Read(b,0,b.Length))>0){job.Poll();Util.Require(m.Length+n<=limit,"服务器元数据过大。");m.Write(b,0,n);}return m.ToArray();
            }
        }
    }
    static Link RecoveryLink(Job job,out byte[] list) {
        string ck;
        Small(Request(RecoveryHost,null,25000),65536,out ck,job);
        var session=Regex.Match(ck,@"(?:^|[, ]+)(session=[^;, \r\n]+)",RegexOptions.IgnoreCase);
        Util.Require(session.Success,"Apple 未返回恢复会话，请重试或选择本地文件。");
        var req=Request(RecoveryHost+"InstallationPayload/RecoveryImage",session.Groups[1].Value,30000);
        req.Method="POST";req.ContentType="text/plain";
        string form="cid="+Util.Hex(Util.RandomBytes(8)).ToUpperInvariant()+"\nsn=00000000000000000\nbid="+Board+
          "\nk="+Util.Hex(Util.RandomBytes(32)).ToUpperInvariant()+"\nfg="+Util.Hex(Util.RandomBytes(32)).ToUpperInvariant()+"\nos=latest";
        byte[] b=Encoding.ASCII.GetBytes(form);req.ContentLength=b.Length;
        job.Poll();
        using(job.Token.Register(()=>req.Abort()))
        using(var stream=req.GetRequestStream())stream.Write(b,0,b.Length);
        byte[] response=Small(req,65536,out ck,job);
        var kv=new Dictionary<string,string>();
        foreach(var line in Util.Utf8.GetString(response).Split('\n')){
            int p=line.IndexOf(": ",StringComparison.Ordinal);if(p>0)kv[line.Substring(0,p)]=line.Substring(p+2).Trim();
        }
        Util.Require(new[]{"AU","CU","AT","CT","AP"}.All(k=>kv.ContainsKey(k) && kv[k]!="") && kv["AP"]=="093-10615","Apple 返回的恢复产品已变化。请使用核验过的 093-10615 本地镜像。");
        foreach(string k in new[]{"AU","CU"}){
            var uri=new Uri(kv[k]);Util.Require(uri.Host=="oscdn.apple.com" && Path.GetFileName(uri.AbsolutePath)==(k=="AU"?DmgFile:ListFile),"恢复资源地址异常。");
        }
        list=Small(Request(kv["CU"],"AssetToken="+kv["CT"],40000),2097152,out ck,job);
        return new Link(kv["AU"],"AssetToken="+kv["AT"]);
    }
    internal static void CheckRange(long pos,int n,long total,int status,string value,long length) {
        string expected="bytes "+pos+"-"+(pos+n-1)+"/"+total;
        Util.Require(status==206 && String.Equals(value,expected,StringComparison.OrdinalIgnoreCase) && (length==-1||length==n),"服务器未按请求返回指定区间。已保留有效片段，可换网络重试。");
    }
    internal delegate int RangeRead(long start,int count,byte[] dest,int offset);
    // Do not create fresh sessions to work around an access refusal or a rate limit.
    // Retry-After can be longer than an interactive operation; stop and keep progress.
    internal static bool RetryableStatus(int code,string delay){
        return String.IsNullOrWhiteSpace(delay)&&(code==408||code==500||code==502||code==503||code==504);
    }
    static bool Transient(WebException ex){
        var r=ex.Response as HttpWebResponse;
        if(r!=null){
            int code=(int)r.StatusCode;
            return RetryableStatus(code,r.Headers[HttpResponseHeader.RetryAfter]);
        }
        return ex.Status==WebExceptionStatus.ConnectFailure||ex.Status==WebExceptionStatus.NameResolutionFailure||
          ex.Status==WebExceptionStatus.ReceiveFailure||ex.Status==WebExceptionStatus.SendFailure||
          ex.Status==WebExceptionStatus.ConnectionClosed||ex.Status==WebExceptionStatus.Timeout||
          ex.Status==WebExceptionStatus.KeepAliveFailure||ex.Status==WebExceptionStatus.PipelineFailure;
    }
    // Only network errors are converted at the HTTP boundary. Validation and
    // target-identity errors must escape immediately, even during a retry.
    static int Receive(Link link,long total,long start,int len,byte[] data,int offset,Job job){
        int got=0;
        var req=Request(link.Url,link.Ticket,120000);
        req.AddRange(start,start+len-1);req.ConnectionGroupName=link.Pool;
        if(link.Ticket!=null){req.KeepAlive=false;req.Timeout=40000;req.ReadWriteTimeout=30000;}
        using(job.Token.Register(()=>req.Abort())){
            try{
                using(var rsp=(HttpWebResponse)req.GetResponse()){
                    CheckRange(start,len,total,(int)rsp.StatusCode,rsp.Headers[HttpResponseHeader.ContentRange],rsp.ContentLength);
                    using(var s=rsp.GetResponseStream()){
                        while(got<len){
                            job.Poll();
                            int n;try{n=s.Read(data,offset+got,Math.Min(131072,len-got));}
                            catch(IOException){job.Poll();return got;}
                            if(n==0)break;got+=n;
                        }
                        if(got==len)Util.Require(s.ReadByte()==-1,"返回分段超长。");
                    }
                }
                return got;
            }catch(WebException ex){
                bool retry=Transient(ex);if(ex.Response!=null)ex.Response.Close();
                job.Poll();if(!retry)throw;
                return got==len?0:got;
            }
        }
    }
    // Resume at the first unreceived byte, shrink the HTTP window, then
    // gradually restore throughput. Only the complete signed chunk is accepted.
    internal static void Transfer(Chunk c,long total,int window,byte[] data,Job job,RangeRead receive,Action<int> backoff,Func<bool> refresh=null){
        Util.Require(c!=null&&c.Length>0&&c.Length<=33554432&&c.Start>=0&&c.Start<=total-c.Length&&
            data!=null&&data.Length>=c.Length&&window>=65536&&window<=10485760,"分段参数无效。");
        int pos=0,limit=window,stalls=0,shorts=0;
        int renewed=0;
        while(pos<c.Length){
            job.Poll();
            int n=Math.Min(c.Length-pos,limit);
            int count=receive(c.Start+pos,n,data,pos);
            job.Poll();
            Util.Require(count>=0&&count<=n,"收到的分段长度无效。");
            pos+=count;
            if(count==n){limit=Math.Min(limit*2,window);stalls=0;continue;}
            Util.Require(++shorts<=48,"Apple 数据多次被截短。请保留进度，换网络或使用离线资料。");
            limit=Math.Max(65536,limit/2);
            if(count>0){stalls=0;continue;}
            if(++stalls>(renewed==2?3:4)){
                Util.Require(renewed<2&&refresh!=null,"Apple 服务持续没有返回分段。请保留进度，稍后继续或使用完整离线包。");
                Delay(job,backoff,renewed==0?6000:25000,(int)((long)pos*100/c.Length),"将重连并复核 Apple 来源");
                Util.Require(refresh(),"Apple 来源多次中断。已保留进度，请稍后重试或改用完整离线包。");
                job.Poll();renewed++;stalls=0;limit=Math.Min(renewed==1?1048576:65536,window);continue;
            }
            // The first MiB can be readable while the remaining body is temporarily
            // unavailable. Avoid hammering small ranges during a longer interruption.
            int pause=renewed==2?15000*(stalls+1):(renewed==1?1500:300)<<(stalls-1);
            Delay(job,backoff,pause,(int)((long)pos*100/c.Length),"Apple 暂无数据，等待续传");
        }
    }
    static void Delay(Job job,Action<int> backoff,int millis,int progress,string message){
        job.Poll();
        if(job.Progress==null){backoff(millis);job.Poll();return;}
        for(int left=millis;left>0;left-=1000){
            job.Tick(progress,message+"   "+((left+999)/1000)+" 秒，可取消。");
            backoff(Math.Min(left,1000));job.Poll();
        }
    }
    // All parallel reads of one product share the same verified generation.
    // If four transfers stall together, only one re-fetches the signed metadata.
    internal sealed class Sessions<T> where T:class {
        readonly object gate=new object();
        readonly Func<Job,T> reopen;
        T current;
        int left=2;Exception failed;
        public Sessions(T initial,Func<Job,T> next){current=initial;reopen=next;}
        internal T Snapshot(){lock(gate){if(failed!=null)throw failed;return current;}}
        internal bool Renew(ref T seen,Job job){
            lock(gate){
                job.Poll();
                if(failed!=null)throw failed;
                if(Object.ReferenceEquals(seen,current)){
                    if(left==0)return false;
                    left--;
                    // Validation, cancellation and target checks all precede publication.
                    try{
                        var next=reopen(job);job.Poll();
                        Util.Require(next!=null&&!Object.ReferenceEquals(next,current),"没有取得新的 Apple 来源。");
                        current=next;
                    }catch(Exception ex){failed=ex;throw;}
                }
                seen=current;return true;
            }
        }
    }
    static Reader Product(Link first,Func<Job,Link> renew,long total) {
        var group=new Sessions<Link>(first,renew);
        return (i,c,data,job)=>{
            var current=group.Snapshot();
            Transfer(c,total,10485760,data,job,
                (start,len,bytes,offset)=>Receive(current,total,start,len,bytes,offset,job),
                ms=>job.Token.WaitHandle.WaitOne(ms),()=>group.Renew(ref current,job));
        };
    }
    static Reader RecoveryReader(Job job,out byte[] raw,out Manifest plan){
        var link=RecoverySource(job,out raw);
        plan=Manifest.Recovery(raw,Modulus());
        return Product(link,j=>{
            byte[] replacement;
            var next=RecoverySource(j,out replacement);
            // This checks the exact fixed product, signature, total and every chunk descriptor.
            Manifest.Recovery(replacement,Modulus());return next;
        },RecoveryBytes);
    }
    static Link PackageLink(Job job){
        ConfirmPackage(job);
        return new Link(PackageUrl,null);
    }
    static T Metadata<T>(Func<T> get,Job job) {
        for(int attempt=0;;attempt++){
            job.Poll();try{return get();}
            catch(WebException e){
                bool retry=Transient(e);if(e.Response!=null)e.Response.Close();
                job.Poll();if(!retry||attempt>=2)throw;
                if(job.Token.WaitHandle.WaitOne(750<<attempt))job.Poll();
            }
        }
    }
    static Link RecoverySource(Job job,out byte[] list){
        byte[] raw=null;
        var link=Metadata(()=>RecoveryLink(job,out raw),job);list=raw;return link;
    }
    static void ConfirmPackage(Job job){
        var integrity=Metadata(()=>{string ck;return Small(Request(PackageUrl+".integrityDataV1",null,35000),2000000,out ck,job);},job);
        Util.Require(Util.Sha(integrity)==ManifestSha256,"Apple 完整包清单已经变化，没有写入。");
    }

    internal delegate void Reader(int index,Chunk c,byte[] buffer,Job job);
    internal static void Fetch(string file,Manifest plan,Reader read,Job job,int concurrency) {
        string partial=file+".part";
        Util.NoLink(file);Util.NoLink(partial);
        if(File.Exists(file)){
            try{using(var s=Util.Read(file))plan.Verify(s,job);return;}
            catch(InvalidDataException){
                // Never overwrite or truncate a completed file. Repair in a separate new cache.
                throw new InvalidDataException("缓存中已有同名文件且校验不通过，已原样保留。请选择新工作目录，或移走旧文件再重试。");
            }
        }
        long prior=File.Exists(partial)?new FileInfo(partial).Length:0;
        Util.Require(prior<=plan.Total,"缓存文件与当前版本不符。请更换工作目录。");
        Util.Space(file,plan.Total-prior+67108864);
        using(var dest=new FileStream(partial,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,131072,FileOptions.RandomAccess)){
            Util.RequirePrivate(dest);
            Fill(dest,plan,c=>prior>=c.Start+c.Length,read,job,concurrency,()=>dest.Flush(true));
        }
        job.Poll();File.Move(partial,file);
    }
    static void Fill(Stream dest,Manifest plan,Func<Chunk,bool> present,Reader read,Job job,int concurrency,Action flush){
        object sync=new object();long done=0;var timer=System.Diagnostics.Stopwatch.StartNew();
            var missing=new List<int>();
            byte[] check=new byte[plan.Chunks.Max(c=>c.Length)];
            for(int i=0;i<plan.Chunks.Count;i++){
                job.Poll();Chunk c=plan.Chunks[i];
                if(present(c)){
                    dest.Position=c.Start;Util.ReadAll(dest,check,c.Length);
                    if(plan.Matches(i,check)){done+=c.Length;continue;}
                }
                missing.Add(i);
                job.Tick((int)(done*80/plan.Total),"检查本地断点   "+(i+1)+" / "+plan.Chunks.Count);
            }
            long reused=done;job.Say((int)(done*80/plan.Total),plan.Title+" · 复用 "+Util.Size(reused)+"，需下载 "+missing.Count+" 段。");
            var opts=new ParallelOptions{MaxDegreeOfParallelism=concurrency,CancellationToken=job.Token};
            try{
                Parallel.ForEach<int,byte[]>(missing,opts,()=>new byte[check.Length],(i,loop,buffer)=>{
                    var c=plan.Chunks[i];
                    var partJob=new Job{Token=job.Token,Guard=job.Guard,Progress=(unused,message)=>{
                        lock(sync)job.Tick((int)(done*80/plan.Total),message);
                    }};
                    for(int t=0;;t++) {
                        job.Poll();if(loop.IsExceptional||loop.IsStopped)return buffer;
                        // Transport has its own bounded retry policy. Never retry a bad
                        // range, refused source, signature failure or a changed target here.
                        read(i,c,buffer,partJob);job.Poll();
                        if(plan.Matches(i,buffer))break;
                        Util.Require(t<2,"下载段 "+(i+1)+" 内容校验失败。已保留此前通过的分段。");
                        lock(sync)job.Say((int)(done*80/plan.Total),"分段 "+(i+1)+" 内容不符，丢弃该段并重读 "+(t+1)+" / 2。");
                        if(job.Token.WaitHandle.WaitOne(700<<t))job.Poll();
                    }
                    lock(sync){
                        job.Poll();dest.Position=c.Start;dest.Write(buffer,0,c.Length);done+=c.Length;
                        dest.Flush();
                        double speed=(done-reused)/Math.Max(1.0,timer.Elapsed.TotalSeconds);
                        job.Tick((int)(done*80/plan.Total),plan.Title+"  "+Util.Size(done)+" / "+Util.Size(plan.Total)+"   "+Util.Size((long)speed)+"/s");
                    }
                    return buffer;
                },b=>{});
            }catch(AggregateException ex){job.Poll();throw ex.Flatten().InnerExceptions[0];}
            flush();plan.Verify(dest,job.Range(80,100));
    }
#if !N24_BOOTSTRAP
    internal static void FillPieces(PieceStream dest,Reader source,Job job,int workers){
        Fill(dest,Package(),dest.Present,source,job,workers,dest.Sync);
    }
#endif
    // Delay access to the network until a missing or damaged chunk is discovered.
    // Lazy publishes the same success or exception to all callers of this attempt.
    static Reader OnDemand(Func<Job,Reader> connect,Job job){
        var first=new Lazy<Reader>(()=>connect(job),LazyThreadSafetyMode.ExecutionAndPublication);
        return (i,c,b,j)=>{j.Poll();first.Value(i,c,b,j);};
    }
    internal static Reader OfficialReader(Job job){
        return Product(PackageLink(job),PackageLink,PackageBytes);
    }
#if !N24_BOOTSTRAP
    public static void AcquirePieces(PieceStream dest,Job job){
        // No network is needed when all chunks already validate. The first missing
        // chunk obtains the official integrity document, exactly once per attempt.
        FillPieces(dest,OnDemand(OfficialReader,job),job,5);
    }
#else
    // A signed manifest plus a real, verified range from each server. A probe is
    // not a substitute for verifying all 1,493 + 85 chunks during the transfer.
    internal static long Probe(Job job) {
        job.Say(0,"Apple 恢复服务   ·   签名清单及首段");
        byte[] raw;
        Manifest r;var reader=RecoveryReader(job,out raw,out r);
        var first=r.Chunks[0];
        var data=new byte[first.Length];
        reader(0,first,data,job.Range(0,43));
        Util.Require(r.Matches(0,data),"Apple 恢复首段与固定清单不符。");
        job.Say(45,"Apple 完整安装包   ·   核验清单和下载区间");
        var p=Package();int last=p.Chunks.Count-1;var tail=p.Chunks[last];
        data=new byte[tail.Length];OfficialReader(job)(last,tail,data,job.Range(45,98));
        Util.Require(p.Matches(last,data),"完整安装包的远端分段不匹配。");
        job.Say(100,"已核对两个 Apple 来源与抽样片段。下载中将逐段复核。");
        return first.Length+tail.Length;
    }
#endif
    public static void Acquire(string root,bool full,Job job) {
        Util.CheckDir(root);Directory.CreateDirectory(root);
        string list=Path.Combine(root,ListFile),dmg=Path.Combine(root,DmgFile);
        Job recovery=job.Range(0,full?7:100);
        if(File.Exists(list)){
            var plan=ReadCnk(list);
            var reader=OnDemand(j=>{byte[] b;Manifest restored;return RecoveryReader(j,out b,out restored);},recovery);
            Fetch(dmg,plan,reader,recovery,2);
        }else{
            recovery.Say(0,"连接 Apple 恢复服务，获取签名分段清单。");
            byte[] raw;Manifest plan;var reader=RecoveryReader(job,out raw,out plan);
            Util.Save(list,raw);
            recovery.Say(0,"恢复清单签名有效，开始接收 "+Util.Size(plan.Total)+"。");
            Fetch(dmg,plan,reader,recovery,2);
        }
        if(!full)return;
        var m=Package();string target=Path.Combine(root,FullFile);var packJob=job.Range(7,100);
        // An entirely downloaded .part can be committed locally even if the network is down.
        Fetch(target,m,OnDemand(OfficialReader,packJob),packJob,5);
    }
 }
}
