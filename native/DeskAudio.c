/* Interactive Core Audio routing on Intel Sequoia. Device UIDs are compared
   only in RAM. One confirmed set operation at a time. No microphone or output
   stream, no volume change, no alert-output, pairing or persistence API. */
#include <stdio.h>
#include <stdlib.h>
#include <stdint.h>
#include <string.h>
#include <limits.h>
#include <stdbool.h>
typedef uint32_t I;
typedef int32_t Err;
#define N24_ROUTE 1
#include "DeviceTest.h"
enum { MaxDevices=96, TextSize=512,
       Devices=0x64657623, DeviceUID=0x75696420, LocalName=0x6c6e616d, DefaultOK=0x64666c74 };
typedef Err (*CanSet)(I,const Address*,unsigned char*);
typedef Err (*Write)(I,const Address*,I,const void*,I,const void*);
typedef int (*ReadString)(I,I,char*,size_t);
typedef struct {
    Fetch get; LengthOf size; CanSet can; Write put; ReadString text;
    void (*delay)(void);
} HAL;
typedef struct { I id; AudioLink info; char uid[TextSize],name[TextSize]; } Entry;
typedef struct { int output; I current,n; Entry entry[MaxDevices]; } Snapshot;
enum Result { Changed, Same, Cancelled, Invalid, Unavailable, Busy, NotWritable, Refused, Unconfirmed };
/* Keep only non-control ASCII and plain CJK text in terminal labels. Ignore
   shell metacharacters as data. Direction overrides, invalid UTF-8, C1 controls
   and escape sequences must never affect the confirmation line. */
static void label(char *s){
    unsigned char *p=(unsigned char*)s,*w=p;int points=0;
    while(*p&&points<55){
        unsigned char a=*p++;
        if(a>=0x20&&a<=0x7e){*w++=a;points++;continue;}
        if(a>=0xe3&&a<=0xe9&&p[0]>=0x80&&p[0]<=0xbf&&p[1]>=0x80&&p[1]<=0xbf){
            *w++=a;*w++=*p++;*w++=*p++;points++;continue;
        }
        if(w==(unsigned char*)s||w[-1]!='?'){*w++='?';points++;}
    }
    *w=0;
}
static int allowed(I link){
    const char *s=transport(link);
    return strcmp(s,"builtin")==0||strcmp(s,"hdmi")==0||strcmp(s,"displayport")==0||
        strcmp(s,"bluetooth")==0||strcmp(s,"ble")==0||strcmp(s,"usb")==0||strcmp(s,"pci")==0;
}
static int eligible(const HAL *h,int output,I id,Entry *d){
    *d=(Entry){0};d->id=id;
    Address selector={DefaultOK,output?kOutput:kInput,0};
    I good=0,bytes=4;
    if(id<=1||h->get(id,&selector,0,NULL,&bytes,&good)||bytes!=4||good!=1)return 0;
    d->info=audio_endpoint(h->get,h->size,output,id);
    if(d->info.state!=1||!allowed(d->info.link)||d->info.channels==0)return 0;
    if(!h->text(id,DeviceUID,d->uid,sizeof(d->uid))||!d->uid[0])return 0;
    if(!h->text(id,LocalName,d->name,sizeof(d->name)))d->name[0]=0;
    label(d->name);
    return 1;
}
static int readCurrent(const HAL *h,int output,I *device){
    return scalar(h->get,1,output?kDefOut:kDefIn,device,4)&&*device!=1;
}
static int scan(const HAL *h,int output,Snapshot *out){
    memset(out,0,sizeof(*out));out->output=output;
    I ids[MaxDevices],bytes=0,after=0;
    Address devices={Devices,kGlobal,0};
    if(!readCurrent(h,output,&out->current)||h->size(1,&devices,0,NULL,&bytes)||
       !bytes||bytes%4||bytes>sizeof(ids))return 0;
    I got=bytes;
    if(h->get(1,&devices,0,NULL,&got,ids)||got!=bytes)return 0;
    for(I i=0;i<bytes/4;i++){
        if(ids[i]<=1)return 0;
        for(I p=0;p<i;p++)if(ids[p]==ids[i])return 0;
        Entry *d=out->entry+out->n;
        if(!eligible(h,output,ids[i],d))continue;
        for(I p=0;p<out->n;p++)if(!strcmp(out->entry[p].uid,d->uid))return 0;
        out->n++;
    }
    return readCurrent(h,output,&after)&&after==out->current;
}
static const Entry *lookup(const Snapshot *s,I id){
    for(I i=0;i<s->n;i++)if(s->entry[i].id==id)return &s->entry[i];
    return NULL;
}
static int matches(const Entry *a,const Entry *b){
    return a&&b&&a->id==b->id&&a->info.channels==b->info.channels&&a->info.link==b->info.link&&
        !strcmp(a->uid,b->uid)&&!strcmp(a->name,b->name);
}
/* The default getter may report zero if the current headset has disconnected.
   Do not switch away from a virtual or otherwise unrecognized live route. */
static enum Result change(const HAL *h,const Snapshot *s,I choice,int yes){
    if(!yes)return Cancelled;
    if(choice>=s->n||s->n>MaxDevices||(s->output!=0&&s->output!=1))return Invalid;
    const Entry *target=s->entry+choice;
    if(target->id==s->current)return Same;
    if(s->current&&!lookup(s,s->current))return Busy;
    Snapshot fresh;
    if(!scan(h,s->output,&fresh))return Unavailable;
    if(s->current!=fresh.current||!matches(target,lookup(&fresh,target->id))||
       (s->current&&!matches(lookup(s,s->current),lookup(&fresh,s->current))))return Busy;
    Address prop={s->output?kDefOut:kDefIn,kGlobal,0};
    unsigned char can=0;
    if(h->can(1,&prop,&can)||can!=1)return NotWritable;
    Entry verified;I active=0;
    if(!eligible(h,s->output,target->id,&verified)||!matches(target,&verified)||
       !readCurrent(h,s->output,&active)||active!=s->current)return Busy;
    if(h->put(1,&prop,0,NULL,4,&target->id))return Refused;
    for(int i=0;i<25;i++){
        h->delay();
        if(!readCurrent(h,s->output,&active))continue;
        if(active==target->id){
            if(!eligible(h,s->output,active,&verified)||!matches(target,&verified))return Unconfirmed;
            return Changed;
        }
        if(active&&active!=s->current)return Unconfirmed;
    }
    return Unconfirmed;
}
static int entryIndex(const char *line,I count,I *idx){
    if(!line||!line[0]||line[0]=='0'||count>MaxDevices)return 0;
    I v=0;
    for(I i=0;line[i];i++){
        if(i>1||line[i]<'0'||line[i]>'9')return 0;
        v=v*10+(I)(line[i]-'0');
    }
    if(v==0||v>count)return 0;
    *idx=v-1;return 1;
}
static int consent(const char *s){return s&&(!strcmp(s,"Y")||!strcmp(s,"y"));}

#ifndef N24_AUDIO_FIXTURE
#include <unistd.h>
#include <dlfcn.h>
typedef void *Ref;
typedef struct {long start,length;} Range;
typedef unsigned long TypeID;
static TypeID (*typeOf)(Ref),(*stringID)(void);
static long (*lengthOfString)(Ref);
static long (*encode)(Ref,Range,I,unsigned char,unsigned char,unsigned char*,long,long*);
static void (*releaseRef)(Ref);
static Fetch fetch;
static int getString(I id,I type,char *dest,size_t size){
    Ref value=NULL;
    if(!scalar(fetch,id,type,&value,sizeof(value))||!value)return 0;
    int ok=0;
    if(typeOf(value)==stringID()){
        long count=lengthOfString(value),used=0;
        if(count>0&&count<(long)size&&
           encode(value,(Range){0,count},0x08000100u,0,0,(unsigned char*)dest,(long)size-1,&used)==count&&
           used>0&&used<(long)size&&!memchr(dest,0,(size_t)used)){
            dest[used]=0;ok=1;
        }
    }
    releaseRef(value);
    return ok;
}
static void settle(void){usleep(60000);}
static int bindAudio(HAL *h){
    void *ca=dlopen("/System/Library/Frameworks/CoreAudio.framework/CoreAudio",RTLD_NOW|RTLD_LOCAL);
    void *cf=dlopen("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation",RTLD_NOW|RTLD_LOCAL);
    if(!ca||!cf)return 0;
    h->get=fetch=(Fetch)dlsym(ca,"AudioObjectGetPropertyData");
    h->size=(LengthOf)dlsym(ca,"AudioObjectGetPropertyDataSize");
    h->can=(CanSet)dlsym(ca,"AudioObjectIsPropertySettable");
    h->put=(Write)dlsym(ca,"AudioObjectSetPropertyData");
    typeOf=(TypeID(*)(Ref))dlsym(cf,"CFGetTypeID");
    stringID=(TypeID(*)(void))dlsym(cf,"CFStringGetTypeID");
    lengthOfString=(long(*)(Ref))dlsym(cf,"CFStringGetLength");
    encode=(long(*)(Ref,Range,I,unsigned char,unsigned char,unsigned char*,long,long*))dlsym(cf,"CFStringGetBytes");
    releaseRef=(void(*)(Ref))dlsym(cf,"CFRelease");
    h->text=getString;h->delay=settle;
    return fetch&&h->size&&h->can&&h->put&&typeOf&&stringID&&lengthOfString&&encode&&releaseRef;
}
static int line(char *s,size_t size){
    if(!fgets(s,(int)size,stdin))return 0;
    size_t n=strlen(s);
    if(!n||s[n-1]!='\n'){
        int c;while((c=getchar())!=EOF&&c!='\n'){}
        return 0;
    }
    s[n-1]=0;return 1;
}
static void display(const Entry *d){
    printf("%-12s  %u 声道",transport(d->info.link),d->info.channels);
    if(d->info.Hz)printf("  %u Hz",d->info.Hz);
    if(*d->name)printf("    %s",d->name);
    putchar('\n');
}
static int overview(void){
    void *ca=dlopen("/System/Library/Frameworks/CoreAudio.framework/CoreAudio",RTLD_NOW|RTLD_LOCAL);
    void *cg=dlopen("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics",RTLD_NOW|RTLD_LOCAL);
    if(cg){
        Err (*active)(I,I*,I*)=(Err(*)(I,I*,I*))dlsym(cg,"CGGetActiveDisplayList");
        I ids[32]={0},n=0;
        if(active&&!active(32,ids,&n)&&n<=32)printf("Screens=%u\n",n);
    }
    if(!ca)return 3;
    Fetch read=(Fetch)dlsym(ca,"AudioObjectGetPropertyData");
    LengthOf len=(LengthOf)dlsym(ca,"AudioObjectGetPropertyDataSize");
    if(!read||!len)return 3;
    for(int output=0;output<=1;output++){
        I id=0;const char *kind="unknown";
        if(scalar(read,1,output?kDefOut:kDefIn,&id,4)){
            AudioLink a=audio_endpoint(read,len,output,id);
            if(a.state==0)kind="none";
            if(a.state==1)kind=transport(a.link);
        }
        printf("%s=%s\n",output?"out":"in",kind);
    }
    return 0;
}
int main(int argc,char **argv){
    if(argc==2&&!strcmp(argv[1],"status")&&getuid()&&geteuid())return overview();
    if(argc!=2||(strcmp(argv[1],"output")&&strcmp(argv[1],"input"))||!isatty(0)||!isatty(1)||!getuid()||!geteuid()){
        fputs("请用普通用户从设备助手的终端窗口操作。\n",stderr);return 2;
    }
    HAL h={0};
    if(!bindAudio(&h)){puts("无法使用 Core Audio，请打开系统设置中的声音。");return 3;}
    int output=!strcmp(argv[1],"output");
    char answer[16];const char *side=output?"输出":"输入";
    Snapshot state;
    puts("先暂停播放或通话，调低音量并摘下耳机。名称仅在本机窗口中显示。");
    if(!output)puts("只选择默认麦克风，不会录音。正在通话的应用可能需要重新选择输入。");
    puts("这里列出能作为默认设备的实体接口。虚拟设备或隔空播放请在系统设置中切换。");
    for(;;){
        if(!scan(&h,output,&state)){puts("无法确认完整设备信息。请等耳机连接稳定，再打开此项。");return 4;}
        printf("\n  声音%s    * 为当前默认设备\n",side);
        for(I i=0;i<state.n;i++){
            const Entry *d=state.entry+i;
            printf("%c %2u    ",d->id==state.current?'*':' ',i+1);
            display(d);
        }
        if(!state.n){puts("没有可选的实体设备。请检查连接、驱动及声音设置。");return 0;}
        if(state.current&&!lookup(&state,state.current)){
            puts("当前默认设备不在可靠列表。请在系统设置的声音中手动选择。");return 0;
        }
        printf("\n  输入设备序号，R 刷新，回车返回    ");fflush(stdout);
        if(!line(answer,sizeof(answer))||!answer[0])return 0;
        if(!strcmp(answer,"R")||!strcmp(answer,"r"))continue;
        I pos;
        if(!entryIndex(answer,state.n,&pos)){puts("请输入列表中的序号。");continue;}
        if(state.entry[pos].id==state.current){puts("它已经是当前默认设备。");continue;}
        printf("  将系统默认%s改为    ",side);display(state.entry+pos);
        printf("  选项会保留。输入 Y 确认，其他键取消    ");fflush(stdout);
        if(!line(answer,sizeof(answer)))return 0;
        enum Result result=change(&h,&state,pos,consent(answer));
        switch(result){
            case Cancelled:puts("已取消。");break;
            case Changed:puts("系统已回读确认。要切回时请选择原来的设备。");break;
            case NotWritable:case Refused:puts("系统拒绝更改，请在系统设置的声音中手动选择。");return 5;
            case Unconfirmed:puts("已发送更改，但无法核实最终设备。请打开声音设置核对，避免立即播放。");return 6;
            default:puts("设备或默认值有变化，没有发起更改。请核对最新列表。");break;
        }
    }
}
#endif

