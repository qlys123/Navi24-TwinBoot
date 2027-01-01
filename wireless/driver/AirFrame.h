/* SPDX-License-Identifier: GPL-2.0-or-later
 * Ordinary station data and management packets carried by the RTW89 bridge.
 * The nested Linux header struct includes address 4, which is optional.
 * Only read the two frame-control bytes until the complete header is known.
 */
#ifndef N24_AIR_FRAME_H
#define N24_AIR_FRAME_H
static inline unsigned n24_tx_header(const unsigned char *data, unsigned long len)
{
    if (!data || len < 24 || len > 4096 || (data[0]&3u)) return 0;
    const unsigned kind=data[0]&12u;
    const unsigned flags=data[1];
    unsigned header=24, body=0;
    if (kind==8) {
        if ((flags&3u)==3u) header+=6;
        if (data[0]&128u) {
            header+=2;
            if (flags&128u) header+=4;
        }
    } else if (kind==0) {
        if (flags&3u) return 0; // no DS directions in a management header
        if (flags&128u) header+=4;
        switch(data[0]>>4) {
            case 0: body=4;break;                 // association request
            case 1: case 3: case 11:body=6;break; // responses and authentication
            case 2:body=10;break;                 // reassociation request
            case 5:case 8:body=12;break;           // probe response and beacon
            case 10:case 12:case 13:case 14:body=2;break;
            default:break;
        }
    } else return 0;
    return header+body<=len ? header : 0;
}
#endif
