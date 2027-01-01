// SPDX-License-Identifier: BSD-3-Clause
// Check resource counts in the private data image, not just status messages.
static int checkTopology(const std::string &id,Bytes &a,
                         const std::map<char,Interval> &ranges,
                         const std::map<char,std::map<std::string,u64>> &symbols) {
    const auto base=reinterpret_cast<u64>(a.data());
    const std::string keys="LGDP";
    auto d=ranges.at('D');
    auto page=a.data()+d.lo;
    auto pool=page+0x118b1d;
    const auto extent=d.hi-d.lo;
    require(extent==0x28a000,"DCN text span");
    N24Image view;
    require(view.read(Display,base+d.lo,extent),"known DCN");
    require(view.identity==(id=="system"?3u:4u) && view.text==extent,"DCN build");
    require(view.has(page+view.text-1,1,true) && !view.has(page+view.text,1,true) &&
        view.has(page+view.text,1) && !view.has(page+view.text-1,2) &&
        !view.has(page+view.text+view.data-1,2) && !view.has(page-1,2) &&
        !view.has(page,0),"segment boundaries");
    N24Image bad;
    require(!bad.read(Display,base+d.lo,extent-1) && !bad.read(Library,base+d.lo,extent) &&
            !bad.read(Graphics,base+d.lo,extent) && !bad.read(Display,0,extent),"wrong header");
    unsigned malformed=0;
    for(unsigned offset:{0u,4u,12u,16u,20u,36u,56u,64u}) {
        page[offset]^=1;
        require(!bad.read(Display,base+d.lo,extent),"altered Mach-O accepted");
        page[offset]^=1;
        ++malformed;
    }
    KernelPatcher p;
    auto reset=[](){for (auto &x:calls) x=N24Load{};routes=0;libraryActive=0;};
    auto load=[&](char k) {
        auto r=ranges.at(k);
        names=symbols.at(k);
        loaded(nullptr,p,keys.find(k)+1,base+r.lo,r.hi-r.lo);
        drain();
    };
    auto ok=[](int i){return !strcmp(state.kexts[i],"ready");};
    const Bytes before=a;
    auto same=[&](char k) {
        auto t=ranges.at(k);
        N24Image v;
        require(v.read(static_cast<unsigned>(keys.find(k)),base+t.lo,t.hi-t.lo),"same view");
        return !memcmp(a.data()+t.lo,before.data()+t.lo,v.text+v.data);
    };
    // A full duplicate anywhere, even at the final legal position, must
    // invalidate the single-pass search. Prefixes and wildcards alone never
    // suffice. Exercise both DCN layouts without executing any machine code.
    {
        using Key=N24DcnScan::Key;
        const int16_t v[]={0x83,0xc0,1},k[]={0x83,0xc1,2},c[]={0x83,0xc0,3},
                      m[]={0x83,0xc0,4},b[]={0x48,0x8d,-1,5},g[]={0x48,0x8d,-1,6};
        uint8_t probe[72]={};
        N24Image memory;
        memory.start=reinterpret_cast<uintptr_t>(probe);memory.text=sizeof(probe);memory.identity=3;
        Changes local(p,0,memory);
        auto check=[&](size_t n){
            N24DcnScan scan{Key(v),Key(k),Key(c),Key(m),Key(b),Key(g)};
            return scan.search(local,probe,n);
        };
        const unsigned width[]={3,3,3,3,4,4};
        const int16_t *patterns[]={v,k,c,m,b,g};
        for(unsigned i=0;i<6;++i)
            for(unsigned j=0;j<width[i];++j)probe[i*9+j]=static_cast<uint8_t>(patterns[i][j]);
        require(check(49) && check(72) && !check(73),"single-pass bounds");
        for (unsigned n=0;n<49;++n)require(!check(n),"truncated scan");
        for(unsigned i=0;i<6;++i){
            auto last=probe+72-width[i];
            memcpy(last,probe+9*i,width[i]);
            require(!check(72) && check(71),"duplicate at final byte");
            memset(last,0,width[i]);
            for(unsigned j=0;j<width[i];++j){
                probe[i*9+j]^=0x80;
                require(check(72)==(patterns[i][j]<0),"full DCN match");
                probe[i*9+j]^=0x80;
            }
        }
    }
    // No conflict may leak the first entry into the image.
    {
        Changes plan(p,0,view);
        plan.put<uint32_t>(pool,1u);plan.put<uint8_t>(pool+2,1);
        require(!plan.apply() && same('D'),"overlap");
        Changes nested(p,0,view);
        require(!nested.good() && !strcmp(nested.fault,"active plan"),"same component plan");
        auto separate=view;separate.identity=1;
        Changes other(p,1,separate);
        require(other.good(),"independent slot");
        auto third=view;third.identity=2;Changes small(p,2,third);
        require(small.good(),"third slot");
        for (unsigned i=0;i<5;++i)small.put<uint8_t>(pool+i,1);
        require(!small.apply() && small.planned()==4 && same('D'),"capacity check");
        plan.release();
        Changes stale(p,0,view);
        require(stale.good(),"released slot");
        stale.put<uint32_t>(pool,1u);
        pool[0]^=1;
        require(!stale.apply(),"stale source");
        pool[0]^=1;
        require(same('D'),"stale write");
    }
    for (unsigned o:{0x16bu,0x177u,0x191u,0x1bcu,0x1e3u,0x202u,0x221u,
                     0x22fu,0x2acu,0x2b2u,0x342u,0x362u,0x3ebu,0x3f2u}) {
        reset();pool[o]^=1;load('D');pool[o]^=1;
        require(!ok(Display) && !calls[Display].written && same('D'),"wrong DCN topology accepted");
        ++malformed;
    }
    auto ip=goal(pool+0x3f2),soc=goal(pool+0x3eb);
    for(auto point:{ip+0x1c,ip+0xb0,ip+0xb4,soc+0x368,soc+0x370}) {
        reset();*point^=1;load('D');*point^=1;
        require(!ok(Display) && same('D'),"wrong display limits accepted");++malformed;
    }
    for(char k : id=="system"?std::string("DLG"):std::string("D")) {
        reset();
        Changes::simulateReadbackFailure=true;
        load(k);
        Changes::simulateReadbackFailure=false;
        require(!ok(int(keys.find(k))) && !strcmp(state.kexts[keys.find(k)],"readback mismatch") &&
                !libraryActive && same(k),"readback recovery");
    }
    if (id=="system") {
        auto enter=symbols.at('L').at("_sdma_init_function_pointer_list")-base;
        auto engine=symbols.at('L').at("_gc_init_fcn_ptr_list")-base;
        for(auto offset:{enter+0x58f,enter+0x516,engine+0x3c5}) {
            reset();a.at(offset)^=0x20;load('L');a.at(offset)^=0x20;
            require(!ok(Library) && !routes && same('L'),"incompatible engine");++malformed;
        }
        reset();
        releaseData[2936832+256+3]^=2;load('L');releaseData[2936832+256+3]^=2;
        require(!ok(Library) && !routes && same('L'),"absent GC bundle");++malformed;
    }
    reset();load('D');
    require(ok(Display) && calls[Display].written>16,"display not applied");
    auto n32=[](const uint8_t *p){return N24Image::load<uint32_t>(p);};
    auto n64=[](const uint8_t *p){return N24Image::load<uint64_t>(p);};
    require(n32(pool+30)==2 && n32(pool+52)==2 && n32(pool+0x215)==2,"display count");
    require(n32(ip+0x1c)==2 && n32(ip+0xb0)==2 && n32(ip+0xb4)==2 && ip[0x104]==0 &&
        n64(soc+0x368)==0x4041c00000000000ULL && n64(soc+0x370)==0x4044000000000000ULL,"DCN303 timing");
    for (auto offset:{0x176,0x199,0x22f}) {
        require(pool[offset]==0xe8 && !memcmp(pool+offset,before.data()+d.lo+0x118b1d+offset,5),"PLL0/1 or DP changed");
    }
    for (auto offset:{0x1bc,0x1df,0x202})
        require(pool[offset]==0x31 && pool[offset+1]==0xc0 && pool[offset+5]==0x49,"unused PLL remains");
    if (id=="system") {
        auto &table=symbols.at('L');
        auto original=table.at("_navi23GoldenRegisterSettings")-base;
        load('L');load('G');
        require(ok(Library) && ok(Graphics) && libraryActive && routes==1,"engine start plan");
        require(!memcmp(a.data()+original,before.data()+original,16),"Navi 23 defaults changed");
        auto rows=reinterpret_cast<ChipRow *>(table.at("_DeviceCapabilityTbl"));
        unsigned matches=0;
        for(unsigned i=0;i<269;++i) if(rows[i].family==0x8f && rows[i].device==0x743f){
            require(rows[i].blocks==smallBlocks && rows[i].startValues==n24Golden &&
                n24Golden[1]==&graphicsStartValues && graphicsStartValues.values==navi24::startValues,"isolated settings");
            ++matches;
        }
        require(matches==1,"duplicate card rows");
        unsigned dma=0,gc=0;
        for(auto &block:smallBlocks) {
            if (!block.number) break;
            require(block.number!=VideoBlock && block.number!=PictureBlock,"unimplemented video engine");
            if (block.number==CopyBlock) dma+=unsigned(block.count);
            if (block.number==7) gc+=unsigned(block.count);
        }
        require(dma==1 && gc==1,"GC or copy engine count");
        auto &gtable=symbols.at('G');
        auto make=reinterpret_cast<uint8_t *>(gtable.at("__ZN32AMDRadeonX6000_AMDNavi23Hardware17allocateHWEnginesEv"));
        auto go=reinterpret_cast<uint8_t *>(gtable.at("__ZN26AMDRadeonX6000_AMDHardware14startHWEnginesEv"));
        auto get=reinterpret_cast<uint8_t *>(gtable.at("__ZN28AMDRadeonX6000_AMDRTHardware12getHWChannelE18_eAMD_CHANNEL_TYPE11SS_PRIORITYj"));
        require(make[0x4c]==0xb0 && make[0x4d]==1 && make[0x4e]==0xeb && make[0x4f]+0x50==0x93 &&
            n32(go+0x19)==1 && get[0x5b]==0x31 && get[0x5c]==0xf6 && get[0x5d]==0xff && get[0x5e]==0xc6,
            "copy queue select");
        IOService diagnostic;
        require(bindN24(&diagnostic),"bind for firmware reports");drain();
        auto delivered=[&](unsigned n){
            drain();
            require(diagnostic.properties.at("N24FirmwareCopies")==std::to_string(n),"firmware mask");
        };
        delivered(0);
        orgGetExternalFirmware=[](void *,void *,const char *)->uint32_t { return 19; };
        require(19==getExternalFirmware(nullptr,nullptr,nullptr),"fallback");
        const auto ticket=handoff;
        auto hand=[&](unsigned i){
            const auto &part=state.chip->security[i];
            Bytes mem(part.size+32,0x59);
            uint8_t *to=mem.data()+16;
            require(getExternalFirmware(nullptr,to,"other")==19,"non-target request");
            require(getExternalFirmware(nullptr,to,part.name)==0,"target request");
            require(!memcmp(to,part.data,part.size),"firmware copy");
            for(unsigned j=0;j<16;++j)require(mem[j]==0x59 && to[part.size+j]==0x59,"firmware canary");
        };
        hand(1);delivered(2);hand(1);delivered(2);
        hand(3);hand(2);delivered(14);hand(0);delivered(15);
        newLibrary();tell();delivered(0);
        uint8_t tmp=9;
        require(getExternalFirmware(nullptr,&tmp,state.chip->security[0].name)==19 && tmp==9,"inactive handoff");
        openLibrary();
        copiedN24(ticket,1);copiedN24(ticket,2);copiedN24(handoff,4);tell();delivered(0);
        const auto sameGeneration=handoff;
        for(unsigned i=0;i<4;++i)copiedN24(sameGeneration,i);
        delivered(15);
        unbindN24(&diagnostic);
        printf("PASS four guarded firmware copies and stale generations; library %u, graphics %u, display %u regions.\n",
               calls[0].written,calls[1].written,calls[2].written);
    }
    printf("PASS DCN303 real component bounds, two PLLs + DP, timing, GC and SDMA plan, restoration, %u refusals. Data only.\n",malformed);
    return 0;
}
