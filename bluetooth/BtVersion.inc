// SPDX-License-Identifier: GPL-3.0-only
// Distinguish a delayed read from a valid answer for a different chip.
// A wait can only repeat Read Local Version. Never replay firmware chunks.
bool BtRealtek::n24Version(bool after)
{
    return N24BT::waitVersion([this,after]() -> int {
        HciRpReadLocalVersion v {};
        if (!readLocalVersion(&v)) return 0;
        const auto sub=le16_to_cpu(v.lmp_subver);
        const auto rev=le16_to_cpu(v.hci_rev);
        if (after) {
            if (N24BT::rom(sub,rev,v.hci_ver)) return 0;
            if (le16_to_cpu(v.manufacturer)!=m_n24Vendor) return -1;
            return N24BT::started(sub,rev,v.hci_ver) ? 1 : -1;
        }
        if (!N24BT::rom(sub,rev,v.hci_ver)) return -1;
        m_icInfo=matchIC(sub,rev,v.hci_ver,HCI_USB,0);
        m_n24Vendor=le16_to_cpu(v.manufacturer);
        return m_icInfo ? 1 : -1;
    },[](unsigned ms){ IOSleep(ms); });
}
