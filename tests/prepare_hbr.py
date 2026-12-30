"""Windows offline compatibility lab for pinned HackbookRadeon 0.2.2.
Reads user-supplied Apple KCs as data only. No native Apple code is executed.
Inspired by the upstream BSD-3-Clause tests and Mach-O layout (see notices).
"""
import hashlib,pathlib,struct,sys,zipfile,shutil,os
from pathlib import Path
project=Path(__file__).resolve().parents[1]
binding=Path(os.environ.get('N24_LAB',project)).resolve()
if not __debug__:raise SystemExit('Do not use python -O')
out=Path(sys.argv[1]).resolve()
out.mkdir(exist_ok=True,parents=True)
if len(sys.argv)!=4:raise SystemExit('prepare_hbr.py OUTPUT RECOVERY_KC SYSTEM_KC')
def readcheck(path,digest):
 data=Path(path).read_bytes()
 if hashlib.sha256(data).hexdigest()!=digest:raise ValueError('Wrong build: '+Path(path).name)
 return data
def readstr(b,p):
 assert 0<=p<len(b)
 return b[p:b.index(b'\0',p)].decode('ascii')
def cmds(b,i=0):
 assert b[i:i+4]==b'\xcf\xfa\xed\xfe'
 pos=i+32
 n,maximum=struct.unpack_from('<II',b,i+16)
 assert n<20000 and maximum<0x2000000
 for _ in range(n):
  k,l=struct.unpack_from('<II',b,pos)
  assert l>=8 and pos+l<=len(b)
  yield k,pos
  pos+=l
def symbols(b,i=0):
 for k,pos in cmds(b,i):
  if k!=2:continue
  p,c,s,n=struct.unpack_from('<IIII',b,pos+8)
  assert p+c*16<=len(b) and s+n<=len(b)
  for j in range(c):
   name,t,sect,_,val=struct.unpack_from('<IBBHQ',b,p+16*j)
   if t&0xe==0xe and name<n:yield readstr(b,s+name),val
def tables():
 raw=(binding/'data/Kexts/HackbookRadeon.kext/Contents/MacOS/HackbookRadeon').read_bytes()
 if len(raw)!=3466360 or hashlib.sha256(raw).hexdigest()!='f629656beae2e4cd555edbb6fa6a1010b0d35772651763f47488d65c05edc58d':raise ValueError('Wrong release')
 sym=dict(symbols(raw))
 lines=['#pragma once','#include <stdint.h>','alignas(4096) unsigned char releaseData[3466360] {};','struct Part {const char *name;const uint8_t *data;uint32_t size;const char *version;uint32_t number,feature;bool versioned;};','struct Security {const char *name;const uint8_t *data;uint32_t size;};']
 for chip in [22,24]:
  prefix='__ZN6navi'+str(chip)+'L13'
  start=sym[prefix+'graphicsPartsE'];end=sym[prefix+'securityPartsE']
  assert 0<end-start<=16*48 and (end-start)%48==0
  lines+=['namespace navi'+str(chip)+' {','const Part graphicsParts[] {']
  for at in range(start,end,48):
   name,ofs,leng,ver,num,feat,has=struct.unpack_from('<QQI4xQII?',raw,at)
   assert ofs%4096==0 and 0<leng<=len(raw)-ofs
   key=readstr(raw,name)
   assert key.replace('_','').isalnum() and sym['_firmware%d_%s'%(chip,key)]==ofs
   v=('"'+readstr(raw,ver)+'"') if ver else 'nullptr'
   lines+=['{"%s",releaseData+%d,%d,%s,%d,%d,%d},'%(key,ofs,leng,v,num,feat,has)]
  lines+=['};','const Security securityParts[] {']
  for at in range(end,end+96,24):
   name,ofs,leng=struct.unpack_from('<QQI',raw,at)
   assert ofs%4096==0 and 0<leng<=len(raw)-ofs
   key=readstr(raw,name);assert key.replace('_','').replace('.','').isalnum()
   lines+=['{"%s",releaseData+%d,%d},'%(key,ofs,leng)]
  print('Navi',chip,'release descriptors:',(end-start)//48,'graphics & power + 4 firmware entries')
  lines+=['};','}']
 (out/'firmware.hpp').write_text('\n'.join(lines)+'\n',encoding='ascii')
 (out/'package.bin').write_bytes(raw)
def kc(path,name,digest):
 data=readcheck(path,digest)
 sel={'com.apple.kext.AMDRadeonX6000Framebuffer':'D','com.apple.driver.AppleGraphicsDevicePolicy':'P'}
 if name=='system':sel.update({'com.apple.kext.AMDRadeonX6000HWLibs':'L','com.apple.kext.AMDRadeonX6000':'G'})
 picks={}
 for k,p in cmds(data):
  if k!=0x80000035:continue
  at,st=struct.unpack_from('<QI',data,p+16)
  identifier=readstr(data,p+st)
  if identifier in sel:picks[sel[identifier]]=at
 if len(picks)!=len(sel):raise ValueError(picks)
 (out/(name+'.kc')).write_bytes(data)
 with (out/(name+'.map')).open('w',encoding='ascii') as f:
  for label,start in picks.items():
   rows=dict(symbols(data,start))
   print(name,label,len(rows),'symbols',hex(min(rows.values())),hex(max(rows.values())))
   f.write('K %s %x\n'%(label,start))
   if label=='P':
    for k,p in cmds(data,start):
     if k==0x19 and readstr(data,p+8)=='__TEXT':
      va,sz=struct.unpack_from('<QQ',data,p+24)
      f.write('T %s %x %x\n'%(label,va,va+sz))
   for key,val in rows.items():
    if not any(c.isspace() for c in key):f.write('S %s %x %s\n'%(label,val,key))
z=zipfile.ZipFile(binding/'upstream/HackbookRadeon-0.2.2-source.zip')
if hashlib.sha256(Path(z.filename).read_bytes()).hexdigest()!='b9d3eb1a8ebabc2a6a515704269abd5c0e472990a1dc975ac852892a8acb1eb2':raise ValueError('source mismatch')
assert z.comment.decode()=='2e3ee15a991ca1a829f873405604401ff1d8591a'
for a in z.namelist():
 if '/kext/' not in a or a.endswith('/'):continue
 q=a.split('/kext/')[1]
 if q not in ('driver.cpp','start_values.hpp') and not (q.startswith('test/') and q.endswith(('.hpp','.h'))):continue
 p=out/q
 assert p.resolve().is_relative_to(out)
 p.parent.mkdir(parents=True,exist_ok=True)
 source=z.read(a)
 if q=='driver.cpp':
  # The Windows test CRT uses 32-bit long and 64-bit size_t. Change
  # the mock logger format only. The pinned production kext is untouched.
  old=b'LOG("%lu changes made", count);'
  assert source.count(old)==1
  source=source.replace(old,b'LOG("%zu changes made", count);')
 p.write_bytes(source)
shutil.copyfile(project/'tests/HbrReadOnly.cpp',out/'HbrReadOnly.cpp')
tables()
kc(sys.argv[2],'recovery','6f6993924597bf4723af0da0b38eb46e43cf27dcf0031fbadf09b8d027f2681d')
kc(sys.argv[3],'system','59c3b9ccd5e332f525a2c6d19e793f734517d44d220f3f64b1648b7cf4e5e2ac')
