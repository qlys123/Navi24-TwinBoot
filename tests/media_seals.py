"""Independent checks of approved media contents, never a mounted device."""
import re,struct,plistlib,hashlib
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
    tagged=set()
    mapfile='EFI/N24B/Kexts/B550Ports.kext/Contents/Info.plist'
    tested=sata and mapfile in hashes
    identity=set()
    phases=set()
    for k in sorted(hashes):
        m=re.fullmatch(r'EFI/(OC|N24[BRTWFSMCLKH])/config\.plist',k)
        if not m:continue
        code='A' if m[1]=='OC' else m[1][-1]
        phases.add(code)
        c=plistlib.loads(get(k))
        generic=c['PlatformInfo']['Generic']
        identity.add(tuple(generic[n] for n in ('SystemUUID','SystemSerialNumber','MLB','ROM')))
        props=c['DeviceProperties']['Add']
        names=[z['BundlePath'] for z in c['Kernel']['Add'] if z['Enabled']]
        extended=code in 'BRTWFLKH'
        require(('RestrictEvents.kext' in names)==extended and ('B550Ports.kext' not in names or extended),'safe paths')
        if tested and extended:
            expected='PciRoot(0x0)/Pci(0x1,0x2)/Pci(0x0,0x0)/Pci(0x8,0x0)/Pci(0x0,0x0)'
            require(props=={expected:{'built-in':b'\x01'}} and 'LucyRTL8125Ethernet.kext' in names,'onboard LAN property type / path')
            tagged.add(code)
        else:require(props=={},'unexpected property '+code)
        require(c['NVRAM']['Add']['7C436110-AB2A-4BBB-A880-FE41995C9F82']['csr-active-config']==bytes(4) and
                not c['NVRAM']['WriteFlash'] and c['Misc']['Security']['DmgLoading']=='Signed','NVRAM and recovery policy')
    require('A' in phases and len(identity)==1,'consistent platform')
    if tested:require(tagged==set('BRTWFLKH') and len(phases)==12,'tag set')
    print('PASS',('GO' if full else 'no GO'), 'POST, desktop seals, 3 Mach-O programs, shared identity and',len(tagged),'tagged LAN profiles.',flush=True)
