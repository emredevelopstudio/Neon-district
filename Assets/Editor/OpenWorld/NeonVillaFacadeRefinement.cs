#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// An explicit, one-time authoring step; existing saved edits are preserved.
public static class NeonVillaFacadeRefinement
{
    const string Path="Assets/Resources/VillaCompletion/FirstVillaCompletion.prefab";
    static void Panel(Transform parent,string name,Vector3 p,Vector3 size,Material material)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);
        go.transform.localPosition=p;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=material;
        Object.DestroyImmediate(go.GetComponent<Collider>());
    }
    public static void Run()
    {
        var go=PrefabUtility.LoadPrefabContents(Path);
        try
        {
            if(go.transform.Find("Street facade architectural finish")!=null){RemoveOutdoorStair(go);return;}
            var root=new GameObject("Street facade architectural finish").transform;root.SetParent(go.transform,false);
            var stone=Resources.Load<Material>("VillaSurfaceRefresh/Honed ivory travertine");
            var timber=Resources.Load<Material>("VillaSurfaceRefresh/Natural oak veneer");
            var trim=Resources.Load<Material>("VillaLuxury/Graphite");
            var lamp=Resources.Load<Material>("VillaLuxury/Warm diffuser");
            if(stone==null||timber==null||trim==null||lamp==null)throw new System.InvalidOperationException("Facade finishes missing");
            // The original gate opening occupies x=-4..4; neither the
            // cladding nor the lights put colliders in the vehicle approach.
            foreach(float side in new[]{-1f,1f})
            {
                float x=side*10f;
                Panel(root,"Honed limestone street facade",new Vector3(x,2.88f,-14.20f),new Vector3(11.72f,4.35f,.045f),stone);
                Panel(root,"Recessed garage surround",new Vector3(side*4.19f,2.58f,-14.27f),new Vector3(.27f,5.0f,.18f),trim);
                Panel(root,"Tall oak entry accent",new Vector3(side*14.75f,2.9f,-14.25f),new Vector3(1.42f,4.28f,.06f),timber);
                for(int i=0;i<4;i++)Panel(root,"Oak vertical reveal",new Vector3(side*(14.23f+i*.34f),2.90f,-14.29f),new Vector3(.018f,4.24f,.025f),trim);
                foreach(float px in new[]{side*6.2f,side*12f})
                {
                    Panel(root,"Architectural sconce housing",new Vector3(px,3.05f,-14.29f),new Vector3(.12f,.48f,.12f),trim);
                    Panel(root,"Architectural sconce lens",new Vector3(px,3.05f,-14.36f),new Vector3(.065f,.36f,.025f),lamp);
                    var spot=new GameObject("Facade warm downlight");spot.transform.SetParent(root,false);spot.transform.localPosition=new Vector3(px,2.88f,-14.55f);spot.transform.localRotation=Quaternion.Euler(90,0,0);
                    var light=spot.AddComponent<Light>();light.type=LightType.Spot;light.range=4;light.spotAngle=75;light.intensity=1.4f;light.color=new Color(1,.87f,.7f);light.shadows=LightShadows.None;
                }
            }
            Panel(root,"Recessed garage header",new Vector3(0,5.35f,-14.27f),new Vector3(8.5f,.24f,.18f),trim);
            Panel(root,"Street facade upper coping",new Vector3(0,5.58f,-14.22f),new Vector3(31.85f,.18f,.29f),stone);
            // Conceal the exposed blue outer basin from the road; the pool's
            // water, top opening and collider remain independent and intact.
            Panel(root,"Terrace pool front stone fascia",new Vector3(1.1f,6.78f,-9.84f),new Vector3(7.15f,1.10f,.08f),stone);
            Panel(root,"Terrace pool fascia shadow joint",new Vector3(1.1f,6.26f,-9.89f),new Vector3(7.15f,.035f,.025f),trim);
            RemoveOutdoorStair(go);PrefabUtility.SaveAsPrefabAsset(go,Path);AssetDatabase.SaveAssets();
            Debug.Log("VILLA STREET FACADE PASS: editable cladding, framed garage, sconces and pool fascia; no new colliders.");
        }
        finally{PrefabUtility.UnloadPrefabContents(go);}
    }
    static void RemoveOutdoorStair(GameObject go)
    {
        if(go.transform.Find("Removed exterior stair safe boundary")!=null)return;
        var finish=go.GetComponent<NeonVillaCompletionFinish>();var changes=new System.Collections.Generic.List<NeonVillaCompletionFinish.SurfaceChange>(finish.surfaces);
        foreach(string name in new[]{"Villa entrance stair guard","Villa entrance stair stringer","Villa exterior stair tread"})
            changes.Add(new NeonVillaCompletionFinish.SurfaceChange{name=name,hide=true,disableCollision=true});
        finish.surfaces=changes.ToArray();
        // The removed outside route previously led to an elevated vestibule.
        // Close its outer edge so the remaining interior exit is safe.
        var boundary=new GameObject("Removed exterior stair safe boundary");boundary.transform.SetParent(go.transform,false);
        boundary.transform.localPosition=new Vector3(-14.28f,VillaInteriorEnvironment.HouseElevation+1.15f,18.8f);
        var collider=boundary.AddComponent<BoxCollider>();collider.size=new Vector3(.12f,2.3f,2.15f);
        PrefabUtility.SaveAsPrefabAsset(go,Path);AssetDatabase.SaveAssets();
    }
    public static void Build(){Run();NeonVillaSevenBayBuild.Run();}
}
#endif
