/* SPDX-License-Identifier: GPL-2.0-or-later
 * One instance for each RTL8922A. Accessed only by serialized BTC callbacks.
 * Do not invent BT ON, service, link, profile or mailbox bits. A zero-only
 * scoreboard can keep the normal hardware grants instead of WLAN exclusive.
 */
#ifndef N24_AIR_COEX_H
#define N24_AIR_COEX_H
enum n24_coex_mode {
    N24_SPLIT_DISABLED=0, N24_SPLIT_PENDING=1, N24_SPLIT_GRANT=2,
    N24_SPLIT_NATIVE=3, N24_SPLIT_INVALID=4, N24_SPLIT_SEPARATE=5
};
struct n24_coex {
    unsigned char requested, known, mode;
};
static inline void n24_coex_start(struct n24_coex *p, int chip,
                                  int normal, int knownRfe, int shared) {
    /* Preserve the binding across a radio restart, never observations. */
    p->known=0;
    p->mode=N24_SPLIT_DISABLED;
    if (!p->requested || !chip || !normal || !knownRfe) return;
    p->mode=shared ? N24_SPLIT_PENDING : N24_SPLIT_SEPARATE;
}
static inline int n24_coex_sample(struct n24_coex *p,unsigned value) {
    if (p->mode==N24_SPLIT_DISABLED || p->mode==N24_SPLIT_SEPARATE) return 0;
    unsigned was=p->mode;
    if (value==~0u) p->mode=N24_SPLIT_INVALID;
    else {
        if (value) p->known=1;
        p->mode=p->known ? N24_SPLIT_NATIVE : N24_SPLIT_GRANT;
    }
    return was!=p->mode;
}
static inline int n24_coex_exclusive(const struct n24_coex *p,int enabled,int other) {
    return !enabled && !other && p->mode!=N24_SPLIT_GRANT;
}
#endif
