/* Bookkeeping only. All decoder calls are replaced with controlled outcomes. */
#undef NDEBUG
#include <stdio.h>
#include <assert.h>
#include "../native/VideoLoop.h"
static int pass[2],calls[2],codec;
static int mock(int hevc,int hard,int verbose){
    assert(codec==hevc && (hard==0||hard==1) && verbose==(calls[hard]==0));
    return ++calls[hard]<=pass[hard];
}
static void check(int loop,int hw,int sw,int rc){
    pass[0]=sw;pass[1]=hw;calls[0]=calls[1]=0;
    assert(report_sessions(mock,codec,loop)==rc);
    for(int i=0;i<2;i++){
        int goal=loop?60:1;
        assert(calls[i]==(pass[i]<goal?pass[i]+1:goal));
    }
}
int main(void){
    for(codec=0;codec<=1;codec++){
        for(int i=0;i<=3;i++){
            calls[0]=calls[1]=0;pass[0]=i;pass[1]=60;
            assert(software_sessions(mock,codec)==(i==3?0:32));
            assert(calls[0]==(i==3?3:i+1) && calls[1]==0);
        }
        check(1,60,60,0);check(1,0,60,31);check(1,1,59,32);
        check(1,59,60,31);check(1,60,2,0);check(1,0,0,32);
        check(0,1,1,0);check(0,0,1,31);check(0,0,0,32);
    }
    puts("PASS 8 software-only and 18 simulated dual decode-loop cases, including fail on 60th, unsupported, single and partial sessions");
    return 0;
}
