// SPDX-License-Identifier: GPL-3.0-only
#include <mach/mach_types.h>
#include <mach/kmod.h>
// The 64-bit loader invokes the static init/term sections itself.
static kern_return_t n24Start(kmod_info_t *k,void *data){(void)k;(void)data;return KERN_SUCCESS;}
static kern_return_t n24Stop(kmod_info_t *k,void *data){(void)k;(void)data;return KERN_SUCCESS;}
KMOD_EXPLICIT_DECL(org.navi24lab.N24BT,"1.0.0",n24Start,n24Stop)
__private_extern__ int _kext_apple_cc=__APPLE_CC__;
