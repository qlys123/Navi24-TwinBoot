/* SPDX-License-Identifier: GPL-2.0-or-later
 * N24Air 2026-12-30: serialize power transitions with join, TX and watchdog.
 * The IOPM callback schedules a single retained work item per transition.
 */
static IOReturn n24SetPower(OSObject *owner, void *kind, void *, void *, void *)
{
    auto *device=OSDynamicCast(N24AirController,owner);
    if (!device || !kind) return kIOReturnBadArgument;
    if (!device->airReady || device->isInactive()) return kIOReturnNotReady;
    const UInt32 state=*static_cast<UInt32 *>(kind);
    if (state==kPowerStateOff) device->setPowerStateOff();
    else device->setPowerStateOn();
    return kIOReturnSuccess;
}

static void n24Deferred(thread_call_param_t source,thread_call_param_t target)
{
    auto *device=static_cast<N24AirController *>(source);
    UInt32 state=target ? kPowerStateOn : kPowerStateOff;
    if (device->airLoop) device->airLoop->runAction(n24SetPower,device,&state);
    device->acknowledgeSetPowerState();
    device->release();
}

IOReturn N24AirController::setPowerState(unsigned long next,IOService *)
{
    if (next>=kPowerStateCount || next==pmPowerState) return IOPMAckImplied;
    if (!airReady || !powerOnThreadCall) {
        pmPowerState=(UInt32)next;
        airAsleep=next==kPowerStateOff;
        return IOPMAckImplied;
    }
    retain();
    if (thread_call_enter1(powerOnThreadCall,next ? (void *)this : nullptr)) release();
    return 20000000;
}

IOReturn N24AirController::registerWithPolicyMaker(IOService *policy)
{
    if (!policy) return kIOReturnBadArgument;
    pmPolicyMaker=policy;
    powerOnThreadCall=thread_call_allocate_with_options(n24Deferred,this,THREAD_CALL_PRIORITY_KERNEL,THREAD_CALL_OPTIONS_ONCE);
    if (!powerOnThreadCall) return kIOReturnNoMemory;
    return policy->registerPowerDriver(this,powerStateArray,kPowerStateCount);
}

void N24AirController::setPowerStateOff()
{
    pmPowerState=kPowerStateOff;
    airAsleep=true;
    if (airReady) {
        airResume=airEnabled || airResume;
        airPowerDown();
        airState(N24_SLEEP);
    }
}

void N24AirController::setPowerStateOn()
{
    pmPowerState=kPowerStateOn;
    airAsleep=false;
    if (airReady && airResume) {
        airResume=false;
        if (airPowerUp()!=kIOReturnSuccess) airState(N24_FAULT);
    } else if (airReady) airState(airEnabled ? N24_IDLE : N24_OFF);
}

IOReturn N24AirController::setWakeOnMagicPacket(bool enabled)
{
    return enabled ? kIOReturnUnsupported : kIOReturnSuccess;
}

void N24AirController::unregistPM()
{
    if (powerOnThreadCall) {
        if (thread_call_cancel(powerOnThreadCall)) {
            acknowledgeSetPowerState();
            release();
        }
    }
    pmPolicyMaker=nullptr;
}
