"""Run the OpenCore in-memory link fixture on the emitted startup profiles."""
from pathlib import Path
import subprocess,hashlib,sys,plistlib,json
if not __debug__ or len(sys.argv)!=5:
 sys.exit('profiles.py KC_CHECK_EXE EFI_FOLDER LOCAL_KC_FOLDER NEW_LOG_FOLDER')
exe,root,kernels,dst=[Path(n).resolve() for n in sys.argv[1:]]
lab=exe.parent
assert exe.is_file() and root.is_dir() and kernels.is_dir() and not dst.exists()
dst.mkdir()
dig=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
files=sorted(root.glob('*/config.plist'))
assert len(files)==26 and {f.parent.name for f in files}=={'OC'}|{'N24'+c for c in 'BCDEFGHIJKLMNOPQRSTUVWXYZ'}
summary=[]
for n,h in [('OS-Boot','6e7585bbb5878c2875f6d93e3d9e99c1c669f0ac568e0bf021dbc74dd6e15bd2'),('BootKernelExtensions','1f0dbba16b8de05a620f5c2081916b82aa4ae9e8b8a1a18cf93ce4c446dfaba2')]:
 kc=kernels/(n+'.kc')
 assert dig(kc)==h
 for cfg in files:
  name=cfg.parent.name; items=plistlib.loads(cfg.read_bytes())['Kernel']['Add']
  task=[str(exe),str(kc)]
  assert 1<=len(items)<=24
  for item in items:
   assert item['Enabled'] and item['BundlePath'].endswith('.kext')
   k=item['BundlePath'][:-5];assert k.isascii() and k.isalnum()
   base=cfg.parent/'Kexts'
   meta=plistlib.loads((base/item['BundlePath']/'Contents/Info.plist').read_bytes())
   assert meta.get('CFBundleExecutable')==(None if k=='B550Ports' else k)
   for part in [base/item['BundlePath']/p for p in (item['PlistPath'],item['ExecutablePath']) if p]:
    assert part.is_file() and part.resolve().is_relative_to(root)
   task.extend((str(base),k))
  result=subprocess.run(task,cwd=lab,capture_output=True,timeout=70)
  stdout=result.stdout.decode('utf8','replace').replace('\r','')
  stderr=result.stderr.decode('utf8','replace')
  (dst/(n+'-'+name+'.txt')).write_text(stdout+'\n'+stderr,encoding='utf8')
  if result.returncode or 'PASS read-only KC link, %d modules'%len(items) not in stdout:
   print('Error',name,result.returncode,stdout[-210:],stderr[-130:]);sys.exit(1)
  summary.append({'collection':n,'profile':name,'kexts':len(items),'executables':sum(bool(m['ExecutablePath']) for m in items),'completed':True})
 assert dig(kc)==h
 print(n,'PASS',len(files),'entries,',sum(x['executables'] for x in summary if x['collection']==n),'linked executables plus codeless maps; input SHA unchanged')
(dst/'result.json').write_text(json.dumps(summary,indent=2))
