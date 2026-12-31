# SPDX-License-Identifier: BSD-3-Clause
"""Build a firmware-free, x86_64 macOS 11+ plugin for use on Darwin 24."""
from pathlib import Path
import os,sys,subprocess,concurrent.futures,hashlib,json,argparse
from adapt import extract,headers,adapt
ap=argparse.ArgumentParser()
for name in ['source','lilu','sdk','output']:ap.add_argument(name,type=Path)
ap.add_argument('--zig',required=True,type=Path,help='Zig 0.13 executable')
ap.add_argument('--linker',type=Path,help='optional Apple ld64 with -kext, omit to link separately')
args=ap.parse_args()
zig=args.zig.resolve()
if subprocess.check_output([str(zig),'version']).strip()!=b'0.13.0':raise ValueError("expected Zig 0.13.0")
q=args.output.resolve();s=q/'src';d=q/'obj'
q.mkdir(parents=True,exist_ok=False);d.mkdir()
extract(args.source,s)
adapt(s)
headers(args.lilu,args.sdk,s)
common=['cc','-target','x86_64-macos.11.0','-c','-nostdinc','-Os','-mkernel','-fno-builtin','-fno-common','-msoft-float','-mno-red-zone','-mno-sse','-mno-sse2','-mno-mmx','-ffreestanding','-fvisibility=hidden','-fno-asynchronous-unwind-tables','-fno-stack-protector','-Wall','-Wextra','-Wno-unused-parameter','-Wno-inconsistent-missing-override','-DKERNEL','-DKERNEL_PRIVATE','-DDRIVER_PRIVATE','-DAPPLE','-DNeXT','-DPRODUCT_NAME=N24ALC','-DMODULE_VERSION=1.0.0','-DLILU_KEXTPATCH_SUPPORT','-Isdk/Headers','-isystem','deps/Lilu','-isystem',str(zig.parent/'lib/include'),'-IAppleALC','-DHAVE_ANALOG_AUDIO','-g0']
cpp=['-std=gnu++14','-fapple-kext','-fno-exceptions','-fno-rtti','-fcheck-new','-fno-use-cxa-atexit']
def files():
 for name in ['kern_start.cpp','kern_alc.cpp','kern_resources.cpp']:
  yield 'AppleALC/'+name,cpp
 yield 'deps/Lilu/Library/plugin_start.cpp',cpp
 yield 'AppleALC/info.c',[]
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
  subprocess.run([str(args.linker.resolve()),*flags,'-o',str(q/'N24ALC'),*[str(obj(n)) for n,e in jobs]],cwd=s,check=True)
  print('Template SHA-256',hashlib.sha256((q/'N24ALC').read_bytes()).hexdigest())
if __name__=='__main__':main()
