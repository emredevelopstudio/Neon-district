#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Creates the map relief from the world's continuous terrain function.
/// It does not add water, forests, roads, or other invented map features.
/// Texture X/Y correspond to increasing world X/Z over the full 10 km world.
/// </summary>
public static class NeonMapTerrainBake
{
    private const int Size = 256;
    private const string Output = "Assets/Resources/NeonMap/WorldTerrain.png";

    [MenuItem("Neon District/Map/Einmalige Gelände-Kartentextur erzeugen")]
    public static void Bake()
    {
        if (File.Exists(Output))
            throw new InvalidOperationException("Refusing to overwrite an existing terrain map: " + Output);

        var watch = Stopwatch.StartNew();
        var heights = new float[Size * Size];
        float minimum = NeonOpenWorldRoads.WorldMin;
        float extent = -2f * minimum;
        float step = extent / (Size - 1);
        for (int z = 0; z < Size; z++)
            for (int x = 0; x < Size; x++)
                heights[z * Size + x] = OpenWorldLandscape.GroundHeight(minimum + x * step, minimum + z * step);

        // Generalise the terrain relief at map scale. The actual terrain has
        // broad flattened bands around its kilometre roads; rendering their
        // steep boundaries at full contrast falsely resembles chunk borders.
        // The road layer still shows those real roads at their real positions.
        const int radius = 6;
        var horizontal = new float[Size * Size];
        var relief = new float[Size * Size];
        for (int z = 0; z < Size; z++) for (int x = 0; x < Size; x++)
        {
            float sum = 0f;
            for (int k = -radius; k <= radius; k++) sum += heights[z * Size + Mathf.Clamp(x + k, 0, Size - 1)];
            horizontal[z * Size + x] = sum / (2 * radius + 1);
        }
        for (int z = 0; z < Size; z++) for (int x = 0; x < Size; x++)
        {
            float sum = 0f;
            for (int k = -radius; k <= radius; k++) sum += horizontal[Mathf.Clamp(z + k, 0, Size - 1) * Size + x];
            relief[z * Size + x] = sum / (2 * radius + 1);
        }

        // Shading depends on the actual local terrain slope and height, with
        // a restrained palette so the road and GPS layers remain legible.
        var pixels = new Color32[Size * Size];
        var light = new Vector3(-.48f, .80f, -.36f).normalized;
        Color low = new Color(.105f, .155f, .145f);
        Color high = new Color(.195f, .235f, .205f);
        for (int z = 0; z < Size; z++) for (int x = 0; x < Size; x++)
        {
            int left = Mathf.Max(0, x - 1), right = Mathf.Min(Size - 1, x + 1);
            int down = Mathf.Max(0, z - 1), up = Mathf.Min(Size - 1, z + 1);
            float dx = (relief[z * Size + right] - relief[z * Size + left]) / (Mathf.Max(1, right - left) * step);
            float dz = (relief[up * Size + x] - relief[down * Size + x]) / (Mathf.Max(1, up - down) * step);
            Vector3 normal = new Vector3(-dx, 1f, -dz).normalized;
            float elevation = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 150f, relief[z * Size + x]));
            float shade = Mathf.Clamp(.86f + .25f * Vector3.Dot(normal, light), .72f, 1.10f);
            Color color = Color.Lerp(low, high, elevation) * shade;
            color.a = 1f;
            pixels[z * Size + x] = color;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false);
        try
        {
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            File.WriteAllBytes(Output, texture.EncodeToPNG());
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
        AssetDatabase.ImportAsset(Output, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(Output) as TextureImporter;
        if (importer == null) throw new InvalidOperationException("Texture import failed: " + Output);
        importer.textureType = TextureImporterType.Default;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        UnityEngine.Debug.Log("NEON MAP TERRAIN BAKE PASS: " + Output + ", " + Size + "x" + Size + ", actual GroundHeight, " + watch.ElapsedMilliseconds + " ms");
    }
}
#endif
