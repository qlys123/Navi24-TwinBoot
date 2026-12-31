// SPDX-License-Identifier: GPL-3.0-only
// Scripted USB interrupt completions, using the actual response loop.
#include <stdint.h>
#include <assert.h>
#include <stdio.h>
#include <string.h>
#include "../BtPolicy.hpp"
enum { CMD_BUF_MAX_SIZE=260,HCI_CMD_COMPLETE_HDR_SIZE=5,
       kIOReturnSuccess=0,kIOUSBPipeStalled=-2,kIOReturnNoDevice=-3,kIOReturnNotAttached=-4 };
static uint64_t tick;
static uint64_t mach_absolute_time(){return tick;}
static void absolutetime_to_nanoseconds(uint64_t t,uint64_t *n){*n=t*1000000ull;}
struct Reply {
    int rc=0;
    unsigned length=7;
    uint8_t bytes[16]={14,5,1,0x33,0x44,0,17};
};
struct Mock {
    Reply lane[17]{};
    unsigned reads=0,limit=100,capacity=2,sends=0;
    bool m_n24Stop=false,clearOK=true;
    unsigned clears=0,clearDelay=0,responseDelay=1;
    bool n24ClearInterruptStall(){
        assert(clears++==0); tick+=clearDelay; return clearOK;
    }
    int interruptPipeRead(uint8_t *p,unsigned cap,uint32_t *count,uint32_t left) {
        assert(reads<16 && cap==260 && left==limit-tick && left);
        auto &r=lane[reads++];
        tick+=responseDelay;
        *count=r.length;
        memcpy(p,r.bytes,sizeof(r.bytes));
        return r.rc;
    }
    bool cmd(void *respPayload,uint32_t *respPayloadLen) {
        auto *m_pUSBDeviceController=this;
        int ret=0;
        uint32_t timeout=limit,respBufSize=capacity,opcode=0x4433;
        uint64_t start=tick=0;
        ++sends;
#include "../BtEvents.inc"
    }
    void check(bool success,unsigned n,bool halt) {
        unsigned char p[4]={99,99,99,99};
        uint32_t count=0;
        assert(cmd(p+1,&count)==success && reads==n && sends==1 && m_n24Stop==halt);
        assert(count==(success?2u:0u) && p[0]==99 && p[3]==99);
        assert(success ? p[1]==0 && p[2]==17 : p[1]==99 && p[2]==99);
    }
};
int main(){
    using namespace N24BT;
    for(unsigned op=0;op<65536;++op) {
        Mock m;
        m.lane[0].bytes[3]=(uint8_t)op;
        m.lane[0].bytes[4]=(uint8_t)(op>>8);
        m.check(true,op==0x4433?1:2,false);
    }
    for(unsigned p=0;p<=16;++p){
        Mock m;
        for(unsigned i=0;i<p;i++)m.lane[i].bytes[0]=255;
        m.check(p<16,p<16?p+1:p,false);
    }
    for(unsigned p=0;p<=16;++p){
        Mock m;m.limit=p;
        for(unsigned i=0;i<16;i++)m.lane[i].bytes[1]=0;
        m.check(false,p,false);
    }
    Mock stall;stall.lane[0].rc=kIOUSBPipeStalled;stall.check(true,2,false);
    Mock twice;twice.lane[0].rc=twice.lane[1].rc=kIOUSBPipeStalled;twice.check(false,2,true);
    assert(twice.clears==1 && stall.clears==1);
    Mock stuck;stuck.lane[0].rc=kIOUSBPipeStalled;stuck.clearOK=false;stuck.check(false,1,true);
    Mock late;late.lane[0].rc=kIOUSBPipeStalled;late.clearDelay=100;late.check(false,1,false);
    Mock over;over.responseDelay=101;over.check(false,1,false);
    for (unsigned a=0;a<16;++a)for(unsigned b=a+1;b<16;++b) {
        Mock at;
        for(unsigned k=0;k<b;k++)at.lane[k].bytes[0]=255;
        at.lane[a].rc=at.lane[b].rc=kIOUSBPipeStalled;
        at.check(false,b+1,true);assert(at.clears==1);
    }
    Mock fault;fault.lane[0].bytes[0]=16;fault.check(false,1,true);
    Mock gone;gone.lane[0].rc=kIOReturnNotAttached;gone.check(false,1,true);
    Mock closed;closed.lane[0].rc=kIOReturnNoDevice;closed.check(false,1,true);
    Mock shortOut;shortOut.capacity=1;shortOut.check(false,1,true);
    Mock jumbo;jumbo.lane[0].length=512;jumbo.check(true,2,false);
    for(int s=0;s<256;s++){
        Mock m;
        m.lane[0]={0,6,{15,4,(uint8_t)s,1,0x33,0x44}};
        m.check(!s,s?1:2,s!=0);
        Mock u;
        u.lane[0]={0,6,{15,4,(uint8_t)s,1,0x32,0x44}};
        u.check(true,2,false);
    }
    uint8_t reply[8]={0,0,0,0,0,0,0,0};
    for(unsigned bytes=0;bytes<65536;++bytes) {
        reply[1]=(uint8_t)bytes;reply[2]=(uint8_t)(bytes>>8);reply[4]=1;
        assert(buffers(reply,8)==(bytes>=27 && bytes<65535));
        reply[1]=64;reply[2]=0;reply[4]=(uint8_t)bytes;reply[5]=(uint8_t)(bytes>>8);
        assert(buffers(reply,8)==(bytes>0 && bytes<65535));reply[5]=0;
    }
    puts("PASS interrupt loop, 65536 opcodes, 512 status events, deadlines, 120 double-stall positions, one re-arm, failed clear, late replies, controller detach and 131072 read-only size checks");
}
