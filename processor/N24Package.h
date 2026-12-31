// SPDX-License-Identifier: BSD-3-Clause
// A bounded, two-point package energy sample. No user-selectable registers.
#ifndef N24_PACKAGE_H
#define N24_PACKAGE_H
#include <stdint.h>
#define N24_ZEN_VERSION 1u
#define N24_ZEN_KEY "N24PowerSample"
#define N24_ZEN_RESULT "N24PowerResult"
#define N24_ZEN_CLASS "N24Zen"
enum { N24_BEGIN=1,N24_END=2 };
typedef struct { uint32_t version,kind,ticket; } N24PowerRequest;
typedef struct { uint32_t version,ticket,milliwatts,elapsedMs; } N24PowerResult;
typedef char n24PowerAbi[(sizeof(N24PowerRequest)==12 && sizeof(N24PowerResult)==16)?1:-1];
static inline int n24PowerValid(const N24PowerRequest *p) {
    return p && p->version==N24_ZEN_VERSION && (p->kind==N24_BEGIN || p->kind==N24_END) &&
           p->ticket>0 && p->ticket<=0x7fffffffU;
}
static inline int n24PowerResponse(const N24PowerResult *p,uint32_t ticket) {
    return p && ticket && ticket==p->ticket && p->version==N24_ZEN_VERSION &&
           p->milliwatts>=100 && p->milliwatts<=350000 && !(p->milliwatts%100) &&
           p->elapsedMs>=3000 && p->elapsedMs<=8000;
}
#endif
