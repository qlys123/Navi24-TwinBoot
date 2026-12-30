"""Inspect downloaded originals and local generation constraints, with no kernel execution."""
import hashlib, json, os, plistlib, struct, zipfile
from pathlib import Path
from check_kc_symbols import commands,graph
from media_seals import require

project=Path(__file__).resolve().parents[1]
base=Path(os.environ.get('N24_LAB',project)).resolve()
root=base/'data/Kexts'
rows=[x.split('\t') for x in (project/'data/Pinned.tsv').read_text('utf-8-sig').splitlines()]
pins={v[1]:v[2] for v in rows if v[0]=='F'}
archives=[r for r in rows if r[0]=='G']
require(len(pins)==46 and len(archives)==16 and sum(int(a[2]) for a in archives)==44781251,'archive manifest')
deps={r['component']:r for r in json.loads((project/'dependencies.json').read_text('utf8'))}
for group,name,size,sha,url,api,kind in archives:
    require(deps[name]['sha256']==sha and url==deps[name]['url'],'public link and pin '+name)
for key,h in pins.items():
    f=base/'data'/key
    require(f.is_file() and hashlib.sha256(f.read_bytes()).hexdigest()==h,'source digest '+key)
require(not any('AMDZenHV' in k or k.endswith(('.pkg','.command')) for k in pins),'no unrelated installers')
versions={
    'io.github.gethackbook.radeon':'0.2.2',
    'as.vit9696.WhateverGreen':'1.7.1',
    'com.insanelymac.RTL812xLucy':'1.1.402',
    'com.insanelymac.LucyRTL8125Ethernet':'1.2.500',
    'as.vit9696.AppleALC':'1.9.8',
    'com.senmiko.AirportRTW':'2.3.3',
    'com.realtek.RealtekBluetoothFirmware':'1.0.3',
    'com.realtek.RealtekBTPatcher':'1.0.3',
    'as.acidanthera.BlueToolFixup':'2.7.2',
    'com.dinovn.AMDZenPM':'0.0.4',
    'com.dinovn.AMDZenSMC':'0.0.4',
    'as.vit9696.VirtualSMC':'1.3.8',
    'as.vit9696.Lilu':'1.7.2',
    'as.vit9696.RestrictEvents':'1.1.6',
}
order,mods,providers=graph(root)
require(set(versions)==set(mods),'extension set')
meta={}; code={}; ids=set()
for name in order:
    p=mods[name][0]
    key=p['CFBundleExecutable']
    require(p['CFBundleVersion']==versions[name] and key not in meta,'id and version '+key)
    path=root/(key+'.kext')/'Contents/MacOS'/key
    b=path.read_bytes()
    if b.startswith(bytes.fromhex('cafebabe')):
        archs=[struct.unpack_from('>5I',b,8+20*i) for i in range(struct.unpack_from('>I',b,4)[0])]
        offset,n=next((t[2],t[3]) for t in archs if t[0]==0x01000007)
        b=b[offset:offset+n]
    if key in ('HackbookRadeon','AirportRTW','RealtekBluetoothFirmware'):
        require(not any(cmd==0x1d for cmd,off in commands(b)) and not (path.parent.parent/'_CodeSignature').exists(),'never edit signed bundles')
    for dep in p['OSBundleLibraries']:
        require(dep.startswith('com.apple.') or dep in ids,'provider '+dep)
    ids.add(name);meta[key]=p;code[key]=b
    pane=(project/'mac/N24/Desk/Panel.command').read_text('utf8')
    require(name in pane and '('+versions[name]+')' in pane,'desktop version table '+key)
for name,need in {
    'RealtekBTPatcher':[b'rtbtidle',b'-rtbtlefix',b'IdlePolicyMs'],
    'AirportRTW':[b'-novht',b'-noht40'],
    'AppleALC':[b'alcid',b'alcdelay'],
    'AMDZenPM':[b'-amdzenro',b'amdzen.gov',b'amdzen.idle',b'block_reason',b'readonly',b'sysctl__kern_children',b'tdie_mc',b'pkg_power_mw',b'freq_max_mhz',b'busy_permille'],
    'HackbookRadeon':[b'-radeondbg'],
    'WhateverGreen':[b'-radvesa']
}.items():
    for field in need:require(field in code[name],name+' missing field '+str(field))
for name,key,match in [('RTL812xLucy','RTL8125','IOPCIPrimaryMatch'),('LucyRTL8125Ethernet','LucyRTL8125','IOPCIMatch')]:
    prop=meta[name]['IOKitPersonalities'][key]
    require(prop['IOProviderClass']=='IOPCIDevice' and '0x812510ec' in prop[match].lower().split(),'RTL8125 PCI entry')
for name,short in [('AMDZen','AMDZen-source.zip'),('RTL812xLucy','RTL812xLucy-source.zip')]:
    path=base/'upstream'/short
    require(hashlib.sha256(path.read_bytes()).hexdigest()==deps[name]['source_sha256'],'fixed source '+name)
    with zipfile.ZipFile(path) as z:
        require(not z.testzip(),'source CRC')
        if name=='AMDZen':
            sysctl=z.read(next(n for n in z.namelist() if n.endswith('/ZenSysctl.cpp')))
            for k in [b'tdie_mc',b'pkg_power_mw',b'freq_max_mhz',b'busy_permille',b'block_reason']:
                require(any(b'RO_' in s and b' '+k+b',' in s for s in sysctl.splitlines()),'sensor is not read only')
            require(b'kAMDZenBlockBootArgRO:' in sysctl and b'"readonly"' in sysctl,'read-only sentinel')
print('PASS 16 group records, 46 original files, 14 version and bundle IDs, signed bundle exclusions, both RTL8125 IDs, driver settings and read-only sensor fields.')
print('Checks validate packaged bytes and declarations only, not real loading, radio, GPU or temperature accuracy.')
