// SPDX-License-Identifier: BSD-3-Clause
// Optional on-demand request to our own service. The driver reports only
// a rounded package average and a duration. No raw register interface.
#include "../processor/N24Package.h"
static int power_probe(void) {
    FRAME(IOKit);
    FUNC(Ref,IOServiceMatching,const char *);
    FUNC(IO,IOServiceGetMatchingService,IO,Ref);
    FUNC(Err,IOObjectRelease,IO);
    FUNC(Err,IORegistryEntrySetCFProperties,IO,Ref);
    FUNC(Ref,IORegistryEntryCreateCFProperty,IO,Ref,Ref,I);
    FUNC(Ref,CFDataCreate,Ref,const unsigned char *,long);
    FUNC(long,CFDataGetLength,Ref);
    FUNC(const unsigned char*,CFDataGetBytePtr,Ref);
    FUNC(U,CFGetTypeID,Ref);
    FUNC(U,CFDataGetTypeID,void);
    FUNC(Ref,CFDictionaryCreate,Ref,const Ref*,const Ref*,long,Ref,Ref);
    Ref match=IOServiceMatching(N24_ZEN_CLASS);
    IO dev=match?IOServiceGetMatchingService(0,match):0;
    if(!dev)return 2;
    N24PowerRequest req={N24_ZEN_VERSION,N24_BEGIN,(arc4random()&0x7fffffffU)|1U};
    Ref key=str(N24_ZEN_KEY);int rc=3;
    if(key)for(;req.kind<=N24_END;++req.kind){
        Ref data=CFDataCreate(0,(const unsigned char*)&req,sizeof(req));
        Ref request=data?CFDictionaryCreate(NULL,&key,&data,1,
            sym("kCFTypeDictionaryKeyCallBacks"),sym("kCFTypeDictionaryValueCallBacks")):NULL;
        Err err=request?IORegistryEntrySetCFProperties(dev,request):-1;
        drop(request);drop(data);
        if(err)break;
        if(req.kind==N24_BEGIN){if(sleep(4))break;}
        else rc=4;
    }
    drop(key);
    if(rc==4) {
        Ref name=str(N24_ZEN_RESULT);
        Ref payload=name?IORegistryEntryCreateCFProperty(dev,name,NULL,0):NULL;
        if(payload && CFGetTypeID(payload)==CFDataGetTypeID() &&
           CFDataGetLength(payload)==(long)sizeof(N24PowerResult)){
            N24PowerResult out={0};
            memcpy(&out,CFDataGetBytePtr(payload),sizeof(out));
            if(n24PowerResponse(&out,req.ticket)){
                printf("N24Zen %u %u\n",out.milliwatts,out.elapsedMs);
                rc=0;
            }
        }
        drop(payload);drop(name);
    }
    IOObjectRelease(dev);
    return rc;
}
