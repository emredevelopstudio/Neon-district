#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Opt-in cartographic bake from the same procedural landscape generator used
/// by NeonWorldStreamer. No authored scene or existing texture is overwritten.
/// UV X/Y map exactly to world X/Z (-5000..5000 metres).
/// </summary>
public static class NeonMapSurfaceBake
{
    private const int Size = 2048;
    private const float Min = -5000f, Extent = 10000f;
    private const string HeightInput = "Assets/Resources/NeonMap/WorldTerrain.png";
    private const string Output = "Assets/Resources/NeonMap/WorldSurface.png";
    private static Color32[] pixels;

    [MenuItem("Neon District/Map/Weltoberfläche einmalig vorberechnen")]
    public static void Bake()
    {
        if (File.Exists(Output)) throw new InvalidOperationException("Refusing to overwrite existing map: " + Output);
        if (!File.Exists(HeightInput)) throw new FileNotFoundException("Bake the terrain relief first", HeightInput);
        var grass = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
        var bark = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvTreeBark.mat");
        var foliage = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvFoliage.mat");
        var brick = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/brick_wall_001.mat");
        var window = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvWindow.mat");
        if (grass == null || bark == null || foliage == null || brick == null || window == null)
            throw new InvalidOperationException("The actual landscape generator materials are missing.");
        var watch = Stopwatch.StartNew();
        var terrain = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        int buildingCount = 0, treeCount = 0, cityCount = 0;
        try
        {
            if (!terrain.LoadImage(File.ReadAllBytes(HeightInput), false)) throw new InvalidOperationException("Cannot read terrain image");
            Color32[] src = terrain.GetPixels32(); int sw = terrain.width, sh = terrain.height;
            pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++)
            {
                float sx = (float)x * (sw - 1) / (Size - 1), sy = (float)y * (sh - 1) / (Size - 1);
                int x0 = Mathf.FloorToInt(sx), y0 = Mathf.FloorToInt(sy), x1 = Mathf.Min(x0 + 1, sw - 1), y1 = Mathf.Min(y0 + 1, sh - 1);
                Color a = Color.Lerp((Color)src[y0 * sw + x0], (Color)src[y0 * sw + x1], sx - x0);
                Color b = Color.Lerp((Color)src[y1 * sw + x0], (Color)src[y1 * sw + x1], sx - x0);
                Color c = Color.Lerp(a, b, sy - y0);
                c.r = Mathf.Min(1f, c.r * 1.12f); c.g = Mathf.Min(1f, c.g * 1.12f); c.b = Mathf.Min(1f, c.b * 1.12f); c.a = 1f;
                pixels[y * Size + x] = c;
            }
            // Draw actual city generator's footprint data, using height only
            // for restrained roof tint, not an invented district layout.
            for (int z = 4; z <= 5; z++) for (int x = 4; x <= 5; x++)
                foreach (var site in NeonCityBuildings.GetSites(x, z))
                {
                    float tone = Mathf.InverseLerp(7f, 100f, site.height);
                    var roof = (Color32)Color.Lerp(new Color(.28f, .31f, .30f), new Color(.40f, .42f, .40f), tone);
                    Rectangle(site.center.x - site.width * .5f, site.center.y - site.depth * .5f,
                        site.center.x + site.width * .5f, site.center.y + site.depth * .5f, roof);
                    cityCount++;
                }
            for (int z = 0; z < 10; z++) for (int x = 0; x < 10; x++)
            {
                GameObject holder = new GameObject("TEMP MAP SURFACE CHUNK") { hideFlags = HideFlags.HideAndDontSave };
                try
                {
                    GameObject landscape = OpenWorldLandscape.Generate(holder.transform, x, z, grass, bark, foliage, brick, window);
                    foreach (MeshFilter filter in landscape.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (filter.sharedMesh == null) continue;
                        if (filter.name == "Buildings") buildingCount += Buildings(filter);
                        else if (filter.name == "Tree crowns") treeCount += Trees(filter);
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(holder); }
            }
            var result = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            try { result.SetPixels32(pixels); result.Apply(false, false); File.WriteAllBytes(Output, result.EncodeToPNG()); }
            finally { UnityEngine.Object.DestroyImmediate(result); }
            AssetDatabase.ImportAsset(Output, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(Output) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Surface import failed");
            importer.textureType = TextureImporterType.Default; importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear; importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed; importer.SaveAndReimport();
            Debug.Log("NEON MAP SURFACE BAKE PASS: " + Output + "; " + Size + "x" + Size + "; city footprints=" + cityCount + "; landscape boxes=" + buildingCount + "; generated tree crowns=" + treeCount + "; time=" + watch.ElapsedMilliseconds + "ms");
        }
        finally { pixels = null; UnityEngine.Object.DestroyImmediate(terrain); }
    }

    private static int Pixel(float w) => Mathf.RoundToInt((w - Min) / Extent * (Size - 1));
    private static void Rectangle(float x0, float z0, float x1, float z1, Color32 color)
    {
        int a = Mathf.Clamp(Pixel(x0), 0, Size - 1), b = Mathf.Clamp(Pixel(x1), 0, Size - 1);
        int c = Mathf.Clamp(Pixel(z0), 0, Size - 1), d = Mathf.Clamp(Pixel(z1), 0, Size - 1);
        for (int y = c; y <= d; y++) for (int x = a; x <= b; x++) pixels[y * Size + x] = color;
    }
    private static int Buildings(MeshFilter filter)
    {
        Vector3[] vertices = filter.sharedMesh.vertices; int count = 0;
        // OpenWorldLandscape.AddBox emits 24 vertices, four per face; vertices
        // 4..7 are the true top footprint. Roof volumes remain within the box.
        for (int i = 0; i + 23 < vertices.Length; i += 24)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            for (int j = 4; j < 8; j++)
            {
                Vector3 p = filter.transform.TransformPoint(vertices[i + j]);
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
            }
            Rectangle(x0, z0, x1, z1, new Color32(77, 82, 75, 255)); count++;
        }
        return count;
    }
    private static int Trees(MeshFilter filter)
    {
        Vector3[] v = filter.sharedMesh.vertices; int count = 0;
        // Tree crowns comprise four 7x9 sphere grids per tree. The first grid
        // starts at the crown centre in X/Z; use the actual generated mesh.
        const int stride = 4 * 7 * 9;
        for (int i = 0; i + stride <= v.Length; i += stride)
        {
            Vector3 p = filter.transform.TransformPoint(v[i]);
            int cx = Pixel(p.x), cy = Pixel(p.z);
            if (cx < 1 || cx >= Size - 1 || cy < 1 || cy >= Size - 1) continue;
            Color32 foliage = new Color32(44, 78, 58, 255);
            pixels[cy * Size + cx] = foliage;
            pixels[cy * Size + cx - 1] = foliage; pixels[cy * Size + cx + 1] = foliage;
            pixels[(cy - 1) * Size + cx] = foliage; pixels[(cy + 1) * Size + cx] = foliage;
            count++;
        }
        return count;
    }
}
#endif
