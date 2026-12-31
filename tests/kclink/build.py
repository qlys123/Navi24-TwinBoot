"""Rebuild the host-only OpenCore link check from pinned source archives.
Use Python 3.11+, Zig 0.13.0 and Windows x64. No network access.
"""
from pathlib import Path,PurePosixPath
import os,sys,subprocess,concurrent.futures,hashlib,re,zipfile
w=Path(__file__).resolve().parent
if not __debug__ or sys.platform!='win32' or len(sys.argv)!=4:
    sys.exit('build.py SOURCE_ZIP_FOLDER ZIG_EXE NEW_BUILD_FOLDER')
v,zig,d=[Path(n).resolve() for n in sys.argv[1:]]
assert v.is_dir() and zig.is_file() and not d.exists()
assert subprocess.check_output([zig,'version'],text=True).strip()=='0.13.0'
d.mkdir()
def prep(n,s,tag,dirs):
 f=v/(n+'.zip')
 assert hashlib.sha256(f.read_bytes()).hexdigest()==s
 folder=d/tag
 with zipfile.ZipFile(f) as a:
  assert sum(x.file_size for x in a.infolist())<300000000
  for i in a.infolist():
   if i.is_dir():continue
   sub=i.filename.split('/',1)[1]
   if not sub.startswith(dirs) or not sub.endswith(('.c','.h','.inc','Makefile')):continue
   assert re.fullmatch(r'[a-zA-Z0-9_.+ /-]+',sub) and '..' not in PurePosixPath(sub).parts and i.external_attr>>28 in (8,0)
   dest=folder/sub;assert dest.resolve().is_relative_to(folder)
   dest.parent.mkdir(parents=True,exist_ok=True)
   dest.write_bytes(a.read(i))
prep('OcSrc','ef6eaa0c1b63db7daad2da189a4383610fa9177ebaf76650ad2c8d1a7968b76d','oc',('User/','Library/','Include/'))
prep('audk','8b107e7b158fbdc9b857ec658f4e6441614496efa05b6db2bcb85ae4e80a3f21','udk',('MdePkg/','MdeModulePkg/','UefiCpuPkg/'))
make=(d/'oc/User/Makefile').read_text()
inc=['-I'+x.replace('$(OC_USER)','oc').replace('$(UDK_PATH)','udk').replace('$(UDK_ARCH)','X64') for x in re.findall(r'^SHARED_CFLAGS\s*\+=.*$',make.replace('\tSHARED_CFLAGS','SHARED_CFLAGS'),re.M) for x in re.findall(r'-I(\$\(\S+)',x)]
dirs=['oc/User/Library']+[p.replace('$(OC_USER)','oc').replace('$(UDK_PATH)','udk').replace('$(UDK_ARCH)','X64') for p in re.findall(r'(\$\((?:OC_USER|UDK_PATH)\)/[^:$\s]+(?:\$\([A-Z_]+\))?)',make[make.index('VPATH   +='):])]
files='''UefiLib UefiLibPrint CpuDeadLoop BaseDebugPrintErrorLevelLib DebugLib PrintLib PrintLibInternal String SafeString SwapBytes16 SwapBytes32 LinkedList HighBitSet32 HighBitSet64 GetPowerOfTwo32 GetPowerOfTwo64 SafeIntLib DevicePathUtilities UefiDevicePathLib DevicePathToText DevicePathFromText BitField CheckSum UefiSortLib QuickSort CommonMemoryAllocationLib CommonMemoryAllocationLibEx BaseMemoryProfileLibNull UserBaseMemoryLib UserBootServices UserGlobalVar UserMath UserMisc UserPcd UserUnicodeCollation UserOcDummy UserEvent BaseMath BaseBitOverflow BaseNativeOverflow BaseTripleOverflow BaseAlignment OcSerializeLib OcTemplateLib OcXmlLib OcAsciiLib OcUnicodeLib CxxSymbols MachoFat Header Macho32 Macho64 Relocations Symbols OcUnicodeCollationEngCommon KmodInfoOnly KxldState PrelinkedKext PrelinkOnly Vtables Link KernelCollection'''.split()
# Build the loader's normal symbol/relocation path alone. Neither patching,
# quirks nor kernel changes unrelated to loading a kext are linked.
lib=d/'oc/Library/OcAppleKernelLib'
original=(lib/'PrelinkedContext.c').read_text()
pre=original[:original.index('\nEFI_STATUS\nPrelinkedContextApplyPatch (')]
code=(lib/'KextPatcher.c').read_text()
fn1=code[:code.index('\n}',code.index('\nGetTextBaseOffset ('))+2]
fn2=code[code.index('\nBOOLEAN\nKextFindKmodAddress ('):]
for name,src in [('KmodInfoOnly',fn1+'\n'+fn2),('PrelinkOnly',pre)]:
 out=lib/(name+'.c')
 assert not out.exists()
 out.write_text(src,encoding='utf8')
def get(n):
 if n=='KernelLinkCheck':return w/(n+'.c')
 for di in dirs:
  if (d/di/(n+'.c')).is_file():return d/di/(n+'.c')
 return None
missing=[n for n in files if not get(n)]
assert not missing, 'Source files missing: '+repr(missing)
tasks=[(get(n),d/(n+'.o')) for n in files+['KernelLinkCheck'] if get(n)]
opts=[str(zig),'cc','-target','x86_64-windows-gnu','-O2','-fshort-wchar','-DEFIUSER','-DENTRY_POINT=main','-DNO_MSABI_VA_FUNCS','-DOC_TARGET_DEBUG','-ffunction-sections','-fdata-sections',*inc,'-include','oc/User/Include/UserPcd.h','-include','oc/User/Include/UserGlobalVar.h']
def compile1(x):
 f,o=x
 t=subprocess.run([*opts,'-c',str(f),'-o',str(o)],capture_output=True,cwd=d,timeout=90)
 o.with_suffix('.log').write_bytes(t.stderr)
 if t.returncode:print(o.name,next((v[:130] for v in t.stderr.decode('utf8','replace').splitlines() if 'error:' in v),'failed'))
 return t.returncode
with concurrent.futures.ThreadPoolExecutor(5) as ex:
 if any(list(ex.map(compile1,tasks))):sys.exit(3)
print('Objects',len(tasks))
t=subprocess.run([str(zig),'cc','-target','x86_64-windows-gnu','-O2','-Wl,--gc-sections',*[str(o) for f,o in tasks],'-o',str(d/'KcCheck.exe')],capture_output=True,cwd=d)
(d/'link.log').write_bytes(t.stderr)
print(t.returncode, t.stderr.decode('utf8','replace')[:940])
sys.exit(t.returncode)
