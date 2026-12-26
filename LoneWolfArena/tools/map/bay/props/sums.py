"""what each thing costs over the whole map: stands, triangles of its forms, in which set it is drawn"""
import struct,sys,collections
O=sys.argv[1]; d=open(O+'/props/things.bytes','rb').read(); n=struct.unpack_from('<i',d,4)[0]; at=8; T=[]
for _ in range(n):
    k=d[at]; name=d[at+1:at+1+k].decode(); at+=1+k; plant=d[at]==1; m=d[at+1]; at+=2+24*m
    a,b,c,e,f,g=struct.unpack_from('<6H',d,at); at+=12+14*(a+c+f)+6*(b+e+g); T.append((name,plant,b,e,g))
s=open(O+'/props/stands.bytes','rb').read(); q=struct.unpack_from('<I',s,8)[0]; N=collections.Counter(struct.unpack_from('<H',s,16+32*i)[0] for i in range(q))
S=collections.Counter(); L=[]
for i,(name,plant,near,far,afar) in enumerate(T):
    k=N[i]; kind='Landmark' if not plant and afar==0 else 'Wide(cards)' if not plant else 'Grass' if far==near else 'Wide(plant far)'; t={'Landmark':far,'Wide(cards)':afar,'Grass':near,'Wide(plant far)':far}[kind]; S[kind]+=k*t; L.append((k*t,name,k,kind,near,far,afar))
for l in sorted(L,reverse=True)[:int(sys.argv[2])]: print('%6d %-16s x%4d %-16s near %4d far %4d cards %3d'%l)
print(dict(S))
