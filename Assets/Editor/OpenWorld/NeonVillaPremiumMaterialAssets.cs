#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// One-time bootstrap, never run automatically: existing hand-edited materials
// are retained. The normal-map variants are included in real Player builds.
public static class NeonVillaPremiumMaterialAssets
{
    public static void CreateMissing()
    {
        Make("VillaFacadeStucco", "Assets/Resources/VillaPremiumAssets/white_stucco/white_stucco_diff_1k.jpg", "Assets/Resources/VillaPremiumAssets/white_stucco/white_stucco_nor_gl_1k.jpg");
        Make("VillaFacadeWood", "Assets/Resources/VillaPremiumAssets/exterior_wall_cladding_02/exterior_wall_cladding_02_diff_1k.jpg", "Assets/Resources/VillaPremiumAssets/exterior_wall_cladding_02/exterior_wall_cladding_02_nor_gl_1k.jpg");
        Make("VillaMarbleFinish", "Assets/Resources/SaCalaRoomDetails/Marble01/marble_01_diff_1k.jpg", "Assets/Resources/SaCalaRoomDetails/Marble01/marble_01_nor_gl_1k.jpg");
        AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
        Debug.Log("Villa premium Player materials available");
    }
    private static void Make(string name,string diffusePath,string normalPath)
    {
        string path="Assets/Resources/VillaPremiumAssets/"+name+".mat";
        if(AssetDatabase.LoadAssetAtPath<Material>(path)!=null)return;
        var shader=Shader.Find("Universal Render Pipeline/Lit");
        var diffuse=AssetDatabase.LoadAssetAtPath<Texture2D>(diffusePath);
        var normal=AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        if(shader==null || diffuse==null || normal==null)throw new InvalidOperationException("Villa material input missing: "+name);
        var material=new Material(shader){name=name};
        material.SetColor("_BaseColor",Color.white);material.SetTexture("_BaseMap",diffuse);
        material.SetTexture("_BumpMap",normal);material.SetFloat("_BumpScale",.28f);
        material.SetFloat("_Smoothness",.25f);material.EnableKeyword("_NORMALMAP");
        AssetDatabase.CreateAsset(material,path);
    }
}
#endif
