/* SPDX-License-Identifier: GPL-2.0-only
 * A debounced link fallback, one sample per second. The normal interrupt
 * handles transitions immediately. A missing register read is never a link.
 */
#ifndef N24_LINK_H
#define N24_LINK_H
struct N24Link {
    enum Decision { Unavailable, Hold, Offline, Online, Refresh };
    unsigned mismatches=0;
    bool pending=false;
    void reset(){mismatches=0;pending=false;}
    Decision observe(unsigned status,unsigned mask,bool up){
        if(status==~0u) {mismatches=0;return Unavailable;}
        bool physical=(status&mask)!=0;
        if(physical!=up) {
            if(++mismatches<2)return Hold;
            reset();return Refresh;
        }
        mismatches=0;
        return up ? Online : Offline;
    }
};
#endif
