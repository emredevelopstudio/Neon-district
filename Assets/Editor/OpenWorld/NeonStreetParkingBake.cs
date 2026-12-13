using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class NeonStreetParkingBake
{
    const string Folder = "Assets/ExternalPacks/Resources/ExteriorPack/Parking";

    [MenuItem("Neon District/Graphics/Bake static civilian cars")]
    public static void Bake()
    {
        Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();
        Bake("traffic_fox", 1);
        Bake("traffic_toyota_yaris", 2);
        Bake("traffic_vw_polo", 4);
        AssetDatabase.SaveAssets();
    }

    static void Bake(string id, int colour)
    {
        var spec = CityTrafficVehicleCatalog.Get(id);
        var distance = Resources.Load<NeonVehicleMeshLodBank>("TrafficVehicles/" + id + "_distance");
        if (!spec || !spec.Prefab || !distance) throw new InvalidDataException(id);
        var root = spec.Prefab.transform;
        var wheels = spec.WheelPaths.Select(p => root.Find(p)).ToArray();
        var lamps = new Dictionary<Transform, Material>();
        foreach (var lamp in spec.Lamps)
        {
            var part = root.Find(lamp.RendererPath);
            if (part && lamp.OffMaterial) lamps[part] = lamp.OffMaterial;
        }

        var slots = new List<NeonStreetParking.Slot>();
        var near = new List<List<CombineInstance>>();
        var far = new List<List<CombineInstance>>();
        float baseY = float.PositiveInfinity;
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            var mesh = filter.sharedMesh;
            if (!mesh || !renderer || !renderer.enabled || !filter.gameObject.activeSelf) continue;
            var pose = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            if (wheels.Any(w => w && (filter.transform == w || filter.transform.IsChildOf(w))))
                foreach (var vertex in mesh.vertices) baseY = Mathf.Min(baseY, pose.MultiplyPoint3x4(vertex).y);
            var reduced = distance.Find(mesh)?.lod;
            var mats = renderer.sharedMaterials;
            for (int j = 0; j < Mathf.Min(mesh.subMeshCount, mats.Length); j++)
            {
                bool lens = lamps.TryGetValue(filter.transform, out var off);
                var mat = lens ? off : mats[j];
                if (!mat) continue;
                int finish = lens ? 0 : CityVehiclePresentation.ParkedFinish(id, filter.name);
                int index = slots.FindIndex(slot => slot.source == mat && slot.finish == finish);
                if (index < 0)
                {
                    index = slots.Count;
                    slots.Add(new NeonStreetParking.Slot {source = mat, finish = finish});
                    near.Add(new List<CombineInstance>());
                    far.Add(new List<CombineInstance>());
                }
                var part = new CombineInstance {mesh = mesh, subMeshIndex = j, transform = pose};
                // Keep original panel seams, glass and wheel profiles for close inspection.
                // The traffic bank has aggressively simplified sheets intended for distant views.
                near[index].Add(part);
                if (!lens && reduced && reduced.subMeshCount == mesh.subMeshCount) part.mesh = reduced;
                far[index].Add(part);
            }
        }
        if (!float.IsFinite(baseY) || slots.Count == 0) throw new InvalidDataException("Missing wheel contact " + id);
        string path = Folder + "/park-" + id.Substring("traffic_".Length) + ".asset";
        var bank = AssetDatabase.LoadAssetAtPath<NeonStreetParking>(path);
        if (!bank)
        {
            bank = ScriptableObject.CreateInstance<NeonStreetParking>();
            AssetDatabase.CreateAsset(bank, path);
        }
        bank.nearMesh = Merge(path, bank.nearMesh, near, baseY, "Karosserie");
        bank.farMesh = Merge(path, bank.farMesh, far, baseY, "Fernmodell");
        bank.slots = slots.ToArray(); bank.colour = colour;
        bank.footprint = new Vector2(spec.Size.x, spec.Size.z);
        EditorUtility.SetDirty(bank);
        Debug.Log($"STREET PARKING BAKE {id} tyreBase={baseY:F3} bounds={bank.nearMesh.bounds.size} slots={slots.Count} vertices={bank.nearMesh.vertexCount}/{bank.farMesh.vertexCount}");
    }

    static Mesh Merge(string path, Mesh result, List<List<CombineInstance>> groups, float baseY, string label)
    {
        var pieces = new List<CombineInstance>();
        foreach (var parts in groups)
        {
            var single = new Mesh {indexFormat = IndexFormat.UInt32};
            single.CombineMeshes(parts.ToArray(), true, true);
            pieces.Add(new CombineInstance {mesh = single, transform = Matrix4x4.Translate(Vector3.down * baseY)});
        }
        if (!result)
        {
            result = new Mesh {name = label, indexFormat = IndexFormat.UInt32};
            AssetDatabase.AddObjectToAsset(result, path);
        }
        result.Clear();
        result.CombineMeshes(pieces.ToArray(), false, true);
        result.RecalculateBounds();
        foreach (var piece in pieces) UnityEngine.Object.DestroyImmediate(piece.mesh);
        if (result.vertexCount < 100 || result.bounds.size.z < 2.5f || result.bounds.size.z > 7f)
            throw new InvalidDataException(path + " invalid parked body " + result.bounds);
        EditorUtility.SetDirty(result);
        return result;
    }
}
