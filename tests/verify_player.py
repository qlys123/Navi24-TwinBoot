"""Read metadata from an existing official VLC disk image using 7-Zip standard
output only. Does not install, run, mount, sign or modify any player files.
Usage: python -B verify_player.py 7z.exe vlc-3.0.24-intel64.dmg
"""
if not __debug__:raise SystemExit("Assertions required")
import hashlib,subprocess,sys,plistlib,pathlib
seven,dmg=sys.argv[1:3]
assert pathlib.Path(dmg).stat().st_size==63465193
assert hashlib.sha256(pathlib.Path(dmg).read_bytes()).hexdigest()=='1ef6c903e2dc026d4e58ddf7b2a9ed0eb6f8caf80a9a9f46f96490340b962707'
def item(t):
    p=subprocess.run([seven,'e','-so',dmg,'VLC media player\\VLC.app\\Contents\\'+t],check=True,capture_output=True,timeout=70)
    assert len(p.stdout)>1024
    return p.stdout
p=plistlib.loads(item('Info.plist'))
assert p["CFBundleShortVersionString"]=="3.0.24" and p["CFBundleIdentifier"]=="org.videolan.vlc" and p["CFBundleExecutable"]=="VLC"
print({k:v for k,v in p.items() if k in ('CFBundleIdentifier','CFBundleVersion','CFBundleShortVersionString','LSMinimumSystemVersion','CFBundleExecutable')})
for leaf,values in [('VLC',['75GAHG3SZQ','org.videolan.vlc']),(r'plugins\libvideotoolbox_plugin.dylib',['videotoolbox','videotoolbox-hw-decoder-only']),(r'plugins\libavcodec_plugin.dylib',['avcodec-hw']), (r'lib\libvlccore.9.dylib',['ignore-config','metadata-network-access','media-library'])]:
    data=item('MacOS\\'+leaf)
    assert data[:4]==bytes.fromhex('CFFAEDFE')
    assert all(b'\0'+v.encode()+b'\0' in data for v in values)
    print(leaf,len(data),'expected identifiers or option names present')
print('PASS pinned Intel disk image, metadata and option strings only. The Mac must check signing and test playback.')
