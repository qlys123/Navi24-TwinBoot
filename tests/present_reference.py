# SPDX-License-Identifier: BSD-3-Clause
"""Independent integer reference, no display, Metal or macOS API calls."""
def frame(f):
    assert 0 <= f < 8
    words = [0xff000000 | (12+y//32)<<16 | (23+y//16)<<8 | (42+x//32)
             for y in range(288) for x in range(512)]
    for k in range(8):
        cx = 88+48*k
        color = 0xff273a53
        if k <= f:
            color = 0xff000000 | (52+6*k)<<16 | (219-6*k)<<8 | (168+11*k)
        for y in range(28,240):
            dy = max(abs(y-138)-17-9*k,0)
            if dy > 7: continue
            for x in range(cx-19,cx+20):
                dx = max(abs(x-cx)-12,0)
                if dx**2+dy**2 <= 49: words[y*512+x] = color
    for y in range(248,251):
        start = y*512+64
        filled = 48*(f+1)
        words[start:start+384] = [0xff5edeca]*filled+[0xff293a52]*(384-filled)
    return words
if __name__ == '__main__':
    total = 0
    for f in range(8):
        image = frame(f)
        assert len(image)==512*288 and len(set(image)) > 100
        total += sum(i*p for i,p in enumerate(image,1+f*512*288))
    expected = total % (1<<64)
    assert expected == 0x6f4c1fde8a4d3968
    print('CPU BGRA reference only, 1179648 pixels, checksum %016x' % expected)
