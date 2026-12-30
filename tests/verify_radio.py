"""Verify exact USB personality, firmware payloads, and declared dependencies."""
from pathlib import Path
import os
import struct,plistlib,zipfile,hashlib,zlib
root=Path(os.environ.get('N24_LAB',Path(__file__).resolve().parents[1])).resolve()
def check(t,m):
 if not t:raise ValueError(m)
def read(k):
 d=root/'data/Kexts'/(k+'.kext')/'Contents'
 p=plistlib.loads((d/'Info.plist').read_bytes())
 check(p['CFBundleExecutable']==k,'executable')
 b=(d/'MacOS'/k).read_bytes()
 core=b
 if b[:4]==b'\xca\xfe\xba\xbe':
  for i in range(struct.unpack_from('>I',b,4)[0]):
   arch,sub,off,n,align=struct.unpack_from('>5I',b,8+20*i)
   if arch==0x01000007:core=b[off:off+n]
 check(core[:8]==b'\xcf\xfa\xed\xfe\x07\x00\x00\x01','Mach-O x86_64')
 print(k,p['CFBundleVersion'],'SHA256',hashlib.sha256(b).hexdigest())
 return p,b
seen=set()
for name in ['Lilu','RealtekBluetoothFirmware','BlueToolFixup','RealtekBTPatcher']:
 pl,bin=read(name)
 if name in ('RealtekBluetoothFirmware','RealtekBTPatcher'):check(pl['CFBundleVersion']=='1.0.3','Bluetooth pair version')
 for dep in pl['OSBundleLibraries']:
  check(dep.startswith('com.apple.') or dep in seen,'dependency '+dep)
 seen.add(pl['CFBundleIdentifier'])
 if name!='RealtekBluetoothFirmware':continue
 a=pl['IOKitPersonalities']
 ids={('%04X:%04X'%(v['idVendor'],v['idProduct'])) for v in a.values() if 'idProduct' in v and 'idVendor' in v and v['IOProviderClass']=='IOUSBHostDevice'}
 gbt='0BDA:8922 0BDA:A890 0BDA:A891 0BDA:A892 0BDA:D922 0BDA:D923 13D3:3617 13D3:3616 0489:E130 0BDA:2B67'.split()
 print('GIGABYTE rtkbtfilter.inf intersection',sorted(ids.intersection(gbt)))
 check(ids.intersection(gbt)==set('0BDA:8922 0BDA:D922 0BDA:D923 13D3:3617 13D3:3616 0489:E130'.split()),'unexpected device IDs')
 z=zipfile.ZipFile(root/'upstream/bt103-source.zip')
 check(z.comment==b'0319e7de44884608cebc514351a2d80be369d3f2','commit')
 for key,digest in [('rtl8922au_fw.bin','112290ca9dc3985034f572594812f0deb8530dd031686461b55cac43a1c35a79'),('rtl8922au_config.bin','6c28a3f07c6a30ed208c4b64862a23f02b7d93543ea980edd24df16bab45095f')]:
  raw=z.read(next(k for k in z.namelist() if k.endswith('/'+key)))
  check(hashlib.sha256(raw).hexdigest()==digest,'firmware hash')
  addr=bin.find(zlib.compress(raw,9))
  if addr<0:
   # zlib versions can choose different equivalent streams
   for off in range(len(bin)-1):
    if bin[off:off+2]!=b'\x78\xda':continue
    try:
     if zlib.decompressobj().decompress(bin[off:],len(raw)+1)==raw:addr=off;break
    except zlib.error:pass
  check(addr>=0 and zlib.decompress(bin[addr:])==raw,'missing firmware')
  print(key,len(raw),'bytes, compressed copy at',addr,'verified',digest)
print('PASS  Static compatibility check. Radio power, firmware transfer, pairing and audio NOT tested.')

z=zipfile.ZipFile(root/'upstream/srtw233-source.zip')
check(z.comment==b'eaeab26ffd9b8842ba4c47134f1687d868a0ae47','Wi-Fi release tag')
pl,w=read("AirportRTW")
ids=pl['IOKitPersonalities']['AirportRTW']['IOPCIMatch'].lower().split()
check('0x892210ec' in ids and '0x892b10ec' in ids and pl['CFBundleVersion']=='2.3.3','Wi-Fi ID coverage')
fw=z.read(next(n for n in z.namelist() if n.endswith('/rtw8922a_fw-4.bin')))
check(hashlib.sha256(fw).hexdigest()=='d11927f593c82879bd0437435475d7915a60932374747984b3dc906a23009dea','Wi-Fi firmware integrity')
check(zlib.decompress(w[21770272:])==fw,'Wi-Fi firmware in Mach-O')
print('PASS  AirportRTW v2.3.3 both 8922 and 892B. Embedded rtw8922a_fw-4.bin',len(fw),'bytes, compared to release source. Association and network throughput NOT tested.')
