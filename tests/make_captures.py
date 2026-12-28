"""Builds small recordings with known content for Tests.cs."""
import struct, sys, os
PC, MILL = bytes([2,0,0,0,0,10]), bytes([2,0,0,0,0,12])
A, B = bytes([192,168,10,10]), bytes([192,168,10,12])
def ip(src, dst, proto, body): return struct.pack('>BBHHHBBH', 0x45,0,20+len(body),0,0,64,proto,0)+src+dst+body
def tcp(sp, dp, seq, data, fl=0x18): return struct.pack('>HHIIBBHHH', sp,dp,seq,0,0x50,fl,1000,0,0)+data
def eth(d, s, t, body): return (d+s+struct.pack('>H',t)+body).ljust(60, b'\0')
arp = eth(b'\xff'*6, PC, 0x806, struct.pack('>HHBBH',1,0x800,6,4,1)+PC+A+b'\0'*6+B)
door = bytes.fromhex('2768000000000900'); beat = bytes.fromhex('0700000000000000')
P = [(0,arp),(.1,eth(MILL,PC,0x800,ip(A,B,6,tcp(49191,1122,1,b'',2)))),(.2,eth(MILL,PC,0x800,ip(A,B,6,tcp(49191,1122,2,door)))),
     (.3,eth(PC,MILL,0x800,ip(B,A,6,tcp(1122,49191,5,b'',0x10))))]
P += [(1+i*.5, eth(PC,MILL,0x800,ip(B,A,6,tcp(1122,49191,10+8*i,beat)))) for i in range(4)]
P += [(4, eth(b'\xff'*6, MILL, 0x800, ip(b'\0'*4, b'\xff'*4, 17, struct.pack('>HHHH',68,67,12,0)+b'boot')))]
out = sys.argv[1]; T0 = 1700000000
with open(os.path.join(out,'test.pcap'),'wb') as f:
    f.write(struct.pack('<IHHiIII',0xA1B2C3D4,2,4,0,0,65535,1))
    for t,d in P: f.write(struct.pack('<IIII',T0+int(t),round(t%1*1e6),len(d),len(d))+d)
def block(t, body): body = body.ljust((len(body)+3)//4*4, b'\0'); n = 12+len(body); return struct.pack('<II',t,n)+body+struct.pack('<I',n)
with open(os.path.join(out,'test.pcapng'),'wb') as f:
    f.write(block(0x0A0D0D0A, struct.pack('<IHHq',0x1A2B3C4D,1,0,-1)))
    f.write(block(1, struct.pack('<HHI',1,0,0)+struct.pack('<HHB3x',9,1,7)+struct.pack('<HH',0,0)))
    Q = P[:3]+[(P[2][0]+.00001,P[2][1])]+P[3:]
    for t,d in Q:
        v = T0*10**7+round(t*1e7); f.write(block(6, struct.pack('<IIIII',0,v>>32,v&0xffffffff,len(d),len(d))+d))
