// SPDX-License-Identifier: BSD-3-Clause
// No audio access. Exercise the shipping pin writer with ownership checks.
#include <stdint.h>
#include <assert.h>
#include <stdlib.h>
#include <stdio.h>
#include <string.h>
#include "../N24Audio.hpp"

static unsigned failAt,count,live;
static bool accept() { return ++count!=failAt; }
struct OSObject {
    unsigned tag,refs;
    void retain(){assert(refs>0);++refs;}
    void release();
};
#define OSSafeReleaseNULL(x) do { if(x){(x)->release();(x)=nullptr;} }while(0)
template<class T> static T *checked(OSObject *o) {
    return o && o->tag==T::kind ? static_cast<T *>(o) : nullptr;
}
#define OSDynamicCast(T,x) checked<T>(x)
template<class T> static T *fresh() {
    if (!accept()) return nullptr;
    T *p=static_cast<T *>(calloc(1,sizeof(T)));assert(p);
    p->tag=T::kind;p->refs=1;++live;return p;
}
struct OSBoolean:OSObject {
    static const unsigned kind=1;
    bool b;
    bool getValue()const{return b;}
};
static OSBoolean yes={{1,1},true},no={{1,1},false};
static OSBoolean *kOSBooleanFalse=&no,*kOSBooleanTrue=&yes;
struct OSNumber:OSObject {
    static const unsigned kind=2;
    uint32_t v;
    static OSNumber *withNumber(uint32_t v,unsigned w) {
        assert(w==32);auto p=fresh<OSNumber>();if(p)p->v=v;return p;
    }
};
struct OSData:OSObject {
    static const unsigned kind=3;
    unsigned len;
    unsigned getLength()const{return len;}
};
struct OSDictionary:OSObject {
    static const unsigned kind=4;
    OSObject *fields[5];
    static unsigned key(const char *s) {
        const char *names[5]={"ConfigData","WakeConfigData","BootConfigData","WakeVerbReinit","LayoutID"};
        for(unsigned i=0;i<5;++i)if(!strcmp(s,names[i]))return i;
        assert(false);return 0;
    }
    OSObject *getObject(const char *s){return fields[key(s)];}
    bool setObject(const char *s,OSObject *v) {
        assert(v);if(!accept())return false;
        auto &slot=fields[key(s)];v->retain();OSSafeReleaseNULL(slot);slot=v;return true;
    }
    void removeObject(const char *s){auto &slot=fields[key(s)];OSSafeReleaseNULL(slot);}
    OSObject *copyCollection(){
        auto copy=fresh<OSDictionary>();if(!copy)return nullptr;
        for(unsigned i=0;i<5;++i)if(fields[i]){fields[i]->retain();copy->fields[i]=fields[i];}
        return copy;
    }
};
struct OSArray:OSObject {
    static const unsigned kind=5;
    OSObject *one;
    static OSArray *withObjects(const OSObject **record,unsigned n) {
        assert(record && n==1 && (*record)->tag==4);
        auto a=fresh<OSArray>();
        if(a){a->one=const_cast<OSObject *>(*record);a->one->retain();}
        return a;
    }
    OSDictionary *entry(){return OSDynamicCast(OSDictionary,one);}
};
void OSObject::release(){
    assert(refs>0);if(--refs)return;
    if(tag==4)for(auto &p:static_cast<OSDictionary *>(this)->fields)OSSafeReleaseNULL(p);
    if(tag==5)OSSafeReleaseNULL(static_cast<OSArray *>(this)->one);
    assert(live);--live;free(this);
}
struct IORegistryEntry {
    OSArray *list=nullptr;
    bool armed=false,sleep=false;
    bool setProperty(const char *s,OSArray *a) {
        assert(!strcmp(s,"HDAConfigDefault"));if(!accept())return false;
        a->retain();OSSafeReleaseNULL(list);list=a;return true;
    }
    bool setProperty(const char *s,OSBoolean *b){
        if(!accept())return false;
        if(!strcmp(s,"alc-pinconfig-status"))armed=b->b;
        else {assert(!strcmp(s,"alc-sleep-status"));sleep=b->b;}
        return true;
    }
};
struct IOService:IORegistryEntry {
    using IORegistryEntry::setProperty;
    unsigned report=0;
    bool setProperty(const char *s,unsigned long long value,unsigned w) {
        assert(!strcmp(s,"N24AudioState")&&w==32);report=(unsigned)value;return true;
    }
};
#define ADDPR(x) x
static IOService *selfInstance;
#include "../N24Pins.inc"

static void check(unsigned failure,bool rearm,bool same,bool valid) {
    using namespace n24audio;
    count=0;failAt=failure;
    OSData start={{3,1},valid?184u:183u},wake={{3,1},8};
    OSDictionary input={{4,1},{&start,rearm?&wake:nullptr,nullptr,rearm?&yes:nullptr,nullptr}};
    IOService d,c;
    selfInstance=&c;
    IOService *device=same?&c:&d;
    auto state=n24Pins(device,&c,&input,7);
    n24Report(state);assert(c.report==state);
    if(!valid)assert(state==Unsupported&&!device->list&&!c.armed);
    else if(!failure||failure>count) {
        assert(state==(rearm&&!same?WakePins:BootPins));
        auto row=device->list->entry();
        assert(row && row->fields[0]==&start && !row->fields[2]);
        assert(OSDynamicCast(OSNumber,row->fields[4])->v==7);
        assert(!c.sleep && c.armed==(rearm&&!same));
        if(c.armed){
            auto hot=c.list->entry();
            assert(hot!=row && hot->fields[0]==&wake && !hot->fields[1] && hot->fields[2]==&start);
        }
    } else assert(!c.armed && state==SetFailed);
    assert(input.fields[0]==&start && !input.fields[4] && input.fields[1]==(rearm?&wake:nullptr));
    OSSafeReleaseNULL(d.list);OSSafeReleaseNULL(c.list);
    assert(!live && start.refs==1 && wake.refs==1 && yes.refs==1);
    selfInstance=nullptr;
}
int main(){
    using namespace n24audio;
    unsigned layouts=0,states=0,tries=0;
    for(unsigned i=0;i<65536;++i) {
        layouts+=valid(0x10ec1220,i)+valid(0x10ec1168,i);
        assert(!valid(0x1002ab28,i));
        assert(!delay(0x1002,i,500));
        assert(delay(0x1022,0x1487,i)==(i==500?500:0));
        assert(delay(0x1022,i,500)==((i==0x1457||i==0x1487||i==0x15e3)?500:0));
    }
    assert(layouts==15 && !valid(0x10ec1168,69));
    for(unsigned i=0;i<32;++i){assert(restore(i&1,i&2,i&4,i&8,i&16)==(i==31));++states;}
    for(unsigned i=0;i<30;++i)for(unsigned j=0;j<8;++j){check(i,j&1,j&2,j&4);++tries;}
    assert(!sizes(0,0,false)&&!sizes(184,36,true)&&!sizes(184,4,false)&&!sizes(256,2,true));
    printf("PASS %u codec/layout pairs, 65536 devices and delays, %u power states, %u pin/failure scenarios. Balanced references and unmodified originals.\n",layouts,states,tries);
    return 0;
}
