/* SPDX-License-Identifier: GPL-2.0-or-later
 * Native macOS x86_64 interface. No shell, scripts, logs or clipboard reads.
 */
#include <stdint.h>
#include <stdlib.h>
#include <stdio.h>
#include <stdbool.h>
#include <stddef.h>
#include <string.h>
#include <unistd.h>
#include <dlfcn.h>
#include <ifaddrs.h>
#include <net/if.h>
#include <netdb.h>
#include <netinet/in.h>
#include <sys/socket.h>
#include <sys/types.h>
#include <errno.h>
#include <fcntl.h>
#include <pthread.h>
#include <stdatomic.h>
#include <poll.h>
#include "AirUI.h"

typedef void *R;
typedef unsigned int IO;
typedef int Err;
typedef signed char B;
typedef long L;
typedef unsigned long UL;
static R symbol(const char *name) {
    R address=dlsym(RTLD_DEFAULT,name);
    if(!address) exit(91);
    return address;
}
static void frame(const char *s) {
    if(!dlopen(s,RTLD_NOW|RTLD_GLOBAL)) exit(90);
}
#define FRAMEWORK(x) frame("/System/Library/Frameworks/" #x ".framework/" #x)
#define API(t,n,...) t (*n)(__VA_ARGS__)=(t (*)(__VA_ARGS__))symbol(#n)
#define CF(x) (*(R *)symbol(#x))

static void drop(R ref) {
    API(void,CFRelease,R);
    if(ref) CFRelease(ref);
}
static R string(const char *s) {
    API(R,CFStringCreateWithCString,R,const char*,unsigned);
    return CFStringCreateWithCString(NULL,s,0x08000100);
}
static R dataView(const N24Join *q) {
    API(R,CFDataCreateWithBytesNoCopy,R,const unsigned char*,L,R);
    return CFDataCreateWithBytesNoCopy(NULL,(const unsigned char *)q,sizeof(*q),CF(kCFAllocatorNull));
}
static R dictionary(R *keys,R *values,L n) {
    API(R,CFDictionaryCreate,R,const R*,const R*,L,R,R);
    return CFDictionaryCreate(NULL,keys,values,n,symbol("kCFTypeDictionaryKeyCallBacks"),
                                symbol("kCFTypeDictionaryValueCallBacks"));
}
static R prop(IO obj,const char *key) {
    API(R,IORegistryEntryCreateCFProperty,IO,R,R,unsigned);
    R s=string(key);
    R value=IORegistryEntryCreateCFProperty(obj,s,NULL,0);
    drop(s);
    return value;
}
static int integer(IO obj,const char *key,unsigned long long *out) {
    API(B,CFNumberGetValue,R,int,void *);
    API(UL,CFNumberGetTypeID,void);
    API(UL,CFGetTypeID,R);
    R v=prop(obj,key);
    long long n=0;
    int ok=v && CFGetTypeID(v)==CFNumberGetTypeID() && CFNumberGetValue(v,4,&n) && n>=0;
    drop(v);
    if(ok)*out=(unsigned long long)n;
    return ok;
}
static unsigned number(IO obj,const char *key) {
    unsigned long long n=0;
    return integer(obj,key,&n) && n<=UINT32_MAX ? (unsigned)n : 0;
}
static void ioDrop(IO obj) {
    API(Err,IOObjectRelease,IO);
    if(obj) IOObjectRelease(obj);
}
static IO controller(void) {
    API(R,IOServiceMatching,const char *);
    API(Err,IOServiceGetMatchingServices,IO,R,IO *);
    API(IO,IOIteratorNext,IO);
    API(unsigned,IOIteratorIsValid,IO);
    R query=IOServiceMatching(N24_CTL_CLASS);
    IO it=0;
    if(!query || IOServiceGetMatchingServices(0,query,&it)!=0 || !it) return 0;
    IO first=IOIteratorNext(it),other=IOIteratorNext(it);
    if(other || !IOIteratorIsValid(it)) { ioDrop(first); first=0; }
    ioDrop(other); ioDrop(it);
    return first;
}
static uint64_t registryID(IO entry) {
    API(Err,IORegistryEntryGetRegistryEntryID,IO,uint64_t *);
    uint64_t value=0;
    return entry && IORegistryEntryGetRegistryEntryID(entry,&value)==0 ? value : 0;
}
static uint64_t deviceName(IO service,char *out,L size) {
    API(Err,IORegistryEntryGetChildIterator,IO,const char *,IO *);
    API(IO,IOIteratorNext,IO);
    API(unsigned,IOObjectConformsTo,IO,const char *);
    API(unsigned,IOIteratorIsValid,IO);
    API(B,CFStringGetCString,R,char*,L,unsigned);
    API(UL,CFGetTypeID,R);
    API(UL,CFStringGetTypeID,void);
    IO it=0,child;
    out[0]=0;
    if(IORegistryEntryGetChildIterator(service,"IOService",&it)!=0 || !it) return 0;
    unsigned matches=0;
    uint64_t childID=0;
    while((child=IOIteratorNext(it))) {
        if(IOObjectConformsTo(child,"IOEthernetInterface")) {
            ++matches;
            R bsd=prop(child,"BSD Name");
            if(bsd && CFGetTypeID(bsd)==CFStringGetTypeID() &&
                CFStringGetCString(bsd,out,size,0x08000100) && air_device_name(out)) childID=registryID(child);
            drop(bsd);
        }
        ioDrop(child);
    }
    if(matches!=1 || !IOIteratorIsValid(it)) childID=0;
    ioDrop(it);
    if(!childID) out[0]=0;
    return childID;
}
static int addressBits(const char *name) {
    struct ifaddrs *list=NULL;
    if(!air_device_name(name) || getifaddrs(&list)!=0) return 0;
    int answer=0;
    for(struct ifaddrs *it=list;it;it=it->ifa_next) {
        if(!it->ifa_name || strcmp(it->ifa_name,name) || !it->ifa_addr || !(it->ifa_flags&IFF_UP)) continue;
        if(it->ifa_addr->sa_family==AF_INET) {
            struct sockaddr_in *a=(struct sockaddr_in *)it->ifa_addr;
            if(air_ipv4(ntohl(a->sin_addr.s_addr))) answer|=1;
        } else if(it->ifa_addr->sa_family==AF_INET6) {
            struct sockaddr_in6 *a=(struct sockaddr_in6 *)it->ifa_addr;
            unsigned b=a->sin6_addr.s6_addr[0];
            if((b&0xe0)==0x20 || (b&0xfe)==0xfc) answer|=2;
        }
    }
    freeifaddrs(list);
    return answer;
}
static N24Readout readAir(void) {
    N24Readout a={0};
    IO dev=controller();
    if(!dev) return a;
    a.service=1;
    a.api=number(dev,N24_ABI);
    a.session=number(dev,N24_EPOCH);
    a.state=number(dev,N24_STATUS);
    a.radio=number(dev,N24_BAND);
    a.share=number(dev,"N24SharePolicy");
    a.survey=number(dev,"N24Survey");
    if(a.api==N24_API && a.state==N24_UP)
        a.counted=integer(dev,"N24TxDirect",&a.direct) && integer(dev,"N24TxGather",&a.gather);
    a.owner=registryID(dev);
    a.child=deviceName(dev,a.interfaceName,sizeof(a.interfaceName));
    if(a.session!=number(dev,N24_EPOCH)) { a.state=N24_LOOKING; a.session=0; }
    ioDrop(dev);
    if(a.state==N24_UP) a.address=addressBits(a.interfaceName);
    return a;
}
static Err submit(N24Join *request) {
    API(Err,IORegistryEntrySetCFProperties,IO,R);
    request->session=(arc4random()&0x7fffffffU)|1U;
    if(!n24_valid(request)) return -2;
    IO dev=controller();
    if(!dev || number(dev,N24_ABI)!=N24_API) { ioDrop(dev); return -3; }
    R name=string(N24_COMMAND),data=dataView(request);
    R input=(name && data)?dictionary(&name,&data,1):NULL;
    Err rc=input?IORegistryEntrySetCFProperties(dev,input):-4;
    drop(input); drop(data); drop(name); ioDrop(dev);
    return rc;
}
/* CommonCrypto produces the standard WPA2 Personal station key for this
 * single user-selected network. The passphrase never enters the driver. */
static int makeJoin(N24Join *q,const char *network,const char *pass,int sae) {
    API(int,CCKeyDerivationPBKDF,unsigned,const char*,size_t,const unsigned char*,
        size_t,unsigned,unsigned,unsigned char*,size_t);
    if(!network || !pass) return 0;
    size_t len=strnlen(network,33),n=strnlen(pass,64);
    if(!air_allow((unsigned)len,(unsigned)n) || !n24_text((const unsigned char*)network,(unsigned)len)
        || !n24_text((const unsigned char*)pass,(unsigned)n)) return 0;
    q->api=N24_API; q->command=sae?N24_SAE:N24_PSK;
    q->nameLength=(unsigned char)len; memcpy(q->name,network,len);
    if(sae) { q->keyLength=(unsigned char)n; memcpy(q->key,pass,n); return 1; }
    q->keyLength=32;
    return CCKeyDerivationPBKDF(2,pass,n,q->name,len,1,4096,q->key,32)==0;
}
/* The only supported record is this app's one optional, non-synchronizing
 * generic-password item. No system Wi-Fi records or other accounts are read. */
enum VaultAction { READ_ITEM, SAVE_ITEM, DELETE_ITEM };
static Err vault(enum VaultAction op,N24Join *q) {
    API(Err,SecItemAdd,R,R*);
    API(Err,SecItemUpdate,R,R);
    API(Err,SecItemDelete,R);
    API(Err,SecItemCopyMatching,R,R*);
    API(L,CFDataGetLength,R);
    API(const unsigned char*,CFDataGetBytePtr,R);
    API(UL,CFGetTypeID,R);
    API(UL,CFDataGetTypeID,void);
    if(op==SAVE_ITEM && (!n24_valid(q) || q->command==N24_FORGET)) return -1;
    R service=string("org.navi24lab.N24Air.local.1"),account=string("N24Air Personal");
    R keys[]={CF(kSecClass),CF(kSecAttrService),CF(kSecAttrAccount),CF(kSecReturnData),
              CF(kSecMatchLimit)};
    R vals[]={CF(kSecClassGenericPassword),service,account,CF(kCFBooleanTrue),CF(kSecMatchLimitOne)};
    R query=service && account ? dictionary(keys,vals,op==READ_ITEM?5:3) : NULL;
    Err err=-1;
    if(query && op==READ_ITEM) {
        R d=NULL;
        err=SecItemCopyMatching(query,&d);
        if(!err) {
            if(!d || CFGetTypeID(d)!=CFDataGetTypeID() || CFDataGetLength(d)!=(L)sizeof(*q)) err=-1;
            else {
                memcpy(q,CFDataGetBytePtr(d),sizeof(*q));
                if(!n24_valid(q) || q->command==N24_FORGET) { n24_wipe(q,sizeof(*q)); err=-1; }
            }
        }
        drop(d);
    } else if(query && op==SAVE_ITEM) {
        R value=dataView(q);
        keys[3]=CF(kSecValueData); vals[3]=value;
        R add=value?dictionary(keys,vals,4):NULL;
        err=add?SecItemAdd(add,NULL):-1;
        if(err==-25299) {
            R patch=dictionary(keys+3,vals+3,1);
            err=patch?SecItemUpdate(query,patch):-1;
            drop(patch);
        }
        drop(add); drop(value);
    } else if(query && op==DELETE_ITEM) err=SecItemDelete(query);
    drop(query); drop(account); drop(service);
    return err;
}
/* One explicit, short-lived read by the active app. A separate worker keeps
 * the AppKit main loop responsive. No other network interfaces are opened. */
static Err nearby(N24Nearby *out) {
    API(Err,IOServiceOpen,IO,IO,unsigned,IO*);
    API(Err,IOServiceClose,IO);
    API(Err,IOConnectCallStructMethod,IO,unsigned,const void*,size_t,void*,size_t*);
    IO dev=controller(),client=0;
    if (!dev || number(dev,N24_ABI)!=N24_API) {ioDrop(dev);return -3;}
    IO task=*(const IO *)symbol("mach_task_self_");
    Err result=IOServiceOpen(dev,task,N24_PICK_TYPE,&client);
    ioDrop(dev);
    if (result || !client) return result?result:-4;
    for(unsigned i=0;i<53;i++) {
        if(i) usleep(250000);
        n24_wipe(out,sizeof(*out));
        size_t size=sizeof(*out);
        result=IOConnectCallStructMethod(client,i?N24_READ:N24_FIND,NULL,0,out,&size);
        if(result) break;
        if(size!=sizeof(*out) || !n24_list_valid(out)) {result=-5;break;}
        if(out->status!=N24_CHOOSE_BUSY) break;
        result=-6;
    }
    IOServiceClose(client);
    if(result) n24_wipe(out,sizeof(*out));
    return result;
}
