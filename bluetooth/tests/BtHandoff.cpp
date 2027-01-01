// SPDX-License-Identifier: GPL-3.0-only
// Same handoff code and exact property as RealtekBTPatcher 1.0.3.
#include <stdint.h>
#include <assert.h>
#include <string.h>
#include <stdio.h>
#include "../BtPolicy.hpp"
struct Flag {} yes;
static Flag *const kOSBooleanTrue=&yes;
static unsigned version_major=24;
struct TestFirmware {
    unsigned step=0;
    unsigned n24Stage() const{return step;}
};
struct USB {
    Flag *marker=nullptr;
    unsigned disappear=0,probes=0,upload=0,bt=0,rename=0,step=0,reads=0;
    int handoff=-1;
    const char *result=nullptr;
    bool write=true,read=true;
    bool isInactive(){return disappear && ++probes>=disappear;}
    bool setProperty(const char *k,Flag *v){
        assert(v==kOSBooleanTrue);
        if(!strcmp(k,"FirmwareLoaded")){++upload;return true;}
        assert(!strcmp(k,"RealtekFirmwareLoaded") && ++bt==1);
        if(write) marker=v;
        return write;
    }
    void setProperty(const char *k,const char *v){
        assert(!strcmp(k,"N24BTResult") && !result);
        result=v;
    }
    void setProperty(const char *k,uint64_t n,unsigned bits){
        assert(bits==32);
        if(!strcmp(k,"N24BTStage")) step=(unsigned)n;
        else {assert(!strcmp(k,"N24BTHandoff") && n<=1 && handoff<0);handoff=(int)n;}
    }
    Flag *getProperty(const char *k){
        assert(!strcmp(k,"RealtekFirmwareLoaded"));
        ++reads;return read?marker:nullptr;
    }
    void setName(const char *s){assert(!strcmp(s,"Bluetooth USB Host Controller"));++rename;}
};
struct Sim {
    USB *m_pDevice;
    TestFirmware *m_pBtRealtek;
    bool metadata=false;
    void publish(bool isSucceed){
#include "../BtHandoff.inc"
        metadata=true;
    }
};
int main(){
    unsigned count=0;
    for(unsigned n=0;n<=255;n++)
    for(unsigned flags=0;flags<16;flags++)
    for(unsigned stop=0;stop<=4;stop++)
    for(unsigned major=20;major<=26;major++){
        version_major=major;
        TestFirmware fw={n};
        USB u; u.write=flags&2;u.read=flags&4;u.disappear=stop;
        Sim s={&u,(flags&8)?&fw:nullptr};
        bool ok=flags&1;
        bool live=ok && (flags&8) && (n==12 || n==13) && stop!=1;
        bool mark=live && stop!=2;
        bool passed=mark && u.write && u.read && stop!=3;
        s.publish(ok);
        assert(u.step==((flags&8)?n:1));
        assert(u.handoff==int(passed) && u.bt==unsigned(mark));
        assert(u.reads==unsigned(mark && u.write));
        assert(u.rename==unsigned(live && major>=21));
        assert(u.upload==unsigned(live && n==12) && s.metadata==(live && n==12));
        assert(!strcmp(u.result,!live?"unconfirmed":n==12?"verified":"resident"));
        if(n==13)assert(!u.upload && !s.metadata);
        ++count;
    }
    printf("PASS %u actual BT handoff combinations, warm/cold separation, no upload labels for resident, USB detach and marker write/read failure.\n",count);
}
