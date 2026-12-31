"""Build an isolated QCOW2 v2 test file from the file-only recipe and run TCG.
No physical device, host NVRAM, network or UEFI registration. Stdlib, Python 3.10+.
Reference https://www.qemu.org/docs/master/interop/qcow2.html
"""
import sys,pathlib,struct,hashlib,zlib,time,subprocess,uuid,shutil
from qemu_menu import png
P=pathlib.Path
B=65536
SPAN=B//8
MASK=1<<63
def recipe(d):
    rows=[]
    with (d/'SataTest.map').open('rb') as fp:
        n,=struct.unpack('<Q',fp.read(8));assert n==1000204886016
        while pair:=fp.read(12):
            start,length=struct.unpack('<qi',pair)
            if length>0:
                assert length<32*1024**2
                v=fp.read(length);assert len(v)==length
                digest=hashlib.sha256(v).digest()
            else:
                assert -512<length<0
                name=fp.read(-length).decode('utf8')
                assert name.startswith(('Loader/','Installer/')) and '..' not in name and ':' not in name
                v=(d/name).resolve();assert v.is_relative_to(d) and v.is_file()
                length,=struct.unpack('<q',fp.read(8))
                assert v.stat().st_size==length
                digest=fp.read(32)
            rows.append((start,length,v,digest))
    end=0
    for start,size,*_ in sorted(rows,key=lambda x:x[0]):
        assert start>=end and size>0 and start+size<=n
        end=start+size
    return n,rows
def blocks(src,size):
    if isinstance(src,bytes):yield src;return
    with src.open('rb') as f:
        while b:=f.read(4194304):yield b
def build(d):
    n,rows=recipe(d)
    path=d/'SATA-blank-test.qcow2'
    image=write_qcow(path,n,rows)
    print('PASS two real FAT32 volumes in a standalone QCOW2 test file, guest bytes',n,'host bytes',path.stat().st_size,flush=True)
    return image

def write_qcow(path,n,rows):
    """File-only writer shared with the synthetic NVMe control in dual_disk.py."""
    assert path.suffix=='.qcow2' and not path.exists() and n>0 and n%512==0
    d=path.parent
    end=0
    for start,size,*_ in sorted(rows,key=lambda row:row[0]):
        assert start>=end and size>0 and start+size<=n
        end=start+size
    indices=set()
    for where,size,*_ in rows:indices.update(range(where//B,(where+size-1)//B+1))
    groups=sorted(set(i//SPAN for i in indices))
    count=(n+B*SPAN-1)//(B*SPAN)
    assert count*8<=B
    links={group:(19+i)*B for i,group in enumerate(groups)}
    loc={v:(19+len(groups)+i)*B for i,v in enumerate(sorted(indices))}
    capacity=19+len(groups)+len(indices)
    assert capacity<=16*B//2 and shutil.disk_usage(d).free>capacity*B+1024**3
    with path.open('xb+') as dst:
        dst.truncate(capacity*B)
        head=struct.pack('>IIQIIQIIQQIIQ',0x514649fb,2,0,0,16,n,0,count,B,2*B,1,0,0)
        assert len(head)==72
        dst.write(head);dst.seek(B)
        dst.write(b''.join(struct.pack('>Q',links[g]|MASK if g in links else 0) for g in range(count)))
        dst.seek(2*B);dst.write(b''.join(struct.pack('>Q',(3+i)*B) for i in range(16)))
        dst.seek(3*B);dst.write(b'\0\1'*capacity)
        for group,pos in links.items():
            dst.seek(pos);dst.write(b''.join(struct.pack('>Q',loc[v]|MASK if v in loc else 0) for v in range(group*SPAN,(group+1)*SPAN)))
        for start,size,src,digest in sorted(rows,key=lambda x:x[0]):
            here=loc[start//B]+start%B
            assert here+size-1==loc[(start+size-1)//B]+(start+size-1)%B
            dst.seek(here)
            h=hashlib.sha256()
            for b in blocks(src,size):
                h.update(b);dst.write(b)
            assert dst.tell()==here+size and h.digest()==digest
    return path
def audit(d,path):
    n,rows=recipe(d)
    with path.open('rb') as f:
        def at(p,k):
            f.seek(p);z=f.read(k);assert len(z)==k;return z
        assert at(0,4)==b'QFI\xfb' and int.from_bytes(at(24,8),'big')==n
        def table(p):
            addr=int.from_bytes(at(p,8),'big')
            assert addr&MASK
            return addr^(1<<63)
        def addr(g):
            return table(table(B+8*(g//B//SPAN))+8*((g//B)%SPAN))+g%B
        def read(g,l):
            start=addr(g);assert start+l-1==addr(g+l-1)
            return at(start,l)
        audit_readback(d,n,rows,read)

def audit_readback(d,n,rows,read):
    """Verify GPT, both filesystems and the bytes served at each virtual offset."""
    t=None
    for idx in (1,n//512-1):
        hd=read(idx*512,512)
        assert hd[:8]==b'EFI PART' and zlib.crc32(hd[:16]+bytes(4)+hd[20:92])==int.from_bytes(hd[16:20],'little')
        tx=read(int.from_bytes(hd[72:80],'little')*512,16384)
        assert zlib.crc32(tx)==int.from_bytes(hd[88:92],'little') and (t is None or tx==t)
        t=tx
    plan=(d/'Installer/N24DISK.TXT').read_text().splitlines()
    assert uuid.UUID(bytes_le=hd[56:72])==uuid.UUID(plan[1])
    for i,key in enumerate(['e3c9e316','c12a7328','ebd0a0a2','48465300']):
        row=t[i*128:(i+1)*128]
        assert str(uuid.UUID(bytes_le=row[:16])).startswith(key)
        if i:assert uuid.UUID(bytes_le=row[16:32])==uuid.UUID(plan[i+1])
        a,b=struct.unpack_from('<QQ',row,32)
        if 1<=i<=2:
            bs=read(a*512,512)
            assert bs[82:90]==b'FAT32   ' and bs[71:82].strip()==(b'N24EFI' if i==1 else b'NAVI24')
            assert struct.unpack_from('<II',bs,28)==(a,b-a+1)
        if i==3:assert (b-a+1)*512==int(plan[6])
    print('PASS main/backup GPT, offsets, type, UUID linkage and FAT32 boot sectors. OS partition intentionally empty.',flush=True)
    count=0
    for start,size,src,digest in rows:
        h=hashlib.sha256()
        for a in range(start,start+size,4194304):
            h.update(read(a,min(start+size-a,4194304)))
        assert h.digest()==digest
        count+=int(isinstance(src,P))
    import media_seals
    locations={};digests={}
    for start,size,src,digest in rows:
        if not isinstance(src,P):continue
        name=src.relative_to(d).as_posix()
        if name.startswith('Installer/'):key=name[len('Installer/'):]
        elif name.startswith('Loader/EFI/'):key=name[len('Loader/'):]
        else:continue
        assert key not in locations
        locations[key]=(start,size)
        digests[key]=digest.hex()
    def get_small(name):
        start,size=locations[name];assert 0<size<1024*1024
        return read(start,size)
    media_seals.audit(get_small,digests,full=True,sata=True)
    print('PASS virtual sector read-back of all',count,'media files and filesystem records.',flush=True)
def boot(qemu,d,p,key):
    assert key in ('a','b','r','t','f','w','s','m','c','l','k','h','v','g','e','d','p','n','j','y','i','o','q','u','x','z','ret')
    assert p.is_file() and p.suffix=='.qcow2' and ',' not in str(p)
    out=d/('UEFI-'+key);out.mkdir(exist_ok=True)
    code=qemu/'share/edk2-x86_64-code.fd'
    (out/'nv.fd').write_bytes((qemu/'share/edk2-i386-vars.fd').read_bytes())
    args=[str(qemu/'qemu-system-x86_64.exe'),'-L',str(qemu/'share'),'-machine','q35','-accel','tcg','-nodefaults','-vga','std','-m','1024','-display','none','-monitor','stdio','-net','none','-drive',f'if=pflash,format=raw,readonly=on,file={code}','-drive','if=pflash,format=raw,file=nv.fd','-drive',f'if=none,id=sata0,file={p},format=qcow2,snapshot=on','-device','ide-hd,drive=sata0,bus=ide.0,bootindex=1','-no-reboot']
    with (out/'monitor.log').open('wb') as log:
        proc=subprocess.Popen(args,cwd=out,creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0),stdin=subprocess.PIPE,stdout=log,stderr=subprocess.STDOUT)
        def send(s):
            if proc.poll()!=None:raise RuntimeError('QEMU exited; inspect monitor.log')
            proc.stdin.write((s+'\n').encode());proc.stdin.flush()
        try:
            time.sleep(6);send('screendump menu.ppm')
            time.sleep(.3);send('sendkey '+key)
            time.sleep(2.6);send('screendump picker.ppm')
            time.sleep(2.5);send('screendump later.ppm')
            time.sleep(.3);send('quit');proc.wait(8)
        finally:
            if proc.poll()==None:proc.kill();proc.wait()
    for f in out.glob('*.ppm'):png(f)
    print('Menu capture',key,'with no virtual USB and no network. Inspect the screen images to determine the result.')
if __name__=='__main__':
    folder=P(sys.argv[1]).resolve();qemu=P(sys.argv[2]).resolve()
    if sys.argv[3]=='build':
        disk=build(folder);audit(folder,disk);boot(qemu,folder,disk,'b')
    elif sys.argv[3]=='audit':audit(folder,folder/'SATA-blank-test.qcow2')
    else:boot(qemu,folder,folder/'SATA-blank-test.qcow2',sys.argv[3])
