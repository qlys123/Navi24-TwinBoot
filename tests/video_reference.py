"""Decode the bundled synthetic samples as NV12 in memory. No input from the camera, user media or network."""
import hashlib,pathlib,re,struct,subprocess,sys
base=pathlib.Path(__file__).resolve().parents[1]/'native'
data=(base/'VideoSample.h').read_text(encoding='ascii')
expected=[(180,128,128),(162,44,142),(131,156,44),(112,72,58),(84,184,198),(65,100,212),(35,212,114)]
check=(base/'BarCheck.h').read_text(encoding='ascii')
assert [tuple(map(int,g)) for g in re.findall(r'\{(\d+),(\d+),(\d+)\}',check)]==expected
def read(n):
    text=re.search(r'unsigned char '+n+r'\[\]\s*=\s*\{([^}]*)\}',data)
    assert text
    return bytes(int(v,16) for v in re.findall(r'0x([0-9a-f]{2})',text.group(1)))
xpos=[80,266,450,633,815,1000,1190]
assert ','.join(map(str,xpos)) in check
for codec,count in [('h264',2),('hevc',3)]:
    parts=[read(codec+'_p'+str(i)) for i in range(count)]
    raw=read(codec+'_frame')
    while raw:
        size=struct.unpack_from('>I',raw)[0]
        assert 0<size<=len(raw)-4
        parts.append(raw[4:4+size]);raw=raw[4+size:]
    stream=b''.join(b'\0\0\0\1'+s for s in parts)
    nv=subprocess.run([sys.argv[1],'-nostdin','-loglevel','error','-threads','1','-f',codec,'-i','pipe:0','-frames:v','1','-an','-pix_fmt','nv12','-f','rawvideo','pipe:1'],input=stream,capture_output=True,check=True,timeout=30).stdout
    assert len(nv)==1280*720*3//2
    matrix=[[nv[140*1280+x],*nv[790*1280+(x&~1):790*1280+(x&~1)+2]] for x in xpos]
    assert [tuple(g) for g in matrix]==expected
    print('PASS',codec,hashlib.sha256(nv).hexdigest(),matrix,flush=True)
