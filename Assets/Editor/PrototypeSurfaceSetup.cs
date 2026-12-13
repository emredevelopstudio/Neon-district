#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// Applies the V4 surface materials without changing the older scene's materials.
public static class PrototypeSurfaceSetup
{
    private const string Textures = "Assets/EnvironmentTextures/";
    private const string Folder = "Assets/NeonDistrictPrototype/MaterialsV4";

    public static void Apply()
    {
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/NeonDistrictPrototype", "MaterialsV4");

        Prepare("asphalt_02");
        Prepare("brushed_concrete_03");
        Prepare("concrete_wall_001");
        Prepare("brick_wall_001");
        Prepare("grass005");

        GameObject root = GameObject.Find("Neon District Environment");
        if (root == null) throw new InvalidOperationException("Environment must be created before surfaces are applied.");
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Material source = renderer.sharedMaterial;
            if (source == null) continue;
            string stem = null;
            float metresPerTile = 2f;
            switch (source.name)
            {
                case "EnvAsphalt": stem = "asphalt_02"; metresPerTile = 3f; break;
                case "EnvGround": stem = "grass005"; metresPerTile = 2f; break;
                case "EnvConcrete":
                case "EnvWorkshopFloor": stem = "brushed_concrete_03"; metresPerTile = 2f; break;
                case "EnvPlaster":
                    stem = renderer.gameObject.name == "Street building" ? "brick_wall_001" : "concrete_wall_001";
                    metresPerTile = stem == "brick_wall_001" ? 3f : 1.5f;
                    break;
            }
            if (stem == null) continue;
            renderer.sharedMaterial = MaterialFor(stem, source);
            Vector3 size = renderer.transform.lossyScale;
            size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            bool facade = source.name == "EnvPlaster";
            float width = facade ? (size.x < size.z ? size.z : size.x) : size.x;
            float height = facade ? size.y : size.z;
            float u = Mathf.Clamp(width / metresPerTile, 1f, 100f);
            float v = Mathf.Clamp(height / metresPerTile, 1f, 100f);
            PrototypeSurfaceTiling tiling = renderer.GetComponent<PrototypeSurfaceTiling>();
            if (tiling == null) tiling = renderer.gameObject.AddComponent<PrototypeSurfaceTiling>();
            tiling.tiling = new Vector2(u, v);
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetVector("_BaseMap_ST", new Vector4(u, v, 0f, 0f));
            renderer.SetPropertyBlock(block);
        }
        AssetDatabase.SaveAssets();
    }

    private static void Prepare(string stem)
    {
        ConfigureTexture(Textures + stem + "_color.jpg", false, true);
        ConfigureTexture(Textures + stem + "_normal.jpg", true, false);
        ConfigureTexture(Textures + stem + "_metallic_smoothness.png", false, false);
    }

    private static void ConfigureTexture(string path, bool normal, bool srgb)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) throw new InvalidOperationException("Missing texture: " + path);
        TextureImporterType expected = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType == expected && importer.sRGBTexture == srgb && importer.wrapMode == TextureWrapMode.Repeat && importer.anisoLevel == 4) return;
        importer.textureType = expected;
        importer.sRGBTexture = srgb;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.anisoLevel = 4;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();
    }

    private static Material MaterialFor(string stem, Material source)
    {
        string path = Folder + "/" + stem + ".mat";
        Material result = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (result != null) return result;
        if (System.IO.File.Exists(path)) throw new InvalidOperationException("Unexpected existing asset: " + path);
        Texture2D color = AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + stem + "_color.jpg");
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + stem + "_normal.jpg");
        Texture2D mask = AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + stem + "_metallic_smoothness.png");
        if (color == null || normal == null || mask == null) throw new InvalidOperationException("Incomplete surface maps: " + stem);
        result = new Material(source) { name = stem };
        result.SetColor("_BaseColor", stem == "asphalt_02" ? new Color(0.65f, 0.65f, 0.65f) : Color.white);
        result.SetTexture("_BaseMap", color);
        result.SetTexture("_BumpMap", normal);
        result.SetFloat("_BumpScale", 0.45f);
        result.EnableKeyword("_NORMALMAP");
        result.SetTexture("_MetallicGlossMap", mask);
        result.SetFloat("_Metallic", 0f);
        result.SetFloat("_Smoothness", 1f);
        result.EnableKeyword("_METALLICSPECGLOSSMAP");
        AssetDatabase.CreateAsset(result, path);
        return result;
    }
}
#endif
