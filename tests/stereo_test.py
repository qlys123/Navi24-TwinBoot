"""Inspect the generated diagnostic PCM without opening an audio device."""
from pathlib import Path
import struct,sys,wave
p=Path(sys.argv[1])
with wave.open(str(p),'rb') as w:
    assert w.getnchannels()==2 and w.getframerate()==48000 and w.getsampwidth()==2
    assert w.getnframes()==96000 and p.stat().st_size==384044
    samples=list(struct.iter_unpack('<hh',w.readframes(96000)))
for side in (0,1):
    data=[pair[side] for pair in samples]
    assert data[side*48000:side*48000+9600]==[0]*9600
    assert not any(data[:side*48000]) and not any(data[side*48000+38400:])
    assert 690<=max(data)<=700 and -700<=min(data)<=-690
    burst=data[side*48000+9600:side*48000+38400]
    assert 299<=sum(a<=0 and b>0 for a,b in zip(burst,burst[1:]))<=300
    assert max(abs(a-b) for a,b in zip(data,data[1:]))<=47
assert [p[0] for p in samples[:48000]]==[p[1] for p in samples[48000:]]
print('PASS 48000 Hz PCM, 500 Hz signal per channel, isolated L/R, ramps and silent gaps, peak <= 700/32768. No playback.')
