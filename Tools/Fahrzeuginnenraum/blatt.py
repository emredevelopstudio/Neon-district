"""blatt.py <ordner> <tag t|n> [ids] - je Auto ein Uebersichtsblatt (3x2) <ordner>/blatt-<id>-<tag>.jpg"""
import sys, pathlib
from PIL import Image, ImageDraw
d = pathlib.Path(sys.argv[1]); tag = sys.argv[2]
ids = sys.argv[3].split(',') if len(sys.argv) > 3 else sorted({p.name.split('-' + tag + '1-')[0] for p in d.glob('*-' + tag + '1-fahrer.png')})
for i in ids:
    shots = sorted(d.glob(f'{i}-{tag}[1-6]-*.png'))
    if not shots: continue
    W, H = 960, 540; sheet = Image.new('RGB', (W * 3, H * 2))
    for k, s in enumerate(shots[:6]):
        im = Image.open(s).convert('RGB').resize((W, H), Image.LANCZOS); sheet.paste(im, ((k % 3) * W, (k // 3) * H))
        ImageDraw.Draw(sheet).text(((k % 3) * W + 8, (k // 3) * H + 6), s.stem, fill=(255, 255, 0))
    sheet.save(d / f'blatt-{i}-{tag}.jpg', quality=88)
    print(d / f'blatt-{i}-{tag}.jpg')
