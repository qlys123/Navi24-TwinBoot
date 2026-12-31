// SPDX-License-Identifier: GPL-3.0-only
// N24BT 1.0.0, adapted 2026-12-30 for the RTL8922A combo module.
// Independent of IOKit so the same decisions run in the host fixtures.
#pragma once
namespace N24BT {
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
    return sub!=0 && sub!=0xffff && ver>=0x0c && ver<=0x10 &&
        rev!=0xffff && !rom(sub,rev,ver);
}
static inline bool complete(const unsigned char *p,unsigned n) {
    return p && n>=2 && n<=257 && (unsigned)p[1]+2==n;
}
static inline bool ack(unsigned sent,unsigned got) {
    // Some controllers omit the final-marker flag from the echo.
    return sent==got || ((sent & 0x80)!=0 && (sent & 0x7f)==got);
}
template <typename Probe,typename Sleep>
bool waitInterface(Probe probe,Sleep delay) {
    for (unsigned pass=0;pass<=8;++pass) {
        int result=probe();
        if (result!=0) return result>0;
        if (pass!=8) delay(40);
    }
    return false;
}
template <typename Probe,typename Sleep>
bool waitVersion(Probe probe,Sleep delay) {
    for (unsigned attempt=0;attempt<3;++attempt) {
        if (attempt) delay(60*attempt);
        int result=probe();
        if (result!=0) return result>0;
    }
    return false;
}
}
