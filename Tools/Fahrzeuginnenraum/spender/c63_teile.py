# Blender: blender -b --factory-startup -P c63_teile.py -- <kabine.glb> <out.txt>
# Findet im reduzierten C63-Spender Lenkrad-Teile (um die Lenkradmitte) und grosse ebene Flaechen
# der Bildschirme (Material interior_tex) mit ihren Ecken (Blender-Koordinaten).
import bpy, sys, bmesh
from mathutils import Vector
argv = sys.argv[sys.argv.index('--') + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=argv[0])
out = []
wheel_guess = Vector((.37, -.50, .82))
for o in bpy.context.scene.objects:
    if o.type != 'MESH': continue
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    c, s = (lo + hi) / 2, hi - lo
    mats = ','.join(sorted({sl.material.name for sl in o.material_slots if sl.material}))
    if (c - wheel_guess).length < .3 and s.length < .8:
        out.append('RAD %-36s %-14s c=(%.3f,%.3f,%.3f) s=(%.3f,%.3f,%.3f) tris=%d' % (o.name, mats, *c, *s, sum(len(p.vertices) - 2 for p in o.data.polygons)))
    if 'interior_tex' in mats:
        # planar clusters: faces grouped by rounded normal, report area-weighted extent of the biggest groups
        mw = o.matrix_world; groups = {}
        for p in o.data.polygons:
            n = (mw.to_3x3() @ p.normal).normalized()
            key = (round(n.x, 1), round(n.y, 1), round(n.z, 1))
            g = groups.setdefault(key, [0.0, [], n])
            g[0] += p.area; g[1].extend(mw @ o.data.vertices[v].co for v in p.vertices)
        for key, (area, vs, n) in sorted(groups.items(), key=lambda kv: -kv[1][0])[:4]:
            lo2 = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
            hi2 = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
            out.append('TEX %-36s n=%s area=%.4f lo=(%.3f,%.3f,%.3f) hi=(%.3f,%.3f,%.3f)' % (o.name, key, area, *lo2, *hi2))
open(argv[1], 'w').write('\n'.join(out))
print('fertig')
