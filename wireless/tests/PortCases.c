/* SPDX-License-Identifier: GPL-2.0-or-later
 * Exercise the actual N24Air preferences transaction using inert object handles.
 * No host network API, process, account or privilege changes.
 */
#include <stdint.h>
#include <stdio.h>
#include <stdbool.h>
#include <string.h>
#include <assert.h>
#include "../app/AirUI.h"
typedef const void *R;
typedef long L;
#define API(...)
#define CF(x) ((R)#x)
static N24Readout device;
static unsigned liveIndex, reads, changeAt, locks, commits, applies, creates, auths;
static unsigned char generation[257];
static int missing, enabled, member, autoIP, clash, group, virtualPort, duplicate;
static int noPort, noPrefs, noRead, staleID, moved, denied, fail, stage, wrote, held;
static L bytes;
static int mockPrefs,mockAuth,mockCurrent,mockNewSet,mockPort,mockLayer,mockOther;
static int mockService,mockInterfaces,mockCollection,mockGroup,mockMembers,mockEmpty,mockState;
static R saved;
static const char *deviceName;
static N24Readout readAir(void) {
    if(++reads==changeAt) device.child^=1ULL<<45;
    return device;
}
static unsigned if_nametoindex(const char *name) {return !strcmp(name,"en4")?liveIndex:0;}
static R string(const char *s){return s;}
static void drop(R v){(void)v;}
static int CFEqual(R a,R b){return a && b && (a==b || !strcmp((const char*)a,(const char*)b));}
static R SCPreferencesGetSignature(R p){assert(p==&mockPrefs);return generation;}
static L CFDataGetLength(R s){assert(s==generation);return bytes;}
static const unsigned char *CFDataGetBytePtr(R s){assert(s==generation);return generation;}
static L CFArrayGetCount(R a){
    if(a==&mockInterfaces) return noPort?0:1+duplicate;
    if(a==&mockCollection) return missing && !wrote ? (clash?1:0) : 1;
    if(a==&mockGroup || a==&mockMembers) return 1;
    assert(a==&mockEmpty);return 0;
}
static R CFArrayGetValueAtIndex(R a,L i){
    assert(i>=0 && i<CFArrayGetCount(a));
    if(a==&mockInterfaces || a==&mockMembers) return &mockPort;
    if(a==&mockGroup) return &mockGroup;
    return &mockService;
}
static R SCNetworkInterfaceGetBSDName(R x){
    if(x==&mockLayer) return NULL;
    return x==&mockPort?deviceName:"en8";
}
static R SCNetworkInterfaceGetInterfaceType(R x) {
    return x==&mockPort && virtualPort!=2 ? CF(kSCNetworkInterfaceTypeEthernet) : NULL;
}
static R SCNetworkInterfaceGetInterface(R x){
    if(x==&mockLayer)return &mockPort;
    if(x==&mockPort && virtualPort==1)return &mockOther;
    return NULL;
}
static R groups(R p,int what){
    assert(p==&mockPrefs);if(group<0) return NULL;
    return group==what?&mockGroup:&mockEmpty;
}
static R SCBridgeInterfaceCopyAll(R p){return groups(p,1);}
static R SCBondInterfaceCopyAll(R p){return groups(p,2);}
static R SCVLANInterfaceCopyAll(R p){return groups(p,3);}
static R SCBridgeInterfaceGetMemberInterfaces(R p){assert(p==&mockGroup);return &mockMembers;}
static R SCBondInterfaceGetMemberInterfaces(R p){assert(p==&mockGroup);return &mockMembers;}
static R SCVLANInterfaceGetPhysicalInterface(R p){assert(p==&mockGroup);return &mockPort;}
static R SCNetworkServiceCopyProtocol(R s,R k){assert(s==&mockService && k);return &mockState;}
static int SCNetworkProtocolGetEnabled(R s){return s==&mockState && autoIP!=2;}
static R SCNetworkProtocolGetConfiguration(R s){assert(s==&mockState);return &mockState;}
static R CFDictionaryGetValue(R s,R k){
    assert(s==&mockState && k);return autoIP?CF(kSCValNetIPv4ConfigMethodDHCP):"Manual";
}
static R SCNetworkSetCopyServices(R set){assert(set==&mockCurrent);return member?&mockCollection:&mockEmpty;}
static R SCNetworkServiceGetServiceID(R s){assert(s==&mockService);return commits && staleID?"other":"service";}
static R SCNetworkServiceCopyAll(R p){assert(p==&mockPrefs);return noRead?NULL:&mockCollection;}
static R SCNetworkServiceGetInterface(R s){
    assert(s==&mockService);
    return clash==1?&mockOther:clash==2?&mockLayer:clash==3?NULL:&mockPort;
}
static R SCNetworkServiceGetName(R s){assert(s==&mockService);return clash==1?"N24Air":"Other Ethernet";}
static int SCNetworkServiceGetEnabled(R s){assert(s==&mockService);return enabled;}
static int AuthorizationCreate(R r,R e,unsigned flags,R *a){
    assert(!r && !e && !flags && !auths);
    if(denied==1) return 1;
    ++auths;*a=&mockAuth;return 0;
}
static void AuthorizationFree(R a,unsigned flags){assert(a==&mockAuth && !flags && auths==1);--auths;}
static R SCPreferencesCreate(R a,R r,R p){assert(!a&&r&&!p);return noPrefs || (commits && fail==7)?NULL:&mockPrefs;}
static R SCPreferencesCreateWithAuthorization(R a,R r,R p,R x){
    assert(!a&&r&&!p&&x==&mockAuth);return denied==2?NULL:&mockPrefs;
}
static int SCPreferencesLock(R p,int wait) {
    assert(!held && auths && !wait && p==&mockPrefs);
    if(denied==3)return 0;
    ++locks;held=1;return 1;
}
static int SCPreferencesUnlock(R p){assert(held && p==&mockPrefs);held=0;return 1;}
static R SCNetworkSetCopyCurrent(R p){assert(p==&mockPrefs);return commits && moved?&mockNewSet:&mockCurrent;}
static R SCNetworkSetGetSetID(R s){return s==&mockCurrent?"set":"changed";}
static R SCNetworkInterfaceCopyAll(void){return &mockInterfaces;}
static int step(int id){assert(held && locks && auths && ++stage==id);return fail!=id;}
static R SCNetworkServiceCreate(R p,R t){
    assert(p==&mockPrefs && t==&mockPort && !wrote && missing);
    ++creates;return step(1)?&mockService:NULL;
}
static int SCNetworkServiceEstablishDefaultConfiguration(R s){assert(s==&mockService);return step(2);}
static int SCNetworkServiceSetName(R s,R name){assert(s==&mockService && !strcmp(name,"N24Air"));return step(3);}
static int SCNetworkSetAddService(R set,R s){
    assert(s==&mockService && set==&mockCurrent);saved=s;return wrote=step(4);
}
static int SCPreferencesCommitChanges(R p){
    assert(wrote && saved && p==&mockPrefs && !commits);
    if(!step(5))return 0;
    ++commits;return 1;
}
static int SCPreferencesApplyChanges(R p){assert(p==&mockPrefs && commits==1);++applies;return step(6);}
#include "../app/AirPortSetup.h"
static PortTicket fresh(void) {
    assert(!held && !auths);
    device=(N24Readout){N24_API,N24_OFF,0,0,1,0,"en4",0,0,0x100000001ULL,0x200000001ULL,0,0,0};
    liveIndex=7;reads=changeAt=locks=commits=applies=creates=auths=0;
    missing=enabled=member=autoIP=1;clash=group=virtualPort=duplicate=0;
    noPort=noPrefs=noRead=staleID=moved=denied=fail=stage=wrote=held=0;
    bytes=32;deviceName="en4";saved=NULL;
    memset(generation,0x3A,sizeof(generation));
    PortTicket t={0};t.device=device;return t;
}
static PortTicket scan(void) {
    PortTicket t=fresh();
    assert(portSetup(&t,0)==PORT_MISSING && t.count==32 && !locks && !creates && !commits && !auths);
    reads=0;return t;
}
static void blocked(PortTicket t,int rc) {
    assert(portSetup(&t,1)==rc);
    assert(!commits && !applies && !held && !auths);
}
int main(void){
    PortTicket t=fresh();
    assert(portSetup(&t,1)==PORT_CHANGED && !creates && !auths);
    for(int n=0;n<65536;++n){
        t=scan();
        device.owner^=(uint64_t)(n+1)<<32;
        blocked(t,PORT_CHANGED);assert(!creates && !locks);
    }
    for(int i=0;i<32;++i){
        t=scan();generation[i]^=1;
        blocked(t,PORT_CHANGED);assert(!creates);
    }
    for(L i=-1;i<=257;++i) {
        t=fresh();bytes=i;
        assert(portSetup(&t,0)==(i>0 && i<=256?PORT_MISSING:PORT_CHANGED));
        assert(!creates && !auths);
    }
    for(int i=1;i<=3;++i) {
        t=scan();denied=i;blocked(t,PORT_DENIED);assert(!creates);
        t=scan();clash=i;blocked(t,PORT_CONFLICT);assert(!creates);
        t=scan();group=i;blocked(t,PORT_CONFLICT);assert(!creates);
        t=scan();changeAt=i;blocked(t,PORT_CHANGED);
    }
    for(int i=1;i<=7;++i){
        t=scan();fail=i;
        if(i<=5)blocked(t,PORT_ERROR);
        else assert(portSetup(&t,1)==PORT_SAVED && commits==1 && applies==1);
    }
    for(int i=1;i<=2;++i){
        t=scan();virtualPort=i;blocked(t,PORT_CONFLICT);
        t=scan();changeAt=i+3;assert(portSetup(&t,1)==PORT_SAVED && commits==1);
    }
    for(int i=0;i<=1;++i){
        t=scan();missing=0;enabled=i;
        blocked(t,i?PORT_ACTIVE:PORT_DISABLED);assert(!creates);
        t=scan();missing=0;autoIP=i*2;
        blocked(t,PORT_MANUAL);assert(!creates);
        t=scan();autoIP=i*2;blocked(t,PORT_ERROR);
    }
    t=scan();missing=0;member=0;blocked(t,PORT_EXTERNAL);
    t=scan();member=0;blocked(t,PORT_ERROR);
    t=scan();noRead=1;blocked(t,PORT_CONFLICT);
    t=scan();noPort=1;blocked(t,PORT_CHANGED);
    t=scan();liveIndex=14;blocked(t,PORT_CHANGED);
    t=scan();duplicate=1;blocked(t,PORT_CONFLICT);
    t=scan();deviceName="en8";blocked(t,PORT_CHANGED);
    t=scan();device.api++;blocked(t,PORT_CHANGED);
    t=scan();device.state=N24_SLEEP;blocked(t,PORT_CHANGED);
    t=scan();device.service=0;blocked(t,PORT_CHANGED);
    t=scan();group=-1;blocked(t,PORT_CONFLICT);
    t=scan();staleID=1;assert(portSetup(&t,1)==PORT_SAVED);
    t=scan();moved=1;assert(portSetup(&t,1)==PORT_SAVED);
    t=scan();assert(portSetup(&t,1)==PORT_DONE && commits==1 && applies==1 && !held && !auths);
    assert(portSetup(&t,1)==PORT_ACTIVE && commits==1 && creates==1 && !held && !auths);
    puts("PASS 65536 registry substitutions, 259 signature lengths, 32 stale byte positions, disabled/manual/external services, duplicates, bridge/bond/VLAN, denied access, 7 transaction faults, committed readback and duplicate click. Mock calls only.");
    return 0;
}
