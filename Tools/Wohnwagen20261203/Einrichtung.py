"""Furnish the Fontanelles caravan from licensed CC0 models (3dassets.dev, Poly Haven).

Own layout for Neon District. Reference for zoning and materials: photos of a restored
1948 travel trailer (lounge at one end, galley along a side wall, double bed behind a curtain).
Called from Tools/Ortsgestaltung/WohnhofImport.caravan(); coordinates are the lot's local metres.

Interior of the fitted caravan shell: floor y=.07, inner walls x -9.40 (west) .. -1.86 (east),
z 7.91 (door side) .. 11.47 (back). Door opening x -4.60 .. -3.40 in the z=7.91 wall.
"""
from math import sqrt
from pathlib import Path
import sys

HERE = Path(__file__).parent
sys.path.insert(0, str(HERE.parent / "Ortsgestaltung"))
from WohnhofAssets import load, finish, fit_point, yaw, apply  # noqa: E402

Q = HERE / "Quellen"
Y0 = .07

# Poly Haven CC0 scans already in the project (Assets/Resources/FontanellesHouse/Textures).
LINEN = ("4327ab192e6007a4ab9866dc2b34f5c6", "a6e24c66c1f99ac4a9c30fd1a16ea454")   # rough_linen
WOOD = ("d160d84f0dc58f34eb1a49386d9dab05", "645d694c426452a47a2fdf824812bb09")    # wood_floor

# glTF material name of the 3dassets.dev furniture -> finish. Fabric and timber get the
# photographed CC0 maps with box-projected UVs, the rest keeps a flat painted finish.
PALETTE = {
    "linen":      dict(maps=LINEN, rgb=(.95, .91, .83), smooth=.12, tile=.42),
    "fabricGrey": dict(maps=LINEN, rgb=(.64, .64, .66), smooth=.12, tile=.42),
    "fabricBlue": dict(maps=LINEN, rgb=(.27, .43, .60), smooth=.12, tile=.42),
    "sage":       dict(maps=LINEN, rgb=(.57, .65, .53), smooth=.12, tile=.42),
    "mustard":    dict(maps=LINEN, rgb=(.88, .63, .27), smooth=.12, tile=.42),
    "clay":       dict(maps=LINEN, rgb=(.78, .41, .27), smooth=.12, tile=.42),
    "walnut":     dict(maps=WOOD, rgb=(.50, .36, .25), smooth=.42, tile=.85),
    "oak":        dict(maps=WOOD, rgb=(.92, .78, .60), smooth=.40, tile=.85),
    "surface":    dict(maps=WOOD, rgb=(.95, .82, .64), smooth=.48, tile=.85),
    "carcass":    dict(rgb=(.91, .90, .86), smooth=.35),
    "front":      dict(rgb=(.92, .90, .84), smooth=.42),
    "dark":       dict(rgb=(.15, .16, .17), smooth=.45),
    "black":      dict(rgb=(.12, .13, .14), smooth=.45),
    "metal":      dict(rgb=(.78, .79, .81), smooth=.72, metallic=.85),
    "glass":      dict(rgb=(.78, .84, .86), smooth=.9),
}
_made = {}


def palette_material(name):
    spec = PALETTE.get(name)
    if spec is None:
        return None, None
    if name not in _made:
        color, normal = spec.get("maps", (None, None))
        _made[name] = finish("WW-" + name, color, normal, rgb=tuple(spec["rgb"]) + (1,),
                             metallic=spec.get("metallic", 0), smoothness=spec["smooth"])
    return _made[name], spec.get("tile")


def vertex_normals(points, faces):
    acc = [[0.0, 0.0, 0.0] for _ in points]
    for i in range(0, len(faces), 3):
        a, b, c = (points[j] for j in faces[i:i + 3])
        u = [b[k] - a[k] for k in range(3)]
        v = [c[k] - a[k] for k in range(3)]
        n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
        for j in faces[i:i + 3]:
            for k in range(3):
                acc[j][k] += n[k]
    return acc


def box_uv(p, n, tile):
    ax = max(range(3), key=lambda k: abs(n[k]))
    if ax == 0:
        return p[2] / tile, p[1] / tile
    if ax == 1:
        return p[0] / tile, p[2] / tile
    return p[0] / tile, p[1] / tile


def stell(m, path, position=(0, 0, 0), size=None, rotation=0, *, group=None,
          select=lambda name: True, keep=None, deform=None, coated=False, cutout=False):
    """Place one model like WohnhofAssets.Asset.add, plus palette finishes and a triangle filter."""
    asset = load(path)
    group = group or ("WW-" + Path(path).parent.name)
    parts = [part for part in asset.parts if select(part[0])]
    bounds = tuple(zip(*((-x, y, z) for _, _, pos, _, _ in parts for x, y, z in pos)))
    transform = fit_point(tuple(map(min, bounds)), tuple(map(max, bounds)), position, size, rotation)
    materials = asset.doc.get("materials", [])
    for name, key, pos, uv, faces in parts:
        mat_doc = materials[key] if key is not None and key < len(materials) else {}
        textured = "baseColorTexture" in mat_doc.get("pbrMetallicRoughness", {})
        mat, tile = (None, None) if textured else palette_material(mat_doc.get("name", ""))
        if mat is None:
            mat = asset.material(key, group, cutout, coated)
        points = [deform(name, p) if deform else transform((-p[0], p[1], p[2])) for p in pos]
        surface = m.s.setdefault(mat, dict(material=mat, vertices=[], uv=[], indices=[]))
        start = len(surface["vertices"]) // 3
        normals = vertex_normals(points, faces) if tile else None
        for i, p in enumerate(points):
            surface["vertices"].extend(round(x, 5) for x in p)
            if tile:
                u, v = box_uv(p, normals[i], tile)
            else:
                u, v = uv[i][0], 1 - uv[i][1]
            surface["uv"].extend((round(u, 6), round(v, 6)))
        mask = keep(name, key, points, faces) if keep is not None else None
        for i in range(0, len(faces), 3):
            a, b, c = faces[i:i + 3]
            if mask is not None and not mask[i // 3]:
                continue
            surface["indices"].extend((start + a, start + b, start + c) if deform else (start + a, start + c, start + b))


def furniture_of_old_shell(name, key, points, faces):
    """Mask of triangles to keep. The stock trailer interior (stretched with the shell) is
    replaced by real furniture: every connected piece (joined by shared positions) that lies
    wholly inside the cabin and never reaches the shell is removed."""
    count = len(faces) // 3
    if key != 0:
        return [True] * count
    parent = {}

    def find(a):
        while parent.setdefault(a, a) != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    ids = [tuple(round(c, 4) for c in p) for p in points]
    for i in range(0, len(faces), 3):
        a, b, c = (find(ids[j]) for j in faces[i:i + 3])
        parent[b] = a
        parent[find(c)] = a
    lo, hi = {}, {}
    for p, k in zip(points, ids):
        r = find(k)
        lo[r] = [min(x, y) for x, y in zip(lo.get(r, p), p)]
        hi[r] = [max(x, y) for x, y in zip(hi.get(r, p), p)]

    def loose(r):
        a, b = lo[r], hi[r]
        return a[0] > -9.36 and b[0] < -1.92 and a[1] > .03 and b[1] < 2.55 and a[2] > 7.99 and b[2] < 11.43

    return [not loose(find(ids[faces[i]])) for i in range(0, len(faces), 3)]


def g(short):
    return Q / "3dassets" / short / "model.glb"


def ph(pid):
    """Poly Haven model; the Blender-decimated copy (vereinfachen_blender.py) when present."""
    lighter = Q / "polyhaven-lod" / pid / (pid + "_1k.gltf")
    return lighter if lighter.exists() else Q / "polyhaven" / pid / (pid + "_1k.gltf")


def einrichten(m, top):
    """Lay the interior. top(material,x,z,w,d,height) draws a level face."""
    # Floor: pale timber over the stock floor.
    top("FontanellesHouse/Materials/Pale timber floor", -5.63, 9.69, 7.50, 3.52, Y0 + .004)

    # West end: lounge under the panorama window.
    stell(m, g("sofa-zweisitzer"), (-8.94, Y0, 9.70), rotation=90)
    stell(m, ph("throw_pillows_01"), (-9.05, Y0 + .43, 9.72), (1.05, None, None), rotation=90)
    stell(m, g("beistelltisch-rund"), (-9.07, Y0, 8.36))
    stell(m, g("tischlampe"), (-9.07, Y0 + .60, 8.36), rotation=40)
    stell(m, ph("potted_plant_02"), (-9.00, Y0, 11.06), rotation=30)
    stell(m, g("teppich-jute-rund"), (-7.95, Y0 + .002, 9.85), (1.45, None, 1.45))
    stell(m, g("pouf-rund"), (-7.70, Y0 + .02, 10.05), (.58, None, .58))
    m.solid(-8.94, Y0 + .45, 9.70, .92, .90, 1.90)
    m.solid(-9.00, Y0 + .32, 11.06, .52, .64, .52)

    # Door side: round dining table with two chairs and a picture between the windows.
    stell(m, g("esstisch-rund"), (-6.45, Y0, 8.52), (1.0, None, 1.0))
    stell(m, g("stuhl-holz"), (-7.27, Y0, 8.52), rotation=90)
    stell(m, g("stuhl-holz"), (-5.63, Y0, 8.52), rotation=-90)
    stell(m, ph("ceramic_vase_02"), (-6.32, Y0 + .72, 8.44), (.16, None, .16))
    stell(m, g("haengelampe"), (-6.45, 1.50, 8.60))
    stell(m, ph("hanging_picture_frame_02"), (-6.78, 1.52, 7.935), (.62, None, None))
    stell(m, ph("wall_clock"), (-4.90, 1.62, 7.925), (.26, .26, None))
    stell(m, g("teppich-wolle"), (-5.20, Y0 + .002, 9.62), (1.70, None, 1.30), rotation=90)
    m.solid(-6.45, Y0 + .36, 8.52, .78, .72, .78)
    for x in (-7.27, -5.63):
        m.solid(x, Y0 + .46, 8.52, .44, .92, .44)

    # Back wall: galley under the window (hob, drawers, sink, fridge unit, narrow unit).
    z = 11.47 - .32
    for x, short in ((-6.90, "kueche-kochfeld"), (-6.30, "kueche-schubladen"), (-5.70, "kueche-spuele"),
                     (-5.10, "kueche-geraet"), (-4.65, "kueche-schmal")):
        stell(m, g(short), (x, Y0, z), rotation=180)
    for x in (-7.225, -4.475):
        stell(m, g("kueche-seitenblende"), (x, Y0, z), rotation=180)
    stell(m, g("kueche-armatur"), (-5.70, Y0 + .90, 11.40), rotation=180)
    stell(m, g("kueche-wandregal"), (-6.90, Y0 + 1.45, 11.47 - .165), rotation=180)
    stell(m, g("kueche-haengeschrank"), (-4.80, Y0 + 1.45, 11.47 - .195), rotation=180)
    stell(m, ph("vintage_electric_kettle"), (-6.38, Y0 + .90, 11.22), (.24, None, None), rotation=200)
    stell(m, ph("wooden_cutting_board"), (-6.16, Y0 + .902, 11.02), rotation=168)
    stell(m, ph("pot_enamel_01"), (-6.92, Y0 + .905, 11.10), rotation=150)
    stell(m, ph("jug_01"), (-5.02, Y0 + .90, 11.24), rotation=200)
    stell(m, ph("anthurium_botany_01"), (-4.66, Y0 + .90, 11.18), rotation=180,
          select=lambda name: name.endswith("_b"))
    m.solid(-5.85, Y0 + .45, z, 2.80, .90, .64)

    # East end: double bed behind a linen curtain, chest of drawers by the door.
    stell(m, g("doppelbett"), (-1.86 - 1.095, Y0, 11.47 - .855), rotation=-90)
    stell(m, g("decke-gefaltet"), (-3.70, Y0 + .56, 10.62), rotation=-90)
    stell(m, g("vorhang-leinen"), (-4.20, Y0, 10.62), (1.72, 2.25, None), rotation=90)
    stell(m, g("wandleuchte"), (-1.86 - .125, Y0 + 1.25, 11.30), rotation=-90)
    stell(m, g("kommode"), (-2.70, Y0, 7.91 + .235))
    stell(m, g("tischlampe"), (-3.05, Y0 + .90, 8.12), rotation=-20)
    stell(m, ph("ceramic_vase_02"), (-2.40, Y0 + .90, 8.10), (.20, None, .20), rotation=60)
    m.solid(-1.86 - 1.095, Y0 + .30, 11.47 - .855, 2.19, .60, 1.71)
    m.solid(-2.70, Y0 + .45, 8.145, 1.22, .90, .47)


LIGHTS = [
    dict(name="Wohnwagen Esstischlampe", position=[-6.45, 1.52, 8.60], aim=[-6.45, .05, 8.55],
         color=[1, .79, .56], range=3.8, angle=150, intensity=2.6),
    dict(name="Wohnwagen Sofalicht", position=[-8.30, 2.45, 9.70], aim=[-8.95, .35, 9.70],
         color=[1, .82, .62], range=4.2, angle=128, intensity=2.2),
    dict(name="Wohnwagen Kuechenlicht", position=[-5.85, 2.45, 10.55], aim=[-5.85, .95, 11.15],
         color=[1, .88, .72], range=3.6, angle=118, intensity=2.2),
    dict(name="Wohnwagen Bettlicht", position=[-2.95, 2.40, 10.30], aim=[-2.90, .45, 10.62],
         color=[1, .78, .55], range=3.6, angle=128, intensity=1.8),
]
