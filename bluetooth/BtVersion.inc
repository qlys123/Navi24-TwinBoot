// SPDX-License-Identifier: GPL-3.0-only
// Only a matching ROM enters the uploader. Already responsive controllers
// get read-only liveness checks, never a reset, vendor command or download.
static bool n24Same(const HciRpReadLocalVersion &a,const HciRpReadLocalVersion &b) {
    return !a.status && !b.status && a.lmp_subver==b.lmp_subver &&
        a.hci_rev==b.hci_rev && a.hci_ver==b.hci_ver && a.lmp_ver==b.lmp_ver &&
        a.manufacturer==b.manufacturer;
}
bool BtRealtek::n24Version(bool after)
{
    using namespace N24BT;
    m_n24Stage=after ? Confirm : Version;
    HciRpReadLocalVersion previous={};
    bool candidate=false;
    return waitVersion([this,after,&previous,&candidate]() -> int {
        HciRpReadLocalVersion v {};
        if (!readLocalVersion(&v)) return m_n24Stop ? -1 : 0;
        const auto sub=le16_to_cpu(v.lmp_subver);
        const auto rev=le16_to_cpu(v.hci_rev);
        const auto manufacturer=le16_to_cpu(v.manufacturer);
        if (manufacturer!=0x005d || v.lmp_ver<0x0c || v.lmp_ver>0x10) {
            m_n24Stage=Other; return -1;
        }
        if (after) {
            if (manufacturer!=m_n24Vendor) return -1;
            if (rom(sub,rev,v.hci_ver)) return candidate ? -1 : 0;
            if (!residentCandidate(sub,rev,v.hci_ver)) return -1;
        } else if (rom(sub,rev,v.hci_ver)) {
            if (candidate || v.lmp_ver!=0x0c) { m_n24Stage=Other;return -1; }
            m_icInfo=matchIC(sub,rev,v.hci_ver,HCI_USB,0);
            m_n24Vendor=manufacturer;
            return m_icInfo ? 1 : -1;
        } else if (!residentCandidate(sub,rev,v.hci_ver)) {
            m_n24Stage=Other;return -1;
        } else m_n24Stage=CheckRunning;
        if (!candidate) { previous=v; candidate=true; return 0; }
        if (!n24Same(previous,v)) return -1;
        if (after) { m_n24Stage=Verified;return 1; }
        // Read Buffer Size, BR/EDR. No local address or pairing data.
        uint8_t payload[8]={};
        uint32_t len=0;
        if (!sendHCISyncCmdComplete(0x1005,nullptr,0,payload,sizeof(payload),&len,HCI_CMD_TIMEOUT) ||
            !buffers(payload,len)) return -1;
        // The companion uses the Realtek marker to decide which USB pipes
        // it may manage. Confirm a live dual-mode function before publishing.
        uint8_t features[9]={};
        len=0;
        if (!sendHCISyncCmdComplete(0x1003,nullptr,0,features,sizeof(features),&len,HCI_CMD_TIMEOUT) ||
            !dualMode(features,len)) return -1;
        m_n24Stage=Resident;
        return 1;
    },[](unsigned ms){ IOSleep(ms); },after);
}
