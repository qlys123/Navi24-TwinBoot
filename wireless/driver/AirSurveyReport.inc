/* SPDX-License-Identifier: GPL-2.0-or-later
 * Summary bits for this attempt, no SSID, BSSID, channel list or traffic.
 */
if (owner->n24Flags && __atomic_load_n(&owner->beaconProbeCount,__ATOMIC_RELAXED)!=owner->n24AtStart)
    owner->n24Flags|=N24_SCAN_RX;
if (owner->n24Flags!=owner->n24Published) {
    if (auto *sink=owner->getController()) {
        sink->setProperty("N24Survey",uint64_t(owner->n24Flags),32);
        owner->n24Published=owner->n24Flags;
    }
}
