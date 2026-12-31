/* SPDX-License-Identifier: BSD-3-Clause */
#include <stdio.h>
#include <assert.h>
#include <string.h>
#include "../native/PresentCheck.h"
static unsigned char image[ShowSize];
static void assemble(unsigned f) {
    for(unsigned y=0;y<ShowH;y++)
        for(unsigned x=0;x<ShowW;x++){
            uint32_t word=showPixel(x,y,f);
            for(unsigned j=0;j<4;j++)image[(y*ShowW+x)*4+j]=(uint8_t)(word>>(j*8));
        }
}
static void reject(ShowProof *p,unsigned f,unsigned screen,uint64_t id,
                   double when,double start,double stop,size_t n){
    ShowProof original=*p;
    assert(!showRead(p,f,screen,id,when,start,stop,image,n));
    assert(!memcmp(&original,p,sizeof(original)));
}
int main(void) {
    ShowProof p={0};p.screen=42;
    for(unsigned f=0;f<8;f++){
        assert(!showComplete(&p));
        assemble(f);
        double t=20+f;
        uint64_t id=UINT64_C(0x500000001)+f;
        reject(&p,f,41,id,t,t-0.5,t+0.5,ShowSize);
        reject(&p,f+1,42,id,t,t-0.5,t+0.5,ShowSize);
        if(f)reject(&p,f,42,id-1,t,t-0.5,t+0.5,ShowSize);
        if(f)reject(&p,f,42,id,p.displayed,t-1.5,t+0.5,ShowSize);
        reject(&p,f,42,id,t,t-0.5,t+0.5,ShowSize-1);
        reject(&p,f,42,id,t,t-0.5,t+0.5,ShowSize+1);
        reject(&p,f,42,id,0,t-1,t+1,ShowSize);
        reject(&p,f,42,id,NAN,t-1,t+1,ShowSize);
        reject(&p,f,42,id,t,NAN,t+1,ShowSize);
        reject(&p,f,42,id,t,t-1,INFINITY,ShowSize);
        reject(&p,f,42,id,t-1,t-0.5,t+0.5,ShowSize);
        reject(&p,f,42,id,t+1,t-0.5,t+0.5,ShowSize);
        reject(&p,f,42,id,t,t-4,t+3,ShowSize);
        assert(!showRead(&p,f,42,id,t,t-1,t+1,NULL,ShowSize));
        unsigned points[]={0,ShowSize-4,4*(138*ShowW+88+48*f),4*(249*ShowW+447)};
        for(unsigned j=0;j<4;j++)for(unsigned k=0;k<4;k++){
            image[points[j]+k]^=1;
            reject(&p,f,42,id,t,t-1,t+1,ShowSize);
            image[points[j]+k]^=1;
        }
        if(f){
            assemble(f-1);reject(&p,f,42,id,t,t-1,t+1,ShowSize);
            assemble(f);
        }
        assert(showRead(&p,f,42,id,t,t-0.5,t+0.5,image,ShowSize));
        reject(&p,f,42,id,t,t-0.5,t+0.5,ShowSize);
    }
    assert(showComplete(&p));
    reject(&p,8,42,p.id+1,40,39,41,ShowSize);
    printf("PASS CPU BGRA model %016llx, 128 corruptions, stale frames, invalid screen, invalid times, 64-bit IDs and duplicate/missing presentation. No display or GPU.\n",(unsigned long long)p.sum);
    p.sum++;assert(!showComplete(&p));
    return 0;
}
