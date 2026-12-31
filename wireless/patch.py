"""GPL-2.0-or-later. N24Air 2026-12-30 changes for AirportRTW V2.3.3.
The verified archive is the source of truth for line-based transformations.
No examples, user client, profile, prebuilt library or bundled password is used.
"""
import hashlib, re, zipfile
from pathlib import Path
here=Path(__file__).resolve().parent
commit="eaeab26ffd9b8842ba4c47134f1687d868a0ae47"
archive_sha="01190210cef52880eb9059a805c69577c574dba142e1cba7131d01c8a461ece2"
def adapt(archive,target):
    if hashlib.sha256(archive.read_bytes()).hexdigest()!=archive_sha:
        raise ValueError("different source archive")
    z=zipfile.ZipFile(archive)
    if z.comment!=commit.encode():raise ValueError("upstream revision")
    def get(name):
        return z.read("AirportRTW-2.3.3/"+name).decode("utf8").replace("\r","").splitlines()
    def save(name,rows):
        text="\n".join(rows)+"\n"
        text=text.replace("RTWEthernetController","N24AirController").replace('"N24AirController.hpp"','"RTWEthernetController.hpp"')
        raw=("// N24Air adaptation 2026-12-30. See wireless/patch.py for changes.\n"+text).encode()
        file=target/name
        if not file.exists() or file.read_bytes()!=raw:file.write_bytes(raw)
    def change(name,edits):
        rows=get(name)
        for lo,hi,body in sorted(edits,reverse=True):
            if not 1<=lo<=hi<=len(rows):raise ValueError(name)
            rows[lo-1:hi]=body.splitlines()
        save(name,rows)
    for filename in ("AirControl.inc","AirPower.inc","AirLifetime.inc","AirLink.h","AirMenu.h","AirBrowse.inc","AirClient.inc","AirTx.inc","AirResume.inc","AirTimers.inc"):
        p=target/"rtw"/filename
        data=(here/"driver"/filename).read_bytes().replace(b"\r\n",b"\n")
        if not p.exists() or p.read_bytes()!=data:p.write_bytes(data)
    change("rtw/RTWEthernetController.hpp",[
        (14,14,'#include "AirMenu.h"\n#include <compat.h>'),
        (79,81,'''    virtual IOReturn setProperties(OSObject *) override;
    using IOEthernetController::newUserClient;
    IOReturn newUserClient(task_t,void *,UInt32,OSDictionary *,IOUserClient **) override;
    void airEndBrowse();
    static IOReturn airAction(OSObject *,void *,void *,void *,void *);
    bool airSetup();
    void airState(unsigned int,unsigned int=0);
    void airTick();
    void airForget();
    IOReturn airApply(const N24Join &);
    IOReturn airPowerUp();
    void airPowerDown();'''),
        (84,84,''),(102,102,''),
        (114,119,'''    bool airReady=false,airAttached=false,airEnabled=false,airAsleep=false;
    bool airOpen=false,airMemory=false,airMaster=false;
    bool airWanted=false,airResume=false,airTimerAdded=false,airGateAdded=false;
    unsigned int airStatus=~0U,airRadio=~0U;
    IOWorkLoop *airLoop=nullptr;
    bool airListing=false;
    unsigned airBrowseTicks=0,airTicket=0;
    N24Window airWindow={};''')])
    change("rtw/RTWEthernetController.cpp",[
        (39,95,'''IOService *N24AirController::probe(IOService *provider,SInt32 *score)
{
    auto *pci=OSDynamicCast(IOPCIDevice,provider);
    if (!pci || pci->configRead16(kIOPCIConfigVendorID)!=0x10ec) return nullptr;
    UInt16 id=pci->configRead16(kIOPCIConfigDeviceID);
    if (id!=0x8922 && id!=0x892b) return nullptr;
    return super::probe(provider,score);
}
'''),
        (112,112,'''    auto *ethernet=OSDynamicCast(IOEthernetInterface,netif);
    if (!ethernet || !ifp->if_snd.queue) return false;
    ether_ifattach(ifp,ethernet);'''),
        (115,115,'''    if (netif->configureOutputPullModel(fHalService->getDriverInfo()->getTxQueueSize(),
        kIONetworkWorkLoopSynchronous,0,IOEthernetInterface::kOutputPacketSchedulingModelNormal,0)
        !=kIOReturnSuccess) {
        ether_ifdetach(ifp);
        return false;
    }'''),
        (141,143,'''    medium=IONetworkMedium::medium(kIOMediumEthernetAuto,0);
    if (!medium || !IONetworkMedium::addMedium(mediumDict,medium)) {
        OSSafeReleaseNULL(medium);
        mediumDict->release();
        return false;
    }
    medium->release();'''),
        (157,400,'''#include <IOKit/IOUserClient.h>
#include <kern/task.h>
#include "AirControl.inc"
#include "AirBrowse.inc"
#include "AirClient.inc"
#include "AirLifetime.inc"
'''),
        (403,403,'    return OSString::withCString("Realtek");'),
        (408,408,'    return OSString::withCString("N24Air RTL8922AE");'),
        (411,436,''),(453,524,''),
        (528,528,'''    if (!airAttached || !fHalService)
        return super::setLinkStatus(status,activeMedium,speed,data);
    _ifnet *ifq = &fHalService->get80211Controller()->ic_ac.ac_if;'''),
        (540,540,'''            ifq_flush(&ifq->if_snd);
            ifq_clr_oactive(&ifq->if_snd);'''),
        (557,568,'''IOReturn N24AirController::setHardwareAddress(const IOEthernetAddress *)
{
    return kIOReturnUnsupported;
}
'''),
        (569,620,'#include "AirTx.inc"'),
        (621,624,''),
        (128,128,'    return fHalService && airAttached ? getIfp()->iface : nullptr;'),
        (549,549,'''    if (!addrP) return kIOReturnBadArgument;
    if (!airAttached || !fHalService) return kIOReturnNotReady;
    if (IEEE80211_ADDR_EQ(etheranyaddr, fHalService->get80211Controller()->ic_myaddr)) {'''),
        (638,638,'''    if (!airAttached || !fHalService) return kIOReturnNotReady;
    if (!addr && len) return kIOReturnBadArgument;
    return fHalService->getDriverController()->setMulticastList(addr, len);''')])
    change("include/HAL/ItlHalService.cpp",[
        (30,33,'''    if (!this->inner_attr) return false;
    this->inner_gp_attr = lck_grp_attr_alloc_init();
    if (!this->inner_gp_attr) return false;
    this->inner_gp = lck_grp_alloc_init("itlwm_tsleep", this->inner_gp_attr);
    if (!this->inner_gp) return false;
    this->inner_lock = lck_mtx_alloc_init(this->inner_gp, this->inner_attr);
    return this->inner_lock != nullptr;'''),
        (90,96,'''    if (inner_lock) lck_mtx_free(inner_lock, inner_gp);
    if (inner_gp) lck_grp_free(inner_gp);
    if (inner_gp_attr) lck_grp_attr_free(inner_gp_attr);
    if (inner_attr) lck_attr_free(inner_attr);
    inner_lock=nullptr;
    inner_gp=nullptr;
    inner_gp_attr=nullptr;
    inner_attr=nullptr;''')])
    save("rtw/pm.cpp",get("rtw/pm.cpp")[:22]+['#include "AirPower.inc"'])
    core="rtw/hal_rtw89/RTWCore89.cpp"
    change(core,[
        (580,580,'    if (!ic->ic_bss || !ic->ic_media.ifm_cur || !ifp->if_snd.queue) {'),
        (606,606,'#include "../AirTimers.inc"\n'+get(core)[605]),
        (990,1000,'#include "../AirResume.inc"'),
        (182,188,""),
        (205,205,"\n".join(get(core)[181:188]+[get(core)[204]])),
        (269,269,'''    if (sc.sc_ic.ic_hecaps) sc.sc_ic.ic_flags |= IEEE80211_F_HEON;
    if (sc.sc_ic.ic_bss && sc.sc_ic.ic_media.ifm_cur && sc.sc_ic.ic_des_esslen && (sc.sc_ic.ic_flags & IEEE80211_F_RSNON))
        ieee80211_new_state(&sc.sc_ic, IEEE80211_S_SCAN, -1);'''),
        (292,294,'''    if (scanDwellTimer) scanDwellTimer->cancelTimeout();
#ifdef AIRPORT_WCL''')])
    name="include/HAL/RealtekHalFactory.hpp"
    rows="\n".join(get(name))
    rows=rows.replace('#include "../../rtw/hal_rtw88/RTWCore88.hpp"','')
    rows=re.sub(r'    case RealtekHal::Family::RTW88:.*?return new RTWCore88;', '',rows,flags=re.S)
    if "RTWCore88" in rows:raise ValueError("wrong family")
    save(name,rows.splitlines())
    change("rtw/hal_rtw89/driver/Senmiko.c",[(57,61,""),(67,71,"")])
    z.close()
if __name__=="__main__":
    import sys
    adapt(*[Path(t).resolve() for t in sys.argv[1:3]])
