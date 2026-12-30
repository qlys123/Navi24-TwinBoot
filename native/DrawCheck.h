/* Shared only with a host-side negative test. Row-major RGBA8 pixels.
   The Python reference independently generates and totals all four frames. */
#ifndef NAVI24_DRAWCHECK
#define NAVI24_DRAWCHECK
#include <stdint.h>
#include <stddef.h>
enum { DrawW=640, DrawH=360, DrawN=4, DrawPitch=4*DrawW, DrawSize=DrawPitch*DrawH };
#define DRAW_SUM UINT64_C(0xaf177b2b8e726400)
static uint32_t draw_pixel(uint32_t x,uint32_t y,uint32_t f){
    uint32_t r=(x+11*y+29*f)&255,g=(x^y^(67*f))&255;
    uint32_t b=(((x>>4)^(y>>4)^f)&1)?255:0;
    return r|(g<<8)|(b<<16)|0xff000000u;
}
static int draw_check(const uint8_t *pixels,size_t len,unsigned frame,uint64_t *total,size_t *bad){
    if(!pixels||len!=DrawSize||frame>=DrawN||!total||!bad)return 0;
    uint64_t sum=*total;
    for(unsigned y=0;y<DrawH;y++)for(unsigned x=0;x<DrawW;x++){
        unsigned i=y*DrawW+x;
        const uint8_t *p=pixels+4*i;
        uint32_t got=p[0]|(uint32_t)p[1]<<8|(uint32_t)p[2]<<16|(uint32_t)p[3]<<24;
        if(got!=draw_pixel(x,y,frame)){*bad=i;return 0;}
        sum+=(uint64_t)got*(frame*DrawW*DrawH+i+1);
    }
    *total=sum;return 1;
}
#endif
