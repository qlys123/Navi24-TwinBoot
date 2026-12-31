// SPDX-License-Identifier: BSD-3-Clause
// N24Zen 1.0.0. No scheduler hook, timer, raw counter export or write operation.
#include <IOKit/IOService.h>
#include <IOKit/IOUserClient.h>
#include <IOKit/IOLocks.h>
#include <kern/task.h>
#include <kern/clock.h>
#include <mach/mach_time.h>
#include "Meter.hpp"
extern "C" int rdmsr_carefully(uint32_t,uint32_t *,uint32_t *);
namespace {
struct Words { uint32_t a,b,c,d; };
Words leaf(uint32_t n) {
    Words w={};
    __asm__ volatile("cpuid" : "=a"(w.a),"=b"(w.b),"=c"(w.c),"=d"(w.d) : "a"(n),"c"(0));
    return w;
}
bool supported() {
    auto v=leaf(0);
    if (v.a<1 || leaf(0x80000000).a<0x80000007U) return false;
    auto id=leaf(1);
    char name[48];
    for (unsigned i=0;i<3;++i) {
        auto row=leaf(0x80000002U+i);
        memcpy(name+16*i,&row,16);
    }
    return n24zen::target(v.b,v.d,v.c,id.a,id.c,leaf(0x80000007U).d,name);
}
bool readPackage(n24zen::Snapshot &s) {
    uint32_t low=0,high=0;
    if (rdmsr_carefully(0xC0010299U,&low,&high)) return false;
    s.units=(low>>8)&31;
    if (s.units<10 || s.units>20 || rdmsr_carefully(0xC001029BU,&low,&high)) return false;
    s.energy=low;
    return true;
}
}
class N24Zen final : public IOService {
    OSDeclareDefaultStructors(N24Zen)
    IOLock *lockObject=nullptr;
    n24zen::Meter meter;
    bool running=false;
public:
    bool start(IOService *provider) override {
        if (!supported() || !(lockObject=IOLockAlloc()) || !IOService::start(provider)) return false;
        running=true;
        registerService();
        return true;
    }
    IOReturn setProperties(OSObject *value) override {
        if (IOUserClient::clientHasPrivilege(current_task(),"consolesession")!=kIOReturnSuccess)
            return kIOReturnNotPrivileged;
        auto map=OSDynamicCast(OSDictionary,value);
        if (!map || map->getCount()!=1) return kIOReturnBadArgument;
        auto data=OSDynamicCast(OSData,map->getObject(N24_ZEN_KEY));
        if (!data || data->getLength()!=sizeof(N24PowerRequest)) return kIOReturnBadArgument;
        N24PowerRequest q={};memcpy(&q,data->getBytesNoCopy(),sizeof(q));
        if (!n24PowerValid(&q)) return kIOReturnBadArgument;
        if (!lockObject || !IOLockTryLock(lockObject)) return kIOReturnBusy;
        IOReturn rc=kIOReturnNotReady;
        if (running && !isInactive()) {
            n24zen::Snapshot at={};
            absolutetime_to_nanoseconds(mach_absolute_time(),&at.absolute);
            absolutetime_to_nanoseconds(mach_continuous_time(),&at.continuous);
            N24PowerResult result={};
            if (meter.step(q,at,readPackage,result)) {
                if (q.kind==N24_BEGIN) {
                    removeProperty(N24_ZEN_RESULT);
                    rc=kIOReturnSuccess;
                } else if (n24PowerResponse(&result,q.ticket) &&
                           setProperty(N24_ZEN_RESULT,&result,sizeof(result))) rc=kIOReturnSuccess;
            }
        }
        IOLockUnlock(lockObject);
        return rc;
    }
    void stop(IOService *provider) override {
        if (lockObject) {
            IOLockLock(lockObject);running=false;meter.clear();
            removeProperty(N24_ZEN_RESULT);
            IOLockUnlock(lockObject);
        }
        IOService::stop(provider);
    }
    void free() override {
        if (lockObject) { IOLockFree(lockObject);lockObject=nullptr; }
        IOService::free();
    }
};
OSDefineMetaClassAndStructors(N24Zen, IOService)
