// SPDX-License-Identifier: GPL-3.0-only
// The USB and HCI selection code is shared byte-for-byte with the kext.
#include <stdio.h>
#include <assert.h>
#include <stdint.h>
#include "../BtPolicy.hpp"
namespace StandardUSB {
struct InterfaceDescriptor {
    unsigned bInterfaceClass=224,bInterfaceSubClass=1,bInterfaceProtocol=1,bAlternateSetting=0;
    bool interrupt=true;
    unsigned bInterfaceNumber=0;
    InterfaceDescriptor *next=nullptr;
};
struct ConfigurationDescriptor { unsigned bConfigurationValue=1; InterfaceDescriptor *it=nullptr; };
struct DeviceDescriptor { unsigned idVendor=0xbda,idProduct=0xd922,bNumConfigurations=1,bDeviceClass=224,bDeviceSubClass=1,bDeviceProtocol=1; };
static InterfaceDescriptor *getNextInterfaceDescriptor(const ConfigurationDescriptor *c,const InterfaceDescriptor *last){
    return last ? last->next : c->it;
}
}
using namespace StandardUSB;
static unsigned slept,waits;
static void IOSleep(unsigned ms){slept+=ms;waits++;}
#define USBToHost16(x) (x)
#define OSDynamicCast(T,x) (x)
static const int kIOReturnSuccess=0,gIOServicePlane=0;
struct IOUSBHostInterface {
    ConfigurationDescriptor *cfg=nullptr;
    bool gone=false,busy=false;
    int refs=0,opens=0;
    bool isInactive(){return gone;}
    const InterfaceDescriptor *getInterfaceDescriptor(){return cfg?cfg->it:nullptr;}
    const ConfigurationDescriptor *getConfigurationDescriptor(){return cfg;}
    void close(void *client){assert(client&&refs&&opens>0);--opens;}
    void retain(){++refs;}
    void release(){assert(refs>0);--refs;}
    bool open(void *client){assert(client&&refs);++opens;return !busy;}
};
struct OSIterator {
    IOUSBHostInterface *list[2]={};
    int pos=0; bool used=false;
    void release(){assert(used);used=false;}
    IOUSBHostInterface *getNextObject(){assert(used);return pos>=2?nullptr:list[pos++];}
};
struct IOUSBHostDevice {
    DeviceDescriptor desc;
    ConfigurationDescriptor *cfg[2]={};
    IOUSBHostInterface *first=nullptr,*later=nullptr;
    int delay=0,scans=0,configured=-1,configError=0,stopAt=99;
    bool noIter=false;
    OSIterator it;
    const DeviceDescriptor *getDeviceDescriptor(){return &desc;}
    const ConfigurationDescriptor *getConfigurationDescriptor(unsigned i){assert(i<2);return cfg[i];}
    bool isInactive(){return scans>=stopAt;}
    OSIterator *getChildIterator(int){
        assert(!it.used);
        if (noIter) return nullptr;
        it.pos=0;it.used=true;it.list[0]=first;it.list[1]=nullptr;
        if (scans++>=delay) it.list[first?1:0]=later;
        return &it;
    }
    int setConfiguration(int n){assert(!it.used);configured=n;return configError;}
};
struct USBDeviceController {
    IOUSBHostDevice *m_pDevice=nullptr; void *m_pClient=this;
    IOUSBHostInterface *m_pInterface=nullptr;
    static bool interfaceHasInterruptInEndpoint(const ConfigurationDescriptor *c,const InterfaceDescriptor *i) {
        return c && i && i->interrupt;
    }
    static const ConfigurationDescriptor *selectHCI(IOUSBHostDevice *);
    static bool hasBluetoothHCIInterface(IOUSBHostDevice *);
    bool initConfiguration();
    bool findInterface();
    bool m_n24Recipient=false;
    unsigned m_n24Index=0;
    bool n24ChooseRequest();
};
#include "../BtInterface.inc"
#include "../BtRequest.inc"
struct HciRpReadLocalVersion {
    uint16_t lmp_subver=0x8922,hci_rev=10,hci_ver=12,manufacturer=93,lmp_ver=12,status=0;
};
#define le16_to_cpu(x) (x)
enum{HCI_USB=2,HCI_CMD_TIMEOUT=2000};
struct BtRealtek {
    unsigned m_n24Vendor=0,calls=0,fail=0;
    void *m_icInfo=nullptr;
    HciRpReadLocalVersion v{};
    unsigned m_n24Stage=0,reads=0,scenario=0;
    bool m_n24Stop=false;
    bool readLocalVersion(HciRpReadLocalVersion *out){
        *out=v;
        if(scenario==1 && calls) ++out->hci_rev;
        if(scenario==2 && calls)*out=HciRpReadLocalVersion{};
        return ++calls>fail;
    }
    bool sendHCISyncCmdComplete(unsigned cmd,void *param,unsigned bytes,uint8_t *data,
                unsigned cap,uint32_t *n,unsigned timeout){
        ++reads;
        assert(!param && !bytes && timeout==2000);
        if(cmd==0x1003) {
            assert(reads==2 && cap==9);
            *n=scenario==8 ? 8 : 9;
            data[0]=scenario==9;
            data[5]=(scenario==10?0x20:0x40);
            return scenario!=11;
        }
        assert(cmd==0x1005 && cap==8 && reads==1);
        *n=scenario==3 ? 7 : 8;
        data[0]=scenario==4;data[1]=scenario==5 ? 0 : 64; data[4]=scenario==6 ? 0 : 7;
        return scenario!=7;
    }
    void *matchIC(int sub,int rev,int ver,int bus,int type){
        assert(sub==0x8922 && rev==10 && ver==12 && bus==HCI_USB && !type);return this;
    }
    bool n24Version(bool);
};
#include "../BtVersion.inc"
static void fixture(){
    InterfaceDescriptor bt,other;other.bInterfaceClass=3;
    ConfigurationDescriptor ca{1,&other},cb{2,&bt};
    IOUSBHostDevice d;d.desc.bNumConfigurations=2;d.cfg[0]=&ca;d.cfg[1]=&cb;
    IOUSBHostInterface hid{&ca},hci{&cb};
    USBDeviceController usb;usb.m_pDevice=&d;
    assert(!usb.hasBluetoothHCIInterface(nullptr) && usb.hasBluetoothHCIInterface(&d));
    d.desc.idProduct=0x1234;assert(!usb.initConfiguration() && d.configured==-1);
    d.desc.idProduct=0xd922;
    bt.bAlternateSetting=1;assert(!usb.initConfiguration());bt.bAlternateSetting=0;
    bt.interrupt=false;assert(!usb.initConfiguration());bt.interrupt=true;
    d.noIter=true;assert(!usb.initConfiguration());d.noIter=false;
    d.configError=9;assert(!usb.initConfiguration() && d.configured==2);
    d.configError=0;assert(usb.initConfiguration() && d.configured==2);
    d.configured=-1;d.first=&hid;
    assert(usb.initConfiguration() && d.configured==-1);
    d.later=&hci;
    for (int i=0;i<=13;i++) {
        d.delay=i;d.scans=0;slept=0;waits=0;usb.m_pInterface=nullptr;
        bool ok=usb.findInterface();
        assert(!d.it.used && !hid.opens && !hid.refs && (ok==(i<=12)));
        assert(slept==(unsigned)(i<=8 ? 40*i : i>12 ? 720 : 320+(i-8)*100));
        if (ok) {assert(hci.refs==1 && usb.m_pInterface==&hci);hci.release();}
        else assert(!hci.refs && !usb.m_pInterface);
    }
    usb.m_pInterface=&hci;
    assert(usb.n24ChooseRequest() && !usb.m_n24Recipient && !usb.m_n24Index);
    bt.bInterfaceNumber=3;assert(usb.n24ChooseRequest() && usb.m_n24Recipient && usb.m_n24Index==3);
    bt.bInterfaceNumber=0;bt.next=&other;other.bInterfaceNumber=1;
    assert(usb.n24ChooseRequest() && usb.m_n24Recipient && !usb.m_n24Index);
    other.bInterfaceClass=224;other.interrupt=false;
    assert(usb.n24ChooseRequest() && !usb.m_n24Recipient);
    other.interrupt=true;assert(!usb.n24ChooseRequest());
    other.bAlternateSetting=2;assert(usb.n24ChooseRequest() && !usb.m_n24Recipient);
    bt.next=nullptr;other.bInterfaceClass=3;usb.m_pInterface=nullptr;
    d.delay=0;d.scans=0;hci.busy=true;
    assert(!usb.findInterface() && !hci.refs && d.scans==1);
    hci.busy=false;d.scans=0;d.stopAt=2;hci.gone=true;waits=0;
    assert(!usb.findInterface() && !hci.refs && d.scans==2 && waits==2);
    assert(!d.it.used && !hid.opens && !hid.refs);
}
int main(){
    fixture();using namespace N24BT;
    for (int i=0;i<4;i++) {
        BtRealtek d;d.fail=i;slept=0;
        assert(d.n24Version(false)==(i<3));
        assert(d.calls==(unsigned)(i<3?i+1:3) && slept==(i==0?0U:i==1?60U:180U));
        if (i==3) { assert(!d.m_icInfo);continue; }
        assert(d.m_icInfo && d.m_n24Vendor==93);
        d.calls=d.fail=0;assert(!d.n24Version(true) && d.calls==4 && d.m_n24Stage==Confirm);
        d.v.lmp_subver=0x3456;d.v.hci_rev=0x3411;
        d.calls=0;d.fail=2;assert(d.n24Version(true) && d.calls==4 && d.m_n24Stage==Verified && !d.reads);
        d.v.manufacturer=10;d.calls=d.fail=0;
        assert(!d.n24Version(true) && d.calls==1);
    }
    for(int i=0;i<3;i++) {
        BtRealtek d;
        if (i==0) d.v.lmp_subver=0x8852;
        if (i==1) d.v.hci_rev=4;
        if (i==2) d.v.hci_ver=8;
        assert(!d.n24Version(false) && !d.m_icInfo && d.calls==1);
    }
    for(unsigned i=0;i<=11;i++){
        BtRealtek warm;
        warm.v.lmp_subver=0xc905;warm.v.hci_rev=0x41c0;warm.scenario=i;
        assert(warm.n24Version(false)==(!i));
        assert(!warm.m_icInfo && warm.calls==2);
        assert(warm.reads==(i==1 || i==2 ? 0u : (!i || i>=8 ? 2u : 1u)));
        assert((warm.m_n24Stage==Resident)==!i);
    }
    for(unsigned i=0;i<65536;i++){
        BtRealtek d;d.v.manufacturer=i;
        assert(d.n24Version(false)==(i==93));
        assert(!d.reads && d.calls==1);
    }
    BtRealtek stale;stale.fail=3;stale.m_n24Stop=true;
    assert(!stale.n24Version(false) && stale.calls==1);
    unsigned ids=0,good=0,frames=0;
    for (unsigned p=0;p<65536;p++){
        ids+=target(0xbda,p)+target(0x489,p)+target(0x13d3,p);
        assert(!target(0x1234,p));
    }
    unsigned char ev[258]={};
    assert(!complete(nullptr,2));
    for(unsigned a=0;a<256;++a) {
        ev[1]=(unsigned char)a;
        for (unsigned n=0;n<=258;n++){assert(complete(ev,n)==(n==a+2));++frames;}
        for(unsigned b=0;b<256;++b) {
            assert(ack(a,b)==(a==b || a==b+128));good+=ack(a,b);
        }
    }
    assert(ids==6 && good==384 && !started(0,12,12) && !started(65535,8,12));
    printf("PASS strict interface selection, ownership, bounded enumeration, detach, single/composite requests, 65536 manufacturer values, ROM, resident and stable post-load reads. %u USB IDs, %u event lengths, 65536 ACK pairs.\n",ids,frames);
    return 0;
}
