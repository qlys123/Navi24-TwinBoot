/* SPDX-License-Identifier: GPL-2.0-or-later
 * Bridge is the only layer that sees the live Linux channel flags. */
static unsigned n24BandRule(struct ieee80211_channel *c,unsigned id) {
    if (!c || c->hw_value!=id ||
        c->band!=(id<=13 ? NL80211_BAND_2GHZ : NL80211_BAND_5GHZ)) return N24_SKIP;
    return n24_survey(id,c->center_freq,c->flags&IEEE80211_CHAN_DISABLED,
        c->flags&IEEE80211_CHAN_NO_IR,c->flags&IEEE80211_CHAN_RADAR,
        c->flags&IEEE80211_CHAN_NO_OFDM);
}
unsigned n24Visit(Rtw89LinuxContext *ctx, unsigned id) {
    if (!ctx || !ctx->hardware || !ctx->vif || !ctx->scanning || id>165) return N24_SKIP;
    auto *hw=static_cast<struct ieee80211_hw *>(ctx->hardware);
    WiphyGuard guard(hw);
    if (!rtw88_is_scanning()) return N24_SKIP;
    struct ieee80211_channel *target=findChannel(hw,id);
    unsigned action=n24BandRule(target,id);
    if (action!=N24_SKIP) {
        hw->conf.chandef.chan=target;
        hw->conf.chandef.width=NL80211_CHAN_WIDTH_20;
        hw->conf.chandef.center_freq1=target->center_freq;
        hw->conf.chandef.center_freq2=0;
        rtw88_sw_scan_switch_channel(hw);
    }
    return action;
}
