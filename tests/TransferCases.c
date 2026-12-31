// SPDX-License-Identifier: BSD-3-Clause
#include <assert.h>
#include <stdio.h>
#include <string.h>
#include "../native/TransferCheck.h"
static uint32_t a[TxLanes][TxCapacity/4],b[TxLanes][TxCapacity/4],gpu[TxLanes][TxCapacity/4];
int main(void) {
    TxPlan p[TxLanes];
    uint64_t sum=0;size_t bad=0;
    assert(!tx_plan(0,2,p)&&!tx_plan(6,0,p)&&!tx_plan(0,0,NULL));
    for(unsigned phase=0;phase<TxRounds;++phase){
        for(unsigned lane=0;lane<TxLanes;++lane){
            TxPlan *s=p+lane;
            assert(tx_plan(phase,lane,s));
            assert(s->src!=s->local&&s->src!=s->dst&&s->dst!=s->local);
            assert(tx_setup(s,a[lane],b[lane],TxCapacity));
            assert(!tx_validate(s,b[lane],TxCapacity,&sum,&bad));
            memcpy(gpu[lane]+s->local/4,a[lane]+s->src/4,TxBytes);
            memcpy(b[lane]+s->dst/4,gpu[lane]+s->local/4,TxBytes);
        }
        for(unsigned lane=0;lane<TxLanes;++lane){
            TxPlan *s=p+lane;uint64_t prev=sum;
            assert(!tx_validate(s,b[lane^1],TxCapacity,&sum,&bad));
            unsigned at=s->dst/4;
            unsigned mutate[]={0,at-1,at,at+TxWords/2,at+TxWords-1,at+TxWords,TxCapacity/4-1};
            for(unsigned i=0;i<sizeof(mutate)/sizeof(mutate[0]);++i){
                unsigned j=mutate[i];b[lane][j]^=1;
                assert(!tx_validate(s,b[lane],TxCapacity,&sum,&bad)&&bad==j&&sum==prev);
                b[lane][j]^=1;
            }
            assert(tx_validate(s,b[lane],TxCapacity,&sum,&bad));
        }
    }
    assert(sum==TX_TOTAL);
    for(unsigned i=0;i<=1024;i++){
        assert(tx_plan(0,0,p));p[0].src=i;
        assert(tx_setup(p,*a,*b,TxCapacity)==(i==256||i==512||i==768));
    }
    assert(!tx_validate(p,*b,TxCapacity-4,&sum,&bad)&&!tx_setup(p,*a,*a,TxCapacity));
    printf("PASS CPU transfer model, 2 lanes x 6, 84 damaged samples, mixed lanes and stale data rejected, %016llx. No Metal.\n",(unsigned long long)sum);
    return 0;
}
