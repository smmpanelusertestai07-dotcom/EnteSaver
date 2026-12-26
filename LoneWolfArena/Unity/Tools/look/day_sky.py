# A day sky for a hall whose roof is open or glass (an idea, not used by the game): half a turn round, laid round twice, and from the
# horizon up to straight above.   python3 Tools/look/day_sky.py <out.png>      (2048 x 512)
import sys, math, numpy as np
from day_card import *
STOPS=[(0,"3179C2"),(38,"3F8ACF"),(100,"62A8DE"),(170,"97C9EA"),(225,"C3E0F0"),(256,"D6EAF4")]
class Sky(Day):
    def __init__(s,clouds,w=2048,h=1024,seed=11):
        s.h,s.w=h,w; s.k=h/384.; s.random=np.random.RandomState(seed); s.row=(np.arange(h)+.5)/h*256
        s.p=np.repeat(ramp(s.row,STOPS)[:,None,:],w,1).astype(np.float32)
        v=fbm(h,w,60,420,5,s.random); e=np.linspace(0,1,w)[None]; v=v*(1-smooth(.8,1,e))+np.roll(fbm(h,w,60,420,5,s.random),0,1)*0+v[:,:1]*smooth(.8,1,e)
        v=smooth(.55,.9,v)*np.interp(s.row,[0,60,150,230],[.10,.34,.30,.05])[:,None]; s.p=s.p*(1-v[...,None])+v[...,None]
        for (x,el,wide,high,seed) in clouds:          # x and el in degrees, sizes in degrees
            d=w/180.; base=h-el*(h/90.)
            for off in (-180,0,180): s.cloud((x+off)*d/s.k,base/s.k,wide*d/s.k,high*(h/90.)/s.k,seed)
CLOUDS=[(18,9,34,7,31),(52,11,26,6,37),(96,9,40,8,41),(140,10,30,7,43),(170,8,28,6,47),(30,18,46,15,3),(84,24,30,9,8),(124,17,56,17,11),(166,27,34,10,13),(60,40,30,8,19),(8,42,26,7,29),(112,46,34,9,53),(150,55,24,6,59)]
if __name__=='__main__':
    from PIL import Image
    s=Sky(CLOUDS); Image.fromarray(np.rint(np.clip(s.p,0,1)*255).astype(np.uint8)).resize((2048,512),Image.BOX).save(sys.argv[1])
