/* SPDX-License-Identifier: GPL-2.0-or-later
 * Called only by RTWCore89::watchdog with an enabled station.
 * Service the existing net80211 management timer during association.
 * Retry a missed transmit completion only after capacity becomes available.
 */
if (sc->sc_flags&RTW89_FLAG_ENABLED) {
    auto *ic=&sc->sc_ic;
    if (ic->ic_bss && ic->ic_des_esslen && ic->ic_mgt_timer &&
        !(ic->ic_flags&IEEE80211_F_AUTO_JOIN) &&
        (ic->ic_state==IEEE80211_S_AUTH || ic->ic_state==IEEE80211_S_ASSOC))
        ieee80211_watchdog(ifp);
    if (ifq_is_oactive(&ifp->if_snd)) resumeTransmit(owner);
}
