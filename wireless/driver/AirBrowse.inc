/* SPDX-License-Identifier: GPL-2.0-or-later
 * Run on the network controller's workloop. The client gets a short-lived
 * view of compatible personal networks only while the interface is idle.
 */
static void n24Found(void *output, struct ieee80211_node *node) {
    if (!node || node->ni_inact || !(node->ni_capinfo&IEEE80211_CAPINFO_ESS) ||
        !(node->ni_capinfo&IEEE80211_CAPINFO_PRIVACY) ||
        !(node->ni_rsnprotos&IEEE80211_PROTO_RSN) ||
        !(node->ni_rsnciphers&IEEE80211_CIPHER_CCMP)) return;
    unsigned security=0;
    if (node->ni_rsnakms&(IEEE80211_AKM_PSK|IEEE80211_AKM_SHA256_PSK)) security|=N24_PERSONAL;
    if (node->ni_rsnakms&IEEE80211_AKM_SAE) security|=N24_PERSONAL3;
    n24_rank(static_cast<N24Ranking *>(output),node->ni_essid,node->ni_esslen,security,node->ni_rssi);
}
void N24AirController::airEndBrowse() {
    if (!airListing) return;
    airListing=false;
    auto *ic=fHalService->get80211Controller();
    if (!airWanted && ic->ic_state==IEEE80211_S_SCAN)
        ieee80211_new_state(ic,IEEE80211_S_INIT,-1);
    if (!airWanted && !airAsleep && airEnabled) airState(N24_IDLE);
}
static IOReturn n24Browse(OSObject *owner,void *ticketArg,void *viewArg,void *start,void *) {
    auto *device=OSDynamicCast(N24AirController,owner);
    auto *ticket=static_cast<unsigned *>(ticketArg);
    auto *view=static_cast<N24Nearby *>(viewArg);
    if (!device || !ticket || !device->airReady || device->isInactive() ||
        !device->fHalService || !device->airEnabled || device->airAsleep) return kIOReturnNotReady;
    if (device->airWanted) return kIOReturnBusy;
    auto *ic=device->fHalService->get80211Controller();
    if (!ic || !ic->ic_bss || !(ic->ic_if.if_flags&IFF_RUNNING) ||
        !ic->ic_media.ifm_cur) return kIOReturnNotReady;
    if (!view) {
        if (*ticket && *ticket==device->airTicket) device->airEndBrowse();
        *ticket=0;
        return kIOReturnSuccess;
    }
    view->api=N24_API;
    view->status=N24_CHOOSE_BUSY;
    if (start) {
        if (*ticket || device->airListing || ic->ic_state!=IEEE80211_S_INIT || ic->ic_des_esslen)
            return kIOReturnBusy;
        ic->ic_flags|=IEEE80211_F_AUTO_JOIN;
        if (!++device->airTicket) ++device->airTicket;
        *ticket=device->airTicket;
        device->airListing=true;
        device->airBrowseTicks=0;
        device->airState(N24_PICKING);
        ieee80211_new_state(ic,IEEE80211_S_SCAN,-1);
        if (ic->ic_state!=IEEE80211_S_SCAN) {
            device->airEndBrowse();*ticket=0;
            return kIOReturnNotReady;
        }
        return kIOReturnSuccess;
    }
    if (!*ticket || !device->airListing || *ticket!=device->airTicket) return kIOReturnNotReady;
    if (ic->ic_state!=IEEE80211_S_SCAN) {
        device->airEndBrowse();*ticket=0;
        return kIOReturnNotReady;
    }
    if (!ic->ic_scan_count && device->airBrowseTicks<6) return kIOReturnSuccess;
    view->status=ic->ic_scan_count ? N24_CHOOSE_DONE : N24_CHOOSE_PARTIAL;
    N24Ranking rank={view,{}};
    ieee80211_iterate_nodes(ic,n24Found,&rank);
    // A first empty sweep may be followed by a passive sweep. Allow this
    // only for a foreground chooser with a live ticket, never while joined.
    if (!view->count && ic->ic_scan_count<2 && device->airBrowseTicks<11) {
        view->status=N24_CHOOSE_BUSY;
        return kIOReturnSuccess;
    }
    device->airEndBrowse();*ticket=0;
    return kIOReturnSuccess;
}
