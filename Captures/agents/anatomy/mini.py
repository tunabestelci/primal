import sys
from PIL import Image
names=sys.argv[2:]; out=sys.argv[1]
W=520; tiles=[0,1,3,4]
rows=[]
for n in names:
    ims=[Image.open(f"t_{n}_{i}.png").convert('RGB') for i in tiles]
    ims=[im.resize((W,int(im.height*W/im.width))) for im in ims]
    rows.append(ims)
h=rows[0][0].height
S=Image.new('RGB',(W*len(tiles),h*len(rows)))
for r,ims in enumerate(rows):
    for c,im in enumerate(ims): S.paste(im,(c*W,r*h))
S.save(out); print(out,S.size)
