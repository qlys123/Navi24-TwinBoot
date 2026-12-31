# SPDX-License-Identifier: GPL-3.0-only
"""Offline macOS x86_64 N24BT build. Pass the pinned Bluetooth source and SDK archives."""
from pathlib import Path
import os,sys,subprocess,concurrent.futures,hashlib,json,argparse
from adapt import extract,adapt
apath=Path(__file__).resolve().parents[1]/"wireless"
sys.path.insert(0,str(apath))
from extract import extract as unpack_headers
ap=argparse.ArgumentParser()
ap.add_argument('source',type=Path,help='verified upstream tag zip')
ap.add_argument('sdk',type=Path,help='AirportRTW V2.3.3 archive for MacKernelSDK headers')
ap.add_argument('output',type=Path,help='new build directory')
ap.add_argument('--zig',required=True,type=Path,help='Zig 0.13 executable')
ap.add_argument('--linker',type=Path,help='optional Apple ld64 with -kext, omit to link separately')
args=ap.parse_args()
zig=args.zig.resolve()
if subprocess.check_output([str(zig),'version']).strip()!=b'0.13.0':raise ValueError("expected Zig 0.13.0")
q=args.output.resolve();s=q/'bt';d=q/'obj'
q.mkdir(parents=True,exist_ok=False);d.mkdir()
extract(args.source,s)
adapt(s)
unpack_headers(args.sdk,q/'sdk')
common=['cc','-target','x86_64-macos.10.15','-c','-nostdinc','-fno-builtin','-mkernel','-mno-red-zone','-mno-sse','-mno-sse2','-mno-mmx','-msoft-float','-fno-stack-protector','-ffreestanding','-DKERNEL','-D__APPLE__','-Wno-ignored-attributes','-Wno-macro-redefined','-Wno-deprecated-declarations','-g0','-O2','-fno-common','-fno-exceptions','-I../sdk/MacKernelSDK/Headers','-isystem',str(zig.parent/'lib/include')]
cpp=['-fapple-kext','-fno-use-cxa-atexit','-Wno-register','-std=gnu++17','-fno-rtti']
def files():
 for f in ('RealtekBluetoothFirmware.cpp','BtRealtek.cpp','USBDeviceController.cpp','BtSlot.cpp'):yield f,cpp
 for f in ('zutil.c','info.c'):yield f,[]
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
 x=subprocess.run([str(zig),'cc','-target','x86_64-macos.10.15','-O2','-g0','-mkernel','-mno-red-zone','-mno-sse','-mno-sse2','-mno-mmx','-msoft-float','-ffreestanding','-fno-stack-protector','-c',str(ir),'-o',str(p)],cwd=s,capture_output=True,timeout=120)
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
 flags=['-arch','x86_64','-kext','-no_uuid','-platform_version','macos','10.15','15.0','-Z','-dead_strip']
 (q/'ld-flags.json').write_text(json.dumps(flags))
 if args.linker:
  subprocess.run([str(args.linker.resolve()),*flags,'-o',str(q/'N24BT.template'),*[str(obj(n)) for n,e in jobs]],cwd=s,check=True)
  print('Template SHA-256',hashlib.sha256((q/'N24BT.template').read_bytes()).hexdigest())
if __name__=='__main__':main()
