"""Bake the radial elevation profiles of the distant terrain, forest and city in metres."""
from pathlib import Path
import numpy as np
from PIL import Image

output = Path(__file__).resolve().parents[2] / "Assets/ExternalPacks/Resources/ExteriorPack/Sky/DayRidges.png"
width = 8192
angle = np.arange(width) * 2 * np.pi / width
rng = np.random.default_rng(6271)


def relief(frequencies, amplitudes):
    return sum(amplitude * np.cos(angle * frequency + rng.uniform(0, 2 * np.pi))
               for frequency, amplitude in zip(frequencies, amplitudes))


far = 584 + relief([2, 3, 5, 11, 23, 53], [145, 98, 53, 36, 20, 9])
near = 172 + relief([2, 3, 7, 17, 37, 113], [48, 38, 26, 17, 9, 3])
forest = near.copy()
spacing = 0
while spacing < width:
    radius = rng.integers(2, 6)
    offset = np.arange(-radius, radius + 1)
    leaf = rng.uniform(8, 28) * (1 - abs(offset / radius)) ** .65
    indices = (spacing + offset) % width
    forest[indices] = np.maximum(forest[indices], near[indices] + leaf)
    spacing += rng.integers(2, 6)
city = np.full(width, -2.)
for centre, spread, buildings in [(.11, .030, 53), (.43, .025, 41), (.72, .045, 65), (.92, .018, 31)]:
    for _ in range(buildings):
        delta = rng.normal(0, .55)
        x = round(width * (centre + spread * delta))
        height = (105 + 120 * np.exp(-2 * delta**2)) * rng.uniform(.44, 1.2)
        span = rng.integers(3, 13)
        indices = np.arange(x-span, x+span+1) % width
        city[indices] = np.maximum(city[indices], height)
        if rng.random() < .24:
            city[x % width] = max(city[x % width], height + rng.uniform(8, 27))
rgb = np.stack([far / 1080, forest / 420, np.maximum(0,city) / 400], axis=1)
Image.fromarray(np.tile(np.uint8(np.clip(rgb,0,1)*255+.5)[None,:,:], (4,1,1))).save(output)
