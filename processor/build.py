# SPDX-License-Identifier: BSD-3-Clause
"""Build a firmware-free, x86_64 macOS 11+ plugin for use on Darwin 24."""
from pathlib import Path
import os,sys,subprocess,concurrent.futures,hashlib,json,argparse
import shutil,zipfile,plistlib
ap=argparse.ArgumentParser()
for name in ['sdk','output']:ap.add_argument(name,type=Path)
ap.add_argument('--zig',required=True,type=Path,help='Zig 0.13 executable')
ap.add_argument('--linker',type=Path,help='optional Apple ld64 with -kext, omit to link separately')
args=ap.parse_args()
zig=args.zig.resolve()
if subprocess.check_output([str(zig),'version']).strip()!=b'0.13.0':raise ValueError("expected Zig 0.13.0")
q=args.output.resolve();s=q/'src';d=q/'obj'
q.mkdir(parents=True,exist_ok=False);d.mkdir()
if hashlib.sha256(args.sdk.read_bytes()).hexdigest()!='f028466e8a18cae2e95724152f915a44afc6352a8a80ae3d85567c55b6c1d60d':raise ValueError("MacKernelSDK hash")
with zipfile.ZipFile(args.sdk) as z:
 if z.comment!=b'3f750085caa17ec3a7880f11c11bf4f48cd6a164':raise ValueError('SDK revision')
 for i in z.infolist():
  if i.is_dir():continue
  rel=i.filename.split('/',1)[1]
  if not rel.startswith('Headers/'):continue
  f=s/'sdk'/rel
  if not f.resolve().is_relative_to(s) or f.exists():raise ValueError(rel)
  f.parent.mkdir(exist_ok=True,parents=True);f.write_bytes(z.read(i))
for n in ['N24Zen.cpp','Meter.hpp','N24Package.h','info.c']:
 shutil.copyfile(Path(__file__).parent/n,s/n)
key='org.navi24lab.N24Zen'
svc=dict(CFBundleIdentifier=key,IOClass='N24Zen',IOMatchCategory='N24Zen',IOProviderClass='IOResources',IOResourceMatch='IOKit')
deps={'com.apple.kpi.'+n:'20.0.0' for n in ['bsd','iokit','libkern','mach','unsupported']}
info=dict(CFBundleDevelopmentRegion='en',CFBundleExecutable='N24Zen',CFBundleIdentifier=key,
 CFBundleInfoDictionaryVersion='6.0',CFBundleName='N24Zen',CFBundlePackageType='KEXT',
 CFBundleShortVersionString='1.0.0',CFBundleVersion='1.0.0',OSBundleCompatibleVersion='1.0.0',
 OSBundleRequired='Root',OSBundleLibraries=deps,IOKitPersonalities={key:svc})
(q/'N24Zen.plist').write_bytes(plistlib.dumps(info))
common=['cc','-target','x86_64-macos.11.0','-c','-nostdinc','-Os','-mkernel','-fno-builtin','-fno-common','-msoft-float','-mno-red-zone','-mno-sse','-mno-sse2','-mno-mmx','-ffreestanding','-fvisibility=hidden','-fno-asynchronous-unwind-tables','-fno-stack-protector','-Wall','-Wextra','-Wno-unused-parameter','-Wno-inconsistent-missing-override','-DKERNEL','-DKERNEL_PRIVATE','-DDRIVER_PRIVATE','-DAPPLE','-DNeXT','-Isdk/Headers','-isystem',str(zig.parent/'lib/include'),'-g0']
cpp=['-std=gnu++14','-fapple-kext','-fno-exceptions','-fno-rtti','-fcheck-new','-fno-use-cxa-atexit']
def files():
 yield 'N24Zen.cpp',cpp
 yield 'info.c',[]
def obj(name):return d/(name.replace('/','-')+'.o')
def preserve_exit(name,extra,p):
 ir=p.with_suffix('.ll')
 x=subprocess.run([str(zig),*common,*extra,'-emit-llvm','-S',name,'-o',str(ir)],cwd=s,capture_output=True,timeout=120)
 if x.returncode:raise ValueError(x.stderr[:180])
 source=ir.read_text(encoding='utf8')
 # Upstream LLVM before full kext support turns @llvm.global_dtors into calls
 # to a user-space runtime. Preserve the single original destructor in Mach-O.
 before='@llvm.global_dtors = appending global [1 x { i32, ptr, ptr }] [{ i32, ptr, ptr } { i32 65535, ptr @_GLOBAL__D_a, ptr null }]'
 if source.count(before)!=1 or '@llvm.used =' in source:raise ValueError('unknown global destructor list '+name)
 after='@n24term = internal global ptr @_GLOBAL__D_a, section "__DATA,__mod_term_func,mod_term_funcs", align 8\n@llvm.used = appending global [1 x ptr] [ptr @n24term], section "llvm.metadata"'
 ir.write_text(source.replace(before,after),encoding='utf8',newline='\n')
 x=subprocess.run([str(zig),'cc','-target','x86_64-macos.11.0','-O2','-g0','-mkernel','-mno-red-zone','-mno-sse','-mno-sse2','-mno-mmx','-msoft-float','-ffreestanding','-fno-stack-protector','-c',str(ir),'-o',str(p)],cwd=s,capture_output=True,timeout=120)
 if x.returncode:raise ValueError(x.stderr[:360])
 blob=p.read_bytes()
 assert b'___cxa_atexit' not in blob and b'__mod_init_func' in blob and b'__mod_term_func' in blob,name
def compile1(arg):
 name,extra=arg;p=obj(name)
 x=subprocess.run([str(zig),*common,*extra,name,'-o',str(p)],cwd=s,capture_output=True,timeout=260)
 p.with_suffix('.txt').write_bytes(x.stderr+x.stdout)
 if x.returncode:
  msg=x.stderr.decode('utf8','replace')
  print(name,'>>',next((x.strip()[:140] for x in msg.splitlines() if 'error:' in x),msg[:100]),flush=True)
 elif b'___cxa_atexit' in p.read_bytes():preserve_exit(name,extra,p)
 return x.returncode
def main():
 jobs=list(files())
 (q/'objects.json').write_text(json.dumps([obj(n).name for n,x in jobs]))
 with concurrent.futures.ThreadPoolExecutor(5) as pool:
  status=list(pool.map(compile1,jobs))
 print('Jobs',len(jobs),'failures',sum(bool(rc) for rc in status),'objects',sum(obj(n).is_file() for n,x in jobs))
 if any(status):raise SystemExit(1)
 flags=['-arch','x86_64','-kext','-no_uuid','-platform_version','macos','11.0','15.0','-Z','-dead_strip']
 (q/'ld-flags.json').write_text(json.dumps(flags))
 if args.linker:
  subprocess.run([str(args.linker.resolve()),*flags,'-o',str(q/'N24Zen'),*[str(obj(n)) for n,e in jobs]],cwd=s,check=True)
  raw=(q/'N24Zen').read_bytes()
  if b'_kmod_info'+bytes(1) not in raw or b'org.navi24lab.N24Zen' not in raw:raise ValueError('kmod entry')
  print('Driver SHA-256',hashlib.sha256(raw).hexdigest())
if __name__=='__main__':main()
