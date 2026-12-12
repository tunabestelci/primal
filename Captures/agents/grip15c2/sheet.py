# sheet.py <job> <prefix> [crop=x0,y0,x1,y1 fractions] [cols]
import sys,glob,os
from PIL import Image, ImageDraw
job,pre=sys.argv[1],sys.argv[2]
cr=[float(v) for v in (sys.argv[3] if len(sys.argv)>3 else '0.45,0.4,1,1').split(',')]
cols=int(sys.argv[4]) if len(sys.argv)>4 else 4
fs=sorted(glob.glob(f'{job}/{pre}_*.png'),key=lambda f:int(f.rsplit('_',1)[1][:-4]))
tw,th=480,360
ims=[]
if cr!=[0,0,1,1]:
    r=Image.open('../round15/ref_spear.png').convert('RGB'); ims.append(('ref',r.crop((240,250,460,400))))
for f in fs:
    im=Image.open(f).convert('RGB'); W,H=im.size
    ims.append((os.path.basename(f),im.crop((int(cr[0]*W),int(cr[1]*H),int(cr[2]*W),int(cr[3]*H)))))
rows=(len(ims)+cols-1)//cols
S=Image.new('RGB',(cols*tw,rows*th))
for k,(n,im) in enumerate(ims):
    im=im.resize((tw,th),Image.LANCZOS); ImageDraw.Draw(im).text((4,4),n,fill=(255,255,0))
    S.paste(im,((k%cols)*tw,(k//cols)*th))
S.save(f'{job}/sheet_{pre}.png'); print(f'{job}/sheet_{pre}.png')
