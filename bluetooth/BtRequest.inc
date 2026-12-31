// SPDX-License-Identifier: GPL-3.0-only
// Choose the target of the class request once, before any HCI transaction.
bool USBDeviceController::n24ChooseRequest()
{
    if (!m_pDevice || !m_pInterface) return false;
    auto d=m_pDevice->getDeviceDescriptor();
    auto cfg=m_pInterface->getConfigurationDescriptor();
    auto primary=m_pInterface->getInterfaceDescriptor();
    if (!d || !cfg || !primary || !N24BT::hci(primary->bInterfaceClass,
        primary->bInterfaceSubClass,primary->bInterfaceProtocol,primary->bAlternateSetting)) return false;
    const StandardUSB::InterfaceDescriptor *it=nullptr;
    bool other=false;
    unsigned hosts=0;
    while ((it=StandardUSB::getNextInterfaceDescriptor(cfg,it))) {
        if (it->bAlternateSetting) continue;
        if (!N24BT::hci(it->bInterfaceClass,it->bInterfaceSubClass,it->bInterfaceProtocol,0))
            other=true;
        else if (interfaceHasInterruptInEndpoint(cfg,it)) {
            if (it->bInterfaceNumber!=primary->bInterfaceNumber) return false;
            ++hosts;
        }
    }
    if (hosts!=1) return false;
    m_n24Recipient=N24BT::composite(d->bDeviceClass,d->bDeviceSubClass,
        d->bDeviceProtocol,primary->bInterfaceNumber,other);
    m_n24Index=m_n24Recipient?primary->bInterfaceNumber:0;
    return true;
}
