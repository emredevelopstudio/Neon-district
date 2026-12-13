#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class NeonVillaSurfaceAuthoring
{
    const string Folder="Assets/Resources/VillaSurfaceRefresh/";
    static Material floor,oak,stone,dark,plaster,red,wool;
    public static void Run()
    {
        AssetDatabase.Refresh();
        foreach(string file in Directory.GetFiles(Folder,"*",SearchOption.AllDirectories))
        {
            string path=file.Replace('\\','/');if(!path.EndsWith(".jpg") && !path.EndsWith("mask.png"))continue;
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;if(importer==null)continue;
            bool normal=path.EndsWith("normal.jpg"),color=path.EndsWith("color.jpg");
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;importer.sRGBTexture=color;
            importer.maxTextureSize=color && (path.Contains("wooden_floor")||path.Contains("oak_veneer"))?4096:2048;
            importer.mipmapEnabled=true;importer.streamingMipmaps=true;importer.anisoLevel=8;importer.filterMode=FilterMode.Trilinear;importer.wrapMode=TextureWrapMode.Repeat;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.isReadable=false;importer.SaveAndReimport();
        }
        floor=Material("Lacquered oak boards","wooden_floor_01",1.988f,new Color(.96f,.94f,.90f),.83f,.38f);
        oak=Material("Natural oak veneer","oak_veneer_01",1.83f,new Color(.96f,.93f,.87f),.76f,.30f);
        stone=Material("Honed ivory travertine","Travertine009",1.2f,new Color(.95f,.94f,.90f),.64f,.23f);
        dark=Material("Honed graphite stone","Marble006",2.4f,new Color(.68f,.72f,.75f),.73f,.16f);
        plaster=Material("Warm mineral plaster","white_plaster_02",1f,new Color(.94f,.91f,.86f),.32f,.15f);
        red=Material("Sa Cala oxblood mineral finish","white_plaster_02",1f,new Color(.32f,.038f,.030f),.35f,.18f);
        wool=Material("Natural woven wool","Fabric019",.45f,new Color(.87f,.84f,.77f),.23f,.36f);
        Create(false);Create(true);CleanPaint();AssetDatabase.SaveAssets();
        Debug.Log("VILLA SURFACE AUTHORING PASS: six licensed PBR sets, seven editable URP finishes, metre UV rules and bounded architectural lighting/probes.");
    }
    static Material Material(string name,string asset,float metres,Color tint,float gloss,float relief)
    {
        string path=Folder+name+".mat";var saved=AssetDatabase.LoadAssetAtPath<Material>(path);if(saved!=null)return saved;
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name,enableInstancing=true};
        foreach(var pair in new[]{("_BaseMap","color.jpg"),("_BumpMap","normal.jpg"),("_MetallicGlossMap","mask.png"),("_OcclusionMap","mask.png")})
        {
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+asset+"/"+pair.Item2);if(texture==null)throw new InvalidOperationException("Missing PBR "+asset+pair.Item2);
            m.SetTexture(pair.Item1,texture);m.SetTextureScale(pair.Item1,Vector2.one/metres);
        }
        m.SetColor("_BaseColor",tint);m.SetFloat("_Smoothness",gloss);m.SetFloat("_BumpScale",relief);m.SetFloat("_OcclusionStrength",.7f);
        m.EnableKeyword("_NORMALMAP");m.EnableKeyword("_METALLICSPECGLOSSMAP");m.EnableKeyword("_OCCLUSIONMAP");
        AssetDatabase.CreateAsset(m,path);return m;
    }
    static void Create(bool second)
    {
        string name=second?"SecondSurfaceRefresh":"FirstSurfaceRefresh",path=Folder+name+".prefab";
        if(File.Exists(path))return;var go=new GameObject(name);var finish=go.AddComponent<NeonVillaSurfaceRefresh>();finish.includeFirstExterior=!second;
        var rules=new List<NeonVillaSurfaceRefresh.Rule>();
        void Object(string value,Material mat,bool prefix=false){rules.Add(new NeonVillaSurfaceRefresh.Rule{objectName=value,prefix=prefix,material=mat});}
        void Source(string value,Material mat){rules.Add(new NeonVillaSurfaceRefresh.Rule{sourceMaterial=value,material=mat});}
        foreach(string value in new[]{"Villa living floor","Bedroom wood floor finish","Meditation house floor","Meditation private floor"})Object(value,floor,true);
        foreach(string value in new[]{"Villa Interior Garage Floor","Meditation garage floor"})Object(value,dark);
        foreach(string value in new[]{"Bathroom tiled floor","Bathroom tiled rear wall","Bathroom tiled right wall","Large format marble bathroom wall","Stone backsplash","Private wing right wall"})Object(value,stone);
        foreach(string value in new[]{"Meditation stair tread ","Stone tread","Vestibule threshold stone"})Object(value,stone,true);
        foreach(string value in new[]{"Villa far wall","Villa left wall","Villa right wall","Private wing left wall","Private wing rear wall","Private hallway lintel","Villa front doorway lintel","Villa living ceiling","Meditation ceiling","Meditation house ceiling","Meditation house rear","Meditation house left wall","Meditation private rear wall","Meditation private partition","Meditation private doorway","Meditation private hall lintel"})Object(value,plaster,true);
        foreach(string value in new[]{"Living wood wall slat","Private bedroom wall panel","Collection oak wall panel","Upper facade timber fin","Solid stair soffit","Oak single door leaf"})Object(value,oak,true);
        foreach(string value in new[]{"Dining rug","Tailored dining rug","Bedroom soft rug","Meditation bedroom rug"})Object(value,wool,true);
        Source("Oak",oak);Source("Sa Cala living oak detail",oak);Source("Marble",stone);Source("Quiet spa stone",stone);Source("Facade limestone",stone);
        Source("Mineral warm plaster",plaster);Source("Honed collection stone",dark);Source("Basalt",dark);Source("Oxblood plaster",red);Source("Woven ivory",wool);
        // Existing facade materials are restricted to each villa's own roots.
        Source("Villa facade wood",oak);Source("Villa facade stucco",plaster);
        finish.rules=rules.ToArray();float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
        var bronze=Resources.Load<Material>("VillaLuxury/Champagne bronze");var glow=Resources.Load<Material>("VillaLuxury/Warm diffuser");
        foreach(float x in new[]{-7f,-3f,7.2f})
        {
            float z=second?32.78f:31.78f;
            Box(go.transform,"Bronze picture-light housing",new Vector3(x,h+3.75f,z-.1f),new Vector3(.65f,.045f,.10f),bronze);
            Box(go.transform,"Opal picture-light lens",new Vector3(x,h+3.72f,z-.12f),new Vector3(.57f,.015f,.065f),glow);
            var lamp=new GameObject("Warm wall grazing light");lamp.transform.SetParent(go.transform,false);lamp.transform.localPosition=new Vector3(x,h+3.68f,z-.24f);
            lamp.transform.localRotation=Quaternion.LookRotation(new Vector3(0,-1,.16f));var light=lamp.AddComponent<Light>();light.type=LightType.Spot;light.range=4.3f;light.spotAngle=90;light.innerSpotAngle=60;light.intensity=2.1f;light.color=new Color(1,.89f,.76f);light.shadows=LightShadows.None;
        }
        foreach(float x in new[]{-7f,7f})
        {
            var owner=new GameObject("Private room local reflection "+x);owner.transform.SetParent(go.transform,false);owner.transform.localPosition=new Vector3(x,h+1.8f,37.4f);
            var p=owner.AddComponent<ReflectionProbe>();p.size=new Vector3(10,4,9);p.center=Vector3.zero;p.boxProjection=true;p.importance=24;p.blendDistance=.6f;
            p.mode=ReflectionProbeMode.Realtime;p.refreshMode=ReflectionProbeRefreshMode.ViaScripting;p.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;p.resolution=128;p.nearClipPlane=.08f;p.farClipPlane=35;p.intensity=.85f;
        }
        PrefabUtility.SaveAsPrefabAsset(go,path);UnityEngine.Object.DestroyImmediate(go);
    }
    static void Box(Transform parent,string name,Vector3 p,Vector3 size,Material mat)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=p;go.transform.localScale=size;
        go.GetComponent<Renderer>().sharedMaterial=mat;UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
    }
    static void CleanPaint()
    {
        string path=Folder+"FirstSurfaceRefresh.prefab";var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Clean pigment texture reference")!=null)return;
            // Plain pigment over scanned fine relief: mottled scan albedo is
            // unsuitable for freshly painted luxury interiors.
            string pigment=Folder+"Uniform pigment.png";
            if(!File.Exists(pigment))
            {var image=new Texture2D(2,2,TextureFormat.RGBA32,false);image.SetPixels(new[]{Color.white,Color.white,Color.white,Color.white});image.Apply();File.WriteAllBytes(pigment,image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);AssetDatabase.ImportAsset(pigment);}
            var paint=AssetDatabase.LoadAssetAtPath<Texture2D>(pigment);
            plaster.SetTexture("_BaseMap",paint);plaster.SetFloat("_BumpScale",.07f);plaster.SetColor("_BaseColor",new Color(.85f,.82f,.76f));
            red.SetTexture("_BaseMap",paint);EditorUtility.SetDirty(plaster);EditorUtility.SetDirty(red);
            var marker=new GameObject("Clean pigment texture reference");marker.transform.SetParent(root.transform,false);PrefabUtility.SaveAsPrefabAsset(root,path);
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    public static void Build(){Run();NeonTwinVillaTabletAuthoring.Run();NeonVillaSevenBayBuild.Run();}
}
#endif
