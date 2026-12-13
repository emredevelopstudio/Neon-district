#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Creates the workshop's URP materials from the bundled CC0 source maps.
public static class NeonWorkshopRealisticMaterials
{
    const string Root = "Assets/Resources/WorkshopRealistic/";
    [MenuItem("Neon District/Workshop/Prepare realistic materials")]
    public static void Prepare()
    {
        if (File.Exists(Root + "GarageFloor.mat") || File.Exists(Root + "DynoTread.mat") || File.Exists(Root + "garage_floor_metallic_smoothness.png"))
            throw new InvalidOperationException("Workshop materials already exist; preserving them.");
        Configure("garage_floor_diff_2k.jpg", TextureImporterType.Default, true, false);
        Configure("garage_floor_nor_gl_2k.jpg", TextureImporterType.NormalMap, false, false);
        Configure("garage_floor_rough_2k.jpg", TextureImporterType.Default, false, true);
        Configure("metal_plate_nor_gl_2k.jpg", TextureImporterType.NormalMap, false, false);
        var rough = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "garage_floor_rough_2k.jpg");
        if (rough == null || !rough.isReadable) throw new InvalidOperationException("Missing readable garage floor roughness map.");
        var src = rough.GetPixels32();
        var pixels = new Color32[src.Length];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(0, 0, 0, (byte)(255 - src[i].r));
        var texture = new Texture2D(rough.width, rough.height, TextureFormat.RGBA32, false, true);
        texture.SetPixels32(pixels); texture.Apply();
        File.WriteAllBytes(Root + "garage_floor_metallic_smoothness.png", texture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(Root + "garage_floor_metallic_smoothness.png", ImportAssetOptions.ForceSynchronousImport);
        Configure("garage_floor_metallic_smoothness.png", TextureImporterType.Default, false, false);
        Configure("garage_floor_rough_2k.jpg", TextureImporterType.Default, false, false);
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) throw new InvalidOperationException("URP Lit shader unavailable.");
        var floor = NewMaterial("GarageFloor.mat", shader);
        floor.SetColor("_BaseColor", new Color(.68f,.75f,.84f));
        floor.SetTexture("_BaseMap", Require("garage_floor_diff_2k.jpg"));
        floor.SetTexture("_BumpMap", Require("garage_floor_nor_gl_2k.jpg"));
        floor.SetTexture("_MetallicGlossMap", Require("garage_floor_metallic_smoothness.png"));
        floor.SetFloat("_BumpScale", .5f); floor.SetFloat("_Metallic", 0f); floor.SetFloat("_Smoothness", .5f);
        floor.EnableKeyword("_NORMALMAP"); floor.EnableKeyword("_METALLICSPECGLOSSMAP");
        EditorUtility.SetDirty(floor);
        var tread = NewMaterial("DynoTread.mat", shader);
        tread.SetColor("_BaseColor", new Color(.24f,.25f,.26f));
        tread.SetTexture("_BumpMap", Require("metal_plate_nor_gl_2k.jpg"));
        tread.SetFloat("_BumpScale", .65f); tread.SetFloat("_Metallic", .65f); tread.SetFloat("_Smoothness", .38f);
        tread.EnableKeyword("_NORMALMAP"); EditorUtility.SetDirty(tread);
        AssetDatabase.SaveAssets();
        Debug.Log("WORKSHOP MATERIALS READY: CC0 garage concrete and diamond-plate normal");
    }
    static Texture2D Require(string name)
    {
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + name);
        if (texture == null) throw new FileNotFoundException("Missing workshop texture", Root + name);
        return texture;
    }
    static Material NewMaterial(string name, Shader shader)
    {
        string path = Root + name;
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) throw new InvalidOperationException("Will not overwrite existing material: " + path);
        material = new Material(shader) { name = Path.GetFileNameWithoutExtension(name) };
        AssetDatabase.CreateAsset(material,path);
        return material;
    }
    static void Configure(string name, TextureImporterType type, bool srgb, bool readable)
    {
        string path = Root + name;
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) throw new FileNotFoundException("Missing workshop texture importer",path);
        importer.textureType = type; importer.sRGBTexture = srgb; importer.isReadable = readable;
        importer.wrapMode = TextureWrapMode.Repeat; importer.anisoLevel = 4; importer.maxTextureSize = 2048;
        importer.SaveAndReimport();
    }
}
#endif
