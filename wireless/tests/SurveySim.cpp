// SPDX-License-Identifier: GPL-2.0-or-later
// Exercise the same scan, dispatch, bridge and resume bodies as the kext.
// No radio frames, OS interface or physical network adapter.
#include <stdio.h>
#include <assert.h>
#include <stdint.h>
#include <errno.h>
#include "../driver/AirSurvey.h"
enum { IEEE80211_CHAN_DISABLED=1, IEEE80211_CHAN_NO_IR=2,
       IEEE80211_CHAN_RADAR=4, IEEE80211_CHAN_NO_OFDM=8,
       NL80211_BAND_2GHZ=0, NL80211_BAND_5GHZ=1, NL80211_CHAN_WIDTH_20=2,
       IEEE80211_F_ASCAN=0x10, IEEE80211_S_SCAN=4, RTW89_FLAG_ENABLED=1, RTW89_FLAG_SCANNING=2 };
struct ieee80211_channel { unsigned band,center_freq,hw_value,flags; };
struct ieee80211_hw {
    struct {struct {ieee80211_channel *chan;unsigned width,center_freq1,center_freq2;}chandef;}conf;
    ieee80211_channel current;
    unsigned changes,depth;
};
struct Rtw89LinuxContext { ieee80211_hw *hardware; bool vif,scanning; };
struct WiphyGuard {
    ieee80211_hw *h;
    explicit WiphyGuard(ieee80211_hw *p):h(p){assert(!h->depth++);}
    ~WiphyGuard(){assert(!--h->depth);}
};
static bool firmware;
static bool rtw88_is_scanning(){return firmware;}
static ieee80211_channel *findChannel(ieee80211_hw *hw,unsigned id) {
    assert(hw->depth==1);return hw->current.hw_value==id?&hw->current:nullptr;
}
static void rtw88_sw_scan_switch_channel(ieee80211_hw *hw) {
    assert(hw->depth==1 && hw->conf.chandef.chan==&hw->current);
    assert(hw->conf.chandef.width==NL80211_CHAN_WIDTH_20 && hw->conf.chandef.center_freq2==0);
    assert(hw->conf.chandef.center_freq1==hw->current.center_freq);
    ++hw->changes;
}
#include "../driver/AirChannel.inc"
static ieee80211_channel any;
#define IEEE80211_CHAN_ANYC (&any)
struct Bss {ieee80211_channel *ni_chan;};
struct Station {Bss *ic_bss; unsigned ic_flags; int ic_state;};
static uint16_t ieee80211_chan2ieee(Station *,ieee80211_channel *c){return c->hw_value;}
struct Timer {unsigned value;void setTimeoutMS(unsigned v){value=v;}};
struct Driver {
    unsigned n24Flags,scanChannelCount,sc_flags,sends,dispatches;
    Rtw89LinuxContext linuxContext;
    Timer *scanDwellTimer;
    int sc_newstate(Station *ic,int,int arg){
        ++dispatches;
        if(ic->ic_flags&IEEE80211_F_ASCAN)++sends;
        ic->ic_flags|=0x40;
        if(arg==5)ic->ic_state=0;
        return arg;
    }
};
static int run(Driver *owner,Station *ic,int arg=0) {
    Driver *sc=owner;
    int previous=ic->ic_state,state=IEEE80211_S_SCAN;
    Bss *node=ic->ic_bss;
#include "../driver/AirScan.inc"
#include "../driver/AirDispatch.inc"
    if (visit && ic->ic_state==IEEE80211_S_SCAN)
        owner->scanDwellTimer->setTimeoutMS(n24_dwell(step,ic->ic_flags&IEEE80211_F_ASCAN));
    return result;
}
static void rtw89LinuxScanBegin(Rtw89LinuxContext *ctx){ctx->scanning=true;}
static bool rtw89LinuxIsScanning(Rtw89LinuxContext *ctx){return ctx->scanning && firmware;}
static void rtw89LinuxScanEnd(Rtw89LinuxContext *ctx){ctx->scanning=false;}
static void recover(Driver *owner,Station *ic) {
    Driver *sc=owner;
#include "../driver/AirRecover.inc"
}
int main() {
    const unsigned ids[]={1,2,3,4,5,6,7,8,9,10,11,12,13,36,40,44,48,52,56,60,64,100,104,108,
        112,116,120,124,128,132,136,140,144,149,153,157,161,165};
    unsigned cases=0;
    for(unsigned i=0;i<256;++i) {
        bool in=false;
        for(auto v:ids) in|=i==v;
        unsigned freq=(i<=13 ? 2407 : 5000)+i*5;
        for(unsigned mask=0;mask<512;++mask) {
            ieee80211_hw hw={};
            hw.current={unsigned(i>13)^((mask>>8)&1),freq+((mask>>4)&1),i,mask&15};
            firmware=!(mask&32);
            Driver d={};
            Timer t={};d.scanDwellTimer=&t;
            d.linuxContext={&hw,!(mask&64),true};
            Bss b={&hw.current};
            bool active=!(mask&128);
            Station ic={&b,active?16u:0u,IEEE80211_S_SCAN};
            bool skip=!in || (mask&(1|8|16|32|64|256));
            bool listen=i==12 || i==13 || (i>=52&&i<=144) || (mask&6) || !active;
            assert(!run(&d,&ic));
            assert(!hw.depth && hw.changes==!skip && d.dispatches==!skip);
            assert(d.sends==unsigned(!skip && !listen));
            assert(d.n24Flags==(skip?N24_SCAN_SKIP:N24_SCAN_VISIT));
            assert(d.scanChannelCount==!skip && t.value==(skip?32u:listen?142u:112u));
            assert(ic.ic_flags==((active?16u:0u)|(skip?0:64)));
            cases++;
        }
    }
    for(unsigned mask=0;mask<128;mask++) {
        Driver d={};Timer t={};Bss b={};
        ieee80211_channel c={1,5720,144,0};
        b.ni_chan=(mask&1)?nullptr:(mask&2)?IEEE80211_CHAN_ANYC:&c;
        Station ic={(mask&4)?nullptr:&b,0,(mask&8)?0:IEEE80211_S_SCAN};
        d.scanDwellTimer=(mask&16)?nullptr:&t;
        d.sc_flags=(mask&32)?0:RTW89_FLAG_ENABLED;firmware=!(mask&64);
        recover(&d,&ic);
        assert(bool(t.value)==!mask && bool(d.linuxContext.scanning)==!mask);
        assert(bool(d.sc_flags&RTW89_FLAG_SCANNING)==!mask);
        assert(d.n24Flags==unsigned(N24_SCAN_PEER|(!mask?N24_SCAN_RESTART:mask==64?N24_SCAN_HAL:0)));
    }
    ieee80211_hw hw={};hw.current={1,5720,144,0};
    Driver d={};Timer t={};d.scanDwellTimer=&t;
    Bss b={&hw.current};Station ic={&b,16,IEEE80211_S_SCAN};
    d.linuxContext={&hw,true,true};firmware=true;
    assert(run(&d,&ic,5)==5 && ic.ic_flags==64 && !d.sends && !t.value);
    b.ni_chan=IEEE80211_CHAN_ANYC;ic.ic_state=IEEE80211_S_SCAN;
    assert(run(&d,&ic)==EINVAL && !d.sends);
    printf("PASS %u channel, dwell and probe combinations, 128 recovery states and aborted dispatch\n",cases);
}
