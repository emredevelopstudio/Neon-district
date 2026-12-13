"""Blender (background) script: write a lighter copy of Poly Haven glTF props.

blender -b --factory-startup -P vereinfachen_blender.py -- <src.gltf> <dst.gltf> <max_triangles>
Collapse decimation keeps UVs and materials; the copy is used by Einrichtung.py / Garage.py
when it exists (Quellen/polyhaven-lod/<id>/<id>_1k.gltf).
"""
import sys

import bpy

src, dst, budget = sys.argv[sys.argv.index("--") + 1:][:3]
budget = int(budget)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]


def triangles(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


total = sum(triangles(o) for o in meshes)
ratio = min(1.0, budget / max(total, 1))
if ratio < .98:
    for o in meshes:
        if triangles(o) < 200:
            continue
        bpy.context.view_layer.objects.active = o
        for other in bpy.context.selected_objects:
            other.select_set(False)
        o.select_set(True)
        if o.data.shape_keys:
            o.shape_key_clear()
        mod = o.modifiers.new("lod", "DECIMATE")
        mod.ratio = ratio
        mod.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=mod.name)
after = sum(triangles(o) for o in meshes)
bpy.ops.export_scene.gltf(filepath=dst, export_format="GLTF_SEPARATE", export_yup=True,
                          export_apply=True, export_animations=False, export_skins=False,
                          export_morph=False)
print(f"LOD {src} -> {dst}: {total} -> {after} triangles (ratio {ratio:.3f})")
