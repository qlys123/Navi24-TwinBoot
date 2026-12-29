import io, struct, plistlib, pathlib, zipfile,sys,re,os

def u16(d,i):return struct.unpack_from('>H',d,i)[0]
def u32(d,i):return struct.unpack_from('>I',d,i)[0]
def u64(d,i):return struct.unpack_from('>Q',d,i)[0]
class Span(io.RawIOBase):
 def __init__(self,file,spans,size): self.file=file;self.spans=spans;self.size=size;self.at=0
 def readable(self):return True
 def seekable(self):return True
 def seek(self,pos,mode=0):
  self.at=(0 if mode==0 else (self.at if mode==1 else self.size))+pos
  if self.at<0:raise ValueError(self.at)
  return self.at
 def tell(self):return self.at
 def readat(self,pos,n):self.seek(pos);return self.read(n)
 def read(self,n=-1):
  end=min(self.at+n,self.size) if n>=0 else self.size
  acc=[]
  for start,length,off in self.spans:
   if self.at>=end:break
   if start<=self.at<start+length:
    m=min(end-self.at,start+length-self.at)
    if off is None:acc.append(bytes(m))
    else:self.file.seek(off+self.at-start);acc.append(self.file.read(m))
    if len(acc[-1])!=m:raise ValueError('truncated')
    self.at+=m
  if self.at<end:raise ValueError('overflow extents '+str(self.at))
  return b''.join(acc)
def pkg(path):
 f=pathlib.Path(path).open('rb')
 f.seek(-512,2);tr=f.read(512);assert tr[:4]==b'koly'
 f.seek(u64(tr,216));p=plistlib.loads(f.read(u64(tr,224)))
 b=next(a['Data'] for a in p['resource-fork']['blkx'] if 'Apple_HFS' in a['Name'])
 fork=u64(tr,24)+u64(b,24);spans=[]
 for i in range(u32(b,200)):
  t,_,s,c,o,n=struct.unpack_from('>IIQQQQ',b,204+i*40)
  if t in (0,2,1):spans.append((s*512,c*512,fork+o if t==1 else None))
  elif t not in (0xffffffff,0x7ffffffe):raise ValueError(t)
 h=Span(f,spans,u64(b,16)*512)
 vh=h.readat(1024,512);assert vh[:2]==b'H+'
 bs=u32(vh,40)
 def extent(b,off):
  a=[];n=0
  for i in range(8):
   start,count=struct.unpack_from('>II',b,off+16+i*8)
   if count:a.append((n,bs*count,start*bs));n+=bs*count
  return Span(h,a,u64(b,off))
 cat=extent(vh,272);hdr=cat.read(100);ns=u16(hdr,32);first=u32(hdr,24)
 names={};files={}
 while first:
  leaf=cat.readat(first*ns,ns);first=u32(leaf,0)
  for j in range(u16(leaf,10)):
   off=u16(leaf,ns-(j+1)*2);v=off+2+u16(leaf,off)
   typ=u16(leaf,v)
   if typ not in (1,2):continue
   name=leaf[off+8:off+8+u16(leaf,off+6)*2].decode('utf-16be',errors='replace')
   par=u32(leaf,off+2);key=u32(leaf,v+8);names[key]=(par,name)
   if typ==2:files[key]=extent(leaf,v+88)
 def path(i):
  p=[]
  for _ in range(32):
   if i not in names:break
   i,x=names[i];p.append(x)
  return '/'.join(reversed(p))
 return {path(k):f for k,f in files.items()}
