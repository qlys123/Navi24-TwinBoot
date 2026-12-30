/* Offscreen raster test. This runs in a separate process after the compute
   test. Only an actual render pass, blit and pixel-for-pixel match can pass.
   No drawable, window or display mode is changed. x86_64 Darwin ABI. */
#include "DrawCheck.h"
enum { kRGBA8Unorm=70, kPrivate=2, kRenderTarget=4, kClear=2, kStore=1, kTriangle=3 };
static Ref first_attachment(Ref descriptor){
    Ref colors=R(descriptor,"colorAttachments");
    return C(Ref,colors,"",U)(colors,select_id("objectAtIndexedSubscript:"),0);
}
static Ref entry(Ref lib,const char *name){
    Ref label=str(name);
    Ref value=C(Ref,lib,"",Ref)(lib,select_id("newFunctionWithName:"),label);
    drop(label);return value;
}
static int draw_error(const char *reason,int code){
    printf("RenderError=%s\n",reason);
    return code;
}
static int raster(Ref dev){
    const char *code="#include <metal_stdlib>\nusing namespace metal;\n"
        "vertex float4 n24v(uint v [[vertex_id]]){\n"
        "float2 c=float2((v<<1)&2u,v&2u);return float4(c*2.0f-1.0f,0.0f,1.0f);}\n"
        "fragment float4 n24f(float4 p [[position]], constant uint& phase [[buffer(0)]]){\n"
        "uint x=uint(p.x),y=uint(p.y);\n"
        "uint red=(x+11u*y+29u*phase)&255u;uint green=(x^y^(67u*phase))&255u;\n"
        "uint blue=(((x>>4)^(y>>4)^phase)&1u)*255u;\n"
        "return float4(float(red),float(green),float(blue),255.0f)/255.0f;}\n";
    FUNC(Ref,objc_getClass,const char *);
    Ref error=0,source=str(code);
    Ref lib=C(Ref,dev,"",Ref,Ref,Ref*)(dev,select_id("newLibraryWithSource:options:error:"),source,0,&error);
    drop(source);
    if(!lib)return draw_error("compile",41);
    Ref vertex=entry(lib,"n24v"),fragment=entry(lib,"n24f");
    if(!vertex||!fragment)return draw_error("functions",42);
    Ref descriptor=R(objc_getClass("MTLRenderPipelineDescriptor"),"new");
    Ref color=first_attachment(descriptor);
    if(!descriptor||!color)return draw_error("pipeline_descriptor",43);
    C(void,descriptor,"",Ref)(descriptor,select_id("setVertexFunction:"),vertex);
    C(void,descriptor,"",Ref)(descriptor,select_id("setFragmentFunction:"),fragment);
    C(void,color,"",U)(color,select_id("setPixelFormat:"),kRGBA8Unorm);
    Ref pipeline=C(Ref,dev,"",Ref,Ref*)(dev,select_id("newRenderPipelineStateWithDescriptor:error:"),descriptor,&error);
    if(!pipeline)return draw_error("pipeline",44);
    Ref cls=objc_getClass("MTLTextureDescriptor");
    Ref texdesc=C(Ref,cls,"",U,U,U,Bool)(cls,select_id("texture2DDescriptorWithPixelFormat:width:height:mipmapped:"),kRGBA8Unorm,DrawW,DrawH,0);
    if(!texdesc)return draw_error("texture_descriptor",45);
    C(void,texdesc,"",U)(texdesc,select_id("setStorageMode:"),kPrivate);
    C(void,texdesc,"",U)(texdesc,select_id("setUsage:"),kRenderTarget);
    Ref tex=C(Ref,dev,"",Ref)(dev,select_id("newTextureWithDescriptor:"),texdesc);
    Ref queue=R(dev,"newCommandQueue");
    int managed=!((Bool(*)(Ref,Ref))sendp)(dev,select_id("hasUnifiedMemory"));
    Ref output=C(Ref,dev,"",U,U)(dev,select_id("newBufferWithLength:options:"),DrawSize,managed?16:0);
    if(!queue||!tex||!output||!R(output,"contents"))return draw_error("allocation",46);
    uint64_t sum=0;
    for(I f=0;f<DrawN;f++){
        Ref pass=R(objc_getClass("MTLRenderPassDescriptor"),"renderPassDescriptor");
        Ref target=first_attachment(pass);
        if(!pass||!target)return draw_error("pass_descriptor",47);
        C(void,target,"",Ref)(target,select_id("setTexture:"),tex);
        C(void,target,"",U)(target,select_id("setLoadAction:"),kClear);
        C(void,target,"",U)(target,select_id("setStoreAction:"),kStore);
        Ref cmd=R(queue,"commandBuffer");
        Ref enc=C(Ref,cmd,"",Ref)(cmd,select_id("renderCommandEncoderWithDescriptor:"),pass);
        if(!cmd||!enc)return draw_error("encoder",48);
        C(void,enc,"",Ref)(enc,select_id("setRenderPipelineState:"),pipeline);
        C(void,enc,"",const void*,U,U)(enc,select_id("setFragmentBytes:length:atIndex:"),&f,sizeof(f),0);
        C(void,enc,"",U,U,U)(enc,select_id("drawPrimitives:vertexStart:vertexCount:"),kTriangle,0,3);
        V(enc,"endEncoding");
        Ref blit=R(cmd,"blitCommandEncoder");
        if(!blit)return draw_error("copy_encoder",49);
        C(void,blit,"",Ref,U,U,Dim,Dim,Ref,U,U,U)(blit,
            select_id("copyFromTexture:sourceSlice:sourceLevel:sourceOrigin:sourceSize:toBuffer:destinationOffset:destinationBytesPerRow:destinationBytesPerImage:"),
            tex,0,0,(Dim){0,0,0},(Dim){DrawW,DrawH,1},output,0,DrawPitch,DrawSize);
        if(managed)C(void,blit,"",Ref)(blit,select_id("synchronizeResource:"),output);
        V(blit,"endEncoding");V(cmd,"commit");
        for(int k=0;k<2000&&N(cmd,"status")<4;k++)usleep(5000);
        if(N(cmd,"status")!=4||R(cmd,"error"))return draw_error("GPU_fault_or_timeout",50);
        size_t bad=0;
        if(!draw_check(R(output,"contents"),DrawSize,f,&sum,&bad)){
            printf("RenderMismatch=frame%u pixel%zu\n",f,bad);return 51;
        }
    }
    if(sum!=DRAW_SUM)return draw_error("reference",52);
    printf("RenderChecked=921600 frames=4 pixels=640x360 rgba8=1 mismatches=0 checksum=%016llx\n",(unsigned long long)sum);
    return 0;
}
