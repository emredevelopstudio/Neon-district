#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class NeonPhase2Assets
{
    // One serialized resource keeps URP's emission shader variant in the Windows
    // build. Runtime instances share this template; the V4 materials stay intact.
    public static void CreateEmissionTemplate()
    {
        const string folder="Assets/Resources";
        const string path=folder+"/NeonPhase2Glow.mat";
        if (File.Exists(path) || AssetDatabase.LoadAssetAtPath<Material>(path) != null)
            throw new InvalidOperationException("Glow template already exists; refusing to overwrite it.");
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets","Resources");
        var source=AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvAccent.mat");
        if (source == null) throw new InvalidOperationException("Workshop accent material is missing.");
        var material=new Material(source){name="NeonPhase2Glow",globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive};
        material.SetColor("_BaseColor", new Color(.12f,.15f,.16f));
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", new Color(.75f,.42f,.16f));
        AssetDatabase.CreateAsset(material,path); AssetDatabase.SaveAssets();
        Debug.Log("Phase 2 emission template created: "+path);
    }
}
#endif
