"""Generate the four exterior dressing parcels from the baked road and building footprints.

Requires NumPy and Shapely 2.1 or later. Inputs are read-only.
"""

from pathlib import Path
import argparse, struct, json, math, random, collections
from BuildStreetLife import decorate
import numpy as np
from shapely.geometry import Polygon, Point, LineString, box
from shapely.ops import unary_union
from shapely import constrained_delaunay_triangles

PROJECT_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUTPUT = PROJECT_ROOT / "Assets/ExternalPacks/Resources/ExteriorPack/Sites"
root = PROJECT_ROOT / "Assets/Resources/NeonMap"
urban = json.loads(
    json.loads((root / "UrbanLayout.json").read_text(encoding="utf-8-sig"))[
        "payloadJson"
    ]
)["buildings"]
roads = json.loads((root / "ExactRoadBindings.json").read_text(encoding="utf-8-sig"))[
    "lines"
]


def f(bits):
    return struct.unpack("<f", struct.pack("<i", bits))[0]


allroads = []
for l in roads:
    points = [(f(v["xBits"]), f(v["zBits"])) for v in l["worldPointBits"]]
    if len(points) >= 2 and l["sourceKind"] != "clover":
        line = LineString(points)
        width = {
            "Main": 11,
            "Minor": 9,
            "Residential": 7,
            "Service": 7,
            "Motorway": 24,
            "Track": 14,
        }[l["class"]]
        allroads.append((line, width, l["class"]))


def poly(c, r, f, x0, z0, x1, z1):
    return Polygon(
        [c + r * x + f * z for x, z in [(x0, z0), (x0, z1), (x1, z1), (x1, z0)]]
    )


def axes(b):
    c = np.array(list(b["center"].values()))
    f = np.array(list(b["front"].values()))
    return c, np.array([f[1], -f[0]]), f


def footprint(b):
    c, r, f = axes(b)
    x, z = list(b["size"].values())
    return poly(c, r, f, -x / 2, -z / 2, x / 2, z / 2)


ids = [
    "map:block:128:1/building",
    "map:block:127:5/building/1",
    "map:block:185:3/building",
]
names = ["Boulevard", "Homes", "Freight", "Forest"]


class Site:
    def __init__(self, i):
        self.i = i
        self.placements = []
        self.ground = collections.defaultdict(list)
        self.taken = []
        if i < 3:
            src = next(b for b in urban if b["id"] == ids[i])
            c, r, fr = axes(src)
        else:
            c = np.array([2232.0, 2187.0])
            r = np.array([0.83, 0.558])
            fr = np.array([-r[1], r[0]])
        self.c, self.r, self.fr = c, r, fr
        self.yaw = math.degrees(math.atan2(fr[0], fr[1]))
        self.rng = random.Random(913 + i)
        nearby = Point(c).buffer(760)
        roadset = [(g, w, k) for g, w, k in allroads if g.intersects(nearby)]
        self.asphalt = unary_union(
            [
                g.buffer(w / 2 + 0.26, join_style="mitre", mitre_limit=3)
                for g, w, k in roadset
            ]
        )
        self.corridor = unary_union(
            [
                g.buffer(
                    w / 2 + (2.12 if i != 3 else 0.65),
                    join_style="mitre",
                    mitre_limit=3,
                )
                for g, w, k in roadset
            ]
        )
        self.sidewalk = unary_union(
            [
                g.buffer(w / 2 + 1.96, join_style="mitre", mitre_limit=3)
                for g, w, k in roadset
                if k not in ("Track", "Motorway")
            ]
        ).difference(self.asphalt)
        buildings = [
            footprint(b)
            for b in urban
            if b["placed"] and np.linalg.norm(axes(b)[0] - c) < 760
        ]
        self.buildings = unary_union(buildings)
        self.forbidden = self.corridor.union(self.buildings.buffer(0.42))
        self.cover = []

    def point(self, x, z):
        return self.c + self.r * x + self.fr * z

    def rect(self, *bounds):
        return poly(self.c, self.r, self.fr, *bounds)

    def prop(
        self, k, x, z, yaw=0, scale=1, rad=0.3, h=0, occupied=False, sidewalk=False
    ):
        p = self.point(x, z)
        pt = Point(p)
        mask = self.asphalt.union(self.buildings) if sidewalk else self.forbidden
        if mask.distance(pt) < rad or (
            occupied and any(np.linalg.norm(p - a) < rad + b for a, b in self.taken)
        ):
            return False
        self.placements.append(
            [k, float(p[0]), float(p[1]), float(h), self.yaw + yaw, float(scale)]
        )
        if occupied:
            self.taken.append((p, rad))
        return True

    def surf(self, k, geom, h=0.048, step=5, uv=2.5):
        if geom.is_empty or geom.area < 0.05:
            return
        self.cover.append((k, geom))
        # Subdivide to follow the same sampled terrain as the original map.
        x0, z0, x1, z1 = geom.bounds
        pts = []
        ids = []
        index = {}
        for x in range(math.floor(x0 / step), math.ceil(x1 / step)):
            for z in range(math.floor(z0 / step), math.ceil(z1 / step)):
                piece = geom.intersection(
                    box(x * step, z * step, (x + 1) * step, (z + 1) * step)
                )
                if piece.area < 0.0001:
                    continue
                for tri in constrained_delaunay_triangles(piece).geoms:
                    if tri.area < 0.0001:
                        continue
                    v = list(tri.exterior.coords)[:3]
                    if (v[1][0] - v[0][0]) * (v[2][1] - v[0][1]) > (
                        v[1][1] - v[0][1]
                    ) * (v[2][0] - v[0][0]):
                        v.reverse()
                    for px, pz in v:
                        key = (round(px, 4), round(pz, 4))
                        if key not in index:
                            index[key] = len(pts)
                            pts.append(key)
                        ids.append(index[key])
        if ids:
            self.ground[k].append((pts, ids, h, uv))

    def design(self):
        i = self.i
        rng = self.rng
        prop = self.prop
        if i < 2:
            limit = (
                self.rect(-77, -65, 77, 56) if i == 1 else self.rect(-65, -21, 65, 42)
            )
            self.surf(
                "herringbone_pavement_02" if i == 0 else "brick_pavement_03",
                self.sidewalk.intersection(limit).difference(self.buildings),
                0.137,
                3,
                2.4,
            )
            fore = self.rect(-19, 6, 19, 17).difference(self.forbidden)
            self.surf(
                "brick_pavement_03" if i == 0 else "herringbone_pavement_02",
                fore,
                0.055,
                3,
            )
            if i == 0:
                for x in (-29, -17, -4, 11, 23, 36):
                    for z in (9.4, 11.7, 14.5, 17.8):
                        if prop(
                            "modular_street_seating",
                            x,
                            z,
                            180,
                            1,
                            0.8,
                            occupied=True,
                            sidewalk=True,
                        ):
                            prop(
                                "metal_trash_can",
                                x + 1.9,
                                z,
                                45,
                                0.96,
                                0.32,
                                sidewalk=True,
                            )
                            break
                for x in (-24, 16):
                    for z in (9.8, 12.5, 15):
                        if prop("fire_hydrant", x, z, 35, 1, 0.2, sidewalk=True):
                            break
                for x in (-12, 13, 32):
                    prop("utility_box_02", x, 8.0, 10, 1, 0.5, sidewalk=True)
            else:
                # The public road separates two front gardens. Keep the footways
                # open and leave matching gaps for both iron gates and paths.
                for row, gate in [(9.1, 1.0), (26.8, 6.0)]:
                    for x in range(-41, 44, 2):
                        if abs(x - gate) < 2.8 or (-20 < x < -16) or (25 < x < 29):
                            continue
                        prop("clipped-hedge-straight", x, row, 0, 1.0, 0.58)
                    if prop("large_iron_gate", gate, row, 0, 1.0, 0.8):
                        for side in (-1, 1):
                            prop("garden-pier", gate + 1.7 * side, row, 0, 1, 0.25)
                for x in (-41, 43):
                    for z in (28.3, 30.3, 32.3):
                        prop("clipped-hedge-straight", x, z, 90, 1, 0.58)
                approach = self.rect(4.55, 24.0, 7.45, 43.0).difference(self.forbidden)
                self.surf("herringbone_pavement_02", approach, 0.054, 2, 1.9)
                for x, z, kind, size in [
                    (-10, 4, "silver-birch", 1.0),
                    (12, 3, "silver-birch", 1.06),
                    (-27, 7.0, "silver-birch", 0.88),
                    (31, 6.7, "sugar-maple", 0.97),
                    (-16, 30.4, "sugar-maple", 0.85),
                    (26, 29.4, "silver-birch", 0.96),
                ]:
                    prop(kind, x, z, rng.randrange(360), size, 1.0, occupied=True)
                for x in (-31, -22, -12, -4, 16, 24, 34):
                    for step in range(3):
                        prop(
                            "shrub_03",
                            x + 0.62 * step,
                            28.8 + 0.47 * (step % 2),
                            rng.randrange(360),
                            3.4,
                            0.25,
                        )
                for row in [-14.5, -33.0]:
                    for x in np.arange(-34, 35, 2):
                        if (x % 20) < 4:
                            continue
                        prop("clipped-hedge-straight", x, row, 0, 1, 0.65)
                for x in (-34, -14, 14, 34):
                    for z in np.arange(-30, 4, 2):
                        prop("clipped-hedge-straight", x, z, 90, 1, 0.65)
                    prop("clipped-hedge-corner", x, 10, 0, 1, 0.65)
                for x, z in [(7, 11.8), (-23, -14.5), (17, -33)]:
                    if prop("large_iron_gate", x, z, 0, 0.88, 0.9):
                        for side in (-1, 1):
                            prop("garden-pier", x + side * 1.52, z, 0, 1, 0.22)
                for x in (-28, -20, 19, 34):
                    for z in (4, -16):
                        if prop("garden-pier", x, z, 0, 1, 0.27):
                            prop("garden-pier", x + 2.4, z, 0, 1, 0.27)
                for x in range(-49, 52, 6):
                    for z in [-47 + rng.uniform(-4, 4), -28 + rng.uniform(-4, 4)]:
                        prop(
                            "sugar-maple" if rng.random() < 0.66 else "silver-birch",
                            x + rng.uniform(-2, 2),
                            z,
                            rng.randrange(360),
                            rng.uniform(0.73, 1.11),
                            2.0,
                            occupied=True,
                        )
                for x in (-23, -18, 17, 25, 36):
                    for z in [-7, 1, 8]:
                        prop(
                            "shrub_03",
                            x,
                            z,
                            rng.randrange(360),
                            rng.uniform(2.8, 4),
                            0.5,
                        )
        if i == 2:
            # Broad delivery apron on both hall flanks, separated from the public carriageway.
            yard = self.rect(-37, -34, 43, 14).difference(self.forbidden)
            apron = self.rect(-18, -14, 20, 14).intersection(yard)
            gravel = self.rect(-36, -32, 35, 10).intersection(yard).difference(apron)
            self.surf("rough_concrete", apron)
            self.surf("gravel_floor_02", gravel)
            self.surf("rocky_gravel", yard.difference(apron.union(gravel)))
            for x in range(-36, 43, 6):
                prop("concrete-wall", x, -32, 0, 1, 1)
            for x in (-36, 40):
                for z in range(-30, 11, 2):
                    prop("modular_chainlink_fence", x, z, 90, 1, 0.72)
            for x in list(range(-34, -17, 2)) + list(range(20, 40, 2)):
                prop("modular_chainlink_fence", x, 10, 0, 1, 0.7)
            for x, z, turn, stack in [
                (-20, -3, 4, 2),
                (-27, -3, 0, 1),
                (21, -7, 89, 2),
                (26, -16, 87, 1),
                (-18, -23, 91, 2),
                (8, -23, 90, 1),
                (26, 3, 86, 1),
            ]:
                if (
                    prop("shipping-container-20ft", x, z, turn, 1, 3.3, 0.07, True)
                    and stack == 2
                ):
                    prop("shipping-container-20ft", x, z, turn, 1, 3.3, 2.66)
            for x, z in [(-16, 4), (15, 3), (19, 7), (-12, -15), (6, -15), (27, 5)]:
                for j in range(5):
                    prop("wooden-pallet", x, z, 4 * j, 0.99, 0.7, 0.065 + 0.146 * j)
            for x in (-18, -13, -6, 6, 13, 18, 29):
                prop("folding-steel-bollard", x, 12, 0, 1, 0.25, 0.044)
            for x in (-14, 13):
                prop("utility_box_02", x, 5, 0, 1.16, 0.6, 0.06)
            for row in range(3):
                for x in range(-100, 101, 7):
                    z = -43 - row * 9 + rng.uniform(-3, 3)
                    prop(
                        "sugar-maple" if (row + x) % 4 else "norway-spruce",
                        x + rng.uniform(-2, 2),
                        z,
                        rng.randrange(360),
                        rng.uniform(0.84, 1.2),
                        2.1,
                        occupied=True,
                    )
            for x in [-62, 66]:
                for z in range(-44, 20, 8):
                    prop(
                        "silver-birch",
                        x + rng.uniform(-2, 2),
                        z,
                        rng.randrange(360),
                        rng.uniform(0.75, 1.12),
                        2.2,
                        occupied=True,
                    )
        if i == 3:
            forest = self.rect(-145, -80, 145, 100).difference(self.forbidden)
            edge = (
                self.corridor.buffer(4.3).difference(self.corridor).intersection(forest)
            )
            path = (
                LineString(
                    [
                        self.point(x, 25 + 6 * math.sin(x / 25))
                        for x in range(-155, 160, 5)
                    ]
                )
                .buffer(1.5)
                .intersection(forest)
            )
            self.surf("grass_path_3", edge, 0.039, 4, 2.3)
            self.surf("forest_ground_04", path.difference(edge), 0.039, 4, 2.3)
            self.surf(
                "forest_leaves_03", forest.difference(edge.union(path)), 0.039, 5, 2.2
            )
            for x in range(-137, 138, 10):
                for z in range(-63, 85, 10):
                    xx = x + rng.uniform(-4, 4)
                    zz = z + rng.uniform(-4, 4)
                    if (
                        not forest.contains(Point(self.point(xx, zz)))
                        or self.corridor.distance(Point(self.point(xx, zz))) < 2.5
                    ):
                        continue
                    choice = rng.random()
                    # Mature existing trunk positions are populated from the streamed tree bank.
                    if choice < 0.24:
                        prop(
                            "young-spruce",
                            xx,
                            zz,
                            rng.randrange(360),
                            rng.uniform(1.02, 1.65),
                            1.1,
                        )
                    elif choice < 0.48:
                        prop(
                            "bilberry-bush",
                            xx,
                            zz,
                            rng.randrange(360),
                            rng.uniform(1.4, 2.6),
                            0.55,
                        )
                    elif (
                        choice > 0.88
                        and self.corridor.distance(Point(self.point(xx, zz))) > 5.9
                    ):
                        prop(
                            "norway-spruce" if choice < 0.96 else "silver-birch",
                            xx,
                            zz,
                            rng.randrange(360),
                            rng.uniform(0.66, 0.89),
                            3,
                        )
                    elif choice < 0.70:
                        prop(
                            "shrub_03",
                            xx,
                            zz,
                            rng.randrange(360),
                            rng.uniform(2.3, 4.0),
                            0.55,
                        )

    def save(self, dest, label=None):
        label = label or names[self.i]
        with (dest / (label + ".bytes")).open("wb") as f:

            def integer(v):
                f.write(struct.pack("<i", v))

            def string(s):
                b = s.encode()
                integer(len(b))
                f.write(b)

            integer(1)
            integer(len(self.placements))
            for k, *values in self.placements:
                string(k)
                f.write(struct.pack("<5f", *values))
            # One native renderer per surface, height and UV scale in this cell.
            merged = {}
            for material, groups in self.ground.items():
                for vertices, triangles, lift, scale in groups:
                    points, indices = merged.setdefault(
                        (material, lift, scale), ([], [])
                    )
                    start = len(points)
                    points.extend(vertices)
                    indices.extend(start + index for index in triangles)
            integer(len(merged))
            for (material, lift, scale), (points, indices) in merged.items():
                string(material)
                f.write(struct.pack("<ffii", lift, scale, len(points), len(indices)))
                f.write(np.asarray(points, "<f4").tobytes())
                f.write(np.asarray(indices, "<i4").tobytes())
        print(
            label,
            collections.Counter(x[0] for x in self.placements),
            [(k, round(g.area)) for k, g in self.cover],
            flush=True,
        )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    dest = parser.parse_args().output
    dest.mkdir(parents=True, exist_ok=True)
    extensions = []
    for index in range(4):
        site = Site(index)
        site.design()
        for band, parcel in decorate(site, allroads).items():
            if not parcel.placements and not parcel.ground:
                continue
            label = names[index] + "-Anschluss-" + str(band)
            parcel.save(dest, label)
            extensions.append(
                dict(name=label, x=float(parcel.c[0]), z=float(parcel.c[1]))
            )
        site.save(dest)
    (dest / "StreetExtensions.json").write_text(
        json.dumps({"sites": extensions}, indent=2), encoding="utf8"
    )
