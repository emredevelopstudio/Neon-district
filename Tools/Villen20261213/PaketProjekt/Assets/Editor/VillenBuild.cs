using System;
using System.IO;
using System.Linq;
using UnityEditor;

// Rebuilt 13.12.2026 (the 03.12 bundle project was cleaned up). Builds StreamingAssets bundles for the game:
//   -executeMethod VillenBuild.RunVillen -neonOut <folder>   -> <folder>/neonvillen (Resources/VillenEinrichtung/*.districtmodel)
//   -executeMethod VillenBuild.RunWohnhof -neonOut <folder>  -> <folder>/neonwohnhof (Resources/FontanellesStarter/Wohnhof,
//      filled by Tools/Wohnwagen20261203/paket_vorbereiten.py). Laptop budget: the yard ground (one 30 x 20 m bake) keeps
//      2048, small props 512, everything else - shared house textures included - at most 1024.
// LZ4 chunks (as the 04.12 bundle): the game reads single models without unpacking the whole file.
public static class VillenBuild
{
    // Small Poly Haven props (VE-<model>-...) get 512: they fill little of the screen. Tiled fabric/wood maps,
    // armchairs and pictures keep 1024.
    static readonly string[] keep = { "VE-leinen", "VE-samt", "VE-eiche", "VE-cognac", "VE-leder", "lounge_chair", "Ottoman",
                                      "arm_chair", "coffee_table", "picture_frame", "potted_plant_01" };
    static int VillaSize(string file) => file.StartsWith("VE-") && !keep.Any(file.Contains) ? 512 : 1024;
    // Trailer lot: shed props (Garage-*), caravan props (WW-*), lamp, crates, shelf and pot plants are small on screen.
    static readonly string[] small = { "Garage-", "WW-", "Garagenlicht", "Garagenkiste", "Garagenregal", "Pflanzen" };
    static int WohnhofSize(string file) => file.StartsWith("Remise-Hofboden") ? 2048 : small.Any(file.StartsWith) ? 512 : 1024;

    public static void RunVillen() => Build("neonvillen", "Assets/Resources/VillenEinrichtung", "Assets/Resources/VillenEinrichtung", VillaSize);
    public static void RunWohnhof() => Build("neonwohnhof", "Assets/Resources/FontanellesStarter", "Assets/Resources", WohnhofSize);

    static void Build(string bundle, string folder, string textures, Func<string, int> sizeOf)
    {
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-neonOut");
        string output = at >= 0 && at + 1 < args.Length ? args[at + 1] : "../out";
        Directory.CreateDirectory(output);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        string[] models = Directory.GetFiles(folder, "*.districtmodel").Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray();
        if (models.Length == 0) throw new Exception("Keine Modelle in " + folder);
        foreach (string model in models)
            if (AssetDatabase.LoadMainAssetAtPath(model) == null) throw new Exception("Import fehlgeschlagen: " + model);
        // Unity 6 "Compressed" picks BC7 (1 byte/pixel); DXT1/DXT5 halve the size for the laptop's shared memory.
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { textures }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid), file = Path.GetFileName(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var platform = importer.GetPlatformTextureSettings("Standalone");
            var want = importer.textureType == TextureImporterType.NormalMap || importer.DoesSourceTextureHaveAlpha()
                ? TextureImporterFormat.DXT5 : TextureImporterFormat.DXT1;
            int size = sizeOf(file);
            if (platform.overridden && platform.format == want && platform.maxTextureSize == size) continue;
            platform.overridden = true;
            platform.format = want;
            platform.maxTextureSize = size;
            importer.SetPlatformTextureSettings(platform);
            importer.SaveAndReimport();
        }
        var formats = AssetDatabase.FindAssets("t:Texture2D", new[] { textures })
            .Select(g => AssetDatabase.LoadAssetAtPath<UnityEngine.Texture2D>(AssetDatabase.GUIDToAssetPath(g)))
            .GroupBy(t => t.format + " " + t.width).Select(g => g.Key + " x" + g.Count());
        UnityEngine.Debug.Log("VILLENBUILD Texturen: " + string.Join(", ", formats));
        var build = new AssetBundleBuild { assetBundleName = bundle, assetNames = models };
        var manifest = BuildPipeline.BuildAssetBundles(output, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64);
        if (manifest == null) throw new Exception("Paketbau fehlgeschlagen");
        UnityEngine.Debug.Log("VILLENBUILD OK " + bundle + ": " + string.Join(", ", models));
    }
}
