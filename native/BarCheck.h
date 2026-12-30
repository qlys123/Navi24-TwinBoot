/* Check seven bars in the bundled 1280 x 720 video-range NV12 sample.
   Both planes may have row padding. A valid Y plane alone cannot prove color. */
#include <stddef.h>
#include <stdlib.h>
static const int columns[7]={80,266,450,633,815,1000,1190};
static const int bars[7][3]={
    {180,128,128},{162,44,142},{131,156,44},{112,72,58},
    {84,184,198},{65,100,212},{35,212,114}
};
static int check_bars(const unsigned char *y,size_t ys,size_t yw,size_t yh,
                      const unsigned char *uv,size_t cs,size_t cw,size_t ch){
    if(!y||!uv||y==uv||yw!=1280||yh!=720||cw!=640||ch!=360||
       ys<1280||cs<1280||ys>65536||cs>65536)return 0;
    for(int i=0;i<7;i++){
        int x=columns[i];
        size_t c=70*cs+(size_t)(x&~1);
        if(abs((int)y[140*ys+(size_t)x]-bars[i][0])>4 ||
           abs((int)uv[c]-bars[i][1])>4 ||
           abs((int)uv[c+1]-bars[i][2])>4)return 0;
    }
    return 1;
}
