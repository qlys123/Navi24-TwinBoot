"""Check Apple-supplied prelink metadata only, without loading any kernel code."""
import plistlib,sys,pathlib,hashlib
bundle="com.apple.iokit.IONVMeFamily"
def prelinks(path):
    raw=path.read_bytes()
    i=raw.find(b'</plist>',raw.find(b'<key>_PrelinkInfoDictionary</key>'))
    a=raw.rfind(b'<plist',0,i)
    assert i>a>=0
    return plistlib.loads(raw[a:i+8])['_PrelinkInfoDictionary']
def inspect(root):
    count=0
    for k in ('BootKernelExtensions.kc','BaseSystemKernelExtensions.kc','OS-Boot.kc','OS-SystemKernelExtensions.kc'):
        table=prelinks(root/k)
        providers=[t for t in table if t.get('CFBundleIdentifier')==bundle]
        clients=[t['CFBundleIdentifier'] for t in table if bundle in str(t.get('OSBundleLibraries',{}))]
        print(k,len(table),'entries, NVMe providers',len(providers),'declared dependents',clients)
        assert not clients
        if providers:
            assert len(providers)==1
            row=providers[0];count+=1
            print('  IONVMeFamily',row['CFBundleVersion'],'kmod present',bool(row.get('_PrelinkKmodInfo')))
            assert row.get('_PrelinkKmodInfo')
            assert row['IOKitPersonalities']['GenericNVMeSSD']['IOPCIClassMatch']=='0x01080200&0xffffff00'
        for t in table:
            if 'AHCI' in t.get('CFBundleIdentifier','') and 'IOKitPersonalities' in t:
                print('  SATA provider',t['CFBundleIdentifier'])
                for n,c in t['IOKitPersonalities'].items():
                    if c.get('IOPCIClassMatch') or 'AMD' in n:print('   ',n,c.get('IOPCIClassMatch',''),c.get('IOPCIPrimaryMatch',''))
    assert count==2
    print('PASS  Prelink metadata only. These checks cannot prove disk isolation or AHCI operation.')
if __name__=='__main__':inspect(pathlib.Path(sys.argv[1]))
