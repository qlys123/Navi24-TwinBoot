"""Independent CPU reference. Optional output is test data for DrawCases.c."""
import sys
import struct
from pathlib import Path
def frames():
    for t in range(4):
        img=bytearray()
        for row in range(360):
            for col in range(640):
                red=(col+11*row+29*t)%256
                green=(col^row^(67*t))%256
                blue=255*((col//16+row//16+t)%2)
                img.extend((red,green,blue,255))
        yield img
if __name__=='__main__':
    pixels=b''.join(frames())
    assert len(pixels)==3686400
    total=sum(i*rgba for i,(rgba,) in enumerate(struct.iter_unpack('<I',pixels),start=1))%(1<<64)
    assert total==0xaf177b2b8e726400
    if len(sys.argv)==2:
        with Path(sys.argv[1]).open('xb') as out:out.write(pixels)
    else:assert len(sys.argv)==1
    print('CPU pixel oracle only. 4 x 640x360 RGBA, 921600 pixels, weighted sum %016x.'%total)
