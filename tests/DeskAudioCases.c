/* In-memory boundary tests. No system API, media, stream or microphone. */
#undef NDEBUG
#define N24_AUDIO_FIXTURE
#include "../native/DeskAudio.c"
#include <assert.h>
enum { USB=0x75736220, BT=0x626c7565, Builtin=0x626c746e, HDMI=0x68646d69,
       DP=0x64707274, BLE=0x626c6561, PCI=0x70636920, Aggregate=0x67727570 };
static I current,expected,pending,link;
static int fail,requests,ticks,reads,checked;
static void reset(int output){
    current=16;pending=0;fail=requests=ticks=reads=0;link=BT;
    expected=output?kDefOut:kDefIn;
}
static Err bytes(I id,const Address *k,I q,const void *p,I *n){
    assert(!q&&!p&&!k->element);
    if(id==1){
        assert(k->selector==Devices&&k->scope==kGlobal);
        *n=fail==1?1024:fail==2?7:fail==3?0:12;
        return fail==4?-1:0;
    }
    assert(k->selector==kStreamConfig&&k->scope==(expected==kDefOut?kOutput:kInput));
    *n=24;return 0;
}
static Err readItem(I id,const Address *k,I q,const void *p,I *n,void *out){
    assert(!q&&!p&&!k->element);
    if(id==1){
        assert(k->scope==kGlobal);
        if(k->selector==Devices){
            assert(*n==12);
            I ids[]={16,17,18}; if(fail==5)ids[2]=17;if(fail==6)ids[1]=0;
            if(fail==7)ids[0]=1;
            if(fail==8){ids[0]=18;ids[2]=16;}
            memcpy(out,ids,sizeof(ids));if(fail==9)*n=8;
            return fail==10?-1:0;
        }
        assert(k->selector==expected&&*n==4);
        reads++;
        *(I*)out=(fail==11?1:(fail==12&&reads==2)||(fail==13&&reads>=3)?18:current);
        return fail==14?-1:0;
    }
    assert(id>=16&&id<=18);
    if(k->selector==DefaultOK){
        assert(k->scope==(expected==kDefOut?kOutput:kInput));
        *(I*)out=id==17&&fail==15?0:1;
        if(id==17&&fail==16)*n=1;
        return id==17&&fail==17?-1:0;
    }
    if(k->selector==kAlive){
        *(I*)out=id==17&&(fail==18||(fail==19&&requests))?0:1;return 0;
    }
    if(k->selector==kTransport){
        *(I*)out=id==17?link:id==16?Builtin:USB;return 0;
    }
    if(k->selector==kSampleRate){*(double*)out=id==16?44100:48000;return 0;}
    assert(k->selector==kStreamConfig&&*n==24);
    StreamList *list=out;list->buffers=1;
    list->items[0].count=(id==17&&fail==20)?1:(id==17&&fail==21)?0:2;return 0;
}
static int textItem(I id,I key,char *dst,size_t cap){
    assert((key==DeviceUID||key==LocalName)&&cap>=16);
    if(id==17&&fail==22&&key==DeviceUID)return 0;
    if(id==17&&fail==23&&key==DeviceUID){*dst=0;return 1;}
    if(id==17&&fail==24&&key==DeviceUID)id=16;
    if(id==17&&fail==25&&key==LocalName)id=37;
    if(id==17&&fail==26&&key==DeviceUID)id=37;
    if(id==16&&fail==27)id=29;
    if(id==17&&fail==28&&key==DeviceUID&&requests)id=37;
    if(id==17&&fail==39&&key==DeviceUID&&reads>=2)id=37;
    snprintf(dst,cap,"%s%u",key==DeviceUID?"private":"device",id);
    return 1;
}
static Err writable(I id,const Address *k,unsigned char *v){
    assert(id==1&&k->selector==expected&&k->scope==kGlobal&&!k->element);
    *v=fail==29?0:fail==30?2:1;
    return fail==31?-1:0;
}
static Err setItem(I id,const Address *k,I q,const void *p,I n,const void *v){
    assert(id==1&&k->selector==expected&&k->scope==kGlobal&&!k->element&&!q&&!p&&n==4);
    assert(*(const I*)v==17);
    requests++;pending=*(const I*)v;return fail==32?-1:0;
}
static void waitOne(void){
    ticks++;assert(requests==1);
    if(fail==33)return;
    if(fail==34){current=18;return;}
    if(fail==35&&ticks<25)return;
    current=pending;
}
static HAL h={readItem,bytes,writable,setItem,textItem,waitOne};
static void check(int ok){assert(ok);checked++;}
static void cases(int out){
    Snapshot s;reset(out);
    check(scan(&h,out,&s)&&s.n==3&&s.current==16&&s.entry[1].info.Hz==48000);
    check(change(&h,&s,1,0)==Cancelled);
    check(change(&h,&s,0,1)==Same);
    check(change(&h,&s,3,1)==Invalid);
    check(change(&h,&s,UINT_MAX,1)==Invalid&&requests==0);
    for(int f=1;f<=35;f++){
        reset(out);fail=f;
        enum Result result=change(&h,&s,1,1);
        if(f==8||f==35)check(result==Changed&&requests==1&&current==17&&ticks==(f==35?25:1));
        else if(f==19||f==28||f==33||f==34)check(result==Unconfirmed&&requests==1);
        else if(f==32)check(result==Refused&&requests==1&&ticks==0);
        else if(f>=29&&f<=31)check(result==NotWritable&&requests==0);
        else check((result==Unavailable||result==Busy)&&requests==0);
    }
    reset(out);fail=39;check(change(&h,&s,1,1)==Busy&&requests==0);
    reset(out);current=18;check(change(&h,&s,1,1)==Busy&&requests==0);
    reset(out);link=DP;check(change(&h,&s,1,1)==Busy&&requests==0);
    reset(out);current=0;check(scan(&h,out,&s)&&change(&h,&s,1,1)==Changed&&requests==1);
    reset(out);current=49;check(scan(&h,out,&s)&&change(&h,&s,1,1)==Busy&&requests==0);
    I links[]={BT,BLE,HDMI,DP,PCI,USB,Builtin,0,Aggregate,0x76697274,0x61697270,123456};
    for(I i=0;i<sizeof(links)/sizeof(*links);i++){
        reset(out);link=links[i];
        check(scan(&h,out,&s)&&s.n==(i<7?3u:2u));
        if(i<7)check(change(&h,&s,1,1)==Changed&&requests==1);
        else check(!lookup(&s,17)&&requests==0);
    }
}
int main(void){
    I idx=5;
    const char *bad[]={""," ","0","00","01","1 "," 5","9","-1","3.0","+1","100","1;","2\n","中"};
    for(I i=0;i<sizeof(bad)/sizeof(*bad);i++)check(!entryIndex(bad[i],6,&idx));
    check(entryIndex("1",5,&idx)&&idx==0);
    check(entryIndex("96",96,&idx)&&idx==95);
    check(!entryIndex("1",0,&idx)&&!entryIndex("1",97,&idx));
    check(consent("Y")&&consent("y")&&!consent("yes")&&!consent("")&&!consent("Y ")&&!consent(NULL));
    char msg[256]="音频 \033[30m \xE2\x80\xAE A\tB\nC\rD";
    label(msg);check(!strcmp(msg,"音频 ?[30m ? A?B?C?D"));
    memset(msg,'d',255);msg[255]=0;label(msg);check(strlen(msg)==55);
    msg[0]=(char)0xe6;msg[1]=0;label(msg);check(!strcmp(msg,"?"));
    cases(1);cases(0);
    printf("PASS %d Core Audio routing checks, both directions, safe labels, live re-checks and delayed readback.\n",checked);
    puts("No system calls for sound, volume, recording, networking, firmware or power.");
    return 0;
}
