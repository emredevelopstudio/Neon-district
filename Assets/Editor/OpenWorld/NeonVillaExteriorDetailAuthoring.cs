#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// Explicitly added once. Designers can subsequently edit the saved groups.
public static class NeonVillaExteriorDetailAuthoring
{
    static Material stone,wood,metal,light;
    static void Box(Transform root,string name,Vector3 p,Vector3 s,Material m)
    {var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.name=name;o.transform.SetParent(root,false);o.transform.localPosition=p;o.transform.localScale=s;o.GetComponent<Renderer>().sharedMaterial=m;UnityEngine.Object.DestroyImmediate(o.GetComponent<Collider>());}
    static void Build(bool second)
    {
        string path="Assets/Resources/VillaCompletion/"+(second?"Second":"First")+"VillaCompletion.prefab";var go=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(go.transform.Find("Exterior architectural details")!=null)return;
            var p=new GameObject("Exterior architectural details").transform;p.SetParent(go.transform,false);
            float roof=second?5.4f:5.5f;
            foreach(float side in new[]{-1f,1f})
            {
                // Reveal joints, coping and recessed lights remain on the
                // exterior of the existing garage side walls.
                float wall=side*16.28f;
                Box(p,"Side stone base course",new Vector3(wall,.30f,0),new Vector3(.08f,.48f,27.4f),stone);
                Box(p,"Side bronze roof shadow",new Vector3(wall,roof-.08f,0),new Vector3(.09f,.10f,28.1f),metal);
                Box(p,"Side coping",new Vector3(wall,roof+.06f,0),new Vector3(.28f,.16f,28.1f),stone);
                foreach(float z in new[]{-10.5f,-3.5f,3.5f,10.5f})
                {
                    Box(p,"Side vertical shadow reveal",new Vector3(side*16.34f,2.85f,z),new Vector3(.025f,4.45f,.035f),metal);
                    Box(p,"Side wall sconce housing",new Vector3(side*16.36f,2.65f,z+1.5f),new Vector3(.10f,.54f,.14f),metal);
                    Box(p,"Side wall sconce lens",new Vector3(side*16.43f,2.65f,z+1.5f),new Vector3(.03f,.37f,.08f),light);
                }
                // Upper facade battens are on solid, opaque piers only: no
                // decorative panel covers the balcony or panoramic windows.
                foreach(float z in new[]{15.0f,15.45f,31.9f,32.35f})
                    Box(p,"Upper timber pier batten",new Vector3(side*12.20f,second?9.4f:10.0f,z),new Vector3(.08f,second?6.8f:4.7f,.065f),wood);
                Box(p,"Private wing side base",new Vector3(side*12.20f,(second?5.6f:7.28f)+.22f,37.5f),new Vector3(.08f,.34f,7.8f),stone);
                Box(p,"Private wing roof line",new Vector3(side*12.20f,(second?9.66f:12.75f),37.5f),new Vector3(.13f,.12f,8.0f),metal);
            }
            float back=second?41.17f:42.18f;
            float baseY=second?5.6f:7.28f;
            Box(p,"Rear stone plinth",new Vector3(0,baseY+.23f,back),new Vector3(23.8f,.38f,.08f),stone);
            Box(p,"Rear roof drip edge",new Vector3(0,baseY+(second?4.0f:5.45f),back),new Vector3(24.1f,.13f,.16f),metal);
            foreach(float x in new[]{-10f,-5f,0f,5f,10f})
                Box(p,"Rear vertical facade reveal",new Vector3(x,baseY+1.9f,back+.045f),new Vector3(.035f,3.4f,.025f),metal);
            PrefabUtility.SaveAsPrefabAsset(go,path);
        }finally{PrefabUtility.UnloadPrefabContents(go);}
    }
    public static void Run()
    {
        AssetDatabase.Refresh();stone=Resources.Load<Material>("VillaSurfaceRefresh/Honed ivory travertine");wood=Resources.Load<Material>("VillaSurfaceRefresh/Natural oak veneer");metal=Resources.Load<Material>("VillaLuxury/Graphite");light=Resources.Load<Material>("VillaLuxury/Warm diffuser");
        if(stone==null||wood==null||metal==null||light==null)throw new InvalidOperationException("Missing villa materials");
        Build(false);Build(true);AssetDatabase.SaveAssets();Debug.Log("VILLA EXTERIOR DETAIL PASS: editable side, roof edge, rear and solid pier details for both villas.");
    }
    public static void BuildWindows(){Run();NeonVillaSevenBayBuild.Run();}
}
#endif
