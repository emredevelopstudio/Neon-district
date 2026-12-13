#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Run AFTER CityTrafficAssetBuilder.Prepare, in a separate batch editor run:
// -batchmode -quit -muteaudio -executeMethod CityTrafficVehicleValidation.Run
// Inspection instantiates prefabs only in memory; no scene, player or asset edits.
public static class CityTrafficVehicleValidation
{
    [Serializable] private sealed class Report
    {
        public string unityVersion, createdUtc, summary, licensePath;
        public int checks;
        public string[] failures, warnings;
        public VehicleReport[] vehicles;
    }
    [Serializable] private sealed class VehicleReport
    {
        public string id, specPath, prefabPath;
        public Vector3 size, geometrySize;
        public float wheelbase, wheelRadius;
        public int triangles, paintVariants, lampBindings, headlightsOnSides, brakeOnSides;
        public bool indicatorLeft, indicatorRight;
    }
    private static readonly string[] Expected = { "traffic_hatchback", "traffic_sedan", "traffic_wagon", "traffic_suv" };
    private static readonly string[] WheelNames = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
    private static readonly List<string> Failures = new List<string>();
    private static readonly List<string> Warnings = new List<string>();
    private static int checks;

    // The original strict pack checks below are retained for historical assets;
    // the active fleet now contains separately sourced branded vehicles.
    public static void Run() => TrafficNewBrandsValidation.Run();

    public static void RunLegacyOriginalPack()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Vehicle asset validation requires batch mode.");
        AudioListener.volume = 0f;
        AudioListener.pause = true;
        checks = 0; Failures.Clear(); Warnings.Clear();
        var report = new Report { unityVersion = Application.unityVersion, createdUtc = DateTime.UtcNow.ToString("o"),
            licensePath = "Assets/StreamingAssets/NeonDistrictTrafficVehicles-LICENSE.txt", vehicles = new VehicleReport[Expected.Length] };
        try
        {
            Check(CityTrafficVehicleCatalog.Ids != null && CityTrafficVehicleCatalog.Ids.Length == 8, "catalog must contain eight IDs");
            for (int i = 0; i < Expected.Length; i++)
            {
                Check(CityTrafficVehicleCatalog.Ids != null && i < CityTrafficVehicleCatalog.Ids.Length && CityTrafficVehicleCatalog.Ids[i] == Expected[i], "catalog ID/order mismatch " + Expected[i]);
                try { report.vehicles[i] = Inspect(Expected[i], i); }
                catch (Exception e) { Failures.Add(Expected[i] + ": exception: " + e); report.vehicles[i] = new VehicleReport { id = Expected[i] }; }
            }
            ValidateAttribution(report.licensePath);
        }
        catch (Exception e) { Failures.Add("validation exception: " + e); }
        report.checks = checks; report.failures = Failures.ToArray(); report.warnings = Warnings.ToArray();
        report.summary = Failures.Count == 0 ? "PASS" : "FAIL";
        string directory = "Projektmaterial/LivingCity/TrafficAssets";
        Directory.CreateDirectory(directory);
        string output = Path.Combine(directory, "assets-validation.json");
        File.WriteAllText(output, JsonUtility.ToJson(report, true));
        string summary = "TRAFFIC VEHICLES ASSETS " + report.summary + ": " + checks + " checks; failures=" + Failures.Count + ", warnings=" + Warnings.Count + "; " + output;
        foreach (string warning in Warnings) Debug.LogWarning("TRAFFIC VEHICLE OPTIONAL: " + warning);
        if (Failures.Count == 0) Debug.Log(summary);
        else
        {
            foreach (string failure in Failures) Debug.LogError("TRAFFIC VEHICLES ASSETS FAIL: " + failure);
            Debug.LogError(summary);
            throw new InvalidOperationException(summary);
        }
    }

    private static void Check(bool ok, string message)
    {
        checks++;
        if (!ok) Failures.Add(message);
    }

    private static VehicleReport Inspect(string id, int variant)
    {
        string specPath = "Assets/Resources/TrafficVehicles/" + id + ".asset";
        var result = new VehicleReport { id = id, specPath = specPath };
        var spec = AssetDatabase.LoadAssetAtPath<CityTrafficVehicleSpec>(specPath);
        Check(spec != null, id + ": missing resource spec; run CityTrafficAssetBuilder.Prepare first");
        if (spec == null) return result;
        Check(CityTrafficVehicleCatalog.Get(id) == spec && spec.Id == id, id + ": catalog does not load the expected resource spec");
        result.size = spec.Size; result.wheelRadius = spec.WheelRadius; result.wheelbase = spec.Wheelbase;
        Check(spec.Size.z >= 2f && spec.Size.z <= 5.6f && spec.Size.x >= 1.5f && spec.Size.x <= 2.6f && spec.Size.y >= 1f && spec.Size.y <= 2.2f, id + ": implausible metric size " + spec.Size);
        Check(spec.WheelRadius >= .2f && spec.WheelRadius <= .5f && spec.Wheelbase >= 1.8f && spec.Wheelbase <= 3.5f && spec.Mass > 0f, id + ": implausible wheel dimensions or mass");
        var config = CityVehicleConfiguration.For(variant);
        Check(config != null && config.ResourceId == id && Mathf.Abs(config.Length-spec.Size.z)<.001f && Mathf.Abs(config.Width-spec.Size.x)<.001f && Mathf.Abs(config.Height-spec.Size.y)<.001f && Mathf.Abs(config.WheelRadius-spec.WheelRadius)<.001f && Mathf.Abs(config.Wheelbase-spec.Wheelbase)<.001f, id + ": actuator config differs from spec");
        Check(spec.Prefab != null, id + ": prefab missing");
        if (spec.Prefab == null) return result;
        string prefabPath = AssetDatabase.GetAssetPath(spec.Prefab); result.prefabPath = prefabPath;
        Check(prefabPath.StartsWith("Assets/Art/TrafficVehicles/", StringComparison.Ordinal), id + ": prefab outside dedicated traffic assets: " + prefabPath);
        foreach (string dep in AssetDatabase.GetDependencies(specPath, true))
        {
            string name = dep.ToLowerInvariant();
            Check(!name.Contains("garagevehicles") && !name.Contains("bmw") && !name.Contains("c63"), id + ": player/garage dependency: " + dep);
        }
        GameObject instance = null;
        try
        {
            instance = UnityEngine.Object.Instantiate(spec.Prefab);
            instance.hideFlags = HideFlags.HideAndDontSave;
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            instance.transform.localScale = Vector3.one;
            ValidateComponents(instance, id);
            ValidateWheels(instance.transform, spec, id);
            ValidateGeometry(instance.transform, spec, result, id);
            ValidatePaint(instance.transform, spec, result, variant, id);
            ValidateLamps(instance.transform, spec, result, id);
            var uniqueMaterials = new HashSet<Material>();
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
                foreach (Material material in renderer.sharedMaterials) uniqueMaterials.Add(material);
            if (spec.PaintVariants != null) foreach (Material material in spec.PaintVariants) uniqueMaterials.Add(material);
            if (spec.Lamps != null) foreach (var lamp in spec.Lamps) if (lamp != null) { uniqueMaterials.Add(lamp.OnMaterial); uniqueMaterials.Add(lamp.OffMaterial); }
            var uniqueTextures = new HashSet<Texture>();
            foreach (Material material in uniqueMaterials) ValidateMaterial(material, uniqueTextures, id);
            foreach (Texture texture in uniqueTextures) ValidateTexture(texture, id);
        }
        finally { if (instance != null) UnityEngine.Object.DestroyImmediate(instance); }
        return result;
    }

    private static void ValidateComponents(GameObject prefab, string id)
    {
        foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
        {
            Check(component != null, id + ": missing component script");
            if (component == null) continue;
            Type type = component.GetType(); string name = type.Name.ToLowerInvariant(); string full = (type.FullName ?? "").ToLowerInvariant();
            bool forbidden = name == "prototypecarcontroller" || name == "playerinput" || component is AudioSource || component is AudioListener ||
                full.StartsWith("fmodunity.", StringComparison.Ordinal) || name.Contains("playerinput") || name.Contains("playermovement");
            Check(!forbidden, id + ": player/audio component in visual prefab: " + type.FullName);
        }
    }

    private static void ValidateWheels(Transform root, CityTrafficVehicleSpec spec, string id)
    {
        Check(spec.WheelPaths != null && spec.WheelPaths.Length == 4 && spec.WheelPositions != null && spec.WheelPositions.Length == 4, id + ": expected four wheel paths/positions");
        if (spec.WheelPaths == null || spec.WheelPaths.Length != 4 || spec.WheelPositions == null || spec.WheelPositions.Length != 4) return;
        var pivots = new Vector3[4]; var unique = new HashSet<Transform>();
        for (int i = 0; i < 4; i++)
        {
            Check(spec.WheelPaths[i] == WheelNames[i], id + ": unexpected wheel path for " + WheelNames[i]);
            Transform wheel = root.Find(spec.WheelPaths[i]);
            Check(wheel != null && unique.Add(wheel), id + ": missing or duplicate wheel pivot " + spec.WheelPaths[i]);
            if (wheel == null) continue;
            pivots[i] = root.InverseTransformPoint(wheel.position);
            Check(Vector3.Distance(pivots[i], spec.WheelPositions[i]) < .015f, id + ": wheel spec/prefab pose differs: " + WheelNames[i]);
            Check(wheel.GetComponentInChildren<Renderer>(true) != null, id + ": wheel has no visible geometry " + WheelNames[i]);
        }
        Check(pivots[0].x < pivots[1].x && pivots[2].x < pivots[3].x, id + ": left/right wheel ordering incorrect");
        Check(Mathf.Min(pivots[0].z,pivots[1].z) > Mathf.Max(pivots[2].z,pivots[3].z), id + ": front axle is not forward (+Z)");
        float wheelbase = ((pivots[0].z+pivots[1].z)-(pivots[2].z+pivots[3].z))*.5f;
        Check(Mathf.Abs(wheelbase-spec.Wheelbase) < .03f, id + ": spec wheelbase differs from pivot geometry");
    }

    private static void ValidateGeometry(Transform root, CityTrafficVehicleSpec spec, VehicleReport result, string id)
    {
        bool hasBounds = false; Bounds total = new Bounds(); long triangles = 0;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
            Check(mesh != null, id + ": renderer without mesh " + renderer.name);
            if (mesh == null) continue;
            Bounds bounds = TransformBounds(root.worldToLocalMatrix * renderer.localToWorldMatrix, mesh.bounds);
            if (!hasBounds) { total = bounds; hasBounds = true; } else total.Encapsulate(bounds);
            for (int i = 0; i < mesh.subMeshCount; i++) if (mesh.GetTopology(i) == MeshTopology.Triangles) triangles += (long)mesh.GetIndexCount(i) / 3;
        }
        result.triangles = triangles > int.MaxValue ? int.MaxValue : (int)triangles;
        result.geometrySize = total.size;
        Check(hasBounds && triangles > 0 && triangles < 15000, id + ": invalid triangle budget " + triangles);
        Check(hasBounds && Mathf.Abs(total.size.x-spec.Size.x)<.06f && Mathf.Abs(total.size.y-spec.Size.y)<.06f && Mathf.Abs(total.size.z-spec.Size.z)<.06f, id + ": rendered geometry bounds differ from spec: " + total.size + " vs " + spec.Size);
    }

    private static Bounds TransformBounds(Matrix4x4 matrix, Bounds source)
    {
        Bounds result = new Bounds(matrix.MultiplyPoint3x4(source.center), Vector3.zero);
        for (int x=-1;x<=1;x+=2) for (int y=-1;y<=1;y+=2) for (int z=-1;z<=1;z+=2)
            result.Encapsulate(matrix.MultiplyPoint3x4(source.center + Vector3.Scale(source.extents, new Vector3(x,y,z))));
        return result;
    }

    private static void ValidatePaint(Transform root, CityTrafficVehicleSpec spec, VehicleReport report, int variant, string id)
    {
        report.paintVariants = spec.PaintVariants == null ? 0 : spec.PaintVariants.Length;
        Check(report.paintVariants >= (variant == 3 ? 1 : 3), id + ": paint variants missing");
        Transform body = root.Find(spec.BodyRendererPath ?? "");
        Renderer renderer = body == null ? null : body.GetComponent<Renderer>();
        Check(renderer != null && spec.PaintMaterialSlot >= 0 && spec.PaintMaterialSlot < (renderer == null ? 0 : renderer.sharedMaterials.Length), id + ": body paint renderer/slot invalid");
        if (spec.PaintVariants == null) return;
        foreach (Material paint in spec.PaintVariants)
        {
            Check(paint != null && paint.HasProperty("_BaseMap") && paint.GetTexture("_BaseMap") != null, id + ": paint base map missing");
            if (paint == null) continue;
            Texture packed = paint.HasProperty("_MetallicGlossMap") ? paint.GetTexture("_MetallicGlossMap") : null;
            Check(packed != null && paint.IsKeywordEnabled("_METALLICSPECGLOSSMAP"), id + ": packed metallic/smoothness map missing or disabled");
            if (packed != null)
            {
                var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(packed)) as TextureImporter;
                Check(importer != null && !importer.sRGBTexture && importer.alphaSource != TextureImporterAlphaSource.None, id + ": packed map must be linear with smoothness alpha");
            }
        }
    }

    private static void ValidateLamps(Transform root, CityTrafficVehicleSpec spec, VehicleReport report, string id)
    {
        report.lampBindings = spec.Lamps == null ? 0 : spec.Lamps.Length;
        Check(spec.Lamps != null, id + ": lamp bindings missing");
        if (spec.Lamps == null) return;
        bool leftHead=false,rightHead=false,leftBrake=false,rightBrake=false;
        var paths = new HashSet<string>();
        foreach (CityTrafficLampBinding binding in spec.Lamps)
        {
            Check(binding != null, id + ": null lamp binding");
            if (binding == null) continue;
            Check(!string.IsNullOrEmpty(binding.RendererPath) && paths.Add(binding.RendererPath), id + ": duplicate/empty lamp renderer binding");
            Transform part = string.IsNullOrEmpty(binding.RendererPath) ? null : root.Find(binding.RendererPath);
            Renderer renderer = part == null ? null : part.GetComponent<Renderer>();
            Check(renderer != null && binding.OffMaterial != null && binding.OnMaterial != null, id + ": broken lamp binding " + binding.RendererPath);
            if (renderer == null) continue;
            Mesh mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            Check(mesh != null, id + ": no native lamp mesh for " + binding.RendererPath);
            if (mesh == null) continue;
            Bounds bounds = TransformBounds(root.worldToLocalMatrix * renderer.localToWorldMatrix, mesh.bounds);
            bool left = bounds.min.x < -.05f, right = bounds.max.x > .05f;
            if (binding.Kind == CityTrafficLampKind.Headlight) { leftHead |= left; rightHead |= right; Check(bounds.center.z > 0f, id + ": headlight mesh is not at the front"); }
            if (binding.Kind == CityTrafficLampKind.Brake) { leftBrake |= left; rightBrake |= right; Check(bounds.center.z < 0f, id + ": brake mesh is not at the rear"); }
            if (binding.Kind == CityTrafficLampKind.IndicatorLeft) report.indicatorLeft = true;
            if (binding.Kind == CityTrafficLampKind.IndicatorRight) report.indicatorRight = true;
        }
        report.headlightsOnSides = (leftHead ? 1 : 0) + (rightHead ? 1 : 0);
        report.brakeOnSides = (leftBrake ? 1 : 0) + (rightBrake ? 1 : 0);
        Check(leftHead && rightHead && leftBrake && rightBrake, id + ": native headlight/brake geometry missing on one or both sides");
        if (!report.indicatorLeft) Warnings.Add(id + ": no separately bound native left indicator");
        if (!report.indicatorRight) Warnings.Add(id + ": no separately bound native right indicator");
    }

    private static void ValidateMaterial(Material material, HashSet<Texture> textures, string id)
    {
        Check(material != null, id + ": null material");
        if (material == null) return;
        bool hasGraphics = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
        Check(material.shader != null && material.shader.name == "Universal Render Pipeline/Lit" && (!hasGraphics || material.shader.isSupported), id + ": missing/unsupported/non-URP shader for " + material.name);
        foreach (string property in material.GetTexturePropertyNames())
        {
            Texture texture = material.GetTexture(property);
            if (texture != null) textures.Add(texture);
        }
    }

    private static void ValidateTexture(Texture texture, string id)
    {
        string path = AssetDatabase.GetAssetPath(texture);
        Check(texture.width <= 2048 && texture.height <= 2048 && texture.width > 0 && texture.height > 0, id + ": invalid texture size " + path);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        Check(importer != null && importer.mipmapEnabled, id + ": texture mipmaps/importer missing " + path);
    }

    private static void ValidateAttribution(string path)
    {
        Check(File.Exists(path), "shipping traffic attribution notice missing: " + path);
        if (!File.Exists(path)) return;
        string text = File.ReadAllText(path);
        Check(text.IndexOf("Comrade1280", StringComparison.OrdinalIgnoreCase) >= 0, "traffic attribution omits original author");
        Check(text.IndexOf("Generic passenger car pack", StringComparison.OrdinalIgnoreCase) >= 0, "traffic attribution omits original title");
        Check(text.IndexOf("creativecommons.org/licenses/by/4.0", StringComparison.OrdinalIgnoreCase) >= 0, "traffic attribution omits CC BY 4.0 license link");
        Check(text.IndexOf("Neon District changes", StringComparison.OrdinalIgnoreCase) >= 0, "traffic attribution omits adaptation notice");
    }
}
#endif
