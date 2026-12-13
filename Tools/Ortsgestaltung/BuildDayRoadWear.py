"""Create a point-sampled tangent field for daylight road shading. Coordinates are metres."""
import json
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
SIZE, CELL = 1024, 8
ORIGIN = np.array([-2304, -4864])
WIDTH = {"Main": 11, "Minor": 9, "Residential": 7, "Service": 7, "Motorway": 24, "Track": 14}


def build():
    roads = json.loads((ROOT / "Assets/Resources/NeonMap/ExactRoadBindings.json").read_text())
    field = np.zeros((SIZE, SIZE, 4), dtype=np.uint8)
    nearest = np.full((SIZE, SIZE), np.inf)
    for road in roads["lines"]:
        points = np.array([(p["xBits"], p["zBits"]) for p in road["worldPointBits"]], dtype="<i4").view("<f4")
        width = WIDTH[road["class"]]
        for a, b in zip(points, points[1:]):
            segment = b - a
            length = np.linalg.norm(segment)
            if length < .01:
                continue
            direction = segment / length
            normal = np.array([-direction[1], direction[0]])
            padding = width / 2 + CELL
            lo = np.maximum(0, np.floor((np.minimum(a, b) - padding - ORIGIN) / CELL).astype(int))
            hi = np.minimum(SIZE, np.ceil((np.maximum(a, b) + padding - ORIGIN) / CELL).astype(int))
            z, x = np.mgrid[lo[1]:hi[1], lo[0]:hi[0]]
            world = (np.stack((x, z), axis=-1) + .5) * CELL + ORIGIN
            delta = world - a
            along = np.clip(delta @ direction, 0, length)
            dist = np.linalg.norm(delta - along[..., None] * direction, axis=-1)
            keep = (dist < nearest[z, x]) & (dist < padding)
            xx, zz = x[keep], z[keep]
            nearest[zz, xx] = dist[keep]
            field[zz, xx, :2] = np.rint((normal * .5 + .5) * 255)
            field[zz, xx, 2] = np.rint(128 + np.clip(delta[keep] @ normal, -24, 24) * 5)
            # The same oriented woodland used by the forest parcels.
            dx, dz = (world[keep] - [2232, 2187]).T
            forest = (np.abs(.83 * dx + .558 * dz) < 410) & (np.abs(-.558 * dx + .83 * dz) < 120)
            field[zz, xx, 3] = width + 64 * forest
    Image.fromarray(field[::-1]).save(ROOT / "Assets/Resources/NeonRoads/DayRoadDirections.png")


if __name__ == "__main__":
    build()
