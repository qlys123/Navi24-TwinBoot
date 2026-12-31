// SPDX-License-Identifier: GPL-3.0-only
// N24BT adaptations to the 1.0.3 USB transport, 2026-12-31.
// Select the configuration advertising the HCI interface. Never reconfigure
// a composite device if another driver has already published interfaces.
const StandardUSB::ConfigurationDescriptor *USBDeviceController::selectHCI(IOUSBHostDevice *dev)
{
    auto d=dev ? dev->getDeviceDescriptor() : nullptr;
    if (!d || !N24BT::target(USBToHost16(d->idVendor),USBToHost16(d->idProduct))) return nullptr;
    for (unsigned i=0; i<d->bNumConfigurations; ++i) {
        auto cfg=dev->getConfigurationDescriptor((uint8_t)i);
        if (!cfg || !cfg->bConfigurationValue) continue;
        const StandardUSB::InterfaceDescriptor *it=nullptr;
        while ((it=StandardUSB::getNextInterfaceDescriptor(cfg,it))) {
            if (N24BT::hci(it->bInterfaceClass,it->bInterfaceSubClass,it->bInterfaceProtocol,it->bAlternateSetting)
                && interfaceHasInterruptInEndpoint(cfg,it)) return cfg;
        }
    }
    return nullptr;
}
bool USBDeviceController::hasBluetoothHCIInterface(IOUSBHostDevice *dev)
{
    return selectHCI(dev)!=nullptr;
}
bool USBDeviceController::initConfiguration()
{
    auto cfg=selectHCI(m_pDevice);
    if (!cfg || m_pDevice->isInactive()) return false;
    auto children=m_pDevice->getChildIterator(gIOServicePlane);
    if (!children) return false;
    bool published=false;
    while (auto obj=children->getNextObject()) {
        if (OSDynamicCast(IOUSBHostInterface,obj)) { published=true;break; }
    }
    children->release();
    if (published) return true;
    return m_pDevice->setConfiguration(cfg->bConfigurationValue)==kIOReturnSuccess;
}
bool USBDeviceController::findInterface()
{
    return N24BT::waitInterface([this]() -> int {
        if (!m_pDevice || m_pDevice->isInactive() || !m_pClient) return -1;
        OSIterator *children=m_pDevice->getChildIterator(gIOServicePlane);
        if (!children) return 0;
        IOUSBHostInterface *chosen=nullptr;
        while (auto obj=children->getNextObject()) {
            auto iface=OSDynamicCast(IOUSBHostInterface,obj);
            if (!iface || iface->isInactive()) continue;
            auto it=iface->getInterfaceDescriptor();
            auto cfg=iface->getConfigurationDescriptor();
            if (!it || !cfg ||
                !N24BT::hci(it->bInterfaceClass,it->bInterfaceSubClass,it->bInterfaceProtocol,it->bAlternateSetting) ||
                !interfaceHasInterruptInEndpoint(cfg,it)) continue;
            // Keep our own reference across iterator release, USB open and all teardown paths.
            iface->retain();
            chosen=iface;
            break;
        }
        children->release();
        if (!chosen) return 0;
        if (chosen->isInactive() || !chosen->open(m_pClient)) {
            chosen->release();
            return -1;
        }
        if (m_pDevice->isInactive() || chosen->isInactive()) {
            chosen->close(m_pClient);
            chosen->release();
            return -1;
        }
        m_pInterface=chosen;
        return 1;
    },[](unsigned ms){IOSleep(ms);});
}
