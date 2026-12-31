// SPDX-License-Identifier: BSD-3-Clause
// Match the physical device again at macOS startup. A portable EFI may have
// moved to another computer since it was prepared on Windows.
static void look(void *, KernelPatcher &) {
    unsigned outcome=NoInventory;
    state.card="GPU inventory unavailable";
    auto info=DeviceInfo::create();
    IOService *gpu=nullptr;
    if (info) {
        if (info->videoBuiltin || info->videoExternal.size()>1) {
            state.card="more than one GPU or integrated display";
            outcome=Multiple;
        } else {
            state.card="expected one 1002:743F";
            outcome=Other;
            if (info->videoExternal.size()==1) {
                auto &dev=info->videoExternal[0];
                if (dev.video && dev.vendor==WIOKit::VendorID::ATIAMD &&
                    WIOKit::readPCIConfigValue(dev.video,WIOKit::kIOPCIConfigVendorID)==0x1002 &&
                    WIOKit::readPCIConfigValue(dev.video,WIOKit::kIOPCIConfigDeviceID)==0x743f) {
                    auto revision=WIOKit::readPCIConfigValue(dev.video,WIOKit::kIOPCIConfigRevisionID);
                    gpu=OSDynamicCast(IOService,dev.video);
                    if (gpu && revision<=255) {
                        state.chip=&chips[0];
                        state.card=state.chip->name;
                        state.device=0x743f;
                        state.board=revision;
                        outcome=Single;
                        if (!gpu->setProperty("HackbookRadeon",kOSBooleanTrue)) {
                            outcome=NoMarker;
                            state.card="device publication failed";
                            state.chip=nullptr;
                        }
                    }
                }
            }
        }
    }
    if (outcome!=Single) {
        for (unsigned i=0;i<Kexts;++i) {
            kexts[i].switchOff();
            state.kexts[i]="not needed";
        }
    }
    __atomic_store_n(&selected,outcome,__ATOMIC_RELEASE);
    if (outcome==Single) gpu->registerService();
    if (info) DeviceInfo::deleter(info);
    LOG("card: %s %x",state.card,state.device);
    tell();
}
