// SPDX-License-Identifier: GPL-2.0-only
// Run the compiled driver's actual watchdog against synthetic link readings.
#include <stdint.h>
#include <stdio.h>
#include <assert.h>
#include "../driver/N24Link.h"
using UInt32=uint32_t;
enum {__ENABLED=0,__LINK_UP=1,LinkStatus=4,kPowerStateOn=1,PHYstatus=0,CounterAddrLow=1,CounterDump=8};
struct IOTimerEventSource {
    unsigned schedules=0;
    void setTimeoutMS(unsigned ms){assert(ms==1000);++schedules;}
};
struct Device {
    bool opened=true;
    bool isOpen(void *owner){assert(owner);return opened;}
};
static bool test_bit(unsigned bit,unsigned *value){return (*value&(1u<<bit))!=0;}
struct Registers {
    bool mmio_addr=true;unsigned phy=0,stat=0,reads=0;
};
static unsigned RTL_R32(Registers *r,int which){
    ++r->reads;return which==PHYstatus?r->phy:r->stat;
}
struct N24Ether {
    Registers linuxData; Device device,*pciDevice=&device;
    IOTimerEventSource timer,*timerSource=&timer;
    N24Link n24Link;
    unsigned powerState=1,stateFlags=1,stats=0,dumps=0,checks=0,changes=0;
    unsigned txDescDoneLast=0,txDescDoneCount=3;
    bool inactive=false,netif=true,statData=true,netStats=true,etherStats=true,hang=false;
    bool isInactive(){return inactive;}
    void rtl812xCheckLinkStatus(Registers *r) {
        assert(r->phy!=~0U);
        if(r->phy&LinkStatus)stateFlags|=2;else stateFlags&=~2U;
        ++changes;n24Link.reset();
    }
    bool txHangCheck(){
        ++checks;
        if(hang){stateFlags=1;n24Link.reset();}
        return hang;
    }
    void statUpdateThread(){assert(dumps>stats && !(linuxData.stat&CounterDump));++stats;}
    void rtl812xDumpTallyCounter(Registers *){assert(!(linuxData.stat&CounterDump));++dumps;}
    void timerActionRTL8125(IOTimerEventSource *);
    void tick(unsigned phy){linuxData.phy=phy;timerActionRTL8125(timerSource);}
};
#include "../driver/N24Link.inc"
int main(){
    unsigned runs=0;
    for(unsigned mask=0;mask<65536;++mask)for(unsigned initial=0;initial<2;++initial) {
        N24Ether ctrl;ctrl.stateFlags=1|(initial<<1);
        bool up=initial,first=false;
        unsigned changes=0;
        for(int t=0;t<16;t++){
            bool wire=(mask&(1u<<t))!=0;
            if(wire==up)first=false;
            else if(!first)first=true;
            else {up=wire;first=false;++changes;}
            ctrl.tick(wire?LinkStatus:0);
            assert(((ctrl.stateFlags&2)!=0)==up && ctrl.changes==changes);
        }
        assert(ctrl.timer.schedules==16 && ctrl.txDescDoneLast==3);
        ++runs;
    }
    N24Ether d;
    d.tick(LinkStatus);d.tick(~0U);d.tick(LinkStatus);assert(!d.changes);
    d.tick(LinkStatus);assert(d.changes==1 && !d.stats && !d.dumps);
    d.tick(LinkStatus);assert(d.dumps==1 && !d.stats);
    d.linuxData.stat=CounterDump;d.tick(LinkStatus);assert(d.dumps==1 && !d.stats);
    d.linuxData.stat=0;d.tick(LinkStatus);assert(d.dumps==2 && d.stats==1);
    d.linuxData.stat=~0U;d.tick(LinkStatus);assert(d.dumps==2 && d.stats==1);
    d.hang=true;d.linuxData.stat=0;d.tick(LinkStatus);
    assert(!d.n24Link.pending && d.dumps==2 && d.stats==1 && !(d.stateFlags&2));
    N24Ether c;IOTimerEventSource wrong;
    c.inactive=true;c.tick(4);c.inactive=false;c.netif=false;c.tick(4);
    c.netif=true;c.powerState=0;c.tick(4);c.powerState=1;
    c.device.opened=false;c.tick(4);c.device.opened=true;
    c.linuxData.mmio_addr=false;c.tick(4);c.linuxData.mmio_addr=true;
    c.timerActionRTL8125(&wrong);c.timerActionRTL8125(nullptr);
    c.stateFlags=0;c.tick(4);c.stateFlags=1;c.pciDevice=nullptr;c.tick(4);
    assert(!c.timer.schedules && !c.linuxData.reads);
    printf("PASS %u link histories, lost interrupts, debounce, invalid reads, busy counters, restart and detached/disabled timer\n",runs);
    return 0;
}
