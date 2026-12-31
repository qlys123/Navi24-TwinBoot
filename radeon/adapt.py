# SPDX-License-Identifier: BSD-3-Clause
"""Offline source adapter for N24Radeon on the single-743F target."""
from pathlib import Path
import hashlib,zipfile,shutil
here=Path(__file__).resolve().parent
def source(path,sha,commit):
 if not __debug__ or hashlib.sha256(path.read_bytes()).hexdigest()!=sha:raise ValueError(path.name)
 z=zipfile.ZipFile(path)
 if z.comment.decode()!=commit:raise ValueError('archive revision')
 return z
def prep(arc,t,only):
 for x in arc.infolist():
  if x.is_dir():continue
  n=x.filename.split('/',1)[1]
  if not only(n):continue
  f=t/n
  if not f.resolve().is_relative_to(t) or f.exists():raise ValueError(n)
  f.parent.mkdir(parents=True,exist_ok=True);f.write_bytes(arc.read(x))
def cut(s,start,end,body):
 assert s.count(start)==1 and s.count(end)==1,(start,end)
 a=s.index(start);b=s.index(end,a)
 return s[:a]+body+s[b:]
def one(s,start,body):
 assert s.count(start)==1,start
 return s.replace(start,body)
def extract(archive,t):
 with source(archive,'b9d3eb1a8ebabc2a6a515704269abd5c0e472990a1dc975ac852892a8acb1eb2','2e3ee15a991ca1a829f873405604401ff1d8591a') as z:
  prep(z,t,lambda x:x in ('LICENSE','kext/driver.cpp','kext/start_values.hpp','kext/LICENSE-AMD.txt','kext/Info.plist') or (x.startswith('kext/test/') and x.endswith(('.hpp','.h'))))
 for n in ['firmware.hpp','N24Report.hpp','N24Match.hpp','info.c','slot.c']:shutil.copyfile(here/n,t/'kext'/n)
def headers(lilu,sdk,t):
 with source(lilu,'619d50fcd29e9e7c999daa9ab393707911ed012237738168ca7cee6f863df08e','05001c3997eb2d7f342ebf006068702732710e37') as z:
  prep(z,t/'deps',lambda x:(x.startswith('Lilu/Headers/') and x.rsplit('/',1)[1] not in ('hde32.h','hde64.h','capstone')) or x in ('Lilu/Library/plugin_start.cpp','LICENSE.txt'))
  cc=t/'deps/Lilu/Library/plugin_start.cpp'
  # Match the printf parameter type used by the two diagnostic messages.
  text=cc.read_text(encoding='utf8')
  assert text.count('%d", error);')==2
  cc.write_text(text.replace('%d", error);','%d", static_cast<int>(error));'),encoding='utf8',newline='\n')
  # Git stores this single header as a relative symlink. Use the archived
  # bytes by their fixed name, without creating or following filesystem links.
  raw=z.read('Lilu-05001c3997eb2d7f342ebf006068702732710e37/hde/hde64.h')
  (t/'deps/Lilu/Headers/hde64.h').write_bytes(raw)
 with source(sdk,'f028466e8a18cae2e95724152f915a44afc6352a8a80ae3d85567c55b6c1d60d','3f750085caa17ec3a7880f11c11bf4f48cd6a164') as z:
  prep(z,t/'sdk',lambda x:x.startswith('Headers/') or x=='LICENSE.txt')
def adapt(t):
 p=t/'kext/driver.cpp';s=p.read_text(encoding='utf8')
 s=cut(s,'\t{"RX 6800 family','\t{"RX 6400 family','')
 s=one(s,'arrsize(navi22::securityParts) == SecurityParts && ','')
 s=cut(s,'// All card numbers of the series', 'static const char *pathLibrary','')
 s=cut(s,'static IOService *service;', 'class EXPORT PRODUCT_NAME : public IOService', '#include "N24Report.hpp"\n\n')
 s=cut(s,'\t\tservice = this;', '\tvoid stop(IOService *provider)', '''        if (!bindN24(this)) {
            IOService::stop(provider);
            return false;
        }
        return true;
    }
''')
 s=one(s,'\t\tservice = nullptr;','        unbindN24(this);')
 s=one(s,'\t\tChanges changes(patcher, index, start);',
       '        if (!enterN24(static_cast<unsigned>(which),start,size)) return;\n\t\tChanges changes(patcher, index, start);')
 s=cut(s,'\t\tstate.kexts[which] = !changes.good()', '// RX 6750 GRE 10GB is Navi 22 silicon', '''        const char *answer=!changes.good() ? changes.fault : changes.any() ? "ready" : "nothing to do";
        LOG("%s: %s", kexts[which].id,answer);
        finishN24(static_cast<unsigned>(which),answer);
        return;
    }
}
''')
 s=cut(s,'// RX 6750 GRE 10GB is Navi 22 silicon','static const char *off[]', '#include "N24Match.hpp"\n\n')
 s=one(s,'\t\tkeepSaid();','        if (!initN24()) return;\n\t\tkeepSaid();')
 s=one(s,'IOLog("HackbookRadeon:', 'IOLog("N24Radeon:')
 assert 'trial(' not in s and 'navi22::' not in s
 p.write_text('// N24Radeon 1.0.0, adapted from BSD-3-Clause HackbookRadeon 0.2.2. See LICENSE.\n'+s,encoding='utf8',newline='\n')
