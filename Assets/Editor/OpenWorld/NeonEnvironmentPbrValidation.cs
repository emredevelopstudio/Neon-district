#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Read-only import and shader checks for the shared outdoor PBR assets.</summary>
public static class NeonEnvironmentPbrValidation
{
    public const string ReportPath = "Projektmaterial/URP-20261104/PBR-Validation.txt";

    [MenuItem("Neon District/Validation/Outdoor PBR and shader imports")]
    public static void Validate()
    {
        var report = new StringBuilder();
        report.AppendLine("Outdoor PBR validation: " + DateTime.UtcNow.ToString("O"));
        report.AppendLine("Unity " + Application.unityVersion + "; configured colour space=" + PlayerSettings.colorSpace);
        foreach (string path in new[] {
            "Assets/Resources/NeonLandscape/GroundWorld.shader",
            "Assets/Resources/NeonLandscape/GrassWind.shader",
            "Assets/Resources/NeonRoads/RoadAsphaltWorld.shader",
            "Assets/Shaders/NeonCity50Interior.shader" })
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            Require(shader != null, "Missing shader: " + path);
            Require(!ShaderUtil.ShaderHasError(shader), "Shader compiler error: " + path);
            foreach (var message in ShaderUtil.GetShaderMessages(shader))
                Require(message.severity != UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error,
                    path + ": " + message.message);
            report.AppendLine("SHADER PASS " + shader.name);
        }
        foreach (string resource in new[] { "NeonAutobahn20/Asphalt", "NeonRoads/WhitePaint", "NeonRoads/YellowPaint",
            "NeonLandscape/Meadow", "NeonLandscape/Verge", "NeonLandscape/Paving", "NeonNature/Bark",
            "NeonNature/Branches", "NeonNature/Leaves", "NeonNature/Plant0", "NeonNature/Plant1",
            "NeonNature/Plant2", "NeonNature/Plant3", "NeonNature/Plant4", "NeonNature/Plant5" })
            CheckMaterial(Resources.Load<Material>(resource), resource, report);
        foreach (string id in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Resources/NeonCity50" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(id);
            CheckMaterial(AssetDatabase.LoadAssetAtPath<Material>(path), path, report);
        }
        Material leaves = Resources.Load<Material>("NeonNature/Leaves");
        Require(leaves.GetTexture("_BumpMap") != null && leaves.GetTexture("_RoughnessMap") != null,
            "Photographic tree leaves must retain normal and roughness maps");
        Require((leaves.GetVector("_RoughnessChannel") - new Vector4(0, 1, 0, 0)).sqrMagnitude < .00001f,
            "Tree ARM map stores roughness in G, not AO in R");
        report.AppendLine("PASS: shaders, source normal/data import, mipmaps, instancing and leaf ARM channel");
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
        File.WriteAllText(ReportPath, report.ToString());
        Debug.Log("OUTDOOR PBR VALIDATION PASS: " + ReportPath);
    }

    static void CheckMaterial(Material material, string label, StringBuilder report)
    {
        Require(material != null && material.shader != null, "Missing material: " + label);
        Require(!ShaderUtil.ShaderHasError(material.shader), "Material shader error: " + label);
        foreach (string slot in new[] { "_BaseMap", "_DryMap", "_BumpMap", "_DryNormal", "_RoughnessMap", "_MetallicGlossMap", "_DryMask", "_OcclusionMap" })
        {
            if (!material.HasProperty(slot)) continue;
            Texture texture = material.GetTexture(slot);
            if (texture == null) continue;
            string path = AssetDatabase.GetAssetPath(texture);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            Require(importer != null, label + " " + slot + " must reference an imported texture");
            bool normal = slot == "_BumpMap" || slot == "_DryNormal";
            bool colour = slot == "_BaseMap" || slot == "_DryMap";
            Require(importer.textureType == (normal ? TextureImporterType.NormalMap : TextureImporterType.Default),
                label + " wrong import type at " + slot + ": " + path);
            Require(importer.sRGBTexture == colour, label + " wrong sRGB/data interpretation at " + slot + ": " + path);
            Require(importer.mipmapEnabled, label + " missing mipmaps: " + path);
            report.AppendLine(label + " " + slot + "=" + path + "; type=" + importer.textureType +
                "; sRGB=" + importer.sRGBTexture + "; size=" + texture.width + "x" + texture.height +
                "; filter=" + texture.filterMode + "; aniso=" + texture.anisoLevel);
        }
        if (material.shader.name == "NeonDistrict/Instanced Meadow Wind")
            Require(material.enableInstancing, label + " lost vegetation instancing");
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Outdoor PBR: " + message);
    }
}
#endif
