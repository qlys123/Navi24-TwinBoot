/* Native x86_64 macOS diagnostics. Only public user-space APIs are resolved.
   No SDK fragments, no kernel hooks or private device identifiers in the report.
   Modes run separately so a failed graphics stack does not hide other results. */
#include <stdio.h>
#include <stdlib.h>
#include <stdint.h>
#include <stdbool.h>
#include <string.h>
#include <dlfcn.h>
#include <unistd.h>
#include <signal.h>
#include <sys/types.h>
#include <sys/sysctl.h>
typedef void *Ref;
typedef uint32_t IO;
typedef uint64_t U;
typedef uint32_t I;
typedef int32_t Err;
typedef signed char Bool;
static void framework(const char *path) {
    if(!dlopen(path,RTLD_NOW|RTLD_GLOBAL)) { printf("FrameworkUnavailable=%s\n",path);exit(90); }
}
static Ref sym(const char *s) {
    Ref p=dlsym(RTLD_DEFAULT,s);
    if(!p){printf("APIUnavailable=%s\n",s);exit(91);}return p;
}
#define FUNC(ret,name,...) ret (*name)(__VA_ARGS__)=(ret (*)(__VA_ARGS__))sym(#name)
#define FRAME(name) framework("/System/Library/Frameworks/" #name ".framework/" #name)
#define VAL(n) (*(Ref*)sym(#n))
static void drop(Ref obj) { if(obj){FUNC(void,CFRelease,Ref);CFRelease(obj);} }
static Ref str(const char *s) {FUNC(Ref,CFStringCreateWithCString,Ref,const char *,I);return CFStringCreateWithCString(0,s,0x08000100);}
static Ref select_id(const char *s) { FUNC(Ref,sel_registerName,const char *);return sel_registerName(s); }
static Ref sendp;
#define R(o,n) ((Ref(*)(Ref,Ref))sendp)((o),select_id(n))
#define N(o,n) ((U(*)(Ref,Ref))sendp)((o),select_id(n))
#define V(o,n) ((void(*)(Ref,Ref))sendp)((o),select_id(n))
#define C(T,o,n,...) ((T(*)(Ref,Ref,__VA_ARGS__))sendp)
static I prop(IO svc,const char *key) {
    FUNC(Ref,IORegistryEntryCreateCFProperty,IO,Ref,Ref,I);
    FUNC(U,CFGetTypeID,Ref);FUNC(U,CFDataGetTypeID,void);FUNC(U,CFNumberGetTypeID,void);
    FUNC(Bool,CFNumberGetValue,Ref,int,void*);
    FUNC(long,CFDataGetLength,Ref);FUNC(const unsigned char*,CFDataGetBytePtr,Ref);
    Ref k=str(key),value=IORegistryEntryCreateCFProperty(svc,k,0,0);drop(k);
    if(!value)return 0;
    I v=0;
    if(CFGetTypeID(value)==CFDataGetTypeID()){
        long len=CFDataGetLength(value);
        if(len>0)memcpy(&v,CFDataGetBytePtr(value),len>4?4:(size_t)len);
    }else if(CFGetTypeID(value)==CFNumberGetTypeID()){CFNumberGetValue(value,3,&v);}
    drop(value);return v;
}
static int pci(U rid) {
    FUNC(Ref,IORegistryEntryIDMatching,U);
    FUNC(IO,IOServiceGetMatchingService,I,Ref);
    FUNC(int,IORegistryEntryGetParentEntry,IO,const char*,IO*);
    FUNC(int,IOObjectRelease,IO);
    FUNC(I,IOObjectConformsTo,IO,const char *);
    Ref m=IORegistryEntryIDMatching(rid);
    IO p=m?IOServiceGetMatchingService(0,m):0;
    for(int i=0;p&&i<12;i++){
        if(IOObjectConformsTo(p,"IOPCIDevice")){
            I v=prop(p,"vendor-id"),d=prop(p,"device-id");
            printf(" PCI=%04x:%04x SUBSYS=%04x%04x REV=%02x\n",v,d,prop(p,"subsystem-id"),prop(p,"subsystem-vendor-id"),prop(p,"revision-id"));
            IOObjectRelease(p);
            return v==0x1002&&d==0x743f;
        }
        IO parent=0;int result=IORegistryEntryGetParentEntry(p,"IOService",&parent);
        IOObjectRelease(p);p=result?0:parent;
    }
    if(p)IOObjectRelease(p);
    puts(" PCI=unresolved");return 0;
}
typedef struct{U w,h,d;} Dim;
typedef struct{U location,length;} Span;
static I reference(I i,I seed){
    I x=(i*1664525u+seed)^((i^seed)*2246822519u);
    return (x^(x>>16))*3266489917u;
}
static int compute(Ref dev) {
    const char *code="#include <metal_stdlib>\nusing namespace metal;\n"
      "kernel void proof(device uint *dst [[buffer(0)]],constant uint& seed [[buffer(1)]],uint i [[thread_position_in_grid]]){"
      "uint x=(i*1664525u+seed)^((i^seed)*2246822519u);dst[i]=(x^(x>>16))*3266489917u;}\n";
    Ref error=0,s=str(code);
    Ref lib=C(Ref,dev,"",Ref,Ref,Ref*)(dev,select_id("newLibraryWithSource:options:error:"),s,0,&error);
    drop(s);if(!lib){puts("MetalError=runtime_shader_compile");return 20;}
    s=str("proof");
    Ref fn=C(Ref,lib,"",Ref)(lib,select_id("newFunctionWithName:"),s);
    drop(s);if(!fn){puts("MetalError=missing_function");return 21;}
    Ref pipeline=C(Ref,dev,"",Ref,Ref*)(dev,select_id("newComputePipelineStateWithFunction:error:"),fn,&error);
    if(!pipeline||N(pipeline,"maxTotalThreadsPerThreadgroup")<64){puts("MetalError=pipeline");return 22;}
    const I count=1048576;
    Ref queue=R(dev,"newCommandQueue");
    // The discrete AMD memory path needs an explicit GPU-to-CPU synchronization.
    // MTLResourceStorageModeManaged = MTLStorageModeManaged << 4.
    int managed=!((Bool(*)(Ref,Ref))sendp)(dev,select_id("hasUnifiedMemory"));
    Ref buffer=C(Ref,dev,"",U,U)(dev,select_id("newBufferWithLength:options:"),(U)count*4,(U)(managed?16:0));
    printf("BufferStorageMode=%s\n",managed?"managed":"shared");
    if(!queue||!buffer||!R(buffer,"contents")){puts("MetalError=allocation");return 23;}
    I *mapped=R(buffer,"contents");U sum=0;
    for(I round=0;round<8;round++){
        I seed=0x19b32a0du^(round*2654435761u);
        memset(mapped,0x5a,count*4);
        if(managed)C(void,buffer,"",Span)(buffer,select_id("didModifyRange:"),(Span){0,(U)count*4});
        Ref cmd=R(queue,"commandBuffer");Ref enc=R(cmd,"computeCommandEncoder");
        if(!cmd||!enc){puts("MetalError=command_encoder");return 24;}
        C(void,enc,"",Ref)(enc,select_id("setComputePipelineState:"),pipeline);
        C(void,enc,"",Ref,U,U)(enc,select_id("setBuffer:offset:atIndex:"),buffer,0,0);
        C(void,enc,"",const void*,U,U)(enc,select_id("setBytes:length:atIndex:"),&seed,4,1);
        C(void,enc,"",Dim,Dim)(enc,select_id("dispatchThreadgroups:threadsPerThreadgroup:"),(Dim){count/64,1,1},(Dim){64,1,1});
        V(enc,"endEncoding");
        if(managed){
            Ref blit=R(cmd,"blitCommandEncoder");
            if(!blit){puts("MetalError=sync_encoder");return 27;}
            C(void,blit,"",Ref)(blit,select_id("synchronizeResource:"),buffer);
            V(blit,"endEncoding");
        }
        V(cmd,"commit");
        for(int k=0;k<6000&&N(cmd,"status")<4;k++)usleep(5000);
        if(N(cmd,"status")!=4||R(cmd,"error")){puts("MetalError=GPU_fault_or_timeout");return 25;}
        for(I i=0;i<count;++i){
            I expected=reference(i,seed);
            if(mapped[i]!=expected){printf("MetalMismatch=round%u index%u\n",round,i);return 26;}
            sum+=mapped[i];
        }
    }
    if(sum!=0x0040009472239a00ULL){puts("MetalError=unexpected_reference_sum");return 28;}
    printf("MetalChecked=8388608 mismatches=0 checksum=%016llx\n",(unsigned long long)sum);
    return 0;
}
static int hypervisor(void) {
    unsigned a=1,b,c=0,d;
    __asm__ volatile ("cpuid":"+a"(a),"=b"(b),"+c"(c),"=d"(d));
    int hv=0;size_t n=sizeof(hv);int rc=sysctlbyname("kern.hv_vmm_present",&hv,&n,0,0);
    printf("HypervisorIndicator=%s CPUID=%u sysctl=%d\n",((c>>31)||(rc==0&&hv))?"present":"none_detected",c>>31,rc?-1:hv);
    return (c>>31)||(rc==0&&hv);
}
#include "Render.h"
#include "TransferMetal.h"
#include "PresentMetal.h"
static int metal(int render){
    FRAME(IOKit);FRAME(CoreGraphics);FRAME(Metal);
    FUNC(Ref,MTLCopyAllDevices,void);
    FUNC(Err,CGGetOnlineDisplayList,I,I*,I*);
    FUNC(Ref,CGDirectDisplayCopyCurrentMetalDevice,I);
    FUNC(U,CGDisplayPixelsWide,I);FUNC(U,CGDisplayPixelsHigh,I);
    FUNC(I,CGDisplayIsActive,I);
    int vm=hypervisor();
    Ref devices=MTLCopyAllDevices();U count=devices?N(devices,"count"):0;
    printf("MetalDeviceCount=%llu\n",(unsigned long long)count);
    if(!count||count>64){puts("MetalCompute=NO_DEVICE");return 11;}
    Ref target=0;I targets=0;
    for(U i=0;i<count;i++){
        Ref dev=C(Ref,devices,"",U)(devices,select_id("objectAtIndex:"),i);
        Ref name=R(dev,"name");const char *text=(const char*)R(name,"UTF8String");
        printf("MetalGPU %llu %.120s",(unsigned long long)i,text?text:"?");
        if(pci(N(dev,"registryID"))){target=dev;targets++;}
    }
    if(targets!=1||!target){puts("MetalCompute=NO_UNIQUE_743F");return 12;}
    I screens[32],n=0,matched=0;
    if(!CGGetOnlineDisplayList(32,screens,&n))for(I i=0;i<n&&i<32;i++){
        I id=screens[i];Ref owner=CGDirectDisplayCopyCurrentMetalDevice(id);
        int same=owner&&N(owner,"registryID")==N(target,"registryID")&&CGDisplayIsActive(id);
        matched+=same;
        printf("Display=%llux%llu active_target_gpu=%s\n",(unsigned long long)CGDisplayPixelsWide(id),(unsigned long long)CGDisplayPixelsHigh(id),same?"yes":"no");
    }
    if(render==3){
        if(vm||!matched||count!=1)return showError("insufficient_display_evidence");
        return presentDisplay(target);
    }
    if(render==2){
        if(vm||!matched||count!=1)return tx_error("insufficient_display_evidence",60);
        return transfer(target);
    }
    if(render){
        if(vm||!matched||count!=1)return draw_error("insufficient_display_evidence",40);
        int dr=raster(target);if(dr)return dr;
        puts("RenderResult=PASS_1002_743F_WITH_ACTIVE_DISPLAY");return 0;
    }
    int result=compute(target);
    if(result)return result;
    if(vm||!matched||count!=1){
        puts("MetalCompute=CORRECT_BUT_INSUFFICIENT_PHYSICAL_DISPLAY_EVIDENCE");return 13;
    }
    puts("MetalCompute=PASS_1002_743F_WITH_ACTIVE_DISPLAY");
    puts("Cross-check board, physical outputs, VRAM and 6500 XT product in the Windows report. PCI ID is shared.");
    return 0;
}
#include "VideoTest.h"
#include "DeviceTest.h"
#include "PowerTest.h"
int main(int argc,char **argv){
    if(argc==2&&!strcmp(argv[1],"stereo"))return stereo_probe(stdout);
    setvbuf(stdout,0,_IONBF,0);
    if(argc==2&&!strcmp(argv[1],"reference")){
        U sum=0;
        for(I r=0;r<8;r++)for(I i=0;i<1048576;i++)sum+=reference(i,0x19b32a0du^(r*2654435761u));
        printf("CPU reference only %016llx\n",(unsigned long long)sum);return 0;
    }
    // Only bound this command's own lifetime, never signal a different process.
    signal(SIGALRM,SIG_DFL);alarm(60);
    FRAME(CoreFoundation);FRAME(Foundation);
    framework("/usr/lib/libobjc.A.dylib");sendp=sym("objc_msgSend");
    FUNC(Ref,objc_autoreleasePoolPush,void);FUNC(void,objc_autoreleasePoolPop,Ref);
    Ref pool=objc_autoreleasePoolPush();
    int rc=argc==2&&!strcmp(argv[1],"power")?power_probe():
      argc==2&&!strcmp(argv[1],"devices")?devices():
      argc==2&&!strcmp(argv[1],"metal")?metal(0):
      argc==2&&!strcmp(argv[1],"draw")?metal(1):
      argc==2&&!strcmp(argv[1],"transfer")?metal(2):
      argc==2&&!strcmp(argv[1],"present")?metal(3):
      argc==2&&!strcmp(argv[1],"soft-h264")?software_video(0):
      argc==2&&!strcmp(argv[1],"soft-hevc")?software_video(1):
      argc==2&&!strcmp(argv[1],"h264")?video(0,0):
      argc==2&&!strcmp(argv[1],"loop-h264")?video(0,1):
      argc==2&&!strcmp(argv[1],"loop-hevc")?video(1,1):
      argc==2&&!strcmp(argv[1],"hevc")?video(1,0):64;
    objc_autoreleasePoolPop(pool);return rc;
}
