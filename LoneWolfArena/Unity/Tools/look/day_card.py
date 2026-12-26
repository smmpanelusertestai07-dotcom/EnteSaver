# A bright day behind the lobby's stage: yard_card.py's works in other paints under a blue sky with white clouds: every shape and every cloud comes
# from numbers and seeded noise, no photo and no other picture goes in.
#   python3 Tools/look/day_card.py <out.png>      writes the card of Resources/Art/UI/lobby_skyline.png (2048 x 384, with its soft edges)
import sys, math, numpy as np
import yard_card as yc
from yard_card import rgb, ramp, soft, smooth, Card
CLEAR=[(0,"2F7FC4"),(60,"3F8ECF"),(140,"66ABDD"),(220,"97CBEA"),(290,"C2E2F2"),(345,"DDEFF6"),(384,"DDEFF6")]
def fbm(h,w,high,wide,octs,rnd):
    out=np.zeros((h,w),np.float32); a=1.;t=0
    for o in range(octs):
        gh,gw=int(h/high)+3,int(w/wide)+3; g=rnd.random_sample((gh,gw)).astype(np.float32); r,c=np.arange(h)/high,np.arange(w)/wide; r0,c0=r.astype(int),c.astype(int)
        fr,fc=smooth(0,1,r-r0)[:,None],smooth(0,1,c-c0)[None,:]
        out+=a*((g[r0][:,c0]*(1-fr)+g[r0+1][:,c0]*fr)*(1-fc)+(g[r0][:,c0+1]*(1-fr)+g[r0+1][:,c0+1]*fr)*fc); t+=a; a*=.55; high=max(high*.5,1.01); wide=max(wide*.5,1.01)
    return out/t
class Day(Card):
    def __init__(s,h=384,w=2048,seed=7,clouds=()):
        s.h,s.w=h,w; s.k=h/384.; s.random=np.random.RandomState(seed); s.row=(np.arange(h)+.5)/s.k
        s.p=np.repeat(ramp(s.row,CLEAR)[:,None,:],w,1).astype(np.float32)
        # high thin veils
        v=fbm(h,w,26*s.k,240*s.k,5,s.random); v=smooth(.52,.86,v)*np.interp(s.row,[0,120,260,340],[.32,.42,.28,0])[:,None]
        s.p=s.p*(1-v[...,None])+v[...,None]
        for c in clouds: s.cloud(*c)
        s.air=soft(s.p,6*s.k,60*s.k)
    def cloud(s,x,base,wide,high,seed,veil=0.):
        """a heap of white puffs with a flat foot: x and foot in card pixels (2048 x 384), the sun up right"""
        k=s.k; r=np.random.RandomState(seed); x,base,wide,high=x*k,base*k,wide*k,high*k
        r0,r1,c0,c1=int(max(base-high*1.3,0)),int(min(base+high*.2,s.h)),int(max(x-wide*.66,0)),int(min(x+wide*.66,s.w))
        if r1<=r0 or c1<=c0: return
        yy,xx=np.mgrid[r0:r1,c0:c1]+.5; B=5.; E=np.zeros(xx.shape,np.float64); n=int(46+wide/k/7); ph=r.uniform(0,6.28)
        for q in range(n):
            o=r.uniform(-1,1); top=max((1-abs(o)**1.6)*(.45+.55*math.sin(2.6*o+ph)**2),.05); lift=r.uniform(0,1)**.75*top; size=high*r.uniform(.13,.30)*(1.15-.5*lift)*(1-.35*abs(o))
            cx=x+o*wide*.5; cy=base-size*.45-lift*(high-size); d=((xx-cx)/(size*1.2))**2+((yy-cy)/size)**2; E+=np.exp(B*np.maximum(1-d,-3))
        F=(np.log(np.maximum(E,1e-9))/B).astype(np.float32); h,w=F.shape
        g=fbm(h,w,max(high*.17,2.2),max(high*.21,2.2),5,r)-.5; g2=fbm(h,w,max(high*.5,3),max(high*.7,3),4,r)-.5
        H=F+g*.95+g2*.5; foot=np.clip((base+high*.10*g2*3-yy)/(high*.12),0,1); a=smooth(-.05,.45,H)*smooth(0,1,foot)
        z=np.sqrt(np.maximum(soft(H,max(high*.012,1),max(high*.012,1))+.12,0))*high*.42; gy,gx=np.gradient(z); nl=1/np.sqrt(gx*gx+gy*gy+1); lx,ly,lz=.52,-.68,.52
        d=np.clip((-gx*lx-gy*ly+lz)*nl,0,1); low=np.clip((base-yy)/high,0,1)
        lit=np.clip((.30+.80*d)*(.52+.58*low**.6)+.06,0,1)[...,None]
        c=rgb("8FA9C4")*(1-lit)+rgb("FFFFFF")*lit; hz=np.interp(base/k,[140,310],[0,.5]); sky=s.p[r0:r1,c0:c1]; c=c*(1-hz)+rgb("D6E9F3")*hz
        a=(a*(1-veil))[...,None]; s.p[r0:r1,c0:c1]=sky*(1-a)+c.astype(np.float32)*a
    def ground(s):
        first=int(math.ceil(s.at(0.,94.,-.2)[1])); c=ramp(s.row[first:],[(353,"BFD9E4"),(366,"9DBBC8"),(384,"7F9CAA")])[:,None,:]; s.p[first:]=s.p[first:]*.2+c*.8
def paints():
    yc.HAZE,yc.HAZE_FROM,yc.MIST=.0030,96.,2.0
    yc.WALL,yc.BRICK,yc.ROOF,yc.PANE,yc.LEAF,yc.WOOD,yc.SUNLIT="C9D3D6","B9694C","5E87A6","55798F","4E8B4A","6E6A5C","FFF6E2"
def paint(clouds,seed=7,lit=False):
    paints(); d=Day(seed=seed,clouds=clouds)
    if not lit: d.lit=lambda *a:None
    d.yard(); return np.dstack([np.clip(d.p,0,1),d.alpha()])
CL=[(120,288,300,50,23),(560,302,320,40,17),(1230,300,360,42,19),(1720,308,300,34,29),(790,268,330,66,5),(1900,262,420,86,13),(390,196,560,138,3),(1040,128,300,52,8),(1500,206,640,160,11)]
if __name__=='__main__':
    from PIL import Image
    Image.fromarray(np.rint(paint(CL)*255).astype(np.uint8),'RGBA').save(sys.argv[1],optimize=True)
