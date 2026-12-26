import sys,glob,os,re
from PIL import Image,ImageDraw
# sheet.py <dir> <out.jpg> <scale> name1 [name2...]: each name a row per view; before | after next to each other when both exist
d,out,scale=sys.argv[1],sys.argv[2],float(sys.argv[3]); names=sys.argv[4:]
files=glob.glob(d+'/*.ppm'); rows={}
for f in files:
    n,v,view,k=os.path.basename(f)[:-4].split('~'); rows.setdefault((n,view),{}).setdefault(v,{})[int(k)]=f
order=['behind','side','left','front','q','ql','top']
want=os.environ.get('VIEWS'); want=want.split(',') if want else order
lines=[]
for n in names:
    ks=[k for k in rows if re.fullmatch(n,k[0]) and k[1] in want]; ks.sort(key=lambda k:(k[0],order.index(k[1]) if k[1] in order else 9))
    for k in ks:
        for v in ('before','after'):
            if v in rows[k] and (not os.environ.get('ONLY') or os.environ['ONLY']==v): lines.append((k,v,[rows[k][v][i] for i in sorted(rows[k][v])]))
ims=[]
for (n,view),v,fs in lines:
    r=[Image.open(f) for f in fs]; r=[i.resize((int(i.width*scale/2),int(i.height*scale/2)),Image.LANCZOS) for i in r]; ims.append((n+' '+view+' '+v,r))
if os.environ.get('GRID'): # single pictures side by side
    g=int(os.environ['GRID']); flat=[(t,i) for t,r in ims for i in r]; ims=[]
    for a in range(0,len(flat),g): ims.append(('\n'.join(''),[ (lambda t,i:(ImageDraw.Draw(i).text((3,2),t,fill=(150,0,0)),i)[1])(t,i) for t,i in flat[a:a+g]]))
W=max(sum(i.width for i in r) for _,r in ims); H=sum(r[0].height for _,r in ims)
S=Image.new('RGB',(W,H),(255,255,255)); y=0; dr=ImageDraw.Draw(S)
for t,r in ims:
    x=0
    for i in r: S.paste(i,(x,y)); x+=i.width
    dr.text((4,y+2),t,fill=(150,0,0)); y+=r[0].height
S.save(out,quality=88); print(out,S.size)
