"""Draw an original, five-bar audio mark using only the standard library."""
import struct,zlib
from pathlib import Path

def chunk(key,data):
    return struct.pack(">I",len(data))+key+data+struct.pack(">I",zlib.crc32(key+data))

def pixel(x,y):
    if max(abs(x)-.69,0)**2+max(abs(y)-.69,0)**2>.30**2:return (0,0,0,0)
    for i,h in enumerate((.23,.48,.69,.40,.18)):
        if (x-(i-2)*.31)**2+max(abs(y)-h+.095,0)**2<.095**2:
            return (116,229,207,255) if i!=2 else (255,194,111,255)
    return (18,29,36,255)

def image(n):
    data=bytearray()
    for j in range(n):
        data.append(0)
        for i in range(n):
            pts=[pixel(2*(i+u)/n-1,2*(j+v)/n-1) for u in (.25,.75) for v in (.25,.75)]
            data.extend(sum(c)//4 for c in zip(*pts))
    return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',n,n,8,6,0,0,0))+chunk(b'IDAT',zlib.compress(data,9))+chunk(b'IEND',b'')

sizes=[16,24,32,48,64,128,256]
directory=struct.pack('<HHH',0,1,len(sizes))
images=b''
for n in sizes:
    png=image(n)
    directory+=struct.pack('<BBBBHHII',n%256,n%256,0,0,1,32,len(png),6+16*len(sizes)+len(images))
    images+=png
Path(__file__).with_name("DeFormerApp").joinpath("Jonz.ico").write_bytes(directory+images)
