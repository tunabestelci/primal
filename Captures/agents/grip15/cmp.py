# usage: cmp.py render.png out.png  -> reference | render | overlay (same size, game aspect)
import sys
from PIL import Image, ImageDraw
ref=Image.open('D:/unity oyun/primal/Captures/agents/round15/ref_spear.png').convert('RGB').crop((0,52,571,376))
r=Image.open(sys.argv[1]).convert('RGB')
W,H=640,360
ref=ref.resize((W,H),Image.LANCZOS); r=r.resize((W,H),Image.LANCZOS)
ov=Image.blend(ref,r,0.5)
for im in (ref,r,ov):
    d=ImageDraw.Draw(im)
    for (x,y,c) in [(0.534,0.45,(255,0,0)),(0.622,0.154,(0,160,255)),(0.65,0.09,(255,255,0))]:
        px,py=x*W,(1-y)*H; d.ellipse((px-4,py-4,px+4,py+4),outline=c,width=2)
S=Image.new('RGB',(W*3+8,H),(0,0,0)); S.paste(ref,(0,0)); S.paste(r,(W+4,0)); S.paste(ov,(2*W+8,0)); S.save(sys.argv[2])
