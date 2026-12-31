/* SPDX-License-Identifier: GPL-2.0-or-later
 * In SCAN -> SCAN net80211 has already removed this channel from ic_chan_scan.
 * Skips must advance the dwell timer without dispatching a management request
 * on the previous channel. The outer begin_scan call must never re-arm it.
 */
const bool visit=state==IEEE80211_S_SCAN && previous==IEEE80211_S_SCAN;
unsigned step=N24_SKIP;
bool holdProbe=false;
if (visit) {
    if (!node || !node->ni_chan || node->ni_chan==IEEE80211_CHAN_ANYC ||
        !owner->scanDwellTimer) {
        owner->n24Flags|=N24_SCAN_HAL;
        return EINVAL;
    }
    const uint16_t channel=ieee80211_chan2ieee(ic,node->ni_chan);
    step=n24Visit(&owner->linuxContext,channel);
    if (step==N24_SKIP) {
        owner->n24Flags|=N24_SCAN_SKIP;
        owner->scanDwellTimer->setTimeoutMS(n24_dwell(step,0));
        return 0;
    }
    __sync_fetch_and_add(&owner->scanChannelCount,1);
    owner->n24Flags|=N24_SCAN_VISIT;
    holdProbe=step==N24_LISTEN && !!(ic->ic_flags&IEEE80211_F_ASCAN);
}
