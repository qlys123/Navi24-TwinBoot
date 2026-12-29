from shared import *
import hashlib,lzma
if len(sys.argv)!=3:raise SystemExit('extractkc.py INSTALLASSISTANT.PKG NEW_TEMP_DIRECTORY')
if not __debug__:raise SystemExit('Run Python without -O.')
original=pathlib.Path(sys.argv[1]).resolve()
root=pathlib.Path(sys.argv[2]).resolve()
root.mkdir(parents=True,exist_ok=False)
with original.open('rb') as fp:
 if hashlib.file_digest(fp,'sha256').hexdigest()!='545eaf52ee93ba09f5a6be082736d8f92ee6cd65062fd7a471e1e4434125e4ad':raise SystemExit('Need verified 24H350 package')

def get_kc():
 f=next(v for v in pkg(original).values() if v.size>10000000000)
 z=zipfile.ZipFile(f)
 saved=['System/Library/KernelCollections/SystemKernelExtensions.kc']
 boot=z.read('AssetData/boot/System/Library/KernelCollections/BootKernelExtensions.kc')
 print('boot',len(boot),hashlib.sha256(boot).hexdigest(),flush=True)
 (root/'OS-Boot.kc').write_bytes(boot)
 def entry(n):
  path=f'AssetData/payloadv2/payload.{n:03}'
  # Access only chunks at requested YAA offsets; never execute anything from the package.
  a=z.getinfo(path);assert a.compress_type==0
  head=f.readat(a.header_offset,30);p=a.header_offset+30+sum(struct.unpack_from('<HH',head,26))
  assert f.readat(p,4)==b'pbzx';block=u64(f.readat(p+4,8),0)
  q=12;chunks=[]
  while q<a.file_size:
   sz,cl=struct.unpack('>QQ',f.readat(p+q,16));q+=16
   assert 0<sz<=block and cl<=block+65536 and q+cl<=a.file_size
   chunks.append((p+q,cl,sz));q+=cl
  assert q==a.file_size
  class Reader:
   ci=-1
   def raw(self,i):
    if i!=self.ci:
     at,ln,un=chunks[i]
     b=f.readat(at,ln)
     if ln!=un:b=lzma.decompress(b)
     assert len(b)==un
     self.b=b;self.ci=i
    return self.b
   def read(self,start,n):
    d=[]
    while n>0:
     i,b=divmod(start,block);part=self.raw(i)[b:b+n]
     assert len(part)>0
     d.append(part);n-=len(part);start+=len(part)
    return b''.join(d)
  reader=Reader()
  total=sum(t[2] for t in chunks);pos=0;count=0
  while pos<total:
   header=reader.read(pos,6)
   if header[:4]!=b'YAA1': raise ValueError((n,count,pos,header))
   size=struct.unpack_from('<H',header,4)[0];assert 6<=size<=8192
   head=reader.read(pos,size);ptr=6;pos+=size;props={}
   while ptr<len(head):
    name=head[ptr:ptr+3];t=head[ptr+3:ptr+4];ptr+=4
    if t==b'P':
     l=int.from_bytes(head[ptr:ptr+2],'little');ptr+=2;props[name]=head[ptr:ptr+l].decode('utf-8','replace')
    else:
     l={b'1':1,b'2':2,b'4':4,b'8':8,b'S':8,b'T':12,b'A':2,b'B':4,b'C':8,b'H':32,b'F':32,b'G':20,b'J':48,b'K':64}.get(t)
     if l==None:raise ValueError((name,t,head[:250]))
     props[name]=int.from_bytes(head[ptr:ptr+l],'little')
    ptr+=l
   name=props.get(b'PAT','').lstrip('./');length=props.get(b'DAT',0)
   if name in saved and length>0:
    assert length<850000000
    data=reader.read(pos,length)
    target='OS-'+name.split('/')[-1] if not name.endswith('Info.plist') else 'OS-'+name.split('/')[-3]+'.plist'
    (root/target).write_bytes(data)
    print('found',n,target,length,hashlib.sha256(data).hexdigest(),flush=True)
   if name.endswith('/SystemKernelExtensions.kc') or name.endswith('.kc') and length>10000000:print('KC',n,name,length,flush=True)
   pos+=length+props.get(b'XAT',0)+props.get(b'YEC',0)+props.get(b'ACL',0);count+=1
  print('ok',n,count,total,flush=True)
 for fdata in z.infolist():
  # 24H350 stores SystemKernelExtensions.kc in asset segment 005.
  if fdata.filename!='AssetData/payloadv2/payload.005' or fdata.compress_type!=0:continue
  n=int(fdata.filename[-3:])
  if f.readat(fdata.header_offset+30+sum(struct.unpack_from('<HH',f.readat(fdata.header_offset,30),26)),4)!=b'pbzx':continue
  entry(n)
  if (root/'OS-SystemKernelExtensions.kc').exists():break
 for name,digest in [('OS-SystemKernelExtensions.kc','59c3b9ccd5e332f525a2c6d19e793f734517d44d220f3f64b1648b7cf4e5e2ac'),('OS-Boot.kc','6e7585bbb5878c2875f6d93e3d9e99c1c669f0ac568e0bf021dbc74dd6e15bd2')]:
  with (root/name).open('rb') as fp:
   if hashlib.file_digest(fp,'sha256').hexdigest()!=digest:raise ValueError(name)
 print('PASS verified two local 24H350 collections. Never publish the working files.')
if __name__=='__main__':get_kc()
