/* SPDX-License-Identifier: GPL-2.0-or-later
 * Keep a whole variable-length header at the front before any header user.
 * The mbuf KPI consumes the old chain on failure. Never release it twice.
 */
#ifndef N24_AIR_HEAD_HPP
#define N24_AIR_HEAD_HPP
#include "AirFrame.h"
static inline bool n24_tx_ready(mbuf_t &m)
{
    if (!m) return false;
    const size_t n=mbuf_pkthdr_len(m), first=mbuf_len(m);
    if (n<24 || n>4096 || first>n || (first<n && !mbuf_next(m))) return false;
    uint8_t fc[2];
    auto *front=static_cast<const uint8_t *>(mbuf_data(m));
    if (first<2) {
        if (mbuf_copydata(m,0,sizeof(fc),fc)) return false;
        front=fc;
    }
    const size_t need=n24_tx_header(front,n);
    if (!need) return false;
    if (first>=need) return true;
    if (mbuf_pullup(&m,need)) {
        m=nullptr;
        return false;
    }
    return m && mbuf_pkthdr_len(m)==n && mbuf_len(m)>=need && mbuf_len(m)<=n &&
        n24_tx_header(static_cast<const uint8_t *>(mbuf_data(m)),n)==need;
}
#endif
