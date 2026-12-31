/* SPDX-License-Identifier: BSD-3-Clause
 * Public HID client interfaces described by Apple TN2450. No keystroke
 * subscription, device capture, privileged helper or launch agent.
 */
#ifndef N24_KEYBOARD_H
#define N24_KEYBOARD_H
#include "Rules.h"
#define MAX_BOARDS 32
typedef struct {uint64_t identity; unsigned transport;char product[161];} External;
static External boards[MAX_BOARDS];
static unsigned boardCount;
static ActiveMap session;
static R systemClient;
static R (*copyServices)(R),(*systemProperty)(R,R),(*readProperty)(R,R),(*registryID)(R);
static unsigned char (*writeProperty)(R,R,R);
static int (*conforms)(R,unsigned,unsigned);
static bool initKeyboard(void){
    R (*create)(R)=optional("IOHIDEventSystemClientCreateSimpleClient");
    copyServices=optional("IOHIDEventSystemClientCopyServices");
    systemProperty=optional("IOHIDEventSystemClientCopyProperty");
    readProperty=optional("IOHIDServiceClientCopyProperty");
    writeProperty=optional("IOHIDServiceClientSetProperty");
    registryID=optional("IOHIDServiceClientGetRegistryID");
    conforms=optional("IOHIDServiceClientConformsTo");
    if(!create||!copyServices||!systemProperty||!readProperty||!writeProperty||!registryID||!conforms)return false;
    systemClient=create(NULL);
    return !!systemClient;
}
static bool classOf(R item,const char *name){
    if(!item)return false;
    API(UL,CFGetTypeID,R);
    UL (*kind)(void)=symbol(name);
    return CFGetTypeID(item)==kind();
}
static bool equal(R a,R b){
    API(unsigned char,CFEqual,R,R);
    return a&&b&&CFEqual(a,b);
}
static bool readNumber(R item,uint64_t *value){
    API(unsigned char,CFNumberGetValue,R,L,void *);
    int64_t n=0;
    if(!classOf(item,"CFNumberGetTypeID")||!CFNumberGetValue(item,4,&n)||n<0)return false;
    *value=(uint64_t)n;return true;
}
static bool external(R s,External *e,bool name){
    if(!s||!conforms(s,1,6))return false;
    uint64_t id=0;
    if(!readNumber(registryID(s),&id)||!id)return false;
    R t=readProperty(s,str("Transport"));
    unsigned transport=equal(t,str("USB"))?1:equal(t,str("Bluetooth"))?2:
        (equal(t,str("BluetoothLowEnergy"))||equal(t,str("Bluetooth Low Energy"))||equal(t,str("BluetoothLE")))?3:0;
    drop(t);if(!transport)return false;
    const char *flags[]={"Built-In","VirtualHIDDevice","VirtualHIDevice"};
    for(unsigned i=0;i<sizeof(flags)/sizeof(*flags);i++){
        R v=readProperty(s,str(flags[i]));
        if(v){
            uint64_t n=1;
            bool off=equal(v,CF(kCFBooleanFalse))||(readNumber(v,&n)&&n==0);
            drop(v);if(!off)return false;
        }
    }
    *e=(External){.identity=id,.transport=transport};
    if(name){
        API(unsigned char,CFStringGetCString,R,char *,L,unsigned);
        R product=readProperty(s,str("Product"));
        if(!classOf(product,"CFStringGetTypeID")||
           !CFStringGetCString(product,e->product,(L)sizeof(e->product),0x08000100))e->product[0]=0;
        drop(product);
        unsigned char *p=(unsigned char *)e->product;
        for(unsigned i=0;p[i];i++){
            if(p[i]<32||p[i]==127)p[i]=' ';
            if(p[i]==0xe2&&p[i+1]&&((p[i+1]==0x80&&p[i+2]>=0xa8&&p[i+2]<=0xae)||
                (p[i+1]==0x81&&p[i+2]>=0xa6&&p[i+2]<=0xa9))){p[i]=0;break;}
        }
    }
    return true;
}
static L arraySize(R a){
    API(L,CFArrayGetCount,R);
    return classOf(a,"CFArrayGetTypeID")?CFArrayGetCount(a):-1;
}
// Refresh is explicit. On every apply/undo, look up the same registry object
// again. Never replace it with another keyboard by model, name or list index.
static R enumerate(uint64_t id){
    API(R,CFArrayGetValueAtIndex,R,L);
    API(R,CFRetain,R);
    if(!id){boardCount=0;memset(boards,0,sizeof(boards));}
    if(!systemClient)return NULL;
    R all=copyServices(systemClient),result=NULL;
    L n=arraySize(all);
    if(n>0&&n<=4096)for(L i=0;i<n;i++){
        R s=CFArrayGetValueAtIndex(all,i);External tmp;
        if(!external(s,&tmp,!id))continue;
        if(!id){
            if(boardCount<MAX_BOARDS)boards[boardCount++]=tmp;
        }else if(tmp.identity==id){
            if(result){drop(result);result=NULL;break;}
            result=CFRetain(s);
        }
    }
    drop(all);return result;
}
static R encodeLayout(const Layout *p){
    if(!p||p->count>6)return NULL;
    API(R,CFNumberCreate,R,L,const void *);
    API(R,CFArrayCreateMutable,R,L,R);
    API(void,CFArrayAppendValue,R,R);
    API(R,CFDictionaryCreate,R,const R *,const R *,L,R,R);
    R a=CFArrayCreateMutable(NULL,6,symbol("kCFTypeArrayCallBacks"));if(!a)return NULL;
    R names[]={str("HIDKeyboardModifierMappingSrc"),str("HIDKeyboardModifierMappingDst")};
    if(!names[0]||!names[1]){drop(a);return NULL;}
    for(unsigned i=0;i<p->count;i++){
        int64_t x=(int64_t)usageCode(p->src[i]),y=(int64_t)usageCode(p->dst[i]);
        R values[]={CFNumberCreate(NULL,4,&x),CFNumberCreate(NULL,4,&y)};
        R pair=values[0]&&values[1]?CFDictionaryCreate(NULL,names,values,2,
             symbol("kCFTypeDictionaryKeyCallBacks"),symbol("kCFTypeDictionaryValueCallBacks")):NULL;
        drop(values[0]);drop(values[1]);
        if(!pair){drop(a);return NULL;}
        CFArrayAppendValue(a,pair);drop(pair);
    }
    return a;
}
static int matches(R s,const Layout *want){
    R v=readProperty(s,str("UserKeyMapping"));
    if(!v)return ABSENT;
    L size=arraySize(v);int state=size==0?EMPTY:FOREIGN;
    if(size==want->count){
        R reference=encodeLayout(want);
        if(!reference)state=UNKNOWN;
        else if(equal(v,reference))state=OURS;
        drop(reference);
    }
    drop(v);return state;
}
static bool blocked(R s){
    R global=systemProperty(systemClient,str("UserKeyMapping"));
    R system=readProperty(s,str("HIDKeyboardModifierMappingPairs"));
    bool used=(global&&arraySize(global)!=0)||(system&&arraySize(system)!=0);
    drop(global);drop(system);return used;
}
static bool commit(R s,const Layout *p){
    R array=encodeLayout(p);if(!array)return false;
    bool ok=writeProperty(s,str("UserKeyMapping"),array)!=0;drop(array);return ok;
}
static const KeyboardAPI hid={enumerate,drop,matches,blocked,commit};
#endif
