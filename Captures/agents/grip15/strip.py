# strip.py out.png cols width files...  (labels with file stem)
import sys,os
from PIL import Image, ImageDraw
out,cols,w=sys.argv[1],int(sys.argv[2]),int(sys.argv[3]); fs=sys.argv[4:]
ims=[Image.open(f).convert('RGB') for f in fs]; h=int(w*ims[0].height/ims[0].width)
S=Image.new('RGB',(cols*w,((len(ims)+cols-1)//cols)*h))
for i,m in enumerate(ims):
    m=m.resize((w-3,h-3),Image.LANCZOS); d=ImageDraw.Draw(m); d.text((5,4),os.path.splitext(os.path.basename(fs[i]))[0],fill=(255,255,255))
    S.paste(m,((i%cols)*w,(i//cols)*h))
S.save(out)
