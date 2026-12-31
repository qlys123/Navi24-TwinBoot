// SPDX-License-Identifier: BSD-3-Clause
static IOService *oldService,*replacement;
static void switchWhilePublishing(){
    assert(holds==1 && oldService->refs==1);
    unbindN24(oldService);
    assert(bindN24(replacement));
}
static int lifetime(){
    KernelPatcher fake;
    IOService gpu,other,a,b;
    failLock=true;assert(!initN24());failLock=false;
    failWorker=true;assert(!initN24());failWorker=false;
    assert(initN24() && bindN24(&a) && !bindN24(&b));
    drain();assert(a.properties.empty());
    gpu.number=other.number=0x743f;gpu.board=0xc1;
    for (unsigned i=0;i<9;++i){
        state=decltype(state){};selected=0;DeviceInfo::cards.clear();marker=true;
        for(auto &k:kexts)k.off=false;
        gpu.registered=false;gpu.properties.clear();gpu.board=0xc1;
        if (i!=0)DeviceInfo::cards.push_back({&gpu,0x1002});
        if (i==0)trialArgument=0x743f;
        if (i==1 || i==2 || i==3){
            other.number=i==3?0x7424:0x743f;
            DeviceInfo::cards.push_back({&other,i==2?0x8086u:0x1002u});
        }
        if (i==4)marker=false;
        if (i==5)DeviceInfo::cards[0].video=nullptr;
        if (i==6)gpu.board=0x100;
        if (i==7)DeviceInfo::cards[0].vendor=0x8086;
        look(nullptr,fake);drain();
        assert(!holds && !guard.held);
        if(i<8){
            assert(!state.chip && !gpu.registered && !other.registered && selected!=Single);
            assert(!gpu.properties.count("HackbookRadeon") && !enterN24(0,5,1));
            for (auto &k:kexts)assert(k.off);
        }else assert(selected==Single && gpu.registered);
    }
    assert(!enterN24(4,1,1)&&!enterN24(0,0,1)&&!enterN24(0,1,0));
    assert(enterN24(0,128,80)&&!enterN24(0,128,80));
    finishN24(0,"ready");assert(!enterN24(0,128,80));
    assert(enterN24(0,512,80));finishN24(0,"ready");
    assert(enterN24(1,64,48));finishN24(1,"ready");
    oldService=&a;replacement=&b;onWrite=switchWhilePublishing;drain();
    assert(b.properties.at("N24Ready")=="3" && b.properties.at("N24Repeated")=="2" &&
        !holds && !a.refs && !b.refs && !guard.held);
    unbindN24(&a);assert(report.service==&b);
    auto before=b.properties;
    tell();unbindN24(&b);drain();assert(before==b.properties && !holds && !guard.held);
    puts("PASS allocation failures, invalid PCI input, mixed and identical GPUs, marker refusal, duplicate and overlapping events, stop/rebind during publication and deferred work.");
    return 0;
}
