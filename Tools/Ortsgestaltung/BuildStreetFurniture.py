"""Build metre-scale street furniture and its shared sign atlas for the exterior parcels."""

from pathlib import Path
import hashlib, math, struct, re
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path("Assets/ExternalPacks")
ART = ROOT / "Materials/StreetFurniture"
MODELS = ROOT / "Resources/ExteriorPack/StreetFurniture"
ART.mkdir(parents=True, exist_ok=True)
MODELS.mkdir(parents=True, exist_ok=True)


def guid(path):
    return hashlib.md5(("street-life/" + path.as_posix()).encode()).hexdigest()


def texture(name, image):
    path = ART / (name + ".png")
    image.save(path)
    s = Path("Assets/ExternalPacks/Materials/rough_concrete/Base.png.meta").read_text()
    Path(str(path) + ".meta").write_text(
        re.sub(r"guid: \w+", "guid: " + guid(path), s, count=1)
        .replace("wrapU: 0", "wrapU: 1")
        .replace("wrapV: 0", "wrapV: 1")
    )
    return path


def material(
    name,
    color,
    smooth,
    metal=0,
    tex=None,
    shader="933532a4fcc9baf4fa0491de14d08ed7",
    emission=None,
):
    path = ART / (name + ".mat")
    ref = (
        "{fileID: 2800000, guid: " + guid(tex) + ", type: 3}" if tex else "{fileID: 0}"
    )
    s = (
        "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!21 &2100000\nMaterial:\n  serializedVersion: 8\n  m_Name: "
        + name
        + "\n  m_Shader: {fileID: 4800000, guid: "
        + shader
        + ", type: 3}\n  m_ValidKeywords: "
        + ("[]\n" if not emission else "\n  - _EMISSION\n")
        + "  m_LightmapFlags: 4\n  m_EnableInstancingVariants: 1\n  m_CustomRenderQueue: -1\n  m_SavedProperties:\n    serializedVersion: 3\n    m_TexEnvs:\n"
    )
    for key in ["_BaseMap", "_MainTex"]:
        s += f"    - {key}:\n        m_Texture: {ref}\n        m_Scale: {{x: 1, y: 1}}\n        m_Offset: {{x: 0, y: 0}}\n"
    s += "    m_Ints: []\n    m_Floats:\n"
    for key, val in {
        "_Smoothness": smooth,
        "_Metallic": metal,
        "_Strength": 0.68,
        "_Cull": 2,
        "_ZWrite": 1,
        "_SrcBlend": 1,
        "_DstBlend": 0,
        "_EnvironmentReflections": 1,
    }.items():
        s += f"    - {key}: {val}\n"
    s += "    m_Colors:\n"
    for key, val in [("_BaseColor", color), ("_EmissionColor", emission or (0, 0, 0))]:
        s += f"    - {key}: {{r: {val[0]}, g: {val[1]}, b: {val[2]}, a: 1}}\n"
    path.write_text(s, encoding="utf8")
    meta = Path(
        "Assets/ExternalPacks/Resources/ExteriorPack/Sky/LateAfternoon.mat.meta"
    ).read_text()
    Path(str(path) + ".meta").write_text(
        re.sub(r"guid: \w+", "guid: " + guid(path), meta, count=1)
    )
    return path


N = 384
blue = "#155498"
red = "#c42c32"
white = "#f6f4e7"
black = "#202831"
yellow = "#f3bc32"
labels = [
    "crossing",
    "priority",
    "parking-ban",
    "speed",
    "bend",
    "street-boulevard",
    "street-homes",
    "loading",
    "entry",
    "shop",
    "hazard",
    "lamp",
    "mail",
    "bell",
    "leaves",
    "chevron",
]
atlas = Image.new("RGB", (4 * N, 4 * N))


def glyph(draw, xy, msg, size, fill=black):
    font = ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf", size)
    draw.text(xy, msg, fill=fill, font=font, anchor="mm")


for i, key in enumerate(labels):
    tile = Image.new("RGB", (N, N), white)
    d = ImageDraw.Draw(tile)
    c = N // 2
    if key == "crossing":
        d.rectangle((0, 0, 383, 383), fill=blue)
        d.polygon([(192, 26), (26, 345), (359, 345)], fill=white)
        for k in range(5):
            d.polygon(
                [
                    (69 + k * 48, 322),
                    (86 + k * 48, 303),
                    (106 + k * 48, 303),
                    (96 + k * 48, 322),
                ],
                fill=black,
            )
        d.ellipse((185, 119, 219, 153), fill=black)
        for line in [
            [(197, 159), (174, 210), (203, 239), (223, 290)],
            [(177, 208), (155, 255), (129, 280)],
            [(191, 171), (213, 193), (242, 195)],
            [(188, 164), (159, 184), (145, 213)],
        ]:
            d.line(line, fill=black, width=13)
    elif key == "priority":
        d.polygon([(192, 4), (379, 192), (192, 380), (4, 192)], fill=black)
        d.polygon([(192, 12), (371, 192), (192, 371), (12, 192)], fill=white)
        d.polygon([(192, 45), (339, 192), (192, 339), (45, 192)], fill=yellow)
    elif key in ("parking-ban", "speed"):
        d.ellipse((4, 4, 379, 379), fill=red)
        d.ellipse((42, 42, 341, 341), fill=blue if key == "parking-ban" else white)
        if key == "parking-ban":
            d.line((72, 72, 312, 312), fill=red, width=36)
        else:
            glyph(d, (192, 192), "70", 172)
    elif key == "bend":
        d.polygon([(192, 2), (382, 380), (2, 380)], fill=red)
        d.polygon([(192, 72), (326, 345), (58, 345)], fill=white)
        d.line(
            [(158, 317), (158, 250), (173, 222), (228, 193), (241, 174), (241, 153)],
            fill=black,
            width=22,
            joint="curve",
        )
    elif key == "chevron":
        d.rectangle((0, 0, 383, 383), fill=white)
        d.polygon(
            [(42, 13), (176, 13), (348, 192), (176, 370), (42, 370), (215, 192)],
            fill=red,
        )
    elif key in ("street-boulevard", "street-homes", "shop", "loading", "entry"):
        bg = (
            blue
            if key.startswith("street")
            else "#174944"
            if key == "shop"
            else "#f2eee0"
        )
        fg = white if key.startswith("street") or key == "shop" else black
        d.rectangle((0, 0, 383, 383), fill=bg)
        d.rounded_rectangle((9, 15, 374, 367), 19, outline=fg, width=7)
        if key.startswith("street"):
            glyph(
                d,
                (194, 191),
                "BOULEVARD" if key.endswith("boulevard") else "FONTANELLES",
                48 if key.endswith("boulevard") else 42,
                fg,
            )
        else:
            for y, msg, size in [
                (
                    130,
                    {"shop": "ATELIER", "loading": "LADEZONE", "entry": "EINFAHRT"}[
                        key
                    ],
                    61,
                ),
                (
                    252,
                    {"shop": "RAD & WERK", "loading": "TOR 02", "entry": "LIEFERHOF"}[
                        key
                    ],
                    45,
                ),
            ]:
                glyph(d, (192, y), msg, size, fg)
    elif key == "hazard":
        d.rectangle((0, 0, 383, 383), fill=yellow)
        for k in range(-4, 8):
            d.polygon(
                [
                    (k * 96, 0),
                    (k * 96 + 49, 0),
                    (k * 96 + 177, 384),
                    (k * 96 + 128, 384),
                ],
                fill=black,
            )
    elif key == "lamp":
        tile.paste("#d6c7a0", (0, 0, N, N))
        for a in range(18, 380, 30):
            for b in range(18, 380, 32):
                d.rounded_rectangle((a, b, a + 20, b + 22), 4, fill="#fff2c5")
    elif key == "mail":
        tile.paste("#41505a", (0, 0, N, N))
        for j in (15, 196):
            d.rectangle((11, j, 371, j + 165), outline="#9ca5a2", width=5)
            d.rectangle((40, j + 29, 339, j + 49), fill=black)
            d.rectangle((85, j + 98, 208, j + 128), fill=white)
            d.ellipse((309, j + 99, 330, j + 120), outline=white, width=3)
    elif key == "bell":
        tile.paste("#8c979a", (0, 0, N, N))
        for j in range(22, 110, 12):
            d.line((35, j, 347, j), fill=black, width=5)
        for j in (134, 202, 270):
            d.rectangle((38, j, 247, j + 41), fill=white)
            d.ellipse((286, j, 329, j + 43), fill="#435157")
    atlas.paste(tile, ((i % 4) * N, (i // 4) * N))
faces = material("Signfaces", (1, 1, 1), 0.48, 0.07, texture("Signfaces", atlas))
galv = material("Galvanised", (0.52, 0.57, 0.58), 0.48, 0.64)
iron = material("Hardware", (0.095, 0.12, 0.13), 0.36, 0.44)
pale = material("Marker", (0.84, 0.84, 0.77), 0.32)
reflect = material("Prism", (0.98, 0.95, 0.79), 0.86, 0.16)
lens = material(
    "Worklight", (0.95, 0.91, 0.73), 0.49, 0.03, emission=(1.05, 0.84, 0.54)
)
wood = Path("Assets/Resources/FontanellesHouse/Materials/Pale timber floor.mat")
a = np.linspace(-1, 1, 96)
xx, yy = np.meshgrid(a, a)
r = np.sqrt(
    (np.maximum(abs(xx) - 0.52, 0) / 0.48) ** 2
    + (np.maximum(abs(yy) - 0.62, 0) / 0.38) ** 2
)
alpha = np.uint8(np.clip(1 - r, 0, 1) ** 1.25 * 255)
shadow = Image.new("RGBA", (96, 96))
shadow.putalpha(Image.fromarray(alpha))
shade = material(
    "ChassisContact",
    (0, 0, 0),
    0,
    tex=texture("ChassisContact", shadow),
    shader="3274cf8a72b51da44b40fc876ff5da80",
)


class Mesh:
    def __init__(self):
        self.parts = {}

    def face(self, mat, points, uv=None, key=None):
        v, idx = self.parts.setdefault(mat, ([], []))
        p = np.array(points, float)
        n = np.cross(p[1] - p[0], p[2] - p[0])
        n /= np.linalg.norm(n)
        if uv is None:
            uv = [(0, 0), (1, 0), (1, 1), (0, 1)][: len(p)]
        if key:
            i = labels.index(key)
            uv = [
                ((i % 4 + 0.012 + 0.976 * u) / 4, (3 - i // 4 + 0.012 + 0.976 * t) / 4)
                for u, t in uv
            ]
        start = len(v)
        for pt, t in zip(p, uv):
            v.append([*pt, *n, *t])
        for j in range(1, len(p) - 1):
            idx.extend([start, start + j, start + j + 1])

    def box(self, mat, x, y, z, w, h, l):
        a, b, c = w / 2, h / 2, l / 2
        pts = [
            (x + sx * a, y + sy * b, z + sz * c)
            for sx in (-1, 1)
            for sy in (-1, 1)
            for sz in (-1, 1)
        ]
        for face in [
            (0, 1, 3, 2),
            (4, 6, 7, 5),
            (0, 4, 5, 1),
            (2, 3, 7, 6),
            (0, 2, 6, 4),
            (1, 5, 7, 3),
        ]:
            self.face(mat, [pts[i] for i in face])

    def disc(self, mat, x, y, z, r, h, sides=16):
        lo = [
            (
                x + r * math.cos(t * math.tau / sides),
                y - h / 2,
                z + r * math.sin(t * math.tau / sides),
            )
            for t in range(sides)
        ]
        hi = [(a, b + h, c) for a, b, c in lo]
        self.face(mat, lo, [(a - x + 0.5, c - z + 0.5) for a, _, c in lo])
        self.face(mat, hi[::-1], [(a - x + 0.5, c - z + 0.5) for a, _, c in hi[::-1]])
        for j in range(sides):
            k = (j + 1) % sides
            self.face(mat, [lo[j], hi[j], hi[k], lo[k]])

    def panel(self, key, w, h, y, z, shape=None, back=False):
        shape = shape or [(0, 0), (1, 0), (1, 1), (0, 1)]
        for rev in [False, True] if back else [False]:
            uvs = shape if rev else shape[::-1]
            pts = [
                ((0.5 - u) * w, y + (v - 0.5) * h, z + (-0.015 if rev else 0.015))
                for u, v in uvs
            ]
            self.face(faces, pts, [(1 - u if rev else u, v) for u, v in uvs], key)

    def save(self, key):
        with (MODELS / (key + ".ndmodel")).open("wb") as f:
            f.write(struct.pack("<iii", 1, 1, len(self.parts)))
            for mat, (v, i) in self.parts.items():
                p = mat.as_posix().encode()
                f.write(
                    struct.pack("<i", len(p))
                    + p
                    + struct.pack("<ii", len(v), len(i))
                    + np.array(v, "<f4").tobytes()
                    + np.array(i, "<i4").tobytes()
                )


for key in labels[:9] + ["chevron"]:
    m = Mesh()
    blade = key.startswith("street")
    w, h = (
        (1.08, 0.25)
        if blade
        else (0.78, 0.53)
        if key in ("loading", "entry")
        else (0.66, 0.66)
    )
    y = 2.45 if blade else 1.75 if key == "chevron" else 2.15
    shape = None
    if key in ("speed", "parking-ban"):
        shape = [
            (
                0.5 + 0.5 * math.cos(t * math.tau / 40),
                0.5 + 0.5 * math.sin(t * math.tau / 40),
            )
            for t in range(40)
        ]
    if key == "priority":
        shape = [(0.5, 0), (1, 0.5), (0.5, 1), (0, 0.5)]
    if key == "bend":
        shape = [(0, 0), (1, 0), (0.5, 1)]
    m.disc(galv, 0, y / 2, 0, 0.034, y, 10)
    m.disc(iron, 0, 0.055, 0, 0.053, 0.11, 10)
    m.panel(key, w, h, y, 0.05, shape, True)
    m.save(key)
m = Mesh()
m.box(pale, 0, 0.46, 0, 0.122, 0.92, 0.083)
m.box(iron, 0, 0.764, 0, 0.125, 0.245, 0.085)
m.box(reflect, 0, 0.765, 0.046, 0.054, 0.125, 0.011)
for y in (0.73, 0.795):
    m.box(reflect, 0, y, -0.046, 0.041, 0.041, 0.012)
m.save("delineator")
m = Mesh()
for x in (-1.65, 1.65):
    m.box(galv, x, 0.37, 0, 0.095, 0.74, 0.09)
for lo, hi, a, b in [
    (0.53, 0.585, 0.055, 0.112),
    (0.585, 0.655, 0.112, 0.048),
    (0.655, 0.725, 0.048, 0.112),
    (0.725, 0.775, 0.112, 0.055),
]:
    m.face(galv, [(-2, lo, a), (2, lo, a), (2, hi, b), (-2, hi, b)])
    m.face(galv, [(-2, hi, b), (2, hi, b), (2, lo, a), (-2, lo, a)])
m.save("guardrail")
m = Mesh()
m.box(iron, 0, 0.46, 0.18, 0.045, 0.048, 0.48)
m.box(iron, 0, 0.07, 0.36, 0.055, 0.64, 0.54)
# Projecting shop panel spans local X; its wall bracket centres on local -X.
m.box(iron, -0.40, 0.40, 0, 0.89, 0.045, 0.05)
m.box(iron, 0, 0.04, 0, 0.78, 0.62, 0.065)
m.panel("shop", 0.74, 0.58, 0.04, 0.038)
m.panel("shop", 0.74, 0.58, 0.04, -0.04, back=True)
m.save("shop-blade")
m = Mesh()
m.box(iron, 0, 0.65, 0, 0.09, 1.30, 0.08)
m.box(galv, 0, 1.00, 0, 0.57, 0.55, 0.15)
m.panel("mail", 0.54, 0.52, 1, 0.080)
m.box(galv, 0.22, 1.48, 0, 0.125, 0.27, 0.08)
# Separate intercom uses its atlas tile on the same draw call.
before = len(m.parts[faces][0])
m.panel("bell", 0.115, 0.24, 1.48, 0.043)
for v in m.parts[faces][0][before:]:
    v[0] += 0.22
m.save("mail-intercom")
m = Mesh()
m.box(iron, 0, 0, 0, 0.16, 1.20, 0.055)
m.panel("hazard", 0.152, 1.18, 0, 0.031)
m.save("door-stripes")
m = Mesh()
m.box(iron, 0, 0, 0, 0.11, 0.20, 0.32)
m.box(galv, 0, -0.035, 0.19, 0.46, 0.24, 0.09)
m.panel("lamp", 0.42, 0.2, -0.035, 0.242)
m.box(lens, 0, -0.161, 0.19, 0.37, 0.016, 0.063)
m.save("floodlight")
m = Mesh()
for y in (0.07, 0.84):
    m.disc(wood, 0, y, 0, 0.57, 0.105, 28)
m.disc(iron, 0, 0.455, 0, 0.37, 0.66, 24)
for i in range(11):
    m.disc(iron, 0, 0.17 + i * 0.055, 0, 0.406, 0.035, 24)
m.disc(galv, 0, 0.907, 0, 0.096, 0.03, 12)
m.save("cable-reel")
m = Mesh()
m.face(
    shade,
    [(-0.5, 0, -0.5), (-0.5, 0, 0.5), (0.5, 0, 0.5), (0.5, 0, -0.5)],
    [(0, 0), (0, 1), (1, 1), (1, 0)],
)
m.save("park-contact")
