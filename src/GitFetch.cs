using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Net;
using System.Net.Cache;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;

namespace TwinBoot {
 internal static class GitFetch {
    static bool Accept(Uri u) {
        return u.Scheme=="https" && u.IsDefaultPort && String.IsNullOrEmpty(u.UserInfo) &&
            (u.Host=="github.com"||u.Host=="api.github.com"||u.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase));
    }
    static HttpWebResponse Connect(string url,long offset,bool raw,Job j){
        Uri u=new Uri(url);
        for(int step=0;step<6;step++){
            j.Poll();Util.Require(Accept(u),"下载地址必须是 GitHub 官方 HTTPS。");
            var req=(HttpWebRequest)WebRequest.Create(u);
            req.Method="GET";req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.KeepAlive=true;
            req.UserAgent="Navi24-TwinBoot/1.7";
            req.Timeout=23000;req.ReadWriteTimeout=42000;
            req.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            req.Accept=raw&&u.Host=="api.github.com"?"application/vnd.github.raw+json":"application/octet-stream";
            if(offset>0)req.AddRange(offset);
            HttpWebResponse rsp;
            using(j.Token.Register(()=>req.Abort()))rsp=(HttpWebResponse)req.GetResponse();
            int status=(int)rsp.StatusCode;
            if(status==200||status==206)return rsp;
            var next=rsp.Headers["Location"];rsp.Dispose();
            Util.Require((status==302||status==301||status==307||status==308||status==303)&&!String.IsNullOrEmpty(next),"GitHub 返回异常的下载响应。");
            u=new Uri(u,next);
        }
        throw new InvalidDataException("重定向次数过多，请检查 GitHub 连接。");
    }
    // Used only for a bounded, pinned runtime or driver archive. Never writes a staging file.
    internal static byte[] Memory(string title,string[] urls,long size,string hash,bool raw,Job j){
        Util.Require(size>0&&size<=33554432&&hash.Length==64&&urls!=null&&urls.Length>0,"下载清单有误。");
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        string last="";int retry=0;
        foreach(var url in urls.Concat(urls)){
            j.Poll();byte[] data=new byte[checked((int)size)];
            try{
                using(var rsp=Connect(url,0,raw,j))
                using(j.Token.Register(()=>{try{rsp.Close();}catch{}}))
                using(var stream=rsp.GetResponseStream()){
                    Util.Require(rsp.ContentLength==size||rsp.ContentLength==-1,"附件长度与固定版本不符。");
                    if(rsp.StatusCode==HttpStatusCode.PartialContent)
                        Util.Require(rsp.Headers["Content-Range"]=="bytes 0-"+(size-1)+"/"+size,"附件范围有误。");
                    int pos=0;
                    while(pos<size){
                        j.Poll();int k=stream.Read(data,pos,Math.Min(131072,data.Length-pos));
                        if(k==0)throw new EndOfStreamException("附件未传完。");
                        pos+=k;j.Tick((int)(pos*99L/size),title+"   "+Util.Size(pos)+" / "+Util.Size(size));
                    }
                    Util.Require(stream.ReadByte()==-1&&Util.Sha(data)==hash,title+" 内容校验不符。");
                    j.Say(100,title+" 已核验。");return data;
                }
            }catch(Exception e){
                j.Poll();
                if(!(e is WebException||e is IOException||e is InvalidDataException))throw;
                last=Util.SafeError(e);if(++retry<urls.Length*2&&j.Token.WaitHandle.WaitOne(400*retry))j.Poll();
            }
        }
        throw new InvalidDataException("无法取得 "+title+"。"+last+" 可以使用完整离线包。");
    }
    public static string FilePath(string folder,string digest){return Path.Combine(folder,digest+".blob");}
    static void Quarantine(string file){
        Util.NoLink(file);
        File.Move(file,file+".bad-"+Util.Id().Substring(0,6));
    }
    public static string Download(string folder,string title,string[] urls,long size,string hash,bool raw,Job j) {
        Util.CheckDir(folder);Directory.CreateDirectory(folder);
        Util.Require(size>0&&size<=134217728&&hash.Length==64&&Util.Unhex(hash).Length==32&&urls.Length>0,"无效的组件版本清单。");
        string done=FilePath(folder,hash),tmp=done+".part";
        Util.NoLink(done);Util.NoLink(tmp);
        if(File.Exists(done)){
            if(new FileInfo(done).Length==size&&Util.ShaFile(done)==hash){
                j.Say(100,title+" · 复用本地已验证文件。");return done;
            }
            Quarantine(done);j.Say(0,title+" · 保留校验异常的旧文件，重新下载。");
        }
        Util.Space(folder,size+2*1048576);
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        string last="";int noProgress=0,passes=0;
        while(noProgress<6 && passes<32){
            j.Poll();long start=File.Exists(tmp)?new FileInfo(tmp).Length:0;
            if(start>size){Quarantine(tmp);start=0;}
            if(start==size){
                if(Util.ShaFile(tmp)==hash){File.Move(tmp,done);j.Say(100,title+" · 下载与 SHA-256 校验通过。");return done;}
                Quarantine(tmp);noProgress++;last="内容校验失败";continue;
            }
            string url=urls[passes%urls.Length];
            int num=++passes;
            try{
                j.Say((int)(100*start/size),title+" · "+(start>0?"从 "+Util.Size(start)+" 续传":"从 GitHub 获取 "+Util.Size(size))+(num>1?"，第 "+num+" 次连接。":"。"));
                using(var rsp=Connect(url,start,raw,j)){
                    if(rsp.StatusCode==HttpStatusCode.OK && start>0){
                        // Some endpoints do not implement Range. Keep the existing partial until a full response is known.
                        Util.Require(rsp.ContentLength<0||rsp.ContentLength==size,"服务端文件长度不符。");
                        Quarantine(tmp);start=0;
                    }
                    if(rsp.StatusCode==HttpStatusCode.PartialContent){
                        string cr=rsp.Headers["Content-Range"]??"";
                        Util.Require(cr=="bytes "+start+"-"+(size-1)+"/"+size,"GitHub 分段偏移不符。");
                    }
                    Util.Require(rsp.ContentLength<0||rsp.ContentLength==size-start,"组件长度与锁定版本不符。");
                    using(var s=rsp.GetResponseStream())
                    using(j.Token.Register(()=>{try{rsp.Close();}catch{}}))
                    using(var output=new FileStream(tmp,start==0?FileMode.CreateNew:FileMode.Open,FileAccess.Write,FileShare.None,131072)){
                        Util.RequirePrivate(output);
                        Util.Require(output.Length==start,"下载期间临时文件已变化。");
                        output.Position=start;
                        var sw=Stopwatch.StartNew();var b=new byte[131072];long n=start;
                        while(n<size){
                            j.Poll();
                            int read=s.Read(b,0,(int)Math.Min(size-n,b.Length));if(read==0)break;
                            output.Write(b,0,read);n+=read;
                            j.Tick((int)(n*100/size),title+"   "+Util.Size(n)+" / "+Util.Size(size)+"    "+Util.Size((n-start)*1000/Math.Max(1,sw.ElapsedMilliseconds))+"/s");
                        }
                        output.Flush(true);
                    }
                }
            }catch(WebException ex){
                j.Poll();last=Util.SafeError(ex);if(ex.Response!=null)ex.Response.Close();
            }catch(IOException ex){j.Poll();last=Util.SafeError(ex);}
            catch(InvalidDataException ex){last=Util.SafeError(ex);}
            long now=File.Exists(tmp)?new FileInfo(tmp).Length:0;
            if(now<=start)noProgress++;else noProgress=0;
            if(now<size)j.Token.WaitHandle.WaitOne(Math.Min(5500,700+800*noProgress));
        }
        throw new InvalidDataException(title+" 无法完成。"+last+" 已保留进度，可重新点击继续。");
    }
 }
}
