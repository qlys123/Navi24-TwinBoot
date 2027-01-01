// SPDX-License-Identifier: BSD-3-Clause
// N24Radeon 1.2.0. One persistent reporter per successful, resident Lilu plug-in.
// Loader callbacks may run with interrupts off. They only publish immutable
// pointers and enqueue work. No registry calls or sleeping locks on this path.
#ifndef N24_TEST
#include <IOKit/IOLocks.h>
#include <kern/thread_call.h>
#endif
enum N24Choice : unsigned {
    Pending, Single, Other, Multiple, NoInventory, NoMarker
};
static unsigned selected;
static struct N24Report {
    IOLock *guard;
    thread_call_t work;
    IOService *service;
} report;
struct N24Load {
    unsigned phase;  // 0 new, 1 busy, 2 published
    mach_vm_address_t header;
    size_t length;
    unsigned written,layout;
};
static N24Load calls[Kexts];
static unsigned repeats;
// Active, generation and a four-bit copy mask share one atomic word. A
// late callback may finish, but cannot report a handoff for the next load.
static unsigned handoff;
static constexpr unsigned serving=16u;
static void newLibrary() {
    const unsigned old=__atomic_load_n(&handoff,__ATOMIC_RELAXED);
    __atomic_store_n(&handoff,(old+32u)&~31u,__ATOMIC_RELEASE);
}
static void openLibrary() {
    __atomic_fetch_or(&handoff,serving,__ATOMIC_RELEASE);
}

static void publishN24(thread_call_param_t,thread_call_param_t) {
    IOLockLock(report.guard);
    IOService *to=report.service;
    if (to) to->retain();
    IOLockUnlock(report.guard);
    if (!to) return;
    unsigned status=__atomic_load_n(&selected,__ATOMIC_ACQUIRE);
    if (status!=Pending) {
        to->setProperty("Card",state.card);
        to->setProperty("Card number",state.device,32);
        to->setProperty("N24Revision",state.board,32);
        static const char *keys[Kexts]={"Library","Graphics","Display","Board check"};
        unsigned ready=0,seen=0,verified=0,total=0;
        for (unsigned i=0;i<Kexts;++i) {
            const char *value=__atomic_load_n(&state.kexts[i],__ATOMIC_ACQUIRE);
            if (!strcmp(value,"ready")) ready|=1u<<i;
            if (__atomic_load_n(&calls[i].phase,__ATOMIC_ACQUIRE)==2) seen|=1u<<i;
            unsigned layout=__atomic_load_n(&calls[i].layout,__ATOMIC_ACQUIRE);
            unsigned count=__atomic_load_n(&calls[i].written,__ATOMIC_ACQUIRE);
            if (layout && count && !strcmp(value,"ready") && (seen & (1u<<i))) {
                verified|=1u<<i;
                total+=count;
            }
            to->setProperty(keys[i],value);
        }
        to->setProperty("N24Callbacks",seen,32);
        to->setProperty("N24Ready",ready,32);
        to->setProperty("N24Repeated",__atomic_load_n(&repeats,__ATOMIC_RELAXED),32);
        to->setProperty("N24Selection",status,32);
        to->setProperty("N24Verified",verified,32);
        to->setProperty("N24Regions",total,32);
        const auto proof=__atomic_load_n(&handoff,__ATOMIC_ACQUIRE);
        to->setProperty("N24FirmwareCopies",
                        (verified&1u) && (proof&serving) ? proof&15u : 0u,32);
        to->setProperty("N24DisplayBuild",__atomic_load_n(&calls[Display].layout,__ATOMIC_ACQUIRE),32);
    }
    to->release();
}
static bool initN24() {
    report.guard=IOLockAlloc();
    if (!report.guard) return false;
    report.work=thread_call_allocate_with_options(publishN24,nullptr,THREAD_CALL_PRIORITY_KERNEL,THREAD_CALL_OPTIONS_ONCE);
    if (!report.work) { IOLockFree(report.guard);report.guard=nullptr;return false; }
    return true;
}
static void tell() {
    if (report.work) thread_call_enter(report.work);
}
static void copiedN24(unsigned ticket,unsigned part) {
    if (!(ticket&serving) || part>=4) return;
    const auto bit=1u<<part;
    const auto generation=ticket&~15u;
    // At most three other distinct bits can arrive in this generation.
    while ((ticket&~15u)==generation && !(ticket&bit)) {
        if (__atomic_compare_exchange_n(&handoff,&ticket,ticket|bit,false,__ATOMIC_ACQ_REL,__ATOMIC_ACQUIRE)) {
            tell();
            return;
        }
    }
}
static bool bindN24(IOService *candidate) {
    if (!report.guard || !candidate) return false;
    IOLockLock(report.guard);
    bool valid=!report.service || report.service==candidate;
    if (valid) report.service=candidate;
    IOLockUnlock(report.guard);
    if (valid) tell();
    return valid;
}
static void unbindN24(IOService *candidate) {
    if (!report.guard) return;
    IOLockLock(report.guard);
    if (candidate==report.service) report.service=nullptr;
    IOLockUnlock(report.guard);
}
static bool enterN24(unsigned i,mach_vm_address_t start,size_t length) {
    if (i>=Kexts || !start || !length || __atomic_load_n(&selected,__ATOMIC_ACQUIRE)!=Single) return false;
    auto &event=calls[i];
    unsigned phase=__atomic_load_n(&event.phase,__ATOMIC_ACQUIRE);
    if (phase==1 || !__atomic_compare_exchange_n(&event.phase,&phase,1,false,__ATOMIC_ACQ_REL,__ATOMIC_ACQUIRE)) {
        __atomic_fetch_add(&repeats,1u,__ATOMIC_RELAXED);
        return false;
    }
    if (phase==2 && event.header==start && event.length==length) {
        __atomic_store_n(&event.phase,2u,__ATOMIC_RELEASE);
        __atomic_fetch_add(&repeats,1u,__ATOMIC_RELAXED);
        tell();
        return false;
    }
    __atomic_store_n(&event.written,0u,__ATOMIC_RELEASE);
    __atomic_store_n(&event.layout,0u,__ATOMIC_RELEASE);
    __atomic_store_n(&state.kexts[i],"checking",__ATOMIC_RELEASE);
    event.header=start;
    event.length=length;
    return true;
}
static void finishN24(unsigned i,const char *result) {
    __atomic_store_n(&state.kexts[i],result,__ATOMIC_RELEASE);
    __atomic_store_n(&calls[i].phase,2u,__ATOMIC_RELEASE);
    tell();
}
