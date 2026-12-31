/* SPDX-License-Identifier: GPL-2.0-or-later
 * N24Air 2026-12-30. Pair all acquisitions with a single unwind path.
 * The upstream RTW89 PCI transport and timeout work loop are singletons.
 */
#include <libkern/OSAtomic.h>
static volatile UInt32 n24Claimed;

// IONetworkController::start can ask for features before our HAL exists.
// RTWCore::supportedFeatures is a constant for this exact hardware family.
UInt32 N24AirController::getFeatures() const
{
    return kIONetworkFeatureMultiPages;
}

bool N24AirController::start(IOService *provider)
{
    if (!OSCompareAndSwap(0,1,&n24Claimed)) return false;
    if (!super::start(provider)) {
        OSSafeReleaseNULL(_fWorkloop);
        OSCompareAndSwap(1,0,&n24Claimed);
        return false;
    }
    airLoop=_fWorkloop;
    if (airLoop) airLoop->retain();
    pciNub=OSDynamicCast(IOPCIDevice,provider);
    if (!pciNub || !airSetup()) {
        stop(provider);
        return false;
    }
    airReady=true;
    setProperty(N24_ABI,(unsigned long long)N24_API,32);
    airState(N24_OFF);
    registerService();
    fNetIf->registerService();
    return true;
}

bool N24AirController::airSetup()
{
    if (!_fWorkloop || !getCommandGate()) return false;
    fHalService=createRealtekHal(pciNub);
    if (!fHalService) return false;
    if (!pciNub->open(this)) return false;
    airOpen=true;
    airMemory=pciNub->setMemoryEnable(true);
    airMaster=pciNub->setBusMasterEnable(true);
    // Let IOPCIFamily own MSI/MSI-X and PCI power capabilities.
    _fCommandGate=IOCommandGate::commandGate(this,&N24AirController::tsleepHandler);
    if (!_fCommandGate || _fWorkloop->addEventSource(_fCommandGate)!=kIOReturnSuccess)
        return false;
    airGateAdded=true;
    const IONetworkMedium *medium=nullptr;
    if (!createMediumTables(&medium) || !medium ||
        !setCurrentMedium(medium) || !setSelectedMedium(medium)) return false;
    if (!fHalService->initWithController(this,_fWorkloop,_fCommandGate)) return false;
    if (!fHalService->attach(pciNub)) return false;
    airAttached=true;
    auto *ic=fHalService->get80211Controller();
    ic->ic_flags |= IEEE80211_F_AUTO_JOIN;
    if (!attachInterface((IONetworkInterface **)&fNetIf,false) || !fNetIf) return false;
    watchdogTimer=IOTimerEventSource::timerEventSource(this,
        OSMemberFunctionCast(IOTimerEventSource::Action,this,&N24AirController::watchdogAction));
    if (!watchdogTimer || _fWorkloop->addEventSource(watchdogTimer)!=kIOReturnSuccess)
        return false;
    airTimerAdded=true;
    setLinkStatus(kIONetworkLinkValid);
    return true;
}

void N24AirController::watchdogAction(IOTimerEventSource *timer)
{
    if (!airReady || !airEnabled || airAsleep || timer!=watchdogTimer) return;
    auto *ifp=getIfp();
    if (ifp && ifp->if_watchdog) (*ifp->if_watchdog)(ifp);
    airTick();
    if (airReady && airEnabled && !airAsleep)
        timer->setTimeoutMS(kWatchDogTimerPeriod);
}

IOReturn N24AirController::airPowerUp()
{
    if (!airReady || !fNetIf || airAsleep) return kIOReturnNotReady;
    if (airEnabled) return kIOReturnSuccess;
    _fCommandGate->enable();
    IOReturn result=fHalService->enable(fNetIf);
    if (result!=kIOReturnSuccess) {
        airState(N24_FAULT);
        return result;
    }
    airEnabled=true;
    airWindow.airTicks=0;
    airWindow.stable=0;
    airState(airWanted ? N24_RECOVER : N24_IDLE);
    watchdogTimer->enable();
    watchdogTimer->setTimeoutMS(kWatchDogTimerPeriod);
    return kIOReturnSuccess;
}

void N24AirController::airPowerDown()
{
    airEndBrowse();
    if (!airEnabled) return;
    airEnabled=false;
    watchdogTimer->cancelTimeout();
    watchdogTimer->disable();
    fHalService->disable(fNetIf);
    setLinkStatus(kIONetworkLinkValid);
    airState(airAsleep ? N24_SLEEP : N24_OFF);
}

IOReturn N24AirController::enable(IONetworkInterface *netif)
{
    if (!airReady || !netif || netif!=fNetIf) return kIOReturnNotReady;
    if (airAsleep) { airResume=true; return kIOReturnSuccess; }
    return airPowerUp();
}

IOReturn N24AirController::disable(IONetworkInterface *netif)
{
    if (!netif || netif!=fNetIf) return kIOReturnNotReady;
    airResume=false;
    airPowerDown();
    return kIOReturnSuccess;
}

static IOReturn n24Quiesce(OSObject *owner,void *,void *,void *,void *)
{
    auto *device=OSDynamicCast(N24AirController,owner);
    if (!device) return kIOReturnBadArgument;
    device->airReady=false;
    device->airResume=false;
    if (device->airAttached) {
        device->airPowerDown();
        device->airForget();
    }
    return kIOReturnSuccess;
}

void N24AirController::stop(IOService *provider)
{
    if (airLoop) airLoop->runAction(n24Quiesce,this);
    if (watchdogTimer) {
        watchdogTimer->cancelTimeout();
        watchdogTimer->disable();
    }
    if (fNetIf) {
        ether_ifdetach(getIfp());
        detachInterface(fNetIf,true);
        OSSafeReleaseNULL(fNetIf);
    }
    if (airAttached) {
        fHalService->detach(pciNub);
        airAttached=false;
    }
    if (airOpen) {
        if (!pciNub->isInactive()) {
            if (!airMaster) pciNub->setBusMasterEnable(false);
            if (!airMemory) pciNub->setMemoryEnable(false);
        }
        pciNub->close(this);
        airOpen=false;
    }
    super::stop(provider);
    if (airTimerAdded) _fWorkloop->removeEventSource(watchdogTimer);
    airTimerAdded=false;
    OSSafeReleaseNULL(watchdogTimer);
    OSSafeReleaseNULL(fHalService);
    if (airGateAdded) _fWorkloop->removeEventSource(_fCommandGate);
    airGateAdded=false;
    OSSafeReleaseNULL(_fCommandGate);
    OSSafeReleaseNULL(_fWorkloop);
    unregistPM();
    pciNub=nullptr;
    OSCompareAndSwap(1,0,&n24Claimed);
}

void N24AirController::free()
{
    // Deferred power and picker callbacks retain their owner. The per-instance
    // loop stays valid even if a new controller has claimed the global HAL.
    if (powerOnThreadCall) {
        thread_call_free(powerOnThreadCall);
        powerOnThreadCall=nullptr;
    }
    OSSafeReleaseNULL(airLoop);
    super::free();
}
