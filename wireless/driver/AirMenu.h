/* SPDX-License-Identifier: GPL-2.0-or-later
 * Foreground, one-shot network chooser. No hardware or client identifiers.
 * No key material, prober information, frequencies or raw frame data.
 */
#ifndef N24_PICK_H
#define N24_PICK_H
#include "AirLink.h"
#define N24_PICK_TYPE 0x4e323450u
#define N24_PICK_COUNT 24
enum {N24_FIND=0,N24_READ=1};
enum {N24_CHOOSE_BUSY=1,N24_CHOOSE_DONE=2,N24_CHOOSE_PARTIAL=3};
enum {N24_PERSONAL=1,N24_PERSONAL3=2};
typedef struct {
    unsigned char len,personal,name[32];
} N24Choice;
typedef struct {
    unsigned api,status,count,more;
    N24Choice networks[N24_PICK_COUNT];
} N24Nearby;
typedef char N24CheckNearby[sizeof(N24Nearby)==832?1:-1];
static inline int n24_visible(const unsigned char *s,unsigned n) {
    if (!s || !n || n>32 || !n24_text(s,n)) return 0;
    for (unsigned i=0;i<n;++i) {
        if (i+1<n && s[i]==0xc2 && s[i+1]<0xa0) return 0;
        if (i+2<n && s[i]==0xe2 &&
            ((s[i+1]==0x80 && s[i+2]>=0x8b && s[i+2]<=0x8f) ||
             (s[i+1]==0x80 && s[i+2]>=0xa8 && s[i+2]<=0xae) ||
             (s[i+1]==0x81 && s[i+2]>=0xa6 && s[i+2]<=0xa9))) return 0;
    }
    return 1;
}
/* Keep RSSI only in workloop scratch memory, never in the 832-byte reply.
 * Collapse 2.4/5 GHz duplicates before reserving a slot. When full, an AP
 * discovered late may displace the weakest, but ties preserve their order.
 */
typedef struct { N24Nearby *view; unsigned char quality[N24_PICK_COUNT]; } N24Ranking;
static inline void n24_rank(N24Ranking *r,const unsigned char *name,unsigned length,
                            unsigned security,unsigned quality) {
    if (!r || !r->view || !n24_visible(name,length) || !security || security>3) return;
    N24Nearby *out=r->view;
    if (out->count>N24_PICK_COUNT) return;
    if (quality>100) quality=0;
    unsigned pos=0;
    for (;pos<out->count;pos++) {
        N24Choice *old=&out->networks[pos];
        if (old->len!=length) continue;
        unsigned k=0;
        while(k<length && old->name[k]==name[k]) ++k;
        if (k==length) {
            old->personal|=(unsigned char)security;
            if (r->quality[pos]>=quality) return;
            security=old->personal;
            break;
        }
    }
    if (pos==out->count) {
        if (pos==N24_PICK_COUNT) {
            out->more=1;
            if (quality<=r->quality[--pos]) return;
        } else ++out->count;
    }
    while (pos>0 && quality>r->quality[pos-1]) {
        out->networks[pos]=out->networks[pos-1];
        r->quality[pos]=r->quality[pos-1];
        --pos;
    }
    N24Choice *c=&out->networks[pos];
    r->quality[pos]=(unsigned char)quality;
    c->len=(unsigned char)length;
    c->personal=(unsigned char)security;
    for(unsigned i=0;i<sizeof(c->name);++i) c->name[i]=i<length?name[i]:0;
}
static inline int n24_list_valid(const N24Nearby *view) {
    if (!view || view->api!=N24_API || view->count>N24_PICK_COUNT || view->more>1 ||
        view->status<N24_CHOOSE_BUSY || view->status>N24_CHOOSE_PARTIAL ||
        (view->status==N24_CHOOSE_BUSY && (view->more||view->count))) return 0;
    for (unsigned i=0;i<view->count;++i) {
        const N24Choice *c=&view->networks[i];
        if (!c->personal || c->personal>3 || !n24_visible(c->name,c->len)) return 0;
        for (unsigned k=c->len;k<sizeof(c->name);k++) if (c->name[k]) return 0;
    }
    return 1;
}
#endif
