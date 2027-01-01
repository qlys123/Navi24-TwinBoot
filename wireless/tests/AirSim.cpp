// SPDX-License-Identifier: GPL-2.0-or-later
// Station control test: run the driver source against deterministic state, not a radio.
#include <stdio.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <assert.h>
#include "../app/AirUI.h"

using IOReturn=int;
enum { kIOReturnSuccess, kIOReturnNotPrivileged, kIOReturnBadArgument, kIOReturnNotReady,
       kIOReturnOffline, kIOReturnUnsupported, kIOReturnBusy,kIOReturnNoMemory,kIOReturnError, ENETRESET_STUB=501 };
#ifndef ENETRESET
#define ENETRESET ENETRESET_STUB
#endif
enum { IEEE80211_S_INIT,IEEE80211_S_SCAN,IEEE80211_S_AUTH,IEEE80211_S_ASSOC,IEEE80211_S_RUN };
enum { IFF_RUNNING=1, LINK_STATE_UP=1, IEEE80211_F_DESBSSID=1, IEEE80211_F_PSK=2,IEEE80211_F_MFPR=4,
       IEEE80211_F_AUTO_JOIN=8,IEEE80211_WPA_PROTO_WPA2=2,IEEE80211_WPA_AKM_SAE=16,
       IEEE80211_WPA_AKM_PSK=1,IEEE80211_WPA_AKM_SHA256_PSK=4,IEEE80211_WPA_CIPHER_CCMP=8,
       IEEE80211_NODE_HE=4,IEEE80211_NODE_HT=1,IEEE80211_NODE_VHT=2 };
#define IEEE80211_CHAN_ANYC ((int *)-1)
struct OSObject {
    int kind=0,refs=1;
    void retain(){assert(refs>0);++refs;}
    void release(){assert(refs>1);--refs;}
};
#define OSSafeReleaseNULL(x) do {if(x){x->release();x=nullptr;}}while(0)
#define OSDeclareDefaultStructors(t)
#define OSDefineMetaClassAndStructors(t,b)
#define bzero(dest,n) memset(dest,0,n)
struct OSData : OSObject {
    static constexpr int type=1;
    unsigned size=sizeof(N24Join); N24Join content={};
    OSData() {kind=type;}
    unsigned getLength() {return size;}
    const void *getBytesNoCopy(){return &content;}
};
struct OSDictionary : OSObject {
    static constexpr int type=2;
    unsigned entries=1; OSData data;
    OSDictionary(){kind=type;}
    unsigned getCount(){return entries;}
    OSObject *getObject(const char *k){assert(!strcmp(k,N24_COMMAND));return &data;}
};
template<class T> T *as(OSObject *p) {return p&&p->kind==T::type?static_cast<T *>(p):nullptr;}
#define OSDynamicCast(t,x) as<t>(x)
static bool foreground=true;
using task_t=void*;
using UInt32=uint32_t;
static int tasks[2],active=0;
static task_t current_task(){return tasks+active;}
static constexpr bool kOSBooleanTrue=true;
struct IOExternalMethodArguments {
    unsigned asyncWakePort,asyncReferenceCount,scalarInputCount,scalarOutputCount;
    unsigned structureInputSize;
    void *structureInputDescriptor,*structureOutputDescriptor,*structureOutput;
    size_t structureOutputSize;
};
struct IOExternalMethodDispatch{};
struct IOUserClient {
    bool stopped=false;
    static void *operator new(size_t size) noexcept {return calloc(1,size);}
    static void operator delete(void *p) noexcept {freeMemory(p);}
    static void freeMemory(void *p){::free(p);}
    virtual ~IOUserClient()=default;
    static int clientHasPrivilege(task_t t,const char *s){
        assert(t==current_task() && !strcmp(s,"consolesession"));
        return foreground?0:kIOReturnNotPrivileged;
    }
    bool initWithTask(task_t,void *,UInt32,void *){return true;}
    bool setProperty(const char *,bool value){return value;}
    bool isInactive(){return stopped;}
    bool attach(OSObject *){return true;}bool start(OSObject *){return true;}
    void detach(OSObject *){}
    void terminate(){stopped=true;}
    virtual IOReturn setProperties(OSObject *){return -1;}
    virtual IOReturn externalMethod(uint32_t,IOExternalMethodArguments *,IOExternalMethodDispatch *,OSObject *,void *){return -1;}
    virtual IOReturn clientClose(){return -1;}
    virtual void free(){}
    void release(){free();delete this;}
};
struct MockSuper:OSObject {
    IOReturn newUserClient(task_t,void *,UInt32,OSDictionary *,IOUserClient **){return kIOReturnUnsupported;}
};
using super=MockSuper;
struct IOWorkLoop {
    int runAction(IOReturn(*f)(OSObject *,void *,void *,void *,void *),
                  OSObject *o,void *a=nullptr,void *b=nullptr,void *c=nullptr,void *d=nullptr) {
        return f(o,a,b,c,d);
    }
};
enum { IEEE80211_CAPINFO_ESS=1,IEEE80211_CAPINFO_PRIVACY=2,IEEE80211_PROTO_RSN=2,
       IEEE80211_CIPHER_CCMP=2,IEEE80211_AKM_PSK=2,IEEE80211_AKM_SHA256_PSK=4,IEEE80211_AKM_SAE=8 };
struct ieee80211_node {
    int ni_rssi=50;
    int ni_inact=0,ni_capinfo=3,ni_rsnprotos=2,ni_rsnciphers=2,ni_rsnakms=2;
    unsigned char ni_esslen=4,ni_essid[32]={'T','e','s','t'};
};
struct ieee80211_wpaparams {int i_enabled,i_protos,i_akms,i_ciphers,i_groupcipher;};
struct Station;
struct Network {int if_flags=IFF_RUNNING,if_link_state=0;Station *ic;};
struct Node {int ni_port_valid=0;int channel=44,*ni_chan=&channel;int ni_flags=IEEE80211_NODE_VHT;};
struct Station {
    int ic_state=IEEE80211_S_INIT,ic_flags=0,ic_des_esslen=0,ic_sae_password_len=0;
    unsigned char ic_psk[32]={},ic_des_essid[32]={},ic_sae_password[64]={};
    bool ic_sae_enabled=false;
    Node n;Node *ic_bss=&n;
    Network ic_if={IFF_RUNNING,0,this};
    struct {bool ifm_cur=true;} ic_media;
    unsigned starts=0,ic_scan_count=0,nodeCount=0;bool failScan=false;
    ieee80211_node nodes[48]={};
    int result=ENETRESET;
    ieee80211_wpaparams params={};
};
static void ieee80211_iterate_nodes(Station *c,void (*f)(void *,ieee80211_node *),void *p){
    for(unsigned i=0;i<c->nodeCount;i++) f(p,&c->nodes[i]);
}
static void ieee80211_begin_scan(Network *);
static void ieee80211_new_state(Station *c, int state, int) {
    if(state==IEEE80211_S_SCAN){
        assert(c->ic_state==IEEE80211_S_INIT);
        if(c->failScan) return;
        c->ic_scan_count=0;
        if(c->ic_des_esslen) ieee80211_begin_scan(&c->ic_if);
    }
    c->ic_state=state; c->ic_if.if_link_state=0; c->n.ni_port_valid=0;
}
static void ieee80211_sae_clear(Station *c,bool all) {
    assert(all); c->ic_sae_enabled=false; c->ic_sae_password_len=0;
    n24_wipe(c->ic_sae_password,sizeof(c->ic_sae_password));
}
static void ieee80211_disable_rsn(Station *c){c->params={};}
static void ieee80211_disable_wep(Station *){}
static int ieee80211_ioctl_setwpaparms(Station *c,ieee80211_wpaparams *p){
    assert(p->i_protos==IEEE80211_WPA_PROTO_WPA2 && p->i_enabled==1);
    assert(p->i_ciphers==IEEE80211_WPA_CIPHER_CCMP && p->i_groupcipher==p->i_ciphers);
    c->params=*p;return c->result;
}
static void ieee80211_begin_scan(Network *net) {
    auto *c=net->ic;
    assert(c->ic_des_esslen && c->params.i_enabled && !(c->ic_flags&IEEE80211_F_AUTO_JOIN));
    ++c->starts;c->ic_state=IEEE80211_S_SCAN;
}
static int ieee80211_chan2ieee(Station *,int *channel){return *channel;}
struct HAL{ Station ic;Station *get80211Controller(){return &ic;} };
struct N24AirController : MockSuper {
    static constexpr int type=3;
    N24AirController(){kind=type;}
    unsigned airRadio=~0U,airStatus=~0U,epoch=0;
    N24Window airWindow={};
    bool airWanted=false,airReady=true,airEnabled=true,airAsleep=false,inactive=false;
    IOWorkLoop loop; IOWorkLoop *airLoop=&loop;
    bool airListing=false;
    unsigned airTicket=0,airBrowseTicks=0;
    void airEndBrowse();
    IOReturn newUserClient(task_t,void *,UInt32,OSDictionary *,IOUserClient **);
    HAL hal; HAL *fHalService=&hal;
    bool fNetIf=true;
    bool isInactive(){return inactive;}
    void setProperty(const char *k,unsigned long long n,int width){
        assert(width==32);assert(n<=UINT32_MAX);
        if(!strcmp(k,N24_EPOCH)) epoch=(unsigned)n;
        else assert(!strcmp(k,N24_STATUS)||!strcmp(k,N24_BAND));
    }
    IOReturn setProperties(OSObject *);
    static IOReturn airAction(OSObject *,void *,void *,void *,void *);
    void airState(unsigned int,unsigned int=0);
    void airTick();void airForget();IOReturn airApply(const N24Join &);
};
#include "../driver/AirControl.inc"
#include "../driver/AirBrowse.inc"
#include "../driver/AirClient.inc"

static int zero(const void *p,size_t n) {
    const auto *b=static_cast<const unsigned char*>(p);
    for(size_t i=0;i<n;++i) if(b[i])return 0;
    return 1;
}
static void reset(N24Join &q,int mode) {
    q={};q.api=N24_API;q.session=121;q.command=(unsigned char)mode;
    if(mode==N24_FORGET)return;
    q.nameLength=32;memset(q.name,'x',32);
    q.keyLength=mode==N24_PSK?32:63;
    memset(q.key,'Z',q.keyLength);
}
static IOUserClient *openPicker(N24AirController &dev){
    IOUserClient *c=nullptr;
    assert(!dev.newUserClient(current_task(),nullptr,N24_PICK_TYPE,nullptr,&c) && c);
    return c;
}
static int request(IOUserClient *c,unsigned sel,N24Nearby &out,int expected){
    IOExternalMethodArguments m={};memset(&out,0xa5,sizeof(out));
    m.structureOutput=&out;m.structureOutputSize=sizeof(out);
    int result=c->externalMethod(sel,&m,nullptr,nullptr,nullptr);
    assert(result==expected);
    if(!result) assert(n24_list_valid(&out) && m.structureOutputSize==sizeof(out));
    if(result==kIOReturnBusy) assert(!m.structureOutputSize && zero(&out,sizeof(out)));
    return result;
}
static void pickerTests(){
    N24AirController dev;Station &ic=dev.hal.ic;
    IOUserClient *owner=nullptr;
    foreground=false;
    assert(dev.newUserClient(current_task(),nullptr,N24_PICK_TYPE,nullptr,&owner)==kIOReturnNotPrivileged && !owner);
    foreground=true;
    assert(dev.newUserClient(current_task(),nullptr,1,nullptr,&owner)==kIOReturnUnsupported);
    owner=openPicker(dev);auto *other=openPicker(dev);assert(dev.refs==3);
    N24Nearby page={};
    active=1;request(owner,N24_FIND,page,kIOReturnNotPrivileged);active=0;
    foreground=false;request(owner,N24_FIND,page,kIOReturnNotPrivileged);foreground=true;
    request(owner,7,page,kIOReturnBadArgument);
    for(unsigned n=0;n<1024;n++){
        IOExternalMethodArguments a={};a.structureOutput=&page;a.structureOutputSize=n;
        if(n==sizeof(page))continue;
        assert(owner->externalMethod(N24_FIND,&a,nullptr,nullptr,nullptr)==kIOReturnBadArgument);
    }
    assert(owner->setProperties(nullptr)==kIOReturnUnsupported);
    ic.ic_media.ifm_cur=false;request(owner,N24_FIND,page,kIOReturnNotReady);ic.ic_media.ifm_cur=true;
    ic.failScan=true;request(owner,N24_FIND,page,kIOReturnNotReady);ic.failScan=false;
    assert(!dev.airListing && dev.airStatus==N24_IDLE && !ic.starts);
    ic.nodeCount=10;ic.nodes[0].ni_rsnakms=IEEE80211_AKM_SAE;
    ic.nodes[1].ni_rsnakms=IEEE80211_AKM_SHA256_PSK;
    for(unsigned i=2;i<ic.nodeCount;i++)ic.nodes[i].ni_essid[0]=(unsigned char)('A'+i);
    ic.nodes[2].ni_rsnakms=1;ic.nodes[3].ni_rsnprotos=0;ic.nodes[4].ni_capinfo=1;
    ic.nodes[5].ni_inact=1;ic.nodes[6].ni_esslen=0;ic.nodes[7].ni_rsnciphers=0;
    ic.nodes[8].ni_essid[2]=1;
    request(owner,N24_FIND,page,0);
    assert(dev.airStatus==N24_PICKING&&page.status==N24_CHOOSE_BUSY&&!page.count);
    request(other,N24_READ,page,kIOReturnNotReady);request(other,N24_FIND,page,kIOReturnBusy);
    request(owner,N24_READ,page,0);assert(page.status==N24_CHOOSE_BUSY);
    ic.ic_scan_count=1;request(owner,N24_READ,page,0);
    assert(page.count==2 && page.networks[0].personal==3 && page.networks[1].personal==1);
    assert(page.status==N24_CHOOSE_DONE && !page.more && !dev.airListing);
    assert(!dev.airWanted&&!ic.starts&&dev.airStatus==N24_IDLE&&ic.ic_state==IEEE80211_S_INIT);
    request(owner,N24_READ,page,kIOReturnNotReady);
    ic.nodeCount=48;
    for(unsigned i=0;i<48;i++){ic.nodes[i]=ieee80211_node{};ic.nodes[i].ni_essid[3]=(unsigned char)(40+i);ic.nodes[i].ni_rssi=i;}
    request(owner,N24_FIND,page,0);for(int i=0;i<6;i++)dev.airTick();
    request(owner,N24_READ,page,0);assert(page.count==24&&page.more&&page.status==N24_CHOOSE_PARTIAL);
    for(unsigned i=0;i<24;i++)assert(page.networks[i].name[3]==87-i);
    page.networks[2].personal=4;assert(!n24_list_valid(&page));page.networks[2].personal=1;
    page.networks[1].name[4]='A';assert(!n24_list_valid(&page));
    const unsigned char mark[]={0xe2,0x80,0xae,'a'};assert(!n24_visible(mark,4));
    ic.nodeCount=0;
    request(owner,N24_FIND,page,0);ic.ic_scan_count=1;
    request(owner,N24_READ,page,0);assert(page.status==N24_CHOOSE_BUSY && !page.count);
    ic.ic_scan_count=2;ic.nodeCount=3;
    ic.nodes[2].ni_essid[3]=40;ic.nodes[2].ni_rsnakms=IEEE80211_AKM_SAE;
    request(owner,N24_READ,page,0);
    assert(page.status==N24_CHOOSE_DONE && page.count==2 && page.networks[0].personal==3);
    assert(page.networks[0].name[3]==40 && page.networks[1].name[3]==41);
    ic.nodeCount=0;
    request(owner,N24_FIND,page,0);ic.ic_scan_count=0;
    for(int i=0;i<11;i++)dev.airTick();
    request(owner,N24_READ,page,0);assert(page.status==N24_CHOOSE_PARTIAL && !page.count);
    request(owner,N24_FIND,page,0);for(int i=0;i<15;i++)dev.airTick();
    assert(!dev.airListing);request(other,N24_FIND,page,0);
    assert(!owner->clientClose()&&dev.airListing);owner->release();
    assert(!other->clientClose()&&!dev.airListing);other->release();assert(dev.refs==1);
    owner=openPicker(dev);request(owner,N24_FIND,page,0);
    OSDictionary cmd;reset(cmd.data.content,N24_PSK);assert(!dev.setProperties(&cmd));
    assert(dev.airWanted&&!dev.airListing&&ic.starts==1);
    request(owner,N24_READ,page,kIOReturnBusy);owner->clientClose();owner->release();
    assert(dev.airWanted&&ic.ic_state==IEEE80211_S_SCAN);
    owner=openPicker(dev);request(owner,N24_FIND,page,kIOReturnBusy);
    reset(cmd.data.content,N24_FORGET);assert(!dev.setProperties(&cmd));
    request(owner,N24_FIND,page,0);assert(!dev.setProperties(&cmd));assert(!dev.airListing);
    dev.airAsleep=true;request(owner,N24_READ,page,kIOReturnNotReady);
    dev.airAsleep=false;dev.airReady=false;dev.fHalService=nullptr;request(owner,N24_FIND,page,kIOReturnNotReady);
    owner->clientClose();owner->release();assert(dev.refs==1);
    puts("PASS chooser client: 1023 invalid sizes, active console, ticket ownership, close, timeout, mode merge, filtering, strongest 24, late duplicates, second sweep, partial, join and stop");
}
int main() {
    pickerTests();
    N24AirController dev;
    OSDictionary d;
    N24Join &q=d.data.content; Station &ic=dev.hal.ic;
    unsigned cases=0;
    for(int mode=0;mode<=4;++mode) for(int a=0;a<=64;++a)for(int b=0;b<=100;++b) {
        q={};q.api=N24_API;q.session=1;q.command=(unsigned char)mode;
        q.nameLength=(unsigned char)a;q.keyLength=(unsigned char)b;
        if(a<=32)memset(q.name,'A',a);
        if(b<=64)memset(q.key,'B',b);
        bool valid=mode==3 ? !a&&!b : a>0&&a<=32&&((mode==1&&b==32)||(mode==2&&b>=8&&b<=63));
        assert(n24_valid(&q)==valid);++cases;
    }
    reset(q,N24_PSK);q.name[5]=0;assert(!n24_valid(&q));reset(q,N24_PSK);
    q.api=0;assert(!n24_valid(&q));q.api=N24_API;q.session=0;assert(!n24_valid(&q));reset(q,N24_PSK);
    q.key[60]=7;assert(!n24_valid(&q));reset(q,N24_PSK);
    foreground=false;assert(dev.setProperties(&d)==kIOReturnNotPrivileged);foreground=true;
    d.entries=2;assert(dev.setProperties(&d)==kIOReturnBadArgument);d.entries=1;
    --d.data.size;assert(dev.setProperties(&d)==kIOReturnBadArgument);++d.data.size;
    dev.airAsleep=true;assert(dev.setProperties(&d)==kIOReturnOffline);dev.airAsleep=false;
    dev.inactive=true;assert(dev.setProperties(&d)==kIOReturnNotReady);dev.inactive=false;
    assert(!ic.starts && !dev.epoch);
    assert(!dev.setProperties(&d));assert(dev.epoch==121 && dev.airWanted && !ic.ic_sae_enabled);
    assert(ic.ic_des_esslen==32 && !memcmp(ic.ic_des_essid,q.name,32) && ic.starts==1);
    assert(ic.params.i_akms==5 && !memcmp(ic.ic_psk,q.key,32));
    ic.ic_state=IEEE80211_S_AUTH;dev.airTick();assert(dev.airStatus==N24_AUTH);
    ic.ic_state=IEEE80211_S_ASSOC;dev.airTick();assert(dev.airStatus==N24_ASSOC);
    ic.ic_state=IEEE80211_S_RUN;dev.airTick();assert(dev.airStatus==N24_KEYS);
    ic.ic_if.if_link_state=LINK_STATE_UP;dev.airTick();assert(dev.airStatus==N24_KEYS);
    ic.n.ni_port_valid=1;dev.airTick();assert(dev.airStatus==N24_UP && dev.airRadio==(44|(3U<<8)));
    dev.airAsleep=true;ic.ic_if.if_link_state=0;
    for(int i=0;i<50;++i)dev.airTick();
    assert(dev.airWindow.airTicks==0);dev.airAsleep=false;
    for(int i=0;i<45;++i)dev.airTick();
    assert(dev.airStatus==N24_RECOVER && ic.starts==2);
    for(int i=0;i<45;++i)dev.airTick();
    assert(dev.airStatus==N24_TIMEOUT && !dev.airWanted && !ic.ic_des_esslen && zero(ic.ic_psk,32));
    for(int i=0;i<90;++i)dev.airTick();
    assert(ic.starts==2);
    reset(q,N24_SAE);assert(!dev.setProperties(&d));
    assert(ic.ic_sae_enabled && ic.params.i_akms==16 && (ic.ic_flags&IEEE80211_F_MFPR));
    assert(ic.ic_sae_password_len==63 && zero(ic.ic_psk,32));
    reset(q,N24_PSK);assert(!dev.setProperties(&d));assert(zero(ic.ic_sae_password,64));
    for(int i=0;i<45;++i)dev.airTick();
    assert(ic.starts==4 && dev.airStatus==N24_TIMEOUT && zero(ic.ic_psk,32));
    reset(q,N24_SAE);assert(!dev.setProperties(&d));reset(q,N24_FORGET);
    dev.airEnabled=false;assert(!dev.setProperties(&d));
    assert(!dev.airWanted && !ic.ic_des_esslen && zero(ic.ic_sae_password,64));
    dev.airEnabled=true;ic.result=13;reset(q,N24_PSK);
    assert(dev.setProperties(&d)==kIOReturnUnsupported && dev.airStatus==N24_FAULT && !dev.airWanted);
    ic.result=ENETRESET;ic.failScan=true;
    assert(dev.setProperties(&d)==kIOReturnNotReady && dev.airStatus==N24_FAULT && !dev.airWanted);
    assert(!ic.ic_des_esslen && zero(ic.ic_psk,32));
    ic.failScan=false;assert(!dev.setProperties(&d));ic.ic_state=IEEE80211_S_RUN;
    ic.ic_if.if_link_state=LINK_STATE_UP;ic.n.ni_port_valid=1;dev.airTick();
    ic.failScan=true;ic.ic_if.if_link_state=0;
    for(int i=0;i<45;i++)dev.airTick();
    assert(!dev.airWanted && dev.airStatus==N24_FAULT && zero(ic.ic_psk,32));
    N24Readout a={N24_API,N24_UP,0,7,1,0,"en4",0,0,0x100000001ULL,0x100000002ULL,0,0,0};assert(!air_online(&a));
    assert(!air_ipv4(0xa9fe0101)&&!air_ipv4(0x7f000001)&&air_ipv4(0xc0a80201));
    a.state=N24_LOOKING;
    for(unsigned flag=0;flag<128;flag++){a.survey=flag;assert(*air_survey(&a));}
    assert(air_share(2)!=air_share(3));a.state=N24_UP;
    a.address=1;N24Readout b=a;assert(air_current(&a,&b));
    b.owner+=0x100000000ULL;assert(!air_current(&a,&b));b=a;
    b.child+=0x100000000ULL;assert(!air_current(&a,&b));b=a;
    b.session++;assert(!air_current(&a,&b));b=a;b.interfaceName[2]='7';assert(!air_current(&a,&b));
    assert(!air_device_name("en1X")&&!air_device_name("en")&&!air_device_name("en123456")&&!air_device_name("lo0"));
    assert(air_allow(32,63)&&!air_allow(33,8)&&!air_allow(1,64)&&!air_allow(0,11));
    printf("PASS %u frame shapes + guarded joins, SAE/PSK switching, carrier, sleep, one retry, timeout, erasure, address and route binding\n",cases);
    return 0;
}
