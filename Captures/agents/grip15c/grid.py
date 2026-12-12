# grid.py out cols file1 file2 ...
import sys
from PIL import Image, ImageDraw
out,cols=sys.argv[1],int(sys.argv[2]); fs=sys.argv[3:]
tw,th=480,270
rows=(len(fs)+cols-1)//cols
S=Image.new('RGB',(cols*tw,rows*th))
for k,f in enumerate(fs):
    im=Image.open(f).convert('RGB').resize((tw,th),Image.LANCZOS); ImageDraw.Draw(im).text((4,4),f.split('/')[-1],fill=(255,255,0))
    S.paste(im,((k%cols)*tw,(k//cols)*th))
S.save(out)
