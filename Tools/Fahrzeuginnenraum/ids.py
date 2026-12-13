"""ids.py <ordner> [ids] - wertet die ID-Fotos (-neon-interior-ids) aus: welche Teile im Bild nicht kabinenbeleuchtet sind."""
import sys, pathlib, collections
from PIL import Image
d = pathlib.Path(sys.argv[1])
cars = sys.argv[2].split(',') if len(sys.argv) > 2 else sorted({p.name.split('-ids.txt')[0] for p in d.glob('*-ids.txt')})
for car in cars:
    leg = {}
    for l in open(d / f'{car}-ids.txt', encoding='utf-8'):
        k, cab, path, slot, mat = l.rstrip('\n').split('|', 4); leg[int(k)] = (cab, path, slot, mat)
    tot = collections.Counter(); px = 0
    for s in sorted(d.glob(f'{car}-i[1-6]-*.png')):
        im = Image.open(s).convert('RGB'); w, h = im.size; im = im.resize((w // 4, h // 4), Image.NEAREST)
        out = []
        for (r, g, b) in im.get_flattened_data():
            px += 1; c = (0, 0, 0)
            if abs(b - 200) <= 6 or abs(b - 60) <= 6:
                k = r + round((g - 20) / 40) * 256
                if k in leg: tot[(k, leg[k][0])] += 1
                c = (40, 200, 60) if abs(b - 200) <= 6 else (230, 40, 40)
            out.append(c)
        vis = Image.new('RGB', im.size); vis.putdata(out); vis.save(d / f'{car}-{s.stem.split("-",1)[1]}-maske.png')
    print('=====', car)
    for (k, cab), n in tot.most_common(22):
        c, path, slot, mat = leg[k]; print(f'{100*n/px:5.1f}%  {cab:6} #{k} {path[-58:]} [{slot}] {mat}')
