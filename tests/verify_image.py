"""Independent read-only GPT + FAT32 + payload audit. Python 3.10+ stdlib."""
import os,sys,binascii,struct,pathlib,hashlib,plistlib,json,uuid
from pathlib import Path
def u16(data,p):return struct.unpack_from('<H',data,p)[0]
def u32(data,p):return struct.unpack_from('<I',data,p)[0]
def u64(data,p):return struct.unpack_from('<Q',data,p)[0]
def require(condition,loc):
 if not condition:raise ValueError('FAILED: '+str(loc))
def audit(path):
 path=Path(path)
 with path.open('rb') as f:
  n=f.seek(0,2)
  def read(p,l):
   require(p>=0 and l>=0 and p+l<=n,'bounds')
   f.seek(p);b=f.read(l);require(len(b)==l,'truncated')
   return b
  require(n%512==0 and n>300*1024**2,'size')
  last=n//512-1
  m=read(0,512)
  require(m[450]==238 and m[510:]==b'\x55\xaa' and u32(m,454)==1 and u32(m,458)==last,'protective MBR')
  def table(i):
   h=read(i*512,512)
   require(h[:8]==b'EFI PART' and u32(h,8)==65536 and u32(h,12)==92,'header')
   require(u64(h,24)==i and u64(h,32)==(1 if i==last else last),'reciprocal header')
   require(u32(h,16)==binascii.crc32(h[:16]+bytes(4)+h[20:92]),'header CRC32')
   require(u32(h,80)==128 and u32(h,84)==128 and u64(h,72)==(2 if i==1 else last-32),'layout')
   t=read(u64(h,72)*512,16384)
   require(u32(h,88)==binascii.crc32(t) and not any(t[128:]),'entries CRC32 and unused slots')
   return t[:128],h[40:72]
  t,r=table(1);require((t,r)==table(last),'redundant GPT')
  require(uuid.UUID(bytes_le=t[:16])==uuid.UUID('ebd0a0a2-b9e5-4433-87c0-68b6b72699c7'),'partition type')
  base=u64(t,32);end=u64(t,40)
  require(u64(r,0)<=base<end<=u64(r,8) and base==2048,'GPT bounds')
  print('GPT OK  primary + backup CRC32 and identical partitions, 1 MiB aligned')
  b=read(base*512,512)
  require(b==read((base+6)*512,512) and b[510:]==b'\x55\xaa','volume boot record')
  bps=u16(b,11);spc=b[13];nf=b[16];res=u16(b,14);size=u32(b,32);length=u32(b,36)
  require(bps==512 and spc in (8,16,32,64) and nf==2 and size==end-base+1 and u32(b,28)==base,'FAT parameters')
  require(b[71:82]==b'NAVI24     ' and b[82:90]==b'FAT32   ','FAT32 BPB')
  cb=bps*spc;clusters=(size-res-nf*length)//spc
  require(65525<=clusters<0xffffff5 and 4*(clusters+2)<=length*bps,'FAT capacity')
  first=(base+res+nf*length)*bps
  fat=read((base+res)*bps,length*bps)
  require(fat==read((base+res+length)*bps,length*bps),'FATs differ')
  used=set();files={};dirs=set()
  info=read((base+u16(b,48))*bps,512)
  require(info==read((base+u16(b,48)+6)*bps,512) and info[:4]==b'RRaA' and info[484:488]==b'rrAa' and info[510:]==b'\x55\xaa','FSInfo')
  def chain(a):
   while True:
    require(2<=a<clusters+2 and a not in used,'range, overlap or cycle')
    used.add(a)
    yield first+(a-2)*cb
    a=u32(fat,4*a)&0x0fffffff
    if a>=0x0ffffff8:return
  def walk(a,prefix='',up=0):
   require(prefix not in dirs and len(prefix)<=200,'directory')
   dirs.add(prefix)
   data=b''.join(read(pos,cb) for pos in chain(a))
   lfn=[];keys=set()
   for i in range(0,len(data),32):
    e=data[i:i+32];flag=e[11]
    if not e[0]:break
    require(e[0]!=229,'deleted entry')
    if flag==15:
     require(bool(e[0]&64)==(not lfn),'LFN order')
     lfn.append(e);continue
    if flag&8:require(not prefix and e[:11]==b'NAVI24     ','label');continue
    short=e[:8].decode('ascii').rstrip()
    ext=e[8:11].decode('ascii').rstrip()
    name=short+('.'+ext if ext else '')
    if lfn:
     s=0
     for v in e[:11]:s=(((s&1)<<7)+(s>>1)+v)&255
     require(all(z[13]==s and z[0]&31==j+1 and u16(z,26)==0 for j,z in enumerate(lfn[::-1])),'LFN checksum and indices')
     name=b''.join(z[1:11]+z[14:26]+z[28:32] for z in lfn[::-1]).decode('utf-16le').split('\0')[0]
     lfn=[]
    k=u16(e,20)*65536+u16(e,26)
    if name in ['.','..']:
     require(k==(a if name=='.' else up),'dot entry');continue
    require('/' not in name and '\\' not in name and name.casefold() not in keys,'unsafe or duplicate name')
    keys.add(name.casefold());rel=prefix+name
    if flag&16:walk(k,rel+'/',a if prefix else 0)
    else:
     need=u32(e,28)
     positions=list(chain(k)) if k else []
     require(len(positions)==(need+cb-1)//cb,'bad file allocation: '+rel)
     require(all(q==p+cb for p,q in zip(positions,positions[1:])),'expected sequential allocation')
     files[rel]=(positions[0] if need else 0,need)
   require(not lfn,'dangling LFN')
  walk(u32(b,44))
  allocated={j for j in range(2,clusters+2) if u32(fat,j*4)}
  require(used==allocated and len(used)+u32(info,488)==clusters,'allocation table orphans or wrong free space')
  print('FAT32 OK  both FATs + FSInfo, all allocated clusters reachable exactly once, VFAT checksums valid')
  lines=(path.parent/'Media.tsv').read_text(encoding='utf-8').splitlines()
  tag,mode=lines[0].split('\t');mode=int(mode)
  require(tag=='N24-INDEX-1' and mode in [0,1,2],'index format')
  wanted={}
  for line in lines[1:]:
   h,off,count,key=line.split('\t')
   require(key in files and files[key]==(int(off),int(count)) and key not in wanted,'index offset '+key)
   wanted[key]=h
  require(set(wanted)==set(files),'missing or surplus files')
  combined=hashlib.sha256();total=0;hashes={}
  for key in sorted(files):
   addr,left=files[key];h=hashlib.sha256()
   while left:
    chunk=read(addr,min(left,4*1024**2));h.update(chunk)
    if key.startswith('N24FULL/InstallAssistant.pkg.'):combined.update(chunk);total+=len(chunk)
    left-=len(chunk);addr+=len(chunk)
   hashes[key]=h.hexdigest()
   require(h.hexdigest()==wanted[key],'SHA256 '+key)
  print('CONTENT OK',len(files),'files compared with index reconstructed from directory tree')
  if mode>=1:
   require(hashes['com.apple.recovery.boot/BaseSystem.dmg']=='c9fff24b410ae134c6be17ebd4194e0ad3d73bb839a65f8d94c93a20fe97cd1e','recovery')
   require(hashes['com.apple.recovery.boot/BaseSystem.chunklist']=='a8917a335e9628c2fdbb8b79aa1cbd1fbce3ddae60589d1fa39d86fda30ed07f','recovery CNKL')
   print('RECOVERY OK  BaseSystem.dmg and signed chunklist match fixed hashes')
  if mode==2:
   require(total==15653327810 and combined.hexdigest()=='545eaf52ee93ba09f5a6be082736d8f92ee6cd65062fd7a471e1e4434125e4ad','full package')
   print('FULL OK  four FAT32 parts reassembled in memory stream,',total,'bytes, SHA256',combined.hexdigest())
  def get(key):
   addr,length=files[key];require(length<32*1024**2,'entry too large')
   return read(addr,length)
  import media_seals
  media_seals.audit(get,hashes,full=mode==2)
  for key in sorted(files):
   if key.lower().endswith('.efi'):
    pe=get(key);i=u32(pe,60);require(pe[:2]==b'MZ' and pe[i:i+4]==b'PE\0\0' and u16(pe,i+4)==0x8664 and u16(pe,i+92) in [10,11,12],'PE32+ '+key)
  want_efi={k:v for k,v in hashes.items() if k.startswith('EFI/')}
  require({l[66:]:l[:64] for l in get('EFI.SHA256').decode().splitlines()}==want_efi,'EFI manifest')
  require(set(['EFI/BOOT/BOOTX64.EFI','EFI/OC/config.plist','EFI/N24B/config.plist','EFI/N24S/config.plist','EFI/N24M/config.plist'])<=files.keys(),'launcher')
  require(get('EFI/BOOT/.contentVisibility')==b'Disabled','self chain protection')
  require(all(p in files for p in ('Desktop.command','Independent.command','N24/Windows.app/Contents/MacOS/ToWindows','N24/N24Probe','Verify.command','N24/devices.sh','N24/Devices.awk','N24/Player.command','N24/guard.sh')),'desktop utilities')
  if mode==2:
   require(hashes['N24FULL/Assistant.cpio']=='2ba4b9e0b649bc2791c726006fd694753dfa5d528ba924df46d1671bb5595f40','exact CPIO')
   print('CPIO OK  verified 24H350 installation application archive')
  for pair in [('N24R','N24T'),('N24W','N24F'),('N24C','N24L'),('N24K','N24H'),('N24R','N24H')]:
   require(len({('EFI/'+k+'/config.plist') in files for k in pair})==1,'paired profiles')
  for leaf,target in [('Probe','N24/N24Probe'),('App','N24/Windows.app/Contents/MacOS/ToWindows')]:
   require(get('N24/'+leaf+'.sha').decode().strip()==hashes[target],'macOS native helper digest')
  identities=set()
  profiles={}
  for name in sorted(k for k in files if k.startswith('EFI/') and k.endswith('/config.plist')):
   parent=name[:-12]
   c=plistlib.loads(get(name))
   gen=c['PlatformInfo']['Generic']
   identities.add(tuple(gen[k] for k in ('SystemSerialNumber','MLB','SystemUUID','ROM')))
   require(gen['SystemProductName']=='MacPro7,1','SMBIOS')
   require(c['Misc']['Security']['ScanPolicy']==0x210002 and not c['NVRAM']['WriteFlash'] and c['Misc']['Boot']['LauncherOption']=='Disabled','dual boot')
   require(c['Misc']['Security']['DmgLoading']=='Signed' and c['Misc']['Security']['SecureBootModel']=='Default','policy')
   require(c['Kernel']['Quirks']['ProvideCurrentCpuInfo'] and not c['Kernel']['Quirks']['XhciPortLimit'],'zen')
   require(sum(p['Replace'].hex() in ('b80600000000','ba0600000000','ba0600000090','ba06000000') and p['Enabled'] for p in c['Kernel']['Patch'])==4,'four six-core patches')
   blocked={x['Identifier'] for x in c['Kernel']['Block'] if x['Enabled'] and x['Strategy']=='Disable' and x['MinKernel']=='24.0.0' and x['MaxKernel']=='24.99.99'}
   require(blocked=={'com.apple.driver.AppleIntelMCEReporter','com.apple.iokit.IONVMeFamily'},'dual disk and AMD block plan')
   kexts=[]
   for obj in c['Kernel']['Add']:
    if not obj['Enabled']:continue
    kexts.append(obj['BundlePath'])
    base=parent+'Kexts/'+obj['BundlePath']+'/'
    pl=plistlib.loads(get(base+obj['PlistPath']))
    if obj['ExecutablePath']:require(base+obj['ExecutablePath'] in files,'missing exec')
   code='A' if parent=='EFI/OC/' else parent[-2]
   require(code in 'ABRTWFSMCLKHVGEDPNJYIOQUXZ' and code not in profiles and (code=='A' or parent=='EFI/N24'+code+'/'),'profile name')
   args=c['NVRAM']['Add']['7C436110-AB2A-4BBB-A880-FE41995C9F82']['boot-args'].split()
   basic=code in 'ATFSMCKVI'
   require(('HackbookRadeon.kext' in kexts)==(not basic and code not in 'XZ') and ('N24Radeon.kext' in kexts)==(code in 'XZ') and ('WhateverGreen.kext' in kexts)==basic and ('-radvesa' in args)==basic,'GPU conflict')
   require(('-rtbtlefix' in args)==(code in 'KH'),'BLE workaround')
   require(('AirportRTW.kext' in kexts)==(code in 'WFNY'),'wireless scope')
   require(('N24Air.kext' in kexts)==(code in 'IOQUZ') and ('-nohe' in args)==(code=='Q'),'independent wireless')
   require(('RealtekBTPatcher.kext' in kexts)==(code in 'RTKHJU' or (code in 'WFZ' and 'EFI/N24R/config.plist' in files)),'Bluetooth scope')
   if code in 'SM': require(kexts==['Lilu.kext','VirtualSMC.kext','WhateverGreen.kext'],'minimal extras')
   if code in 'ACSMV': require('B550Ports.kext' not in kexts,'stock USB fallback')
   profiles[code]=(c['Booter']['Quirks']['SetupVirtualMap'],[a for a in args if a.startswith('alcid=')])
   if parent in ('EFI/N24W/','EFI/N24F/','EFI/N24N/','EFI/N24Y/'):require('AirportRTW.kext' in kexts and 'AMFIPass.kext' not in kexts,'wireless isolation')
   if 'RealtekBTPatcher.kext' in kexts:
    require([x for x in kexts if x.startswith(('Realtek','BlueTool','N24BT'))]==['N24BT.kext' if code in 'JUZ' else 'RealtekBluetoothFirmware.kext','BlueToolFixup.kext','RealtekBTPatcher.kext'],'radio dependencies')
   for key,loc in [('UEFI','Drivers'),('ACPI','ACPI')]:
    for obj in c[key]['Drivers' if key=='UEFI' else 'Add']:
     require(not obj['Enabled'] or parent+loc+'/'+obj['Path'] in files,loc+' reference')
   print('PROFILE OK',parent,', '.join(kexts))
  require(all((x in profiles)==('W' in profiles) for x in 'IOQZ') and ('U' in profiles)==('R' in profiles and 'W' in profiles),'wireless pairing')
  require(profiles['A'][0]==profiles['S'][0]!=profiles['M'][0] and not profiles['M'][1] and not profiles['S'][1],'minimal map')
  require(('C' in profiles)==bool(profiles['A'][1]),'alternate audio availability')
  require(set('ABSMVGEPX')<=profiles.keys() and ('D' in profiles)==('C' in profiles) and ('J' in profiles)==('R' in profiles) and ('Y' in profiles)==('W' in profiles) and ('N' in profiles)==('R' in profiles and 'W' in profiles),'driver preset set')
  if 'C' in profiles:require(profiles['A'][1]==profiles['D'][1],'delayed audio uses primary layout')
  if 'C' in profiles:require(profiles['A'][1]==profiles['B'][1]!=profiles['C'][1]==profiles['L'][1] and len(profiles['C'][1])==1,'alternate audio layout')
  require(len(identities)==1,'different machine identities')
  print('PASS  Independent on-disk structure and content only. No target hardware claims.')
if __name__=='__main__':audit(sys.argv[1])
