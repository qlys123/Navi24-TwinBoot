/* One-frame H.264 / HEVC smoke test with VideoToolbox.
   The hardware path MUST request hardware, report hardware use, deliver a frame
   and pass size plus luma checks. A separate software run cannot satisfy it. */
#include "VideoSample.h"
typedef struct {int64_t value;int32_t scale;uint32_t flags;int64_t epoch;} Time;
typedef struct {int callback,pixels;Err status; } Result;
typedef void (*Output)(void*,void*,Err,I,Ref,Time,Time);
typedef struct {Output fn;void*data;} Receiver;
static void decoded(void *context,void *token,Err status,I flags,Ref image,Time time,Time duration){
    (void)token;(void)time;(void)duration;
    Result *r=context;r->callback++;r->status=status;
    if(status||!image||(flags&2u))return;
    FUNC(U,CVPixelBufferGetWidth,Ref);FUNC(U,CVPixelBufferGetHeight,Ref);
    FUNC(I,CVPixelBufferGetPixelFormatType,Ref);
    FUNC(Err,CVPixelBufferLockBaseAddress,Ref,U);FUNC(Err,CVPixelBufferUnlockBaseAddress,Ref,U);
    FUNC(Ref,CVPixelBufferGetBaseAddressOfPlane,Ref,U);
    FUNC(U,CVPixelBufferGetBytesPerRowOfPlane,Ref,U);
    if(CVPixelBufferGetWidth(image)!=1280||CVPixelBufferGetHeight(image)!=720||
       CVPixelBufferGetPixelFormatType(image)!=0x34323076||CVPixelBufferLockBaseAddress(image,1))return;
    size_t stride=CVPixelBufferGetBytesPerRowOfPlane(image,0);
    unsigned char *pixels=CVPixelBufferGetBaseAddressOfPlane(image,0);
    if(pixels&&stride>=1280&&stride<=65536){
        static const int x[7]={80,266,450,633,815,1000,1190};
        static const int expected[7]={180,162,131,112,84,65,35};
        r->pixels=1;
        for(int i=0;i<7;i++)if(abs((int)pixels[140*stride+x[i]]-expected[i])>4)r->pixels=0;
    }
    CVPixelBufferUnlockBaseAddress(image,1);
}
static Ref dict(Ref key,Ref value) {
    FUNC(Ref,CFDictionaryCreate,Ref,Ref*,Ref*,long,Ref,Ref);
    return CFDictionaryCreate(0,&key,&value,1,sym("kCFTypeDictionaryKeyCallBacks"),sym("kCFTypeDictionaryValueCallBacks"));
}
static int decode_once(int hevc,int hard) {
    FUNC(Err,CMVideoFormatDescriptionCreateFromH264ParameterSets,Ref,U,const unsigned char *const *,const U*,int,Ref*);
    FUNC(Err,CMVideoFormatDescriptionCreateFromHEVCParameterSets,Ref,U,const unsigned char *const *,const U*,int,Ref,Ref*);
    FUNC(Ref,CFNumberCreate,Ref,int,const void*);
    FUNC(Err,VTDecompressionSessionCreate,Ref,Ref,Ref,Ref,const Receiver*,Ref*);
    FUNC(Err,CMBlockBufferCreateWithMemoryBlock,Ref,Ref,U,Ref,Ref,U,U,I,Ref*);
    FUNC(Err,CMBlockBufferReplaceDataBytes,const void*,Ref,U,U);
    FUNC(Err,CMSampleBufferCreateReady,Ref,Ref,Ref,long,long,const Time*,long,const U*,Ref*);
    FUNC(Err,VTDecompressionSessionDecodeFrame,Ref,Ref,I,Ref,I*);
    FUNC(Err,VTDecompressionSessionFinishDelayedFrames,Ref);
    FUNC(Err,VTDecompressionSessionWaitForAsynchronousFrames,Ref);
    FUNC(Err,VTSessionCopyProperty,Ref,Ref,Ref,Ref*);
    FUNC(void,VTDecompressionSessionInvalidate,Ref);
    FUNC(Bool,CFBooleanGetValue,Ref);
    Ref fmt=0,session=0,block=0,sample=0,property=0;
    Result r={0,0,-1};Receiver receiver={decoded,&r};
    I pf=0x34323076;Ref number=CFNumberCreate(0,3,&pf);
    Ref attr=dict(VAL(kCVPixelBufferPixelFormatTypeKey),number);
    Ref spec=hard?dict(VAL(kVTVideoDecoderSpecification_RequireHardwareAcceleratedVideoDecoder),VAL(kCFBooleanTrue)):
                  dict(VAL(kVTVideoDecoderSpecification_EnableHardwareAcceleratedVideoDecoder),VAL(kCFBooleanFalse));
    const unsigned char *avc[]={h264_p0,h264_p1},*hvc[]={hevc_p0,hevc_p1,hevc_p2};
    U hs[]={sizeof(h264_p0),sizeof(h264_p1)},es[]={sizeof(hevc_p0),sizeof(hevc_p1),sizeof(hevc_p2)};
    const unsigned char *frame=hevc?hevc_frame:h264_frame;
    const U size=hevc?sizeof(hevc_frame):sizeof(h264_frame);
    Err code=hevc?CMVideoFormatDescriptionCreateFromHEVCParameterSets(0,3,hvc,es,4,0,&fmt):
                  CMVideoFormatDescriptionCreateFromH264ParameterSets(0,2,avc,hs,4,&fmt);
    int use=-1;I flags=0;
    if(!code)code=VTDecompressionSessionCreate(0,fmt,spec,attr,&receiver,&session);
    if(!code)code=CMBlockBufferCreateWithMemoryBlock(0,0,size,0,0,0,size,1u,&block);
    if(!code)code=CMBlockBufferReplaceDataBytes(frame,block,0,size);
    if(!code)code=CMSampleBufferCreateReady(0,block,fmt,1,0,0,1,&size,&sample);
    if(!code)code=VTDecompressionSessionDecodeFrame(session,sample,0,0,&flags);
    if(!code)code=VTDecompressionSessionFinishDelayedFrames(session);
    if(session){
       Err waited=VTDecompressionSessionWaitForAsynchronousFrames(session);
       if(!code)code=waited;
       if(!VTSessionCopyProperty(session,VAL(kVTDecompressionPropertyKey_UsingHardwareAcceleratedVideoDecoder),0,&property)&&property)
           use=CFBooleanGetValue(property)?1:0;
       VTDecompressionSessionInvalidate(session);
    }
    int ok=!code&&!r.status&&r.callback==1&&r.pixels&&use==hard;
    printf("%s %s result=%s status=%d callback=%d callback_status=%d luma7=%d VideoToolboxHardware=%d\n",
       hevc?"HEVC":"H264",hard?"HW_REQUIRED":"SOFTWARE_REQUEST",ok?"PASS":"NO_PROOF",code,r.callback,r.status,r.pixels,use);
    drop(property);drop(sample);drop(block);drop(session);drop(fmt);drop(spec);drop(attr);drop(number);
    return ok;
}
static int video(int hevc) {
    FRAME(CoreMedia);FRAME(CoreVideo);FRAME(VideoToolbox);
    FUNC(Bool,VTIsHardwareDecodeSupported,I);
    I fourcc=hevc?0x68766331:0x61766331;
    printf("Codec=%s advertisedHardwareDecode=%d. A flag alone is insufficient.\n",hevc?"HEVC":"H264",VTIsHardwareDecodeSupported(fourcc)?1:0);
    int hard=decode_once(hevc,1),soft=decode_once(hevc,0);
    printf("VideoSummary=%s%s\n",hard?"HW_CONFIRMED":"HW_UNCONFIRMED",soft?" SW_CONFIRMED":" SW_UNCONFIRMED");
    return hard?0:soft?31:32;
}
