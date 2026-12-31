// SPDX-License-Identifier: BSD-3-Clause
// The IORegistry retains every accepted collection. Release the local owner
// on all exits. Never set the rearm bit before *both* property writes succeed.
static void n24Report(unsigned stage) {
    auto self=ADDPR(selfInstance);
    if (self) self->setProperty("N24AudioState",(unsigned long long)stage,32);
}
static bool n24Store(IORegistryEntry *dev, OSDictionary *dict) {
    const OSObject *record=dict;
    auto entries=OSArray::withObjects(&record,1);
    if (!entries) return false;
    bool ok=dev->setProperty("HDAConfigDefault",entries);
    entries->release();
    return ok;
}
static unsigned n24Pins(IORegistryEntry *device,IOService *codec,
                        OSDictionary *record,uint32_t layout) {
    using namespace n24audio;
    if (!device || !codec || !record || !layout) return Unsupported;
    auto boot=OSDynamicCast(OSData,record->getObject("ConfigData"));
    auto wake=OSDynamicCast(OSData,record->getObject("WakeConfigData"));
    auto rearm=OSDynamicCast(OSBoolean,record->getObject("WakeVerbReinit"));
    if (!sizes(boot ? boot->getLength() : 0,wake ? wake->getLength() : 0,
               rearm && rearm->getValue())) return Unsupported;
    auto first=record->copyCollection();
    auto cold=OSDynamicCast(OSDictionary,first);
    auto number=OSNumber::withNumber(layout,32);
    bool ok=number && cold && cold->setObject("LayoutID",number);
    OSSafeReleaseNULL(number);
    auto second=(ok && wake) ? cold->copyCollection() : nullptr;
    auto hot=OSDynamicCast(OSDictionary,second);
    if (ok && wake) {
        ok=hot && hot->setObject("BootConfigData",boot) && hot->setObject("ConfigData",wake);
        if (ok) hot->removeObject("WakeConfigData");
    }
    unsigned status=SetFailed;
    if (ok && codec->setProperty("alc-sleep-status",kOSBooleanFalse) &&
        codec->setProperty("alc-pinconfig-status",kOSBooleanFalse) &&
        n24Store(device,cold)) {
        status=BootPins;
        // If both roles are the same object the wake data would immediately
        // overwrite the boot payload, so keep the boot mapping in this case.
        if (wake && device!=codec) {
            if (n24Store(codec,hot) && codec->setProperty("alc-pinconfig-status",kOSBooleanTrue))
                status=WakePins;
            else status=SetFailed;
        }
    }
    OSSafeReleaseNULL(second);
    OSSafeReleaseNULL(first);
    return status;
}
