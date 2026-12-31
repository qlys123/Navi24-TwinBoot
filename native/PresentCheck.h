/* SPDX-License-Identifier: BSD-3-Clause
 * Compare only our own BGRA drawable. The screen is never captured.
 */
#ifndef N24_PRESENT_CHECK
#define N24_PRESENT_CHECK
#include <stdint.h>
#include <stddef.h>
#include <math.h>
enum { ShowW=512,ShowH=288,ShowFrames=8,ShowPitch=4*ShowW,ShowSize=ShowPitch*ShowH };
#define SHOW_CHECKSUM UINT64_C(0x6f4c1fde8a4d3968)
typedef struct {
    uint64_t id,sum;
    double displayed;
    unsigned screen,accepted;
} ShowProof;
static uint32_t showPixel(int x,int y,int f){
    unsigned r=12+(y>>5),g=23+(y>>4),b=42+(x>>5);
    if(x>=64 && x<448) {
        int k=(x-64)/48;
        int u=x-(88+48*k),v=y-138;
        u=(u<0?-u:u)-12;v=(v<0?-v:v)-17-k*9;
        if(u<0)u=0;
        if(v<0)v=0;
        if(u*u+v*v<=49) {
            if(k<=f){r=52+6*k;g=219-6*k;b=168+11*k;}
            else {r=39;g=58;b=83;}
        } else if(y>=248 && y<251) {
            if(k<=f){r=94;g=222;b=202;}
            else {r=41;g=58;b=82;}
        }
    }
    return UINT32_C(0xff000000)|(r<<16)|(g<<8)|b;
}
static int showRead(ShowProof *p,unsigned frame,unsigned screen,uint64_t id,double time,
                    double before,double after,const uint8_t *bytes,size_t size) {
    if(!p || !p->screen || screen!=p->screen || !bytes || size!=ShowSize ||
       frame!=p->accepted || frame>=ShowFrames ||
       !isfinite(time) || !isfinite(before) || !isfinite(after) ||
       before<=0 || time<before || time>after || after-before>6.0 ||
       time<=p->displayed || (frame && id<=p->id)) return 0;
    uint64_t sum=p->sum;
    for(int y=0;y<ShowH;y++)for(int x=0;x<ShowW;x++){
        unsigned i=y*ShowW+x;
        const uint8_t *q=bytes+i*4;
        uint32_t word=q[0]|(uint32_t)q[1]<<8|(uint32_t)q[2]<<16|(uint32_t)q[3]<<24;
        if(word!=showPixel(x,y,(int)frame)) return 0;
        sum+=(uint64_t)word*(1+i+frame*ShowW*ShowH);
    }
    p->sum=sum;p->id=id;p->displayed=time;p->accepted++;
    return 1;
}
static int showComplete(const ShowProof *p){
    return p && p->screen && p->accepted==ShowFrames && p->sum==SHOW_CHECKSUM;
}
#endif
