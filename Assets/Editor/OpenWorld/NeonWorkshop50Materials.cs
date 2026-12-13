#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class NeonWorkshop50Materials
{
    const string Root = "Assets/Resources/Workshop50/";
    public static void Prepare()
    {
        if (File.Exists(Root + "Shutter.mat") || File.Exists(Root + "shutter_metallic_smoothness.png"))
            throw new InvalidOperationException("Workshop shutter material already exists; preserving it.");
        Configure("painted_metal_shutter_diff_2k.jpg", TextureImporterType.Default, true, false);
        Configure("painted_metal_shutter_nor_gl_2k.jpg", TextureImporterType.NormalMap, false, false);
        Configure("painted_metal_shutter_rough_2k.jpg", TextureImporterType.Default, false, true);
        var rough = Require("painted_metal_shutter_rough_2k.jpg");
        var src=rough.GetPixels32(); var pixels=new Color32[src.Length];
        for(int i=0;i<pixels.Length;i++) pixels[i]=new Color32(64,0,0,(byte)(255-src[i].r));
        var map=new Texture2D(rough.width,rough.height,TextureFormat.RGBA32,false,true);
        map.SetPixels32(pixels); map.Apply();
        File.WriteAllBytes(Root+"shutter_metallic_smoothness.png",map.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(map);
        Configure("shutter_metallic_smoothness.png",TextureImporterType.Default,false,false);
        Configure("painted_metal_shutter_rough_2k.jpg",TextureImporterType.Default,false,false);
        var shader=Shader.Find("Universal Render Pipeline/Lit");
        if(shader==null) throw new InvalidOperationException("URP Lit shader unavailable");
        var m=new Material(shader){name="Workshop Shutter"};
        m.SetColor("_BaseColor",new Color(.64f,.67f,.69f));
        m.SetTexture("_BaseMap",Require("painted_metal_shutter_diff_2k.jpg"));
        m.SetTexture("_BumpMap",Require("painted_metal_shutter_nor_gl_2k.jpg"));
        m.SetTexture("_MetallicGlossMap",Require("shutter_metallic_smoothness.png"));
        m.SetFloat("_BumpScale",.55f); m.SetFloat("_Smoothness",.6f);
        m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_METALLICSPECGLOSSMAP");
        AssetDatabase.CreateAsset(m,Root+"Shutter.mat"); AssetDatabase.SaveAssets();
        Debug.Log("WORKSHOP50 SHUTTER MATERIAL READY");
    }
    static Texture2D Require(string name)
    {
        var t=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+name);
        if(t==null) throw new FileNotFoundException("Missing shutter map",Root+name); return t;
    }
    static void Configure(string name,TextureImporterType type,bool srgb,bool readable)
    {
        string path=Root+name; AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        var importer=AssetImporter.GetAtPath(path) as TextureImporter;
        if(importer==null) throw new FileNotFoundException("Missing shutter importer",path);
        importer.textureType=type; importer.sRGBTexture=srgb; importer.isReadable=readable;
        importer.wrapMode=TextureWrapMode.Repeat; importer.anisoLevel=4; importer.maxTextureSize=2048;
        importer.SaveAndReimport();
    }
}
#endif
