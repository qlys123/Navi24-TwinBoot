// SPDX-License-Identifier: BSD-3-Clause
// N24Radeon 1.1.0. Apple reports only __TEXT in kmod_info on these KCs.
// Resolve DATA using the relative positions in the loaded Mach-O. Never scan
// a neighbouring kext, the shared LINKEDIT or the gap to the next symbol.
#pragma once
struct N24Image {
    uintptr_t start {};
    size_t text {}, data {};
    unsigned identity {};
    template<class T> static T load(const uint8_t *p) {
        T word {};
        lilu_os_memcpy(&word,p,sizeof(word));
        return word;
    }
    bool has(const void *pointer,size_t n,bool code=false) const {
        uintptr_t p=reinterpret_cast<uintptr_t>(pointer);
        if (!identity || !n || p<start) return false;
        uintptr_t off=p-start;
        const size_t end=(code || off<text)?text:text+data;
        return off<end && n<=end-off;
    }
    bool read(unsigned slot,mach_vm_address_t address,size_t supplied) {
        *this=N24Image{};
        static constexpr uint8_t uuids[][16]={
            {0x7a,0xad,0x2e,0xf9,0x79,0x16,0x3e,0xe5,0x88,0x17,0xd4,0x79,0xe3,0x08,0x85,0x70},
            {0xc3,0xd8,0xe8,0xa0,0x79,0x6e,0x3b,0x7a,0x9e,0x36,0x05,0xde,0x1b,0xc2,0x6a,0x20},
            {0x5c,0xe4,0x39,0x50,0x20,0x29,0x3c,0x54,0x95,0xfc,0x8a,0x1d,0x1e,0x6c,0x03,0x5a},
            {0x8d,0x2d,0xa4,0xe9,0x03,0x70,0x30,0x51,0xad,0x41,0xf9,0xbf,0xb7,0x1a,0x32,0xb5}
        };
        static constexpr size_t expected[][2]={
            {0x554000,0x15af000},{0x157000,0x37000},{0x28a000,0x8c000}
        };
        if (slot>Display || !address || address>UINTPTR_MAX-0x2000000 ||
            supplied<expected[slot][0]) return false;
        auto h=reinterpret_cast<const uint8_t *>(address);
        if (load<uint32_t>(h)!=0xfeedfacfU || load<uint32_t>(h+4)!=0x1000007 ||
            load<uint32_t>(h+12)!=11) return false;
        uint32_t count=load<uint32_t>(h+16), bytes=load<uint32_t>(h+20);
        if (bytes>0x1000-32 || count<3 || count>64) return false;
        uint64_t tx=0,da=0;
        unsigned id=0;
        for (const uint8_t *cmd=h+32;count;--count) {
            if (bytes<8) return false;
            uint32_t type=load<uint32_t>(cmd),size=load<uint32_t>(cmd+4);
            if (size<8 || (size&7) || size>bytes) return false;
            if (type==0x19) {
                if (size<72) return false;
                if (!memcmp(cmd+8,"__TEXT",7)) {
                    if (text) return false;
                    tx=load<uint64_t>(cmd+24);text=load<uint64_t>(cmd+32);
                    if (text!=expected[slot][0]) return false;
                } else if (!memcmp(cmd+8,"__DATA",7)) {
                    if (data) return false;
                    da=load<uint64_t>(cmd+24);data=load<uint64_t>(cmd+32);
                    if (data!=expected[slot][1]) return false;
                }
            } else if (type==0x1b) {
                if (size!=24 || id) return false;
                if (!memcmp(cmd+8,uuids[slot],16)) id=slot+1;
                else if (slot==Display && !memcmp(cmd+8,uuids[3],16)) id=4;
                else return false;
            }
            bytes-=size;
            cmd+=size;
        }
        if (bytes || !id || !text || !data || da<tx || da-tx!=text) return false;
        start=static_cast<uintptr_t>(address);
        identity=id;
        return true;
    }
};
