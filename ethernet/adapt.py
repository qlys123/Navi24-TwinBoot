# SPDX-License-Identifier: GPL-2.0-only
"""N24Ether for RTL8125, based on RTL812xLucy v.1.1.4, 2026-12-30.
No prebuilt objects, tool user client, MAC overrides or controller firmware
are distributed by this generator. The on-disk SDK stays in the build tree.
"""
import hashlib,json,re,zipfile
from pathlib import Path

UPSTREAM="a828dff21755d4ae9edf28e88c5c9c8598ecf0cef7677efd9b60c5990fa94da0"
REVISION="c887d18228bf5a434a631775408eecf780398025"
def validate(ok,why):
    if not ok: raise ValueError(why)
def save(dest,body):
    dest.parent.mkdir(parents=True,exist_ok=True)
    dest.write_bytes(body if isinstance(body,bytes) else (body.rstrip()+"\n").encode("utf8"))

def replace_tables(body,tree):
    # Only data tables used by the released driver. Keep their original
    # sizes and call sites, but provide storage in a separate object.
    pattern=r'static\s+const\s+u16\s+(\w+)\s*\[\s*\]\s*=\s*\{([^}]+)\}\s*;'
    layout=[];fields=[];off=32
    def table(m):
        nonlocal off
        if m[1]=="phy_mcu_ram_code_8125d_1_efuse":
            return ""  # Unreferenced routine, absent from upstream executable.
        raw=re.sub(r'/\*.*?\*/|//[^\n]*','',m[2],flags=re.S)
        data=b''.join(int(k.strip(),0).to_bytes(2,'little') for k in raw.split(',') if k.strip())
        idx=len(layout);num=len(data)//2
        name="page_%02d"%idx
        fields.append("    alignas(16) unsigned short %s[%d];"%(name,num))
        layout.append(dict(page=idx,offset=off,size=len(data),sha256=hashlib.sha256(data).hexdigest()))
        off+=(len(data)+15)&~15
        return "static const u16 (&%s)[%d] = n24Factory.%s;"%(m[1],num,name)
    validate(len(re.findall(r'rtl8125_set_phy_mcu_8125d_1_efuse\s*\(',body))==1,'efuse routine used')
    body=re.sub(r'static void\s+rtl8125_set_phy_mcu_8125d_1_efuse\([^}]+\}', '',body)
    body,n=re.subn(pattern,table,body)
    validate(n==27 and len(layout)==26 and sum(p['size'] for p in layout)==88066,'unexpected controller tables')
    info="// SPDX-License-Identifier: GPL-2.0-only\n"
    save(tree/"N24Tables.hpp",info+"""struct N24Factory {
    char mark[32];
"""+"\n".join(fields)+"\n};\nstatic_assert(sizeof(N24Factory)==%d,\"controller table layout\");\n"%off+"extern const N24Factory n24Factory;")
    save(tree/"N24Tables.cpp",info+"""#include "N24Tables.hpp"
__attribute__((used,section("__TEXT,__n24ether"),aligned(16)))
const N24Factory n24Factory={"N24E-RTL8125-FW-SLOT-v1"};
""")
    save(tree/"tables.json",json.dumps(dict(length=off,pages=layout),indent=2))
    return '#include "N24Tables.hpp"\n'+body

def derive(archive,tree):
    validate(hashlib.sha256(archive.read_bytes()).hexdigest()==UPSTREAM,'source digest')
    edits=changes()
    prefix="// N24Ether: published modifications of 2026-12-30, see ethernet/adapt.py.\n"
    seen=set()
    with zipfile.ZipFile(archive) as z:
        validate(z.comment.decode()==REVISION,'source revision')
        for entry in z.infolist():
            if entry.is_dir():continue
            f=entry.filename.split('/',1)[1]
            if not f.startswith(('RTL812xLucy/','MacKernelSDK/Headers/')):continue
            if 'RTL812xUserClient' in f:continue
            out=tree/f
            validate(out.resolve().is_relative_to(tree) and not out.exists(),'path or duplicate '+f)
            b=z.read(entry)
            if f.startswith('MacKernelSDK/') or not f.endswith(('.cpp','.hpp')):save(out,b);continue
            text=b.decode('utf-8-sig').replace('\r','')
            name=out.name
            if name=='rtl812xx.cpp':
                text=replace_tables(text,out.parent)
            elif name in edits:
                seen.add(name)
                rows=text.splitlines()
                for lo,hi,value in sorted(edits[name],reverse=True):
                    validate(1<=lo<=hi<=len(rows),name)
                    rows[lo-1:hi]=value.splitlines()
                text="\n".join(rows)
            # Keep the original copyright, avoid conflicts with legacy class names.
            text=re.sub(r'\bRTL8125\b','N24Ether',text)
            save(out,prefix+text)
    validate(seen==edits.keys(),'missing source file')
    for f in ('N24Link.inc','N24Link.h'):
        save(tree/'RTL812xLucy'/f,(Path(__file__).parent/'driver'/f).read_text('utf8'))
    print('Prepared pinned RTL812xLucy source, 26 empty table ranges; no HW reads.')

def changes():
    return {
      "RTL812xLucy.hpp":[
          (23,23,'#include "N24Link.h"'),(183,184,''),(196,196,''),
          (365,365,''),(430,430,''),(513,513,'    N24Link n24Link;'),(538,539,'')],
      "RTL812xLucy.cpp":[
          (226,227,'    mapper=nullptr;\n    n24Link.reset();'),
          (270,270,'    freePhyResources();\n    RELEASE(mapper);'),
          (287,287,'''    result=false;
    clear_mask((__M_CAST_M | __PROMISC_M), &stateFlags);'''),
          (292,292,'''    if (!pciDevice || pciDevice->configRead16(kIOPCIConfigVendorID)!=0x10ec ||
        pciDevice->configRead16(kIOPCIConfigDeviceID)!=0x8125) {
        pciDevice=nullptr;'''),
          (394,394,'''    if (timerSource) timerSource->cancelTimeout();
    if (netif) {
        if (test_bit(__ENABLED,&stateFlags)) disable(netif);'''),
          (420,420,'    freePhyResources();\n    RELEASE(mapper);'),
          (454,454,'''    if (!commandGate || powerStateOrdinal>=kPowerStateCount || powerStateOrdinal==powerState) {'''),
          (460,465,'''    commandGate->runAction(powerStateOrdinal==kPowerStateOff ?
                          setPowerStateSleepAction : setPowerStateWakeAction);'''),
          (506,506,'''    if (!netif || netif!=this->netif || !timerSource || !interruptSource ||
        !pciDevice || pciDevice->isOpen() || !pciDevice->open(this)) {'''),
          (510,510,''),
          (517,517,'''        if (!selectedMedium || !setCurrentMedium(selectedMedium) ||
            !setSelectedMedium(selectedMedium)) {
            pciDevice->close(this);
            goto done;
        }'''),
          (529,529,'''    clear_bit(__POLL_MODE, &stateFlags);
    n24Link.reset();
    timerSource->setTimeoutMS(1000);'''),
          (567,567,'    timerSource->cancelTimeout();\n    n24Link.reset();'),
          (575,575,'    setLinkStatus(kIONetworkLinkValid);'),
          (1052,1055,'''    if (!medium || medium->getIndex()>=MIDX_COUNT ||
        mediumTable[medium->getIndex()]!=medium) return kIOReturnBadArgument;
    if (!setSelectedMedium(medium) || !setCurrentMedium(medium)) return kIOReturnError;
    if (test_bit(__ENABLED,&stateFlags) && powerState==kPowerStateOn) setLinkDown();'''),
          (1084,1084,'    if (maxSize>=68+VLAN_ETH_HLEN && maxSize<=kMaxPacketSize) {'),
          (1094,1098,'''        tp->eee.tx_lpi_timer=mtu+ETH_HLEN+0x20;
        if (test_bit(__ENABLED,&stateFlags) && powerState==kPowerStateOn) {
            setLinkDown();
            timerSource->cancelTimeout();
            rtl812xRestart();
        }'''),
          (1284,1284,''),
          (1289,1297,'''    if (status==0xffffffff || !test_bit(__ENABLED,&stateFlags) ||
        powerState!=kPowerStateOn || !netif) return;
    n24Link.reset();
    if (!(status & LinkStatus)) {
        if (test_bit(__LINK_UP,&stateFlags)) setLinkDown();
    } else {'''),
          (1336,1337,'    }\n    timerSource->setTimeoutMS(1000);'),
          (1338,1338,''),
          (1675,1675,'    deadlockWarn=0;\n    n24Link.reset();'),
          (1692,1692,'''    const auto *selected=getSelectedMedium();
    rtl812xSetPhyMedium(tp,selected?selected->getIndex():MIDX_AUTO);
    if (test_bit(__ENABLED,&stateFlags))timerSource->setTimeoutMS(1000);'''),
          (1697,1731,'#include "N24Link.inc"'),
          (1745,1749,'')],
      "RTL812xLucyHardware.cpp":[
          (118,118,'''    if (!ethCtlr) return kIOReturnBadArgument;
    if (ethCtlr->pciDevice && ethCtlr->pciPMCtrlOffset) {'''),
          (129,129,'''    ethCtlr->powerState=kPowerStateOn;
    ethCtlr->n24Link.reset();
    if (ethCtlr->timerSource && test_bit(__ENABLED,&ethCtlr->stateFlags))
        ethCtlr->timerSource->setTimeoutMS(1000);
    return kIOReturnSuccess;'''),
          (139,139,'''    if (!ethCtlr) return kIOReturnBadArgument;
    ethCtlr->powerState=kPowerStateOff;
    ethCtlr->n24Link.reset();
    if (ethCtlr->timerSource) ethCtlr->timerSource->cancelTimeout();
    if (ethCtlr->pciDevice && ethCtlr->pciPMCtrlOffset) {'''),
          (488,488,'''    const auto *selected=getSelectedMedium();
    rtl812xSetPhyMedium(tp,selected?selected->getIndex():MIDX_AUTO);'''),
          (535,535,'''    rtl812xEnable();
    n24Link.reset();
    if (test_bit(__ENABLED,&stateFlags))timerSource->setTimeoutMS(1000);''')],
      "RTL812xLucySetup.cpp":[
          (22,22,''),
          (227,227,'    if (!mediumDict) return false;\n    {'),
          (253,253,'    result=false;\n    RELEASE(mediumDict);'),
          (310,310,'''    if (workLoop->addEventSource(interruptSource)!=kIOReturnSuccess) {
        RELEASE(interruptSource);
        goto error1;
    }'''),
          (318,318,'''    if (workLoop->addEventSource(timerSource)!=kIOReturnSuccess) {
        RELEASE(timerSource);
        goto error2;
    }'''),
          (564,569,''),(625,626,'    statData=nullptr;'),
          (707,712,'    statData=nullptr;'),
          (804,855,'')]
    }
