# Blender (headless): blender -b -P c63_analyse.py -- <in.glb> <out.txt>
# Listet alle Mesh-Objekte des Spendermodells: Material(e), Dreiecke, Weltbox (Blender Z oben).
import bpy, sys
from mathutils import Vector
argv = sys.argv[sys.argv.index('--') + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=argv[0])
dg = bpy.context.evaluated_depsgraph_get()
rows = []
mn = Vector((1e9, 1e9, 1e9)); mx = -mn
for o in bpy.context.scene.objects:
    if o.type != 'MESH': continue
    me = o.data
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    mn = Vector((min(mn.x, lo.x), min(mn.y, lo.y), min(mn.z, lo.z))); mx = Vector((max(mx.x, hi.x), max(mx.y, hi.y), max(mx.z, hi.z)))
    mats = ','.join(sorted({s.material.name for s in o.material_slots if s.material}))
    rows.append((tris, o.name, mats, lo, hi, len(me.uv_layers)))
with open(argv[1], 'w', encoding='utf-8') as f:
    f.write('gesamt min %s max %s\n' % (tuple(round(v, 3) for v in mn), tuple(round(v, 3) for v in mx)))
    for tris, name, mats, lo, hi, uvs in sorted(rows, key=lambda r: -r[0]):
        c = (lo + hi) / 2; s = hi - lo
        f.write('%7d | %-40s | %-30s | c=(%.2f,%.2f,%.2f) s=(%.2f,%.2f,%.2f) uv=%d\n' % (tris, name[:40], mats[:30], c.x, c.y, c.z, s.x, s.y, s.z, uvs))
print('fertig', len(rows))
