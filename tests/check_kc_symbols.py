"""Read-only inventory of x86_64 Mach-O references. Not a runtime linker test."""
from pathlib import Path
import os
import sys,struct,hashlib,plistlib,zipfile
def u32(b,q):return struct.unpack_from('<I',b,q)[0]
def cstring(b,q):
 j=b.find(b'\0',q,q+16384)
 if j<0:raise ValueError('string table bounds')
 return b[q:j]
def commands(d,at=0):
 if d[at:at+4]!=b'\xcf\xfa\xed\xfe':raise ValueError('Mach-O expected')
 p=at+32
 for i in range(u32(d,at+16)):
  typ=u32(d,p);count=u32(d,p+4)
  if count<8 or p+count>len(d):raise ValueError('load command')
  yield typ,p
  p+=count
def lists(d,pos=0,imports=False):
 for t,p in commands(d,pos):
  if t!=2:continue
  off,num,ss,size=struct.unpack_from('<4I',d,p+8)
  if num*16+off>len(d) or ss+size>len(d):raise ValueError('LC_SYMTAB')
  for k in range(off,off+16*num,16):
   st,flag,sect,desc,addr=struct.unpack_from('<IBBHQ',d,k)
   if flag&0xe0 or not st or st>=size:continue
   if imports:
    if flag&0xe or not flag&1:continue
   elif not flag&14:continue
   yield cstring(d,ss+st)
def inspect(root,files):
 names=set();ids=set()
 for name,digest in files:
  data=name.read_bytes()
  if digest and hashlib.sha256(data).hexdigest()!=digest:raise ValueError('different KC')
  for t,p in commands(data):
   if t==0x80000035:
    at,oid=struct.unpack_from('<QI',data,p+16)
    ids.add(cstring(data,p+oid).decode('ascii'));names.update(lists(data,at))
  print(name.name,len(ids),'cumulative bundles,',len(names),'defined symbol names')
 providers={}
 for p in sorted(root.glob('*.kext/Contents/Info.plist'),key=lambda v:(v.parts[-3]!='Lilu.kext',v.name,str(v))):
  info=plistlib.loads(p.read_bytes())
  if 'CFBundleExecutable' not in info:continue
  raw=(p.parent/'MacOS'/info['CFBundleExecutable']).read_bytes()
  if raw[:4]==b'\xca\xfe\xba\xbe':
   for i in range(struct.unpack_from('>I',raw,4)[0]):
    cpu,sub,off,n,align=struct.unpack_from('>5I',raw,8+20*i)
    if cpu==0x01000007:raw=raw[off:off+n];break
  und=set(lists(raw,0,True))
  missing=und-names
  providers[info['CFBundleIdentifier']]=set(lists(raw))
  nonapple=[x for x in info['OSBundleLibraries'] if not x.startswith('com.apple.')]
  for lib in nonapple:missing-=providers.get(lib,set())
  reserved={x for x in missing if b'_RESERVED' in x}
  missing=sorted(missing-reserved)
  absent=[x for x in info['OSBundleLibraries'] if x.startswith('com.apple.') and x not in ids and not x.startswith(('com.apple.kpi.','com.apple.kernel.'))]
  print(info['CFBundleExecutable'],len(und),'references,',len(missing),'unmatched non-reserved names,',len(reserved),'unmatched ABI reserved slots, external providers:',','.join(nonapple) or '-', 'absent Apple IDs:',','.join(absent) or '-')
  if missing:print('  examples',', '.join(m.decode('ascii','replace')[:79] for m in missing[:3]))
 print('KPI/legacy kernel pseudo-bundles are excluded from the bundle count. Reserved vtable slots are reported separately. Static symbol presence alone does not prove export visibility, kext admission, ABI, kernel linking or hardware operation.')
if __name__=='__main__':
 folder=Path(sys.argv[1])
 inspect(Path(os.environ.get('N24_LAB',Path(__file__).resolve().parents[1])).resolve()/'data/Kexts',[(folder/'OS-Boot.kc','6e7585bbb5878c2875f6d93e3d9e99c1c669f0ac568e0bf021dbc74dd6e15bd2'),(folder/'OS-SystemKernelExtensions.kc','59c3b9ccd5e332f525a2c6d19e793f734517d44d220f3f64b1648b7cf4e5e2ac')])
