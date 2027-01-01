// SPDX-License-Identifier: BSD-3-Clause
// Per-component change list. Keep the original bytes, check again just
// before commit, and require a readback for every changed region.
#pragma once
class Changes {
    // One private bounded slot per component. The loader can call back
    // with interrupts disabled. It must not allocate, sleep or take a lock
    // waiting for another plan. Policy has no changes on this target.
    static constexpr size_t Longest=80;
    struct Change {
        uint8_t *at;
        uint8_t length;
        uint8_t bytes[Longest], original[Longest];
    };
    static constexpr size_t MaxLibrary=32,MaxGraphics=4,MaxDisplay=24;
    static constexpr size_t Slots=MaxLibrary+MaxGraphics+MaxDisplay;
    static Change pool[Slots];
    static unsigned busy[3];
    unsigned *claim {};
    size_t capacity {};
    Change *list {};
    size_t count {};
    KernelPatcher &patcher;
    const size_t index;
    const N24Image &area;
    bool same(bool next) const {
        for (size_t i=0;i<count;i++) {
            const auto &q=list[i];
            if (memcmp(q.at,next?q.bytes:q.original,q.length)) return false;
        }
        return true;
    }
public:
    const char *fault {};
    Changes(KernelPatcher &p,size_t i,const N24Image &layout)
        : patcher(p),index(i),area(layout) {
        if (area.identity<1 || area.identity>4) {fail("invalid plan slot");return;}
        const unsigned slot=area.identity==4?static_cast<unsigned>(Display):area.identity-1;
        static_assert(Library==0 && Graphics==1 && Display==2,"component order");
        unsigned idle=0;
        if (!__atomic_compare_exchange_n(&busy[slot],&idle,1u,false,__ATOMIC_ACQUIRE,__ATOMIC_RELAXED))
            {fail("active plan");return;}
        claim=&busy[slot];
        capacity=slot==Library?MaxLibrary:slot==Graphics?MaxGraphics:MaxDisplay;
        list=pool+(slot==Library?0:slot==Graphics?MaxLibrary:MaxLibrary+MaxGraphics);
    }
    Changes(const Changes &)=delete;
    Changes &operator=(const Changes &)=delete;
    void release() {
        if (claim) {
            list=nullptr;
            capacity=count=0;
            __atomic_store_n(claim,0u,__ATOMIC_RELEASE);
            claim=nullptr;
        }
    }
    ~Changes(){release();}
    bool good() const {return !fault;}
    void fail(const char *why){if (!fault) fault=why;}
    bool span(const void *p,size_t size,bool code=false) const {return area.has(p,size,code);}
    uint8_t *find(const char *symbol) {
        if (!good()) return nullptr;
        auto p=reinterpret_cast<uint8_t *>(patcher.solveSymbol(index,symbol));
        if (patcher.getError()!=KernelPatcher::Error::NoError || !span(p,1)) {
            patcher.clearError();
            LOG("%s unavailable",symbol);
            fail("driver symbol or address");
            return nullptr;
        }
        return p;
    }
    void write(void *where,const void *bytes,size_t length) {
        if (!good()) return;
        if (!bytes || length>Longest || count>=capacity || !span(where,length))
            return fail("change outside component");
        auto p=reinterpret_cast<uintptr_t>(where);
        for (size_t i=0;i<count;i++) {
            auto q=reinterpret_cast<uintptr_t>(list[i].at);
            if (p<q+list[i].length && q<p+length) return fail("overlapping changes");
        }
        auto &entry=list[count++];
        entry.at=static_cast<uint8_t *>(where);
        entry.length=static_cast<uint8_t>(length);
        lilu_os_memcpy(entry.bytes,bytes,length);
        lilu_os_memcpy(entry.original,where,length);
    }
    template<typename T> void put(void *where,T value){write(where,&value,sizeof(value));}
    template<size_t N>
    void code(const char *symbol,size_t reach,const uint8_t (&from)[N],const uint8_t (&to)[N]){
        auto p=find(symbol);
        if (!p) return;
        if (!span(p,reach,true)) return fail("instruction bounds");
        uint8_t *hit=nullptr;
        for (size_t i=0;i+N<=reach;++i) {
            if (memcmp(p+i,from,N)) continue;
            if (hit) return fail(symbol);
            hit=p+i;
        }
        if (!hit) return fail(symbol);
        write(hit,to,N);
    }
    template<size_t N>
    uint8_t *only(const int16_t (&pattern)[N],uint8_t *p,size_t size,const char *why){
        if (!good()) return nullptr;
        if (!span(p,size,true)){fail("text bounds");return nullptr;}
        uint8_t *hit=nullptr;
        for (size_t i=0;i+N<=size;++i) {
            if (pattern[0]>=0 && p[i]!=pattern[0]) continue;
            size_t j=1;
            while (j<N && (pattern[j]<0 || p[i+j]==pattern[j])) ++j;
            if (j!=N) continue;
            if (hit){fail(why);return nullptr;}
            hit=p+i;
        }
        if (!hit) fail(why);
        return hit;
    }
    bool any() const {return count!=0;}
    unsigned planned() const {return static_cast<unsigned>(count);}
    bool apply() {
        if (!good() || !count) return good();
        if (!same(false)) {fail("source changed");return false;}
        if (MachInfo::setKernelWriting(true,KernelPatcher::kernelWriteLock)!=KERN_SUCCESS) {
            fail("driver memory unavailable");return false;
        }
        if (!same(false)) fail("source changed");
        else {
            for (size_t i=0;i<count;++i)
                lilu_os_memcpy(list[i].at,list[i].bytes,list[i].length);
#ifdef N24_TEST
            if (simulateReadbackFailure) list[0].at[0]^=1;
#endif
            if (!same(true)) {
                for (size_t i=count;i>0;--i) {
                    auto &q=list[i-1];lilu_os_memcpy(q.at,q.original,q.length);
                }
                fail(same(false)?"readback mismatch":"restore mismatch");
            }
        }
        MachInfo::setKernelWriting(false,KernelPatcher::kernelWriteLock);
        return good();
    }
#ifdef N24_TEST
    static bool simulateReadbackFailure;
#endif
};
Changes::Change Changes::pool[Slots];
unsigned Changes::busy[3];
#ifdef N24_TEST
bool Changes::simulateReadbackFailure=false;
#endif
