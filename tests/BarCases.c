/* A local buffer test. No codec or GPU is called. */
#undef NDEBUG
#include <assert.h>
#include <string.h>
#include <stdio.h>
#include "../native/BarCheck.h"
int main(void){
    static unsigned char y[720*1320],uv[360*1344];
    int n=0;
    for(int pad=0;pad<2;pad++){
        size_t ys=pad?1320:1280,cs=pad?1344:1280;
        memset(y,0,sizeof(y));memset(uv,0,sizeof(uv));
        for(int i=0;i<7;i++){
            y[140*ys+columns[i]]=(unsigned char)bars[i][0];
            uv[70*cs+(columns[i]&~1)]=(unsigned char)bars[i][1];
            uv[70*cs+(columns[i]&~1)+1]=(unsigned char)bars[i][2];
        }
        #define VALID() check_bars(y,ys,1280,720,uv,cs,640,360)
        assert(VALID());n++;
        for(int i=0;i<7;i++)for(int c=0;c<3;c++){
            unsigned char *addr=c?uv+70*cs+(columns[i]&~1)+c-1:y+140*ys+columns[i];
            for(int k=-5;k<=5;k++){
                *addr=(unsigned char)(bars[i][c]+k);
                assert(VALID()==(abs(k)<=4));n++;
            }
            *addr=(unsigned char)bars[i][c];
        }
        assert(!check_bars(NULL,ys,1280,720,uv,cs,640,360));n++;
        assert(!check_bars(y,ys,1280,720,NULL,cs,640,360));n++;
        assert(!check_bars(y,ys,1280,720,y,cs,640,360));n++;
        assert(!check_bars(y,1279,1280,720,uv,cs,640,360));n++;
        assert(!check_bars(y,65537,1280,720,uv,cs,640,360));n++;
        assert(!check_bars(y,ys,1280,720,uv,1279,640,360));n++;
        assert(!check_bars(y,ys,1280,720,uv,65537,640,360));n++;
        assert(!check_bars(y,ys,1281,720,uv,cs,640,360));n++;
        assert(!check_bars(y,ys,1280,721,uv,cs,640,360));n++;
        assert(!check_bars(y,ys,1280,720,uv,cs,641,360));n++;
        assert(!check_bars(y,ys,1280,720,uv,cs,640,361));n++;
        for(size_t k=0;k+1<sizeof(uv);k+=2){
            unsigned char swap=uv[k];uv[k]=uv[k+1];uv[k+1]=swap;
        }
        assert(!VALID());n++;
    }
    printf("PASS %d Y/Cb/Cr cases with planar padding, mismatched planes, channel swap and tolerance limits.\n",n);
    return 0;
}
