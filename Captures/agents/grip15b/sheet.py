# sheet.py <dir> <prefix> <n> <out> [crop x0 y0 x1 y1 fractions] [cols]
import sys
from PIL import Image, ImageDraw
d,pre,n,out=sys.argv[1],sys.argv[2],int(sys.argv[3]),sys.argv[4]
cr=[float(x) for x in sys.argv[5:9]] if len(sys.argv)>8 else None
cols=int(sys.argv[9]) if len(sys.argv)>9 else 4
ims=[]
ref=Image.open('D:/unity oyun/primal/Captures/agents/round15/ref_spear.png').convert('RGB')
W,H=ref.size
if cr:
    rc=ref.crop((int(W*0.52),int(H*0.655),int(W*0.76),int(H*0.904)))
    ims.append(('ref',rc))
for i in range(n):
    try: im=Image.open(f'{d}/{pre}_{i}.png').convert('RGB')
    except Exception: continue
    if cr: w,h=im.size; im=im.crop((int(w*cr[0]),int(h*cr[1]),int(w*cr[2]),int(h*cr[3])))
    ims.append((str(i),im))
tw=420; th=int(tw*ims[-1][1].height/ims[-1][1].width)
rows=(len(ims)+cols-1)//cols
S=Image.new('RGB',(cols*(tw+4),rows*(th+4)))
for k,(lab,im) in enumerate(ims):
    im=im.resize((tw,th),Image.LANCZOS); ImageDraw.Draw(im).text((4,4),lab,fill=(255,255,0))
    S.paste(im,((k%cols)*(tw+4),(k//cols)*(th+4)))
S.save(out)
