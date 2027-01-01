# SPDX-License-Identifier: GPL-2.0-or-later
"""Clean room for compiling the GPL N24Air derivative with Zig 0.13.
No network or firmware is used. Output is a template without radio firmware.
"""
from pathlib import Path
import os,sys,subprocess,concurrent.futures,hashlib,json,argparse
from extract import extract
from patch import adapt
ap=argparse.ArgumentParser()
ap.add_argument('source',type=Path,help='verified upstream tag zip')
ap.add_argument('output',type=Path,help='new build directory')
ap.add_argument('--zig',required=True,type=Path,help='Zig 0.13 executable')
ap.add_argument('--linker',type=Path,help='optional Apple ld64 with -kext, omit to link separately')
args=ap.parse_args()
zig=args.zig.resolve()
if subprocess.check_output([str(zig),'version']).strip()!=b'0.13.0':raise ValueError("expected Zig 0.13.0")
q=args.output.resolve();s=q/'rtw';d=q/'obj'
q.mkdir(parents=True,exist_ok=False);d.mkdir()
extract(args.source,s)
adapt(args.source,s)
rt='rtw/hal_rtw89';comp=rt+'/compat';driver=rt+'/driver'
common=['cc','-target','x86_64-macos.10.15','-c','-nostdinc','-fno-builtin','-mkernel','-mno-red-zone','-mno-sse','-mno-sse2','-mno-mmx','-msoft-float','-fno-stack-protector','-ffreestanding','-DKERNEL','-D__APPLE__','-Wno-ignored-attributes','-Wno-macro-redefined','-Wno-deprecated-declarations','-g0','-O2','-fno-common','-fno-exceptions','-IMacKernelSDK/Headers','-isystem',str(zig.parent/'lib/include'),'-include','include/AirportRTWDiagnostics.h']
low=['-I'+comp,'-I'+comp+'/linux','-I'+rt,'-include',comp+'/rtw89_compat.h','-I'+driver,'-DRTW89_MACOS=1','-D__KERNEL__','-Wno-int-conversion','-Wno-incompatible-pointer-types']
high=['-D__PRIVATE_SPI__','-Irtw80211/openbsd','-Irtw80211','-Irtw80211/linux','-Iinclude','-I'+rt,'-I'+comp,'-I'+driver,'-include','rtw/PrivateSPI.pch','-DIEEE80211_STA_ONLY','-DITLWM_VERSION="1.2.0"','-DGIT_COMMIT="N24Air"']
cpp=['-fapple-kext','-fno-use-cxa-atexit','-Wno-register','-std=gnu++17','-fno-rtti']
def init():
 (s/'slot.c').write_text('''// SPDX-License-Identifier: GPL-2.0-or-later
#include "fw_blobs.h"
__attribute__((used,section("__TEXT,__n24firmware"),aligned(16)))
const uint8_t n24_firmware_slot[789572]="N24A-RTL8922A-FW-SLOT-v1";
const struct rtw88_fw_blob rtw88_fw_blobs[]={{"rtw8922a_fw-4.bin",n24_firmware_slot,789572,1849226},{0,0,0,0}};
''')
 (s/'info.c').write_text('''// SPDX-License-Identifier: GPL-2.0-or-later
#include <mach/mach_types.h>
#include <mach/kmod.h>
// The 64-bit loader invokes the static init/term sections itself.
static kern_return_t n24Start(kmod_info_t *k,void *data){(void)k;(void)data;return KERN_SUCCESS;}
static kern_return_t n24Stop(kmod_info_t *k,void *data){(void)k;(void)data;return KERN_SUCCESS;}
KMOD_EXPLICIT_DECL(org.navi24lab.N24Air,"1.2.0",n24Start,n24Stop)
__private_extern__ int _kext_apple_cc=__APPLE_CC__;
''')
def files():
 for path in sorted((s/driver).glob('*.c')):
  if path.stem not in ('debug','wow') and not path.stem.startswith('rtw885'):yield path.relative_to(s).as_posix(),low
 for f in ['rtw88_compat.c','rtw89_compat.c']:yield comp+'/'+f,low
 for f in [comp+'/rtw88_firmware.c','slot.c']:yield f,['-I'+comp]
 for path in sorted((s/'rtw80211').rglob('*')):
  if path.suffix not in ('.c','.cpp') or 'sae' in path.parts:continue
  yield path.relative_to(s).as_posix(),high+cpp+['-x','c++']
 for f in ['include/HAL/ItlHalService.cpp','rtw/RTWCore.cpp','rtw/RTWEthernetController.cpp','rtw/pm.cpp']+[p.relative_to(s).as_posix() for p in sorted((s/rt).glob('*.cpp'))]:
  yield f,high+cpp
 sae='rtw80211/sae'
 flags=['-include',sae+'/namespace.h','-std=gnu11',*['-I'+sae+'/'+n for n in ['compat','third_party/hostap/src','third_party/hostap/src/utils','third_party/hostap/src/common','third_party/mbedtls/include','third_party/mbedtls/library','','compat/kernel_libc']],'-DMBEDTLS_CONFIG_FILE="rtw_sae_mbedtls_config.h"']
 for f in ['third_party/hostap/src/common/sae','third_party/hostap/src/common/dragonfly','rtw_sae','rtw_sae_hostap','rtw_sae_wpabuf','rtw_sae_crypto']+['third_party/mbedtls/library/'+n for n in ['bignum','bignum_core','ecp','ecp_curves','constant_time','platform_util']]:yield sae+'/'+f+'.c',flags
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
 init();jobs=list(files())
 (q/'objects.json').write_text(json.dumps([obj(n).name for n,x in jobs]))
 with concurrent.futures.ThreadPoolExecutor(5) as pool:
  status=list(pool.map(compile1,jobs))
 print('Jobs',len(jobs),'failures',sum(bool(rc) for rc in status),'objects',sum(obj(n).is_file() for n,x in jobs))
 if any(status):raise SystemExit(1)
 flags=['-arch','x86_64','-kext','-no_uuid','-platform_version','macos','10.15','15.0','-Z','-dead_strip']
 (q/'ld-flags.json').write_text(json.dumps(flags))
 if args.linker:
  subprocess.run([str(args.linker.resolve()),*flags,'-o',str(q/'N24Air.template'),*[str(obj(n)) for n,e in jobs]],cwd=s,check=True)
  print('Template SHA-256',hashlib.sha256((q/'N24Air.template').read_bytes()).hexdigest())
if __name__=='__main__':main()
