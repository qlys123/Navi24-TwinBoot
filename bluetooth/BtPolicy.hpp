// SPDX-License-Identifier: GPL-3.0-only
// N24BT 1.2.0, adapted 2027-01-01 for the RTL8922A combo module.
// Independent of IOKit so the same decisions run in the host fixtures.
#pragma once
namespace N24BT {
enum Stage {
    Begin=0, Open=1, Configuration=2, Interface=3, Pipes=4, Version=5,
    Other=6, CheckRunning=7, Chip=8, Data=9, Upload=10, Confirm=11,
    Verified=12, Resident=13
};
static inline bool composite(unsigned klass,unsigned sub,unsigned protocol,unsigned number,int another) {
    // HCI USB, sections 2.2.1-2.2.2. The second, audio interface alone
    // does not turn a single Bluetooth function into a composite device.
    return number!=0 || another || (klass!=0 && (klass!=0xe0 || sub!=1 || protocol!=1));
}
static inline bool buffers(const unsigned char *p,unsigned n) {
    if (!p || n!=8 || p[0]) return false;
    unsigned acl=p[1]|((unsigned)p[2]<<8), packets=p[4]|((unsigned)p[5]<<8);
    return acl>=27 && acl!=65535 && packets && packets!=65535;
}
// HCI Read Local Supported Features (0x1003), page zero. A running
// RTL8922A must support both BR/EDR and LE. This report contains no IDs.
static inline bool dualMode(const unsigned char *p,unsigned length) {
    return p && length==9 && !p[0] && (p[5]&0x60u)==0x40u;
}
static inline bool target(unsigned v,unsigned p) {
    return (v == 0x0489 && p == 0xe130) ||
           (v == 0x0bda && (p == 0x8922 || p == 0xd922 || p == 0xd923)) ||
           (v == 0x13d3 && (p == 0x3616 || p == 0x3617));
}
static inline bool hci(unsigned kind,unsigned sub,unsigned protocol,unsigned alt) {
    return kind==0xe0 && sub==1 && protocol==1 && alt==0;
}
static inline bool rom(unsigned sub,unsigned rev,unsigned ver) {
    return sub==0x8922 && rev==0x000a && ver==0x0c;
}
static inline bool started(unsigned sub,unsigned rev,unsigned ver) {
    return sub!=0 && sub!=0xffff && sub!=0x8922 && ver>=0x0c && ver<=0x10 &&
        rev!=0xffff && rev!=0 && rev!=0x000a;
}
static inline bool residentCandidate(unsigned sub,unsigned rev,unsigned ver) {
    if (!started(sub,rev,ver)) return false;
    switch(sub) {
        case 0x1200: case 0x8723: case 0x8821: case 0x8822:
        case 0x8761: case 0x8851: case 0x8852: return false;
        default:return true;
    }
}
static inline bool complete(const unsigned char *p,unsigned n) {
    return p && n>=2 && n<=257 && (unsigned)p[1]+2==n;
}
enum { Ignore=0, Accepted=1, Stop=-1 };
static inline int event(const unsigned char *p,unsigned n,unsigned opcode,unsigned capacity) {
    if (!complete(p,n)) return Ignore;
    if (p[0]==0x10) return Stop; // hardware error
    if (p[0]==0x0f) { // command status
        if (n!=6 || (p[4]|((unsigned)p[5]<<8))!=opcode) return Ignore;
        return p[2] ? Stop : Ignore;
    }
    if (p[0]!=0x0e || n<5 || (p[3]|((unsigned)p[4]<<8))!=opcode) return Ignore;
    return n>5 && n-5<=capacity ? Accepted : Stop;
}
static inline bool ack(unsigned sent,unsigned got) {
    // Some controllers omit the final-marker flag from the echo.
    return sent==got || ((sent & 0x80)!=0 && (sent & 0x7f)==got);
}
template <typename Probe,typename Sleep>
bool waitInterface(Probe probe,Sleep delay) {
    for (unsigned pass=0;pass<=12;++pass) {
        int result=probe();
        if (result!=0) return result>0;
        if (pass!=12) delay(pass<8 ? 40 : 100);
    }
    return false;
}
template <typename Probe,typename Sleep>
bool waitVersion(Probe probe,Sleep delay, bool after=false) {
    const unsigned post[4]={30,70,180,360};
    for (unsigned attempt=0;attempt<(after?4u:3u);++attempt) {
        if (after) delay(post[attempt]);
        else if (attempt) delay(60*attempt);
        int result=probe();
        if (result!=0) return result>0;
    }
    return false;
}
}
