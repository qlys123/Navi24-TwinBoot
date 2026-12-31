// SPDX-License-Identifier: BSD-3-Clause
#ifndef N24_METER_HPP
#define N24_METER_HPP
#include "N24Package.h"
namespace n24zen {
inline bool target(uint32_t b,uint32_t d,uint32_t c,uint32_t signature,
                   uint32_t leaf1c,uint32_t energy,const char *brand) {
    if (b!=0x68747541 || d!=0x69746e65 || c!=0x444d4163 || (leaf1c & 0x80000000U) ||
        (signature & 0x0fff0ff0U)!=0x00a20f10U || !(energy & (1u<<14)) || !brand) return false;
    const char expected[]="AMDRyzen55600XT6-CoreProcessor";
    unsigned j=0;
    for (unsigned i=0; i<48 && brand[i]; ++i) {
        if (brand[i]==' ') continue;
        if (j>=sizeof(expected)-1 || expected[j++]!=brand[i]) return false;
    }
    return j==sizeof(expected)-1;
}
struct Snapshot {
    uint64_t absolute,continuous;
    uint32_t units,energy;
};
static constexpr uint64_t ns=1000000000ULL;
inline bool eligible(const Snapshot &s) {
    return s.absolute && s.continuous && s.units>=10 && s.units<=20;
}
inline bool interval(const Snapshot &a,const Snapshot &b,uint64_t &ms) {
    if (b.absolute<a.absolute || b.continuous<a.continuous) return false;
    uint64_t t=b.absolute-a.absolute,wall=b.continuous-a.continuous;
    uint64_t gap=wall>=t ? wall-t : t-wall;
    if (t<3*ns || t>8*ns || gap>10000000ULL) return false;
    ms=(t+500000ULL)/1000000ULL;
    return true;
}
inline bool estimate(const Snapshot &a,const Snapshot &b,uint32_t ticket,N24PowerResult &out) {
    out={};
    uint64_t ms=0;
    if (!ticket || !eligible(a) || !eligible(b) || a.units!=b.units || !interval(a,b,ms)) return false;
    // The package counter wraps at 32 bits. Even the largest accepted unit
    // and power at 8 seconds cannot span one full counter range.
    uint32_t delta=b.energy-a.energy;
    uint64_t divisor=(ms<<a.units);
    uint64_t mw=(uint64_t(delta)*1000000ULL+divisor/2)/divisor;
    if (mw<100 || mw>350000) return false;
    out={N24_ZEN_VERSION,ticket,uint32_t((mw+50)/100)*100,uint32_t(ms)};
    return true;
}
class Meter {
    uint32_t active=0;
    Snapshot start={};
    uint64_t next=0;
public:
    template<class Reader>
    bool step(const N24PowerRequest &p, Snapshot now, Reader read,N24PowerResult &out) {
        out={};
        if (!n24PowerValid(&p) || !now.continuous || !now.absolute) return false;
        if (p.kind==N24_BEGIN) {
            if (now.continuous<next ||
                (active && (now.continuous<=start.continuous ||
                 now.continuous-start.continuous<=8*ns))) return false;
            clear();
            next=now.continuous+5*ns;
            if (!read(now) || !eligible(now)) return false;
            active=p.ticket;start=now;
            return true;
        }
        if (active!=p.ticket) return false;
        uint64_t ms=0;
        if (!interval(start,now,ms)) {
            if (now.continuous<start.continuous || now.continuous-start.continuous>8*ns) clear();
            return false;
        }
        Snapshot before=start;
        clear();
        return read(now) && estimate(before,now,p.ticket,out);
    }
    void clear() { active=0;start={}; }
};
}
#endif
