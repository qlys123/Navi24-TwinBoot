/* Repeated session creation with the same known I-frame. Stop each path at
   its first failure. This is deliberately not an FPS or playback test. */
typedef int (*CheckFrame)(int,int,int);
enum { n24Rounds=60 };
static int repeat_sessions(CheckFrame step,int hevc,int hard,int loop){
    int goal=loop?n24Rounds:1;
    for(int n=0;n<goal;n++)if(!step(hevc,hard,n==0))return n;
    return goal;
}
/* Three new sessions, all explicitly requesting software. No hardware
   probe and no retry with automatic selection in this path. */
static int software_sessions(CheckFrame step,int hevc){
    int n=0;
    while(n<3 && step(hevc,0,n==0))n++;
    printf("SoftwareOnly=%s completed=%d target=3\n",hevc?"HEVC":"H264",n);
    return n==3?0:32;
}
static int report_sessions(CheckFrame step,int hevc,int loop){
    int goal=loop?n24Rounds:1;
    int hard=repeat_sessions(step,hevc,1,loop);
    int soft=repeat_sessions(step,hevc,0,loop);
    if(loop)printf("VideoRounds=%s HW=%d SW=%d target=%d\n",hevc?"HEVC":"H264",hard,soft,goal);
    printf("VideoSummary=%s%s\n",hard==goal?"HW_CONFIRMED":"HW_UNCONFIRMED",soft==goal?" SW_CONFIRMED":" SW_UNCONFIRMED");
    return hard==goal?0:soft==goal?31:32;
}
