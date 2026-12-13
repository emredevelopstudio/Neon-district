using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Batch: Unity.exe -batchmode -quit -projectPath <project> -executeMethod NeonShaderBundleBuild.Run -logFile <log>
// Builds the shaders under Assets/NeonGraphicsBundle into one asset bundle for the Windows
// player and copies it to Assets/StreamingAssets/NeonStreet/neonshaders. The player loads it at
// run time (NeonSunShafts), so new effects need no player build.
public static class NeonShaderBundleBuild
{
    const string BundleName = "neonshaders";
    public static void Run()
    {
        int code = 1;
        try
        {
            var shaders = Directory.GetFiles("Assets/NeonGraphicsBundle", "*.shader");
            foreach (var path in shaders)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path.Replace('\\', '/'));
                var messages = shader != null ? ShaderUtil.GetShaderMessages(shader) : Array.Empty<ShaderMessage>();
                foreach (var m in messages) Debug.Log("NEON SHADER BUNDLE message " + path + ": " + m.severity + " " + m.message + " line " + m.line);
                Debug.Log("NEON SHADER BUNDLE shader " + path + " loaded=" + (shader != null) + " supported=" + (shader != null && shader.isSupported));
            }
            string temp = "Temp/NeonShaderBundle";
            Directory.CreateDirectory(temp);
            var manifest = BuildPipeline.BuildAssetBundles(temp,
                new[] { new AssetBundleBuild { assetBundleName = BundleName, assetNames = Array.ConvertAll(shaders, p => p.Replace('\\', '/')) } },
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
            if (manifest == null) throw new Exception("bundle build failed");
            string target = "Assets/StreamingAssets/NeonStreet";
            Directory.CreateDirectory(target);
            File.Copy(Path.Combine(temp, BundleName), Path.Combine(target, BundleName), true);
            Debug.Log("NEON SHADER BUNDLE ready " + new FileInfo(Path.Combine(target, BundleName)).Length + " bytes, shaders " + shaders.Length);
            code = 0;
        }
        catch (Exception e) { Debug.LogError("NEON SHADER BUNDLE failed: " + e); }
        EditorApplication.Exit(code);
    }
}
