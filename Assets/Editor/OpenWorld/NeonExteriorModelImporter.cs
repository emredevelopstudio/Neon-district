using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

// Packed, decoded source in Unity coordinates. Import once in the Editor so
// the Windows player only needs native meshes, materials and LODGroups.
[ScriptedImporter(2, "ndmodel")]
public sealed class NeonExteriorModelImporter : ScriptedImporter
{
    public override void OnImportAsset(AssetImportContext ctx)
    {
        using var input = new BinaryReader(File.OpenRead(ctx.assetPath));
        int version = input.ReadInt32();
        if (version != 1 && version != 2) throw new InvalidDataException(ctx.assetPath);
        int levels = input.ReadInt32();
        if (levels != 1 && levels != 3) throw new InvalidDataException("Invalid LOD count");
        var root = new GameObject(Path.GetFileNameWithoutExtension(ctx.assetPath));
        var lods = new LOD[levels];
        for (int level = 0; level < levels; level++)
        {
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colours = new List<Color32>();
            var wind = new List<Vector4>();
            var materials = new List<Material>();
            var triangles = new List<List<int>>();
            int parts = input.ReadInt32();
            for (int part = 0; part < parts; part++)
            {
                string path = Encoding.UTF8.GetString(input.ReadBytes(input.ReadInt32()));
                ctx.DependsOnArtifact(path);
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material) throw new InvalidDataException("Missing model material " + path);
                int slot = materials.IndexOf(material);
                if (slot < 0)
                {
                    slot = materials.Count;
                    materials.Add(material);
                    triangles.Add(new List<int>());
                }
                int vertices = input.ReadInt32(), indices = input.ReadInt32(), start = positions.Count;
                for (int i = 0; i < vertices; i++)
                {
                    positions.Add(new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle()));
                    normals.Add(new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle()));
                    uvs.Add(new Vector2(input.ReadSingle(), input.ReadSingle()));
                    if (version >= 2)
                    {
                        colours.Add(new Color(input.ReadSingle(),input.ReadSingle(),input.ReadSingle(),input.ReadSingle()));
                        wind.Add(new Vector4(input.ReadSingle(),input.ReadSingle(),input.ReadSingle(),input.ReadSingle()));
                    }
                }
                for (int i = 0; i < indices; i++) triangles[slot].Add(start + input.ReadInt32());
            }
            var mesh = new Mesh { name = root.name + " LOD" + level,
                indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            if (version >= 2)
            {
                mesh.SetColors(colours);
                mesh.SetUVs(1, wind);
            }
            mesh.subMeshCount = materials.Count;
            for (int slot = 0; slot < materials.Count; slot++) mesh.SetTriangles(triangles[slot], slot, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            ctx.AddObjectToAsset("mesh-" + level, mesh);
            var child = new GameObject("LOD" + level);
            child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials.ToArray();
            // The supplier's small evergreen and berry foliage contributes little
            // shadow detail once the last (dithered) LOD is active.
            if (level == 2 && (root.name == "young-spruce" || root.name == "bilberry-bush"))
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            float transition = levels == 1 ? .013f : level == 0 ? .62f : level == 1 ? .25f : .013f;
            lods[level] = new LOD(transition, new Renderer[] { renderer }) { fadeTransitionWidth = .14f };
        }
        if (input.BaseStream.Position != input.BaseStream.Length) throw new InvalidDataException("Trailing geometry data");
        var group = root.AddComponent<LODGroup>();
        group.fadeMode = LODFadeMode.CrossFade;
        group.animateCrossFading = false;
        group.SetLODs(lods);
        group.RecalculateBounds();
        // Tall cutout trees are supplied with much larger last-LOD meshes
        // than the street props. Use their middle and distant geometry sooner,
        // particularly at the twofold native LOD bias of the Ultra preset.
        if (levels == 3 && lods[0].renderers[0].localBounds.size.y > 8f)
            group.size *= .58f;
        ctx.AddObjectToAsset("prefab", root);
        ctx.SetMainObject(root);
    }
}