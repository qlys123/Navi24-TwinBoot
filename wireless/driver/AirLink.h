/* SPDX-License-Identifier: GPL-2.0-or-later
 * One foreground console request. This is not a file format or a property
 * the driver publishes. All lengths are UTF-8 byte counts, not characters.
 */
#ifndef N24AIR_LINK_H
#define N24AIR_LINK_H
#define N24_API 1
#define N24_COMMAND "N24Connect"
#define N24_CTL_CLASS "N24AirController"
#define N24_STATUS "N24State"
#define N24_EPOCH "N24Epoch"
#define N24_BAND "N24Radio"
#define N24_ABI "N24API"
enum N24Command { N24_PSK=1, N24_SAE=2, N24_FORGET=3 };
enum N24State { N24_IDLE=0, N24_OFF, N24_LOOKING, N24_AUTH, N24_ASSOC, N24_KEYS,
                N24_UP, N24_SLEEP, N24_TIMEOUT, N24_FAULT, N24_RECOVER, N24_PICKING };
typedef struct {
    unsigned char api, command, nameLength, keyLength;
    unsigned char name[32], key[64];
    unsigned int session; /* random request token, never used as identity */
} N24Join;
typedef char N24SizeCheck[sizeof(N24Join)==104?1:-1];
static inline void n24_wipe(void *p,unsigned long n) {
    volatile unsigned char *v=(volatile unsigned char *)p;
    while(n--) *v++=0;
}
static inline int n24_text(const unsigned char *v,unsigned int n) {
    unsigned int i;
    for(i=0;i<n;++i) if(v[i]<32 || v[i]==127) return 0;
    return 1;
}
static inline int n24_valid(const N24Join *q) {
    unsigned int i;
    if(!q || !q->session || q->api!=N24_API || q->nameLength>32 || q->keyLength>63) return 0;
    if(q->command==N24_FORGET) {
        if(q->nameLength||q->keyLength) return 0;
    } else {
        if(!q->nameLength || !n24_text(q->name,q->nameLength)) return 0;
        if(q->command==N24_PSK) {
            if(q->keyLength!=32) return 0;
        } else if(q->command==N24_SAE) {
            if(q->keyLength<8 || !n24_text(q->key,q->keyLength)) return 0;
        } else return 0;
    }
    for(i=q->nameLength;i<sizeof(q->name);++i) if(q->name[i]) return 0;
    for(i=q->keyLength;i<sizeof(q->key);++i) if(q->key[i]) return 0;
    return 1;
}
/* A RUN state without an authorized RSN port must not be reported as up. */
static inline int n24_carrier(int running,int authorized,int carrier) {
    return running && authorized && carrier;
}
/* Use the ordinary station state machine. A single bounded retry is only
 * permitted after a successful connection. No password retry list. */
typedef struct { unsigned airTicks, linked, retried, stable; } N24Window;
enum N24Decision { N24_WAIT, N24_RESTART, N24_GIVEUP };
static inline void n24_begin(N24Window *w) {
    w->airTicks=0; w->linked=0; w->retried=0; w->stable=0;
}
static inline int n24_tick(N24Window *w,int up) {
    if(up) {
        w->airTicks=0; w->linked=1;
        if(w->stable<20) ++w->stable;
        if(w->stable>=20) w->retried=0;
        return N24_WAIT;
    }
    w->stable=0;
    if(++w->airTicks < 45) return N24_WAIT;
    if(w->linked && !w->retried) {
        w->retried=1; w->airTicks=0;
        return N24_RESTART;
    }
    return N24_GIVEUP;
}
#endif
