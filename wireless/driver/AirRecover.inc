/* SPDX-License-Identifier: GPL-2.0-or-later
 * The old dwell was cancelled before AUTH. A rejected peer/channel may
 * require resuming the previous software scan. Never restart after INIT,
 * while disabled, or once the upper layer has moved to another state.
 */
owner->n24Flags|=N24_SCAN_PEER;
if (n24_continue(ic->ic_state==IEEE80211_S_SCAN,
                 sc->sc_flags&RTW89_FLAG_ENABLED,owner->scanDwellTimer!=nullptr,
                 ic->ic_bss && ic->ic_bss->ni_chan &&
                 ic->ic_bss->ni_chan!=IEEE80211_CHAN_ANYC)) {
    rtw89LinuxScanBegin(&owner->linuxContext);
    if (rtw89LinuxIsScanning(&owner->linuxContext)) {
        sc->sc_flags|=RTW89_FLAG_SCANNING;
        owner->n24Flags|=N24_SCAN_RESTART;
        owner->scanDwellTimer->setTimeoutMS(160);
    } else {
        rtw89LinuxScanEnd(&owner->linuxContext);
        owner->n24Flags|=N24_SCAN_HAL;
    }
}
