/* SPDX-License-Identifier: BSD-3-Clause
 * Input policy. No OS hooks. Every mapping is a disjoint swap on the USB
 * keyboard page, never a macro. An empty set restores normal key usage.
 */
#ifndef N24_INPUT_RULES_H
#define N24_INPUT_RULES_H
#include <stdbool.h>
#include <stdint.h>
#include <string.h>
#include <limits.h>

typedef struct {uint8_t count,src[6],dst[6];} Layout;
typedef struct {uint64_t owner;Layout original;} ActiveMap;
static inline void swapKeys(Layout *p,uint8_t first,uint8_t second){
    unsigned n=p->count;
    if(n>4||first==second)return;
    p->src[n]=p->dst[n+1]=first;
    p->dst[n]=p->src[n+1]=second;
    p->count+=2;
}
static inline Layout layoutFor(int mode,bool right,bool caps){
    Layout p={0};
    if(mode<0||mode>2)return p;
    if(mode){
        unsigned k=mode==1?0xe2:0xe0;
        swapKeys(&p,k,0xe3);
        if(right)swapKeys(&p,k+4,0xe7);
    }
    if(caps)swapKeys(&p,0x39,0x29);
    return p;
}
static inline uint64_t usageCode(uint8_t k){return (UINT64_C(7)<<32)|k;}
static inline bool allowedLayout(const Layout *p){
    if(!p||!p->count)return false;
    for(int m=0;m<=2;m++)for(int bits=0;bits<4;bits++){
        Layout check=layoutFor(m,bits&1,bits&2);
        if(!memcmp(&check,p,sizeof(check)))return true;
    }
    return false;
}
enum {EMPTY=0,OURS,FOREIGN,UNKNOWN,ABSENT};
enum {APPLIED=1,REMOVED,MISSING,REFUSED,BUSY,UNCERTAIN,REPLACED};
typedef struct {
    void *(*lookup)(uint64_t);
    void (*release)(void *);
    int (*match)(void *,const Layout *);
    bool (*blocked)(void *);
    bool (*write)(void *,const Layout *);
} KeyboardAPI;
static inline int updateMap(ActiveMap *a,const KeyboardAPI *io,uint64_t id,const Layout *p){
    bool undo=p==NULL;
    if(!id||(undo?a->owner!=id:a->owner!=0||!allowedLayout(p)))return REFUSED;
    void *s=io->lookup(id);
    if(!s)return MISSING;
    int result=REFUSED;
    Layout empty={0};
    const Layout *want=undo?&a->original:p;
    int before=io->match(s,want);
    if(undo&&before==EMPTY){memset(a,0,sizeof(*a));result=REMOVED;}
    else if(undo&&before==FOREIGN){memset(a,0,sizeof(*a));result=REPLACED;}
    else if(undo&&before!=OURS)result=UNCERTAIN;
    else if(!undo&&((before!=EMPTY&&before!=ABSENT)||io->blocked(s)))result=BUSY;
    else {
        bool sent=io->write(s,undo?&empty:p);
        int after=io->match(s,want);
        if(undo){
            if(after==EMPTY||(sent&&after==ABSENT)){memset(a,0,sizeof(*a));result=REMOVED;}
            else if(after==FOREIGN){memset(a,0,sizeof(*a));result=REPLACED;}
            else result=UNCERTAIN;
        }else if(after==OURS||(sent&&after!=FOREIGN)){
            a->owner=id;a->original=*p;
            result=after==OURS?APPLIED:UNCERTAIN;
        }else result=after==FOREIGN?BUSY:REFUSED;
    }
    io->release(s);
    return result;
}
enum {WheelEvent=22,ButtonDown=25,ButtonUp=26,ButtonDrag=27};
enum {FlipScroll=1,SideNavigation=2,ReverseButtons=4};
#define EVENT_BIT(k) (UINT64_C(1)<<(k))
static inline uint64_t mouseMask(unsigned flags){
    return (flags&FlipScroll?EVENT_BIT(WheelEvent):0)|
        (flags&SideNavigation?EVENT_BIT(ButtonDown)|EVENT_BIT(ButtonUp)|EVENT_BIT(ButtonDrag):0);
}
typedef struct {int64_t step,point;double fixed;} Deltas;
static inline bool reverseWheel(Deltas *d,bool gesture){
    if(gesture||(!d->step&&!d->point&&!d->fixed)||
       d->step< -INT32_MAX||d->step>INT32_MAX||d->point< -INT32_MAX||d->point>INT32_MAX||
       !(d->fixed>-32768.0&&d->fixed<32768.0))return false;
    d->step=-d->step;d->point=-d->point;d->fixed=-d->fixed;
    return true;
}
typedef struct {unsigned active; unsigned held;} MouseOptions;
enum {KeepEvent=0,DropEvent,GoBack,GoAhead};
static inline int sideAction(MouseOptions *o,unsigned kind,int64_t number,uint64_t mods){
    if(!(o->active&SideNavigation)||(number!=3&&number!=4))return KeepEvent;
    unsigned bit=1u<<(number-3);
    if(kind==ButtonUp){
        if(!(o->held&bit))return KeepEvent;
        o->held&=~bit;return DropEvent;
    }
    if(kind==ButtonDrag)return (o->held&bit)?DropEvent:KeepEvent;
    if(kind!=ButtonDown)return KeepEvent;
    if(o->held&bit)return DropEvent;
    // Shift, Control, Option, Command or Fn held: preserve the app's gesture.
    if(mods&UINT64_C(0x9e0000))return KeepEvent;
    return ((number==4)!=!!(o->active&ReverseButtons))?GoAhead:GoBack;
}
#endif
