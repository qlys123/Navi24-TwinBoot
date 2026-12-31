# SPDX-License-Identifier: BSD-3-Clause
"""Independent reference for the two Metal command queues. Pure CPU."""
s = 0
for phase in range(6):
    for lane in range(2):
        seed = (0xB91D7205 ^ ((phase*2+lane+1)*0x9E3779B9)) % 2**32
        s += sum((i*0x45D9F3B ^ seed) % 2**32 for i in range(2**20))
if s != 0x005FFFF854E00000:
    raise SystemExit('transfer reference mismatch')
print('CPU only', format(s, '016x'))
