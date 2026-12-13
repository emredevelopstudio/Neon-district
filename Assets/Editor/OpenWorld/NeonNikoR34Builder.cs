using System;
using System.Collections.Generic;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Build Niko's car from the project's licensed R34 Z-Tune. Preserve the source
// meshes/materials by reference, splitting only its two shared wheel meshes.
public static class NeonNikoR34Builder
{
    const string Art = "Assets/Art/NikosR34";
    const string Prefab = Art + "/NikosR34.prefab";
    const string Spec = "Assets/Resources/TrafficVehicles/" + CityTrafficVehicleCatalog.NikoSkyline + ".asset";
    const float ChassisHeight = .67f;

    public static void Run()
    {
        var asset = Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath("nissan_skyline_rb26"));
        if (asset == null) throw new InvalidOperationException("R34 Z-Tune missing");
        if (!AssetDatabase.IsValidFolder(Art)) AssetDatabase.CreateFolder("Assets/Art", "NikosR34");
        var root = new GameObject("Nikos Skyline GT-R R34");
        try
        {
            var model = Object.Instantiate(asset, root.transform, false);
            model.name = "Skyline Z-Tune";
            var parts = model.GetComponentsInChildren<MeshRenderer>().ToDictionary(r => r.name);
            var bounds = BoundsOf(parts.Values);
            if (bounds.size.x > bounds.size.z) model.transform.rotation = Quaternion.Euler(0, 90, 0);
            if (parts["Object_17"].bounds.center.z < parts["Object_7"].bounds.center.z)
                model.transform.Rotate(0, 180, 0, Space.World);
            model.transform.localScale *= 4.60f / BoundsOf(parts.Values).size.z;
            bounds = BoundsOf(parts.Values);
            model.transform.position += new Vector3(-bounds.center.x, -ChassisHeight - bounds.min.y, -bounds.center.z);
            var blue = new Material(parts["Object_5"].sharedMaterial) { name = "MidnightBlue" };
            var coat = AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.cloud.gltfast/Runtime/Shader/URP/glTF-pbrMetallicRoughness-Clearcoat.shadergraph");
            if (!coat) throw new InvalidOperationException("R34 clearcoat shader missing");
            blue.shader = coat;
            blue.EnableKeyword("_CLEARCOAT");
            blue.SetFloat("clearcoatFactor", .95f);
            blue.SetFloat("clearcoatRoughnessFactor", .10f);
            var colour = new Color(.017f, .075f, .29f);
            foreach (string property in new[] { "baseColorFactor", "_BaseColor", "_Color" })
                if (blue.HasProperty(property)) blue.SetColor(property, colour);
            blue = SavePart(blue);
            parts["Object_5"].sharedMaterial = blue;
            parts["Object_8"].sharedMaterial = blue;
            var glass = Resources.Load<Material>("NeonAutomotiveGlazing");
            if (glass == null) throw new InvalidOperationException("R34 automotive glazing missing");
            parts["Object_10"].sharedMaterial = glass;

            var spec = AssetDatabase.LoadAssetAtPath<CityTrafficVehicleSpec>(Spec);
            if (spec == null)
            {
                spec = ScriptableObject.CreateInstance<CityTrafficVehicleSpec>();
                AssetDatabase.CreateAsset(spec, Spec);
            }
            spec.Id = CityTrafficVehicleCatalog.NikoSkyline;
            spec.DisplayName = "Nikos Nissan Skyline GT-R R34";
            spec.Size = bounds.size;
            spec.PaintVariants = Array.Empty<Material>();
            spec.Mass = 1560;
            var pivots = spec.WheelPaths.Select(path => new GameObject(path).transform).ToArray();
            foreach (var pivot in pivots) pivot.SetParent(root.transform, false);
            // The original import has one combined tyre/rim mesh and one brake disc mesh.
            SplitWheels(parts["Object_26"], pivots, true);
            SplitWheels(parts["Object_25"], pivots, false);
            spec.WheelPositions = pivots.Select(p => p.localPosition).ToArray();
            spec.WheelRadius = ChassisHeight + pivots[0].localPosition.y;
            spec.Wheelbase = pivots[0].localPosition.z - pivots[2].localPosition.z;
            var seat = new GameObject("DriverSeat").transform;
            seat.SetParent(root.transform, false);
            seat.localPosition = new Vector3(parts["Object_23"].bounds.center.x, -.53f, .13f);

            CityTrafficLampBinding Lamp(string node, CityTrafficLampKind kind, Color emission)
            {
                var renderer = parts[node];
                var mat = new Material(renderer.sharedMaterial) { name = node + "On" };
                foreach (var property in new[] { "emissiveFactor", "_EmissionColor" })
                    if (mat.HasProperty(property)) mat.SetColor(property, emission);
                mat.EnableKeyword("_EMISSION");
                return new CityTrafficLampBinding {
                    RendererPath = AnimationUtility.CalculateTransformPath(renderer.transform, root.transform),
                    Kind = kind, OffMaterial = renderer.sharedMaterial, OnMaterial = SavePart(mat)
                };
            }
            var red = new Color(2.4f, .018f, .008f);
            spec.Lamps = new[] { Lamp("Object_17", CityTrafficLampKind.Headlight, Color.white * 2),
                Lamp("Object_20", CityTrafficLampKind.Tail, red * .35f),
                Lamp("Object_7", CityTrafficLampKind.Brake, red), Lamp("Object_14", CityTrafficLampKind.Brake, red) };
            spec.Prefab = PrefabUtility.SaveAsPrefabAsset(root, Prefab);
            if (spec.Prefab == null || spec.Wheelbase < 2.4f || spec.Wheelbase > 2.9f ||
                spec.WheelRadius < .23f || spec.WheelRadius > .39f)
                throw new InvalidOperationException($"R34 wheel geometry: wheelbase {spec.Wheelbase}, radius {spec.WheelRadius}");
            EditorUtility.SetDirty(spec);
            AssetDatabase.SaveAssets();
            Debug.Log($"STORY R34 BUILT · {spec.DisplayName} · {spec.Size} · four original wheels · {spec.Lamps.Length} lamp bindings");
        }
        finally { Object.DestroyImmediate(root); }
    }

    static Bounds BoundsOf(IEnumerable<MeshRenderer> renderers)
    {
        var bounds = renderers.First().bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        return bounds;
    }

    static void SplitWheels(MeshRenderer renderer, Transform[] pivots, bool placePivots)
    {
        var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        var groups = pivots.Select(_ => new List<int>()).ToArray();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var point = renderer.transform.TransformPoint((vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3);
            int corner = (point.z > 0 ? 0 : 2) + (point.x > 0 ? 1 : 0);
            groups[corner].Add(triangles[i]); groups[corner].Add(triangles[i + 1]); groups[corner].Add(triangles[i + 2]);
        }
        for (int i = 0; i < pivots.Length; i++)
        {
            var indices = groups[i];
            if (indices.Count == 0) throw new InvalidOperationException(renderer.name + " missing wheel " + i);
            var bounds = new Bounds(renderer.transform.TransformPoint(vertices[indices[0]]), Vector3.zero);
            foreach (int index in indices) bounds.Encapsulate(renderer.transform.TransformPoint(vertices[index]));
            if (placePivots) pivots[i].position = bounds.center;
            var piece = Object.Instantiate(mesh);
            piece.name = renderer.name + "_" + pivots[i].name;
            piece.SetTriangles(indices, 0);
            var local = new Bounds(vertices[indices[0]], Vector3.zero);
            foreach (int index in indices) local.Encapsulate(vertices[index]);
            piece.bounds = local;
            var wheel = Object.Instantiate(renderer.gameObject, renderer.transform.parent, false);
            wheel.transform.SetParent(pivots[i], true);
            wheel.GetComponent<MeshFilter>().sharedMesh = SavePart(piece);
        }
        Object.DestroyImmediate(renderer.gameObject);
    }

    static T SavePart<T>(T part) where T : Object
    {
        string path = Art + "/" + part.name + (part is Material ? ".mat" : ".asset");
        var existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing == null) { AssetDatabase.CreateAsset(part, path); return part; }
        EditorUtility.CopySerialized(part, existing);
        Object.DestroyImmediate(part);
        EditorUtility.SetDirty(existing);
        return existing;
    }
}
