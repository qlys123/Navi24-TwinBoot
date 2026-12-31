// SPDX-License-Identifier: GPL-2.0-or-later
// Build and exercise the actual N24Air output path against a fixed ring.
#include <stdint.h>
#include <stdio.h>
#include <assert.h>
#define __PRIVATE_SPI__ 1
using UInt32=uint32_t;using IOReturn=int;using IOOptionBits=unsigned;
enum {kIOReturnSuccess=0,kIOReturnNoResources=1,kIOReturnOutputDropped=2,kIOReturnOutputSuccess=0,
      MBUF_TYPE_FREE=-1,MBUF_PKTHDR=1,IEEE80211_S_AUTH=1,IEEE80211_S_ASSOC=2,IEEE80211_S_RUN=3,
      IEEE80211_F_AUTO_JOIN=8,RTW89_FLAG_ENABLED=1,IFF_RUNNING=1};
struct Packet {int type=1,flags=1,length=80,done=0;};
using mbuf_t=Packet *;
static int mbuf_type(mbuf_t p){return p->type;}
static int mbuf_flags(mbuf_t p){return p->flags;}
static int mbuf_pkthdr_len(mbuf_t p){return p->length;}
static unsigned accepted,dropped,tx,authTicks;
static void freePacket(mbuf_t p){assert(!p->done);p->done=1;++dropped;}
struct Queue {
    mbuf_t slot=nullptr;
    bool refuse=false;
    bool lockEnqueue(mbuf_t p){
        assert(!p->done);
        if(refuse||slot)return false;
        ++accepted;slot=p;return true;
    }
};
struct Send {bool active=false;Queue *queue;};
static bool ifq_is_oactive(Send *s){return s->active;}
static void ifq_clr_oactive(Send *s){s->active=false;}
struct IONetworkInterface {
    Packet frames[130]={};unsigned next=0,count=0,wakes=0;
    bool paused=false;
    IOReturn dequeueOutputPackets(int n,mbuf_t *p){
        assert(n==1&&!paused);if(next>=count)return kIOReturnNoResources;
        *p=&frames[next++];return 0;
    }
    void signalOutputThread(){++wakes;paused=false;}
};
struct Net {
    unsigned if_flags=IFF_RUNNING,room=0;
    Queue soft; Send if_snd={false,&soft}; IONetworkInterface *iface=nullptr;
    void (*if_start)(Net *)=nullptr;
};
struct Node {bool ni_port_valid=true;};
struct Station {
    unsigned ic_state=IEEE80211_S_RUN,ic_des_esslen=1,ic_mgt_timer=0,ic_flags=0;
    Node node;Node *ic_bss=&node;
    Net ic_if;
};
static void ieee80211_watchdog(Net *){++authTicks;}
static bool rtw89LinuxTxAvailable(Net *p){return p->room!=0;}
struct RTWCore89 {
    struct Context{unsigned sc_flags=RTW89_FLAG_ENABLED;Station sc_ic;} sc;
    Net &linuxContext=sc.sc_ic.ic_if;
    Station *get80211Controller(){return &sc.sc_ic;}
    static void resumeTransmit(void *opaque);
    static void start(Net *n) {
        if(!n->room){n->if_snd.active=true;return;}
        if(auto *p=n->soft.slot){
            assert(!p->done);p->done=2;++tx;n->soft.slot=nullptr;--n->room;
        }
        if(!n->room)n->if_snd.active=true;
    }
    void timer(){
        auto *sc=&this->sc;auto *owner=this;auto *ifp=&linuxContext;
#include "../driver/AirTimers.inc"
    }
};
struct N24AirController {
    RTWCore89 hw;RTWCore89 *fHalService=&hw;
    IONetworkInterface net;IONetworkInterface *fNetIf=&net;
    bool airReady=true,airEnabled=true,airAsleep=false;
    N24AirController(){hw.linuxContext.iface=fNetIf; hw.linuxContext.if_start=RTWCore89::start;}
    IOReturn outputStart(IONetworkInterface *,IOOptionBits);
    UInt32 outputPacket(mbuf_t,void *);
};
#include "../driver/AirTx.inc"
#include "../driver/AirResume.inc"
static void sendRun(unsigned cap,unsigned count,bool missed){
    N24AirController d;
    auto &dev=d.hw;auto &n=dev.linuxContext;auto &net=d.net;
    unsigned prev=tx,prevDrop=dropped;
    n.room=cap;net.count=count;
    if(count>=4){net.frames[2].length=8;net.frames[3].flags=0;}
    for(unsigned turns=0;net.next<count || n.soft.slot;turns++){
        assert(turns<512);
        if(!net.paused){
            auto was=net.next;
            net.paused=d.outputStart(&net,0)==kIOReturnNoResources;
            assert(net.next-was<=32);
        }
        if(net.paused){
            unsigned wakes=net.wakes;
            RTWCore89::resumeTransmit(&dev);assert(net.wakes==wakes && !n.room);
            n.room=cap;
            if(missed)dev.timer();else RTWCore89::resumeTransmit(&dev);
            if(n.room)assert(net.wakes==wakes+1&&!net.paused);
            unsigned before=net.wakes;RTWCore89::resumeTransmit(&dev);
            assert(before==net.wakes);
        }
    }
    assert(tx-prev==count-(count>=4?2:0)&&dropped-prevDrop==(count>=4?2:0));
    for(unsigned i=0;i<count;i++)assert(net.frames[i].done==((count>=4&&(i==2||i==3))?1:2));
}
int main(){
    unsigned cases=0;
    for(unsigned size=1;size<=40;size++)
      for(unsigned len=1;len<=130;len++)for(int mode=0;mode<2;mode++){
        sendRun(size,len,mode!=0);++cases;
      }
    N24AirController d;auto &hw=d.hw;auto &ic=hw.sc.sc_ic;auto &net=d.net;auto &n=ic.ic_if;
    net.count=4;n.room=1;
    d.airAsleep=true;assert(d.outputStart(&net,0)==kIOReturnNoResources&&!net.next);
    d.airAsleep=false;ic.node.ni_port_valid=false;
    assert(d.outputStart(&net,0)==kIOReturnNoResources&&!net.next);
    n.if_snd.active=true;RTWCore89::resumeTransmit(&hw);assert(!net.wakes);
    ic.node.ni_port_valid=true;n.if_flags=0;n.if_snd.active=true;RTWCore89::resumeTransmit(&hw);
    assert(!net.wakes&&n.if_snd.active);
    n.if_flags=IFF_RUNNING;hw.sc.sc_flags=0;RTWCore89::resumeTransmit(&hw);
    assert(!net.wakes);hw.sc.sc_flags=RTW89_FLAG_ENABLED;
    n.iface=nullptr;RTWCore89::resumeTransmit(&hw);assert(!net.wakes);
    n.iface=&net;n.soft.refuse=true;assert(!d.outputStart(&net,0)&&net.next==4&&!n.soft.slot);
    ic.ic_mgt_timer=1;hw.timer();assert(!authTicks);
    ic.ic_state=IEEE80211_S_AUTH;hw.timer();assert(authTicks==1);
    ic.ic_state=IEEE80211_S_ASSOC;hw.timer();assert(authTicks==2);
    ic.ic_flags=IEEE80211_F_AUTO_JOIN;hw.timer();assert(authTicks==2);
    ic.ic_flags=0;ic.ic_des_esslen=0;hw.timer();assert(authTicks==2);
    assert(accepted==tx);
    printf("PASS %u pull queue cases, %u completions, %u isolated drops, missing callbacks, wakeups, timers and detach\n",cases,tx,dropped);
    return 0;
}
