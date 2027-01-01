// SPDX-License-Identifier: GPL-2.0-or-later
// No interfaces, real frames, packet capture or credentials. Test the exact
// selection, copy, release and counter code used by the station path.
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <assert.h>
#include "../driver/AirFrame.h"

struct Packet {
    size_t length,first;
    bool chain;
    uint8_t payload[4096];
};
static uint8_t temporary[4096],expected[4096];
static unsigned allocated,released,copied,submitted;
static size_t bytes;
static bool refuseAlloc,refuseCopy,refuseSubmit,held;
static void *IOMalloc(size_t n) {
    assert(!held && n>=24 && n<=sizeof(temporary));allocated++;
    if(refuseAlloc)return nullptr;
    held=true;bytes=n;return temporary;
}
static void IOFree(void *p,size_t n){
    assert(held && p==temporary && n==bytes);held=false;released++;
    memset(temporary,0xa5,n);
}
static size_t mbuf_len(Packet *p){return p->first;}
static size_t mbuf_pkthdr_len(Packet *p){return p->length;}
static Packet *mbuf_next(Packet *p){return p->chain?p:nullptr;}
static void *mbuf_data(Packet *p){return p->payload;}
static int mbuf_copydata(Packet *p,size_t off,size_t n,void *dest) {
    if (n==2) {
        assert(p->chain && p->first<2 && !off);
        if (refuseCopy) return 1;
        memcpy(dest,p->payload,n);return 0;
    }
    assert(p->chain && p->first<n && !off && n==p->length && dest==temporary && held);
    copied++;
    if(refuseCopy)return 1;
    memcpy(dest,p->payload,p->first);
    memcpy(static_cast<unsigned char *>(dest)+p->first,p->payload+p->first,n-p->first);
    return 0;
}
using mbuf_t=Packet *;
static Packet replacement;
static unsigned pulls,consumed;
static bool refusePull;
static int mbuf_pullup(Packet **m,size_t n) {
    Packet *p=*m;
    assert(p->first<n && n<=36 && p->length>=n && p->chain);
    ++pulls;
    if(refusePull){++consumed;return 1;} // leaving the input pointer stale is deliberate
    replacement=*p;
    replacement.first=n;replacement.chain=n<p->length;
    *m=&replacement;return 0;
}
#include "../driver/AirHead.hpp"
struct Stats {unsigned outputPackets=0,outputErrors=0;};
struct Ifp {Stats *netStat;};
struct Controller {
    uint64_t direct=0,gather=0;
    unsigned stores=0,fail=0;
    bool setProperty(const char *name,uint64_t value,unsigned width) {
        assert(width==64);++stores;if(fail){--fail;return false;}
        if (!strcmp(name,"N24TxDirect")) direct=value;
        else {assert(!strcmp(name,"N24TxGather"));gather=value;}
        return true;
    }
};
struct Owner {
    int linuxContext=3;
    uint64_t n24Submitted[2]{},n24Previous[2]{};
    unsigned n24Sample=0;
    unsigned n24Sampled=0;
    Controller c{};
    Controller *getController(){return &c;}
} subject;
static bool rtw89LinuxTransmit(int *ctx,const uint8_t *frame,size_t n,bool mgmt,bool sw){
    assert(*ctx==3 && n<=sizeof(expected) && n>=24 && !memcmp(frame,expected,n));
    assert(mgmt==bool(n&1) && sw==bool(n&2));
    assert((frame==temporary)==held);
    ++submitted;
    return !refuseSubmit && n24_tx_header(frame,n)!=0;
}
static void send(Owner *owner,Ifp *ifp,Packet *m,bool management,bool softwareEncrypted) {
#include "../driver/AirSend.inc"
}
static void sample(Owner *owner) {
#include "../driver/AirSendReport.inc"
}
int main() {
    assert(!n24_tx_header(nullptr,24));
    uint8_t fc[2]={0,0};
    unsigned cases=0;
    static const int minbody[16]={4,6,10,6,0,12,0,0,12,0,2,6,2,2,2,0};
    for(unsigned mode=0;mode<65536;mode++) {
        fc[0]=(uint8_t)mode;fc[1]=(uint8_t)(mode>>8);
        unsigned base=mode&15, head=0, body=0;
        if(base==0 && (mode&768)==0) {
            head=(mode>>15)?28:24;
            body=(unsigned)minbody[(mode>>4)&15];
        }
        if(base==8) {
            unsigned width=((mode>>8)&3)==3?30u:24u;
            head=width+((mode&128)?(mode&32768?6u:2u):0u);
        }
        for(unsigned n=0;n<=42;n++) {
            assert(n24_tx_header(fc,n)==((n<head+body)?0:head));++cases;
        }
        assert(n24_tx_header(fc,4096)==head && !n24_tx_header(fc,4097));
    }
    printf("PASS %u synthetic header boundaries, including short management, address 4, QoS and control extensions.\n",cases);
    Packet m{};
    Packet *ptr=nullptr;
    assert(!n24_tx_ready(ptr));
    unsigned checks=0,failures=0;
    for (unsigned j=0;j<8;++j) {
        m.payload[0]=(uint8_t)((j&1)?136:8);
        m.payload[1]=(uint8_t)(((j&2)?3:0)|((j&4)?128:0));
        const unsigned want=24+((j&2)?6:0)+((j&1)?(j&4?6:2):0);
        for (unsigned l=23;l<=70;++l) for (unsigned first=0;first<=l;++first) {
            ptr=&m;
            m.first=first;m.length=l;m.chain=first<l;
            unsigned prior=pulls;
            assert(n24_tx_ready(ptr)==(l>=want));
            assert(pulls-prior==(l>=want && first<want));
            if(l>=want)assert(ptr && ptr->first>=want && ptr->length==l);
            if(l>=want && first<want) {
                ptr=&m;refusePull=true;
                assert(!n24_tx_ready(ptr) && !ptr && consumed==++failures);
                refusePull=false;
                if(first<2){
                    ptr=&m;refuseCopy=true;
                    assert(!n24_tx_ready(ptr) && ptr==&m);
                    refuseCopy=false;
                }
            }
            ++checks;
        }
    }
    printf("PASS %u chain splits and %u simulated consumptive pullup failures.\n",checks,failures);
    Owner retry{};retry.c.fail=1;sample(&retry);
    assert(retry.n24Sampled==2);
    for(int i=0;i<5;i++)sample(&retry);
    assert(retry.c.stores==3 && retry.n24Sampled==3);
    for(size_t i=0;i<sizeof(expected);i++)expected[i]=(uint8_t)(i*17+19);
    expected[0]=8; expected[1]=0;memcpy(m.payload,expected,sizeof(expected));
    Stats stats;Ifp net{&stats};
    sample(&subject);assert(subject.c.stores==2);
    for(size_t n=24;n<=4096;n++) {
        m.length=m.first=n;m.chain=false;
        send(&subject,&net,&m,n&1,n&2);
        assert(!held && allocated==copied && allocated==released);
        m.chain=true;m.first=(n+1)/2;
        send(&subject,&net,&m,n&1,n&2);
        assert(!held && !memcmp(m.payload,expected,n));
    }
    assert(allocated==4073 && copied==4073 && released==4073 && submitted==8146);
    assert(stats.outputPackets==8146 && stats.outputErrors==0);
    for(int i=0;i<4;i++)sample(&subject);
    assert(subject.c.stores==2);
    sample(&subject);
    assert(subject.c.direct==4073 && subject.c.gather==4073 && subject.c.stores==4);
    for(int i=0;i<13;i++)sample(&subject);
    assert(subject.c.stores==4);
    for(unsigned bits=1;bits<8;bits++) {
        refuseAlloc=bits&1;refuseCopy=bits&2;refuseSubmit=bits&4;
        auto a=allocated,r=released,c=copied,s=submitted;
        send(&subject,&net,&m,false,false);
        assert(!held && a+1==allocated && r+!refuseAlloc==released && c+!refuseAlloc==copied);
        assert(s+(!refuseAlloc&&!refuseCopy)==submitted);
    }
    refuseAlloc=refuseCopy=refuseSubmit=false;
    m.first=m.length;send(&subject,&net,&m,false,false);
    assert(stats.outputPackets==8147 && stats.outputErrors==7);
    m.first=2048;
    m.length=4097;send(&subject,&net,&m,false,false);
    m.length=4096;m.first=4097;send(&subject,&net,&m,false,false);
    m.first=4095;m.chain=false;send(&subject,&net,&m,false,false);
    m.first=m.length=23;send(&subject,&net,&m,false,false);
    assert(!held && stats.outputErrors==11 && stats.outputPackets==8147);
    puts("PASS 4073 contiguous sends + empty tail without staging, 4073 assembled chains, 11 rejected operations, unchanged bytes, matched release and timed statistics. No RF.");
}
