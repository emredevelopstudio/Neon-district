"""Film-Look fuer die Intro-Einzelbilder (die alte ffmpeg hier hat kein eq/curves).
python bild_look.py <ein-ordner> <aus-ordner>   (f*.jpg -> gleiche Namen, JPG 95)
Kontrast-S-Kurve, etwas mehr Farbe, kuehle Schatten / warme Lichter, Kinobalken 2:1."""
import sys, pathlib
import numpy as np
from PIL import Image

src, dst = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
dst.mkdir(parents=True, exist_ok=True)


def look(rgb):
    x = rgb.astype(np.float32) / 255.0
    # sanfte S-Kurve um die Mitte (Kontrast +), Schwarz bleibt schwarz
    x = x + 0.22 * (x * x * (3 - 2 * x) - x)
    luma = x @ np.array([0.2126, 0.7152, 0.0722], np.float32)
    # Saettigung +14 %
    x = luma[..., None] + (x - luma[..., None]) * 1.14
    # Split-Toning: Schatten Richtung Petrol, Lichter Richtung Warm
    shadow = np.clip(1 - luma * 2.2, 0, 1)[..., None]
    light = np.clip((luma - 0.55) * 2.2, 0, 1)[..., None]
    x = x + shadow * np.array([-0.012, 0.004, 0.022], np.float32) + light * np.array([0.03, 0.012, -0.02], np.float32)
    x = np.clip(x, 0, 1)
    out = (x * 255 + 0.5).astype(np.uint8)
    bar = round(out.shape[0] * 60 / 1080)  # 1920x1080 -> 2:1
    out[:bar] = 0
    out[-bar:] = 0
    return out


files = sorted(src.glob("f*.jpg"))
for i, f in enumerate(files):
    Image.fromarray(look(np.asarray(Image.open(f).convert("RGB")))).save(dst / f.name, quality=95)
    if i % 200 == 0:
        print(i, "/", len(files), flush=True)
print("fertig", len(files))
