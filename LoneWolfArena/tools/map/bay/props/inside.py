"""the test NoPlantHangsOverTheGroundOrGrowsThroughAThing in seconds: which soft plant stands inside the foot of which thing"""
import struct,sys,math
sys.dont_write_bytecode=True; sys.path.insert(0,__import__('os').path.dirname(__import__('os').path.abspath(__file__)))
import place as P
O=sys.argv[1]; T=P.Things(O+'/props/things.bytes'); d=open(O+'/props/stands.bytes','rb').read(); n=struct.unpack_from('<I',d,8)[0]
S=[struct.unpack_from('<HbB7f',d,16+32*q) for q in range(n)]
soft=('banana_plant','bamboo','grass','flowers','reeds','rice','lotus'); bad=0
big=[s for s in S if not T.plant[s[0]] and not T.names[s[0]].startswith('banyan') and not s[2]&1]
for s in S:
    if T.names[s[0]] not in soft: continue
    x,y,z=s[3:6]
    for t in big:
        dx,dz=x-t[3],z-t[5]
        if abs(dx)+abs(dz)>24 or abs(y-t[4])>1: continue
        c,q=math.cos(t[6]),math.sin(t[6]); u=dx*c-dz*q; v=-(dx*q+dz*c); lo,hi=T.lo[t[0]],T.hi[t[0]]
        if u>lo[0]*t[7] and u<hi[0]*t[7] and v>lo[2]*t[9] and v<hi[2]*t[9]: bad+=1; print(T.names[s[0]],round(x,2),round(y,2),round(z,2),'in',T.names[t[0]],[round(k,2) for k in t[3:]],'u',round(u,2),'of',round(lo[0]*t[7],2),round(hi[0]*t[7],2),'v',round(v,2),'of',round(lo[2]*t[9],2),round(hi[2]*t[9],2))
print(O[-40:],'inside:',bad,'of',len(S))
