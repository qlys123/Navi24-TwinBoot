/* SPDX-License-Identifier: BSD-3-Clause
 * Typed test doubles for the public HID service and CF collection boundary.
 * Does not access any keyboard, registry, desktop or host setting.
 */
#include <stdlib.h>
#include <stdio.h>
#include "../Rules.h"
#define CHECK(x) do{if(!(x)){fprintf(stderr,"keyboard assertion %d: %s\n",__LINE__,#x);exit(1);}}while(0)
typedef void *R;
typedef long L;
typedef unsigned long UL;
enum {NUM=1,STR,ARR,PAIR,BOOL,DEV,SYS};
typedef struct Obj {UL tag;int refs;long long n;const char *s;R list[48];} Obj;
static Obj client={.tag=SYS},no={.tag=BOOL},yes={.tag=BOOL,.n=1},rows={.tag=ARR};
static Obj devices[40],identity[40],strings[64];
static R data[40],modifier,global;
static int allocated,count,denied,missing,writes,last,internal,virtualKey,fail,attempt,hidden,extra;
static R str(const char *s){
    for(int i=0;i<count;i++)if(!strcmp(strings[i].s,s))return &strings[i];
    CHECK(count<64);strings[count]=(Obj){.tag=STR,.s=s};return &strings[count++];
}
static R make(UL tag){
    if(++attempt==fail)return NULL;
    Obj *obj=calloc(1,sizeof(*obj));CHECK(obj);obj->refs=1;obj->tag=tag;allocated++;return obj;
}
static R CFRetain(R v){Obj *o=v;if(o&&o->refs)o->refs++;return o;}
static void drop(R v){
    Obj *o=v;if(!o||!o->refs||--o->refs)return;
    if(o->tag==ARR||o->tag==PAIR)for(int i=0;i<o->n;i++)drop(o->list[i]);
    allocated--;free(o);
}
static UL CFGetTypeID(R v){CHECK(v);return ((Obj*)v)->tag;}
static UL arrayTag(void){return ARR;}
static UL stringTag(void){return STR;}
static UL numberTag(void){return NUM;}
static unsigned char CFEqual(R a,R b){
    Obj *x=a,*y=b;if(a==b)return 1;
    if(x->tag!=y->tag||x->n!=y->n)return 0;
    if(x->tag==STR)return !strcmp(x->s,y->s);
    if(x->tag==ARR||x->tag==PAIR)for(int i=0;i<x->n;i++)if(!CFEqual(x->list[i],y->list[i]))return 0;
    return 1;
}
static unsigned char CFNumberGetValue(R v,L t,void *out){
    CHECK(CFGetTypeID(v)==NUM&&t==4);*(int64_t*)out=((Obj*)v)->n;return 1;
}
static unsigned char CFStringGetCString(R v,char *out,L cap,unsigned enc){
    CHECK(CFGetTypeID(v)==STR&&enc==0x08000100);return snprintf(out,cap,"%s",((Obj*)v)->s)<cap;
}
static L CFArrayGetCount(R v){CHECK(CFGetTypeID(v)==ARR);return (L)((Obj*)v)->n;}
static R CFArrayGetValueAtIndex(R v,L i){CHECK(i>=0&&i<CFArrayGetCount(v));return ((Obj*)v)->list[i];}
static R CFNumberCreate(R unused,L t,const void *n){
    CHECK(!unused&&t==4);Obj *v=make(NUM);if(v)v->n=*(const int64_t*)n;return v;
}
static R CFArrayCreateMutable(R unused,L len,R arg){CHECK(!unused&&len==6&&arg);return make(ARR);}
static void CFArrayAppendValue(R v,R item){Obj *o=v;CHECK(o->tag==ARR&&o->n<6);o->list[o->n++]=CFRetain(item);}
static R CFDictionaryCreate(R u,const R *keys,const R *values,L n,R k,R v){
    CHECK(!u&&n==2&&k&&v);
    CHECK(keys[0]==str("HIDKeyboardModifierMappingSrc")&&keys[1]==str("HIDKeyboardModifierMappingDst"));
    Obj *o=make(PAIR);if(!o)return NULL;
    o->n=2;o->list[0]=CFRetain(values[0]);o->list[1]=CFRetain(values[1]);return o;
}
static R symbol(const char *name){
    if(!strcmp(name,"CFNumberGetTypeID"))return (R)numberTag;
    if(!strcmp(name,"CFStringGetTypeID"))return (R)stringTag;
    if(!strcmp(name,"CFArrayGetTypeID"))return (R)arrayTag;
    CHECK(strstr(name,"CallBacks"));return &client;
}
static R IOHIDEventSystemClientCreateSimpleClient(R x){CHECK(!x);return &client;}
static R IOHIDEventSystemClientCopyServices(R x){CHECK(x==&client);return &rows;}
static R IOHIDEventSystemClientCopyProperty(R x,R k){CHECK(x==&client&&k==str("UserKeyMapping"));return CFRetain(global);}
static int indexOf(R d){CHECK(CFGetTypeID(d)==DEV);return (int)((Obj*)d)->n;}
static int IOHIDServiceClientConformsTo(R d,unsigned page,unsigned usage){
    CHECK(page==1&&usage==6);return indexOf(d)!=6;
}
static R IOHIDServiceClientGetRegistryID(R d){return &identity[indexOf(d)];}
static R IOHIDServiceClientCopyProperty(R d,R k){
    int n=indexOf(d);
    if(k==str("UserKeyMapping"))return hidden?NULL:CFRetain(data[n]);
    if(k==str("HIDKeyboardModifierMappingPairs"))return CFRetain(modifier);
    if(k==str("Built-In"))return n==4||internal?&yes:&no;
    if(k==str("VirtualHIDDevice")||k==str("VirtualHIDevice"))return n==5||virtualKey?&yes:NULL;
    if(k==str("Transport"))return str(n==1?"Bluetooth":n==2?"BluetoothLowEnergy":n==3?"SPI":"USB");
    if(k==str("Product"))return str("one\nboard\xE2\x80\xAEsuffix");
    return NULL;
}
static unsigned char IOHIDServiceClientSetProperty(R d,R k,R v){
    CHECK(k==str("UserKeyMapping")&&CFGetTypeID(v)==ARR);writes++;last=indexOf(d);
    if(denied)return 0;
    drop(data[last]);data[last]=CFRetain(v);if(extra)hidden=1;return 1;
}
#define TRY(fn) if(!strcmp(name,#fn))return (R)fn
static R optional(const char *name){
    if(missing)return NULL;
    TRY(IOHIDEventSystemClientCreateSimpleClient);TRY(IOHIDEventSystemClientCopyServices);
    TRY(IOHIDEventSystemClientCopyProperty);TRY(IOHIDServiceClientCopyProperty);
    TRY(IOHIDServiceClientSetProperty);TRY(IOHIDServiceClientConformsTo);
    TRY(IOHIDServiceClientGetRegistryID);return NULL;
}
#define CF(x) (&no)
#define API(t,n,...) ((void)0)
#include "../Keyboard.h"
static void clear(void){
    for(int i=0;i<40;i++){drop(data[i]);data[i]=NULL;}
    drop(global);drop(modifier);modifier=global=NULL;CHECK(!allocated);
    fail=attempt=writes=denied=hidden=extra=internal=virtualKey=0;last=-1;
    memset(&session,0,sizeof(session));
    for(int i=0;i<40;i++){
        identity[i]=(Obj){.tag=NUM,.n=UINT64_C(0x100000000)+i};
        devices[i]=(Obj){.tag=DEV,.n=i};rows.list[i]=&devices[i];
    }
    rows.n=7;
}
static unsigned keyAfter(Layout *p,unsigned k){
    for(unsigned i=0;i<p->count;i++)if(p->src[i]==k)return p->dst[i];return k;
}
int main(void){
    clear();missing=1;CHECK(!initKeyboard());missing=0;CHECK(initKeyboard());enumerate(0);
    CHECK(boardCount==3&&boards[0].transport==1&&boards[1].transport==2&&boards[2].transport==3);
    CHECK(!strcmp(boards[0].product,"one board")&&!strstr(boards[1].product,"suffix"));
    rows.n=40;enumerate(0);CHECK(boardCount==MAX_BOARDS);
    Layout full=layoutFor(1,true,true);uint64_t id=UINT64_C(0x100000001);
    for(unsigned i=0;i<256;i++)for(unsigned j=0;j<256;j++){
        Layout fuzz=full;fuzz.src[0]=i;fuzz.dst[0]=j;
        CHECK(allowedLayout(&fuzz)==(i==0xe2&&j==0xe3));
    }
    unsigned runs=0;
    for(int mode=0;mode<=2;mode++)for(int opt=0;opt<4;opt++)for(unsigned target=0;target<3;target++){
        clear();Layout p=layoutFor(mode,opt&1,opt&2);
        for(int k=0;k<256;k++){
            unsigned code=keyAfter(&p,(unsigned)k);CHECK(keyAfter(&p,code)==(unsigned)k);
            if(!(opt&1)&&k>=0xe4)CHECK(code==(unsigned)k);
            if(k==0x39)CHECK(code==((opt&2)?0x29:0x39));
        }
        if(!p.count){CHECK(updateMap(&session,&hid,id,&p)==REFUSED&&!writes);continue;}
        CHECK(allowedLayout(&p));uint64_t who=boards[target].identity;
        rows.list[0]=&devices[2];rows.list[2]=&devices[0];
        CHECK(updateMap(&session,&hid,who,&p)==APPLIED&&writes==1&&last==(int)target);
        CHECK(session.owner==who&&data[target]);
        for(int i=0;i<p.count;i++){
            Obj *pair=CFArrayGetValueAtIndex(data[target],i);
            CHECK(pair->tag==PAIR&&pair->n==2);
            CHECK((uint64_t)((Obj*)pair->list[0])->n==(UINT64_C(0x700000000)|p.src[i]));
            CHECK((uint64_t)((Obj*)pair->list[1])->n==(UINT64_C(0x700000000)|p.dst[i]));
        }
        CHECK(updateMap(&session,&hid,who,&full)==REFUSED&&updateMap(&session,&hid,who+10,NULL)==REFUSED);
        CHECK(updateMap(&session,&hid,who,NULL)==REMOVED&&!session.owner&&writes==2&&CFArrayGetCount(data[target])==0);
        runs++;
    }
    for(int i=1;i<=19;i++){
        clear();fail=i;CHECK(updateMap(&session,&hid,id,&full)==REFUSED&&!writes&&!allocated);
        clear();fail=i+19;CHECK(updateMap(&session,&hid,id,&full)==UNCERTAIN&&session.owner==id&&writes==1);
        fail=0;CHECK(updateMap(&session,&hid,id,NULL)==REMOVED);
    }
    clear();identity[2].n=identity[1].n;CHECK(updateMap(&session,&hid,id,&full)==MISSING&&!writes);
    clear();identity[1].n++;identity[2].n+=2;CHECK(updateMap(&session,&hid,id,&full)==MISSING&&!writes);
    clear();internal=1;CHECK(updateMap(&session,&hid,id,&full)==MISSING&&!writes);
    clear();virtualKey=1;CHECK(updateMap(&session,&hid,id,&full)==MISSING&&!writes);
    clear();denied=1;CHECK(updateMap(&session,&hid,id,&full)==REFUSED&&!session.owner);
    clear();modifier=encodeLayout(&full);CHECK(updateMap(&session,&hid,id,&full)==BUSY&&!writes);
    clear();global=encodeLayout(&full);CHECK(updateMap(&session,&hid,id,&full)==BUSY&&!writes);
    clear();data[1]=encodeLayout(&full);CHECK(updateMap(&session,&hid,id,&full)==BUSY&&!writes);
    clear();data[1]=&yes;CHECK(updateMap(&session,&hid,id,&full)==BUSY&&!writes);
    clear();extra=1;CHECK(updateMap(&session,&hid,id,&full)==UNCERTAIN&&writes==1);
    CHECK(updateMap(&session,&hid,id,NULL)==UNCERTAIN&&writes==1);
    hidden=extra=0;denied=1;CHECK(updateMap(&session,&hid,id,NULL)==UNCERTAIN&&writes==2&&session.owner==id);
    denied=0;rows.n=1;CHECK(updateMap(&session,&hid,id,NULL)==MISSING&&writes==2);
    rows.n=7;drop(data[1]);data[1]=&yes;
    CHECK(updateMap(&session,&hid,id,NULL)==REPLACED&&writes==2&&!session.owner);
    clear();CHECK(!allocated);
    printf("PASS keyboard service selection, %u round trips, 65536 candidate map probes, 38 allocation failures, USB / BT / BLE, stale IDs, external changes, undo and privacy.\n",runs);
    return 0;
}
