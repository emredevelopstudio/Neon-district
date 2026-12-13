import sys, os
from PIL import Image, ImageDraw
src, out = sys.argv[1], sys.argv[2]; cars = sys.argv[3].split(',')
im = Image.new('RGB', (1920, 300 * len(cars)), (10, 10, 12)); d = ImageDraw.Draw(im)
for i, c in enumerate(cars):
    cols = [('s08-nacht-ruecklicht-nah', (480, 270, 1440, 810)), ('s08b-nacht-bremse-nah', (480, 270, 1440, 810)), ('s09b-nacht-bremse-hinten', (360, 300, 1560, 975))]
    for j, (k, box) in enumerate(cols):
        p = f'{src}/{c}-{k}.png'
        if os.path.exists(p): im.paste(Image.open(p).crop(box).resize((640, 270) if j < 2 else (640, 300) if False else (640, 270)), (j * 640, i * 300))
    d.text((4, i * 300 + 274), c + ':  Ruecklicht nah | Bremse nah | Bremse von hinten', fill=(255, 230, 0))
im.save(out)
