# SPDX-License-Identifier: BSD-3-Clause
"""Extend the upstream read-only fixture with strict card and reporter tests."""
from pathlib import Path
import sys,shutil
if not __debug__:raise RuntimeError('Enable assertions')
here=Path(__file__).resolve().parent
root=here.parents[1]
t=Path(sys.argv[1]).resolve()
if not (t/'N24Report.hpp').is_file():raise ValueError('use the adapted build directory src/kext')
def save(name,s):(t/name).write_text(s,encoding='utf8',newline='\n')
def repl(s,old,new,n=1):
 if s.count(old)!=n:raise ValueError(old)
 return s.replace(old,new)
# Only the Windows logging shim uses LLP64.
assert (t/'N24Plan.hpp').is_file()
shutil.copyfile(here/'Queue.hpp',t/'Queue.hpp')
p='test/Headers/kern_api.hpp'
s=(t/p).read_text()
s=repl(s,'#include <cstdint>','#include "Queue.hpp"\n#include <cstdint>')
s=repl(s,'int) { properties[name]', 'int) { trigger();properties[name]')
s=repl(s,'*value) { properties[name]','*value) { trigger();properties[name]')
s=repl(s,'void setProperty(const char *name, bool value) { properties[name] = value ? "yes" : "no"; }','bool setProperty(const char *name, bool value) { if (!marker) return false; properties[name] = value ? "yes" : "no";return true; }')
s=repl(s,'struct IOService : IORegistryEntry {','''struct IOService : IORegistryEntry {
    int refs=0;
    void retain(){assert(guard.held);++refs;++holds;}
    void release(){assert(!guard.held && refs>0 && holds);--refs;--holds;}''')
s=repl(s,'kIOPCIConfigDeviceID = 2','kIOPCIConfigVendorID = 0, kIOPCIConfigDeviceID = 2')
s=repl(s,'return what == kIOPCIConfigRevisionID ?', 'return what==kIOPCIConfigVendorID?0x1002:what == kIOPCIConfigRevisionID ?')
s=repl(s,'std::vector<Video> videoExternal;', 'std::vector<Video> videoExternal; IORegistryEntry *videoBuiltin=nullptr;')
save(p,s)
s=(root/'tests/HbrReadOnly.cpp').read_text()
s=repl(s,'#include "driver.cpp"','#define N24_TEST 1\n#include "driver.cpp"\n#include "Lifetime.inc"')
s=repl(s,'        service=nullptr;routes=0;', '''        unbindN24(&out);routes=0;
        repeats=0;selected=0;for(auto &x:calls)x=N24Load{};''')
s=repl(s,'service=&out;tell();','require(bindN24(&out),"publication failed");drain();',2)
s=repl(s,'          if(early)report();','''          loaded(nullptr,fake,i+1,base+r.lo,r.hi-r.lo);
          drain();if(early)report();''')
s=repl(s,'        service=nullptr;++done;', '''        require(repeats==order.size() && out.properties.at("N24Repeated")==std::to_string(order.size()),"callback replay");
        require(out.properties.at("N24Callbacks")==std::to_string(id=="system"?15:12) &&
            out.properties.at("N24Ready")==std::to_string(id=="system"?7:4) &&
            out.properties.at("N24Revision")==std::to_string(revision) && out.properties.at("N24Selection")=="1","progress bits");
        unbindN24(&out);drain();require(!holds && !out.refs,"retains");++done;''')
s=repl(s,'out.properties.size()==6','out.properties.size()==15')
s=repl(s,'six properties agree','fifteen properties and duplicate callbacks agree')
s=repl(s,'  require(argc>=2,','  if(argc==2 && std::string(argv[1])=="lifetime")return lifetime();\n  require(initN24(),"init");\n  require(argc>=2,')
s=repl(s,'require(mode=="orders"||','require(mode=="topology"||mode=="orders"||')
# Use the initial kmod address and length as Lilu sees them, instead of
# using the first and last public symbols. The first symbols exclude the
# Mach-O header. The last symbols may lie well outside the text segment.
s=repl(s,'  printf("pointer relocations', '''  for (auto &kv:ranges) {
      auto data=tables.at(kv.first).at("_kmod_info")-base;
      auto address=getval<u64>(a,data+156);
      auto length=getval<u64>(a,data+164);
      require(address<a.size() && length<=a.size()-address && length>=0x1000,"kmod range");
      require(getval<uint32_t>(a,address)==0xfeedfacf,"header");
      kv.second=Interval{address,address+length};
  }
  printf("pointer relocations''')
s=repl(s,'        require(repeats==order.size()', '''        require(out.properties.at("N24FirmwareCopies")=="0","copies not requested");
        require(out.properties.at("N24Verified")==std::to_string(id=="system"?7:4) &&
            out.properties.at("N24DisplayBuild")==std::to_string(id=="system"?3:4),"readback mask");
        require(repeats==order.size()''')
s=repl(s,'// Mock registration timing', '#include "EngineChecks.inc"\n// Mock registration timing')
s=repl(s,'  if(mode=="orders"){','''  if(mode=="topology") return checkTopology(id,a,ranges,tables);
  if(mode=="orders"){''')
shutil.copyfile(here/'EngineChecks.inc',t/'EngineChecks.inc')
save('GpuMatrix.cpp',s)
shutil.copyfile(here/'Lifetime.inc',t/'Lifetime.inc')
print('Ready',t.name)
