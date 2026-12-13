"""Roadside furniture, parking bays and extension parcels. All route input is read-only."""

from copy import copy
from collections import defaultdict
import math
import numpy as np
from shapely.geometry import Point, Polygon
from shapely.ops import unary_union


def yaw(v):
    return math.degrees(math.atan2(v[0], v[1]))


def world(s, key, p, angle=0, scale=1, lift=0, radius=0.25):
    point = Point(p)
    if s.asphalt.distance(point) <= radius or s.buildings.distance(point) <= radius:
        return False
    s.placements.append([key, *map(float, p), lift, angle, scale])
    return True


def mounted(s, key, x, z, height, angle=0):
    # These are the outside of the selected facade and its door frames.
    p = s.point(x, z)
    s.placements.append([key, *map(float, p), height, s.yaw + angle, 1.0])


def place_cars(s, n, models):
    # The complete oriented bay must fit outside carriageway, sidewalk, buildings
    # and the footprints of the previously furnished yard. Access gaps stay open.
    blocked = []
    for k, x, z, h, angle, size in s.placements:
        if h > 0.3 or k in ("fern", "leaf-patch"):
            continue
        rad = {
            "shipping-container-20ft": 3.5,
            "wooden-pallet": 0.90,
            "modular_street_seating": 1.35,
            "large_iron_gate": 2.0,
            "sugar-maple": 1.10,
            "silver-birch": 0.80,
            "clipped-hedge-straight": 1.09,
            "concrete-wall": 2.6,
        }.get(k, 0.66)
        blocked.append(Point(x, z).buffer(rad * size))
    barriers = s.forbidden.union(unary_union(blocked))
    # The two inner bays sit on the same side of the street as their private forecourts.
    if s.i == 0:
        candidates = [
            (-17, 9, 90),
            (20, 10, -90),
            (-28, 29, -90),
            (32, 30, -90),
            (-41, 30, -90),
            (-50, 11, 90),
            (48, 10, 90),
            (-32, 35, 90),
        ]
    elif s.i == 1:
        candidates = [
            (-11, 6, 0),
            (16, 4, 0),
            (21, 31, -90),
            (-5, 32, -90),
            (-26, 31, -90),
            (34, 33, -90),
            (-38, 32, -90),
            (40, 8, 90),
        ]
    else:
        candidates = [
            (-16, -4, 0),
            (16, -4, 0),
            (20, 4, 90),
            (-18, -11, 0),
            (17, -10, 0),
            (-25, 4, 90),
            (-26, -14, 0),
            (27, -9, 0),
            (-32, -7, 0),
            (33, -19, 0),
            (-29, -20, 90),
            (5, -21, 90),
        ]
    count = 0
    for x, z, angle in candidates:
        for dx, dz in [(0, 0), (1.4, 0), (-1.4, 0), (0, 1.4), (0, -1.4)]:
            center = s.point(x + dx, z + dz)
            heading = math.radians(s.yaw + angle)
            t = np.array([math.sin(heading), math.cos(heading)])
            r = np.array([t[1], -t[0]])
            pad = Polygon(
                [
                    center + r * a + t * b
                    for a, b in [
                        (-1.24, -2.60),
                        (-1.24, 2.60),
                        (1.24, 2.60),
                        (1.24, -2.60),
                    ]
                ]
            )
            if pad.intersects(barriers):
                continue
            # Do not occupy the shared walk from either residential gate.
            if s.i == 1 and (abs(x + dx - 6) < 4.0 or abs(x + dx - 1) < 3):
                continue
            if s.i == 2 and not s.rect(-35, -31, 39, 12).covers(pad):
                continue
            s.surf(
                "rough_concrete" if s.i == 2 else "herringbone_pavement_02",
                pad,
                0.084,
                2,
                2.1,
            )
            world(s, models[count], center, s.yaw + angle, lift=0.086, radius=0.4)
            barriers = barriers.union(pad.buffer(0.55))
            count += 1
            break
        if count == n:
            return
    raise ValueError(f"Only {count} safe parking bays at site {s.i}")


def central(s):
    if s.i == 3:
        return
    if s.i == 0:
        mounted(s, "shop-blade", -6.1, 7.24, 3.05, -90)
        mounted(s, "shop-blade", 7.3, 7.24, 3.32, -90)
    if s.i == 1:
        for k, x, z, _, ang, scale in s.placements.copy():
            if k != "large_iron_gate":
                continue
            r = np.array([math.cos(math.radians(ang)), -math.sin(math.radians(ang))])
            t = np.array([-r[1], r[0]])
            world(
                s, "mail-intercom", np.array([x, z]) + r * (2 * scale) + t * 0.26, ang
            )
    if s.i == 2:
        for x in (-8.9, -1.7, 6.5):
            mounted(s, "door-stripes", x, 7.83, 1.10)
        for x in (-8.1, 6.3):
            mounted(s, "floodlight", x, 7.86, 4.4)
        for k, x, z in [
            ("entry", -18, 10),
            ("loading", 15, 8),
            ("barrel", -18.3, -4.8),
            ("barrel", -18.8, -5.8),
            ("barrel", 23, 1.3),
            ("cable-reel", 18.3, 4.2),
            ("cable-reel", -23, 3.4),
        ]:
            s.prop(k, x, z, 0, 1, 0.42, 0.058)
    if s.i in (1, 2):
        for n, (k, x, z, h, angle, sz) in enumerate(s.placements.copy()):
            if (
                k
                not in (
                    "clipped-hedge-straight",
                    "concrete-wall",
                    "modular_chainlink_fence",
                )
                or n % 4
            ):
                continue
            a = math.radians(angle)
            p = np.array([x, z]) + np.array([math.sin(a), math.cos(a)]) * (
                0.70 if s.i == 1 else 0.32
            )
            world(s, "fern", p, n * 73, 0.21 + (n % 5) * 0.045, lift=0.06, radius=0.30)
    place_cars(
        s, 2 if s.i == 0 else 3, ["park-fox", "park-vw_polo", "park-toyota_yaris"]
    )


def decorate(s, allroads):
    central(s)
    roads = [x for x in allroads if x[2] not in ("Motorway", "Track")]
    line, width, _ = min(roads, key=lambda x: x[0].distance(Point(s.c)))
    anchor = line.project(Point(s.c))
    extent = 520
    low = max(-extent, math.ceil(-anchor + 3))
    high = min(extent, math.floor(line.length - anchor - 3))
    extras = {}

    def point(d):
        return np.array(
            line.interpolate(max(0, min(line.length, anchor + d))).coords[0]
        )

    def frame(d):
        t = point(d + 0.75) - point(d - 0.75)
        t /= np.linalg.norm(t)
        return point(d), t, np.array([t[1], -t[0]])

    def group(d):
        if abs(d) < 115:
            return s
        b = int((abs(d) - 115) // 110) * (1 if d > 0 else -1) + (1 if d > 0 else -1)
        if b not in extras:
            a = copy(s)
            a.c = point(np.clip((115 + (abs(b) - 0.5) * 110) * np.sign(b), low, high))
            a.placements = []
            a.ground = defaultdict(list)
            a.taken = []
            a.cover = []
            extras[b] = a
        return extras[b]

    if s.i == 3:
        for d in range(-500, 501, 50):
            if not low <= d <= high:
                continue
            g = group(d)
            p, t, r = frame(d)
            for side in (-1, 1):
                verge = p + r * side * (width / 2 + 1.09)
                if world(g, "delineator", verge, yaw(-t * side), radius=0.17):
                    world(
                        g,
                        "fern",
                        verge + r * 0.75 * side + t * 0.33,
                        d * 17,
                        0.52,
                        lift=0.073,
                    )
                    if d % 100 == 0:
                        world(
                            g,
                            "leaf-patch",
                            verge + r * 0.55 * side + t * 1.15,
                            yaw(t),
                            1,
                            lift=0.085,
                            radius=0.55,
                        )
        # Follow the outside of actual bends with short four-metre barrier spans.
        bends = []
        for d in range(low + 18, high - 18, 4):
            _, before, _ = frame(d - 10)
            _, after, _ = frame(d + 10)
            turn = before[0] * after[1] - before[1] * after[0]
            if abs(turn) > 0.025:
                bends.append((abs(turn), d, np.sign(turn)))
        chosen = []
        for _, d, side in sorted(bends, reverse=True):
            if any(abs(d - v) < 60 for v in chosen):
                continue
            chosen.append(d)
            for offset in range(-12, 13, 4):
                f = frame(d + offset)
                p, t, r = f
                world(
                    group(d + offset),
                    "guardrail",
                    p + r * side * (width / 2 + 1.72),
                    yaw(-r * side),
                    radius=0.74,
                )
            for offset, kind in [(-20, "bend"), (0, "chevron")]:
                p, t, r = frame(d + offset)
                world(
                    group(d + offset),
                    kind,
                    p + r * side * (width / 2 + 2.2),
                    yaw(-t * side),
                )
            if len(chosen) == 3:
                break
        for d in [-95, 65, 275]:
            if low < d < high:
                p, t, r = frame(d)
                world(group(d), "speed", p + r * (width / 2 + 1.95), yaw(-t))
        for d in range(low, high - 5, 16):
            end = min(d + 16, high)
            for side in (-1, 1):
                outer = []
                inner = []
                for st in np.linspace(d, end, 5):
                    p, t, r = frame(st)
                    p += r * side * (width / 2 + 0.50)
                    inner.append(p)
                    outer.append(
                        p
                        + r
                        * side
                        * (
                            0.48
                            + 0.34 * math.sin(st * 0.37 + side)
                            + 0.48 * math.sin(st * 0.12) ** 2
                        )
                    )
                poly = (
                    Polygon(inner + outer[::-1])
                    .buffer(0)
                    .difference(s.asphalt)
                    .difference(s.buildings)
                )
                group(d).surf(
                    "rocky_gravel" if (d // 48) % 3 == 0 else "forest_ground_04",
                    poly,
                    0.064,
                    6,
                    1.7,
                )
    else:
        for d in [-181, -44, -9, 17, 77, 157, 277, 418]:
            if not low <= d <= high:
                continue
            p, t, r = frame(d)
            side = 1 if d % 2 else -1
            kind = (
                ("street-boulevard" if s.i == 0 else "street-homes")
                if d in (17, 157)
                else (
                    "crossing"
                    if d in (-9, 77)
                    else "parking-ban"
                    if d in (-44, 277)
                    else "priority"
                )
            )
            if s.i == 2:
                kind = "loading" if d % 2 else "entry"
            world(
                group(d),
                kind,
                p + r * side * (width / 2 + 1.61),
                yaw(-t * side) if not kind.startswith("street") else yaw(-r * side),
                lift=0.13,
            )
    for d in range(low + 5, high, 29):
        if abs(d) < 115:
            continue
        g = group(d)
        p, t, r = frame(d)
        for side in (-1, 1):
            b = p + r * side * (
                width / 2 + (11 if s.i != 3 else 14) + 2 * math.cos(d * 0.32)
            )
            world(
                g,
                ("norway-spruce" if d % 3 else "silver-birch")
                if s.i == 3
                else ("silver-birch" if side < 0 else "sugar-maple"),
                b,
                d * 11,
                0.64 + (d % 7) * 0.035,
                radius=3.4,
            )
            if s.i == 3:
                world(g, "bilberry-bush", b + r * 1.9, d * 7, 1.2)
            elif d % 2 == 0:
                q = p + r * side * (width / 2 + 3.5)
                for j in range(-2, 3):
                    world(
                        g,
                        "modular_chainlink_fence"
                        if s.i == 2
                        else "clipped-hedge-straight",
                        q + t * (2 * j),
                        yaw(r),
                        radius=1.05,
                    )
                # Sidewalk extent is clipped to the original footway and carriageway.
                yard = Polygon(
                    [
                        q + r * side * a + t * b
                        for a, b in [(-2.4, -5), (-2.4, 5), (0.1, 5), (0.1, -5)]
                    ]
                )
                paved = (
                    yard.intersection(s.sidewalk)
                    .difference(s.asphalt)
                    .difference(s.buildings)
                )
                g.surf("brick_pavement_03", paved, 0.139, 3, 2.2)
    if s.i == 3 and not chosen:
        # The measured Waldstraße is straight until its mapped continuation.
        # Place barriers on that connected road's two real bends.
        end = Point(line.coords[-1])
        previous = np.array(line.coords[-1]) - np.array(line.coords[-2])
        previous /= np.linalg.norm(previous)
        continuations=[]
        for branch,w,kind in roads:
            if branch is line or Point(branch.coords[0]).distance(end)>.1:continue
            direction=np.array(branch.interpolate(5).coords[0])-np.array(branch.coords[0])
            alignment=np.dot(direction,previous)/max(.01,np.linalg.norm(direction))
            continuations.append((alignment,branch,w))
        turns=[]
        if continuations:
            _,branch,bw=max(continuations,key=lambda c:c[0])
            for j in range(55,min(355,int(branch.length)-18),4):
                def branch_frame(st):
                    p=np.array(branch.interpolate(st).coords[0])
                    t=np.array(branch.interpolate(st+.8).coords[0])-np.array(branch.interpolate(st-.8).coords[0])
                    t/=np.linalg.norm(t)
                    return p,t,np.array([t[1],-t[0]])
                _,a,_=branch_frame(j-12);_,b,_=branch_frame(j+12)
                curvature=a[0]*b[1]-a[1]*b[0]
                if abs(curvature)>.04:turns.append((abs(curvature),j,np.sign(curvature)))
            sections=[]
            for _,station,side in sorted(turns,reverse=True):
                if any(abs(station-old)<62 for old in sections):continue
                g=copy(s);g.c=branch_frame(station)[0];g.placements=[];g.ground=defaultdict(list);g.cover=[];g.taken=[]
                sections.append(station);extras[10+len(sections)]=g
                for d in range(-12,13,4):
                    p,t,r=branch_frame(station+d)
                    world(g,"guardrail",p+r*side*(bw/2+2.2),yaw(-r*side),radius=.6)
                for d,label in [(-33,"bend"),(0,"chevron")]:
                    p,t,r=branch_frame(station+d)
                    world(g,label,p+r*side*(bw/2+2.6),yaw(-t*side))
                if len(sections)==2:break
            if not sections:raise ValueError("No connected forest bend found")
    return extras
