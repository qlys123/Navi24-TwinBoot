/* SPDX-License-Identifier: GPL-2.0-or-later
 * The underlying SCAN -> SCAN handler will send a management probe only
 * during an active dwell. Preserve its other state changes on return.
 */
if (holdProbe) ic->ic_flags &= ~IEEE80211_F_ASCAN;
const int result=sc->sc_newstate(ic,state,arg);
if (holdProbe && ic->ic_state==IEEE80211_S_SCAN) ic->ic_flags |= IEEE80211_F_ASCAN;
