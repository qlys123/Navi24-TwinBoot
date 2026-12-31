# SPDX-License-Identifier: BSD-3-Clause
"""Build a small, auditable set of matching resources from the AppleALC source tree.
Implements the format declared by vit9696 in AppleALC/kern_resources.hpp.
No Apple system files, vendor firmware, kext dump or local device data needed.
"""
import hashlib,plistlib,zlib,json,re
from pathlib import Path
targets={"ALC1220":(0x1220,(1,2,3,5,7,11,20,69)),"ALCS1220A":(0x1168,(1,2,3,5,7,11,20))}
def gen(z,t):
 def get(n):
  return z.read('AppleALC-1.9.8/Resources/'+n)
 def plist(n):return plistlib.loads(get(n))
 def require(cond,why):
  if not cond:raise ValueError(why)
 def arr(v):return '{'+','.join(str(i) for i in v)+'}'
 def value(s):
  require(isinstance(s,str) and not re.search(r'[^A-Za-z0-9. /_-]',s),s)
  return json.dumps(s)
 out=['// N24ALC 1.0.0. Resources from AppleALC 1.9.8. See LICENSE.txt.',
      '#include "kern_resources.hpp"']
 def table(typ,id,rows):
  require(len(rows)>0,id)
  out.append(typ+' '+id+'[] = {\n'+',\n'.join(rows)+'\n};')
 def size(n,count):out.append('const size_t ADDPR('+n+'Size)='+str(count)+';')
 ks=plist('Kexts.plist');ids={};entries=[]
 for n,p in sorted(ks.items()):
  i=len(ids);ids[n]=i
  tag=p['Id'].replace('com.apple.driver.','').replace('com.apple.iokit.','').replace('.','')
  require(tag==n and re.fullmatch(r'[a-zA-Z0-9]+',n),n)
  identifier='kpath'+str(i)
  table('static const char *',identifier,[value(x) for x in p['Paths']])
  out.append('const size_t KextId'+tag+'='+str(i)+';')
  entries.append(arr([value(p['Id']),identifier,len(p['Paths']),arr(['false',str('Reloadable'in p).lower()]),arr(['true'] if 'Detect' in p else []),'KernelPatcher::KextInfo::Unloaded']))
 table('KernelPatcher::KextInfo','ADDPR(kextList)',entries);size('kextList',len(entries))
 data={};blobs=[]
 def embed(b):
  if b not in data:
   require(0<len(b)<0x10000,'resource size')
   name='n24buf'+str(len(data));data[b]=name
   rows=[','.join(map(str,b[i:i+32])) for i in range(0,len(b),32)]
   table('static const uint8_t',name,rows)
  return data[b]
 def applies(p):return p.get('MinKernel',0)<=24<=p.get('MaxKernel',999)
 def patches(label,p):
  rows=[]
  for j in p['Patches']:
   if not applies(j):continue
   x,y=j['Find'],j['Replace']
   require(len(x)==len(y) and j['Name'] in ('AppleHDA','AppleHDAController'),label)
   rows.append(arr([arr(['&ADDPR(kextList)['+str(ids[j['Name']])+']',embed(x),embed(y),len(x),j.get('Count',0)]),24,24]))
  table('static KextPatch',label,rows)
  return label,len(rows)
 vendor=plist('Vendors.plist');require(vendor['Realtek']==0x10ec and vendor['AMDZEN']==0x1022,'vendors')
 controllers=[]
 for p in plist('Controllers.plist'):
  if p['Vendor']!='AMDZEN' or p['Device'] not in (0x1457,0x1487,0x15e3):continue
  require(not p.get('Revisions') and not p.get('Model') and not p.get('Platform'),'controller')
  patch=patches('ctl'+str(p['Device']),p)
  controllers.append(arr(['""',vendor['AMDZEN'],p['Device'],'nullptr',0,'ControllerModInfo::PlatformAny','WIOKit::ComputerModel::ComputerAny',*patch]))
 require(len(controllers)==3,'AMD controllers')
 table('ControllerModInfo','ADDPR(controllerMod)',controllers);size('controllerMod',len(controllers))
 codecs=[];wanted=set()
 for name,(code,layouts) in targets.items():
  p=plist(name+'/Info.plist');full=vendor['Realtek']<<16|code
  require(p['CodecID']==code and p['Vendor']=='Realtek' and p['Revisions']==[0x100101,0x100003],name)
  revision='rev'+name;table('static const uint32_t',revision,[str(n) for n in p['Revisions']])
  pair={};fields=[]
  for group in ('Platforms','Layouts'):
   tag=name+group;rows=[]
   for e in p['Files'][group]:
    key=e['Id']
    if key not in layouts or not applies(e):continue
    require(re.fullmatch(r'[A-Za-z0-9_]+\.xml\.zlib',e['Path']),name)
    path=name+'/'+e['Path'][:-5];raw=get(path).replace(b'\t',b'').replace(b'\n',b'')
    doc=plistlib.loads(b'<plist version="1.0">'+raw+b'</plist>')
    require((group,key) not in pair,(name,group,key));pair[group,key]=doc
    packed=zlib.compress(raw,9)
    require(zlib.decompress(packed)==raw,path)
    blobs.append(dict(path=path,layout=key,source=hashlib.sha256(raw).hexdigest(),size=len(packed),sha256=hashlib.sha256(packed).hexdigest()))
    rows.append(arr([embed(packed),len(packed),24,24,key]))
   require(len(rows)==len(layouts),tag)
   table('static const CodecModInfo::File',tag,rows);fields.extend([tag,len(rows)])
  for key in layouts:
   m=pair['Layouts',key];paths=pair['Platforms',key]['PathMaps']
   for ref in m['PathMapRef']:
    require(full in ref['CodecID'] and any(t['PathMapID']==ref['PathMapID'] for t in paths),(name,key,'map'))
   wanted.add((full,key))
  codecs.append(arr(['""',code,revision,2,*fields,*patches('patch'+name,p)]))
 table('static CodecModInfo','n24Realtek',codecs)
 table('VendorModInfo','ADDPR(vendorMod)',[arr(['""',vendor['Realtek'],'n24Realtek',len(codecs)])])
 size('vendorMod',1)
 (t/'kern_resources.cpp').write_text('\n'.join(out)+'\n',encoding='utf8',newline='\n')
 (t/'resources.json').write_text(json.dumps(blobs,indent=1)+'\n',encoding='utf8',newline='\n')
 pins=plist('PinConfigs.kext/Contents/Info.plist')['IOKitPersonalities']['as.vit9696.AppleALC']['HDAConfigDefault']
 records=[]
 for d in pins:
  if (d['CodecID'],d['LayoutID']) not in wanted:continue
  require(d['FuncGroup']==1 and 0<len(d['ConfigData'])<=256 and len(d['ConfigData'])%4==0,'boot')
  wake=len(d.get('WakeConfigData',b''))
  require(wake<=32 and wake%4==0 and bool(d.get('WakeVerbReinit'))==bool(wake),'wake')
  records.append(d)
 require(len(records)==len(wanted)==15 and {(i['CodecID'],i['LayoutID']) for i in records}==wanted,'pins')
 (t/'pins.plist').write_bytes(plistlib.dumps(records))
 print('Prepared',len(records),'verified codec/layout pairs,',len(blobs),'resource entries and',len(controllers),'controllers.')
