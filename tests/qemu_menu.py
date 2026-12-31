"""Run only the file-backed UEFI menus under QEMU TCG. No network, no host disks."""
import os,sys,struct,zlib,subprocess,time,hashlib,pathlib
P=pathlib.Path
def png(p):
    def chunk(k,s):
        return struct.pack('>I',len(s))+k+s+struct.pack('>I',zlib.crc32(k+s))
    with p.open('rb') as f:
        assert f.readline()==b'P6\n'
        w,h=map(int,f.readline().split())
        assert f.readline()==b'255\n'
        raw=b''.join(b'\0'+f.read(3*w) for _ in range(h))
    data=b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',w,h,8,2,0,0,0))+chunk(b'IDAT',zlib.compress(raw))+chunk(b'IEND',b'')
    p.with_suffix('.png').write_bytes(data)
    print(p.stem,w,h,hashlib.sha256(data).hexdigest()[:12], flush=True)
def test(qemu, image, dest, key):
    assert key in ('a','b','w','r','t','f','s','m','c','l','k','h','v','g','e','d','p','n','j','y','i','o','q','u','x','z','ret') and image.is_file() and image.suffix.lower()=='.img' and ',' not in str(image)
    dest.mkdir(parents=True,exist_ok=True)
    code=qemu/'share'/'edk2-x86_64-code.fd'
    t=qemu/'share'/'edk2-i386-vars.fd'
    nv=dest/'nv.fd'
    nv.write_bytes(t.read_bytes() if t.exists() else b'\xff'*(4194304-code.stat().st_size))
    args=[str(qemu/'qemu-system-x86_64.exe'),'-L',str(qemu/'share'),'-machine','q35','-accel','tcg','-nodefaults','-vga','std','-m','1024','-display','none','-monitor','stdio','-net','none',
        '-drive',f'if=pflash,format=raw,readonly=on,file={code}','-drive','if=pflash,format=raw,file=nv.fd',
        '-device','qemu-xhci','-drive',f'if=none,id=usb0,file={image},format=raw,snapshot=on','-device','usb-storage,drive=usb0,bootindex=1','-no-reboot']
    with (dest/'monitor.log').open('wb') as log:
        proc=subprocess.Popen(args,cwd=dest,creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0),stdin=subprocess.PIPE,stdout=log,stderr=subprocess.STDOUT)
        def cmd(s):
            if proc.poll()!=None:raise RuntimeError('QEMU exited. See monitor.log')
            proc.stdin.write((s+'\n').encode());proc.stdin.flush()
        try:
            time.sleep(5.5);cmd('screendump one.ppm')
            time.sleep(1);cmd('screendump menu.ppm')
            time.sleep(0.4);cmd('sendkey '+key)
            time.sleep(0.65);cmd('screendump chain.ppm')
            time.sleep(2);cmd('screendump picker.ppm')
            time.sleep(2.4);cmd('screendump ready.ppm')
            time.sleep(0.2);cmd('quit');proc.wait(8)
        finally:
            if proc.poll()==None:proc.kill();proc.wait()
    for f in dest.glob('*.ppm'):png(f)
if __name__=='__main__':
    test(*(P(x).resolve() for x in sys.argv[1:4]),sys.argv[4])
