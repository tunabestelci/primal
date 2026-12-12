# python compose.py Name [Name2 ...]  -> sheet_Name.png (3x2 kare);  python compose.py --contact -> contact_all.png
import sys, json, os
from PIL import Image, ImageDraw
OUT = "D:/unity oyun/primal/Captures/agents/anatomy/"
args = sys.argv[1:]
if args and args[0] == '--contact':
    names = args[1:] or sorted(n[6:-5] for n in os.listdir(OUT) if n.startswith('tiles_') and n.endswith('.json'))
    W, Hh = 480, 336
    cols = 4
    rows = (len(names) + cols - 1) // cols
    sh = Image.new('RGB', (cols * W * 2, rows * Hh), (40, 40, 40))
    for i, n in enumerate(names):
        files = json.load(open(OUT + "tiles_%s.json" % n))
        for k, fi in enumerate((files[0], files[1])):
            im = Image.open(fi).convert('RGB').resize((W, Hh))
            sh.paste(im, ((i % cols) * W * 2 + k * W, (i // cols) * Hh))
        ImageDraw.Draw(sh).text(((i % cols) * W * 2 + 8, (i // cols) * Hh + 6), n, fill=(255, 255, 255))
    sh.save(OUT + "contact_all.png")
    print("ok", OUT + "contact_all.png")
else:
    for n in args:
        files = json.load(open(OUT + "tiles_%s.json" % n))
        ims = [Image.open(f).convert('RGB') for f in files]
        w, h = ims[0].size
        sh = Image.new('RGB', (w * 3, h * 2))
        for i, im in enumerate(ims):
            sh.paste(im.resize((w, h)), ((i % 3) * w, (i // 3) * h))
        sh.save(OUT + "sheet_%s.png" % n)
        print("ok", n)
