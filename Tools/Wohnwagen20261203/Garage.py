"""Furnish the corrugated garage on the Fontanelles lot (two bays, reached on foot from the caravan).

Own arrangement, assembled only from CC0 Poly Haven models (see Quellen/Quellen.md):
a workshop wall on the east side, storage racks on the back wall and a small sitting corner
on the west side next to the pool door. The two bays (x 5.5 and 9.7) and the aisle between
them stay free. Coordinates are the lot frame used by Tools/Ortsgestaltung/Wohnhof.py.
"""
from pathlib import Path

from WohnhofAssets import load

HERE = Path(__file__).parent
FLOOR = .054          # top of the trowelled slab inside the shed
EAST = 12.64          # in front of the east curb (inner wall face 12.70)
BACK = 7.56           # in front of the back curb (inner wall face 7.62)
WEST = 2.72           # in front of the west curb (inner wall face 2.66)
WOOD = "FontanellesHouse/Materials/Wood"


def ph(pid):
    lighter = HERE / "Quellen/polyhaven-lod" / pid / (pid + "_1k.gltf")
    return load(lighter if lighter.exists() else HERE / "Quellen/polyhaven" / pid / (pid + "_1k.gltf"))


def put(m, pid, position, size=None, rotation=0, **kwargs):
    ph(pid).add(m, "Garage-" + pid, position, size, rotation, **kwargs)


def lying(m, pid, position, rotation=0):
    """A wheel-shaped model laid flat (its thin source axis z becomes height)."""
    asset = ph(pid)
    pts = [p for _, _, pos, _, _ in asset.parts for p in pos]
    lo = [min(c) for c in zip(*pts)]
    hi = [max(c) for c in zip(*pts)]
    mx, my = (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2
    x0, y0, z0 = position
    from math import cos, radians, sin
    c, s = cos(radians(rotation)), sin(radians(rotation))

    def deform(name, p):
        # (x, y, z) -> (-x, z, y): a proper rotation, so the source winding stays valid.
        u, v = -(p[0] - mx), p[1] - my
        return (x0 + u * c + v * s, y0 + (p[2] - lo[2]), z0 - u * s + v * c)

    asset.add(m, "Garage-" + pid, deform=deform)


def einrichten(m):
    # --- Workshop wall (east), facing west into the shed ---------------------------------
    bench_top = FLOOR + .90
    put(m, "wooden_table_02", (EAST - .36, FLOOR, 4.70), (1.60, .90, .72), -90)
    m.box(WOOD, EAST + .045, 1.58, 4.70, .022, 1.02, 1.62)            # plywood tool board
    put(m, "handsaw_wood", (EAST + .02, 1.66, 4.18))
    put(m, "pipe_wrench", (EAST + .03, 1.30, 5.12), rotation=90)
    put(m, "bench_vice_01", (EAST - .58, bench_top, 4.08), rotation=-90)
    put(m, "metal_toolbox", (EAST - .26, bench_top, 4.66), rotation=-82)
    put(m, "oil_tin", (EAST - .22, bench_top, 5.12), rotation=-70)
    put(m, "lubricant_spray", (EAST - .42, bench_top, 5.34))
    put(m, "metal_tool_chest", (EAST - .30, FLOOR, 4.72), rotation=-90)
    put(m, "metal_stool_02", (EAST - 1.12, FLOOR, 4.95), rotation=20)
    put(m, "tire_pump", (EAST - .08, FLOOR, 5.78), rotation=-90)
    m.solid(EAST - .36, FLOOR + .45, 4.70, .72, .90, 1.60)
    m.solid(EAST - 1.12, FLOOR + .235, 4.95, .40, .47, .40)

    # Spare tyres stacked flat, a rim leaning on the wall, fuse box above.
    for i in range(3):
        lying(m, "old_tyre", (EAST - .50, FLOOR + i * .165, 6.72), i * 37)
    put(m, "rusted_wheel_rim_01", (EAST - .06, FLOOR, 7.30), rotation=-90)
    put(m, "power_box_01", (EAST - .20, 1.46, 6.40), rotation=-90)
    m.solid(EAST - .50, FLOOR + .25, 6.72, .60, .50, .60)
    m.solid(EAST - .20, 1.71, 6.40, .40, .50, .46)

    # Rolling cart and ladder near the open front.
    put(m, "tool_cart", (EAST - .39, FLOOR, 2.30), rotation=-90)
    put(m, "plastic_crate_03", (EAST - .38, FLOOR + .90, 2.05), rotation=-90)
    put(m, "small_oil_can_01", (EAST - .38, FLOOR + .90, 2.62), rotation=-60)
    put(m, "cardboard_box_01", (EAST - .38, FLOOR + .19, 2.35), rotation=0)
    put(m, "ladder_sectioned_01", (EAST - .09, FLOOR, 1.06), rotation=-90)
    m.solid(EAST - .39, FLOOR + .48, 2.30, .76, .97, 1.28)
    m.solid(EAST - .09, FLOOR + 1.07, 1.06, .18, 2.14, .66)

    # --- Storage on the back wall, between the two existing racks -------------------------
    put(m, "steel_frame_shelves_02", (6.05, FLOOR, BACK - .26), rotation=180)
    put(m, "metal_jerrycan", (6.05, FLOOR + .13, BACK - .26), rotation=180)
    put(m, "cardboard_box_01", (6.05, FLOOR + 1.15, BACK - .26), rotation=90)
    put(m, "plastic_crate_03", (6.05, FLOOR + 1.65, BACK - .26), rotation=180)
    m.solid(6.05, FLOOR + 1.07, BACK - .26, .60, 2.14, .50)
    put(m, "metal_jerrycan_green", (7.18, FLOOR, BACK - .10), rotation=172)
    put(m, "wall_clock", (6.70, 2.02, BACK + .035), rotation=180)
    put(m, "worn_metal_rack", (8.82, FLOOR, BACK - .30), rotation=180)
    put(m, "watering_can_metal_01", (9.02, FLOOR + .43, BACK - .30), rotation=90)
    put(m, "plastic_crate_03", (8.70, FLOOR + .92, BACK - .30), rotation=180)
    put(m, "cardboard_box_01", (8.80, FLOOR + 1.41, BACK - .30), rotation=88)
    put(m, "boombox", (8.80, FLOOR + 1.90, BACK - .22), rotation=180)
    m.solid(8.82, FLOOR + .95, BACK - .30, .92, 1.90, .60)
    m.solid(7.18, FLOOR + .25, BACK - .10, .36, .50, .18)

    # --- Sitting corner on the west side, beside the pool door ----------------------------
    put(m, "painted_wooden_sofa", (WEST + .395, FLOOR, 6.305), rotation=90)
    put(m, "industrial_coffee_table", (WEST + 1.20, FLOOR, 6.30), (.55, .48, .55), 4)
    put(m, "dartboard", (2.68, 1.50, 1.05), rotation=90)
    m.solid(WEST + .395, FLOOR + .45, 6.305, .79, .90, 2.45)
    m.solid(WEST + 1.20, FLOOR + .24, 6.30, .55, .48, .55)

    # Outside, on the pool side of the shed: a wall-mounted garden hose.
    put(m, "garden_hose_wall_mounted_01", (2.315, .78, 6.62), rotation=-90)
