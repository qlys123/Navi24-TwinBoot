// SPDX-License-Identifier: BSD-3-Clause
// N24ALC board policy for the AMD Zen HD Audio controller, Darwin 24.
#ifndef N24_AUDIO_HPP
#define N24_AUDIO_HPP
#include <stdint.h>
namespace n24audio {
enum Stage : unsigned { NoMatch=0, Found=1, BootPins=2, WakePins=3, Restored=4,
                        SetFailed=5, WakeFailed=6, Unsupported=7 };
inline bool onboard(uint32_t vendor, uint32_t device) {
    return vendor==0x1022 && (device==0x1457 || device==0x1487 || device==0x15e3);
}
inline bool valid(uint32_t codec, uint32_t layout) {
    if (codec!=0x10ec1220U && codec!=0x10ec1168U) return false;
    switch (layout) {
        case 1:case 2:case 3:case 5:case 7:case 11:case 20: return true;
        case 69: return codec==0x10ec1220U;
        default:return false;
    }
}
inline uint32_t delay(uint32_t vendor,uint32_t device,uint32_t requested) {
    return onboard(vendor,device) && requested==500 ? requested : 0;
}
inline bool sizes(uint32_t boot,uint32_t wake,bool rearm) {
    return boot && boot<=256 && !(boot%4) && !(wake%4) && wake<=32 && (rearm==(wake!=0));
}
// Wake once after a successful transition from sleep. A second transition
// to Active may retry a failed Idle restore, without spinning in the callback.
inline bool restore(bool powerOK,bool prepared,bool asleep,bool waking,bool routed) {
    return powerOK && prepared && asleep && waking && routed;
}
}
#endif
