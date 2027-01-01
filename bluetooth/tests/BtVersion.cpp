// SPDX-License-Identifier: GPL-3.0-only
// Execute the same cold/warm decision as the USB driver, without a device.
#include <stdint.h>
#include <string.h>
#include <stdio.h>
#include <assert.h>
#include "../BtPolicy.hpp"
static uint16_t le16_to_cpu(uint16_t x){return x;}
static unsigned slept;
static void IOSleep(unsigned ms){slept+=ms;}
enum { HCI_USB=1,HCI_CMD_TIMEOUT=1200 };
struct HciRpReadLocalVersion {
    uint8_t status=0,hci_ver=12;
    uint16_t hci_rev=0x000a;
    uint8_t lmp_ver=12;
    uint16_t manufacturer=0x005d,lmp_subver=0x8922;
};
struct BtRealtek {
    HciRpReadLocalVersion row[4]{};
    unsigned outcome[4]{},read=0,check=0,m_n24Stage=0,lookups=0;
    uint16_t m_n24Vendor=0;
    bool m_n24Stop=false,m_icInfo=false,match=true;
    uint8_t buf[8]={0,64,0,0,4,0,0,0};
    unsigned size=8,featureSize=9,featuresRead=0;
    uint8_t featurePage[9]={0,0,0,0,0,0x40,0,0,0};
    bool response=true;
    bool n24Version(bool after);
    bool readLocalVersion(HciRpReadLocalVersion *v){
        assert(read<4 && !m_n24Stop);
        unsigned i=read++;
        *v=row[i];
        if(outcome[i]==2)m_n24Stop=true;
        return !outcome[i] && !v->status;
    }
    bool matchIC(unsigned sub,unsigned rev,unsigned ver,unsigned link,unsigned chip){
        assert(!lookups++ && N24BT::rom(sub,rev,ver) && link==HCI_USB && !chip);
        return match;
    }
    bool sendHCISyncCmdComplete(unsigned op,const void *in,unsigned bytes,uint8_t *out,
                                unsigned capacity,uint32_t *actual,unsigned timeout){
        assert(!in && !bytes && timeout==HCI_CMD_TIMEOUT && !m_n24Stop);
        if(op==0x1003){
            assert(check==1 && capacity==9 && !featuresRead++ && !lookups);
            memcpy(out,featurePage,9);*actual=featureSize;
            return response;
        }
        assert(op==0x1005 && capacity==8 && !featuresRead);
        assert(!check++ && !lookups && read>=2);
        memcpy(out,buf,8);*actual=size;
        return size!=0;
    }
    void warm(){
        for(auto &v:row){v.hci_rev=0x3456;v.lmp_subver=0x1234;}
    }
    void before(bool ok,bool upload=false){
        slept=0;
        assert(n24Version(false)==ok);
        assert((ok && m_n24Stage!=N24BT::Resident && m_icInfo)==upload);
        if(ok && !upload)assert(m_n24Stage==N24BT::Resident && check==1 && featuresRead==1 && !lookups && !m_icInfo);
        if(upload)assert(m_n24Vendor==0x005d && lookups==1 && !check && m_n24Stage==N24BT::Version);
    }
    void after(bool ok){
        slept=0;m_n24Vendor=0x005d;
        assert(n24Version(true)==ok && !check && !lookups);
        assert((m_n24Stage==N24BT::Verified)==ok);
    }
};
#include "../BtVersion.inc"
int main(){
    for(unsigned manufacturer=0;manufacturer<=65535;++manufacturer){
        BtRealtek cold;
        cold.row[0].manufacturer=(uint16_t)manufacturer;
        cold.before(manufacturer==93,manufacturer==93);
        BtRealtek hot;hot.warm();
        hot.row[1].manufacturer=(uint16_t)manufacturer;
        hot.before(manufacturer==93);
        assert(!hot.lookups);
    }
    for(unsigned phase=0;phase<256;phase++){
        BtRealtek hot;hot.warm();hot.row[1].lmp_ver=(uint8_t)phase;
        hot.before(phase==12);
        BtRealtek confirm;confirm.warm();confirm.row[1].hci_ver=(uint8_t)phase;
        confirm.after(phase==12);
        BtRealtek sizes;sizes.warm();sizes.size=phase;sizes.before(phase==8);
        BtRealtek statuses;statuses.warm();statuses.buf[0]=(uint8_t)phase;statuses.before(!phase);
    }
    for(unsigned bits=0;bits<16;bits++){
        BtRealtek prior;prior.warm();BtRealtek after;after.warm();
        unsigned reads=0,last=0;
        for(unsigned i=0;i<4;i++){
            prior.outcome[i]=after.outcome[i]=(bits>>i)&1;
            if(!prior.outcome[i] && ++reads==2)last=i+1;
        }
        prior.before(last && last<=3);assert(!prior.lookups);
        after.after(last!=0);assert(slept<=640);
    }
    BtRealtek cold;cold.before(true,true);
    BtRealtek noMatch;noMatch.match=false;noMatch.before(false);
    BtRealtek unstable;unstable.warm();unstable.row[1]={};unstable.before(false);
    BtRealtek changed;changed.warm();changed.row[1].hci_rev++;changed.before(false);
    BtRealtek gone;gone.warm();gone.outcome[0]=2;gone.before(false);assert(gone.read==1);
    BtRealtek late;late.warm();late.row[0]={};late.row[1]={};late.after(true);assert(slept==640);
    BtRealtek reverted;reverted.warm();reverted.row[1]={};reverted.after(false);
    BtRealtek rom;rom.after(false);assert(rom.read==4);
    BtRealtek unrelated;unrelated.warm();unrelated.row[0].lmp_subver=0x8852;unrelated.before(false);
    for(unsigned t=0;t<256;t++){
        BtRealtek f;f.warm();f.featurePage[5]=(uint8_t)t;f.before((t&0x60)==0x40);
        BtRealtek e;e.warm();e.featurePage[0]=(uint8_t)t;e.before(t==0);
        BtRealtek tr;tr.warm();tr.featureSize=t;tr.before(t==9);
        assert(f.featuresRead==1 && e.featuresRead==1 && tr.featuresRead==1);
    }
    BtRealtek missing;missing.warm();missing.response=false;missing.before(false);
    BtRealtek wrong;wrong.warm();wrong.row[0].lmp_subver=0x8852;wrong.after(false);
    assert(!wrong.featuresRead && !N24BT::dualMode(nullptr,9));
    puts("PASS 768 dual-mode feature masks, response sizes and status values. No upload on a missing read.");
    puts("PASS actual version gate, 65536 manufacturers x 2, lengths and status, 16 delayed sequences x 2, no warm upload, detach, unstable version, ROM fallback and post-download confirmation. Simulated USB replies.");
}
