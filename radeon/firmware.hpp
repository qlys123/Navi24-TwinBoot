// SPDX-License-Identifier: BSD-3-Clause
// Navi 24 only. Offsets refer to the upstream 0.2.2 validated release.
// The final build contains an empty aligned slot, not a firmware payload.
#pragma once
#include <stdint.h>
struct Part {const char *name;const uint8_t *data;uint32_t size;const char *version;uint32_t number,feature;bool versioned;};
struct Security {const char *name;const uint8_t *data;uint32_t size;};
#ifdef N24_TEST
alignas(4096) unsigned char releaseData[3466360] {};
#define N24_PART(n) (releaseData+(n))
#else
extern "C" const unsigned char n24Amd[1688400];
#define N24_PART(n) (n24Amd+((n)-1744896))
#endif
namespace navi24 {
const Part graphicsParts[] {
{"me_ucode",N24_PART(1744896),263168,"#64",64,44,1},
{"ce_ucode",N24_PART(2011136),263040,"#37",37,44,1},
{"pfp_ucode",N24_PART(2277376),263168,"#109",109,44,1},
{"mec_ucode",N24_PART(2543616),267008,"#132",132,44,1},
{"mec_jt_ucode",N24_PART(2813952),896,"#132",132,44,1},
{"rlc_ucode",N24_PART(2818048),25088,"#36",36,1,1},
{"rlc_lx6_iram_ucode",N24_PART(2846720),66048,"#0",0,0,0},
{"rlc_lx6_dram_ucode",N24_PART(2916352),16896,"#0",0,0,0},
{"rlc_toc",N24_PART(2936832),1536,"#0",0,0,0},
{"rlc_srlist_cntl",N24_PART(2940928),592,"#0",0,0,0},
{"rlc_srlist_gpm_mem",N24_PART(2945024),1536,"#0",0,0,0},
{"rlc_srlist_srm_mem",N24_PART(2949120),18392,"#0",0,0,0},
{"global_tap_delays",N24_PART(2969600),768,"#0",0,0,0},
{"se0_tap_delays",N24_PART(2973696),896,"#0",0,0,0},
{"smc",N24_PART(2977792),242176,"#4793600",4793600,131072,1},
};
const Security securityParts[] {
{"psp_keydb.bin",N24_PART(3223552),3872},
{"tos_spl_table.sbin",N24_PART(3227648),928},
{"psp_sysdrv.sbin",N24_PART(3231744),116624},
{"psp_sos.sbin",N24_PART(3350528),82768},
};
}
#undef N24_PART
