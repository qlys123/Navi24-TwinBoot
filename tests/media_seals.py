"""Independent checks of approved media contents, never a mounted device."""
import re,struct,plistlib,hashlib
from pathlib import Path
matches={
    'HackbookRadeon/743F':'5461835f752d3fc45d8f075260dfaee4158fd88f906443ce36009ce0f53f1d75',
    'N24BT/board':'94337a2343938f0fcab0555d197e00bc688f4d4fd385d6ae21b5e8666b9a53d1',
    'N24BT/0489:E130':'f09275f037189f720b1ad6b5294a39b7f5c2ce42bd522fbe922fd6f12925b6e1',
    'N24BT/0BDA:8922':'cdb82d9620f7db97fe780c11447095b2b45d6e6fea849c31b952e742fc7ec7d2',
    'N24BT/0BDA:D922':'3bb96e8a5d1a151faf1d6eaa9103a97a989c9237a438f275a0a3020c630bfce6',
    'N24BT/0BDA:D923':'73deef9c53467705d76ab4b224da9cc6a7750db5434b7c0dee857b41078da930',
    'N24BT/13D3:3616':'6f10b228c6903b5676368cb5b88480e593fcc2ccf1e73bd39308bcf0deb15d35',
    'N24BT/13D3:3617':'c427b775619a28b6685eab8f6b491fd2fa7247e049b72b9276d902374c3bf0fb',
    'N24Air/board':'7c4bad7b2a39d2cb056a58512084b92c7d8d839d45d9e05df7f97026367e70a0',
    'N24Air/8922':'97176d0deca180653240bc970bda9274fdcda0eef8188ea11764cc62b43707bc',
    'N24Air/892B':'0399f62d4058b204e0b1448d2c80371fd825d5ffc4ac16828f63d68db07424e8',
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
    require(('-nohe' in args)==(code=='Q'),'N24Air AX compatibility')
    names=[n[:-5] for n in names]
    require(args.count('-n24btshare')==int('N24Air' in names and 'N24BT' in names),'paired antenna policy')
    wired='EFI/OC/Kexts/LucyRTL8125Ethernet.kext/Contents/Info.plist' in hashes
    expected=['Lilu','VirtualSMC','WhateverGreen' if code in 'ATFSMCKVI' else 'N24Radeon' if code in 'UXZ' else 'HackbookRadeon']
    if code not in 'SM':
        if code not in 'ACV':expected.append('RestrictEvents')
        if wired:expected.append('LucyRTL8125Ethernet' if code in 'ACE' else 'N24Ether' if code in 'VZ' else 'RTL812xLucy')
        if 'EFI/OC/Kexts/AppleALC.kext/Contents/Info.plist' in hashes:expected.append('N24ALC' if code in 'DZ' else 'AppleALC')
        if code=='P':expected.extend(['AMDZenPM','AMDZenSMC'])
        if code not in 'ACV' and 'EFI/N24B/Kexts/B550Ports.kext/Contents/Info.plist' in hashes:expected.append('B550Ports')
        if code in 'RTKHJU' or (code in 'WFZ' and 'EFI/N24R/config.plist' in hashes):
            expected.extend(['N24BT' if code in 'JUZ' else 'RealtekBluetoothFirmware','BlueToolFixup','RealtekBTPatcher'])
        if code in 'WFNY':expected.append('AirportRTW')
        if code in 'IOQUZ':expected.append('N24Air')
        if code=='Z':expected.append('N24Zen')
    require(names==expected,'full extension order '+code)
    paths={p:h for p,h in pins.items() if any(p.startswith('Kexts/'+n+'.kext/') for n in names)}
    expected_files=set(paths)
    if 'B550Ports' in names:expected_files.add('Kexts/B550Ports.kext/Contents/Info.plist')
    require(set(p[len(prefix):] for p in hashes if p.startswith(prefix+'Kexts/'))==expected_files,'complete driver file list '+code)
    for rel,raw in paths.items():
        path=prefix+rel
        name=rel.split('/')[1][:-5]
        customized=rel.endswith('/Contents/Info.plist') and (name in ('RealtekBluetoothFirmware','N24BT','AirportRTW','N24Air') or (name=='HackbookRadeon' and code!='E'))
        if not customized:
            require(hashes[path]==raw,'unmodified component '+path)
            if name in ('N24ALC','N24Zen') and rel.endswith('/Info.plist'):
                doc=plistlib.loads(get(path));key='org.navi24lab.'+name;people=doc['IOKitPersonalities']
                require(doc['CFBundleIdentifier']==key and doc['CFBundleVersion']=='1.0.0' and
                    set(people)=={key} and people[key]['IOClass']==name and people[key]['IOProviderClass']=='IOResources'
                    and 'IOUserClientClass' not in people[key],'onboard service')
                if name=='N24ALC':
                    rows=people[key]['HDAConfigDefault']
                    layouts={(i['CodecID'],i['LayoutID']) for i in rows}
                    expected={(d,n) for d in (0x10ec1220,0x10ec1168) for n in (1,2,3,5,7,11,20)}
                    require(layouts==expected|{(0x10ec1220,69)} and len(rows)==15,'board audio pin variants')
            if name=='N24Ether' and rel.endswith('/Info.plist'):
                doc=plistlib.loads(get(path));person=doc['IOKitPersonalities']['N24Ether']
                require(doc['CFBundleIdentifier']=='org.navi24lab.N24Ether' and doc['CFBundleVersion']=='1.0.0'
                        and person['IOPCIPrimaryMatch']=='0x812510ec' and person['IOClass']=='N24Ether'
                        and not person['IOPCITunnelCompatible'] and not person['Driver Parameters']['fallbackMAC'],'Ether hardware')
            if name=='N24Radeon' and rel.endswith('/Info.plist'):
                doc=plistlib.loads(get(path));rows=doc['IOKitPersonalities']
                require(doc['CFBundleIdentifier']=='org.navi24lab.N24Radeon' and doc['CFBundleVersion']=='1.2.0' and
                    set(rows)=={'Accelerator24','Controller24','Library','Service','Wrangler'} and
                    rows['Service']['IOClass']=='N24Radeon' and all(r['IOPCIMatch']=='0x743F1002' and
                        r['IOPropertyMatch']['HackbookRadeon'] for k,r in rows.items() if k!='Service'),'single GPU driver')
            continue
        b=get(path)
        require(hashlib.sha256(b).hexdigest()==hashes[path] and (raw!=hashes[path] or (name=='N24Air' and not sata)),'target plist digest')
        choices=[r.split('/')[1] for r,h in matches.items() if h==hashes[path] and r.startswith(name+'/')]
        require(len(choices)==1,'unknown match table')
        choice=choices[0]
        rows=plistlib.loads(b)['IOKitPersonalities']
        if name=='HackbookRadeon':
            require(set(rows)=={'Accelerator24','Controller24','Wrangler','Library','Service'},'GPU row set')
            require(all(row['IOPCIMatch']=='0x743F1002' and row['IOPropertyMatch']['HackbookRadeon'] is True for key,row in rows.items() if key!='Service'),'GPU PCI filter')
        elif name in ('AirportRTW','N24Air'):
            ids=['8922','892B'] if choice=='board' else [choice]
            require((not sata or choice=='8922') and rows[name]['IOPCIMatch'].upper().split()==['0X'+i+'10EC' for i in ids],'WLAN PCI')
            if name=='N24Air':
                row=rows[name]
                deps=plistlib.loads(b)['OSBundleLibraries']
                require(set(rows)=={'N24Air'} and row['IOClass']=='N24AirController' and
                    row['IOProviderClass']=='IOPCIDevice' and row['IORegistryEntryAllowableSetProperties']==['N24Connect'] and
                    not any('80211' in dep or 'Skywalk' in dep for dep in deps),'N24Air interface')
        else:
            if name=='N24BT':
                require(plistlib.loads(b)['CFBundleIdentifier']=='org.navi24lab.N24BT' and
                    all(row['IOClass']=='RealtekBluetoothFirmware' and row['CFBundleIdentifier']=='org.navi24lab.N24BT'
                        for row in rows.values()),'Bluetooth driver identity')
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
    nested=['guard.sh','profile.sh','N24Input.app/Contents/Info.plist','N24Input.app/Contents/MacOS/InputDesk',
        'N24Air.app/Contents/Info.plist','N24Air.app/Contents/MacOS/AirDesk','Windows.app/Contents/Info.plist','Windows.app/Contents/MacOS/ToWindows',
        'Checklist.txt','N24Probe','Summary.awk','Devices.awk','devices.sh','Player.command',
        'Desk/Install.command']+['Desk/'+k for k in desk]
    manifest('POST',{'Desktop.command','Verify.command','Independent.command'}|{'N24/'+k for k in nested})
    local=lines('N24/Desk/Install.command')
    wanted={(hashes['N24/Desk/'+k],k) for k in desk}|{(hashes['N24/'+k],k) for k in ['N24Probe','Player.command']}
    require(len(local)==12 and local[:6]==local[6:] and set(local[:6])==wanted,'desktop helper checks')
    for k in ('N24/N24Input.app/Contents/MacOS/InputDesk','N24/N24Air.app/Contents/MacOS/AirDesk','N24/N24Probe','N24/Desk/Audio','N24/Windows.app/Contents/MacOS/ToWindows'):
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
    prefix='Kexts/N24ALC.kext/Contents/'
    pins.update({prefix+'Info.plist':'8eecfb1b702c3cedb2c101eeb434f677bfa33d926e2b2b8220cb524f147dcef5',
        prefix+'MacOS/N24ALC':'36a665dd99bf8aae22faf9514db17c3780941754d894aa94ef417da75afbcf46',
        prefix+'Resources/AppleALC-LICENSE.txt':'49f8ba3af70ae3fe5883f68759f7ddab40bd665b35439ea6b3f72f1b5b3229f7',
        prefix+'Resources/Lilu-LICENSE.txt':'74c3ca48189b796b0d262866e67de8efba77a71516667ce68dc3a8f13c2a3c57'})
    prefix='Kexts/N24Zen.kext/Contents/'
    pins.update({prefix+'Info.plist':'903c608d9cecb9c74298b4b1505d93e93bb89e16a71d0838b55179377392158e',
        prefix+'MacOS/N24Zen':'3bd953113ab724f81978f91b91d70d5bc31b3023b596606a3b32ecdcdab4893f'})
    prefix='Kexts/N24Ether.kext/Contents/'
    pins.update({prefix+'Info.plist':'47afedef8f843888d31f6d7dd8fbf3451dae461aa62ecabf45e9ead231da2ee2',prefix+'MacOS/N24Ether':'575ea952a35c2e2b9ef4e2ac6c68ab6310a2dac8b0cbec9ffad20dd1933baed9',
        prefix+'Resources/GPL-2.0.txt':'e6d6a009505e345fe949e1310334fcb0747f28dae2856759de102ab66b722cb4'})
    prefix='Kexts/N24Radeon.kext/Contents/'
    pins.update({prefix+'Info.plist':'660dd28733f0778c7ac76735b1a9661fa8f2e4f5b95f687a9146faba93903fd8',prefix+'MacOS/N24Radeon':'a3ee15005eeafd5f842a566c89a7c409e02bcea5d2c8b9052d4762715558abd7',
        prefix+'Resources/LICENSE':'cce8587d54b22332c3d1150c43813e88171d8aae905436e58d38707cd94404cd',prefix+'Resources/LICENSE-AMD.txt':'95944ca788030e856a8f425e7f2de78354897a01c52964e045d07af944ec7b63',
        prefix+'Resources/Lilu-LICENSE.txt':'74c3ca48189b796b0d262866e67de8efba77a71516667ce68dc3a8f13c2a3c57'})
    prefix='Kexts/N24BT.kext/Contents/'
    pins.update({prefix+'Info.plist':'cbf7ed526c15948e13fae17169e04e20075aa800d7aeb38b407da60485444c0c',prefix+'MacOS/N24BT':'afb8c760f0aa0e00923c4dcc6a130afff6d75b2c1cc816e1a58c4424f88caf6d',
        prefix+'Resources/LICENCE.rtlwifi_firmware.txt':'a61351665b4f264f6c631364f85b907d8f8f41f8b369533ef4021765f9f3b62e',
        prefix+'Resources/GPL-3.0.txt':'3972dc9744f6499f0f9b2dbf76696f2ae7ad8af9b23dde66d6af86c9dfb36986'})
    prefix='Kexts/N24Air.kext/Contents/'
    pins.update({prefix+'Info.plist':matches['N24Air/board'],
        prefix+'MacOS/N24Air':'eda3d341de182e14f6dbefcd62efa6ce7020793b67b4336715a6498433895ff7',
        prefix+'Resources/GPL-2.0.txt':'8177f97513213526df2cf6184d8ff986c675afb514d4e68a404010521b880643',
        prefix+'Resources/LICENCE.rtlwifi_firmware.txt':'f0f60e6d425b98fc1cb25eaf0668e3a3aa972c1b6b13d8cd1d365cd52d0c71d3',
        prefix+'Resources/NOTICE.txt':'1a11e369362156a5c4206645d6ce5fe4ed7f7d98b0cb755a9433c249bf08c15e'})
    require(hashes.get('N24/N24Input.app/Contents/MacOS/InputDesk')=='af63e3d6afd5ea4d9b03d01b39c1ab9d481d7e8577bfded3a3453e1f0d202c36','N24Input app pin')
    require(hashes.get('N24/N24Input.app/Contents/Info.plist')=='3c39628ab73c107d29ab355c5fe8723c6630a8820198f9710317d3da3badfc86','N24Input app identity')
    require(hashes.get('N24/N24Air.app/Contents/MacOS/AirDesk')=='b463eae0dadbc53b857945b860730c994729b2600fb8ea15796bc27f898ef770','N24Air app pin')
    require(hashes.get('N24/N24Air.app/Contents/Info.plist')=='106079a922457d4ace90777ae43a024eb5ce4b4af372b345f9e782d17c7065f7','N24Air app identity')
    note=get('N24-Readme.txt').decode('utf8')
    require('PciRoot(' not in note and 'PCIROOT(' not in note and 'SystemSerialNumber' not in note,'driver summary privacy')
    tagged=set()
    mapfile='EFI/N24B/Kexts/B550Ports.kext/Contents/Info.plist'
    tested=sata and mapfile in hashes
    identity=set()
    phases=set()
    for k in sorted(hashes):
        m=re.fullmatch(r'EFI/(OC|N24[BRTWFSMCLKHVGEDPNJYIOQUXZ])/config\.plist',k)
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
        extended=code in 'BRTWFLKHGEDPNJYIOQUXZ'
        require(('RestrictEvents.kext' in names)==extended and ('B550Ports.kext' not in names or extended),'safe paths')
        if tested and extended:
            expected='PciRoot(0x0)/Pci(0x1,0x2)/Pci(0x0,0x0)/Pci(0x8,0x0)/Pci(0x0,0x0)'
            require(props=={expected:{'built-in':b'\x01'}} and ('LucyRTL8125Ethernet.kext' if code=='E' else 'N24Ether.kext' if code=='Z' else 'RTL812xLucy.kext') in names,'onboard LAN property type / path')
            tagged.add(code)
        else:require(props=={},'unexpected property '+code)
        require(c['NVRAM']['Add']['7C436110-AB2A-4BBB-A880-FE41995C9F82']['csr-active-config']==bytes(4) and
                not c['NVRAM']['WriteFlash'] and c['Misc']['Security']['DmgLoading']=='Signed','NVRAM and recovery policy')
    require('A' in phases and len(identity)==1,'consistent platform')
    if sata:
        expected=set('ABRTWFSMCLKHVGEDPNJYIOQUXZ')
        require('0BDA:8922' in note and '10EC:8922' in note and '共 26 项' in note and 'RTL812xLucy 1.1.4' in note,'matching driver summary')
        require(phases==expected and get('N24MENU.TXT')==b'ABRTWFSMCLKHVGEDPNJYIOQUXZ\n','SATA full fixture')
    if tested:require(tagged==set('BRTWFLKHGEDPNJYIOQUXZ') and len(phases)==26,'tag set')
    print('PASS independently verified',len(phases),'driver lists, binaries, firmware, device IDs, boot flags and versions.')
    print('PASS',('GO' if full else 'no GO'), 'POST, desktop seals, 5 Mach-O programs, shared identity and',len(tagged),'tagged LAN profiles.',flush=True)
