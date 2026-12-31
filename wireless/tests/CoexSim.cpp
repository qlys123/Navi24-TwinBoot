// SPDX-License-Identifier: GPL-2.0-or-later
#include "../driver/AirCoex.h"
#include <assert.h>
#include <stdio.h>
static void verify(n24_coex *p,unsigned expected) {
    assert(p->mode==expected);
    for(int i=0;i<4;i++)
        assert(n24_coex_exclusive(p,i&1,i&2)==(!i && expected!=N24_SPLIT_GRANT));
}
int main() {
    unsigned samples=0;
    const unsigned values[]={0,2,0x80000,0xffffffffu};
    for(unsigned mask=0;mask<32;++mask) {
        unsigned eligible=(mask&15)==15;
        unsigned shared=eligible && (mask&16);
        unsigned base=shared?1:eligible?5:0;
        for(unsigned inputs=0;inputs<1024;inputs++) {
            n24_coex p={(unsigned char)(mask&1),1,3};
            n24_coex_start(&p,mask&2,mask&4,mask&8,mask&16);
            verify(&p,base);
            bool known=false;
            for(unsigned j=0;j<5;j++) {
                unsigned old=p.mode, k=(inputs>>(j*2))&3;
                known=known || (k==1 || k==2);
                int changed=n24_coex_sample(&p,values[k]);
                verify(&p,!shared ? base : k==3 ? 4 : known ? 3 : 2);
                assert(changed==(old!=p.mode));
                assert(!!p.known==(known && shared));
                samples++;
            }
            n24_coex_start(&p,mask&2,mask&4,mask&8,mask&16);
            verify(&p,base);
            assert(!p.known);
        }
    }
    n24_coex a={1,0,0},b={1,0,0};
    n24_coex_start(&a,1,1,1,1);n24_coex_start(&b,1,1,1,1);
    n24_coex_sample(&a,2);n24_coex_sample(&a,0);n24_coex_sample(&b,0);
    verify(&a,3);verify(&b,2);
    printf("PASS %u shared-antenna samples, real OFF, invalid reads, independent devices and restart\n",samples);
}
