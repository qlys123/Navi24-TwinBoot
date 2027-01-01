// SPDX-License-Identifier: GPL-3.0-only
// RealtekBTPatcher 1.0.3 checks the RealtekFirmwareLoaded device property.
// It means a running Realtek controller, not necessarily an upload by us.
// Keep the separate firmware-upload flag and version metadata cold-only.
    unsigned stage=m_pBtRealtek ? m_pBtRealtek->n24Stage() : unsigned(N24BT::Open);
    const bool cold=isSucceed && stage==N24BT::Verified;
    const bool warm=isSucceed && stage==N24BT::Resident;
    const bool live=(cold || warm) && !m_pDevice->isInactive();
    m_pDevice->setProperty("N24BTStage",uint64_t(stage),32);
    m_pDevice->setProperty("N24BTResult",live?(warm?"resident":"verified"):"unconfirmed");
    bool handed=false;
    if (live) {
        // Do not change the USB Product Name, transport or device address.
        if (version_major>=21) m_pDevice->setName("Bluetooth USB Host Controller");
        if (cold) m_pDevice->setProperty("FirmwareLoaded",kOSBooleanTrue);
        if (!m_pDevice->isInactive() && m_pDevice->setProperty("RealtekFirmwareLoaded",kOSBooleanTrue)) {
            handed=m_pDevice->getProperty("RealtekFirmwareLoaded")==kOSBooleanTrue &&
                !m_pDevice->isInactive();
        }
    }
    m_pDevice->setProperty("N24BTHandoff",uint64_t(handed),32);
    if (!cold || !live) return;
