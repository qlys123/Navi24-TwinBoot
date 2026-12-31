/* SPDX-License-Identifier: BSD-3-Clause
 * Two independent command queues, six rounds, guard bytes on both ends.
 * The Metal code and the host model use the very same offset and data plan.
 */
#ifndef NAVI24_TRANSFER_CHECK
#define NAVI24_TRANSFER_CHECK
#include <stdint.h>
#include <stddef.h>
enum { TxLanes=2, TxRounds=6, TxWords=1<<20, TxBytes=TxWords*4, TxCapacity=TxBytes+1024 };
#define TX_TOTAL UINT64_C(0x005ffff854e00000)
typedef struct { unsigned src,local,dst; uint32_t seed; } TxPlan;
static int tx_plan(unsigned phase,unsigned lane,TxPlan *p){
    if(!p||phase>=TxRounds||lane>=TxLanes)return 0;
    unsigned index=phase*TxLanes+lane;
    p->src=256*(1+index%3);p->local=256*(1+(index+1)%3);p->dst=256*(1+(index+2)%3);
    p->seed=0xb91d7205u^((index+1)*0x9e3779b9u);
    return 1;
}
static uint32_t tx_value(uint32_t i,uint32_t seed){return (i*0x045d9f3bu)^seed;}
static int tx_setup(const TxPlan *p,uint32_t *source,uint32_t *output,size_t len){
    if(!p||!source||!output||len!=TxCapacity||source==output||
       p->src<256||p->src>768||p->local<256||p->local>768||
       p->dst<256||p->dst>768||((p->src|p->local|p->dst)&255))return 0;
    for(unsigned i=0;i<TxCapacity/4;i++){
        unsigned j=i-p->src/4;
        source[i]=j<TxWords?tx_value(j,p->seed):0xc6e12fa7u;
        output[i]=0x5b5b5b5bu;
    }
    return 1;
}
static int tx_validate(const TxPlan *p,const uint32_t *output,size_t len,uint64_t *total,size_t *bad){
    if(!p||!output||len!=TxCapacity||!total||!bad||p->dst<256||p->dst>768||(p->dst&255))return 0;
    uint64_t sum=*total;
    for(unsigned i=0;i<TxCapacity/4;++i){
        unsigned j=i-p->dst/4;
        if(output[i]!=(j<TxWords?tx_value(j,p->seed):0x5b5b5b5bu)){
            *bad=i;return 0;
        }
        if(j<TxWords)sum+=output[i];
    }
    *total=sum;
    return 1;
}
#endif
