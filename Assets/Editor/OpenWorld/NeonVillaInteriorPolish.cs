#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// One-time authored additions to the existing editable completion prefabs.
public static class NeonVillaInteriorPolish
{
    static Material oak,stone,metal,linen,glow;
    static GameObject Box(Transform root,string name,Vector3 p,Vector3 size,Material mat)
    {
        var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.name=name;o.transform.SetParent(root,false);o.transform.localPosition=p;o.transform.localScale=size;
        o.GetComponent<Renderer>().sharedMaterial=mat;UnityEngine.Object.DestroyImmediate(o.GetComponent<Collider>());return o;
    }
    static void Model(Transform root,string resource,string name,Vector3 p,Vector3 max,float yaw=0)
    {
        var asset=Resources.Load<GameObject>(resource);if(asset==null)throw new InvalidOperationException("Missing existing decor asset "+resource);
        var o=(GameObject)PrefabUtility.InstantiatePrefab(asset);o.name=name;o.transform.SetParent(root,false);o.transform.localRotation=Quaternion.Euler(0,yaw,0);
        foreach(var c in o.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(c);
        var rr=o.GetComponentsInChildren<Renderer>(true);if(rr.Length==0)throw new InvalidOperationException("Empty asset "+resource);
        var b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);
        o.transform.localScale*=Mathf.Min(max.x/b.size.x,Mathf.Min(max.y/b.size.y,max.z/b.size.z));
        b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);o.transform.position+=new Vector3(p.x-b.center.x,p.y-b.min.y,p.z-b.center.z);
    }
    static void Apply(bool second)
    {
        string path="Assets/Resources/VillaCompletion/"+(second?"Second":"First")+"VillaCompletion.prefab";
        var prefab=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(prefab.transform.Find("Interior and exterior polish 20261105")!=null)return;
            var root=new GameObject("Interior and exterior polish 20261105").transform;root.SetParent(prefab.transform,false);
            float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
            // Slim wall-mounted cabinetry finishes the vacant living walls;
            // pedestrian space and all original collision volumes stay clear.
            float rear=second?32.75f:31.75f;
            Box(root,"Living console walnut",new Vector3(-4.0f,h+.64f,rear-.12f),new Vector3(2.4f,.50f,.30f),oak);
            Box(root,"Living console stone top",new Vector3(-4.0f,h+.91f,rear-.13f),new Vector3(2.45f,.045f,.32f),stone);
            foreach(float x in new[]{-4.82f,-4.02f,-3.22f})Box(root,"Living cabinet bronze detail",new Vector3(x,h+.65f,rear-.285f),new Vector3(.22f,.025f,.012f),metal);
            Model(root,"SaCalaRoomDetails/ceramic_vase_01/ceramic_vase_01_1k","Living console ceramic vase",new Vector3(-4.7f,h+.94f,rear-.13f),new Vector3(.23f,.32f,.23f));
            // A low shelf and discreet wall panels introduce scale in both
            // otherwise sparse bedrooms without entering the walking route.
            float bedroomRear=second?40.75f:41.7f;
            Box(root,"Bedroom low dresser",new Vector3(-10.95f,h+.60f,37.3f),new Vector3(.48f,1.05f,1.8f),oak);
            Box(root,"Bedroom dresser stone top",new Vector3(-10.95f,h+1.14f,37.3f),new Vector3(.51f,.045f,1.84f),stone);
            Model(root,"SaCalaRoomDetails/ceramic_vase_01/ceramic_vase_01_1k","Bedroom ceramic vessel",new Vector3(-10.95f,h+1.17f,37.2f),new Vector3(.22f,.34f,.22f));
            // Replace overly stark blank bathroom walls with framed stone and
            // soft indirect details, while keeping fixtures accessible.
            float z=second?40.76f:41.70f;
            Box(root,"Bathroom thin bronze wall edge",new Vector3(2.32f,h+1.48f,z),new Vector3(.035f,2.78f,.035f),metal);
            Box(root,"Bathroom indirect horizontal light",new Vector3(7,h+2.96f,z-.06f),new Vector3(7.7f,.028f,.035f),glow);
            if(second)
            {
                // Break up the broad exterior mass with a low visual plinth,
                // vertical timber articulation and a framed garage entrance.
                foreach(float side in new[]{-1f,1f})
                {
                    Box(root,"Meditation entrance stone facing",new Vector3(side*10,2.7f,-14.20f),new Vector3(11.6f,4.7f,.04f),stone);
                    Box(root,"Meditation garage dark jamb",new Vector3(side*4.17f,2.55f,-14.25f),new Vector3(.25f,5,.14f),metal);
                    Box(root,"Meditation entry timber accent",new Vector3(side*14.75f,2.7f,-14.26f),new Vector3(1.35f,4.55f,.06f),oak);
                }
                Box(root,"Meditation garage dark header",new Vector3(0,5.25f,-14.26f),new Vector3(8.5f,.18f,.14f),metal);
                foreach(float z0 in new[]{-7.0f,0f,7.0f})Box(root,"Garage acoustic timber band",new Vector3(15.79f,1.2f,z0),new Vector3(.05f,1.05f,5.8f),oak);
                foreach(float x in new[]{-10f,0f,10f})
                {var l=new GameObject("Garage soft wall wash");l.transform.SetParent(root,false);l.transform.localPosition=new Vector3(x,5.05f,11.3f);l.transform.localRotation=Quaternion.Euler(90,0,0);var light=l.AddComponent<Light>();light.type=LightType.Spot;light.range=5.5f;light.spotAngle=85;light.intensity=1.5f;light.color=new Color(1,.88f,.75f);light.shadows=LightShadows.None;}
            }
            PrefabUtility.SaveAsPrefabAsset(prefab,path);
        }
        finally{PrefabUtility.UnloadPrefabContents(prefab);}
    }
    public static void Run()
    {
        AssetDatabase.Refresh();oak=Resources.Load<Material>("VillaSurfaceRefresh/Natural oak veneer");stone=Resources.Load<Material>("VillaSurfaceRefresh/Honed ivory travertine");metal=Resources.Load<Material>("VillaLuxury/Graphite");linen=Resources.Load<Material>("VillaSurfaceRefresh/Natural woven wool");glow=Resources.Load<Material>("VillaLuxury/Warm diffuser");
        if(oak==null||stone==null||metal==null||linen==null||glow==null)throw new InvalidOperationException("Missing villa PBR assets");
        NeonVillaFacadeRefinement.Run();Apply(false);Apply(true);AssetDatabase.SaveAssets();Debug.Log("VILLA POLISH AUTHORING PASS: editable living, bedroom, bath and second facade refinements.");
    }
    public static void Build(){Run();NeonVillaSevenBayBuild.Run();}
}
#endif
