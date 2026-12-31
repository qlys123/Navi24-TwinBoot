# SPDX-License-Identifier: BSD-3-Clause
"""Offline source adapter for the restricted N24ALC board configuration."""
from pathlib import Path
import hashlib,zipfile,shutil
here=Path(__file__).resolve().parent
def source(path,sha,commit):
 if not __debug__ or hashlib.sha256(path.read_bytes()).hexdigest()!=sha:raise ValueError(path.name)
 z=zipfile.ZipFile(path)
 if z.comment.decode()!=commit:raise ValueError('archive revision')
 return z
def prep(arc,t,only):
 for x in arc.infolist():
  if x.is_dir():continue
  n=x.filename.split('/',1)[1]
  if not only(n):continue
  f=t/n
  if not f.resolve().is_relative_to(t) or f.exists():raise ValueError(n)
  f.parent.mkdir(parents=True,exist_ok=True);f.write_bytes(arc.read(x))
def cut(s,start,end,body):
 assert s.count(start)==1 and s.count(end)==1,(start,end)
 a=s.index(start);b=s.index(end,a)
 return s[:a]+body+s[b:]
def one(s,start,body):
 assert s.count(start)==1,start
 return s.replace(start,body)
from resources import gen
def extract(archive,t):
 with source(archive,'b805e8767647cc75c3e3d6dad8d353a59f8bddcc031f114b6df6a017a8f4d51f','c44a22fb41876e9c19a93e89454e2efa18006735') as z:
  prep(z,t,lambda n:n in ('LICENSE.txt','AppleALC/kern_start.cpp','AppleALC/kern_alc.cpp','AppleALC/kern_alc.hpp','AppleALC/kern_resources.hpp'))
  gen(z,t/'AppleALC')
 for n in ['info.c','N24Audio.hpp','N24Pins.inc']:shutil.copyfile(here/n,t/'AppleALC'/n)
def headers(lilu,sdk,t):
 with source(lilu,'cf6022dec4a965cab344d867b77761858b8ee20c91efd4c86eaa8c89f6ebb57f','e4748cc081bf060302c7d3c44a643ce1d11b7e1d') as z:
  prep(z,t/'deps',lambda x:(x.startswith('Lilu/Headers/') and x.rsplit('/',1)[1] not in ('hde32.h','hde64.h','capstone')) or x in ('Lilu/Library/plugin_start.cpp','LICENSE.txt'))
  cc=t/'deps/Lilu/Library/plugin_start.cpp'
  # Match the printf parameter type used by the two diagnostic messages.
  text=cc.read_text(encoding='utf8')
  assert text.count('%d", error);')==2
  cc.write_text(text.replace('%d", error);','%d", static_cast<int>(error));'),encoding='utf8',newline='\n')
  # Git stores this single header as a relative symlink. Use the archived
  # bytes by their fixed name, without creating or following filesystem links.
  raw=z.read('Lilu-1.7.2/hde/hde64.h')
  (t/'deps/Lilu/Headers/hde64.h').write_bytes(raw)
 with source(sdk,'f028466e8a18cae2e95724152f915a44afc6352a8a80ae3d85567c55b6c1d60d','3f750085caa17ec3a7880f11c11bf4f48cd6a164') as z:
  prep(z,t/'sdk',lambda x:x.startswith('Headers/') or x=='LICENSE.txt')
def adapt(t):
 a=t/'AppleALC'
 pre="// N24ALC 1.0.0, 2026-12-30. Based on AppleALC 1.9.8, see LICENSE.txt.\n"
 p=a/'kern_start.cpp';s=p.read_text(encoding='utf8')
 for k in ('Tiger','Tahoe'):s=one(s,'KernelVersion::'+k,'KernelVersion::Sequoia')
 p.write_text(pre+s,encoding='utf8',newline='\n')
 path=a/'kern_alc.cpp'
 s=path.read_text(encoding='utf8').splitlines()
 edits=[
 (18,18,'''\x23include "kern_resources.hpp"
#include "N24Audio.hpp"
#include "N24Pins.inc"
static bool n24BoardPath(IORegistryEntry *e,uint32_t codec) {
    for (unsigned i=0;e && i<10;++i,e=e->getParentEntry(gIOServicePlane)) {
        auto id=OSDynamicCast(OSNumber,e->getProperty("IOHDACodecVendorID"));
        if (id && id->unsigned32BitValue()!=codec) return false;
        auto name=e->getName();
        if (!name) continue;
        if (!strcmp(name,"HDAU")) return false;
        if (!strcmp(name,"HDEF")) {
            uint32_t ven=0,dev=0;
            return WIOKit::getOSDataValue(e,"vendor-id",ven) &&
                   WIOKit::getOSDataValue(e,"device-id",dev) && n24audio::onboard(ven,dev);
        }
    }
    return false;
}'''),
 (58,68,''),
 (210,246,'''            uint32_t enableAlcDelay=0;
            lilu_get_boot_args("alcdelay",&enableAlcDelay,sizeof(enableAlcDelay));
            ADDPR(kextList)[KextIdIOHDAFamily].switchOff();'''),
 (364,381,'''    uint32_t vendor=0,device=0,ms=0;
    if (provider && WIOKit::getOSDataValue(provider,"vendor-id",vendor) &&
        WIOKit::getOSDataValue(provider,"device-id",device) &&
        lilu_get_boot_args("alcdelay",&ms,sizeof(ms))) {
        uint32_t wait=n24audio::delay(vendor,device,ms);
        if (wait) IOSleep(wait);
    }'''),
 (385,396,''),(412,436,''),(511,513,''),(572,574,''),(578,582,''),
 (686,697,'''            if (pin && ret==kIOReturnSuccess && to==ALCAudioDeviceSleep) {
                hdaCodec->setProperty("alc-sleep-status",kOSBooleanTrue);
            } else if (n24audio::restore(ret==kIOReturnSuccess,pin,sleep,
                       to==ALCAudioDeviceIdle || to==ALCAudioDeviceActive,
                       callbackAlc->orgInitializePinConfig!=0)) {
                if (hdaCodec->setProperty("alc-sleep-status",kOSBooleanFalse)) {
                    auto rc=FunctionCast(initializePinConfig,callbackAlc->orgInitializePinConfig)(hdaCodec,hdaCodec);
                    if (rc!=kIOReturnSuccess && to==ALCAudioDeviceIdle)
                        hdaCodec->setProperty("alc-sleep-status",kOSBooleanTrue);
                    n24Report(rc==kIOReturnSuccess ? n24audio::Restored : n24audio::WakeFailed);
                }
            }'''),
 (715,715,'''            if (codecs[i] && codecs[i]->controller<controllers.size() && controllers[codecs[i]->controller] &&
                 controllers[codecs[i]->controller]->layout>0 && codecs[i]->vendor==0x10ec &&
                 (codecs[i]->codec==0x1220 || codecs[i]->codec==0x1168)) {'''),
 (726,727,'''        if (!n24audio::valid(analogCodec,analogLayout) || !appleLayout ||
            !n24BoardPath(hdaCodec,analogCodec)) return;'''),
 (735,736,'''        if (appleLayout && analogCodec && analogLayout) {
            alcSelf->setProperty("N24AudioLayout",(unsigned long long)analogLayout,32);
            alcSelf->setProperty("N24AudioCodec",(unsigned long long)analogCodec,32);
            n24Report(n24audio::Found);
            auto configList=OSDynamicCast(OSArray,alcSelf->getProperty("HDAConfigDefault"));'''),
 (755,819,'''                    n24Report(n24Pins(configDevice,hdaCodec,config,appleLayout));''')]
 for lo,hi,body in reversed(edits):s[lo-1:hi]=body.splitlines()
 out=pre+'\n'.join(s)+'\n'
 if any(i in out for i in ['onEntitlement','private.audio','eraseRedundantLogs','alcverbs','ALCUserClient']):raise ValueError('unexpected feature')
 path.write_text(out,encoding='utf8',newline='\n')
