/* SPDX-License-Identifier: GPL-2.0-or-later
 * Private to N24Air. No changes to the regulatory domain or transmit power.
 * Return a decision for a single dwell, not authority to associate.
 */
#ifndef N24_SURVEY_H
#define N24_SURVEY_H
enum {N24_SKIP=0,N24_LISTEN=1,N24_PROBE=2};
enum {N24_SCAN_OPEN=1, N24_SCAN_VISIT=2, N24_SCAN_RX=4,
      N24_SCAN_SKIP=8, N24_SCAN_RESTART=16, N24_SCAN_HAL=32, N24_SCAN_PEER=64};
static inline unsigned n24_survey(unsigned channel,unsigned center,int disabled,
                                  int noIR,int radar,int noOFDM) {
    if (disabled || noOFDM || !channel) return N24_SKIP;
    if (channel<=13) {
        if (center!=2407+channel*5) return N24_SKIP;
        if (channel>11) return N24_LISTEN;
    } else {
        int low=channel>=36 && channel<=64 && !(channel%4);
        int mid=channel>=100 && channel<=144 && !(channel%4);
        int high=channel>=149 && channel<=165 && !((channel-149)%4);
        if (!(low || mid || high) || center!=5000+channel*5) return N24_SKIP;
        if (channel>=52 && channel<=144) return N24_LISTEN;
    }
    return noIR || radar ? N24_LISTEN : N24_PROBE;
}
static inline unsigned n24_dwell(unsigned mode,int active) {
    if (mode==N24_SKIP) return 32;
    /* Keep a full default beacon period even if a probe goes unanswered. */
    return mode==N24_LISTEN || !active ? 142 : 112;
}
static inline int n24_continue(int scanning,int enabled,int timer,int bss) {
    return scanning && enabled && timer && bss;
}
#endif
