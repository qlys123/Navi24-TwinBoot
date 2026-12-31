"""Unpack the audited GPL driver revision to a private, clean build directory."""
from pathlib import Path,PurePosixPath
import hashlib,zipfile,sys,re

sha='01190210cef52880eb9059a805c69577c574dba142e1cba7131d01c8a461ece2'
tag='eaeab26ffd9b8842ba4c47134f1687d868a0ae47'
def extract(archive,target):
    if not hashlib.sha256(archive.read_bytes()).hexdigest()==sha:raise ValueError('source archive digest')
    if target.exists() or target.resolve()!=target:raise ValueError('new physical staging directory required')
    with zipfile.ZipFile(archive) as z:
        assert z.comment==tag.encode() and len(z.infolist())<3500
        assert sum(i.file_size for i in z.infolist())<240000000
        keep={}
        for i in z.infolist():
            if i.is_dir():continue
            base,rel=i.filename.split('/',1)
            assert base=='AirportRTW-2.3.3' and i.external_attr>>28 in (0,8)
            assert all(m not in PurePosixPath(rel).parts for m in ('.','..','')) and PurePosixPath(rel).as_posix()==rel
            assert re.fullmatch(r'[A-Za-z0-9_().+\x20/-]+',rel) and rel.casefold() not in keep
            if not rel.startswith(('MacKernelSDK/Headers/','include/','rtw/','rtw80211/')) and not rel=='LICENSE':continue
            if rel in ['rtw/Info.plist','rtw/RTWNetworkUserClient.cpp','rtw/RTWNetworkUserClient.hpp']:continue
            if rel.endswith(('.a','.zip','.o','.dylib','.DS_Store')):continue
            if '/firmware/' in rel or rel.startswith('rtw/hal_rtw88/') or rel.endswith('/fw_blobs89.c'):continue
            if '/driver/rtw885' in rel or rel.endswith(('.bin','.plist','.zip')):continue
            t=target/rel
            assert t.resolve().is_relative_to(target)
            keep[rel.casefold()]=(t,i)
        for dest,i in keep.values():
            dest.parent.mkdir(exist_ok=True,parents=True)
            with dest.open('xb') as f:f.write(z.read(i))
    print('Prepared',len(keep),'files, source SHA and tag verified. No bundled user networks or SDK archives.')
if not __debug__:raise RuntimeError("Assertions must be enabled")
if __name__=='__main__':extract(*[Path(n).resolve() for n in sys.argv[1:3]])
