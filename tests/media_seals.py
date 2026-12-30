"""Independent checks of approved media contents, never a mounted device."""
import re,struct,plistlib,hashlib
from pathlib import Path
matches={
    'HackbookRadeon/743F':'5461835f752d3fc45d8f075260dfaee4158fd88f906443ce36009ce0f53f1d75',
    'AirportRTW/board':'3a755009c941cdbdf6da8e636ecbcde60ab9753ffcaea3ea1a62c01bbc5e5493',
    'AirportRTW/8922':'55329b77e5e7168583fe01f58c0770cb6244142208a41bde5ff08f2651b3fbb1',
    'AirportRTW/892B':'03f58ebfae1de8fe35519e71e58e5a6ab152724bfd3272ee0a1044bded8ce436',
    'RealtekBluetoothFirmware/board':'9cfe92d3369ab7e66f954a3355168e2494938e4268388819998eb608bced6264',
    'RealtekBluetoothFirmware/0489:E130':'10524b5b0e73b4fea924b0f91544b1a4f4bfeaab9ccb09df3cd762f285691c48',
    'RealtekBluetoothFirmware/0BDA:8922':'1740ad3ad9baa443eecd01ed4babfc473065e86333c236171b60feb83e6edd58',
    'RealtekBluetoothFirmware/0BDA:D922':'17ceb16660684512edade41e940047f6dac8f1eade2aa09d00ed39c61f1f8cde',
    'RealtekBluetoothFirmware/0BDA:D923':'083c46a617cd423ceeed991d1faa9fdf1d1f0ec50bace975d8fe4e90a71d052c',
    'RealtekBluetoothFirmware/13D3:3616':'dff80ad9d370ea16c5c5101c15269009530d7cd5360098679c7f66b70382c800',
    'RealtekBluetoothFirmware/13D3:3617':'5348d3fb99d83b9cf6be4234646beb03223f18ee86d240d62daaa3ab7824f9d2',
}
def check_drivers(get,hashes,k,code,c,names,pins,sata):
    prefix=k[:-len('config.plist')]
    args=c['NVRAM']['Add']['7C436110-AB2A-4BBB-A880-FE41995C9F82']['boot-args'].split()
    output=c['UEFI']['Output']
    require(output['Resolution']==('1920x1080' if code in 'VG' else 'Max') and output['ForceResolution'] is False,'boot resolution')
    require(c['Misc']['Security']['SecureBootModel']=='Default','boot model')
    require([v for v in args if 'amdzen' in v]==(['-amdzenro','amdzen.gov=none','amdzen.idle=0'] if code=='P' else []),'read-only flags')
    require([v for v in args if 'alcdelay' in v]==(['alcdelay=500'] if code=='D' else []),'audio delay')
    require([v for v in args if 'rtbtidle' in v]==(['rtbtidle=0'] if code=='J' else []),'radio idle')
    require([v for v in args if v in ('-novht','-noht40')]==(['-novht','-noht40'] if code=='Y' else []),'WLAN compatibility')
    names=[n[:-5] for n in names]
    wired='EFI/OC/Kexts/LucyRTL8125Ethernet.kext/Contents/Info.plist' in hashes
    expected=['Lilu','VirtualSMC','WhateverGreen' if code in 'ATFSMCKV' else 'HackbookRadeon']
    if code not in 'SM':
        if code not in 'ACV':expected.append('RestrictEvents')
        if wired:expected.append('LucyRTL8125Ethernet' if code in 'ACVE' else 'RTL812xLucy')
        if 'EFI/OC/Kexts/AppleALC.kext/Contents/Info.plist' in hashes:expected.append('AppleALC')
        if code=='P':expected.extend(['AMDZenPM','AMDZenSMC'])
        if code not in 'ACV' and 'EFI/N24B/Kexts/B550Ports.kext/Contents/Info.plist' in hashes:expected.append('B550Ports')
        if code in 'RTKHJ' or (code in 'WF' and 'EFI/N24R/config.plist' in hashes):
            expected.extend(['RealtekBluetoothFirmware','BlueToolFixup','RealtekBTPatcher'])
        if code in 'WFNY':expected.append('AirportRTW')
    require(names==expected,'full extension order '+code)
    paths={p:h for p,h in pins.items() if any(p.startswith('Kexts/'+n+'.kext/') for n in names)}
    expected_files=set(paths)
    if 'B550Ports' in names:expected_files.add('Kexts/B550Ports.kext/Contents/Info.plist')
    require(set(p[len(prefix):] for p in hashes if p.startswith(prefix+'Kexts/'))==expected_files,'complete driver file list '+code)
    for rel,raw in paths.items():
        path=prefix+rel
        name=rel.split('/')[1][:-5]
        customized=rel.endswith('/Contents/Info.plist') and (name in ('RealtekBluetoothFirmware','AirportRTW') or (name=='HackbookRadeon' and code!='E'))
        if not customized:
            require(hashes[path]==raw,'unmodified upstream component '+path)
            continue
        b=get(path)
        require(hashlib.sha256(b).hexdigest()==hashes[path] and raw!=hashes[path],'target plist digest')
        choices=[r.split('/')[1] for r,h in matches.items() if h==hashes[path] and r.startswith(name+'/')]
        require(len(choices)==1,'unknown match table')
        choice=choices[0]
        rows=plistlib.loads(b)['IOKitPersonalities']
        if name=='HackbookRadeon':
            require(set(rows)=={'Accelerator24','Controller24','Wrangler','Library','Service'},'GPU row set')
            require(all(row['IOPCIMatch']=='0x743F1002' and row['IOPropertyMatch']['HackbookRadeon'] is True for key,row in rows.items() if key!='Service'),'GPU PCI filter')
        elif name=='AirportRTW':
            ids=['8922','892B'] if choice=='board' else [choice]
            require((not sata or choice=='8922') and rows['AirportRTW']['IOPCIMatch'].upper().split()==['0X'+i+'10EC' for i in ids],'WLAN PCI')
        else:
            ids={'0489:E130','0BDA:8922','0BDA:D922','0BDA:D923','13D3:3616','13D3:3617'} if choice=='board' else {choice}
            require((not sata or choice=='0BDA:8922') and len(rows)==len(ids) and {'%04X:%04X'%(r['idVendor'],r['idProduct']) for r in rows.values()}==ids,'BT USB')
def require(ok,why):
    if not ok:raise ValueError('media verification: '+why)
def audit(get,hashes,full=False,sata=False):
    def lines(name):
        data=get(name)
        require(hashlib.sha256(data).hexdigest()==hashes[name] and b'\r' not in data and b'\0' not in data,name)
        return re.findall('^([0-9a-f]{64})  ([A-Za-z0-9./_-]+)$',data.decode('utf8'),re.M)
    def manifest(name,keys):
        records=lines(name)
        expected={(hashes[k],k) for k in keys}
        require(len(expected)==len(records) and expected==set(records),name+' helper set')
    if full:
        manifest('GO',{'START.command','N24/assemble.sh','N24/sata.sh','N24/guard.sh'})
    else:
        require(not any(k in hashes for k in ('GO','START.command','N24/assemble.sh','N24/sata.sh')),'unavailable installer helper on reduced media')
    desk=['Panel.command','Audio','Observe.awk','Report.awk']
    nested=['guard.sh','profile.sh','Windows.app/Contents/Info.plist','Windows.app/Contents/MacOS/ToWindows',
        'Checklist.txt','N24Probe','Summary.awk','Devices.awk','devices.sh','Player.command',
        'Desk/Install.command']+['Desk/'+k for k in desk]
    manifest('POST',{'Desktop.command','Verify.command','Independent.command'}|{'N24/'+k for k in nested})
    local=lines('N24/Desk/Install.command')
    wanted={(hashes['N24/Desk/'+k],k) for k in desk}|{(hashes['N24/'+k],k) for k in ['N24Probe','Player.command']}
    require(len(local)==12 and local[:6]==local[6:] and set(local[:6])==wanted,'desktop helper checks')
    for k in ('N24/N24Probe','N24/Desk/Audio','N24/Windows.app/Contents/MacOS/ToWindows'):
        b=get(k)
        require(4096<len(b)<131072 and struct.unpack_from('<II',b)==(0xfeedfacf,0x01000007) and
                struct.unpack_from('<I',b,12)[0]==2,'Intel executable '+k)
    if full:
        assembly=get('N24/assemble.sh').decode()
        parts=re.findall(r'^    ([a-f0-9]{64})$',assembly,re.M)
        require(len(parts)==8 and all(hashes['N24FULL/InstallAssistant.pkg.'+str(i)]==parts[i] for i in range(4)),'split files')
        require(parts[4:]==[parts[0],'1bb78f76786a7a7cd0622a986f11a95bef17617c027042022b7e2fd947291499',
                'a37beb610c6540470137308f9a50b208df470d145d2a568611bb9a5daea8423d',
                '545eaf52ee93ba09f5a6be082736d8f92ee6cd65062fd7a471e1e4434125e4ad'],'prefix digests')
    rows=(Path(__file__).resolve().parents[1]/'data/Pinned.tsv').read_text(encoding='utf-8-sig').splitlines()
    pins={v[1]:v[2] for v in (line.split('\t') for line in rows) if v[0]=='F'}
    require(len(pins)==46,'source slots')
    note=get('N24-Readme.txt').decode('utf8')
    require('PciRoot(' not in note and 'PCIROOT(' not in note and 'SystemSerialNumber' not in note,'driver summary privacy')
    tagged=set()
    mapfile='EFI/N24B/Kexts/B550Ports.kext/Contents/Info.plist'
    tested=sata and mapfile in hashes
    identity=set()
    phases=set()
    for k in sorted(hashes):
        m=re.fullmatch(r'EFI/(OC|N24[BRTWFSMCLKHVGEDPNJY])/config\.plist',k)
        if not m:
            require(not (k.startswith('EFI/') and k.endswith('/config.plist')),'unknown profile '+k)
            continue
        code='A' if m[1]=='OC' else m[1][-1]
        phases.add(code)
        c=plistlib.loads(get(k))
        generic=c['PlatformInfo']['Generic']
        identity.add(tuple(generic[n] for n in ('SystemUUID','SystemSerialNumber','MLB','ROM')))
        props=c['DeviceProperties']['Add']
        names=[z['BundlePath'] for z in c['Kernel']['Add'] if z['Enabled']]
        check_drivers(get,hashes,k,code,c,names,pins,sata)
        extended=code in 'BRTWFLKHGEDPNJY'
        require(('RestrictEvents.kext' in names)==extended and ('B550Ports.kext' not in names or extended),'safe paths')
        if tested and extended:
            expected='PciRoot(0x0)/Pci(0x1,0x2)/Pci(0x0,0x0)/Pci(0x8,0x0)/Pci(0x0,0x0)'
            require(props=={expected:{'built-in':b'\x01'}} and ('LucyRTL8125Ethernet.kext' if code=='E' else 'RTL812xLucy.kext') in names,'onboard LAN property type / path')
            tagged.add(code)
        else:require(props=={},'unexpected property '+code)
        require(c['NVRAM']['Add']['7C436110-AB2A-4BBB-A880-FE41995C9F82']['csr-active-config']==bytes(4) and
                not c['NVRAM']['WriteFlash'] and c['Misc']['Security']['DmgLoading']=='Signed','NVRAM and recovery policy')
    require('A' in phases and len(identity)==1,'consistent platform')
    if sata:
        expected=set('ABRTWFSMCLKHVGEDPNJY')
        require('0BDA:8922' in note and '10EC:8922' in note and '共 20 项' in note and 'RTL812xLucy 1.1.4' in note,'matching driver summary')
        require(phases==expected and get('N24MENU.TXT')==b'ABRTWFSMCLKHVGEDPNJY\n','SATA full fixture')
    if tested:require(tagged==set('BRTWFLKHGEDPNJY') and len(phases)==20,'tag set')
    print('PASS independently verified',len(phases),'driver lists, binaries, firmware, device IDs, boot flags and versions.')
    print('PASS',('GO' if full else 'no GO'), 'POST, desktop seals, 3 Mach-O programs, shared identity and',len(tagged),'tagged LAN profiles.',flush=True)
