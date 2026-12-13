"""Grafik-Paket 2 Teil B: decimate the jacaranda trunk and branches into game levels (Blender 5.2, batch).

blender.exe -b --factory-startup --python blender_decimate.py -- <work folder>
Reads trunk.obj / branches_src_<level>.obj of jacaranda_lods.py prepare (glTF axes, y up), writes <part>_L0..L2.obj
with smooth normals (split above 50 degrees) in the same axes.
"""
import math
import sys
from pathlib import Path

import bpy

work = Path(sys.argv[sys.argv.index("--") + 1])
Targets = {"trunk": [("L0", 4200), ("L1", 1300), ("L2", 320)], "branches": [("L0", 5000), ("L1", 1300)]}

for part, levels in Targets.items():
    for level, target in levels:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        source_file = work / (f"{part}_src_{level}.obj" if part == "branches" else f"{part}.obj")
        bpy.ops.wm.obj_import(filepath=str(source_file), forward_axis="NEGATIVE_Z", up_axis="Y")
        obj = bpy.context.selected_objects[0]
        bpy.context.view_layer.objects.active = obj
        source = len(obj.data.polygons)
        mod = obj.modifiers.new("decimate", "DECIMATE")
        mod.decimate_type = "COLLAPSE"
        mod.ratio = min(1.0, target / max(1, source))
        mod.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=mod.name)
        # Pieces that collapsed into slivers are removed (loose vertices and zero-area faces).
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.dissolve_degenerate(threshold=0.0005)
        bpy.ops.mesh.delete_loose()
        bpy.ops.mesh.quads_convert_to_tris()
        bpy.ops.object.mode_set(mode="OBJECT")
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(50))
        result = len(obj.data.polygons)
        bpy.ops.wm.obj_export(filepath=str(work / f"{part}_{level}.obj"), export_selected_objects=True, export_uv=True,
                              export_normals=True, export_materials=False, export_triangulated_mesh=True,
                              forward_axis="NEGATIVE_Z", up_axis="Y", apply_modifiers=True)
        print(f"JACARANDA DECIMATE {part} {level}: {source} -> {result} triangles", flush=True)
