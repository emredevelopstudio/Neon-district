#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// Manual one-time authoring on saved prefabs. All additions are visual only;
// the existing pool, gates, walking routes and vehicle collisions remain owned
// by their existing components.
public static class NeonVillaSiteFinish
{
    static Material stone,wood,metal,linen,glow;
    static GameObject Box(Transform p,string name,Vector3 position,Vector3 size,Material mat)
    {
        var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.name=name;o.transform.SetParent(p,false);o.transform.localPosition=position;o.transform.localScale=size;o.GetComponent<Renderer>().sharedMaterial=mat;UnityEngine.Object.DestroyImmediate(o.GetComponent<Collider>());return o;
    }
    static void Model(Transform root,string res,string name,Vector3 p,Vector3 size)
    {
        var asset=Resources.Load<GameObject>(res);if(asset==null)throw new InvalidOperationException("Missing existing asset "+res);
        var o=(GameObject)PrefabUtility.InstantiatePrefab(asset);o.name=name;o.transform.SetParent(root,false);
        foreach(var c in o.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(c);
        var rr=o.GetComponentsInChildren<Renderer>(true);if(rr.Length==0)throw new InvalidOperationException("Missing visual "+res);
        var b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);
        o.transform.localScale*=Mathf.Min(size.x/b.size.x,Mathf.Min(size.y/b.size.y,size.z/b.size.z));
        b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);o.transform.position+=new Vector3(p.x-b.center.x,p.y-b.min.y,p.z-b.center.z);
    }
    static void Second()
    {
        const string path="Assets/Resources/VillaCompletion/SecondVillaCompletion.prefab";var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Site finish second 20261105")!=null)return;
            var previous=root.transform.Find("Interior and exterior polish 20261105");
            // Bring the previously-authored facing in front of the older
            // entrance overlay, which otherwise completely obscured it.
            if(previous!=null)foreach(Transform child in previous)
                if(child.name.StartsWith("Meditation entrance stone facing") || child.name.StartsWith("Meditation garage dark") || child.name.StartsWith("Meditation entry timber"))child.localPosition+=Vector3.back*.30f;
            var p=new GameObject("Site finish second 20261105").transform;p.SetParent(root.transform,false);
            foreach(float side in new[]{-1f,1f})
            {
                float x=side*10;
                Box(p,"Entrance recessed bronze course",new Vector3(x,.43f,-14.56f),new Vector3(11.6f,.12f,.055f),metal);
                Box(p,"Entrance horizontal canopy",new Vector3(x,5.22f,-14.65f),new Vector3(11.6f,.14f,.6f),stone);
                foreach(float fixture in new[]{side*6.6f,side*12.3f})
                {
                    Box(p,"Outdoor sconce body",new Vector3(fixture,3.0f,-14.58f),new Vector3(.12f,.54f,.12f),metal);
                    Box(p,"Outdoor sconce lens",new Vector3(fixture,3.0f,-14.66f),new Vector3(.07f,.40f,.035f),glow);
                }
                // Wall-mounted bay backdrops leave all actual car envelopes,
                // doors and the garage circulation floor untouched.
                foreach(float z in new[]{-7f,0f,7f})
                {
                    Box(p,"Gallery timber wall insert",new Vector3(side*15.78f,2.6f,z),new Vector3(.045f,2.2f,4.7f),wood);
                    Box(p,"Gallery panel cap",new Vector3(side*15.73f,3.74f,z),new Vector3(.045f,.06f,4.7f),metal);
                    for(int j=0;j<4;j++)Box(p,"Gallery recessed vertical joint",new Vector3(side*15.72f,2.6f,z-1.8f+j*1.2f),new Vector3(.02f,2.1f,.025f),metal);
                }
            }
            PrefabUtility.SaveAsPrefabAsset(root,path);
        }finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    static void Terrace()
    {
        const string path="Assets/Resources/VillaPrivateSuite/RoofPool.prefab";var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Terrace finishing 20261105")!=null)return;
            var p=new GameObject("Terrace finishing 20261105").transform;p.SetParent(root.transform,false);
            // Two low planted niches on the far edge, not in the centre bridge
            // route or in the pool basin. Preserve transparent city-facing glass.
            foreach(float z in new[]{-6.4f,7.9f})
            {
                Box(p,"Terrace stone planter",new Vector3(-23.75f,7.48f,z),new Vector3(.78f,.38f,.78f),stone);
                Box(p,"Terrace planter bronze rim",new Vector3(-23.75f,7.69f,z),new Vector3(.80f,.04f,.80f),metal);
                Model(p,"SaCalaRoomDetails/potted_plant_04/potted_plant_04_1k","Terrace detailed greenery",new Vector3(-23.75f,7.69f,z),new Vector3(.65f,.85f,.65f));
            }
            Box(p,"Poolside stone side table",new Vector3(-15.15f,7.52f,7.6f),new Vector3(.48f,.46f,.48f),stone);
            Box(p,"Poolside table bronze trim",new Vector3(-15.15f,7.76f,7.6f),new Vector3(.51f,.035f,.51f),metal);
            foreach(float x in new[]{-22.5f,-20f,-17.5f,-15f})Box(p,"Pool perimeter inset light",new Vector3(x,7.30f,-6.9f),new Vector3(.16f,.02f,.07f),glow);
            PrefabUtility.SaveAsPrefabAsset(root,path);
        }finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    public static void Run()
    {
        AssetDatabase.Refresh();stone=Resources.Load<Material>("VillaSurfaceRefresh/Honed ivory travertine");wood=Resources.Load<Material>("VillaSurfaceRefresh/Natural oak veneer");metal=Resources.Load<Material>("VillaLuxury/Graphite");linen=Resources.Load<Material>("VillaSurfaceRefresh/Natural woven wool");glow=Resources.Load<Material>("VillaLuxury/Warm diffuser");
        if(stone==null||wood==null||metal==null||linen==null||glow==null)throw new InvalidOperationException("Missing villa materials");
        Second();Terrace();AssetDatabase.SaveAssets();Debug.Log("VILLA SITE FINISH PASS: second facade and garage, transparent-view pool terrace; saved editable assets.");
    }
    public static void Build(){Run();NeonVillaSevenBayBuild.Run();}
}
#endif
