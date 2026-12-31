/* SPDX-License-Identifier: BSD-3-Clause
 * Invoke the production callback and its run-loop lifetime with typed stubs.
 * No Windows/macOS input APIs or event delivery.
 */
#include <stdio.h>
#include <stdlib.h>
#include "../Rules.h"
#define CHECK(x) do{if(!(x)){fprintf(stderr,"mouse assertion %d: %s\n",__LINE__,#x);exit(1);}}while(0)
typedef void *R;
typedef long L;
typedef struct { int64_t f[128];double fixed;uint64_t mods; } TestEvent;
typedef struct {unsigned key;bool down;uint64_t mods;} Stroke;
static int refs,added,stage,posts,active,released,addedOnce;
static char port,source,loop,modes;
static uint64_t mask;
static Stroke pressKey,releaseKey;
static R (*callback)(R,unsigned,R,R);
static bool AXIsProcessTrusted(void){return stage!=2;}
static R CGEventTapCreate(unsigned location,unsigned index,unsigned options,uint64_t wanted,R(*fn)(R,unsigned,R,R),R user){
    CHECK(location==1&&index==0&&!options&&!user&&!refs&&!added);
    CHECK(!(wanted&~(EVENT_BIT(22)|EVENT_BIT(25)|EVENT_BIT(26)|EVENT_BIT(27))));
    if(stage==3)return NULL;
    mask=wanted;callback=fn;refs++;released=0;return &port;
}
static R CFMachPortCreateRunLoopSource(R unused,R p,L order){
    CHECK(!unused&&p==&port&&!order);
    if(stage==4)return NULL;
    refs++;return &source;
}
static R CFRunLoopGetMain(void){return &loop;}
static void CFRunLoopAddSource(R r,R s,R m){
    CHECK(r==&loop&&s==&source&&m==&modes&&!added&&refs==2);added=1;addedOnce++;
}
static void CFRunLoopRemoveSource(R r,R s,R m){
    CHECK(r==&loop&&s==&source&&m==&modes&&added&&!active);added=0;
}
static void CFMachPortInvalidate(R p){CHECK(p==&port&&!released&&!added&&!active);released=1;}
static void CGEventTapEnable(R p,bool on){CHECK(p==&port&&(!on||added));active=on&&stage!=5;}
static bool CGEventTapIsEnabled(R p){CHECK(p==&port);return active;}
static R CGEventCreateKeyboardEvent(R src,unsigned short key,bool down){
    CHECK(!src&&(key==33||key==30));
    if(stage==(down?6:7))return NULL;
    Stroke *s=down?&pressKey:&releaseKey;
    *s=(Stroke){key,down,0};refs++;return s;
}
static void CGEventSetFlags(R obj,uint64_t flags){((Stroke*)obj)->mods=flags;}
static void CGEventTapPostEvent(R proxy,R obj){
    Stroke *s=obj;CHECK(proxy==&port&&s->mods==0x100000&&s->down==!(posts%2)&&refs==4);
    if(!s->down)CHECK(s->key==pressKey.key);
    posts++;
}
static uint64_t CGEventGetFlags(R event){return ((TestEvent*)event)->mods;}
static int64_t CGEventGetIntegerValueField(R obj,unsigned field){CHECK(field<128);return ((TestEvent*)obj)->f[field];}
static void CGEventSetIntegerValueField(R obj,unsigned field,int64_t x){
    CHECK(field==11||field==96);((TestEvent*)obj)->f[field]=x;
}
static double CGEventGetDoubleValueField(R obj,unsigned field){CHECK(field==93);return ((TestEvent*)obj)->fixed;}
static void CGEventSetDoubleValueField(R obj,unsigned field,double x){CHECK(field==93);((TestEvent*)obj)->fixed=x;}
static void drop(R obj){if(obj){CHECK(refs>0);refs--;}}
#define TRY(fn) if(!strcmp(name,#fn))return (R)fn
static R optional(const char *name){
    if(stage==1)return NULL;
    TRY(CGEventTapCreate);TRY(CGEventTapEnable);TRY(CGEventTapIsEnabled);TRY(AXIsProcessTrusted);
    TRY(CGEventCreateKeyboardEvent);TRY(CGEventTapPostEvent);TRY(CGEventSetFlags);TRY(CGEventGetFlags);
    TRY(CGEventGetIntegerValueField);TRY(CGEventSetIntegerValueField);TRY(CGEventGetDoubleValueField);
    TRY(CGEventSetDoubleValueField);return NULL;
}
#define API(t,n,...) ((void)0)
#define CF(x) (&modes)
#include "../Mouse.h"
static R send(unsigned type,TestEvent *e){return callback(&port,type,e,NULL);}
int main(void){
    TestEvent e={0};
    for(stage=1;stage<=5;stage++){
        CHECK(startMouse(3)==(stage==2?Permission:Unavailable));
        CHECK(!refs&&!added&&!active&&!tap&&!tapSource);
    }
    stage=0;
    for(int n=0;n<1024;n++){
        int f=n&7;
        if(!(f&3)){CHECK(startMouse(f)==NoOptions);continue;}
        CHECK(startMouse(f)==Started&&mask==mouseMask(f)&&startMouse(f)==NoOptions);
        CHECK(send(10,&e)==&e&&send(11,&e)==&e&&!posts);
        CHECK(send(0xfffffffeu+(n%2),NULL)==NULL&&stopped);
        CHECK(send(25,&e)==&e);stopMouse();stopMouse();
        CHECK(!refs&&!added&&!active&&!tap&&!tapSource&&!stopped);
    }
    CHECK(startMouse(FlipScroll)==Started&&mask==EVENT_BIT(22));
    for(int n=-32768;n<32768;n++){
        e=(TestEvent){.fixed=n/8.0};e.f[11]=n;e.f[96]=n*16;e.f[12]=17;
        CHECK(send(22,&e)==&e&&e.f[11]==-n&&e.f[96]==-n*16&&e.fixed==-n/8.0&&e.f[12]==17);
        CHECK(send(22,&e)==&e&&e.f[11]==n&&e.f[96]==n*16&&e.fixed==n/8.0);
    }
    for(int i=0;i<8;i++){
        unsigned veto[]={88,99,123,41,11,96};
        e=(TestEvent){.fixed=i==6?-32768.0:i==7?32768.0:1.5};e.f[11]=1;e.f[96]=-5;
        if(i<6)e.f[veto[i]]=i<4?1:INT32_MIN;
        TestEvent saved=e;CHECK(send(22,&e)==&e&&!memcmp(&e,&saved,sizeof(e)));
    }
    stopMouse();
    for(int rev=0;rev<2;rev++){
        CHECK(startMouse(SideNavigation|(rev?ReverseButtons:0))==Started&&!(mask&EVENT_BIT(22)));
        for(int b=-1;b<=255;b++)for(unsigned m=0;m<256;m++){
            e=(TestEvent){.mods=(uint64_t)m<<16};e.f[3]=b;
            int orig=posts;bool map=(b==3||b==4)&&!(m&0x9e);
            CHECK(send(ButtonUp,&e)==&e);
            if(!map){
                CHECK(send(ButtonDown,&e)==&e&&send(ButtonDrag,&e)==&e&&send(ButtonUp,&e)==&e&&posts==orig);
            }else{
                CHECK(!send(ButtonDown,&e)&&!send(ButtonDown,&e)&&!send(ButtonDrag,&e)&&!send(ButtonUp,&e));
                CHECK(posts==orig+2&&pressKey.key==(((b==4)!=rev)?30:33)&&refs==2&&!behavior.held);
            }
        }
        e=(TestEvent){0};e.f[3]=3;e.f[41]=921;
        CHECK(send(25,&e)==&e);e.f[41]=0;
        for(stage=6;stage<=7;stage++)CHECK(send(25,&e)==&e&&refs==2&&!behavior.held&&send(26,&e)==&e);
        stage=0;stopMouse();CHECK(!refs&&!active&&!added);
    }
    printf("PASS mouse callback, 65536 reversible scroll values, 131584 button/modifier cases, %d run loop starts, %d paired shortcuts. No device I/O.\n",addedOnce,posts/2);
    return 0;
}
