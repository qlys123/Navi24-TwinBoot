"""Compare boot paths with a synthetic NVMe control. Windows x64, Python 3.11+.
No physical devices, guest OS installation, network or host variable access.
Run on a local test folder produced by satamapped, satamap and sata_vm.py.
"""
from pathlib import Path
import hashlib,sys,os,stat,uuid,struct,zlib,time,json,subprocess,tempfile,threading
from qemu_menu import png
import sata_vm as sv

# Values from a visual inspection of QEMU 11.2 / TCG with the project's
# firmware and full 26-choice direct-install fixture, default B. An unmatched display
# needs a human review. Never assume that two identical blank screens pass.
reference={
    'control':'dc9914439d0cae46e571c0ed7af00a745ee42ecffbbd536b018ad94ff9c95b09',
    'picker':'b319306282be4141fcf6ace27e5b8d3b8f1540620a9e88ae87500356560c9d3e',
    'other_sata':'9d68357424d8b5043891eb7e0cd286b1ca43f11038bed271e99987c93e5f645c',
    'shown':'ade811e6fb69209572245a1bc3e16a20f38d3df7fd9738dcf1e7f1a0ca14c91f',
    'paused':'a9739f8d0eeb48b5fda24786a733ac808e9bdebd012e4404fc7bdbb2098560b6',
    'A':'1d014302f104cf928dd624db157cab00b9b47fbd144b6c41ec53073798353c6a',
    'T':'bdb7f7bfd0eb203e3a2320a03b78c97042698122f242b680631189e55830ace5',
    'R':'d1edebb6b3330f8fd3e26c72a026cbad3dc20cc355f1a79d75d45b0bc9d0566e',
    'B':'977ce384dfeff5ecf2fb36f2a9e8e750cf826fdc7bbbf1bc3e22821469d0d3e7',
    'Z':'252229de074369e540832c32f0a18524cf11ea9e3759f29a00c84e9d549a51b8',
    'Esc':'a4fc6c773013491585a641fc21bc84a689328c29b1890a56df5c3c7bb347a350'
}
def pathok(p):
    p=p.absolute()
    if len(p.drive)!=2 or p.drive[1]!=':' or ',' in str(p) or p.resolve()!=p:
        raise ValueError('Use ordinary local files and directories without links or commas.')
    for node in [p,*p.parents]:
        if node.exists() and node.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError('No junctions or symbolic links for test inputs.')
    return p
def digest(p):
    with pathok(p).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def sha(b):return hashlib.sha256(b).digest()
def guid(n):return uuid.UUID('cd24a554-3502-4ad6-906f-'+str(n).zfill(12)).bytes_le
def pack(b,off,fmt,*a):struct.pack_into('<'+fmt,b,off,*a)
def gpt(cap):
    last=cap//512-1
    mbr=bytearray(512)
    mbr[446:450]=bytes([0,0,2,0])
    mbr[450:454]=bytes([238,255,255,255])
    pack(mbr,454,'II',1,min(last,0xffffffff));mbr[510:]=b'\x55\xaa'
    table=bytearray(16384)
    for i,(ty,lo,hi,txt) in enumerate([
      ('c12a7328-f81f-11d2-ba4b-00a0c93ec93b',2048,206847,'EFI system partition'),
      ('e3c9e316-0b5c-4db8-817d-f92df00215ae',206848,239615,'Microsoft reserved partition'),
      ('ebd0a0a2-b9e5-4433-87c0-68b6b72699c7',239616,last-2048,'Synthetic blank data')]):
        pack(table,i*128,'16s16sQQQ72s',uuid.UUID(ty).bytes_le,guid(i+1),lo,hi,0,txt.encode('utf-16le'))
    def head(primary):
        a=bytearray(512)
        pack(a,0,'8sIIIIQQQQ16sQIII',b'EFI PART',65536,92,0,0,1 if primary else last,last if primary else 1,34,last-33,guid(0),2 if primary else last-32,128,128,zlib.crc32(table))
        pack(a,16,'I',zlib.crc32(a[:92]));return a
    return bytes(mbr+head(1)+table),bytes(table+head(0))
def esp(marker):
    # Fresh 100 MiB FAT32 ESP with two copies of our display-only control.
    sectors=204800;reserved=32;fps=1576;base=reserved+fps*2
    assert fps*128>=sectors-base+2 and sectors-base>=65525
    vol=bytearray(512*sectors)
    boot=bytearray(512);boot[:11]=b'\xeb\x58\x90TWINLAB '
    pack(boot,11,'HBHBHHBHHHII',512,1,reserved,2,0,0,0xf8,0,63,255,2048,sectors)
    pack(boot,36,'IHHIHH',fps,0,0,2,1,6);pack(boot,64,'BBBI11s8s',128,0,41,0x33662211,b'CONTROL    ',b'FAT32   ');boot[510:]=b'\x55\xaa'
    fs=bytearray(512);pack(fs,0,'I',0x41615252);pack(fs,484,'III',0x61417272,0xffffffff,0xffffffff);fs[510:]=b'\x55\xaa'
    for x in (0,6):vol[x*512:x*512+1024]=boot+fs
    fat=bytearray(fps*512);pack(fat,0,'II',0x0ffffff8,0xffffffff)
    def put(start,p):
        n=(len(p)+511)//512
        for j in range(start,start+n):pack(fat,4*j,'I',j+1 if j<start+n-1 else 0x0fffffff)
        off=(base+start-2)*512;vol[off:off+len(p)]=p
    def entry(short,first,att=0x10,size=0):
        assert len(short)<=11
        b=bytearray(32);pack(b,0,'11sB',short.ljust(11,b' '),att);pack(b,26,'HI',first,size);return b
    def dot(i,j):return entry(b'.',i)+entry(b'..',j)
    alias=b'MICROS~1   '
    def name():
        ck=0
        for k in alias:ck=(((ck&1)<<7)+(ck>>1)+k)&255
        s=('Microsoft\0'.ljust(13,'\uffff')).encode('utf-16-le')
        return struct.pack('<B10sBBB12sH4s',0x41,s[:10],15,0,ck,s[10:22],0,s[22:])
    n=(len(marker)+511)//512
    put(2,entry(b'CONTROL',0,8)+entry(b'EFI',3))
    put(3,dot(3,0)+entry(b'BOOT',4)+name()+entry(alias,5))
    put(4,dot(4,3)+entry(b'BOOTX64 EFI',7,32,len(marker)))
    put(5,dot(5,3)+entry(b'BOOT',6))
    put(6,dot(6,5)+entry(b'BOOTMGFWEFI',7+n,32,len(marker)))
    put(7,marker);put(7+n,marker)
    vol[reserved*512:base*512]=fat+fat
    assert len(vol)==sectors*512;return bytes(vol)

def marker(h,zig):
    """Build the display-only test marker. Do not use any Windows binaries."""
    src=Path(__file__).resolve().with_name('DualMarker.c')
    obj=h/'Message.obj';target=h/'Message.efi'
    def cc(*args):
        subprocess.run([str(zig),*args],cwd=h,check=True,timeout=90,
                       creationflags=subprocess.CREATE_NO_WINDOW)
    cc('cc','-target','x86_64-windows-gnu','-nostdlib','-fno-asynchronous-unwind-tables',
       '-Os','-ffreestanding','-fshort-wchar','-mno-red-zone','-fno-stack-protector',
       '-fno-builtin','-Wall','-Werror','-c',str(src),'-o',str(obj))
    cc('lld-link','/subsystem:efi_application','/entry:efi_main','/nodefaultlib',
       '/machine:x64','/dynamicbase','/fixed:no','/timestamp:0','/out:'+str(target),str(obj))
    blob=target.read_bytes()
    assert blob[:2]==b'MZ' and 512<len(blob)<8192
    return blob

def make(h,zig):
    disk=h/'control.qcow2'
    cap=1024209543168;first,end=gpt(cap)
    contents=esp(marker(h,zig))
    rows=[(off,len(b),b,sha(b)) for off,b in [(0,first),(1048576,contents),(cap-len(end),end)]]
    sv.write_qcow(disk,cap,rows)
    print('Control guest bytes',cap,'one synthetic FAT32 ESP, blank data and no OS.')
    return disk
def image_header(path,n):
    p=pathok(path)
    if not p.is_file() or p.suffix!='.qcow2':raise ValueError('Missing file-only test image.')
    with p.open('rb') as f:
        hdr=struct.unpack('>IIQIIQIIQQIIQ',f.read(72))
    # Require a self-contained QCOW2 v2 image with no external backing,
    # snapshots or encryption. All writes, if any, go to temporary overlays.
    assert hdr[:6]==(0x514649fb,2,0,0,16,n) and hdr[6]==0 and hdr[-2:]==(0,0)
def expect(d,name,ref):
    val=digest(d/(name+'.png'))
    if val!=reference[ref]:
        raise RuntimeError('Inspect '+d.name+'/'+name+'.png, visual reference mismatch '+val)
def run(h,qm,sata,disk,case):
    d=pathok(h/('pair-'+case))
    d.mkdir()
    code=pathok(qm/'share/edk2-x86_64-code.fd')
    v=pathok(qm/'share/edk2-i386-vars.fd')
    nv=d/'nv.fd'
    with nv.open('xb') as f:f.write(v.read_bytes())
    args=[str(pathok(qm/'qemu-system-x86_64.exe')),'-L',str(qm/'share'),'-machine','q35','-accel','tcg','-nodefaults','-vga','std','-m','1024','-display','none','-qmp','stdio','-net','none','-no-reboot',
        '-drive',f'if=pflash,format=raw,readonly=on,file={code}','-drive','if=pflash,format=raw,file=nv.fd',
        '-drive',f'if=none,id=labmac,file={sata},format=qcow2,snapshot=on','-device','ide-hd,drive=labmac,bus=ide.0,bootindex='+('2' if case=='nv' else '1'),
        '-drive',f'if=none,id=labwin,file={disk},format=qcow2,snapshot=on','-device',('ide-hd,drive=labwin,bus=ide.1' if case=='compare' else 'nvme,drive=labwin,serial=TESTNVME01')+',bootindex='+('1' if case=='nv' else '2')]
    if case in ('keyboard','mouse','wheel'):
        # Force the keyboard and mouse through an external USB hub. No PS/2
        # controller, tablet or passthrough device available to the guest.
        args[args.index('q35')]='q35,i8042=off'
        args+=['-device','qemu-xhci,id=board','-device','usb-hub,bus=board.0,port=1',
            '-device','usb-kbd,bus=board.0,port=1.1','-device','usb-mouse,bus=board.0,port=1.2']
    print('Testing',case,'both disk files on isolated Q35 with temporary overlays, no network',flush=True)
    with (d/'qemu.log').open('xb') as log:
        proc=subprocess.Popen(args,cwd=d,creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0),stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=log)
        timer=threading.Timer(45,proc.kill)
        timer.daemon=True
        timer.start()
        def receive():
            while True:
                b=proc.stdout.readline()
                if not b:raise RuntimeError('QEMU stopped. See qemu.log')
                r=json.loads(b)
                if not r.get('event'):return r
        def send(cmd,**kv):
            req={'execute':cmd}
            if kv:req['arguments']=kv
            proc.stdin.write((json.dumps(req)+'\n').encode());proc.stdin.flush()
            r=receive()
            if 'return' not in r: raise RuntimeError(str(r))
            return r['return']
        def key(k):send('send-key',keys=[{'type':'qcode','data':k}])
        def point(k,**args):
            send('input-send-event',events=[{'type':k,'data':args}]);time.sleep(.25)
        def click(button):
            point('btn',button=button,down=True);point('btn',button=button,down=False)
        def snap(n):send('screendump',filename=n+'.ppm')
        def stats(stage):
            a=send('query-blockstats')
            out={x['device']:{k:x['stats'][k] for k in ['rd_bytes','wr_bytes','wr_operations']} for x in a if x.get('device') in ('labmac','labwin')}
            print(stage,out,flush=True)
            (d/(stage+'.json')).write_text(json.dumps(out),'ascii')
            return out
        try:
            assert 'QMP' in receive()
            send('qmp_capabilities')
            time.sleep(6.4);snap('first');stats('pre')
            if case=='nv':
                time.sleep(1.5);snap('control')
            else:
                if case=='keyboard':
                    for k in ['left','down','right','up','home','end','esc','left']:
                        key(k);time.sleep(.35);snap('again' if k=='left' and (d/'left.ppm').exists() else k)
                    key('ret')
                elif case in ('mouse','wheel'):
                    point('rel',axis='x',value=12)
                    click('right' if case=='mouse' else 'wheel-up')
                    snap('choose')
                    click('left')
                elif case=='pause':
                    key('spc');time.sleep(.6);snap('hold')
                    key('1');time.sleep(10.5);snap('paused')
                    key('a')
                elif case=='auto':
                    # Wait out only the selector. Stop before the OpenCore timeout.
                    time.sleep(4.7)
                elif case=='letter':
                    key('w')
                else:
                    key('b')
                time.sleep(2.5);snap('picker')
                if case=='after':
                    key('spc');time.sleep(.75);snap('aux')
                time.sleep(1.0);snap('stable')
            seen=stats('post')
            send('quit');proc.wait(8)
        finally:
            timer.cancel()
            if proc.poll() is None:proc.kill();proc.wait()
    for img in d.glob('*.ppm'):png(img)
    assert set(seen)=={'labmac','labwin'} and seen['labwin']['rd_bytes']>0
    if case!='nv':assert seen['labmac']['rd_bytes']>0
    assert all(x['wr_bytes']==x['wr_operations']==0 for x in seen.values())
    if case=='nv':
        expect(d,'first','control');expect(d,'control','control')
    elif case=='compare':
        expect(d,'picker','other_sata');expect(d,'stable','other_sata')
    else:
        expect(d,'picker','picker')
        if case=='pause':
            expect(d,'hold','paused');expect(d,'paused','paused')
        if case=='keyboard':
            for name,selection in zip(('left','down','right','up','home','end','esc','again'),
                                       ('A','T','R','B','A','Z','Esc','A'),strict=True):
                expect(d,name,selection)
        if case in ('mouse','wheel'):
            expect(d,'choose','T' if case=='mouse' else 'A')
        if case=='after':expect(d,'aux','shown')
        expect(d,'stable','shown' if case=='after' else 'picker')
    print('PASS',case,'expected display and no guest writes to either disk',flush=True)
    return seen

def main():
    if sys.platform!='win32' or not __debug__ or sys.version_info<(3,11) or len(sys.argv)!=4:
        raise SystemExit('Windows Python 3.11+, without -O. dual_disk.py TEST_FOLDER QEMU_FOLDER ZIG_EXE')
    d,qm,zig=map(lambda v:pathok(Path(v)),sys.argv[1:])
    sata=d/'SATA-blank-test.qcow2'
    for file in [d/'SataTest.map',qm/'qemu-system-x86_64.exe',qm/'share/edk2-x86_64-code.fd',
                 qm/'share/edk2-i386-vars.fd',zig]:
        if not pathok(file).is_file():raise FileNotFoundError(file)
    image_header(sata,1000204886016)
    sv.audit(d,sata)
    h=pathok(Path(tempfile.mkdtemp(prefix='dual-',dir=d)))
    print('Test output under',h.name,flush=True)
    disk=make(h,zig)
    image_header(disk,1024209543168)
    images=(sata,disk)
    before=[digest(p) for p in images]
    counts={}
    try:
        for case in ['nv','sata','pause','letter','auto','compare','after','keyboard','mouse','wheel']:
            counts[case]=run(h,qm,sata,disk,case)
    finally:
        assert before==[digest(p) for p in images], 'Base image content changed'
        print('Both base images are byte-for-byte unchanged.',flush=True)
    (h/'counts.json').write_text(json.dumps(counts,indent=2),'ascii')
    print('PASS 10 isolated dual-disk runs. No real hardware or operating system result.')
if __name__=='__main__':
    main()
