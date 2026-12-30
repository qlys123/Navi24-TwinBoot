// Windows test fixture for the BSD-licensed HackbookRadeon 0.2.2 release.
// Apple collections are parsed as non-executable data. No calls into them.
#include <algorithm>
#include <array>
#include <fstream>
#include <cstdlib>
#include <stdexcept>
#include <iostream>
#include "driver.cpp"
std::map<std::string,uint64_t> names;
static int routes=0;
void jump(uint64_t from,const void *to) {
    if(!from || !to) throw std::runtime_error("null mock route");
    ++routes; // Symbol lookup and route request only. No jump is made.
}
using Bytes=std::vector<uint8_t>;
using u64=uint64_t;
struct Seg {u64 addr,len,off,sz;};
static void require(bool c,const char *s) { if(!c) throw std::runtime_error(s); }
template<class T> T getval(const Bytes& d,size_t p) {
    require(p<=d.size() && d.size()-p>=sizeof(T),"KC bounds");
    T t; memcpy(&t,d.data()+p,sizeof(t));return t;
}
struct Unit {
  std::vector<Seg> v;
  u64 fix=0;
  Unit(const Bytes& d,u64 p) {
    require(getval<uint32_t>(d,p)==0xfeedfacf,"not MachO");
    u64 j=p+32;
    for(unsigned i=0;i<getval<uint32_t>(d,p+16);i++) {
      uint32_t id=getval<uint32_t>(d,j);
      if(id==0x19) v.push_back(getval<Seg>(d,j+24));
      if(id==0x80000034) fix=getval<uint32_t>(d,j+8);
      j+=getval<uint32_t>(d,j+4);
    }
    require(fix!=0,"no chained fixups");
  }
  size_t relocate(const Bytes& d,Bytes& a) const {
    size_t n=0;
    auto base=(u64)a.data();
    u64 starts=fix+getval<uint32_t>(d,fix+4);
    for(size_t k=0;k<getval<uint32_t>(d,starts) && k<v.size();++k) {
      u64 pos=getval<uint32_t>(d,starts+4+4*k);if(!pos)continue;
      u64 c=starts+pos;
      u64 pageSize=getval<uint16_t>(d,c+4);
      require(getval<uint16_t>(d,c+6)==11,"unexpected pointer format");
      auto &s=v[k];
      for(size_t j=0;j<getval<uint16_t>(d,c+20);++j){
        u64 first=getval<uint16_t>(d,c+22+2*j);
        if(first==65535) continue;
        for(u64 loc=pageSize*j+first;;) {
          require(loc+8<=s.sz && s.addr+loc+8<=a.size(),"pointer bounds");
          u64 raw=getval<u64>(d,s.off+loc), goal=raw&0x3fffffff;
          u64 val=((raw>>30)&3)==1 ? base+goal : (0xdead000000000000ULL|goal);
          memcpy(a.data()+s.addr+loc,&val,8);
          n++;
          u64 off=(raw>>51)&0xfff;if(!off)break;loc+=off;
        }
      }
    }
    return n;
  }
};
static Bytes readbin(std::string path) {
    std::ifstream f(path,std::ios::binary|std::ios::ate);
    require(f.good(),"open");
    u64 size=f.tellg();require(size>0&&size<500000000,"input size");
    Bytes b(size);f.seekg(0);f.read((char*)b.data(),size);require(f.good(),"read");return b;
}
struct Interval { u64 lo=UINT64_MAX,hi=0; };
// Mock registration timing and every serial callback order. The same allocated
// buffer is restored before each run so relocated pointers remain comparable.
// This checks the declared outputs, not scheduling, physical routing or Metal.
static void orders(const std::string &id, Bytes &a, IOService &gpu, const Bytes &release,
                   const std::map<char,Interval> &ranges,
                   const std::map<char,std::map<std::string,u64>> &tables) {
  const Bytes original=a;
  const size_t requiredOrders=(id=="system"?24:2);
  const std::string keys="LGDP";
  const std::array<std::string,4> fields={"Library","Graphics","Display","Board check"};
  std::string alphabet;
  for (char k:keys) if(ranges.count(k)) alphabet+=k;
  require(alphabet==(id=="system"?"LGDP":"DP"),"unexpected components");
  std::sort(alphabet.begin(),alphabet.end());
  const size_t size=a.size();
  const auto base=reinterpret_cast<u64>(a.data());
  unsigned total=0;
  for(unsigned revision:{0xc1u,0xc7u,0x00u,0xffu}) {
    std::string order=alphabet;
    Bytes reference;
    std::map<std::string,std::string> properties;
    size_t done=0;
    do {
      // Publish before the first callback or after the last one. Use the
      // same memory addresses, so differences cannot come from relocation.
      for(bool early:{true,false}) {
        IOService out;
        KernelPatcher fake;
        service=nullptr;routes=0;
        orgGetExternalFirmware=nullptr;
        graphicsStartValues=StartValues{0xb,nullptr,{0,0}};
        for(auto &block:smallBlocks)block=Block{};
        state=decltype(state){};
        gpu.board=revision;gpu.registered=false;gpu.properties.clear();
        for(unsigned i=0;i<Kexts;i++){kexts[i].loadIndex=i+1;kexts[i].off=false;}
        memcpy(a.data(),original.data(),size);require(base==(u64)a.data(),"fixture address");
        look(nullptr,fake);
        require(state.chip && state.chip->number==24 && state.chip->small && !state.apple &&
                state.device==0x743f && state.board==revision && gpu.registered,"wrong device");
        if(early){service=&out;tell();}
        bool seen[Kexts]={};
        auto report=[&](){
          require(out.properties.at("Card number")=="29759","wrong card record");
          for(size_t i=0;i<Kexts;i++){
            std::string status=out.properties.at(fields[i]);
            require(status==state.kexts[i],"service and driver disagree");
            if(!seen[i])require(status=="not loaded","premature result");
            else require(status=="ready" || (i==Policy && status=="nothing to do"),"status");
          }
        };
        if(early)report();
        for(char k:order) {
          auto i=keys.find(k);
          require(i<Kexts && !seen[i] && !kexts[i].off,"bad callback");
          auto r=ranges.at(k);
          require(r.lo<r.hi && r.hi<=a.size(),"fixture bounds");
          names=tables.at(k);seen[i]=true;
          loaded(nullptr,fake,i+1,base+r.lo,r.hi-r.lo);
          if(early)report();
        }
        if(!early){require(out.properties.empty(),"unexpected early publication");service=&out;tell();}
        report();
        require(routes==(id=="system"?1:0),"unexpected number of mock routes");
        if(!done){
          require(a!=original,"no results");
          reference=a;properties=out.properties;
        }else{
          require(reference==a,"load order affected byte result");
          require(properties==out.properties,"load order affected IOService report");
        }
        require(!memcmp(releaseData,release.data(),sizeof(releaseData)),"release bytes changed");
        require(out.properties.size()==6 && !out.properties.at("Card").empty(),"service schema");
        printf("N24Mock|%s|%02X|%s|%s|%s", id.c_str(),revision,order.c_str(),
               early?"early":"late",out.properties.at("Card number").c_str());
        for(const auto &key:fields) printf("|%s",out.properties.at(key).c_str());
        puts("");
        service=nullptr;++done;
      }
    }while(std::next_permutation(order.begin(),order.end()));
    require(done==requiredOrders*2,"incomplete permutations");
    printf("PASS %s 743F rev %02X: %zu orders x early/late service, all final bytes and six properties agree.\n",
           id.c_str(),revision,done/2);
    fflush(stdout);total+=(unsigned)done;
  }
  printf("PASS %s: %u mock sequences. No hardware, real routing, display or Metal.\n",id.c_str(),total);
}


int main(int argc,char **argv) try {
  require(argc>=2,"usage: HbrTest [system|recovery] [orders|mixed|unknown|missing|route|reverse|revisions|absent|different-vendor]");
  std::string id=argv[1], mode=argc>2?argv[2]:"positive";
  require(id=="system"||id=="recovery","unsupported fixture");
  require(mode=="orders"||mode=="positive"||mode=="mixed"||mode=="unknown"||mode=="missing"||mode=="route"||mode=="reverse"||
          mode=="revisions"||mode=="absent"||mode=="different-vendor","unknown case");
  printf("Read-only %s / %s . Mock OS services, in-memory byte checks only.\n",id.c_str(),mode.c_str());
  fflush(stdout);
  auto b=readbin("package.bin");require(b.size()==sizeof(releaseData),"kext size");memcpy(releaseData,b.data(),b.size());
  KernelPatcher fake;
  IOService gpu,other;gpu.number=mode=="unknown"?0x7401:0x743f;gpu.board=0xc1;other.number=0x73df;
  BaseDeviceInfo::get().boardIdentifier="Mac-27AD2F918AE68F61";
  if(mode!="absent") DeviceInfo::cards.push_back({&gpu,mode=="different-vendor"?0x8086u:0x1002u});
  if(mode=="mixed")DeviceInfo::cards.push_back({&other,0x1002});
  for(unsigned i=0;i<Kexts;i++) kexts[i].loadIndex=i+1;
  if(mode=="revisions"){
    for(unsigned n=0;n<256;n++){
      state=decltype(state){};gpu.registered=false;gpu.board=n;
      look(nullptr,fake);
      require(state.chip && state.chip->number==24 && state.chip->small && state.board==n &&
        state.device==0x743f && !state.apple && gpu.registered,"Navi 24 revision match failed");
      require(!kexts[Library].off&&!kexts[Graphics].off&&!kexts[Display].off&&!kexts[Policy].off,"driver service set");
    }
    puts("PASS all 256 revision bytes match the Navi 24 code path in the simulated device lookup only.");return 0;
  }
  look(nullptr,fake);
  if(mode=="mixed"||mode=="unknown"||mode=="absent"||mode=="different-vendor") {
    require(!gpu.registered && !other.registered && !state.chip && kexts[Display].off,"unsafe attach");
    puts("PASS: unsupported/mixed card left unbound.");return 0;
  }
  require(state.chip && state.chip->number==24 && state.chip->small && gpu.registered && state.device==0x743f,"wrong GPU");
  auto d=readbin(id+".kc");
  Unit mainKC(d,0);size_t size=0;
  for(const auto& s : mainKC.v){require(s.addr+s.len<540000000 && s.off+s.sz<=d.size() && s.sz<=s.len,"segment size");size=std::max(size,(size_t)(s.addr+s.len));}
  Bytes a(size);
  for(const auto& s : mainKC.v)memcpy(a.data()+s.addr,d.data()+s.off,s.sz);
  u64 base=(u64)a.data();size_t n=mainKC.relocate(d,a);
  std::ifstream stream(id+".map");
  std::map<char,Interval> ranges;
  char key,label;u64 pos;
  std::map<char,std::map<std::string,u64>> tables;
  while(stream>>key>>label>>std::hex>>pos) {
      if(key=='K') {n+=Unit(d,pos).relocate(d,a);continue;}
      auto &r=ranges[label];
      if(key=='T'){r.lo=pos;stream>>std::hex>>r.hi;continue;}
      std::string name;stream>>name;
      tables[label][name]=base+pos;
      if(label!='P'){r.lo=std::min(r.lo,pos);r.hi=std::max(r.hi,pos);}
  }
  printf("pointer relocations %zu / loaded collections %zu\n",n,ranges.size());
  require(ranges.size()==(id=="system"?4:2),"missing KC components");
  if(mode=="missing")fake.hidden="__ZNK32AMDRadeonX6000_AmdAsicInfoNavi2327getEnumeratedRevisionNumberEv";
  if(mode=="route")fake.hidden="_psp_get_external_fw";
  Bytes().swap(d);
  if(mode=="orders"){orders(id,a,gpu,b,ranges,tables);return 0;}
  for(auto key : std::string(mode=="reverse"?"PDGL":"LGDP")) {
      if(!ranges.count(key))continue;
      if((mode=="missing"&&key!='D')||(mode=="route"&&key!='L'))continue;
      auto r=ranges[key];
      require(r.lo<r.hi && r.hi<=a.size(),"bad symbol range");
      size_t i=key=='L'?Library:key=='G'?Graphics:key=='D'?Display:Policy;
      require(!kexts[i].off,"missing component");
      names=tables[key];
      Bytes before=a;fflush(stdout);
      loaded(nullptr,fake,i+1,base+r.lo,r.hi-r.lo);
      size_t count=0;
      for(size_t p=0;p<a.size();p++)count+=before[p]!=a[p];
      std::string status=state.kexts[i];
      printf("  %c status=%s, changed bytes in volatile copy=%zu, mock routes=%d\n",key,status.c_str(),count,routes);
      if(mode=="missing"||mode=="route"){
        require(!count && !routes && status!="ready" && status!="nothing to do","negative control failed");
        puts("PASS: incompatible binary refused without changes.");return 0;
      }
      require((status=="ready"&&count>0) || (key=='P'&&status=="nothing to do"&&!count),"positive control failed");
  }
  require((mode=="positive"||mode=="reverse")&&routes==(id=="system"?1:0),"mock route count");
  puts("PASS: offline matching only. Hardware, code routing and Metal NOT tested.");return 0;
} catch(const std::exception&e) {fprintf(stderr,"FAIL: %s\n",e.what());return 1;}
