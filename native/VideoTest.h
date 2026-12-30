/* One-frame H.264 / HEVC smoke test with VideoToolbox.
   The hardware path MUST request hardware, report hardware use, deliver a frame
   and pass size and Y / Cb / Cr checks. A separate software run cannot satisfy it. */
#include "VideoSample.h"
#include "BarCheck.h"
#include "VideoLoop.h"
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
    FUNC(U,CVPixelBufferGetPlaneCount,Ref);
    FUNC(U,CVPixelBufferGetWidthOfPlane,Ref,U);
    FUNC(U,CVPixelBufferGetHeightOfPlane,Ref,U);
    FUNC(Err,CVPixelBufferLockBaseAddress,Ref,U);FUNC(Err,CVPixelBufferUnlockBaseAddress,Ref,U);
    FUNC(Ref,CVPixelBufferGetBaseAddressOfPlane,Ref,U);
    FUNC(U,CVPixelBufferGetBytesPerRowOfPlane,Ref,U);
    if(CVPixelBufferGetWidth(image)!=1280||CVPixelBufferGetHeight(image)!=720||
       CVPixelBufferGetPixelFormatType(image)!=0x34323076||CVPixelBufferGetPlaneCount(image)!=2||CVPixelBufferLockBaseAddress(image,1))return;
    r->pixels=check_bars(
        CVPixelBufferGetBaseAddressOfPlane(image,0),CVPixelBufferGetBytesPerRowOfPlane(image,0),
        CVPixelBufferGetWidthOfPlane(image,0),CVPixelBufferGetHeightOfPlane(image,0),
        CVPixelBufferGetBaseAddressOfPlane(image,1),CVPixelBufferGetBytesPerRowOfPlane(image,1),
        CVPixelBufferGetWidthOfPlane(image,1),CVPixelBufferGetHeightOfPlane(image,1));
    if(CVPixelBufferUnlockBaseAddress(image,1))r->pixels=0;
}
static Ref dict(Ref key,Ref value) {
    FUNC(Ref,CFDictionaryCreate,Ref,Ref*,Ref*,long,Ref,Ref);
    return CFDictionaryCreate(0,&key,&value,1,sym("kCFTypeDictionaryKeyCallBacks"),sym("kCFTypeDictionaryValueCallBacks"));
}
static int decode_once(int hevc,int hard,int verbose) {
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
    if(!number)return 0;
    Ref attr=dict(VAL(kCVPixelBufferPixelFormatTypeKey),number);
    Ref spec=hard?dict(VAL(kVTVideoDecoderSpecification_RequireHardwareAcceleratedVideoDecoder),VAL(kCFBooleanTrue)):
                  dict(VAL(kVTVideoDecoderSpecification_EnableHardwareAcceleratedVideoDecoder),VAL(kCFBooleanFalse));
    if(!attr||!spec){drop(attr);drop(spec);drop(number);return 0;}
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
    if(verbose)printf("%s %s result=%s status=%d callback=%d callback_status=%d ycbcr7=%d VideoToolboxHardware=%d\n",
       hevc?"HEVC":"H264",hard?"HW_REQUIRED":"SOFTWARE_REQUEST",ok?"PASS":"NO_PROOF",code,r.callback,r.status,r.pixels,use);
    drop(property);drop(sample);drop(block);drop(session);drop(fmt);drop(spec);drop(attr);drop(number);
    return ok;
}
static int software_video(int hevc){
    FRAME(CoreMedia);FRAME(CoreVideo);FRAME(VideoToolbox);
    return software_sessions(decode_once,hevc);
}
static int video(int hevc,int loop) {
    FRAME(CoreMedia);FRAME(CoreVideo);FRAME(VideoToolbox);
    FUNC(Bool,VTIsHardwareDecodeSupported,I);
    I fourcc=hevc?0x68766331:0x61766331;
    printf("Codec=%s advertisedHardwareDecode=%d. A flag alone is insufficient.\n",hevc?"HEVC":"H264",VTIsHardwareDecodeSupported(fourcc)?1:0);
    return report_sessions(decode_once,hevc,loop);
}
