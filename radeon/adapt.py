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
 for n in ['firmware.hpp','N24Report.hpp','N24Match.hpp','N24Layout.hpp','N24Plan.hpp','N24Display.hpp','N24DcnScan.hpp','N24Engine.hpp','info.c','slot.c']:shutil.copyfile(here/n,t/'kext'/n)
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
        changes.release();
        finishN24(static_cast<unsigned>(which),answer);
        return;
    }
}
''')
 s=cut(s,'// RX 6750 GRE 10GB is Navi 22 silicon','static const char *off[]', '#include "N24Match.hpp"\n\n')
 s=one(s,'\t\tkeepSaid();','        if (!initN24()) return;\n\t\tkeepSaid();')
 s=one(s,'IOLog("HackbookRadeon:', 'IOLog("N24Radeon:')
 # Only the known Sequoia components. No policy change on the MacPro7,1 EFI.
 s=cut(s,"// All changes for one of Apple's drivers.",'// The security processor starts', '#include "N24Layout.hpp"\n#include "N24Plan.hpp"\nstatic unsigned libraryActive;\n\n')
 s=one(s,'if (to && name) {','''const auto ticket=__atomic_load_n(&handoff,__ATOMIC_ACQUIRE);
    if (to && name && (ticket&serving) && __atomic_load_n(&libraryActive,__ATOMIC_ACQUIRE)) {''')
 s=one(s,'lilu_os_memcpy(to, part.data, part.size);','''lilu_os_memcpy(to, part.data, part.size);
            copiedN24(ticket,static_cast<unsigned>(i));''')
 s=one(s,'static StartValues graphicsStartValues', 'static const void *n24Golden[2];\nstatic StartValues graphicsStartValues')
 s=one(s,'\tconst ChipRow *like {nullptr};','''    if (!changes.span(chipRows,sizeof(ChipRow)*Rows) ||
        !changes.span(capabilityRows,sizeof(CapabilityRow)*CapabilityRows) ||
        !changes.span(blocks,11*sizeof(Block)) || !changes.span(twoLists,2*sizeof(void *)))
        return changes.fail("driver table bounds");
    auto original=static_cast<const StartValues *>(twoLists[1]);
    if (!changes.span(original,sizeof(*original)) || original->block!=0xb ||
        !changes.span(original->values,sizeof(StartValue)) || !twoLists[0] ||
        original->end[0] || original->end[1]) return changes.fail("GC defaults");
    const ChipRow *like {nullptr};''')
 s=one(s,'if (chip.small) row.blocks = smallBlocks;', '''if (chip.small) {
                row.blocks=smallBlocks;
                row.startValues=n24Golden;
            }''')
 s=one(s,'changes.put(twoLists + 1, static_cast<const void *>(&graphicsStartValues));',
       'n24Golden[0]=twoLists[0];\n        n24Golden[1]=&graphicsStartValues;')
 s=one(s,'auto block = blocks[i];','if (i>=11) return changes.fail("block table length");\n            auto block = blocks[i];')
 s=one(s,'if (blocks[0].number != FirstBlock','if (used!=9 || blocks[0].number != FirstBlock')
 s=one(s,'if (!kinds) return;','if (!changes.span(kinds,sizeof(Kind)*Kinds)) return changes.fail("kind bounds");')
 s=one(s,'if (entry->size == 0','if (!changes.span(entry,sizeof(*entry)) || !changes.span(entry->version,1) || entry->size == 0')
 s=one(s,'if (!choose) return;','if (!changes.span(choose,0x400,true)) return changes.fail("firmware selector bounds");')
 s=one(s,'if (!mine || power->size','if (!changes.span(power,sizeof(*power)) || !mine || power->size')
 s=one(s,'static void library(Changes &changes) {','#include "N24Engine.hpp"\nstatic void library(Changes &changes) {\n    if (!n24GraphicsResources(changes)) return;')
 s=one(s,'if (make && memcmp(make + 0x91','if (!changes.span(make,0x98,true)) return changes.fail("engine constructor");\n    if (make && memcmp(make + 0x91')
 s=one(s,'static void display(Changes &changes, uint8_t *start, size_t size) {',
       '#include "N24Display.hpp"\nstatic void display(Changes &changes, uint8_t *start, size_t size) {')
 s=one(s,'auto numbers = goal(at + 3);','auto numbers = goal(at + 3);\n    if (!changes.span(numbers,sizeof(five),true)) return changes.fail(why);')
 s=one(s,'if (auto place = changes.only(sources, at, 0x600, why)) changes.put<uint32_t>(place + 7, 2);',
       'auto sourceCount=changes.only(sources,at,0x600,why);\n    if (!sourceCount) return;\n    changes.put<uint32_t>(sourceCount+7,2);')
 s=one(s,'auto table = goal(place + 10);','auto table = goal(place + 10);\n    n24DisplayPlan(changes,at,sourceCount,place,table);\n    if (!changes.good()) return;')
 # Group the upstream declarations in one location without duplicating
 # the original patterns. A future source layout change fails closed.
 labels=['version','clocks','controller','memory','pool','gates']
 declarations=[]
 for tag in labels:
  marker='static const int16_t '+tag+'[]'
  assert s.count(marker)==1
  lo=s.index(marker);hi=s.index('};',lo)+2
  declarations.append(s[lo:hi])
  s=s[:lo]+s[hi:]
 s=one(s,'#include "N24Display.hpp"', '#include "N24Display.hpp"\n#include "N24DcnScan.hpp"')
 anchor='const char *why = "the display code is different";'
 scan='    N24DcnScan scan{'+','.join('N24DcnScan::Key('+k+')' for k in labels)+'};'
 for tag in labels:
  key='changes.only('+tag+', start, size, why)'
  s=one(s,key,'scan.'+tag+'.at')
 s=one(s,anchor,anchor+'\n    '+'\n    '.join(declarations)+'\n'+scan+'''
    if (!scan.search(changes,start,size)) return changes.fail(why);
#ifdef N24_TEST
    // Also run six independent reference reads in the host fixture.
    if ('''+(' ||\n        '.join('changes.only('+k+',start,size,why)!=scan.'+k+'.at' for k in labels))+''')
        return changes.fail("DCN reference mismatch");
#endif
''')
 s=cut(s,'// macOS leaves the screens','static void loaded(', '')
 s=one(s,'\t\tChanges changes(patcher, index, start);','''        if (which==Policy) {finishN24(Policy,"nothing to do");return;}
        if (which==Library) {
            __atomic_store_n(&libraryActive,0u,__ATOMIC_RELEASE);
            newLibrary();
        }
        N24Image image;
        if (!image.read(static_cast<unsigned>(which),start,size)) {
            finishN24(static_cast<unsigned>(which),"unsupported component layout");
            return;
        }
        Changes changes(patcher,index,image);''')
 s=one(s,'if (which == Display) display(changes, text, size);','if (which == Display) display(changes,text,image.text);')
 s=one(s,'if (which == Policy) policy(changes, text, size);','')
 s=one(s,'\t\tchanges.apply();','''        const bool ok=changes.apply() && changes.any();
        if (which==Library && ok) {
            __atomic_store_n(&libraryActive,1u,__ATOMIC_RELEASE);
            openLibrary();
        }
        if (ok) {
            __atomic_store_n(&calls[which].written,changes.planned(),__ATOMIC_RELEASE);
            __atomic_store_n(&calls[which].layout,image.identity,__ATOMIC_RELEASE);
        }''')
 assert 'trial(' not in s and 'navi22::' not in s
 p.write_text('// N24Radeon 1.2.0, adapted from BSD-3-Clause HackbookRadeon 0.2.2. See LICENSE.\n'+s,encoding='utf8',newline='\n')
