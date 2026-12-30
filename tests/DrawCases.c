#define CHECK(expr) do {if(!(expr)){fprintf(stderr,"draw case failed at line %d\n",__LINE__);return 1;}} while(0)
#include <stdio.h>
#include <stdlib.h>
#include "../native/DrawCheck.h"
static unsigned char pixels[DrawSize];
int main(int argc,char **argv){
    CHECK(argc==2);
    FILE *src=fopen(argv[1],"rb");CHECK(src);
    uint64_t total=0;size_t bad=0;
    CHECK(!draw_check(NULL,DrawSize,0,&total,&bad));
    CHECK(!draw_check(pixels,DrawSize-1,0,&total,&bad));
    CHECK(!draw_check(pixels,DrawSize+1,0,&total,&bad));
    CHECK(!draw_check(pixels,DrawSize,4,&total,&bad));
    CHECK(!draw_check(pixels,DrawSize,0,NULL,&bad));
    CHECK(!draw_check(pixels,DrawSize,0,&total,NULL));
    unsigned checks=6;
    for(unsigned frame=0;frame<4;frame++){
        CHECK(fread(pixels,1,DrawSize,src)==DrawSize);
        uint64_t before=total;
        unsigned index[]={0,1,15,16,319,320,639,640,DrawW*DrawH/2,DrawW*DrawH-1};
        for(unsigned k=0;k<sizeof(index)/sizeof(index[0]);k++)for(unsigned bit=0;bit<32;bit++){
            unsigned n=4*index[k]+bit/8;
            pixels[n]^=1u<<(bit&7);
            CHECK(!draw_check(pixels,DrawSize,frame,&total,&bad)&&bad==index[k]&&total==before);
            pixels[n]^=1u<<(bit&7);checks++;
        }
        CHECK(!draw_check(pixels,DrawSize,(frame+1)%4,&total,&bad)&&total==before);checks++;
        CHECK(draw_check(pixels,DrawSize,frame,&total,&bad));checks++;
    }
    CHECK(total==DRAW_SUM&&fgetc(src)==EOF&&!ferror(src));fclose(src);
    printf("PASS %u checks, four CPU references including 1280 one-bit changes. No Metal execution.\n",checks+1);
    return 0;
}
