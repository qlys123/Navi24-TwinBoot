/* Read-only public Core Audio and Core Graphics queries. No microphone
   stream, volume change, persistent device ID, name or EDID is requested. */
#include <math.h>
#include <stddef.h>
#define N24TAG(a,b,c,d) (((I)(a)<<24)|((I)(b)<<16)|((I)(c)<<8)|(I)(d))
enum {
    kGlobal=N24TAG('g','l','o','b'),kInput=N24TAG('i','n','p','t'),kOutput=N24TAG('o','u','t','p'),
    kDefIn=N24TAG('d','I','n',' '),kDefOut=N24TAG('d','O','u','t'),
    kSampleRate=N24TAG('n','s','r','t'),kTransport=N24TAG('t','r','a','n'),
    kStreamConfig=N24TAG('s','l','a','y'),kAlive=N24TAG('l','i','v','n')
};
typedef struct { I selector,scope,element; } Address;
typedef struct { I count,bytes; void *samples; } BufferEntry;
typedef struct { I buffers; BufferEntry items[]; } StreamList;
typedef Err (*Fetch)(I,const Address*,I,const void*,I*,void*);
typedef Err (*LengthOf)(I,const Address*,I,const void*,I*);
typedef struct { I channels,Hz,link;int state; } AudioLink;
_Static_assert(sizeof(Address)==12 && sizeof(BufferEntry)==16 && offsetof(StreamList,items)==8,"Core Audio x86_64 layout");
static int scalar(Fetch get,I device,I selector,void *value,I len){
    Address addr={selector,kGlobal,0};I size=len;
    return !get(device,&addr,0,NULL,&size,value)&&size==len;
}
static AudioLink audio_endpoint(Fetch get,LengthOf len,int output,I target){
    AudioLink a={0,0,0,-1};
    I live=0;
    if(!target){a.state=0;return a;}
    if(!scalar(get,target,kAlive,&live,4)||live>1)return a;
    if(!live){a.state=0;return a;}
    if(!scalar(get,target,kTransport,&a.link,4))a.link=0;
    double rate=0;
    if(scalar(get,target,kSampleRate,&rate,8)&&isfinite(rate)&&rate>=8000&&rate<=768000)a.Hz=(I)(rate+0.5);
    Address addr={kStreamConfig,output?kOutput:kInput,0};
    I capacity=0;
    if(len(target,&addr,0,NULL,&capacity)||capacity<8||capacity>65536)return a;
    StreamList *list=calloc(1,capacity);if(!list)return a;
    I used=capacity;
    if(!get(target,&addr,0,NULL,&used,list)&&used<=capacity&&used>=8&&list->buffers<=(used-8u)/sizeof(BufferEntry)){
        I channels=0;
        for(I i=0;i<list->buffers;i++){
            I c=list->items[i].count;
            if(c>512||channels>1024-c){free(list);return a;}
            channels+=c;
        }
        a.channels=channels;a.state=channels?1:0;
    }
    free(list);return a;
}
static const char *transport(I t){
    switch(t){
        case N24TAG('b','l','t','n'):return "builtin";
        case N24TAG('h','d','m','i'):return "hdmi";
        case N24TAG('d','p','r','t'):return "displayport";
        case N24TAG('b','l','u','e'):return "bluetooth";
        case N24TAG('b','l','e','a'):return "ble";
        case N24TAG('u','s','b',' '):return "usb";
        case N24TAG('p','c','i',' '):return "pci";
        case N24TAG('v','i','r','t'):return "virtual";
        case N24TAG('a','i','r','p'):return "airplay";
        case N24TAG('g','r','u','p'):return "aggregate";
        default:return "other";
    }
}
#ifndef N24_ROUTE
static AudioLink audio_link(Fetch get,LengthOf len,int output){
    I target=0;
    if(!scalar(get,1,output?kDefOut:kDefIn,&target,4)){
        AudioLink unavailable={0,0,0,-1};
        return unavailable;
    }
    return audio_endpoint(get,len,output,target);
}
static void audio_summary(const char *name,AudioLink a){
    printf("%s=%s\n",name,a.state<0?"unknown":a.state?"active":"none");
    if(a.state==1){
        printf("%sTransport=%s\n%sChannels=%u\n",name,transport(a.link),name,a.channels);
        if(a.Hz)printf("%sHz=%u\n",name,a.Hz);
    }
}
/* 48 kHz little-endian stereo PCM. The same quiet 500 Hz test signal plays
   first on L and then R. No sound is played by this program. */
static int word_le(FILE *fp,I v,int n){
    for(int i=0;i<n;i++)if(fputc((int)((v>>(i*8))&255u),fp)==EOF)return 0;
    return 1;
}
static int stereo_probe(FILE *fp){
    const I rate=48000,span=rate*2,bytes=span*4;
    if(fwrite("RIFF",1,4,fp)!=4||!word_le(fp,36+bytes,4)||fwrite("WAVEfmt ",1,8,fp)!=8||
       !word_le(fp,16,4)||!word_le(fp,1,2)||!word_le(fp,2,2)||!word_le(fp,rate,4)||!word_le(fp,rate*4,4)||
       !word_le(fp,4,2)||!word_le(fp,16,2)||fwrite("data",1,4,fp)!=4||!word_le(fp,bytes,4))return 1;
    for(I i=0;i<span;i++){
        I p=i%rate;int v=0;
        if(p>=9600&&p<38400){
            I pos=p-9600;double envelope=pos<1200?pos/1200.0:pos>=27600?(28799-pos)/1200.0:1.0;
            v=(int)(700.0*envelope*sin(6.283185307179586*(double)(pos%96)/96.0));
        }
        if(!word_le(fp,i<rate?(I)v:0,2)||!word_le(fp,i>=rate?(I)v:0,2))return 1;
    }
    return fflush(fp)!=0;
}
#ifndef N24_DEVICE_FIXTURE
static int devices(void){
    FRAME(CoreGraphics);
    FUNC(Err,CGGetActiveDisplayList,I,I*,I*);
    FUNC(U,CGDisplayPixelsWide,I);FUNC(U,CGDisplayPixelsHigh,I);
    FUNC(Ref,CGDisplayCopyDisplayMode,I);FUNC(double,CGDisplayModeGetRefreshRate,Ref);
    FUNC(I,CGMainDisplayID,void);
    I ids[32]={0},n=0;
    if(!CGGetActiveDisplayList(32,ids,&n)&&n<=32){
        printf("ActiveScreens=%u\n",n);
        if(n){
            I d=CGMainDisplayID();U w=CGDisplayPixelsWide(d),h=CGDisplayPixelsHigh(d);
            if(w&&h&&w<=65536&&h<=65536)printf("MainScreen=%llux%llu\n",(unsigned long long)w,(unsigned long long)h);
            Ref mode=CGDisplayCopyDisplayMode(d);
            if(mode){double rate=CGDisplayModeGetRefreshRate(mode);
              if(isfinite(rate)&&rate>0&&rate<=2000)printf("Refresh100=%u\n",(I)(rate*100.0+0.5));
              drop(mode);
            }
        }
    }
    FRAME(CoreAudio);
    Fetch reader=(Fetch)sym("AudioObjectGetPropertyData");
    LengthOf bytes=(LengthOf)sym("AudioObjectGetPropertyDataSize");
    audio_summary("Output",audio_link(reader,bytes,1));
    audio_summary("Input",audio_link(reader,bytes,0));
    return 0;
}
#endif
#endif /* !N24_ROUTE */
#undef N24TAG
