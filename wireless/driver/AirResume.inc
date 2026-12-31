/* SPDX-License-Identifier: GPL-2.0-or-later
 * Restart the net80211 queues first. Only wake the macOS output thread
 * when the HAL has room after draining management and accepted data. */
void RTWCore89::resumeTransmit(void *opaque)
{
    auto *owner=static_cast<RTWCore89 *>(opaque);
    if (!owner || !(owner->sc.sc_flags&RTW89_FLAG_ENABLED)) return;
    auto *ic=&owner->sc.sc_ic;
    auto *ifp=&ic->ic_if;
    if (!(ifp->if_flags&IFF_RUNNING) || !ifq_is_oactive(&ifp->if_snd) ||
        !rtw89LinuxTxAvailable(&owner->linuxContext)) return;
    ifq_clr_oactive(&ifp->if_snd);
    start(ifp);
#ifdef __PRIVATE_SPI__
    if (!ifq_is_oactive(&ifp->if_snd) && ifp->iface &&
        ic->ic_state==IEEE80211_S_RUN && ic->ic_bss && ic->ic_bss->ni_port_valid)
        ifp->iface->signalOutputThread();
#endif
}
