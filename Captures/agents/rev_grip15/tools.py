# cmp: python tools.py cmp render.png out.png ; strip: python tools.py strip out.png cols f1 f2 ...
import sys
from PIL import Image, ImageDraw
def lab(im,t):
    d=ImageDraw.Draw(im); d.rectangle((0,0,8*len(t)+6,14),fill=(0,0,0)); d.text((3,2),t,fill=(255,255,255))
if sys.argv[1]=='cmp':
    ref=Image.open('D:/unity oyun/primal/Captures/agents/round15/ref_spear.png').convert('RGB').crop((0,52,571,376))
    r=Image.open(sys.argv[2]).convert('RGB'); W,H=640,360
    ref=ref.resize((W,H),Image.LANCZOS); r=r.resize((W,H),Image.LANCZOS); ov=Image.blend(ref,r,0.5)
    for im in (ref,r,ov):
        d=ImageDraw.Draw(im)
        for i in range(1,10):
            d.line((W*i/10,0,W*i/10,H),fill=(255,255,255) if i==5 else (90,90,90)); d.line((0,H*i/10,W,H*i/10),fill=(255,255,255) if i==5 else (90,90,90))
    S=Image.new('RGB',(W*3+8,H)); S.paste(ref,(0,0)); S.paste(r,(W+4,0)); S.paste(ov,(2*W+8,0)); S.save(sys.argv[3])
else:
    out=sys.argv[2]; cols=int(sys.argv[3]); fs=sys.argv[4:]; W,H=480,270
    rows=(len(fs)+cols-1)//cols; S=Image.new('RGB',(cols*(W+4),rows*(H+4)))
    for i,f in enumerate(fs):
        im=Image.open(f).convert('RGB').resize((W,H),Image.LANCZOS); lab(im,f.split('/')[-1][:-4]); S.paste(im,((i%cols)*(W+4),(i//cols)*(H+4)))
    S.save(out)
