import sys
from PIL import Image, ImageDraw
# zoom.py out.jpg file:x0,y0,x1,y1[:label] ... ; each crop scaled to height 420, laid out in rows of 3
out = sys.argv[1]; tiles = []
for spec in sys.argv[2:]:
    parts = spec.split(':'); f = parts[0]; box = tuple(int(v) for v in parts[1].split(','))
    im = Image.open(f).convert('RGB').crop(box); s = 420 / im.height; im = im.resize((round(im.width*s), 420), Image.LANCZOS)
    if im.width > 640: im = im.resize((640, round(420*640/im.width)), Image.LANCZOS)
    d = ImageDraw.Draw(im); lab = parts[2] if len(parts) > 2 else f.split('/')[-1]; d.rectangle((0,0,len(lab)*7+8,18), fill=(0,0,0)); d.text((4,3), lab, fill=(255,230,0))
    tiles.append(im)
cols = 3; w = 640; h = 420; rows = (len(tiles)+cols-1)//cols
s = Image.new('RGB', (cols*w, rows*h), (20,20,20))
for i,t in enumerate(tiles): s.paste(t, ((i%cols)*w, (i//cols)*h))
s.save(out, quality=88); print(out)
