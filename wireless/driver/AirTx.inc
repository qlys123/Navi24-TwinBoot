/* SPDX-License-Identifier: GPL-2.0-or-later
 * IONetworkInterface pull mode. outputStart runs on the same work loop as
 * completion and power events. Limit each run so control traffic can run.
 */
#ifdef __PRIVATE_SPI__
IOReturn N24AirController::outputStart(IONetworkInterface *interface, IOOptionBits)
{
    if (!interface || interface!=fNetIf || !airReady || !airEnabled || airAsleep || !fHalService)
        return kIOReturnNoResources;
    auto *ic=fHalService->get80211Controller();
    if (!ic || !ic->ic_bss || !ic->ic_bss->ni_port_valid || ic->ic_state!=IEEE80211_S_RUN ||
        !ic->ic_if.if_snd.queue || !ic->ic_if.if_start)
        return kIOReturnNoResources;
    for (unsigned n=0;n<32;n++) {
        if (ifq_is_oactive(&ic->ic_if.if_snd)) return kIOReturnNoResources;
        mbuf_t packet=nullptr;
        if (interface->dequeueOutputPackets(1,&packet)!=kIOReturnSuccess || !packet) break;
        // The queue owns an accepted mbuf. A malformed packet is an isolated
        // drop and must not leave the output thread waiting for a completion.
        outputPacket(packet,nullptr);
    }
    return ifq_is_oactive(&ic->ic_if.if_snd) ? kIOReturnNoResources : kIOReturnSuccess;
}
#endif

UInt32 N24AirController::outputPacket(mbuf_t packet,void *)
{
    if (!packet || mbuf_type(packet)==MBUF_TYPE_FREE) return kIOReturnOutputDropped;
    auto *ic=airReady && airEnabled && !airAsleep && fHalService ?
        fHalService->get80211Controller() : nullptr;
    if (!ic || !(mbuf_flags(packet)&MBUF_PKTHDR) || mbuf_pkthdr_len(packet)<14 ||
        ic->ic_state!=IEEE80211_S_RUN || !ic->ic_bss || !ic->ic_bss->ni_port_valid ||
        !ic->ic_if.if_start || !ic->ic_if.if_snd.queue ||
        !ic->ic_if.if_snd.queue->lockEnqueue(packet)) {
        freePacket(packet);
        return kIOReturnOutputDropped;
    }
    (*ic->ic_if.if_start)(&ic->ic_if);
    return kIOReturnOutputSuccess;
}
