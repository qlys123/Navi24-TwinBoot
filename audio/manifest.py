# SPDX-License-Identifier: BSD-3-Clause
"""Generate only the standard IOResources service and its curated board layouts."""
import plistlib,sys
from pathlib import Path
def manifest(source):
 key='org.navi24lab.N24ALC'
 pins=plistlib.loads((source/'AppleALC/pins.plist').read_bytes())
 if len(pins)!=15:raise ValueError('layout count')
 svc=dict(CFBundleIdentifier=key,IOClass='N24ALC',IOMatchCategory='N24ALC',IOProviderClass='IOResources',
          IOResourceMatch='IOKit',HDAConfigDefault=pins)
 deps={'as.vit9696.Lilu':'1.7.2','com.apple.iokit.IOPCIFamily':'2.9'}
 deps.update({'com.apple.kpi.'+n:'20.0.0' for n in ['bsd','iokit','libkern','mach','unsupported']})
 return plistlib.dumps(dict(CFBundleDevelopmentRegion='en',CFBundleExecutable='N24ALC',
    CFBundleIdentifier=key,CFBundleInfoDictionaryVersion='6.0',CFBundleName='N24ALC',CFBundlePackageType='KEXT',
    CFBundleShortVersionString='1.0.0',CFBundleVersion='1.0.0',OSBundleCompatibleVersion='1.0.0',
    OSBundleRequired='Root',OSBundleLibraries=deps,IOKitPersonalities={key:svc}))
if __name__=='__main__':
 root=Path(sys.argv[1]).resolve()
 with (root/'N24ALC.plist').open('xb') as f:f.write(manifest(root/'src'))
