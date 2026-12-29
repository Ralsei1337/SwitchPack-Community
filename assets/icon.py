import math,struct,zlib,binascii,pathlib
art=pathlib.Path(__file__).parent

def chunk(typ,d):
 return struct.pack('>I',len(d))+typ+d+struct.pack('>I',binascii.crc32(typ+d))
def pixel(x,y):
 if (max(0,abs(x-24)-13)**2+max(0,abs(y-24)-13)**2)>121:return (0,0,0,0)
 def arrow(x,y):return (9.3<=x<=30 and 12.9<=y<=18.8) or (22<=x<36 and abs(y-16)<(36-x)*0.84 and (x>=28 or abs(y-16)>28-x))
 if arrow(x,y):return (92,175,255,255)
 if arrow(48-x,48-y):return(255,100,122,255)
 return(18,28,45,255)

def png(n):
 a=bytearray()
 for y in range(n):
  a.append(0)
  for x in range(n):
   vals=[pixel((x+(i+.5)/3)*48/n,(y+(j+.5)/3)*48/n) for i in range(3) for j in range(3)]
   a.extend(sum(v)//9 for v in zip(*vals))
 return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',n,n,8,6,0,0,0))+chunk(b'IDAT',zlib.compress(bytes(a),9))+chunk(b'IEND',b'')
sizes=[16,24,32,48,64,128,256];head=struct.pack('<HHH',0,1,len(sizes));data=b''
for n in sizes:
 p=png(n);head+=struct.pack('<BBBBHHII',n%256,n%256,0,0,1,32,len(p),6+16*len(sizes)+len(data));data+=p
(art/'pack.ico').write_bytes(head+data)
