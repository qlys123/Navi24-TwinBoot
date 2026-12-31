// SPDX-License-Identifier: BSD-3-Clause
// Register-free tests for the exact arithmetic, time and identity gates.
#include <assert.h>
#include <stdio.h>
#include <stdint.h>
#include "../Meter.hpp"
using namespace n24zen;
static Snapshot when(uint64_t second,uint32_t value=0,unsigned units=16) {
    return {second*ns,second*ns+200*ns,units,value};
}
int main(){
    const char *name="AMD Ryzen 5 5600XT 6-Core Processor             ";
    auto probe=[&](const char *brand,uint32_t signature=0x00a20f12,uint32_t flags=0,
                    uint32_t pwr=1u<<14,uint32_t amd=0x68747541){
        return target(amd,0x69746e65,0x444d4163,signature,flags,pwr,brand);};
    assert(probe(name)&&probe("  AMD Ryzen 5 5600XT    6-Core Processor   "));
    assert(!probe("AMD Ryzen 5 5600X 6-Core Processor") && !probe("AMD Ryzen 5 5600XT 6-Core Processor X"));
    assert(!probe(name,0x00A20F31)&&!probe(name,0x00A20F12,1u<<31)&&!probe(name,0x00A20F12,0,0));
    assert(!probe(name,0x00A20F12,0,1u<<14,0x756e6547));
    N24PowerResult out={};
    unsigned count=0;
    for(uint32_t u=10;u<=20;u++)for(uint32_t sec=3;sec<=8;++sec)for(uint32_t w=1;w<=350;++w)
    for(unsigned wrap=0;wrap<2;wrap++) {
        uint32_t base=wrap?0xfffffff0u:4u;
        uint32_t delta=(w*sec)<<u;
        assert(estimate(when(3,base,u),when(3+sec,base+delta,u),17,out));
        assert(n24PowerResponse(&out,17)&&!n24PowerResponse(&out,16));
        assert(out.milliwatts==w*1000&&out.elapsedMs==sec*1000);
        ++count;
    }
    auto a=when(2,0,16),b=when(6,4u*65536u*56u,16);
    assert(estimate(a,b,2,out)&&out.milliwatts==56000);
    b.continuous+=ns;
    assert(!estimate(a,b,2,out)&&!out.ticket);
    assert(!estimate(a,when(20,89),7,out)&&!estimate(a,when(1,55),7,out));
    assert(!estimate(a,when(7,2),3,out)&&!estimate(a,when(7,500,15),3,out));
    assert(!estimate(a,when(6,0xffffffff),3,out)&&!estimate(a,when(6,9,23),3,out));
    Meter m;unsigned calls=0;
    auto read=[&](Snapshot&){++calls;return true;};
    auto fault=[&](Snapshot&){++calls;return false;};
    N24PowerRequest start={1,N24_BEGIN,4},end={1,N24_END,4},foreign={1,N24_END,6};
    for(unsigned i=0;i<128;++i) {
        N24PowerRequest q={1,i,7};
        assert(n24PowerValid(&q)==(i==N24_BEGIN||i==N24_END));
        q.ticket=0;assert(!n24PowerValid(&q));q.ticket=0x80000000u;assert(!n24PowerValid(&q));
    }
    assert(!m.step(end,when(1),read,out)&&!calls);
    assert(m.step(start,when(1),read,out)&&!out.ticket&&calls==1);
    for(unsigned i=0;i<5000;++i) {
        assert(!m.step(start,when(3),read,out)&&!m.step(end,when(3),read,out));
        assert(!m.step(foreign,when(5),read,out));
    }
    assert(calls==1&&m.step(end,when(5,4u*65536u*40),read,out));
    assert(n24PowerResponse(&out,4)&&out.milliwatts==40000);
    assert(!m.step(end,when(5),read,out)&&!m.step(start,when(5),read,out)&&calls==2);
    assert(!m.step(start,when(6),fault,out)&&!m.step(start,when(7),read,out));
    assert(m.step(start,when(11),read,out)&&!m.step(start,when(18),read,out));
    assert(m.step(start,when(20),read,out)&&!m.step(end,when(24),fault,out));
    assert(!m.step(end,when(25),read,out));
    assert(m.step(start,when(26),read,out));m.clear();assert(!m.step(end,when(30),read,out));
    printf("PASS %u known powers, 32-bit wrap, sleep mismatch, target, faults, no stale result, 15000 blocked overlapping reads. Synthetic counters only.\n",count);
    return 0;
}
