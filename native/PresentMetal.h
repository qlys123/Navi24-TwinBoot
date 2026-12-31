/* SPDX-License-Identifier: BSD-3-Clause
 * One foreground diagnostic in its own process. No display-mode changes,
 * screenshots, external assets, fullscreen, event taps or saved identifiers.
 * The only pixels we read are our own 512 x 288 BGRA Metal render target.
 */
#include "PresentCheck.h"
enum { ShowBGRA=80 };
typedef struct { double x,y,w,h; } ShowRect;
typedef struct { double w,h; } ShowSize2;
typedef struct {
    Ref dev,app,window,layer,pipeline,queue,output;
    ShowProof proof;
} ShowContext;
static int showError(const char *why){
    printf("PresentError=%s\n",why);
    return 71;
}
static Ref showClass(const char *name){
    FUNC(Ref,objc_getClass,const char *);
    return objc_getClass(name);
}
static void showFlag(Ref o,const char *key,Bool v) {
    C(void,o,"",Bool)(o,select_id(key),v);
}
static void showSet(Ref o,const char *key,Ref v) {
    C(void,o,"",Ref)(o,select_id(key),v);
}
static Bool showBool(Ref o,const char *key) {
    return ((Bool(*)(Ref,Ref))sendp)(o,select_id(key));
}
static double showClock(void){
    FUNC(double,CACurrentMediaTime,void);
    return CACurrentMediaTime();
}
static void showEvents(ShowContext *s,double span) {
    double stop=showClock()+span;
    do {
        Ref date=showClass("NSDate");
        Ref until=C(Ref,date,"",double)(date,select_id("dateWithTimeIntervalSinceNow:"),0.004);
        Ref event=C(Ref,s->app,"",U,Ref,Ref,Bool)(s->app,
            select_id("nextEventMatchingMask:untilDate:inMode:dequeue:"),
            UINT64_MAX,until,VAL(NSDefaultRunLoopMode),1);
        if(event) showSet(s->app,"sendEvent:",event);
        V(s->app,"updateWindows");
    } while(showClock()<stop);
}
static unsigned showScreen(ShowContext *s) {
    FUNC(I,CGDisplayIsActive,I);
    FUNC(I,CGDisplayIsInMirrorSet,I);
    FUNC(Ref,CGDirectDisplayCopyCurrentMetalDevice,I);
    if(!showBool(s->window,"isVisible") || !(N(s->window,"occlusionState")&2)) return 0;
    Ref dict=R(R(s->window,"screen"),"deviceDescription");
    Ref key=str("NSScreenNumber");
    Ref number=C(Ref,dict,"",Ref)(dict,select_id("objectForKey:"),key);
    drop(key);
    I display=(I)N(number,"unsignedIntegerValue");
    if(!display || !CGDisplayIsActive(display) || CGDisplayIsInMirrorSet(display)) return 0;
    Ref owner=CGDirectDisplayCopyCurrentMetalDevice(display);
    int same=owner && N(owner,"registryID")==N(s->dev,"registryID");
    if(owner)V(owner,"release");
    return same?display:0;
}
static int showWindow(ShowContext *s){
    s->app=R(showClass("NSApplication"),"sharedApplication");
    if(!s->app || !C(Bool,s->app,"",U)(s->app,select_id("setActivationPolicy:"),1))
        return showError("no_GUI_session");
    V(s->app,"finishLaunching");
    ShowRect bounds={0,0,ShowW,ShowH};
    Ref alloc=R(showClass("NSWindow"),"alloc");
    s->window=C(Ref,alloc,"",ShowRect,U,U,Bool)(alloc,
        select_id("initWithContentRect:styleMask:backing:defer:"),bounds,1,2,0);
    s->layer=R(showClass("CAMetalLayer"),"layer");
    Ref view=R(s->window,"contentView");
    if(!s->window || !s->layer || !view) return showError("window_or_layer");
    showFlag(s->window,"setReleasedWhenClosed:",0);
    Ref title=str("Navi24   ·   Metal 屏幕呈现检查   ·   8 帧");
    showSet(s->window,"setTitle:",title);drop(title);
    showSet(s->layer,"setDevice:",s->dev);
    C(void,s->layer,"",U)(s->layer,select_id("setPixelFormat:"),ShowBGRA);
    showFlag(s->layer,"setFramebufferOnly:",0);
    showFlag(s->layer,"setAllowsNextDrawableTimeout:",1);
    showFlag(s->layer,"setPresentsWithTransaction:",0);
    showFlag(s->layer,"setDisplaySyncEnabled:",1);
    C(void,s->layer,"",ShowRect)(s->layer,select_id("setFrame:"),bounds);
    showSet(view,"setLayer:",s->layer);
    showFlag(view,"setWantsLayer:",1);
    V(s->window,"center");
    showSet(s->window,"makeKeyAndOrderFront:",0);
    showFlag(s->app,"activateIgnoringOtherApps:",1);
    C(void,s->layer,"",ShowSize2)(s->layer,select_id("setDrawableSize:"),(ShowSize2){ShowW,ShowH});
    V(showClass("CATransaction"),"flush");
    for(int k=0;k<32 && !s->proof.screen;k++) {
        showEvents(s,0.025);s->proof.screen=showScreen(s);
    }
    return s->proof.screen?0:showError("window_hidden_mirrored_or_wrong_display");
}
static int showPipeline(ShowContext *s){
    const char *code="#include <metal_stdlib>\nusing namespace metal;\n"
       "vertex float4 showVertex(uint v [[vertex_id]]) {float2 p=float2((v<<1)&2u,v&2u);"
       "return float4(2.0f*p-1.0f,0.0f,1.0f);}\n"
       "fragment float4 showFragment(float4 p [[position]], constant uint &frame [[buffer(0)]]) {"
       "int x=int(p.x),y=int(p.y);int3 c=int3(12+y/32,23+y/16,42+x/32);"
       "if(x>=64 && x<448){int k=(x-64)/48;bool on=k<=int(frame);"
       "int u=max(0,int(abs(x-88-48*k))-12),v=max(0,int(abs(y-138))-17-9*k);"
       "if(u*u+v*v<=49)c=on?int3(52+6*k,219-6*k,168+11*k):int3(39,58,83);"
       "if(y>=248 && y<251)c=on?int3(94,222,202):int3(41,58,82);}"
       "return float4(float3(c)/255.0f,1.0f);}\n";
    Ref error=0,source=str(code),dev=s->dev;
    Ref lib=C(Ref,dev,"",Ref,Ref,Ref*)(dev,select_id("newLibraryWithSource:options:error:"),source,0,&error);
    drop(source);
    if(!lib)return showError("shader_compile");
    Ref vertex=entry(lib,"showVertex"),fragment=entry(lib,"showFragment");
    Ref desc=R(showClass("MTLRenderPipelineDescriptor"),"new");
    Ref color=first_attachment(desc);
    if(!vertex || !fragment || !color)return showError("shader_functions");
    showSet(desc,"setVertexFunction:",vertex);showSet(desc,"setFragmentFunction:",fragment);
    C(void,color,"",U)(color,select_id("setPixelFormat:"),ShowBGRA);
    s->pipeline=C(Ref,dev,"",Ref,Ref*)(dev,select_id("newRenderPipelineStateWithDescriptor:error:"),desc,&error);
    s->queue=R(dev,"newCommandQueue");
    s->output=C(Ref,dev,"",U,U)(dev,select_id("newBufferWithLength:options:"),(U)ShowSize,(U)16);
    if(!s->pipeline || !s->queue || !s->output || N(s->output,"storageMode")!=1 || N(s->output,"length")!=ShowSize ||
        !R(s->output,"contents"))return showError("new_pipeline_or_allocation");
    return 0;
}
static int showOne(ShowContext *s,unsigned frame) {
    if(showScreen(s)!=s->proof.screen)return showError("display_changed");
    Ref drawable=R(s->layer,"nextDrawable"),texture=R(drawable,"texture");
    if(!drawable || !texture || N(texture,"width")!=ShowW || N(texture,"height")!=ShowH ||
        N(texture,"pixelFormat")!=ShowBGRA || N(R(texture,"device"),"registryID")!=N(s->dev,"registryID"))
        return showError("drawable_unavailable_or_different");
    U id=N(drawable,"drawableID");
    Ref pass=R(showClass("MTLRenderPassDescriptor"),"renderPassDescriptor");
    Ref target=first_attachment(pass);
    if(!target)return showError("no_color_attachment");
    showSet(target,"setTexture:",texture);
    C(void,target,"",U)(target,select_id("setLoadAction:"),kClear);
    C(void,target,"",U)(target,select_id("setStoreAction:"),kStore);
    Ref cmd=R(s->queue,"commandBuffer");
    Ref enc=C(Ref,cmd,"",Ref)(cmd,select_id("renderCommandEncoderWithDescriptor:"),pass);
    if(!enc)return showError("render_encoder");
    showSet(enc,"setRenderPipelineState:",s->pipeline);
    C(void,enc,"",const void*,U,U)(enc,select_id("setFragmentBytes:length:atIndex:"),&frame,sizeof(frame),0);
    C(void,enc,"",U,U,U)(enc,select_id("drawPrimitives:vertexStart:vertexCount:"),kTriangle,0,3);
    V(enc,"endEncoding");
    Ref copy=R(cmd,"blitCommandEncoder");
    if(!copy)return showError("blit_encoder");
    C(void,copy,"",Ref,U,U,Dim,Dim,Ref,U,U,U)(copy,
        select_id("copyFromTexture:sourceSlice:sourceLevel:sourceOrigin:sourceSize:toBuffer:destinationOffset:destinationBytesPerRow:destinationBytesPerImage:"),
        texture,0,0,(Dim){0,0,0},(Dim){ShowW,ShowH,1},s->output,0,ShowPitch,ShowSize);
    showSet(copy,"synchronizeResource:",s->output);
    V(copy,"endEncoding");
    double before=showClock(),presented=0;
    showSet(cmd,"presentDrawable:",drawable);
    V(cmd,"commit");
    while(showClock()-before<4.0) {
        showEvents(s,0.005);
        U status=N(cmd,"status");
        if(status>4 || R(cmd,"error"))return showError("command_failed");
        if(status==4){
            presented=((double(*)(Ref,Ref))sendp)(drawable,select_id("presentedTime"));
            if(presented>0)break;
        }
    }
    if(presented<=0)return showError("timeout_or_dropped_frame");
    if(!showRead(&s->proof,frame,showScreen(s),id,presented,before,showClock(),
                 R(s->output,"contents"),ShowSize))return showError("time_display_or_pixel_mismatch");
    showEvents(s,0.16);
    if(showScreen(s)!=s->proof.screen)return showError("display_lost");
    return 0;
}
static int presentDisplay(Ref dev){
    FRAME(AppKit);FRAME(QuartzCore);
    FUNC(Ref,objc_autoreleasePoolPush,void);FUNC(void,objc_autoreleasePoolPop,Ref);
    if(showBool(dev,"hasUnifiedMemory"))return showError("expected_discrete_GPU");
    ShowContext s={0};s.dev=dev;
    int rc=showPipeline(&s);
    if(!rc)rc=showWindow(&s);
    for(unsigned f=0;f<ShowFrames && !rc;f++){
        Ref pool=objc_autoreleasePoolPush();
        rc=showOne(&s,f);
        objc_autoreleasePoolPop(pool);
    }
    if(s.window){showSet(s.window,"orderOut:",0);V(s.window,"close");}
    if(rc)return rc;
    if(!showComplete(&s.proof))return showError("incomplete");
    printf("PresentChecked=1179648 frames=8 pixels=512x288 bgra8=1 timestamps=8 skipped=0 checksum=%016llx\n",
           (unsigned long long)s.proof.sum);
    puts("PresentResult=PASS_1002_743F_ONSCREEN");
    return 0;
}
