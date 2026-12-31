// SPDX-License-Identifier: BSD-3-Clause
// Deterministic model of the public KPIs used by the reporter.
#pragma once
#include <cassert>
#include <cstdint>
using thread_call_param_t=void *;
using thread_call_t=void (*)(void *,void *);
static const unsigned THREAD_CALL_PRIORITY_KERNEL=1,THREAD_CALL_OPTIONS_ONCE=1;
static thread_call_t queued;
static bool failLock,failWorker;
struct IOLock {bool held=false;};
static IOLock guard;
static IOLock *IOLockAlloc(){return failLock?nullptr:&guard;}
static void IOLockFree(IOLock *l){assert(l==&guard && !l->held);}
static void IOLockLock(IOLock *l){assert(l && !l->held);l->held=true;}
static void IOLockUnlock(IOLock *l){assert(l && l->held);l->held=false;}
static thread_call_t thread_call_allocate_with_options(thread_call_t fn,void *,unsigned priority,unsigned flags){
    assert(priority==THREAD_CALL_PRIORITY_KERNEL && flags==THREAD_CALL_OPTIONS_ONCE);
    return failWorker?nullptr:fn;
}
static void thread_call_enter(thread_call_t fn){assert(!guard.held && fn);queued=fn;}
static void drain(){unsigned i=0;while(queued){auto c=queued;queued=nullptr;c(nullptr,nullptr);assert(++i<=3);}}
static unsigned holds;
static void (*onWrite)();
static bool marker=true;
static void trigger(){
    assert(!guard.held);
    if(onWrite){auto t=onWrite;onWrite=nullptr;t();}
}
