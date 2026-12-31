// SPDX-License-Identifier: GPL-3.0-only
#include "FwData.h"
// No vendor firmware in this build. Verified input comes from the same
// 1.0.3 executable already used by the original Bluetooth profiles.
__attribute__((used, section("__TEXT,__n24btfirmware"), aligned(16)))
const unsigned char btImage[51158]="N24B-RTL8922A-FW-v1";
__attribute__((used, section("__TEXT,__n24btconfig"), aligned(16)))
const unsigned char btConfig[14]="N24B-CFG-v1";
const struct FwDesc fwList[] = {
    {RTBT_FW("rtl8922au_fw.bin",btImage,51158,71360)},
    {RTBT_FW("rtl8922au_config.bin",btConfig,14,6)}
};
const int fwNumber=2;
