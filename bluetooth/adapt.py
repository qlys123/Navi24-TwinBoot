# SPDX-License-Identifier: GPL-3.0-only
"""N24BT 1.1.0. Adapt the pinned GPL Bluetooth transport, never the firmware."""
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
 for name in ('BtPolicy.hpp','BtVersion.inc','BtInterface.inc','BtRequest.inc','BtEvents.inc','BtSlot.cpp','info.c'):shutil.copyfile(here/name,s/name)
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
  (s/n).write_text('// N24BT 1.1.0, modified by Navi24-TwinBoot on 2026-12-31\n'+x,encoding='utf8',newline='\n')
 h=get('USBDeviceController.hpp')
 h=one(h,'    IOReturn interruptPipeRead(', '    bool n24ClearInterruptStall();\n    IOReturn interruptPipeRead(')
 h=one(h,'    static bool interfaceHas','    static const StandardUSB::ConfigurationDescriptor *selectHCI(IOUSBHostDevice *);\n    static bool interfaceHas')
 h=one(h,'    IOUSBHostDevice *m_pDevice', '''    bool n24ChooseRequest();
    bool m_n24Recipient {false};
    uint16_t m_n24Index {0};
    IOUSBHostDevice *m_pDevice''')
 put('USBDeviceController.hpp',h)
 c=get('USBDeviceController.cpp')
 c=cut(c,'bool USBDeviceController::hasBluetoothHCIInterface','bool USBDeviceController::init(', '#include "BtPolicy.hpp"\n#include "BtInterface.inc"\n\n')
 c=cut(c,'bool USBDeviceController::initConfiguration()', 'bool USBDeviceController::findPipes()', '')
 c=one(c,'        m_pInterface = NULL;', '        OSSafeReleaseNULL(m_pInterface);')
 # Single read re-arm budget, owned by BtEvents.inc. A submit-side stall
 # must not consume a second retry hidden inside this transport.
 c=one(c,'IOReturn USBDeviceController::interruptPipeRead(','''bool USBDeviceController::n24ClearInterruptStall()
{
    return m_pDevice && m_pInterface && m_pInterruptReadPipe &&
        !m_pDevice->isInactive() && !m_pInterface->isInactive() &&
        m_pInterruptReadPipe->clearStall(true)==kIOReturnSuccess;
}

IOReturn USBDeviceController::interruptPipeRead(''')
 c=cut(c,'    if (ret == kIOUSBPipeStalled) {\n        m_pInterruptReadPipe->clearStall(true);',
       '        RTLog("%s io submit failed:', '    if (ret != kIOReturnSuccess) {\n')
 c=one(c,'if (ioStatus == kIOReturnNotResponding || ioStatus == kIOUSBPipeStalled)',
       'if (ioStatus == kIOReturnNotResponding)')
 deadline='    AbsoluteTime deadline;\n    clock_interval_to_deadline(timeout, kMillisecondScale, reinterpret_cast<uint64_t *>(&deadline));\n'
 c=one(c,deadline,'')
 site='    IOReturn ret = m_pInterruptReadPipe->io('
 c=one(c,site,deadline+site)
 c=one(c,'    if (!m_pInterruptReadPipe) {\n        return kIOReturnNotOpen;',
       '    if (size) *size=0;\n    if (!m_pDevice || !m_pInterface || m_pDevice->isInactive() || m_pInterface->isInactive()) return kIOReturnNoDevice;\n    if (!m_pInterruptReadPipe || !mReadBuffer || !buf || !size || !timeout) {\n        return kIOReturnNotOpen;')
 c=one(c,'if (sleepRet != THREAD_AWAKENED)', 'if (sleepRet != THREAD_AWAKENED && !m_interruptResp.completed)')
 c=one(c,'if (transferred == 0)', 'if (transferred == 0 || transferred > buf_size || transferred > mReadBuffer->getLength())')
 c=one(c,'    return m_pInterface->deviceRequest(request, cmd, actualLength, timeout);',
       '''    IOReturn result=m_pInterface->deviceRequest(request,cmd,actualLength,timeout);
    if (result==kIOReturnSuccess && actualLength!=HCI_COMMAND_HDR_SIZE+cmd->len)
        return kIOReturnUnderrun;
    return result;''')
 c=one(c,'bool USBDeviceController::findPipes()\n{','''#include "BtRequest.inc"
bool USBDeviceController::findPipes()
{
    if (!n24ChooseRequest()) return false;''')
 c=one(c,'kRequestTypeClass, kRequestRecipientDevice)',
       'kRequestTypeClass, m_n24Recipient?kRequestRecipientInterface:kRequestRecipientDevice)')
 c=one(c,'        .wIndex = 0,','        .wIndex = m_n24Index,')
 c=one(c,'    uint32_t actualLength = 0;\n    StandardUSB::DeviceRequest request', '''    if (!cmd || !m_pDevice || !m_pInterface || m_pDevice->isInactive() ||
        m_pInterface->isInactive()) return kIOReturnNoDevice;
    uint32_t actualLength = 0;
    StandardUSB::DeviceRequest request''')
 put('USBDeviceController.cpp',c)
 h=get('BtRealtek.hpp')
 h=cut(h,'    bool readChipType(', '    OSData *requestFirmwareData', '    bool n24Version(bool after);\n    uint16_t m_n24Vendor {0};\n\n')
 h=one(h,'    bool setup();','''    bool setup();
    unsigned n24Stage() const {return m_n24Stage;}''')
 h=one(h,'    bool n24Version(bool after);','''    bool n24Version(bool after);
    unsigned m_n24Stage {1};
    bool m_n24Stop {false};''')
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
 c=one(c,'        RTLog("sendHCIRequest(0x%04x) failed:',
        '        if (ret==kIOReturnNotAttached || ret==kIOReturnNoDevice) m_n24Stop=true;\n        RTLog("sendHCIRequest(0x%04x) failed:')
 c=cut(c,'    uint8_t evtBuf[CMD_BUF_MAX_SIZE];','bool BtRealtek::readLocalVersion',
    '#include "BtEvents.inc"\n}\n\n')
 c=one(c,'    uint8_t cmdBuf[CMD_BUF_MAX_SIZE];','''    if (respPayloadLen) *respPayloadLen=0;
    if (m_n24Stop || !m_pUSBDeviceController || !respPayloadLen ||
        !respPayload || !respBufSize || (paramLen && !param) ||
        paramLen+HCI_COMMAND_HDR_SIZE>CMD_BUF_MAX_SIZE) return false;
    uint8_t cmdBuf[CMD_BUF_MAX_SIZE];''')
 for f,stage in [('initConfiguration','Configuration'),('findInterface','Interface'),('findPipes','Pipes')]:
    where='    if (!m_pUSBDeviceController->'+f+'())'
    c=one(c,where,'    m_n24Stage=N24BT::'+stage+';\n'+where)
 c=one(c,'    m_romVersion = 0;', '''    if (m_n24Stage==N24BT::Resident) return true;
    if (!m_icInfo) return false;
    m_n24Stage=N24BT::Chip;
    m_romVersion = 0;''')
 c=one(c,'    m_keyId = 0;', '    if (m_n24Stop) return false;\n    m_keyId = 0;')
 c=one(c,'    char fwFileName[64]', '    if (m_n24Stop) return false;\n    m_n24Stage=N24BT::Data;\n    char fwFileName[64]')
 c=one(c,'    int fragNum =', '    m_n24Stage=N24BT::Upload;\n    int fragNum =')
 put('BtRealtek.cpp',c)
 c='#include "BtPolicy.hpp"\n'+get('RealtekBluetoothFirmware.cpp')
 for msg in ['Failed to open IOUSBHostDevice','Failed to initialize BtRealtek USB transport']:
    where='        RTLog("'+msg+'\\n");'
    c=one(c,where,where+'\n        publishReg(false,"","unknown",0);')
 c=one(c,'    m_pDevice->setProperty("FirmwareLoaded", isSucceed);',
   '''    unsigned stage=m_pBtRealtek ? m_pBtRealtek->n24Stage() : unsigned(N24BT::Open);
    m_pDevice->setProperty("N24BTStage",uint64_t(stage),32);
    if (isSucceed && stage==N24BT::Resident) {
        m_pDevice->setProperty("N24BTResult","resident");
        return;
    }
    m_pDevice->setProperty("N24BTResult",isSucceed ? "verified" : "unconfirmed");
    if (!isSucceed) return;
    m_pDevice->setProperty("FirmwareLoaded", isSucceed);''')
 put('RealtekBluetoothFirmware.cpp',c)
 put('Log.h',get('Log.h').replace('RealtekBluetoothFirmware: ','N24BT: '))
