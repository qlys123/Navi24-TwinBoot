# SPDX-License-Identifier: GPL-3.0-only
"""N24BT 1.0.0. Adapt the pinned GPL Bluetooth transport, never the firmware."""
from pathlib import Path
import hashlib,zipfile,shutil
here=Path(__file__).resolve().parent
sha='a9a79f3ea132f75cb29ed60409b2627e4f1528c63bb0c7dd920ad97253185bc6'
rev='0319e7de44884608cebc514351a2d80be369d3f2'
def extract(archive,s):
 if not __debug__ or hashlib.sha256(archive.read_bytes()).hexdigest()!=sha:raise ValueError('unverified upstream')
 s.mkdir()
 with zipfile.ZipFile(archive) as z:
  assert z.comment.decode()==rev
  for name in ('LICENSE','LICENCE.rtlwifi_firmware.txt','BtRealtek.cpp','BtRealtek.hpp',
      'RealtekBluetoothFirmware.cpp','RealtekBluetoothFirmware.hpp','FwData.h','Hci.h','Log.h',
      'USBDeviceController.cpp','USBDeviceController.hpp','linux.h','zutil.c','zutil.h'):
   n='RealtekBluetoothFirmware-1.0.3/'+('' if name.startswith('LIC') else 'RealtekBluetoothFirmware/')+name
   (s/name).write_bytes(z.read(n))
 for name in ('BtPolicy.hpp','BtVersion.inc','BtInterface.inc','BtSlot.cpp','info.c'):shutil.copyfile(here/name,s/name)
def cut(s,start,end,body):
 assert s.count(start)==1 and s.count(end)==1,(start,end)
 i=s.index(start);j=s.index(end,i)
 return s[:i]+body+s[j:]
def one(s,old,new):
 if s.count(old)!=1:raise ValueError(old)
 return s.replace(old,new)
def adapt(s):
 def get(n):return (s/n).read_text(encoding='utf-8-sig')
 def put(n,x):
  (s/n).write_text('// N24BT 1.0.0, modified by Navi24-TwinBoot on 2026-12-30\n'+x,encoding='utf8',newline='\n')
 h=get('USBDeviceController.hpp')
 h=one(h,'    static bool interfaceHas','    static const StandardUSB::ConfigurationDescriptor *selectHCI(IOUSBHostDevice *);\n    static bool interfaceHas')
 put('USBDeviceController.hpp',h)
 c=get('USBDeviceController.cpp')
 c=cut(c,'bool USBDeviceController::hasBluetoothHCIInterface','bool USBDeviceController::init(', '#include "BtPolicy.hpp"\n#include "BtInterface.inc"\n\n')
 c=cut(c,'bool USBDeviceController::initConfiguration()', 'bool USBDeviceController::findPipes()', '')
 c=one(c,'        m_pInterface = NULL;', '        OSSafeReleaseNULL(m_pInterface);')
 c=one(c,'if (sleepRet != THREAD_AWAKENED)', 'if (sleepRet != THREAD_AWAKENED && !m_interruptResp.completed)')
 c=one(c,'if (transferred == 0)', 'if (transferred == 0 || transferred > buf_size || transferred > mReadBuffer->getLength())')
 c=one(c,'    return m_pInterface->deviceRequest(request, cmd, actualLength, timeout);',
       '''    IOReturn result=m_pInterface->deviceRequest(request,cmd,actualLength,timeout);
    if (result==kIOReturnSuccess && actualLength!=HCI_COMMAND_HDR_SIZE+cmd->len)
        return kIOReturnUnderrun;
    return result;''')
 put('USBDeviceController.cpp',c)
 h=get('BtRealtek.hpp')
 h=cut(h,'    bool readChipType(', '    OSData *requestFirmwareData', '    bool n24Version(bool after);\n    uint16_t m_n24Vendor {0};\n\n')
 put('BtRealtek.hpp',h)
 c=get('BtRealtek.cpp')
 c=cut(c,'static const RtlVendorCmd kRtlChipSubver','static const RtlVendorCmd kRtlSecProj',
    '#include "BtPolicy.hpp"\n#include <mach/mach_time.h>\n#include <kern/clock.h>\n')
 c=cut(c,'    /* 8723A */','    /* 8922A */','')
 c=cut(c,'    /* 8852BT / 8852BE-VT */','};\n\nstatic const void *rtlIovPullData','')
 c=cut(c,'bool BtRealtek::readChipType(', 'OSData *BtRealtek::requestFirmwareData', '#include "BtVersion.inc"\n\n')
 c=cut(c,'    bool droppedFw = false;', '    m_romVersion = 0;',
  '''    u8 regVal[2] = {0};
    m_icInfo = nullptr;
    if (!n24Version(false)) {
        RTLog("N24BT: no supported 8922A ROM response, leaving controller alone\\n");
        return false;
    }
''')
 c=cut(c,'    if (lmpSubver == RTL_ROM_LMP_8852A && hciRev == 0x000c)', '    snprintf(m_loadedFwName,',
  '''    snprintf(fwFileName, sizeof(fwFileName), "%s.bin", m_icInfo->fw_name);
    fwData = requestFirmwareData(fwFileName, false);
    if (!fwData) return false;
''')
 c=cut(c,'    bool ok = false;\n    switch (m_icInfo->lmp_subver)', '\n    OSSafeReleaseNULL(fwData);\n    OSSafeReleaseNULL(cfgData);',
 '    bool ok = m_icInfo->lmp_subver==RTL_ROM_LMP_8922A && setupRtl8723b(fwData,cfgData);\n')
 c=cut(c,'    HciRpReadLocalVersion ver {};','bool BtRealtek::setupRtl8723a','    return n24Version(true);\n}\n\n')
 c=one(c,'if (respLen != sizeof(dlResp) || dlResp.status != 0)', 'if (respLen != sizeof(dlResp) || dlResp.status != 0 || !N24BT::ack(dlCmd.index,dlResp.index))')
 c=one(c,'data += RTL_FRAG_LEN;', 'data += fragLen;')
 c=one(c,'&tmp, sizeof(tmp), &payloadLen, HCI_INIT_TIMEOUT)', '&tmp, sizeof(tmp), &payloadLen, HCI_CMD_TIMEOUT)')
 c=one(c,'    IOReturn ret = m_pUSBDeviceController->sendHCIRequest(cmd, timeout);',
     '''    const uint64_t start = mach_absolute_time();
    IOReturn ret = m_pUSBDeviceController->sendHCIRequest(cmd, timeout);''')
 c=one(c,'        ret = m_pUSBDeviceController->interruptPipeRead(evtBuf, sizeof(evtBuf), &actLen, timeout);',
     '''        uint64_t ns=0;
        absolutetime_to_nanoseconds(mach_absolute_time()-start,&ns);
        if (ns/1000000ULL >= timeout) return false;
        const uint32_t remain=timeout-static_cast<uint32_t>(ns/1000000ULL);
        ret=m_pUSBDeviceController->interruptPipeRead(evtBuf,sizeof(evtBuf),&actLen,remain);''')
 c=one(c,'        if (actLen >= HCI_EVENT_HDR_SIZE', '''        if (!N24BT::complete(evtBuf,actLen)) continue;
        if (evtBuf[0]==HCI_EV_HARDWARE_ERROR) return false;
        if (actLen >= HCI_EVENT_HDR_SIZE''')
 put('BtRealtek.cpp',c)
 c=get('RealtekBluetoothFirmware.cpp')
 c=one(c,'    m_pDevice->setProperty("FirmwareLoaded", isSucceed);',
   '''    m_pDevice->setProperty("N24BTResult",isSucceed ? "verified" : "unconfirmed");
    m_pDevice->setProperty("FirmwareLoaded", isSucceed);''')
 put('RealtekBluetoothFirmware.cpp',c)
 put('Log.h',get('Log.h').replace('RealtekBluetoothFirmware: ','N24BT: '))
