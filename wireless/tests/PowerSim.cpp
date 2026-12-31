// SPDX-License-Identifier: GPL-2.0-or-later
// Deterministic lifecycle shim. Includes the shipping C++ bodies without a kernel.
#include <stdint.h>
#include <stdio.h>
#include <assert.h>
#include "../driver/AirLink.h"

using UInt32=uint32_t;
using IOReturn=int;
enum {kIOReturnSuccess,kIOReturnBadArgument,kIOReturnNotReady,kIOReturnUnsupported,
      kIOReturnNoMemory,kIOReturnError,IOPMAckImplied=0};
enum {kIONetworkFeatureMultiPages=9, kPowerStateOff=0,kPowerStateOn=1,kPowerStateCount=2,
      kIONetworkLinkValid=1,kWatchDogTimerPeriod=1000,IEEE80211_F_AUTO_JOIN=8,
      THREAD_CALL_OPTIONS_ONCE=1,THREAD_CALL_PRIORITY_KERNEL=2};
static int failPoint,step,live,events,active,timerCount,attached,sleeps,watchdog,superCount;
static bool powerError,queueError;
static bool allowed(){return ++step!=failPoint;}
static bool OSCompareAndSwap(unsigned from,unsigned to,volatile UInt32 *p) {
    if(*p!=from) return false;
    *p=to;return true;
}
struct OSObject {
    int refs=0;
    void retain(){++refs;++live;}
    void release(){assert(refs>0);--refs;--live;}
};
#define OSSafeReleaseNULL(y) do{if(y){y->release();y=nullptr;}}while(0)
#define OSDynamicCast(t,y) static_cast<t *>(y)
#define OSMemberFunctionCast(t,x,y) nullptr
struct IOService:OSObject {
    IOReturn registerPowerDriver(OSObject *,void *,int count){assert(count==2);return 0;}
    void registerService(){}
};
static int opens,earlyFeatures;
struct IOPCIDevice:IOService {
    bool memory=false,master=false,inactive=false;
    OSObject *holder=nullptr;
    bool open(OSObject *who) {
        if(holder||!allowed())return false;
        holder=who;++opens;return true;
    }
    void close(OSObject *who) { assert(holder==who&&!attached);holder=nullptr;--opens; }
    bool isInactive(){return inactive;}
    bool setMemoryEnable(bool enabled){assert(holder&&!inactive);bool old=memory;memory=enabled;return old;}
    bool setBusMasterEnable(bool enabled){assert(holder&&!inactive);bool old=master;master=enabled;return old;}
};
struct IONetworkInterface:IOService {};
struct IONetworkMedium {};
struct IOWorkLoop:OSObject {
    bool locked=false;
    int runAction(IOReturn(*f)(OSObject *,void *,void *,void *,void *),
                  OSObject *o,void *a=nullptr) {
        assert(refs && !locked);locked=true;
        int rc=f(o,a,nullptr,nullptr,nullptr);locked=false;return rc;
    }
    int addEventSource(OSObject *src) {
        if(!allowed()) return kIOReturnError;
        ++events;src->retain();return 0;
    }
    void removeEventSource(OSObject *src){assert(events>0);--events;src->release();}
};
static IOWorkLoop loop,*_fWorkloop;
struct IOCommandGate:OSObject {
    static IOCommandGate *commandGate(OSObject *,const int *) {
        if(!allowed()) return nullptr;
        static IOCommandGate c;assert(!c.refs);c.retain();return &c;
    }
    void enable(){assert(refs);}
};
static IOCommandGate *_fCommandGate;
struct IOTimerEventSource:OSObject {
    bool ticking=false;
    static IOTimerEventSource *timerEventSource(OSObject *,void *) {
        if(!allowed()) return nullptr;
        static IOTimerEventSource t;assert(!t.refs);t.retain();return &t;
    }
    void enable(){assert(refs);}
    void disable(){assert(!ticking);}
    void setTimeoutMS(unsigned ms){
        assert(ms==kWatchDogTimerPeriod && refs);
        if(!ticking)++timerCount;
        ticking=true;
    }
    void cancelTimeout(){if(ticking)--timerCount;ticking=false;}
};
struct MockInterface {
    int ic_flags=0;
    void (*if_watchdog)(MockInterface *)=[](MockInterface *){++watchdog;};
};
static void ether_ifdetach(MockInterface *p){assert(p && attached==1);}
struct HAL:OSObject {
    MockInterface ic;
    MockInterface *get80211Controller(){return &ic;}
    bool initWithController(OSObject *,IOWorkLoop *,IOCommandGate *){return allowed();}
    bool attach(IOPCIDevice *){if(!allowed())return false;++attached;return true;}
    void detach(IOPCIDevice *){assert(!active&&attached==1);--attached;}
    IOReturn enable(IONetworkInterface *p){
        assert(p&&attached==1&&!active);
        if(powerError)return kIOReturnError;
        active=1;return 0;
    }
    void disable(IONetworkInterface *p){assert(active==1&&p);active=0;++sleeps;}
};
static HAL *createRealtekHal(IOPCIDevice *p){
    assert(p);
    if(!allowed())return nullptr;
    static HAL h;assert(!h.refs);h.retain();return &h;
}

using thread_call_param_t=void *;
using Callback=void(*)(void *,void *);
struct Call{Callback function=nullptr;void *arg=nullptr,*param=nullptr;bool pending=false;};
static Call call;
static Call *thread_call_allocate_with_options(Callback c,void *o,int priority,int options){
    assert(priority==THREAD_CALL_PRIORITY_KERNEL&&options==THREAD_CALL_OPTIONS_ONCE);
    if(queueError)return nullptr;
    assert(!call.function);call={c,o,nullptr,false};return &call;
}
static bool thread_call_enter1(Call *p,void *arg){
    assert(p && p->function);
    bool prior=p->pending;p->param=arg;p->pending=true;return prior;
}
static bool thread_call_cancel(Call *p){bool old=p->pending;p->pending=false;return old;}
static void thread_call_free(Call *p){assert(p&&!p->pending);*p={};}
static void runDeferred(){
    assert(call.pending && call.function);call.pending=false;
    call.function(call.arg,call.param);
}

struct MockController:IOService {
    virtual UInt32 getFeatures()const{return 0;}
    bool start(IOService *p){
        // Real preflight query in the base class before creating the workloop.
        assert(!_fWorkloop&&getFeatures()==kIONetworkFeatureMultiPages);++earlyFeatures;
        assert(p);_fWorkloop=&loop;loop.retain();
        if(!allowed())return false;
        ++superCount;return true;
    }
    void stop(IOService *){assert(superCount>0);--superCount;}
    void free(){}
    IOCommandGate *getCommandGate(){static IOCommandGate g;return allowed()?&g:nullptr;}
    bool createMediumTables(const IONetworkMedium **p){
        static IONetworkMedium n;*p=&n;return allowed();
    }
    bool setCurrentMedium(const IONetworkMedium *){return allowed();}
    bool setSelectedMedium(const IONetworkMedium *){return allowed();}
    bool attachInterface(IONetworkInterface **p,bool){
        if(!allowed())return false;
        static IONetworkInterface n;assert(!n.refs);*p=&n;n.retain();return true;
    }
    void detachInterface(IONetworkInterface *p,bool){assert(p->refs==1);}
    void setLinkStatus(int status){assert(status==kIONetworkLinkValid);}
    void setProperty(const char *,unsigned long long n,int w){assert(n==N24_API&&w==32);}
};
using super=MockController;
struct N24AirController:MockController {
    UInt32 getFeatures()const override;
    bool airOpen=false,airMemory=false,airMaster=false;
    IOPCIDevice *pciNub=nullptr;
    HAL *fHalService=nullptr;
    IONetworkInterface *fNetIf=nullptr;
    IOTimerEventSource *watchdogTimer=nullptr;
    IOWorkLoop *airLoop=nullptr;
    IOService *pmPolicyMaker=nullptr;
    Call *powerOnThreadCall=nullptr;
    bool airReady=false,airEnabled=false,airResume=false,airAsleep=false,airWanted=false;
    bool airTimerAdded=false,airGateAdded=false,airAttached=false,listing=false,inactive=false;
    unsigned airStatus=~0U,acks=0,ticks=0,forgets=0,pmPowerState=kPowerStateOn;
    void *powerStateArray=nullptr;
    static constexpr int tsleepHandler=0;
    N24Window airWindow={};
    bool isInactive(){return inactive;}
    void acknowledgeSetPowerState(){++acks;}
    void airState(unsigned s){airStatus=s;}
    void airEndBrowse(){listing=false;}
    void airTick(){++ticks;}
    void airForget(){assert(!airEnabled);airWanted=false;++forgets;}
    MockInterface *getIfp(){return fHalService->get80211Controller();}
    bool start(IOService *); bool airSetup();
    void watchdogAction(IOTimerEventSource *);
    IOReturn airPowerUp();void airPowerDown();
    IOReturn enable(IONetworkInterface *);IOReturn disable(IONetworkInterface *);
    IOReturn setPowerState(unsigned long,IOService *);
    IOReturn registerWithPolicyMaker(IOService *);
    void setPowerStateOff();void setPowerStateOn();
    IOReturn setWakeOnMagicPacket(bool);
    void unregistPM();void stop(IOService *);void free();
};
#include "../driver/AirLifetime.inc"
#include "../driver/AirPower.inc"
static void clean(){
    assert(!n24Claimed&&!opens&&!live&&!events&&!active&&!attached&&!timerCount&&!superCount);
    assert(!call.function&&!_fCommandGate&&!_fWorkloop);
}
int main(){
    IOPCIDevice pci;
    IOService pm;
    int fails=0;
    for(failPoint=1;failPoint<30;failPoint++) {
        N24AirController d;step=0;
        bool ready=d.start(&pci);
        if(ready)d.stop(&pci);else ++fails;
        d.free();clean();assert(!pci.memory&&!pci.master&&!pci.holder);
        if(ready)break;
    }
    assert(fails>=14&&earlyFeatures==fails+1);failPoint=0;
    for(unsigned bits=0;bits<4;++bits) {
        IOPCIDevice test;
        test.master=bool(bits&1);test.memory=bool(bits&2);
        N24AirController dev;assert(dev.start(&test));
        assert(test.master&&test.memory&&test.holder==&dev);
        dev.stop(&test);dev.free();clean();
        assert(test.master==bool(bits&1)&&test.memory==bool(bits&2)&&!test.holder);
    }
    IOPCIDevice removed;
    N24AirController unplug;assert(unplug.start(&removed));
    removed.inactive=true;unplug.stop(&removed);unplug.free();clean();
    assert(!removed.holder);
    IOPCIDevice busy;busy.holder=&pm;
    N24AirController refused;assert(!refused.start(&busy));refused.free();clean();
    assert(busy.holder==&pm&&!busy.master&&!busy.memory);
    N24AirController d;assert(d.start(&pci));
    N24AirController duplicate;assert(!duplicate.start(&pci));duplicate.free();
    assert(d.airLoop&&d.airStatus==N24_OFF&&events==2);
    assert(d.registerWithPolicyMaker(nullptr)==kIOReturnBadArgument);
    queueError=true;assert(d.registerWithPolicyMaker(&pm)==kIOReturnNoMemory);queueError=false;
    assert(!d.registerWithPolicyMaker(&pm));
    assert(!d.setPowerState(10,&pm)&&!d.setPowerState(kPowerStateOn,&pm));
    assert(!d.setWakeOnMagicPacket(false)&&d.setWakeOnMagicPacket(true)==kIOReturnUnsupported);
    assert(d.enable(nullptr)==kIOReturnNotReady);
    assert(!d.enable(d.fNetIf)&&!d.enable(d.fNetIf)&&active&&timerCount==1);
    d.watchdogAction(d.watchdogTimer);assert(d.ticks==1 && watchdog==1);
    d.listing=true;
    d.airWindow.airTicks=29;d.airWindow.stable=5;
    for(unsigned i=0;i<1000;i++){
        assert(d.setPowerState(kPowerStateOff,&pm)==20000000);
        assert(d.setPowerState(kPowerStateOff,&pm)==20000000);
        assert(d.refs==1 && call.pending);runDeferred();
        assert(d.airAsleep&&!d.listing&&!active&&!timerCount&&d.airResume&&d.airStatus==N24_SLEEP);
        d.watchdogAction(d.watchdogTimer);assert(d.ticks==1);
        assert(d.setPowerState(kPowerStateOn,&pm)==20000000);
        d.airWanted=(i%2)!=0;runDeferred();
        assert(d.acks==2*(i+1)&&!d.refs&&!d.airAsleep&&!d.airResume&&active&&timerCount==1);
        assert(d.airStatus==(d.airWanted?N24_RECOVER:N24_IDLE)&&!d.airWindow.airTicks&&!d.airWindow.stable);
    }
    assert(d.setPowerState(0,&pm));runDeferred();
    assert(!d.disable(d.fNetIf)&&!d.airResume);
    assert(d.setPowerState(1,&pm));runDeferred();assert(!active&&d.airStatus==N24_OFF);
    assert(d.setPowerState(0,&pm));runDeferred();
    assert(!d.enable(d.fNetIf)&&d.airResume&&!active);
    powerError=true;assert(d.setPowerState(1,&pm));runDeferred();
    assert(!d.airEnabled&&!timerCount&&d.airStatus==N24_FAULT);
    powerError=false;assert(!d.enable(d.fNetIf));
    assert(d.setPowerState(0,&pm));d.inactive=true;runDeferred();
    assert(active&&!d.airAsleep);
    d.inactive=false;assert(d.setPowerState(0,&pm));assert(call.pending&&d.refs==1);
    auto before=d.acks;d.stop(&pci);
    assert(!call.pending&&!d.refs&&d.acks==before+1&&!d.airReady&&d.forgets==1);
    d.free();clean();
    N24AirController e;
    assert(e.start(&pci)&&!e.registerWithPolicyMaker(&pm)&&!e.enable(e.fNetIf));
    assert(e.setPowerState(0,&pm));
    // Worker has left the queue as detach begins. It owns the final reference.
    call.pending=false;e.stop(&pci);
    assert(e.refs==1 && !e.acks && !active && e.airLoop);
    call.function(call.arg,call.param);
    assert(!e.refs && e.acks==1 && !e.airAsleep);
    e.free();clean();
    printf("PASS %d initialization failures, early getFeatures, PCI ownership, 1000 sleep/wake pairs, in-use, disable, fault, queue cancellation, worker during detach, all references balanced\n",fails);
    return 0;
}
