/* SPDX-License-Identifier: GPL-2.0-only
 * Work-loop-only watchdog. No delayed callback holding a stale controller
 * pointer across sleep or removal. Read a completed tally on the next tick.
 */
void N24Ether::timerActionRTL8125(IOTimerEventSource *timer)
{
    if (timer!=timerSource || !timer || !test_bit(__ENABLED,&stateFlags) ||
        powerState!=kPowerStateOn || !netif || !pciDevice || !pciDevice->isOpen(this) ||
        !linuxData.mmio_addr || isInactive()) return;
    auto *tp=&linuxData;
    bool up=test_bit(__LINK_UP,&stateFlags);
    auto state=n24Link.observe(RTL_R32(tp,PHYstatus),LinkStatus,up);
    if (state==N24Link::Refresh) {
        rtl812xCheckLinkStatus(tp);
    } else if (state==N24Link::Online) {
        if (!txHangCheck() && test_bit(__LINK_UP,&stateFlags) && statData && netStats && etherStats) {
            UInt32 status=RTL_R32(tp,CounterAddrLow);
            if (status!=~0u && !(status&CounterDump)) {
                if (n24Link.pending) statUpdateThread();
                rtl812xDumpTallyCounter(tp);
                n24Link.pending=true;
            }
        }
    }
    txDescDoneLast=txDescDoneCount;
    if (test_bit(__ENABLED,&stateFlags) && powerState==kPowerStateOn && !isInactive())
        timer->setTimeoutMS(1000);
}
