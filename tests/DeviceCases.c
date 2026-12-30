/* Compile with a native 64-bit C11 compiler. No system audio APIs or playback. */
#undef NDEBUG
#include <assert.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef uint32_t I;
typedef int32_t Err;
#define N24_DEVICE_FIXTURE 1
#include "../native/DeviceTest.h"
static int fault=0;
static Err read_len(I target,const Address *key,I q,const void* v,I *size){
    assert(!q&&!v&&key->selector==kStreamConfig&&key->scope==(target==7?kOutput:kInput));
    *size=fault==6?70000:fault==7?4:40;
    return fault==5?-1:0;
}
static Err read_item(I target,const Address *key,I q,const void* v,I *size,void *ptr){
    assert(!q&&!v&&key->element==0);
    if(target==1){
        assert(key->scope==kGlobal&&*size==4);
        *(I*)ptr=fault==1?0:key->selector==kDefOut?7:8;
        if(fault==2)*size=2;
        return fault==3?-1:0;
    }
    if(key->selector==kAlive){*(I*)ptr=fault==4?0:fault==16?17:1;return 0;}
    if(key->selector==kTransport){*(I*)ptr=target==7?0x68646d69u:0x75736220u;return fault==15?-1:0;}
    if(key->selector==kSampleRate){*(double*)ptr=fault==14?NAN:target==7?48000.:44100.;return 0;}
    assert(key->selector==kStreamConfig&&*size==40);
    StreamList *list=ptr;
    list->buffers=fault==8?4:fault==9?0:target==7?2:1;
    list->items[0].count=fault==10?999:1;list->items[1].count=1;
    if(fault==11)*size=48;
    if(fault==12)*size=6;
    return fault==13?-1:0;
}
int main(int argc,char** argv){
    AudioLink out=audio_link(read_item,read_len,1),in=audio_link(read_item,read_len,0);
    assert(out.state==1&&in.state==1&&out.channels==2&&in.channels==1&&out.Hz==48000&&in.Hz==44100);
    assert(!strcmp(transport(out.link),"hdmi")&&!strcmp(transport(in.link),"usb"));
    audio_summary("Output",out);audio_summary("Input",in);
    for(fault=1;fault<=16;fault++){
        out=audio_link(read_item,read_len,1);
        if(fault==14)assert(out.Hz==0&&out.state==1);
        else if(fault==15)assert(out.link==0&&!strcmp(transport(out.link),"other")&&out.state==1);
        else if(fault==1||fault==4||fault==9)assert(out.state==0);
        else assert(out.state==-1);
    }
    assert(argc==2);
    FILE *f=fopen(argv[1],"wbx");assert(f!=NULL);
    int rc=stereo_probe(f);assert(!fclose(f)&&rc==0);
    puts("PASS two simulated endpoints and 16 missing/invalid property responses. No hardware access.");
    return 0;
}
