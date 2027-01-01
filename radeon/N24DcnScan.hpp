// SPDX-License-Identifier: BSD-3-Clause
// Check six independent DCN sites in a single pass over the known __TEXT.
// Prefixes are only a filter. Each full pattern, including the original
// wildcard rules and uniqueness check, must match inside the same component.
#pragma once
struct N24DcnScan {
    struct Key {
        const int16_t *words;
        size_t length;
        uint8_t *at;
        template<size_t N> explicit Key(const int16_t (&pattern)[N])
            : words(pattern),length(N),at(nullptr) {}
        bool accept(uint8_t *p,size_t left) {
            if (left<length) return true;
            for(size_t j=2;j<length;++j)
                if(words[j]>=0 && words[j]!=p[j])return true;
            if(at)return false;
            at=p;
            return true;
        }
        bool starts(unsigned a,unsigned b) const {
            return words[0]==static_cast<int16_t>(a) && words[1]==static_cast<int16_t>(b);
        }
    };
    Key version,clocks,controller,memory,pool,gates;
    bool search(Changes &c,uint8_t *p,size_t size) {
        if (!c.good() || !c.span(p,size,true) ||
            !version.starts(0x83,0xc0) || !clocks.starts(0x83,0xc1) ||
            !controller.starts(0x83,0xc0) || !memory.starts(0x83,0xc0) ||
            !pool.starts(0x48,0x8d) || !gates.starts(0x48,0x8d)) return false;
        for(size_t left=size;left>=2;--left,++p) {
            if(*p==0x83) {
                if(p[1]==0xc0) {
                    if(!version.accept(p,left) || !controller.accept(p,left) ||
                       !memory.accept(p,left)) return false;
                } else if(p[1]==0xc1 && !clocks.accept(p,left))return false;
            } else if(*p==0x48 && p[1]==0x8d) {
                if(!pool.accept(p,left) || !gates.accept(p,left))return false;
            }
        }
        return version.at && clocks.at && controller.at && memory.at &&
               pool.at && gates.at;
    }
};
