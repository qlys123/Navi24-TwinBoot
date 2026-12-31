/* SPDX-License-Identifier: BSD-3-Clause
 * A session tap active only while this app runs. No keyboard events are requested. No button
 * history beyond two current down bits. No scroll, motion or timing logs.
 */
#ifndef N24_MOUSE_H
#define N24_MOUSE_H
#include "Rules.h"
static MouseOptions behavior;
static R tap,tapSource;
static bool stopped;
typedef R (*EventProc)(R,unsigned,R,R);
static R (*createTap)(unsigned,unsigned,unsigned,uint64_t,EventProc,R);
static void (*enableTap)(R,bool),(*post)(R,R),(*setFlags)(R,uint64_t);
static bool (*enabled)(R),(*trusted)(void);
static R (*makeKey)(R,unsigned short,bool);
static uint64_t (*flagsOf)(R);
static int64_t (*field)(R,unsigned);
static void (*setField)(R,unsigned,int64_t);
static double (*decimal)(R,unsigned);
static void (*setDecimal)(R,unsigned,double);
static bool loadMouse(void){
    createTap=optional("CGEventTapCreate");enableTap=optional("CGEventTapEnable");
    enabled=optional("CGEventTapIsEnabled");trusted=optional("AXIsProcessTrusted");
    makeKey=optional("CGEventCreateKeyboardEvent");post=optional("CGEventTapPostEvent");
    setFlags=optional("CGEventSetFlags");flagsOf=optional("CGEventGetFlags");
    field=optional("CGEventGetIntegerValueField");setField=optional("CGEventSetIntegerValueField");
    decimal=optional("CGEventGetDoubleValueField");setDecimal=optional("CGEventSetDoubleValueField");
    return createTap&&enableTap&&enabled&&trusted&&makeKey&&post&&setFlags&&flagsOf&&field&&setField&&decimal&&setDecimal;
}
static R processMouse(R proxy,unsigned type,R event,R context){
    (void)context;
    if(type==0xfffffffeu||type==0xffffffffu){stopped=true;return event;}
    if(stopped||!event||!proxy||!behavior.active)return event;
    if(type!=WheelEvent&&type!=ButtonDown&&type!=ButtonUp&&type!=ButtonDrag)return event;
    if(field(event,41)!=0)return event; // Another application's synthetic event.
    if(type==WheelEvent){
        if(!(behavior.active&FlipScroll))return event;
        Deltas d={field(event,11),field(event,96),decimal(event,93)};
        if(reverseWheel(&d,field(event,88)||field(event,99)||field(event,123))){
            setField(event,11,d.step);setField(event,96,d.point);setDecimal(event,93,d.fixed);
        }
        return event;
    }
    int64_t button=field(event,3);
    int act=sideAction(&behavior,type,button,flagsOf(event));
    if(act==KeepEvent)return event;
    if(act==DropEvent)return NULL;
    // ANSI [ and ], paired only after both allocations succeeded.
    unsigned short key=act==GoBack?33:30;
    R down=makeKey(NULL,key,true),up=makeKey(NULL,key,false);
    if(!down||!up){drop(down);drop(up);return event;}
    setFlags(down,UINT64_C(1)<<20);setFlags(up,UINT64_C(1)<<20);
    behavior.held|=1u<<(button-3);
    post(proxy,down);post(proxy,up);drop(down);drop(up);
    return NULL;
}
static R mainLoop(void){
    API(R,CFRunLoopGetMain,void);
    return CFRunLoopGetMain();
}
static void stopMouse(void){
    API(void,CFRunLoopRemoveSource,R,R,R);
    API(void,CFMachPortInvalidate,R);
    behavior=(MouseOptions){0};
    if(tap)enableTap(tap,false);
    if(tapSource)CFRunLoopRemoveSource(mainLoop(),tapSource,CF(kCFRunLoopCommonModes));
    if(tap)CFMachPortInvalidate(tap);
    drop(tapSource);drop(tap);tap=tapSource=NULL;stopped=false;
}
enum {Started=1,Unavailable,Permission,NoOptions};
static int startMouse(unsigned options){
    if(tap||!mouseMask(options))return NoOptions;
    if(!loadMouse())return Unavailable;
    if(!trusted())return Permission;
    API(R,CFMachPortCreateRunLoopSource,R,R,L);
    API(void,CFRunLoopAddSource,R,R,R);
    tap=createTap(1,0,0,mouseMask(options),processMouse,NULL);
    if(!tap)return Unavailable;
    tapSource=CFMachPortCreateRunLoopSource(NULL,tap,0);
    if(!tapSource){stopMouse();return Unavailable;}
    CFRunLoopAddSource(mainLoop(),tapSource,CF(kCFRunLoopCommonModes));
    enableTap(tap,true);
    if(!enabled(tap)){stopMouse();return Unavailable;}
    behavior=(MouseOptions){.active=options};
    return Started;
}
#endif
