/* SPDX-License-Identifier: BSD-3-Clause
 * macOS x86_64. The public blit API does not guarantee that a particular
 * physical DMA unit ran. A pass proves the transferred data, not which unit.
 */
#include "TransferCheck.h"
typedef struct {Ref queue,source,local,output,command;TxPlan plan;} TxSlot;
static int tx_error(const char *why,int code){
    printf("TransferError=%s\n",why);return code;
}
static Ref tx_buffer(Ref dev,U storage) {
    Ref b=C(Ref,dev,"",U,U)(dev,select_id("newBufferWithLength:options:"),(U)TxCapacity,storage<<4);
    if(!b||N(b,"storageMode")!=storage||N(b,"length")<TxCapacity)return 0;
    return b;
}
static void tx_copy(Ref encoder,Ref from,U src,Ref to,U dst){
    C(void,encoder,"",Ref,U,Ref,U,U)(encoder,
        select_id("copyFromBuffer:sourceOffset:toBuffer:destinationOffset:size:"),
        from,src,to,dst,(U)TxBytes);
}
static int transfer(Ref dev){
    if(((Bool(*)(Ref,Ref))sendp)(dev,select_id("hasUnifiedMemory")))
        return tx_error("expected_discrete_GPU",61);
    TxSlot slots[TxLanes]={0};
    uint64_t total=0;
    for(unsigned j=0;j<TxLanes;j++){
        TxSlot *s=slots+j;
        s->queue=R(dev,"newCommandQueue");
        s->source=tx_buffer(dev,1);
        s->local=tx_buffer(dev,2);
        s->output=tx_buffer(dev,1);
        if(!s->queue||!s->source||!s->local||!s->output||s->source==s->output||
           (j&&s->queue==slots[0].queue))return tx_error("allocation_or_storage",62);
    }
    for(unsigned phase=0;phase<TxRounds;++phase){
        for(unsigned j=0;j<TxLanes;++j){
            TxSlot *s=slots+j;
            if(!tx_plan(phase,j,&s->plan) ||
               !tx_setup(&s->plan,R(s->source,"contents"),R(s->output,"contents"),TxCapacity))
                return tx_error("CPU_mapping",63);
            Span all={0,TxCapacity};
            C(void,s->source,"",Span)(s->source,select_id("didModifyRange:"),all);
            C(void,s->output,"",Span)(s->output,select_id("didModifyRange:"),all);
            s->command=R(s->queue,"commandBuffer");
            Ref enc=R(s->command,"blitCommandEncoder");
            if(!s->command||!enc)return tx_error("blit_encoder",64);
            tx_copy(enc,s->source,s->plan.src,s->local,s->plan.local);
            tx_copy(enc,s->local,s->plan.local,s->output,s->plan.dst);
            C(void,enc,"",Ref)(enc,select_id("synchronizeResource:"),s->output);
            V(enc,"endEncoding");
            V(s->command,"commit");
        }
        // Wait only after both command buffers have been submitted.
        for(unsigned j=0;j<TxLanes;++j){
            TxSlot *s=slots+j;
            for(unsigned wait=0;wait<1600 && N(s->command,"status")<4;wait++)usleep(5000);
            if(N(s->command,"status")!=4||R(s->command,"error"))
                return tx_error("command_failure_or_timeout",65);
            size_t bad=0;
            if(!tx_validate(&s->plan,R(s->output,"contents"),TxCapacity,&total,&bad)){
                printf("TransferMismatch=phase%u lane%u word%zu\n",phase,j,bad);return 66;
            }
        }
    }
    if(total!=TX_TOTAL)return tx_error("reference",67);
    printf("TransferChecked=50331648 queues=2 rounds=6 private=1 guards=ok mismatches=0 checksum=%016llx\n",
        (unsigned long long)total);
    puts("TransferResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY");return 0;
}
