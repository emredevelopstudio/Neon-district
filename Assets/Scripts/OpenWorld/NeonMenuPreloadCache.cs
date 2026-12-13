using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

internal static class NeonMenuPreloadCache
{
    [Serializable] sealed class Record { public int version = 1; public string signature; public bool ready; }
    internal static string Signature(string catalog)
    {
        string source = "neon-menu-cache-v1\n" + Application.buildGUID + "\n" + Application.unityVersion + "\n" +
            SystemInfo.graphicsDeviceName + "\n" + SystemInfo.graphicsDeviceVersion + "\n" + SystemInfo.graphicsDeviceType + "\n" +
            QualitySettings.GetQualityLevel() + "\n" + QualitySettings.antiAliasing + "\n" + QualitySettings.shadows + "\n" +
            (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.name : "default") + "\n" + catalog;
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(source))).Replace("-", "");
    }
    internal static string PathForRun()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-neon-menu-preload-check") >= 0 || Array.IndexOf(args, "-neon-freeze-qa") >= 0)
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-menu-proof") return Path.Combine(args[i + 1], "PreloadCache.json");
        return Path.Combine(Application.persistentDataPath, "neon-menu-preparation-cache-v1.json");
    }
    internal static bool Valid(string path, string signature)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 16384) return false;
            var value = JsonUtility.FromJson<Record>(File.ReadAllText(path));
            return value != null && value.version == 1 && value.ready && value.signature == signature;
        }
        catch { return false; }
    }
    internal static void Write(string path, string signature)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonUtility.ToJson(new Record { signature = signature, ready = true }));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
