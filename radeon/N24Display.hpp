// SPDX-License-Identifier: BSD-3-Clause
// DCN 3.0.3 exposes two PPLLs and a separate DP source. The 3.0.2
// constructor is unrolled. Reducing its published count alone still
// allocates the other three PLLs. Keep both real outputs and DP intact.
#pragma once
static void n24DisplayPlan(Changes &c,uint8_t *pool,uint8_t *sources,
                           uint8_t *limits,uint8_t *ip) {
    constexpr auto mismatch="unexpected DCN clock topology";
    if (!c.good()) return;
    if (!c.span(pool,0x600,true) || sources!=pool+0x20e ||
        limits!=pool+0x3e8 || !c.span(ip,0x108)) return c.fail(mismatch);
    auto soc=goal(limits+3);
    if (!c.span(soc,0x378) || soc!=ip+0x170 ||
        goal(pool+0x2ac)!=ip+0xb4 || goal(pool+0x2b2)!=ip+0xb0 ||
        goal(pool+0x342)!=soc+0x370 || goal(pool+0x362)!=soc+0x368)
        return c.fail("unexpected display bandwidth references");
    // Defaults used before optional board data arrives. Leave the board
    // read and the display library's project selector unchanged.
    using I=N24Image;
    if (I::load<uint32_t>(ip+0xb0)!=5 || I::load<uint32_t>(ip+0xb4)!=5 ||
        I::load<uint64_t>(soc+0x368)!=0x403a800000000000ULL ||
        I::load<uint64_t>(soc+0x370)!=0x403f000000000000ULL)
        return c.fail("unexpected DCN defaults");
    c.put<uint32_t>(ip+0xb0,2);
    c.put<uint32_t>(ip+0xb4,2);
    // 35.5 us and 40 us. Use their IEEE 754 bit patterns, no kernel FP.
    c.put<uint64_t>(soc+0x368,0x4041c00000000000ULL);
    c.put<uint64_t>(soc+0x370,0x4044000000000000ULL);
    static constexpr uint8_t store[]={0x49,0x89,0x85};
    static constexpr uint8_t cleared[]={0x31,0xc0,0x90,0x90,0x90};
    auto make=goal(pool+0x177);
    if (!c.span(make,1,true)) return c.fail(mismatch);
    // 9..13 are PLL0..4. 8 is the independent DisplayPort clock.
    for (unsigned n=0;n<6;++n) {
        uint8_t *site=pool+(n==0?0x15c:n==5?0x219:0x182+(n-1)*35);
        uint8_t *call=site+(n==0?26:n==5?22:23);
        auto number=site+(n==5?8:15);
        if (*number!=0xba || I::load<uint32_t>(number+1)!=(n==5?8u:9u+n) ||
            *call!=0xe8 || goal(call+1)!=make ||
            memcmp(call+5,store,sizeof(store)) ||
            I::load<uint32_t>(call+8)!=(n==5?0x380u:0x388u+8*n))
            return c.fail(mismatch);
        // Preserve the assignment so the three unused slots stay null.
        if (n>=2 && n<=4) c.write(call,cleared,sizeof(cleared));
    }
}

