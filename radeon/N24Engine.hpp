// SPDX-License-Identifier: BSD-3-Clause
// Validate GC 10.3.5 dispatch and the system's own SDMA 5.2.5 before
// publishing the single-copy-engine configuration. No firmware bytes
// or driver code are executed by the host tests.
#pragma once
static bool n24GraphicsResources(Changes &c) {
    auto gc=c.find("_gc_init_fcn_ptr_list");
    auto dma=c.find("_sdma_init_function_pointer_list");
    auto choice=c.find("_sdma_5_2_5_get_fw_constants");
    auto image=c.find("_sdma_5_2_5_ucode");
    if (!c.span(gc,0x3d2,true) || !c.span(dma,0x593,true) ||
        !c.span(choice,18,true) || !c.span(image,48)) {
        c.fail("GC or SDMA dispatch missing");
        return false;
    }
    // GC 10.3.x: revision 5 must be in range and in the accepted IP mask.
    static constexpr uint8_t cmp[]={0x83,0xf8,0x05,0x0f,0x87};
    static constexpr uint8_t select[]={0x0f,0xa3,0xc2,0x0f,0x83};
    if (memcmp(gc+0x3bb,cmp,sizeof(cmp)) || gc[0x3c4]!=0xba ||
        !(N24Image::load<uint32_t>(gc+0x3c5)&(1u<<5)) ||
        memcmp(gc+0x3c9,select,sizeof(select))) {
        c.fail("GC 10.3.5 dispatch mismatch");return false;
    }
    // Follow the actual 5.2.5 index, not just a symbol with a similar name.
    auto jumpTable=dma+0x57f;
    auto entry=jumpTable+N24Image::load<int32_t>(jumpTable+4*4);
    if (entry!=dma+0x513 || goal(dma+0x2e6)!=jumpTable ||
        goal(entry+3)!=choice || goal(choice+7)!=image ||
        N24Image::load<uint32_t>(image+8)!=0x8400 ||
        !c.span(N24Image::load<const uint8_t *>(image+16),0x8400)) {
        c.fail("SDMA 5.2.5 selection mismatch");return false;
    }
    // The external GC bundle carries exactly one shader-engine delay
    // table. Reject an unpopulated local template or a second engine.
    bool first=false,toc=false;
    for (const auto &part:navi24::graphicsParts) {
        if (!strcmp(part.name,"se0_tap_delays")) first=(part.size==896);
        if (!strcmp(part.name,"se1_tap_delays")) {
            c.fail("unexpected second shader engine");return false;
        }
        if (!strcmp(part.name,"rlc_toc")) {
            // The 36-entry table ends before the auxiliary tables.
            if (part.size!=1536) break;
            auto p=part.data+256;
            toc=true;
            for (unsigned i=0;i<=36;++i) {
                auto id=N24Image::load<uint32_t>(p+i*16)>>25;
                if (id!=(i==36?0:i+1)) {toc=false;break;}
            }
        }
    }
    if (!first || !toc) {
        c.fail("GC resource table missing");return false;
    }
    return true;
}
