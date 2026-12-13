#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// A single later Editor session prepares the staged graphics assets before
// exporting the regular player. No separate or partial archive is copied.
public static class NeonGraphicsFollowupBuild
{
    public static void Prepare()
    {
        const string skyPath = "Assets/Resources/NeonNature/DaySky.hdr";
        var sky = AssetDatabase.LoadAssetAtPath<Texture2D>(skyPath);
        var importer = AssetImporter.GetAtPath(skyPath) as TextureImporter;
        if (sky == null || sky.width != 8192 || sky.height != 4096 || importer == null || importer.sRGBTexture)
            throw new InvalidOperationException("Staged linear8K sky did not import at the expected size");
        string resource = VillaVehicleSelection.ResourcePath("bmw_m4_f82");
        const string bankPath = "Assets/Resources/NeonF82NativeMeshLods.asset";
        if (!File.Exists(bankPath)) NeonNativeVehicleLodBake.Run();
        var bank = AssetDatabase.LoadAssetAtPath<NeonVehicleMeshLodBank>(bankPath);
        if (bank == null || bank.sourceResource != resource || bank.entries.Length == 0)
            throw new InvalidOperationException("Native shadow bank does not match the selected F82 resource");
        var source = Resources.Load<GameObject>(resource);
        string sourcePath = AssetDatabase.GetAssetPath(source);
        using (var sha = SHA256.Create())
        {
            string actual = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(sourcePath))).Replace("-", "");
            if (!actual.Equals(bank.sourceSha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Native shadow bank source changed after baking");
        }
        Directory.CreateDirectory("Projektmaterial/Grafik2");
        File.WriteAllText("Projektmaterial/Grafik2/Folgevorbereitung.txt",
            $"Prepared; sky={sky.width}x{sky.height}; format={sky.graphicsFormat}; F82Resource={resource}; nativeShadowMeshes={bank.entries.Length}; visible geometry unchanged; image/FPS approval still pending");
        Debug.Log("GRAPHICS FOLLOWUP PREPARATION PASS: linear8K sky, active-resource F82 shadow bank; native image and FPS validation pending");
    }

    public static void PrepareAndBuild()
    {
        Prepare();
        PlayerSettings.productName = "NeonDistrictUnity";
        NeonOpenWorldEditor.BuildWindowsGraphicsComparison();
    }
}
#endif
