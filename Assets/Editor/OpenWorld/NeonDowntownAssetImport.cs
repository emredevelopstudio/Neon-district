#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Bakes approved CC0 source props once in the Editor; no runtime glTF parsing.</summary>
public static class NeonDowntownAssetImport
{
    public const string SourceFolder = "Assets/Art/CityExpansion20261111";
    public const string OutputFolder = "Assets/Resources/NeonDowntown/Props";
    const string ReportFolder = "Projektmaterial/CityExpansion-20261111";

    [Serializable] sealed class Sources { public Source[] assets; }
    [Serializable] sealed class Source
    {
        public string id, key, source, license, modelPath;
        public SourceFile[] files;
    }
    [Serializable] sealed class SourceFile { public string path, sha256; public long bytes; }
    [Serializable] public sealed class AssetReport
    {
        public string key, source, license, prefab;
        public Vector3 size;
        public float bottom, cullDistance;
        public int triangles, drawCalls, colliders, textureBindings, srgbColorBindings, linearDataBindings;
    }
    [Serializable] sealed class ImportReport
    {
        public string unity, generatedAtUtc;
        public bool passed;
        public string geometry = "Original Poly Haven meshes combined by material, source vertices/UVs retained; one complete aged hydrant and an assembled backless bench selected from modular source kits.";
        public List<AssetReport> assets = new List<AssetReport>();
    }
    [Serializable] sealed class MaterialState
    {
        public string path, beforeNormalization, normalized, afterSynchronousReimport;
    }
    [Serializable] sealed class MaterialNormalizationReport
    {
        public string unity, generatedAtUtc;
        public bool passed;
        public string method = "Owned materials only: stable asset names, original glTF texture bindings, URP ShaderGraphLitGUI.ValidateMaterial and BuiltInLitGUI.UpdateMaterial, then synchronous reimport/save fixed-point SHA256 check.";
        public List<MaterialState> materials = new List<MaterialState>();
    }

    [MenuItem("Neon District/Downtown/Prepare original urban props")]
    public static void Prepare()
    {
        Sources sources = ReadAndVerifySources();
        Directory.CreateDirectory(OutputFolder);
        Directory.CreateDirectory(ReportFolder);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (Source source in sources.assets)
        {
            PrepareTextures(source);
            AssetDatabase.ImportAsset(source.modelPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            Bake(source);
        }
        AssetDatabase.SaveAssets();
        NormalizePreparedMaterials();
        Validate();
    }

    public static void PrepareBatch()
    {
        try { Prepare(); Debug.Log("DOWNTOWN ORIGINAL URBAN PROP IMPORT PASS"); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    static void PrepareTextures(Source source)
    {
        // glTFast's URP shader decodes raw OpenGL normal RGB itself. Keep
        // Default/linear rather than Unity's NormalMap channel swizzle.
        foreach (string file in Directory.GetFiles(SourceFolder + "/" + source.id + "/textures"))
        {
            string path = file.Replace('\\', '/');
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;
            bool data = path.Contains("_nor_gl_") || path.Contains("_arm_");
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = !data;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 1024;
            importer.anisoLevel = 4;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
    }

    static void Bake(Source source)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(source.modelPath);
        Require(model != null, "glTFast could not import " + source.modelPath);
        var original = Object.Instantiate(model);
        var assembly = new GameObject(source.key + " approved source assembly");
        var output = new GameObject(source.key);
        try
        {
            MeshRenderer[] renderers = original.GetComponentsInChildren<MeshRenderer>(true);
            Require(renderers.Length > 0, "Empty source model " + source.id);
            if (source.key == "StreetSeating")
            {
                // The download contains a loose module catalogue. Assemble an
                // actual bench rather than placing spare connectors in the city.
                CopyModule(renderers, "seat_bench", assembly.transform, new Vector3(0, .45f, 0));
                CopyModule(renderers, "legs_double", assembly.transform, new Vector3(-.76f, 0, 0));
                CopyModule(renderers, "legs_double", assembly.transform, new Vector3(.76f, 0, 0));
                CopyModule(renderers, "crossbar", assembly.transform, new Vector3(0, .165f, 0));
            }
            else
            {
                foreach (MeshRenderer renderer in renderers)
                {
                    // Source presents clean and aged examples 60cm apart.
                    if (source.key == "Hydrant" && !renderer.name.EndsWith("_aged", StringComparison.Ordinal)) continue;
                    CopyRenderer(renderer, assembly.transform);
                }
            }
            MeshRenderer[] selected = assembly.GetComponentsInChildren<MeshRenderer>(true);
            Require(selected.Length > 0, "No selected source parts " + source.key);
            Bounds sourceBounds = BoundsOf(assembly.transform, selected);
            Require(sourceBounds.size.y > .01f && sourceBounds.size.magnitude < 6f, "Unexpected metre scale " + source.key + " " + sourceBounds);
            Vector3 offset = new Vector3(sourceBounds.center.x, sourceBounds.min.y, sourceBounds.center.z);
            foreach (Transform child in assembly.transform) child.localPosition -= offset;
            CombineOriginalMeshes(source.key, assembly.transform, output.transform);
            Bounds bounds = BoundsOf(output.transform, output.GetComponentsInChildren<MeshRenderer>());
            AddColliders(output, source.key, bounds);
            float far = CullDistance(source.key);
            float extent = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            float relativeHeight = Mathf.Clamp(extent / (far * 1.1547f), .004f, .08f);
            var group = output.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(new[] { new LOD(relativeHeight, output.GetComponentsInChildren<Renderer>()) });
            group.RecalculateBounds();
            Require(PrefabUtility.SaveAsPrefabAsset(output, OutputFolder + "/" + source.key + ".prefab") != null, "Prefab save failed " + source.key);
        }
        finally
        {
            Object.DestroyImmediate(output);
            Object.DestroyImmediate(assembly);
            Object.DestroyImmediate(original);
        }
    }

    static void CopyModule(MeshRenderer[] source, string name, Transform parent, Vector3 position)
    {
        MeshRenderer module = source.SingleOrDefault(x => x.name == name);
        Require(module != null, "Missing original seating module " + name);
        var copy = CopyRenderer(module, parent);
        copy.transform.localPosition = position;
    }

    static GameObject CopyRenderer(MeshRenderer source, Transform parent)
    {
        Mesh mesh = source.GetComponent<MeshFilter>()?.sharedMesh;
        Require(mesh != null && mesh.isReadable && mesh.vertexCount > 0, "Unreadable original geometry " + source.name);
        Require(mesh.subMeshCount == source.sharedMaterials.Length, "Source material mismatch " + source.name);
        var copy = new GameObject(source.name);
        copy.transform.SetParent(parent, false);
        copy.transform.localPosition = source.transform.position;
        copy.transform.localRotation = source.transform.rotation;
        copy.transform.localScale = source.transform.lossyScale;
        copy.AddComponent<MeshFilter>().sharedMesh = mesh;
        copy.AddComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
        return copy;
    }

    static void CombineOriginalMeshes(string key, Transform sourceRoot, Transform output)
    {
        var groups = new Dictionary<Material, List<CombineInstance>>();
        foreach (MeshRenderer renderer in sourceRoot.GetComponentsInChildren<MeshRenderer>())
        {
            Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            for (int slot = 0; slot < mesh.subMeshCount; slot++)
            {
                Material material = renderer.sharedMaterials[slot];
                Require(material != null && material.shader != null && material.shader.name != "Hidden/InternalErrorShader", "Broken source PBR material " + key);
                if (!groups.TryGetValue(material, out var parts)) groups.Add(material, parts = new List<CombineInstance>());
                parts.Add(new CombineInstance { mesh = mesh, subMeshIndex = slot, transform = sourceRoot.worldToLocalMatrix * renderer.transform.localToWorldMatrix });
            }
        }
        int index = 0;
        foreach (var pair in groups)
        {
            var mesh = new Mesh { name = key + " original geometry " + index, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(pair.Value.ToArray(), true, true, false);
            mesh.RecalculateBounds();
            mesh = SaveAsset(mesh, OutputFolder + "/" + key + "_Mesh" + index + ".asset");
            // Clone the imported glTFast URP material and preserve every texture
            // binding, including metallic/roughness and unmodified normal data.
            var material = new Material(pair.Key) { name = key + " PBR " + index, enableInstancing = true };
            material = SaveAsset(material, OutputFolder + "/" + key + "_Material" + index + ".mat");
            var child = new GameObject(pair.Key.name);
            child.transform.SetParent(output, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = key == "Manhole" ? ShadowCastingMode.Off : ShadowCastingMode.On;
            renderer.receiveShadows = true;
            GameObjectUtility.SetStaticEditorFlags(child, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            index++;
        }
    }

    static T SaveAsset<T>(T replacement, string path) where T : Object
    {
        // CreateAsset normalizes an initial material name to the filename. Do
        // the same on the CopySerialized path so a repeat bake cannot restore
        // the temporary source-clone name into a previously imported asset.
        if (replacement is Material) replacement.name = Path.GetFileNameWithoutExtension(path);
        T existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing == null) { AssetDatabase.CreateAsset(replacement, path); return replacement; }
        EditorUtility.CopySerialized(replacement, existing);
        Object.DestroyImmediate(replacement);
        EditorUtility.SetDirty(existing);
        return existing;
    }

    public static void NormalizePreparedMaterials()
    {
        string[] paths = Directory.GetFiles(OutputFolder, "*_Material*.mat")
            .Select(p => p.Replace('\\', '/')).OrderBy(p => p, StringComparer.Ordinal).ToArray();
        Require(paths.Length == 6, "Expected six owned downtown PBR material assets");
        var report = new MaterialNormalizationReport { unity = Application.unityVersion, generatedAtUtc = DateTime.UtcNow.ToString("o") };
        foreach (string path in paths) report.materials.Add(new MaterialState { path = path, beforeNormalization = FileHash(path) });

        // The installed URP type is internal, but its ShaderGUI validation
        // override is public. This is the same installed ShaderGraph Lit
        // validator used by URP's material initialization/postprocessor, not
        // glTFast's custom inspector (whose ValidateMaterial is a no-op).
        Type urpType = typeof(BaseShaderGUI).Assembly.GetType("UnityEditor.ShaderGraphLitGUI", true);
        var urpValidator = Activator.CreateInstance(urpType, true) as ShaderGUI;
        Require(urpValidator != null, "Installed URP ShaderGraph Lit validator unavailable");
        NormalizeMaterials(paths, urpValidator);
        AssetDatabase.SaveAssets();
        ReimportMaterials(paths);
        // First imports may add URP/BuiltIn AssetVersion subassets. Normalize
        // once more after those hooks, before any source manifest is captured.
        NormalizeMaterials(paths, urpValidator);
        AssetDatabase.SaveAssets();
        foreach (MaterialState row in report.materials) row.normalized = FileHash(row.path);

        // A second import/save is verification only: do not repair afterwards.
        // Any remaining upgrade-on-build churn fails before BuildPipeline.
        ReimportMaterials(paths);
        AssetDatabase.SaveAssets();
        foreach (MaterialState row in report.materials)
        {
            row.afterSynchronousReimport = FileHash(row.path);
            Require(row.normalized == row.afterSynchronousReimport, "Downtown material still changes after synchronous import: " + row.path);
        }
        report.passed = true;
        Directory.CreateDirectory(ReportFolder);
        File.WriteAllText(ReportFolder + "/Material-Normalization-Validation.json", JsonUtility.ToJson(report, true));
        Debug.Log("DOWNTOWN MATERIAL NORMALIZATION PASS: six owned PBR materials stable across synchronous import/save; original texture bindings retained.");
    }

    static void NormalizeMaterials(string[] paths, ShaderGUI urpValidator)
    {
        foreach (string path in paths)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Require(material != null && material.shader != null, "Missing owned downtown material " + path);
            var textures = new Dictionary<string, Texture>();
            foreach (string property in material.GetTexturePropertyNames()) textures.Add(property, material.GetTexture(property));
            material.name = Path.GetFileNameWithoutExtension(path);
            MaterialEditor.ApplyMaterialPropertyDrawers(material);
            // The source graph targets both pipelines. Match the initialization
            // performed for newly created material assets for both targets.
            UnityEditor.Rendering.BuiltIn.ShaderGraph.BuiltInLitGUI.UpdateMaterial(material);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            urpValidator.ValidateMaterial(material);
            material.enableInstancing = true;
            foreach (var texture in textures)
                Require(material.GetTexture(texture.Key) == texture.Value, "Material normalization changed an original glTF texture binding: " + path + "/" + texture.Key);
            EditorUtility.SetDirty(material);
        }
    }

    static void ReimportMaterials(string[] paths)
    {
        foreach (string path in paths)
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
    }

    static string FileHash(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    static void AddColliders(GameObject root, string key, Bounds bounds)
    {
        if (key == "Manhole") return; // Existing road owns driving collision; a decorative lid must never snag a tyre.
        if (key == "StreetSeating")
        {
            var seat = root.AddComponent<BoxCollider>();
            seat.center = new Vector3(0, bounds.max.y - .025f, 0);
            seat.size = new Vector3(bounds.size.x, .05f, bounds.size.z);
            foreach (float x in new[] { -.76f, .76f })
            {
                var leg = root.AddComponent<BoxCollider>();
                leg.center = new Vector3(x, .2125f, 0);
                leg.size = new Vector3(.16f, .425f, .60f);
            }
            return;
        }
        var collider = root.AddComponent<BoxCollider>();
        collider.center = bounds.center;
        collider.size = bounds.size;
    }

    public static void Validate()
    {
        Sources sources = ReadAndVerifySources();
        var report = new ImportReport { unity = Application.unityVersion, generatedAtUtc = DateTime.UtcNow.ToString("o") };
        foreach (Source source in sources.assets)
        {
            string path = OutputFolder + "/" + source.key + ".prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Require(prefab != null, "Missing prepared prop " + source.key);
            MeshRenderer[] renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            Bounds bounds = BoundsOf(prefab.transform, renderers);
            Require(Mathf.Abs(bounds.min.y) < .002f && Mathf.Abs(bounds.center.x) < .002f && Mathf.Abs(bounds.center.z) < .002f, "Ungrounded prop " + source.key);
            var row = new AssetReport { key = source.key, source = source.source, license = source.license, prefab = path, size = bounds.size, bottom = bounds.min.y, cullDistance = CullDistance(source.key) };
            foreach (MeshRenderer renderer in renderers)
            {
                Mesh mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                Require(mesh != null && mesh.uv.Length == mesh.vertexCount, "Missing prepared UV geometry " + source.key);
                row.triangles += mesh.triangles.Length / 3;
                row.drawCalls += renderer.sharedMaterials.Length;
                foreach (Material material in renderer.sharedMaterials)
                {
                    Require(material != null && material.enableInstancing && material.shader != null && material.shader.name != "Hidden/InternalErrorShader", "Prepared material broken " + source.key);
                    foreach (string property in material.GetTexturePropertyNames())
                        if (material.GetTexture(property) != null) row.textureBindings++;
                    ValidateTextureView(material, "baseColorTexture", true, row);
                    ValidateTextureView(material, "normalTexture", false, row);
                    ValidateTextureView(material, "metallicRoughnessTexture", false, row);
                    ValidateTextureView(material, "occlusionTexture", false, row);
                }
            }
            Require(row.textureBindings > 0 && row.triangles > 0 && row.srgbColorBindings > 0 && row.linearDataBindings > 0, "Prepared prop lost source PBR detail " + source.key);
            row.colliders = prefab.GetComponentsInChildren<Collider>().Length;
            Require(source.key == "Manhole" ? row.colliders == 0 : row.colliders > 0, "Unexpected prop collision " + source.key);
            Require(prefab.GetComponent<LODGroup>() != null, "Missing prop distance culling " + source.key);
            report.assets.Add(row);
        }
        report.passed = true;
        Directory.CreateDirectory(ReportFolder);
        File.WriteAllText(ReportFolder + "/Asset-Import-Validation.json", JsonUtility.ToJson(report, true));
        Debug.Log("DOWNTOWN PROP VALIDATION PASS: " + report.assets.Count + " CC0 source props; grounded metre pivots, original UV/PBR bindings, baked meshes, instancing and bounded culling.");
    }

    static void ValidateTextureView(Material material, string slot, bool color, AssetReport row)
    {
        if (!material.HasProperty(slot)) return;
        Texture texture = material.GetTexture(slot);
        if (texture == null) return;
        string path = AssetDatabase.GetAssetPath(texture);
        Require(path.StartsWith(SourceFolder + "/", StringComparison.Ordinal), "Lost original PBR binding " + row.key + "/" + slot);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        Require(importer != null && importer.textureType == TextureImporterType.Default && importer.sRGBTexture == color,
            "Wrong original glTF texture colour space " + row.key + "/" + slot);
        if (color) row.srgbColorBindings++;
        else row.linearDataBindings++;
    }

    static Sources ReadAndVerifySources()
    {
        var sources = JsonUtility.FromJson<Sources>(File.ReadAllText(SourceFolder + "/Sources.json"));
        Require(sources?.assets?.Length == 4, "Expected four approved CC0 prop downloads");
        foreach (Source source in sources.assets)
        {
            Require(source.license == "CC0-1.0" && source.source == "https://polyhaven.com/a/" + source.id, "Unexpected source license " + source.id);
            Require(source.modelPath == SourceFolder + "/" + source.id + "/" + source.id + "_1k.gltf", "Unexpected original model path " + source.id);
            foreach (SourceFile file in source.files)
            {
                Require(file.path.StartsWith(SourceFolder + "/" + source.id + "/", StringComparison.Ordinal), "Source dependency escaped approved folder");
                Require(File.Exists(file.path) && new FileInfo(file.path).Length == file.bytes, "Missing or changed original download " + file.path);
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(file.path))
                    Require(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() == file.sha256, "Source SHA256 mismatch " + file.path);
            }
        }
        return sources;
    }

    static Bounds BoundsOf(Transform root, IEnumerable<MeshRenderer> renderers)
    {
        bool any = false;
        Bounds bounds = default;
        foreach (MeshRenderer renderer in renderers)
        {
            Mesh mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            Require(mesh != null && mesh.isReadable, "Mesh is not readable for authoring validation");
            Matrix4x4 matrix = root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            foreach (Vector3 vertex in mesh.vertices)
            {
                Vector3 point = matrix.MultiplyPoint3x4(vertex);
                if (!any) { bounds = new Bounds(point, Vector3.zero); any = true; }
                else bounds.Encapsulate(point);
            }
        }
        Require(any, "No original mesh bounds");
        return bounds;
    }

    static float CullDistance(string key) => key == "Hydrant" ? 60f : key == "UtilityBox" ? 100f : key == "Manhole" ? 65f : 140f;
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}

/// <summary>Set glTF external texture views before the first ScriptedImporter pass.</summary>
public sealed class NeonDowntownSourceTextureImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(NeonDowntownAssetImport.SourceFolder + "/", StringComparison.Ordinal)) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = !assetPath.Contains("_nor_gl_") && !assetPath.Contains("_arm_");
        importer.mipmapEnabled = true;
        importer.maxTextureSize = 1024;
        importer.anisoLevel = 4;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
    }
}
#endif
