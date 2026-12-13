#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
public static class NeonVillaIntegrationShaderRepair
{
    public static void Run()
    {
        var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.cloud.gltfast");
        if (package == null) throw new InvalidOperationException("glTFast package unavailable");
        string root = Path.Combine(package.resolvedPath, "Runtime", "Shader");
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        int count = 0;
        foreach (string path in Directory.GetFiles(root, "*.*", SearchOption.AllDirectories))
        {
            string ext = Path.GetExtension(path);
            if (ext != ".shadergraph" && ext != ".shadersubgraph") continue;
            string rel = "Packages/com.unity.cloud.gltfast/Runtime/Shader/" + path.Substring(root.Length).TrimStart('\\','/').Replace('\\','/');
            AssetDatabase.ImportAsset(rel, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            count++;
        }
        if (count == 0) throw new InvalidOperationException("No glTF shader graphs found");
        AssetDatabase.SaveAssets();
        Debug.Log("VILLA INTEGRATION SHADER REIMPORT: " + count + " glTF graphs; package=" + package.resolvedPath + "; project=" + Application.dataPath);
    }
}
#endif

