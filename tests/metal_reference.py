"""Recalculate the CPU oracle independently. This is NOT GPU proof."""
def main():
    mask=0xffffffff;result=0
    for r in range(8):
        seed=(0x19b32a0d^(r*2654435761))&mask
        for i in range(1<<20):
            x=((i*1664525+seed)^((i^seed)*2246822519))&mask
            result+=((x^(x>>16))*3266489917)&mask
    assert result==0x0040009472239a00
    print('CPU integer oracle: 8388608 words, sum %016x. Not a Metal execution.'%result)
if __name__=='__main__':main()
