"""Villen-Einrichtung (04.12.2026): Sa Cala und Villa Stadtblick, aus CC0-Modellen (3dassets.dev, Poly Haven).

python Tools/Villen20261204/Villen.py [sacala|stadtblick|alle]      (aus dem Unity-Projektordner)

Eigene Gestaltung fuer Neon District: Sa Cala hell und mediterran (Leinen, helle Eiche, Terrakotta, Pflanzen),
Stadtblick dunkel und staedtisch (Graphit-Samt, Cognac-Leder, Nussbaum, Messing). Die vorhandenen Moebel der Villen
bleiben stehen; diese Ebene ergaenzt sie. Die Ausgabe geht direkt in das getrennte Paket-Projekt (das Spielprojekt
bleibt unberuehrt; das Spiel laedt die Einrichtung aus dem Paket StreamingAssets/NeonVillen/neonvillen):
  <BundleProjekt>/Assets/Resources/VillenEinrichtung/<SaCala|Stadtblick>.districtmodel  (Boden = y 0, x/z wie die Villa)
  <BundleProjekt>/Assets/Resources/VillenEinrichtung/3D/*.mat, *.png                    (Materialien und Texturen)
Die Materialien tragen den Platzhalter-Shader des Paket-Projekts; das Spiel setzt sein URP Lit ein (NeonVillaEinrichtung).
Jede Stelle wird gegen die Bestandsaufnahme der Villa geprueft (VillaEinrichtungProbe, <Villa>-inventur.tsv);
ein Plan mit den neuen Stuecken landet neben der Bestandsaufnahme.
"""
import csv
import json
import re
import shutil
import sys
import uuid
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont, ImageStat

HERE = Path(__file__).parent
sys.path.insert(0, str(HERE.parent / "Ortsgestaltung"))
sys.path.insert(0, str(HERE.parent / "Wohnwagen20261203"))
import WohnhofAssets as WA  # noqa: E402
from WohnhofAssets import load, fit_point, finish, texture  # noqa: E402
from Einrichtung import vertex_normals, box_uv  # noqa: E402
from paket_vorbereiten import URP_LIT, PLACEHOLDER  # noqa: E402

RES = Path("Assets/Resources")                       # Spielprojekt: nur gelesen (Vorlagen, Texturen)
BUNDLE = Path("../Buildkopien/Villen-20261213/BundleProjekt")  # Vorlage: Tools/Villen20261213/PaketProjekt
STAGE = BUNDLE / "Assets/Resources"
OUT = STAGE / "VillenEinrichtung"
WA.RES = STAGE                                       # finish(): Ordner-Meta, Glasvorlage, Pfad relativ zu Resources
WA.DEST = OUT / "3D"
Q = HERE / "Quellen"
BESTAND = Path("Projektmaterial/Villen-Rundgang-20261213/dev")


def vorbereiten(neu):
    """Templates WohnhofAssets.finish() reads below WA.RES, and an empty output folder for a full rebuild."""
    for name in ("QuartierFontanelles.meta", "FontanellesHouse/Materials/Window glass.mat",
                 "FontanellesHouse/Materials/Window glass.mat.meta"):
        if not (STAGE / name).exists():
            (STAGE / name).parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(RES / name, STAGE / name)
    if neu and OUT.exists():
        shutil.rmtree(OUT)


def platzhalter():
    """Point every generated material at the bundle project's placeholder shader (as paket_vorbereiten.py does)."""
    count = 0
    for mat in WA.DEST.glob("*.mat"):
        text = mat.read_text(encoding="utf-8")
        text = re.sub(r"--- !u!114 &-?\d+\nMonoBehaviour:\n(?:  .*\n)*?(?=--- |\Z)", "", text)
        text = text.replace("guid: " + URP_LIT, "guid: " + PLACEHOLDER)
        mat.write_text(text, encoding="utf-8")
        count += 1
    print(f"{count} Materialien auf den Platzhalter-Shader gestellt")


# ---------------------------------------------------------------- Texturen
def _grey(key, color, normal, contrast=1.0, level=226):
    """Neutral detail map from a CC0 photo texture; the material tint sets the colour."""
    im = Image.open(color).convert("L").resize((1024, 1024), Image.Resampling.LANCZOS)
    mean = ImageStat.Stat(im).mean[0]
    im = im.point(lambda v: max(0, min(255, int(level + (v - mean) * contrast))))
    nm = Image.open(normal).convert("RGB").resize((1024, 1024), Image.Resampling.LANCZOS)
    return texture("VE-" + key + "-color", im.convert("RGB")), texture("VE-" + key + "-normal", nm, "normal")


def _colour(key, color, normal):
    im = Image.open(color).convert("RGB").resize((1024, 1024), Image.Resampling.LANCZOS)
    nm = Image.open(normal).convert("RGB").resize((1024, 1024), Image.Resampling.LANCZOS)
    return texture("VE-" + key + "-color", im), texture("VE-" + key + "-normal", nm, "normal")


TEX = Q / "polyhaven-tex"
MAPS = {  # name: (maker, grey?)
    "leinen": (lambda: _grey("leinen", RES / "FontanellesHouse/Textures/rough_linen_diff.jpg",
                             RES / "FontanellesHouse/Textures/rough_linen_nor_gl.jpg", 1.1), True),
    "samt": (lambda: _grey("samt", TEX / "velour_velvet/velour_velvet_diff_1k.jpg",
                           TEX / "velour_velvet/velour_velvet_nor_gl_1k.jpg", 1.4), True),
    "eiche": (lambda: _grey("eiche", RES / "VillaSurfaceRefresh/oak_veneer_01/color.jpg",
                            RES / "VillaSurfaceRefresh/oak_veneer_01/normal.jpg", 1.25), True),
    "cognac": (lambda: _colour("cognac", TEX / "fabric_leather_02/fabric_leather_02_diff_1k.jpg",
                               TEX / "fabric_leather_02/fabric_leather_02_nor_gl_1k.jpg"), False),
    "leder": (lambda: _colour("leder", TEX / "brown_leather/brown_leather_diff_1k.jpg",
                              TEX / "brown_leather/brown_leather_nor_gl_1k.jpg"), False),
}
_maps = {}


def maps(key):
    if key not in _maps:
        _maps[key] = MAPS[key][0]()
    return _maps[key]


TILE = {"leinen": .42, "samt": .55, "eiche": .95, "cognac": .75, "leder": .75}

# 3dassets material name -> finish. map: photo texture (box-projected UVs), rgb: tint, sm: smoothness, me: metallic
SA_CALA = {
    "fabricBlue": dict(map="leinen", rgb=(.86, .82, .74), sm=.10),
    "linen":      dict(map="leinen", rgb=(.95, .93, .88), sm=.10),
    "fabricGrey": dict(map="leinen", rgb=(.80, .77, .71), sm=.10),
    "soft":       dict(map="leinen", rgb=(.90, .87, .80), sm=.10),
    "mustard":    dict(map="leinen", rgb=(.80, .58, .36), sm=.10),
    "sage":       dict(map="leinen", rgb=(.60, .63, .48), sm=.10),
    "clay":       dict(map="leinen", rgb=(.76, .45, .30), sm=.10),
    "accent":     dict(rgb=(.42, .55, .58), sm=.40),
    "walnut":     dict(map="eiche", rgb=(.58, .43, .29), sm=.42),
    "oak":        dict(map="eiche", rgb=(.82, .69, .52), sm=.40),
    "surface":    dict(map="eiche", rgb=(.74, .60, .43), sm=.42),
    "carcass":    dict(rgb=(.93, .92, .89), sm=.30),
    "dark":       dict(rgb=(.22, .20, .18), sm=.35),
    "black":      dict(rgb=(.16, .15, .14), sm=.40),
    "metal":      dict(rgb=(.80, .68, .47), sm=.60, me=.85),
    "glass":      dict(rgb=(.80, .86, .88), sm=.92),
    "ceramic":    dict(rgb=(.96, .95, .93), sm=.85),
}
STADTBLICK = {
    "fabricBlue": dict(map="samt", rgb=(.24, .25, .27), sm=.22),
    "fabricGrey": dict(map="samt", rgb=(.33, .34, .36), sm=.22),
    "linen":      dict(map="leinen", rgb=(.66, .63, .58), sm=.10),
    "soft":       dict(map="cognac", rgb=(1, 1, 1), sm=.45),
    "mustard":    dict(map="cognac", rgb=(1, .95, .90), sm=.45),
    "sage":       dict(map="samt", rgb=(.20, .31, .27), sm=.22),
    "clay":       dict(map="leder", rgb=(1, 1, 1), sm=.45),
    "accent":     dict(rgb=(.78, .60, .32), sm=.62, me=.90),
    "walnut":     dict(map="eiche", rgb=(.33, .21, .13), sm=.45),
    "oak":        dict(map="eiche", rgb=(.48, .33, .21), sm=.45),
    "surface":    dict(map="eiche", rgb=(.40, .26, .16), sm=.45),
    "carcass":    dict(rgb=(.17, .17, .18), sm=.35),
    "dark":       dict(rgb=(.08, .08, .09), sm=.40),
    "black":      dict(rgb=(.07, .07, .08), sm=.45),
    "metal":      dict(rgb=(.74, .58, .33), sm=.62, me=.90),
    "glass":      dict(rgb=(.32, .34, .35), sm=.92),
    "ceramic":    dict(rgb=(.93, .93, .92), sm=.85),
}


def g(short):
    return Q / "3dassets" / short / "model.glb"


def ph(pid):
    lighter = Q / "polyhaven-lod" / pid / (pid + "_1k.gltf")
    return lighter if lighter.exists() else Q / "polyhaven" / pid / (pid + "_1k.gltf")


def variant(*suffixes):
    return lambda name: any(name.endswith(s) for s in suffixes)


# ---------------------------------------------------------------- Einrichter
class Model:
    def __init__(self):
        self.s = {}
        self.solids = []
        self.lights = []

    def solid(self, x, y, z, w, h, d):
        self.solids.append(dict(center=[x, y, z], size=[w, h, d]))


class Einrichter:
    def __init__(self, name, prefix, palette):
        self.name, self.prefix, self.palette = name, prefix, palette
        self.m = Model()
        self.made = {}
        self.items = []

    def material(self, key):
        spec = self.palette.get(key)
        if spec is None:
            return None, None
        if key not in self.made:
            color = normal = None
            rgb = spec["rgb"]
            if spec.get("map"):
                color, normal = maps(spec["map"])
                if MAPS[spec["map"]][1]:
                    rgb = tuple(min(1.0, c * 255 / 226) for c in rgb)
            self.made[key] = finish(self.prefix + key, color, normal, rgb=tuple(rgb) + (1,),
                                    metallic=spec.get("me", 0), smoothness=spec.get("sm", .35))
        return self.made[key], TILE.get(spec.get("map"))

    def stell(self, label, path, pos, rotation=0, *, fit=None, scale=None, size=None, solid=False,
              select=lambda name: True, cutout=False, tilt=False):
        """Place one model, bottom centre at pos (x, floor-relative y, z).
        fit=(w,h,d): uniform scale to the given limits (None = free); size: explicit stretch per axis."""
        asset = load(path)
        parts = [p for p in asset.parts if select(p[0])]
        if "picture_frame" in str(path):  # the glass pane renders opaque dark in the game: picture only
            mats = asset.doc.get("materials", [])
            parts = [p for p in parts if p[1] is None or not mats[p[1]]["name"].endswith("_glass")]
        if tilt:  # lay a wheel-shaped model flat: its thin source axis z becomes height (proper rotation)
            parts = [(n, k, [(x, z, -y) for x, y, z in pos_], uv, faces) for n, k, pos_, uv, faces in parts]
        if not parts:
            raise ValueError(f"{label}: keine Teile in {path}")
        pts = [(-x, y, z) for _, _, pos_, _, _ in parts for x, y, z in pos_]
        lo = tuple(min(p[i] for p in pts) for i in range(3))
        hi = tuple(max(p[i] for p in pts) for i in range(3))
        dims = tuple(h - l for l, h in zip(lo, hi))
        if size is None:
            if fit:
                f = min(t / d for t, d in zip(fit, dims) if t)
            else:
                f = scale or 1.0
            size = tuple(d * f for d in dims)
        else:
            size = tuple(s if s else d for s, d in zip(size, dims))
        transform = fit_point(lo, hi, pos, size, rotation)
        materials = asset.doc.get("materials", [])
        box = [9e9, 9e9, 9e9, -9e9, -9e9, -9e9]
        for name, key, pos_, uv, faces in parts:
            mdoc = materials[key] if key is not None and key < len(materials) else {}
            textured = "baseColorTexture" in mdoc.get("pbrMetallicRoughness", {})
            mat, tile = (None, None) if textured else self.material(mdoc.get("name", ""))
            if mat is None:
                group = ("VE-" if textured else self.prefix) + Path(path).parent.name.replace("model", "")
                mat = asset.material(key, group, cutout, False)
            points = [transform((-p[0], p[1], p[2])) for p in pos_]
            for p in points:
                for i in range(3):
                    box[i] = min(box[i], p[i])
                    box[i + 3] = max(box[i + 3], p[i])
            surface = self.m.s.setdefault(mat, dict(material=mat, vertices=[], uv=[], indices=[]))
            start = len(surface["vertices"]) // 3
            normals = vertex_normals(points, faces) if tile else None
            for i, p in enumerate(points):
                surface["vertices"].extend(round(c, 5) for c in p)
                u, v = box_uv(p, normals[i], tile) if tile else (uv[i][0], 1 - uv[i][1])
                surface["uv"].extend((round(u, 6), round(v, 6)))
            for i in range(0, len(faces), 3):
                a, b, c = faces[i:i + 3]
                surface["indices"].extend((start + a, start + c, start + b))
        self.items.append(dict(label=label, box=box, solid=bool(solid),
                               tris=sum(len(f) // 3 for *_, f in parts)))
        if solid:
            x0, y0, z0, x1, y1, z1 = box
            h = min(y1 - y0, solid if isinstance(solid, float) else 1.2)
            inset = .04
            self.m.solid(round((x0 + x1) / 2, 3), round(y0 + h / 2, 3), round((z0 + z1) / 2, 3),
                         round(max(.05, x1 - x0 - inset), 3), round(h, 3), round(max(.05, z1 - z0 - inset), 3))
        return box

    def licht(self, name, position, aim, intensity, range_=4.5, angle=110, color=(1, .82, .62)):
        self.m.lights.append(dict(name=name, position=list(position), aim=list(aim), color=list(color),
                                  range=range_, angle=angle, intensity=intensity))

    def speichern(self, screen=.12):
        tris = 0
        for surface in self.m.s.values():
            v, idx, keep = surface["vertices"], surface["indices"], []
            for i in range(0, len(idx), 3):
                a, b, c = (v[j * 3:j * 3 + 3] for j in idx[i:i + 3])
                ab = [b[k] - a[k] for k in range(3)]
                ac = [c[k] - a[k] for k in range(3)]
                cr = [ab[1] * ac[2] - ab[2] * ac[1], ab[2] * ac[0] - ab[0] * ac[2], ab[0] * ac[1] - ab[1] * ac[0]]
                if sum(x * x for x in cr) > 1e-15:
                    keep.extend(idx[i:i + 3])
            surface["indices"] = keep
            tris += len(keep) // 3
        doc = dict(levels=[dict(screen=screen, surfaces=list(self.m.s.values()))],
                   solids=self.m.solids, lights=self.m.lights)
        OUT.mkdir(parents=True, exist_ok=True)
        path = OUT / (self.name + ".districtmodel")
        path.write_text(json.dumps(doc, separators=(",", ":"), allow_nan=False), encoding="utf-8")
        template = (RES / "QuartierFontanelles/Bahnwerk.districtmodel.meta").read_text(encoding="utf-8-sig")
        guid = uuid.uuid5(uuid.NAMESPACE_URL, "neondistrict/villen/" + path.name).hex
        Path(str(path) + ".meta").write_text(re.sub(r"(?m)^guid: \w+", "guid: " + guid, template, count=1),
                                            encoding="utf-8")
        folder = (RES / "QuartierFontanelles.meta").read_text(encoding="utf-8-sig")
        guid = uuid.uuid5(uuid.NAMESPACE_URL, "neondistrict/villen/ordner").hex
        Path(str(OUT) + ".meta").write_text(re.sub(r"(?m)^guid: \w+", "guid: " + guid, folder, count=1),
                                           encoding="utf-8")
        heavy = sorted(self.items, key=lambda it: -it["tris"])[:14]
        print("  schwerste Stuecke: " + ", ".join(f"{it['label']} {it['tris']}" for it in heavy))
        print(f"{path}: {tris} Dreiecke, {len(self.m.s)} Materialien, {len(self.m.solids)} Kollider, "
              f"{len(self.m.lights)} Lichter, {len(self.items)} Stuecke")
        return path

    # ------------------------------------------------------------ Pruefung
    def pruefen(self, tsv, floor, frei, plan, area, dy=0.0, only=lambda box: box[1] > -3):
        """dy shifts item heights into the inventory's floor frame; only picks the items to check (house or garage)."""
        checked = [dict(it, box=[v + (dy if i in (1, 4) else 0) for i, v in enumerate(it["box"])])
                   for it in self.items if only(it["box"])]
        rows = list(csv.DictReader(open(tsv, encoding="utf-8"), delimiter="\t"))
        obstacles = []
        for r in rows:
            if r["kind"] not in ("R", "C") or r["active"] != "1" or "Villen-Einrichtung" in r["path"]:
                continue
            if r["path"].startswith("Open World Streaming"):  # map roads/terrain under the villa
                continue
            b = [float(r[k]) for k in ("minx", "miny", "minz", "maxx", "maxy", "maxz")]
            b[1] -= floor
            b[4] -= floor
            if b[4] < .06 or b[1] > 2.7:
                continue
            if (b[3] - b[0]) * (b[5] - b[2]) > 30 and r["kind"] == "R":
                continue
            obstacles.append((r["kind"] + " " + "/".join(r["path"].split("/")[1:4]), b))
        tol = .03
        found = 0

        def overlap(a, b):
            return all(min(a[i + 3], b[i + 3]) - max(a[i], b[i]) > tol for i in range(3))
        for it in checked:
            a = it["box"]
            flat = a[4] - a[1] < .06
            if flat:
                continue
            hits = sorted({name for name, b in obstacles if overlap(a, b)})
            for name in hits[:6]:
                print(f"  ! {it['label']:<34} trifft {name}")
                found += 1
            for name, x0, x1, z0, z1 in frei:
                if a[1] < 1.9 and min(a[3], x1) - max(a[0], x0) > tol and min(a[5], z1) - max(a[2], z0) > tol:
                    print(f"  ! {it['label']:<34} liegt im Freihaltebereich {name}")
                    found += 1
        for i, it in enumerate(checked):
            for other in checked[i + 1:]:
                a, b = it["box"], other["box"]
                if a[4] - a[1] < .06 or b[4] - b[1] < .06:
                    continue
                if overlap(a, b) and (it["solid"] and other["solid"]):
                    print(f"  ! {it['label']} ueberschneidet {other['label']}")
                    found += 1
        print(f"Pruefung {self.name}: {found} Hinweise")
        self.plan(rows, floor, plan, area, checked)

    def plan(self, rows, floor, out, area, items):
        x0, x1, z0, z1 = area
        S = 40
        W, H = int((x1 - x0) * S) + 80, int((z1 - z0) * S) + 80
        im = Image.new("RGB", (W, H), (250, 250, 248))
        d = ImageDraw.Draw(im, "RGBA")
        P = lambda x, z: (40 + (x - x0) * S, H - 40 - (z - z0) * S)  # noqa: E731
        font = ImageFont.load_default()
        for gx in range(int(x0), int(x1) + 1):
            d.line([P(gx, z0), P(gx, z1)], fill=(225, 225, 225) if gx % 5 else (180, 180, 200))
            if gx % 2 == 0:
                d.text((P(gx, z0)[0] + 2, H - 30), str(gx), fill=(90, 90, 90), font=font)
        for gz in range(int(z0), int(z1) + 1):
            d.line([P(x0, gz), P(x1, gz)], fill=(225, 225, 225) if gz % 5 else (180, 180, 200))
            if gz % 2 == 0:
                d.text((4, P(x0, gz)[1] - 6), str(gz), fill=(90, 90, 90), font=font)
        for r in rows:
            if r["active"] != "1" or r["kind"] not in ("R", "C") or "Villen-Einrichtung" in r["path"]:
                continue
            b = [float(r[k]) for k in ("minx", "miny", "minz", "maxx", "maxy", "maxz")]
            if b[4] < floor - .15 or b[1] > floor + 2.6:
                continue
            if r["kind"] == "R" and (b[3] - b[0]) * (b[5] - b[2]) > 40:
                continue
            a, c = P(b[0], b[5]), P(b[3], b[2])
            d.rectangle([a, c], outline=(40, 40, 40) if r["kind"] == "C" else (170, 170, 170),
                        width=2 if r["kind"] == "C" else 1)
        for it in items:
            b = it["box"]
            a, c = P(b[0], b[5]), P(b[3], b[2])
            flat = b[4] - b[1] < .06
            d.rectangle([a, c], fill=(60, 140, 220, 40) if flat else (230, 80, 40, 90),
                        outline=(30, 90, 200) if flat else (200, 40, 20), width=2)
            if not flat:
                d.text((a[0] + 2, a[1] + 2), it["label"][:22], fill=(120, 20, 10), font=font)
        for li in self.m.lights:
            p = P(li["position"][0], li["position"][2])
            d.ellipse([p[0] - 5, p[1] - 5, p[0] + 5, p[1] + 5], fill=(255, 190, 0))
        im.save(out)
        print("Plan:", out)


# ---------------------------------------------------------------- Sa Cala
def sa_cala():
    e = Einrichter("SaCala", "SC-", SA_CALA)
    s = e.stell
    # Fensterlounge im Suedwesten des Wohnraums (vor der Glasfront, abseits des Eingangsweges)
    s("Tagesbett am Fenster", g("daybed-lounger"), (-8.6, 0, 14.72), 0, solid=.55)
    s("Rund-Teppich Jute", g("rug-round-jute"), (-8.6, 0, 16.05), 0, fit=(2.1, None, 2.1))
    s("Couchtisch rund", g("lobby-coffee-table"), (-8.6, 0, 16.15), 0, fit=(1.0, None, 1.0), solid=True)
    s("Leinensessel West", g("armchair-lounge"), (-10.75, 0, 16.35), 120, solid=True)
    s("Gaestesessel Ost", g("guest-armchair"), (-6.35, 0, 16.2), -110, solid=True)
    s("Bogenleuchte Fenster", g("floor-lamp-arc"), (-10.2, 0, 14.55), 90)
    s("Baum im Terrakottatopf", ph("potted_plant_01"), (-11.4, 0, 14.62), 30, fit=(None, 1.75, None), solid=.9)
    s("Beistelltisch Fenster", g("side-table-round"), (-7.05, 0, 14.6), 0, solid=True)
    s("Tischleuchte Fenster", g("table-lamp-dome"), (-7.05, .51, 14.6), 20)
    s("Muschel auf dem Couchtisch", ph("lambis_shell"), (-8.45, .40, 16.05), 40, fit=(.22, None, None))
    s("Vase auf dem Couchtisch", ph("ceramic_vase_04"), (-8.85, .40, 16.25), 0, fit=(None, .30, None))
    e.licht("Sa Cala Fensterlounge", (-8.6, 2.75, 15.6), (-8.6, 0, 15.9), 1.6, 4.6, 118)

    # Lounge am Sofa: Bogenleuchte und Hocker
    s("Bogenleuchte Sofa", g("floor-lamp-arc"), (-9.35, 0, 27.35), 90)
    s("Terrakotta-Hocker", g("pouffe-round"), (-4.95, 0, 26.95), 0, solid=True)

    # Sideboard an der Nordwand neben dem Essplatz, Kunst darueber
    s("Sideboard Eiche", g("chest-of-drawers"), (8.0, 0, 31.54), 180, size=(1.8, .86, .47), solid=True)
    s("Messingvase", ph("brass_vase_01"), (7.3, .86, 31.55), 0, fit=(None, .42, None))
    s("Keramikvase hoch", ph("ceramic_vase_03"), (7.62, .86, 31.56), 0, fit=(None, .36, None))
    s("Buecher Sideboard", ph("book_encyclopedia_set_01"), (8.3, .86, 31.55), 180, fit=(.42, None, None))
    s("Tischleuchte Sideboard", g("table-lamp-dome"), (8.68, .86, 31.52), 0)
    s("Bild ueber dem Sideboard", ph("hanging_picture_frame_02"), (8.0, 1.42, 31.755), 180, fit=(1.15, None, None))
    e.licht("Sa Cala Sideboard", (8.0, 2.7, 30.6), (8.0, .9, 31.6), 1.2, 4.0, 100)

    # Esstisch: Holzschale mit Zitronen, Kerzenleuchter, Vase
    top = .83
    s("Holzschale Esstisch", ph("wooden_bowl_01"), (6.5, top, 26.5), 0, fit=(.40, None, None))
    for i, (dx, dz) in enumerate(((-.06, -.04), (.07, .02), (-.01, .08))):
        s(f"Zitrone {i + 1}", ph("lemon"), (6.5 + dx, top + .025, 26.5 + dz), i * 70, fit=(None, .085, None))
    s("Kerzenleuchter links", ph("wooden_candlestick"), (5.55, top, 26.5), 0, fit=(None, .30, None))
    s("Kerzenleuchter rechts", ph("wooden_candlestick"), (7.45, top, 26.5), 0, fit=(None, .30, None))
    s("Vase Esstisch", ph("ceramic_vase_02"), (5.05, top, 26.45), 0, fit=(None, .24, None))

    # Kuechenzeile: Wasserkocher-Tablett, Obstschale, Weinflaschen
    kt = .94
    s("Wasserkocher mit Tablett", g("kettle-and-tray-set"), (11.3, kt, 22.6), -90)
    s("Obstschale Kueche", ph("wooden_bowl_01"), (11.3, kt, 20.92), 0, fit=(.32, None, None))
    for i, (dx, dz) in enumerate(((-.05, -.03), (.05, .03))):
        s(f"Apfel {i + 1}", ph("food_apple_01"), (11.3 + dx, kt + .02, 20.92 + dz), i * 90, fit=(None, .085, None))

    # Schlafzimmer: Bank am Bettende, Lesesessel mit Leuchte, Kommode mit Bild, Baum
    s("Bank am Bettende", g("coffee-table-rect"), (-7.0, 0, 38.72), 0, size=(1.3, .45, .5), solid=True)
    s("Wolldecke auf der Bank", g("throw-blanket-folded"), (-7.25, .45, 38.72), 0)
    s("Lesesessel Schlafzimmer", g("guest-armchair"), (-3.35, 0, 33.35), -45, solid=True)
    s("Stehleuchte Lesesessel", g("floor-lamp-drum"), (-2.6, 0, 32.62), 0)
    s("Beistelltisch Lesesessel", g("side-table-round"), (-4.3, 0, 32.68), 0, solid=True)
    s("Buch Lesesessel", ph("book_encyclopedia_set_01"), (-4.3, .51, 32.68), 90,
      select=variant("book03", "book04", "book05"), scale=1.0)  # 13.12: fit blew 7 cm up to 70 cm
    s("Kommode Schlafzimmer", g("chest-of-drawers"), (-8.0, 0, 32.42), 0, solid=True)
    s("Tischleuchte Kommode", g("table-lamp-square-shade"), (-8.4, .9, 32.42), 0)
    s("Vase Kommode", ph("ceramic_vase_02"), (-7.6, .9, 32.42), 0, fit=(None, .26, None))
    s("Bild ueber der Kommode", ph("hanging_picture_frame_02"), (-8.0, 1.38, 32.17), 0, fit=(1.0, None, None))
    s("Baum Schlafzimmer", ph("potted_plant_01"), (-11.3, 0, 33.0), 200, fit=(None, 1.55, None), solid=.9)
    e.licht("Sa Cala Leseecke", (-3.2, 2.6, 33.4), (-3.4, .4, 33.5), 1.3, 3.8, 110)

    # Flur: Konsole mit Leuchte und Bild am Ende
    s("Flurkonsole", g("console-table"), (0, 0, 41.62), 180, solid=True)
    s("Tischleuchte Flur", g("table-lamp-dome"), (-.4, .84, 41.62), 0)
    s("Vase Flur", ph("ceramic_vase_03"), (.35, .84, 41.64), 0, fit=(None, .34, None))
    s("Bild im Flur", ph("hanging_picture_frame_02"), (0, 1.36, 41.83), 180, fit=(.95, None, None))

    # Bad: Vorleger, Handtuchregal, Handtuecher, Pflegetablett, Baum
    s("Badvorleger", g("rug-wool-large"), (8.5, 0, 35.55), 0, size=(1.4, None, .8))
    s("Handtuchregal", g("towel-shelf-and-rail"), (2.24, 1.05, 33.5), 90)
    s("Handtuecher Waschtisch", g("folded-towel-stack"), (7.66, .96, 41.25), 180)
    s("Pflegetablett", g("amenity-tray"), (9.3, .96, 40.92), 180)
    s("Baum im Bad", ph("potted_plant_01"), (2.7, 0, 32.7), 80, fit=(None, 1.3, None), solid=.8)

    # Balkon: Lounge an der Nordbruestung, Sonnenschirmtisch, Tisch fuer zwei, Pflanzen
    s("Balkonsofa", g("lobby-sofa"), (17.2, 0, 31.3), 180, solid=.6)
    s("Balkon-Couchtisch", g("lobby-coffee-table"), (17.2, 0, 29.85), 0, fit=(.95, None, .95), solid=True)
    s("Balkonsessel West", g("lobby-armchair"), (15.35, 0, 29.75), 90, solid=.6)
    s("Balkonsessel Ost", g("lobby-armchair"), (19.05, 0, 29.75), -90, solid=.6)
    s("Balkon-Teppich", g("rug-wool-large"), (17.2, 0, 30.1), 0, size=(3.2, None, 2.4))
    s("Vase Balkontisch", ph("ceramic_vase_04"), (17.1, .40, 29.85), 0, fit=(None, .28, None))
    s("Sonnenschirm mit Tisch", g("poolside-table-and-parasol"), (18.0, 0, 22.45), 0)
    e.m.solid(18.0, .45, 22.45, .7, .9, .7)
    s("Tisch fuer zwei", ph("outdoor_table_chair_set_01"), (22.3, 0, 28.5), 0, solid=.9)
    s("Baum Balkon Nordost", ph("potted_plant_01"), (23.25, 0, 31.25), 10, fit=(None, 1.8, None), solid=.9)
    s("Pflanzkasten Ost", g("lobby-planter"), (23.5, 0, 25.6), 90, solid=True)
    s("Farn im Pflanzkasten", ph("fern_02"), (23.5, .55, 25.6), 90, select=variant("_a"), fit=(1.0, None, .5),
      cutout=True)

    sa_cala_nachtrag(e)
    sa_cala_garage(e)
    e.speichern()
    frei = [("Haustuer", -12, -9.9, 17.6, 20.0), ("Eingangsweg", -12, -2, 17.4, 19.9),
            ("Tablets Nordwand", 1.3, 6.0, 30.3, 31.85), ("Treppe und Bruecke", 1.5, 9.5, 14, 18.5),
            ("Balkontueren", 11.0, 13.5, 26.4, 30.6), ("Kuechenfront", 9.8, 10.96, 17.6, 23.6),
            ("Flurdurchgang", -1.4, 1.4, 31.5, 33.0), ("Tuer Schlafzimmer", -2.7, -1.5, 35, 38),
            ("Tuer Bad", 1.5, 2.7, 35, 38)]
    e.pruefen(BESTAND / "SaCala-inventur.tsv", 7.32, frei, BESTAND.parent / "plan-sacala-neu.png", (-13, 25, 13, 43))
    e.pruefen(BESTAND / "SaCala-garage-inventur.tsv", .04, GARAGE_FREI + [("Hausdurchgang", -9.6, -6.4, 10.5, 14)],
              BESTAND.parent / "plan-sacala-garage-neu.png", (-16.5, 16.5, -14.5, 14.5), dy=7.28,
              only=lambda box: box[1] < -3)


# ---------------------------------------------------------------- Stadtblick
def stadtblick():
    e = Einrichter("Stadtblick", "SB-", STADTBLICK)
    s = e.stell
    # Lounge am Panoramafenster (die leere Leseinsel im Sueden)
    s("Ecksofa Samt", g("corner-sofa-unit"), (7.6, 0, 15.05), 0, solid=.6)
    s("Couchtisch rund", ph("coffee_table_round_01"), (7.6, 0, 17.35), 0, fit=(1.1, None, 1.1), solid=True)
    s("Bronzehai", ph("bronze_shark_statue"), (7.6, .42, 17.35), 120, fit=(None, .26, None))
    s("Ledersessel links", ph("mid_century_lounge_chair"), (6.25, 0, 19.35), 160, solid=True)
    s("Ledersessel rechts", ph("mid_century_lounge_chair"), (8.95, 0, 19.35), 200, solid=True)
    s("Schachtisch", g("side-table-round"), (7.6, 0, 20.15), 0, solid=True)
    s("Schachspiel", ph("chess_set"), (7.6, .51, 20.15), 0, fit=(.42, None, None))
    s("Bogenleuchte Lounge", g("floor-lamp-arc"), (5.75, 0, 14.7), 90)
    s("Lederhocker", ph("Ottoman_01"), (10.25, 0, 17.4), 90, fit=(.8, None, None), solid=True)
    s("Baum am Panoramafenster", ph("potted_plant_01"), (11.25, 0, 14.75), 0, fit=(None, 1.8, None), solid=.9)
    e.licht("Stadtblick Lounge", (7.6, 2.75, 17.6), (7.6, 0, 17.6), 1.8, 4.8, 120)

    # Bibliothek zwischen Treppe und Aquarium mit Lesesessel
    for i, x in enumerate((-8.45, -7.51, -6.57, -5.63)):  # 13.12.2026: Buecherwand statt zwei Regalen
        s(f"Buecherregal {i + 1}", g("bookcase-5-shelf"), (x, 0, 14.32), 0, solid=True)
    s("Lesesessel Cognac", g("lobby-armchair"), (-5.2, 0, 16.3), 200, solid=True)
    s("Stehleuchte Bibliothek", g("floor-lamp-drum"), (-4.55, 0, 15.75), 0)
    s("Bueste", ph("marble_bust_01"), (-8.0, 1.09, 32.0), 160, fit=(None, .46, None))
    s("Messingvase Sideboard", ph("brass_vase_01"), (-9.6, 1.09, 32.0), 0, fit=(None, .5, None))
    e.licht("Stadtblick Bibliothek", (-5.6, 2.7, 15.8), (-5.6, .5, 15.5), 1.4, 4.0, 110)

    # Lounge am Sofa: Bogenleuchte
    s("Bogenleuchte Sofa", g("floor-lamp-arc"), (-7.45, 0, 29.45), 90)

    # Kochinsel und Esstisch
    s("Weinflaschen Insel", ph("wine_bottles_01"), (9.15, 1.0, 28.2), 90, fit=(.5, None, None))
    top = .84
    s("Kerzenleuchter links", ph("wooden_candlestick"), (1.8, top, 28.0), 0, fit=(None, .30, None))
    s("Kerzenleuchter rechts", ph("wooden_candlestick"), (2.8, top, 28.0), 0, fit=(None, .30, None))
    s("Messingvase Esstisch", ph("brass_vase_01"), (2.3, top, 28.0), 0, fit=(None, .34, None))

    # Schlafzimmer: Lederbank, Lesesessel, Kommode, Bild, Baum
    s("Lederbank am Bettende", ph("Ottoman_01"), (-7.0, 0, 37.2), 0, size=(1.3, .45, .5), solid=True)
    s("Lesesessel Schlafzimmer", g("lobby-armchair"), (-3.0, 0, 34.0), -45, solid=True)
    s("Stehleuchte Schlafzimmer", g("floor-lamp-drum"), (-2.3, 0, 33.55), 0)
    s("Beistelltisch Schlafzimmer", g("side-table-round"), (-3.95, 0, 33.55), 0, solid=True)
    s("Hochkommode", g("tallboy-5-drawer"), (-8.5, 0, 33.39), 0, solid=True)
    s("Tischleuchte Hochkommode", g("table-lamp-square-shade"), (-8.75, 1.27, 33.39), 0)
    s("Bild Schlafzimmer", ph("hanging_picture_frame_02"), (-6.4, 1.3, 33.14), 0, fit=(1.1, None, None))
    s("Baum Schlafzimmer", ph("potted_plant_01"), (-11.3, 0, 33.8), 120, fit=(None, 1.6, None), solid=.9)
    e.licht("Stadtblick Leseecke", (-3.0, 2.6, 34.0), (-3.1, .4, 34.0), 1.2, 3.8, 110)

    # Flur und Bad
    s("Flurkonsole", g("console-table"), (0, 0, 40.52), 180, solid=True)
    s("Tischleuchte Flur", g("table-lamp-dome"), (-.4, .84, 40.52), 0)
    s("Vase Flur", ph("ceramic_vase_03"), (.35, .84, 40.54), 0, fit=(None, .34, None))
    s("Badvorleger", g("rug-wool-large"), (8.35, 0, 36.7), 90, size=(1.2, None, .62))
    s("Handtuchregal", g("towel-shelf-and-rail"), (1.72, 1.05, 34.2), 90)
    s("Handtuecher Waschtisch", g("folded-towel-stack"), (6.17, 1.0, 40.4), 180)
    s("Pflegetablett", g("amenity-tray"), (7.85, 1.0, 40.42), 180)
    s("Baum im Bad", ph("potted_plant_01"), (2.3, 0, 33.75), 40, fit=(None, 1.3, None), solid=.8)

    stadtblick_nachtrag(e)
    stadtblick_garage(e)
    e.speichern()
    frei = [("Treppenankunft", -11.4, -8.3, 22.5, 26.5), ("Tablet Westwand", -12, -10.5, 23.9, 26.3),
            ("Tablet Nordwand", 1.3, 3.7, 30.6, 32.8), ("Flurdurchgang", -1.4, 1.4, 32.4, 33.6),
            ("Tuer Schlafzimmer", -2.7, -1.5, 35.2, 38.8), ("Tuer Bad", 1.5, 2.7, 35.2, 38.8),
            ("Kuechengang", 5.6, 11, 29.0, 30.8)]
    e.pruefen(BESTAND / "Stadtblick-inventur.tsv", 5.6, frei, BESTAND.parent / "plan-stadtblick-neu.png",
              (-13, 13, 13, 42))
    e.pruefen(BESTAND / "Stadtblick-garage-inventur.tsv", .04, GARAGE_FREI + [("Treppenvorraum", -11.5, -8.5, 9.5, 14)],
              BESTAND.parent / "plan-stadtblick-garage-neu.png", (-16.5, 16.5, -14.5, 14.5), dy=5.56,
              only=lambda box: box[1] < -3)


# ---------------------------------------------------------------- Nachtrag 13.12.2026
# Leere Raeume nach dem Rundgang vom 13.12.: Baeder (Spa-Ecke, Korb, Bilder), Schreibplaetze in den Schlafzimmern,
# Bilder an kahlen Waenden, Stadtblick-Bibliothek (Buecherwand, Schreibtisch) und je eine Werkstattecke in den
# Garagen - abseits der zehn Stellplaetze und der Fahrwege zum Tor. Werkstatt-Requisiten wie in der Wohnwagen-Garage.
WQ = HERE.parent / "Wohnwagen20261203" / "Quellen"
GARAGE_FREI = [("Einfahrt", -4.6, 4.6, -14.2, -8.0)]


def wph(pid):
    lightest = HERE.parent / "Villen20261213" / "lod" / pid / (pid + "_1k.gltf")
    if lightest.exists():
        return lightest
    lighter = WQ / "polyhaven-lod" / pid / (pid + "_1k.gltf")
    return lighter if lighter.exists() else WQ / "polyhaven" / pid / (pid + "_1k.gltf")


def ohne_glas(name):
    return not name.endswith("_glass")


def reifen(e, label, pos, count, turn=0):
    """Spare tyres laid flat and stacked (one collider for the stack)."""
    x, y, z = pos
    for i in range(count):
        e.stell(f"{label} {i + 1}", wph("old_tyre"), (x, y + i * .16, z), turn + i * 37, tilt=True)
    e.m.solid(x, y + .08 * count, z, .56, .16 * count, .56)


def sa_cala_nachtrag(e):
    s = e.stell
    # Bad: Spa-Ecke an der Suedwand, Hocker an der Wanne, Waeschekorb, Bilder, Teppich, Pflanze
    s("Spa-Liege Bad", g("relaxation-lounger"), (4.3, 0, 33.25), 90, solid=.6)
    s("Beistelltisch Spa", ph("side_table_tall_01"), (5.55, 0, 33.0), 0, solid=True)
    s("Handtuecher Spa", g("folded-towel-stack"), (5.55, .76, 33.0), 10)
    s("Teppich Bad rund", g("rug-round-jute"), (5.7, 0, 37.0), 0, fit=(2.2, None, 2.2))
    s("Hocker an der Wanne", g("side-table-round"), (9.95, 0, 34.4), 0, solid=True)
    s("Handtuecher Wanne", g("folded-towel-stack"), (9.95, .506, 34.4), 90)
    s("Waeschekorb", ph("wicker_basket_02"), (10.35, 0, 41.3), 180, fit=(None, .42, None), solid=True)
    s("Bild Bad West", ph("hanging_picture_frame_02"), (2.125, 1.18, 39.7), 90, fit=(None, .75, None))
    s("Bild Bad Ost", ph("hanging_picture_frame_03"), (11.83, 1.25, 34.4), -90, fit=(None, .7, None),
      select=ohne_glas)
    s("Pflanze Bad Ecke", ph("potted_plant_02"), (11.25, 0, 32.75), 30, fit=(None, 1.1, None), solid=.8)
    e.licht("Sa Cala Bad Spa", (4.9, 2.75, 33.6), (4.9, 0, 33.4), 1.1, 3.8, 110)

    # Schlafzimmer: Schreibplatz an der Flurwand, Bild ueber dem Sideboard an der Westwand
    s("Schreibkonsole", g("console-table"), (-2.29, 0, 39.9), -90, solid=True)
    s("Stuhl Schreibkonsole", g("dining-chair-upholst"), (-2.8, 0, 39.9), 90, solid=True)
    s("Tischleuchte Schreibkonsole", g("table-lamp-square-shade"), (-2.3, .84, 40.32), 0)
    s("Bilderrahmen Schreibkonsole", ph("standing_picture_frame_02"), (-2.32, .84, 39.5), -90,
      fit=(None, .22, None))
    s("Bronzepferd Schreibkonsole", ph("horse_statue_01"), (-2.3, .84, 39.88), -70, fit=(None, .24, None))
    s("Bild ueber der Schreibkonsole", ph("hanging_picture_frame_02"), (-2.115, 1.38, 39.9), -90,
      fit=(.95, None, None))
    s("Bild ueber dem Sideboard West", ph("hanging_picture_frame_03"), (-11.82, 1.62, 37.3), 90,
      fit=(None, .85, None))

    # Wohnen: Konsole hinter dem Sofa mit Leuchte, Buechern und Vase
    s("Sofakonsole", g("console-table"), (-7.7, 0, 27.85), 0, solid=True)
    s("Tischleuchte Sofakonsole", g("table-lamp-dome"), (-8.12, .84, 27.85), 0)
    s("Buecher Sofakonsole", ph("book_encyclopedia_set_01"), (-7.62, .84, 27.85), 90,
      select=variant("book03", "book04", "book05", "book06", "book07"), scale=1.0)
    s("Messingvase Sofakonsole", ph("brass_vase_03"), (-7.25, .84, 27.85), 0, fit=(None, .26, None))
    e.licht("Sa Cala Sofa", (-7.6, 2.75, 26.2), (-7.6, 0, 25.6), 1.3, 4.6, 118)


def sa_cala_garage(e):
    s = e.stell
    y = -7.28              # garage floor top (villa y .04) below the house floor
    W, N = -15.78, 13.60   # west and north wall faces; west pilasters at z 5.5 and 11
    # Werkbank zwischen den Pilastern der Westwand, Truhe, Regal in der Ecke
    s("Werkbank", wph("wooden_table_02"), (W + .37, y, 8.25), 90, size=(2.0, .90, .72), solid=True)
    top = y + .90
    s("Schraubstock", wph("bench_vice_01"), (W + .55, top, 7.5), 90)
    s("Werkzeugkoffer Werkbank", wph("metal_toolbox"), (W + .25, top, 8.45), 95)
    s("Oeldose Werkbank", wph("oil_tin"), (W + .22, top, 9.0), 70)
    s("Spray Werkbank", wph("lubricant_spray"), (W + .45, top, 9.12), 0)
    s("Karton unter der Werkbank", wph("cardboard_box_01"), (W + .3, y, 8.95), 90)
    s("Hocker Werkbank", wph("metal_stool_02"), (W + 1.15, y, 8.0), 20, solid=True)
    s("Wanduhr Werkstatt", ph("wall_clock"), (W + .03, y + 2.25, 8.25), 90)
    s("Werkzeugtruhe", wph("metal_tool_chest"), (W + .22, y, 10.05), 90, solid=True)
    s("Kiste auf der Truhe", wph("plastic_crate_03"), (W + .25, y + .65, 10.05), 90)
    s("Garagenregal", wph("steel_frame_shelves_02"), (W + .26, y, 12.05), 90, solid=True)
    s("Kanister im Regal", wph("metal_jerrycan"), (W + .26, y + .13, 12.05), 90)
    s("Karton im Regal", wph("cardboard_box_01"), (W + .26, y + 1.15, 12.05), 0)
    s("Kiste im Regal", wph("plastic_crate_03"), (W + .26, y + 1.65, 12.05), 90)
    s("Reifenfueller", wph("tire_pump"), (W + .06, y, 13.2), 90)
    # Werkzeugwagen und Ersatzreifen an der Nordwand (der Hausdurchgang bei x -8 bleibt frei)
    s("Werkzeugwagen", wph("tool_cart"), (-13.9, y, N - .39), 180, solid=True)
    s("Oelkanne Werkzeugwagen", wph("small_oil_can_01"), (-13.6, y + .96, N - .4), 160)
    reifen(e, "Ersatzreifen Nord", (-12.55, y, N - .36), 4)
    e.licht("Sa Cala Werkstatt", (-14.4, y + 4.9, 10.2), (-15.2, y, 9.8), 1.6, 7.0, 110)
    # Reifen- und Pflegeecke im Suedosten
    E, S = 15.78, -13.60
    reifen(e, "Reifensatz Suedost A", (E - .36, y, S + .36), 4, 15)
    reifen(e, "Reifensatz Suedost B", (E - 1.02, y, S + .38), 4, 50)
    s("Werkzeugtruhe Ost", wph("metal_tool_chest"), (E - .22, y, -9.9), -90, solid=True)
    s("Oeldose Truhe", wph("oil_tin"), (E - .2, y + .65, -10.05), -60)
    s("Kanister Suedost", wph("metal_jerrycan_green"), (13.35, y, S + .1), 175)
    s("Kanister Suedost 2", wph("metal_jerrycan"), (12.95, y, S + .1), 185)
    s("Karton Suedost", wph("cardboard_box_01"), (12.2, y, S + .28), 90, solid=True)
    s("Karton Suedost 2", wph("cardboard_box_01"), (12.22, y + .34, S + .28), 84)


def stadtblick_nachtrag(e):
    s = e.stell
    # Bibliothek: Schreibtisch auf Teppich, zweiter Lesesessel mit Beistelltisch, Bronzewal an der Treppe
    s("Teppich Bibliothek", g("rug-wool-large"), (-6.9, 0, 19.15), 0, size=(3.1, None, 2.3))
    s("Schreibtisch Bibliothek", g("dining-table-6seat"), (-6.9, 0, 19.1), 0, size=(1.5, None, .78), solid=True)
    s("Stuhl Schreibtisch", g("dining-chair-upholst"), (-6.9, 0, 19.78), 180, solid=True)
    top = .773
    s("Schreibtischleuchte", ph("desk_lamp_arm_01"), (-7.45, top, 18.98), 160)
    s("Buecher Schreibtisch", ph("book_encyclopedia_set_01"), (-6.35, top, 19.0), 90,
      select=variant("book03", "book04", "book05", "book06", "book07"), scale=1.0)
    s("Bronzerochen Schreibtisch", ph("bronze_ray_statue"), (-6.95, top, 18.9), 25, fit=(None, .2, None))
    s("Lesesessel Bibliothek", ph("modern_arm_chair_01"), (-8.25, 0, 16.45), 155, solid=True)
    s("Beistelltisch Bibliothek", g("side-table-round"), (-6.75, 0, 16.05), 0, solid=True)
    s("Kaminuhr Beistelltisch", ph("mantel_clock_01"), (-6.75, .506, 16.05), 180, fit=(.3, None, None),
      select=ohne_glas)
    s("Bronzewal", ph("bronze_whale_statue"), (-8.0, 0, 21.65), 120, solid=.9)
    e.licht("Stadtblick Schreibtisch", (-6.9, 2.7, 19.2), (-6.9, .7, 19.0), 1.2, 3.8, 100)

    # Bad: Spa-Ecke an der Suedwand, Waeschekorb, Bilder, Teppich, Pflanze
    s("Spa-Liege Bad", g("relaxation-lounger"), (4.15, 0, 33.75), 90, solid=.6)
    s("Beistelltisch Spa", ph("side_table_tall_01"), (5.4, 0, 33.5), 0, solid=True)
    s("Handtuecher Spa", g("folded-towel-stack"), (5.4, .76, 33.5), 10)
    s("Teppich Bad rund", g("rug-round-jute"), (5.3, 0, 37.0), 0, fit=(2.0, None, 2.0))
    s("Waeschekorb", ph("wicker_basket_02"), (8.68, 0, 40.38), 180, fit=(None, .42, None), solid=True)
    s("Bild Bad West", ph("hanging_picture_frame_02"), (1.615, 1.18, 39.8), 90, fit=(None, .75, None))
    s("Bild Bad Ost", ph("hanging_picture_frame_03"), (11.865, 1.25, 37.85), -90, fit=(None, .7, None),
      select=ohne_glas)
    s("Pflanze Bad Ecke", ph("potted_plant_02"), (11.3, 0, 33.7), 30, fit=(None, 1.1, None), solid=.8)
    e.licht("Stadtblick Bad Spa", (4.6, 2.75, 34.0), (4.5, 0, 33.8), 1.0, 3.8, 110)

    # Schlafzimmer: Schreibplatz an der Flurwand, Bild ueber dem Sideboard an der Westwand
    s("Schreibkonsole", g("console-table"), (-1.775, 0, 39.75), -90, solid=True)
    s("Stuhl Schreibkonsole", g("dining-chair-upholst"), (-2.28, 0, 39.75), 90, solid=True)
    s("Tischleuchte Schreibkonsole", g("table-lamp-square-shade"), (-1.78, .84, 40.17), 0)
    s("Bilderrahmen Schreibkonsole", ph("standing_picture_frame_02"), (-1.8, .84, 39.35), -90,
      fit=(None, .22, None))
    s("Messingvase Schreibkonsole", ph("brass_vase_03"), (-1.78, .84, 39.75), 0, fit=(None, .24, None))
    s("Bild ueber der Schreibkonsole", ph("hanging_picture_frame_02"), (-1.605, 1.38, 39.75), -90,
      fit=(.95, None, None))
    s("Bild ueber dem Sideboard West", ph("hanging_picture_frame_03"), (-11.85, 1.62, 36.95), 90,
      fit=(None, .85, None))


def stadtblick_garage(e):
    s = e.stell
    y = -5.56              # garage floor top (villa y .04) below the house floor
    E, S = 15.68, -13.85   # east pilaster face (collection panels start at 1.35 m) and south wall
    s("Werkbank", wph("wooden_table_02"), (13.3, y, S + .37), 180, size=(1.8, .90, .72), solid=True)
    top = y + .90
    s("Schraubstock", wph("bench_vice_01"), (12.62, top, S + .55), 180)
    s("Werkzeugkoffer Werkbank", wph("metal_toolbox"), (13.45, top, S + .25), 175)
    s("Oeldose Werkbank", wph("oil_tin"), (13.95, top, S + .22), 160)
    s("Spray Werkbank", wph("lubricant_spray"), (14.1, top, S + .42), 0)
    s("Hocker Werkbank", wph("metal_stool_02"), (12.9, y, S + 1.2), 40, solid=True)
    s("Wanduhr Werkstatt", ph("wall_clock"), (13.3, y + 2.2, S + .03), 0)
    s("Reifenfueller", wph("tire_pump"), (14.55, y, S + .06), 0)
    s("Werkzeugtruhe", wph("metal_tool_chest"), (E - .22, y, -12.55), -90, solid=True)
    s("Kiste auf der Truhe", wph("plastic_crate_03"), (E - .22, y + .65, -12.55), -90)
    reifen(e, "Ersatzreifen Ost A", (E - .34, y, -11.05), 3, 10)
    reifen(e, "Ersatzreifen Ost B", (E - 1.0, y, -11.2), 3, 70)
    s("Kanister", wph("metal_jerrycan_green"), (11.55, y, S + .1), 5)
    s("Kanister 2", wph("metal_jerrycan"), (11.15, y, S + .1), -8)
    s("Karton", wph("cardboard_box_01"), (10.5, y, S + .28), 90, solid=True)
    e.licht("Stadtblick Werkstatt", (13.3, y + 4.8, -12.2), (13.3, y, -13.0), 1.5, 6.5, 110)


if __name__ == "__main__":
    which = sys.argv[1] if len(sys.argv) > 1 else "alle"
    vorbereiten(which == "alle")
    if which in ("sacala", "alle"):
        sa_cala()
    if which in ("stadtblick", "alle"):
        stadtblick()
    platzhalter()
