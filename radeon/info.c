// SPDX-License-Identifier: BSD-3-Clause
#include <mach/mach_types.h>
#include <mach/kmod.h>
// x86_64 XNU handles C++ initialization. Directly call the two Lilu entry points.
extern kern_return_t N24Radeon_kern_start(kmod_info_t *,void *);
extern kern_return_t N24Radeon_kern_stop(kmod_info_t *,void *);
__attribute__((visibility("default"))) KMOD_EXPLICIT_DECL(org.navi24lab.N24Radeon,"1.2.0",N24Radeon_kern_start,N24Radeon_kern_stop)
__private_extern__ int _kext_apple_cc=__APPLE_CC__;
