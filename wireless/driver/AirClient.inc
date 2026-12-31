/* SPDX-License-Identifier: GPL-2.0-or-later
 * Only two fixed-size calls. Only the opening task of the active GUI session
 * can start the chooser and read its own result. No I/O map or arbitrary keys.
 */
class N24NearbyClient : public IOUserClient {
    OSDeclareDefaultStructors(N24NearbyClient)
    N24AirController *device=nullptr;
    task_t origin=nullptr;
    unsigned ticket=0;
public:
    bool prepare(task_t task,void *security,UInt32 type,N24AirController *parent) {
        if (!IOUserClient::initWithTask(task,security,type,nullptr)) return false;
        if (!setProperty("IOUserClientDefaultLocking",kOSBooleanTrue) ||
            !setProperty("IOUserClientDefaultLockingSetProperties",kOSBooleanTrue) ||
            !setProperty("IOUserClientDefaultLockingSingleThreadExternalMethod",kOSBooleanTrue)) return false;
        origin=task;
        device=parent;device->retain();
        return true;
    }
    IOReturn setProperties(OSObject *) override { return kIOReturnUnsupported; }
    IOReturn externalMethod(uint32_t selector,IOExternalMethodArguments *a,
        IOExternalMethodDispatch *,OSObject *,void *) override {
        if (!device || !device->airLoop || isInactive()) return kIOReturnNotReady;
        if (current_task()!=origin ||
            clientHasPrivilege(current_task(),"consolesession")!=kIOReturnSuccess)
            return kIOReturnNotPrivileged;
        if (!a || selector>N24_READ || a->asyncWakePort || a->asyncReferenceCount ||
            a->scalarInputCount || a->scalarOutputCount || a->structureInputSize ||
            a->structureInputDescriptor || a->structureOutputDescriptor ||
            !a->structureOutput || a->structureOutputSize!=sizeof(N24Nearby))
            return kIOReturnBadArgument;
        bzero(a->structureOutput,sizeof(N24Nearby));
        auto result=device->airLoop->runAction(n24Browse,device,&ticket,a->structureOutput,
                                               selector==N24_FIND ? this : nullptr);
        if (result!=kIOReturnSuccess) {
            n24_wipe(a->structureOutput,sizeof(N24Nearby)); a->structureOutputSize=0;
        }
        return result;
    }
    IOReturn clientClose() override {
        if (device && device->airLoop)
            device->airLoop->runAction(n24Browse,device,&ticket);
        if (!isInactive()) terminate();
        return kIOReturnSuccess;
    }
    void free() override {
        OSSafeReleaseNULL(device);
        IOUserClient::free();
    }
};
OSDefineMetaClassAndStructors(N24NearbyClient, IOUserClient)
IOReturn N24AirController::newUserClient(task_t task,void *security,UInt32 type,
    OSDictionary *properties,IOUserClient **handler) {
    if (type!=N24_PICK_TYPE) return super::newUserClient(task,security,type,properties,handler);
    if (!handler) return kIOReturnBadArgument;
    *handler=nullptr;
    if (!task || task!=current_task() ||
        IOUserClient::clientHasPrivilege(task,"consolesession")!=kIOReturnSuccess)
        return kIOReturnNotPrivileged;
    if (!airLoop || isInactive()) return kIOReturnNotReady;
    auto *client=new N24NearbyClient;
    if (!client) return kIOReturnNoMemory;
    if (!client->prepare(task,security,type,this) || !client->attach(this)) {
        client->release();
        return kIOReturnError;
    }
    if (!client->start(this)) {
        client->detach(this);
        client->release();
        return kIOReturnNotReady;
    }
    *handler=client;
    return kIOReturnSuccess;
}
