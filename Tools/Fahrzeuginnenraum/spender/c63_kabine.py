# Blender (headless): blender -b --factory-startup -P c63_kabine.py -- <in.glb> <out.glb> <vorschau-ordner> [ziel-dreiecke]
# Bereitet den C63-Spender (Nieve5677 "Mercedes C63 S AMG Coupe 2019", CC BY; Front -Y, Fahrer +X) auf:
#  1. nur Kabine + Karosserie-Huelle (Huelle nur als Verdecker fuer die AO, zur Laufzeit ausgeblendet)
#  2. Dreiecke reduziert (grosse glatte Teile), Huelle stark reduziert
#  3. Lenkrad als eigenes Objekt "Lenkrad" (Zylinder um die Lenkachse), Ursprung = Lenkradmitte,
#     Empty "Lenkrad_Achsenpunkt" 10 cm entlang der Achse zum Fahrer
#  4. Bildschirmflaechen "Bildschirm_Kombi" / "Bildschirm_Mitte" mit UV 0..1 (u nach rechts, v nach oben fuer den Fahrer)
import bpy, sys, os, colorsys, bmesh
from mathutils import Vector, Matrix
argv = sys.argv[sys.argv.index('--') + 1:]
src, dst, prev = argv[0], argv[1], argv[2]
budget = int(argv[3]) if len(argv) > 3 else 220000
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)

def box(o):
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi
def mats_of(o): return {sl.material.name for sl in o.material_slots if sl.material}
def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)

cabin_mats = {'interior', 'interior_w', 'interior_tex', 'material', 'black_m', 'chrome', 'silver', 'silver_d', 'carbon', 'd_red', 'black'}
keep, drop = [], []
for o in list(bpy.context.scene.objects):
    if o.type != 'MESH': continue
    lo, hi = box(o); c, s = (lo + hi) / 2, hi - lo
    inside = abs(c.x) < .8 and -1.15 < c.y < 1.35 and .2 < c.z < 1.3 and s.x < 1.6 and s.y < 2.8 and s.z < 1.2
    if (mats_of(o) & cabin_mats and inside) or 'body' in mats_of(o): keep.append(o)
    else: drop.append(o)
for o in drop: bpy.data.objects.remove(o, do_unlink=True)

# Bake every transform into the mesh data (world space), so the later steps work in one frame.
for o in keep:
    o.data = o.data.copy() if o.data.users > 1 else o.data
    o.data.transform(o.matrix_world); o.parent = None; o.matrix_world = Matrix.Identity(4)

cab = [o for o in keep if 'body' not in mats_of(o)]
total = sum(tris(o) for o in cab)
big = [o for o in cab if tris(o) > 3000]
small = sum(tris(o) for o in cab if tris(o) <= 3000)
r_big = min(1.0, max(.08, (budget - small) / max(1, sum(tris(o) for o in big))))
def decimate(o, r):
    m = o.modifiers.new('reduzieren', 'DECIMATE'); m.ratio = r; m.use_collapse_triangulate = True
    with bpy.context.temp_override(object=o, active_object=o): bpy.ops.object.modifier_apply(modifier=m.name)
for o in big: decimate(o, r_big)
print('nach Reduktion', sum(tris(o) for o in cab), 'Verhaeltnis', round(r_big, 3))
for o in keep:
    if o not in cab: decimate(o, .08)

# ---- steering wheel: rim = the "interior" object around the wheel centre ----
guess = Vector((.356, -.337, .855))
rim = min((o for o in cab if 'interior' in mats_of(o)), key=lambda o: ((box(o)[0] + box(o)[1]) / 2 - guess).length)
vs = [v.co.copy() for v in rim.data.vertices]
centre = sum(vs, Vector()) / len(vs)
# smallest-variance direction of the rim = column axis (power iteration on the inverse is overkill: use covariance + eigen via numpy)
import numpy as np
a = np.array([[v.x - centre.x, v.y - centre.y, v.z - centre.z] for v in vs])
w, e = np.linalg.eigh(a.T @ a)
axis = Vector(e[:, 0].tolist()).normalized()
if axis.y < 0: axis = -axis          # point to the driver (+y = rearwards)
print('Lenkrad Mitte', tuple(round(x, 3) for x in centre), 'Achse', tuple(round(x, 3) for x in axis), 'Kranz', rim.name)
R, A0, A1 = .23, -.065, .11          # cylinder: radius, axial range (dash side, driver side)
parts = []
for o in cab:
    me = o.data; bm = bmesh.new(); bm.from_mesh(me)
    inside = [f for f in bm.faces if all((lambda d: A0 < d.dot(axis) < A1 and (d - d.dot(axis) * axis).length < R)(v.co - centre) for v in f.verts)]
    # Objects that only graze the cylinder (dash, door) stay where they are.
    if not inside or len(inside) < .2 * len(bm.faces) and len(bm.faces) > 400: bm.free(); continue
    print('  Lenkradteil', o.name, len(inside), 'von', len(bm.faces), 'Flaechen')
    # move these faces into a new object
    bm2 = bmesh.new(); vmap = {}
    for f in inside:
        nv = []
        for v in f.verts:
            if v not in vmap: vmap[v] = bm2.verts.new(v.co)
            nv.append(vmap[v])
        nf = bm2.faces.new(nv); nf.material_index = f.material_index; nf.smooth = f.smooth
    uv_src = bm.loops.layers.uv.active
    if uv_src:
        uv_dst = bm2.loops.layers.uv.new()
        bm2.faces.ensure_lookup_table()
        for f, nf in zip(inside, bm2.faces):
            for l, nl in zip(f.loops, nf.loops): nl[uv_dst].uv = l[uv_src].uv
    bmesh.ops.delete(bm, geom=inside, context='FACES')
    bm.to_mesh(me); bm.free()
    me2 = bpy.data.meshes.new(o.name + '_lenkrad'); bm2.to_mesh(me2); bm2.free()
    for m in o.data.materials: me2.materials.append(m)
    p = bpy.data.objects.new(o.name + '_lenkrad', me2); bpy.context.scene.collection.objects.link(p); parts.append(p)
for o in bpy.context.scene.objects: o.select_set(False)
for o in parts: o.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
wheel = bpy.context.view_layer.objects.active; wheel.name = 'Lenkrad'; wheel.data.name = 'Lenkrad'
wheel.data.transform(Matrix.Translation(-centre)); wheel.location = centre
pt = bpy.data.objects.new('Lenkrad_Achsenpunkt', None); bpy.context.scene.collection.objects.link(pt)
pt.parent = wheel; pt.location = axis * .1
print('Lenkrad', tris(wheel), 'Dreiecke')

# ---- screen quads ----
def quad(name, corners):
    # corners: bottom-left, bottom-right, top-right, top-left as seen by the driver
    me = bpy.data.meshes.new(name); me.from_pydata([c for c in corners], [], [(0, 1, 2, 3)])
    uv = me.uv_layers.new(name='UVMap')
    for li, (u, v) in zip(range(4), [(0, 0), (1, 0), (1, 1), (0, 1)]): uv.data[li].uv = (u, v)
    mat = bpy.data.materials.new(name); me.materials.append(mat)
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); return o
def plane_rect(objs, nref, zmin, zmax, xmin, xmax):
    vs = []
    for o in objs:
        for p in o.data.polygons:
            n = p.normal
            if n.dot(nref) < .95: continue
            pv = [o.data.vertices[i].co for i in p.vertices]
            cz = sum(v.z for v in pv) / len(pv); cx = sum(v.x for v in pv) / len(pv)
            if zmin < cz < zmax and xmin < cx < xmax: vs += pv
    return vs
cab = [o for o in bpy.context.scene.objects if o.type == 'MESH' and 'body' not in mats_of(o)]
tex = [o for o in cab if 'interior_tex' in mats_of(o)]
def rect_quad(name, vs, n, lift=.004):
    n = n.normalized(); right = Vector((-1, 0, 0))            # driver's right (faces -y)
    up = n.cross(right).normalized()
    if up.z < 0: up = -up
    o0 = sum(vs, Vector()) / len(vs)
    us = [(v - o0).dot(right) for v in vs]; ws = [(v - o0).dot(up) for v in vs]
    off = n * lift
    bl = o0 + right * min(us) + up * min(ws) + off; br = o0 + right * max(us) + up * min(ws) + off
    tr = o0 + right * max(us) + up * max(ws) + off; tl = o0 + right * min(us) + up * max(ws) + off
    print(name, 'Breite %.3f Hoehe %.3f' % (max(us) - min(us), max(ws) - min(ws)))
    return quad(name, [bl, br, tr, tl])
nk = Vector((0, 1, .3)).normalized()
kombi = plane_rect(tex, nk, .8, 1.0, .15, .55)
if kombi: rect_quad('Bildschirm_Kombi', kombi, nk)
nm = Vector((0, 1, .1)).normalized()
mitte = plane_rect(tex, nm, .88, 1.1, -.2, .2)
if mitte: rect_quad('Bildschirm_Mitte', mitte, nm)

bpy.ops.export_scene.gltf(filepath=dst, export_format='GLB', export_apply=True, export_materials='EXPORT', export_extras=False)
after = sum(tris(o) for o in bpy.context.scene.objects if o.type == 'MESH' and 'body' not in mats_of(o))
print('Kabine', total, '->', after)

# ---- preview: flat colour per material ----
mats = sorted({sl.material.name for o in bpy.context.scene.objects if o.type == 'MESH' for sl in o.material_slots if sl.material})
legend = []
for i, n in enumerate(mats):
    col = colorsys.hsv_to_rgb(i / max(1, len(mats)), .75, .95)
    bpy.data.materials[n].diffuse_color = (*col, 1); legend.append('%s = rgb(%d,%d,%d)' % (n, *(int(255 * v) for v in col)))
wheel.rotation_mode = 'AXIS_ANGLE'; wheel.rotation_axis_angle = (0.0, *axis)   # unchanged pose for the preview
scene = bpy.context.scene
scene.render.engine = 'BLENDER_WORKBENCH'
scene.display.shading.color_type = 'MATERIAL'; scene.display.shading.light = 'STUDIO'; scene.display.shading.show_cavity = True
scene.render.resolution_x, scene.render.resolution_y = 1280, 720
cam = bpy.data.cameras.new('c'); cam.lens = 18
co = bpy.data.objects.new('c', cam); scene.collection.objects.link(co); scene.camera = co
os.makedirs(prev, exist_ok=True)
views = {'fahrer': ((.37, .12, 1.12), (.30, -.9, .8)), 'mitte': ((0, .35, 1.15), (0, -.8, .7))}
for name, (eye, aim) in views.items():
    co.location = eye; d = Vector(aim) - Vector(eye); co.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(prev, name + '.png'); bpy.ops.render.render(write_still=True)
# wheel turned 90 degrees: checks that only the wheel moves
wheel.rotation_axis_angle = (1.5708, *axis)
co.location = (.37, .12, 1.12); co.rotation_euler = (Vector((.30, -.9, .8)) - Vector((.37, .12, 1.12))).to_track_quat('-Z', 'Y').to_euler()
scene.render.filepath = os.path.join(prev, 'lenkrad90.png'); bpy.ops.render.render(write_still=True)
open(os.path.join(prev, 'legende.txt'), 'w').write('\n'.join(legend) + '\nKabine %d -> %d\n' % (total, after))
print('fertig')
