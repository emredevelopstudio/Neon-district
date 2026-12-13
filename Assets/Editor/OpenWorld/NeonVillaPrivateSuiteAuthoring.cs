#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Explicit one-time room authoring. Existing suite prefabs stay editable and
// are retained on subsequent builds. No scene-load generator writes assets.
public static class NeonVillaPrivateSuiteAuthoring
{
    private const string Folder="Assets/Resources/VillaPrivateSuite/";
    private static Material porcelain,chrome,oak,stone,bronze,mirror,water,basin;
    public static void Run()
    {
        AssetDatabase.Refresh();
        porcelain=Mat("Glazed porcelain",new Color(.93f,.94f,.92f),.78f,0);
        chrome=Mat("Brushed nickel",new Color(.64f,.68f,.69f),.72f,.92f);
        bronze=Resources.Load<Material>("VillaLuxury/Champagne bronze");oak=Resources.Load<Material>("VillaLuxury/Oak");stone=Resources.Load<Material>("VillaLuxury/Marble");
        mirror=ShaderMat("Suite mirror","NeonDistrict/Suite Mirror");water=ShaderMat("Pool water","NeonDistrict/Pool Water");basin=ShaderMat("Pool ceramic","NeonDistrict/Pool Basin");
        RemoveUnwanted();BuildSuite(false);BuildSuite(true);BuildPool();UpgradeBlueWater();AssetDatabase.SaveAssets();
        Debug.Log("VILLA PRIVATE SUITE AUTHORING PASS: no reading chairs or upper gallery; two detailed private suites and a deep animated roof pool saved.");
    }
    private static Material Mat(string name,Color color,float smooth,float metal)
    {
        string path=Folder+name+".mat";var saved=AssetDatabase.LoadAssetAtPath<Material>(path);if(saved!=null)return saved;
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name};m.SetColor("_BaseColor",color);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metal);AssetDatabase.CreateAsset(m,path);return m;
    }
    private static Material ShaderMat(string name,string shader)
    {
        string path=Folder+name+".mat";var saved=AssetDatabase.LoadAssetAtPath<Material>(path);if(saved!=null)return saved;
        var s=Shader.Find(shader);if(s==null)throw new InvalidOperationException("Missing shader "+shader);var m=new Material(s){name=name};AssetDatabase.CreateAsset(m,path);return m;
    }
    private static void RemoveUnwanted()
    {
        foreach(string path in new[]{"Assets/Resources/VillaLuxury/FirstVillaLuxury.prefab","Assets/Resources/VillaLuxury/MeditationLuxury.prefab","Assets/Resources/MeditationVillaV2/MeditationVilla.prefab"})
        {
            var root=PrefabUtility.LoadPrefabContents(path);bool changed=false;
            try
            {
                if(root.transform.Find("Requested removals 20261104")!=null)continue;
                foreach(var item in root.GetComponentsInChildren<Transform>(true))
                {
                    if(item==null || item==root.transform)continue;
                    if(item.name!="CC0 leather reading chair" && item.name!="Meditation aquarium balcony" && item.name!="Meditation balcony railing" && item.name!="Meditation balcony side railing" && !item.name.StartsWith("Meditation upper stair "))continue;
                    UnityEngine.Object.DestroyImmediate(item.gameObject);changed=true;
                }
                Group(root.transform,"Requested removals 20261104",Vector3.zero);changed=true;
                if(changed)PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
    }
    private static Transform Group(Transform root,string name,Vector3 pos)
    {var t=new GameObject(name).transform;t.SetParent(root,false);t.localPosition=pos;return t;}
    private static GameObject Box(Transform root,string name,Vector3 pos,Vector3 size,Material m,bool collision=false)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(root,false);go.transform.localPosition=pos;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=m;
        if(!collision)UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());return go;
    }
    private static GameObject Model(Transform root,string file,string name,Vector3 floor,Vector3 size,float yaw,bool casework=false)
    {
        var source=Resources.Load<GameObject>("VillaPrivateSuite/"+file);if(source==null)throw new InvalidOperationException("Missing licensed model "+file);
        var go=(GameObject)PrefabUtility.InstantiatePrefab(source);go.name=name;go.transform.SetParent(root,false);go.transform.localRotation=Quaternion.Euler(0,yaw,0);
        foreach(var c in go.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(c);
        var rr=go.GetComponentsInChildren<Renderer>(true);if(rr.Length==0)throw new InvalidOperationException("Empty model "+file);
        Bounds b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);
        if(casework)go.transform.localScale=Vector3.Scale(go.transform.localScale,new Vector3(size.x/b.size.x,size.y/b.size.y,size.z/b.size.z));
        else go.transform.localScale*=Mathf.Min(size.x/b.size.x,Mathf.Min(size.y/b.size.y,size.z/b.size.z));
        b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);go.transform.position+=new Vector3(floor.x-b.center.x,floor.y-b.min.y,floor.z-b.center.z);
        // Preserve the source's stone textures and glass. Upgrade named
        // sanitaryware/hardware/casework surfaces with saved URP PBR finishes.
        foreach(var r in rr)
        {
            var materials=r.sharedMaterials;
            for(int i=0;i<materials.Length;i++)
            {
                if(materials[i]==null)continue;string label=materials[i].name.ToLowerInvariant();
                if(label=="ceramic")materials[i]=porcelain;
                else if(label=="metal")materials[i]=chrome;
                else if(label=="oak" || label=="walnut" || label=="front" || label=="carcass")materials[i]=oak;
            }
            r.sharedMaterials=materials;
        }
        return go;
    }
    private static void Mirror(Transform root,Vector3 pos)
    {
        Box(root,"Brushed mirror surround",pos,new Vector3(1.85f,1.42f,.065f),bronze);
        var face=Box(root,"True bathroom mirror",pos+new Vector3(0,0,-.045f),new Vector3(1.73f,1.30f,.012f),mirror);
        face.layer=4;face.AddComponent<NeonSuiteMirror>();
    }
    private static void BuildSuite(bool second)
    {
        string name=second?"SecondPrivateSuite":"FirstPrivateSuite",path=Folder+name+".prefab";
        if(File.Exists(path)){Debug.Log("Preserving authored suite "+path);return;}
        var go=new GameObject(name);var root=go.transform;
        try
        {
            var finish=go.AddComponent<NeonPrivateSuiteFinish>();finish.meditation=second;
            float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
            Vector3 wardrobe=second?new Vector3(-11.4f,h+.05f,38.5f):new Vector3(-11.2f,h+.05f,39);
            Model(root,"wardrobe","Detailed sliding wardrobe",wardrobe,new Vector3(.68f,2.3f,2.8f),90,true);
            if(second)Box(root,"Wardrobe collision",wardrobe+Vector3.up*1.15f,new Vector3(.68f,2.3f,2.8f),oak,true).GetComponent<Renderer>().enabled=false;
            foreach(float x in new[]{-8.6f,-5.4f})
            {
                float z=second?39.6f:40.65f;
                Model(root,"nightstand","Floating oak nightstand",new Vector3(x,h+.25f,z),new Vector3(.62f,.55f,.55f),180,true);
                Model(root,"bedside_lamp","Dome bedside luminaire",new Vector3(x,h+.81f,z),new Vector3(.33f,.46f,.33f),0);
                var lamp=Group(root,"Bedside warm light",new Vector3(x,h+1.12f,z)).gameObject.AddComponent<Light>();lamp.type=LightType.Point;lamp.range=3.3f;lamp.intensity=.7f;lamp.color=new Color(1,.86f,.72f);lamp.shadows=LightShadows.None;
            }
            Vector3 vanity=second?new Vector3(7,h+.06f,40.35f):new Vector3(8.5f,h+.06f,41.2f);
            Model(root,"vanity","Detailed double vanity",vanity,new Vector3(2.14f,.94f,.86f),180,true);
            if(second)Box(root,"Vanity collision",vanity+Vector3.up*.47f,new Vector3(2.14f,.94f,.86f),oak,true).GetComponent<Renderer>().enabled=false;
            Model(root,"stone_double_basin","Honed stone basin and mixer taps",vanity+Vector3.up*.94f,new Vector3(1.75f,.40f,.72f),180);
            Box(root,"Large format marble bathroom wall",new Vector3(7,h+1.5f,second?40.82f:41.77f),new Vector3(9.4f,2.9f,.03f),stone);
            Mirror(root,second?new Vector3(7,h+2.1f,40.77f):new Vector3(8.5f,h+2.1f,41.72f));
            Model(root,"wc","Sculpted ceramic WC",second?new Vector3(10.9f,h+.05f,39.1f):new Vector3(11,h+.05f,38.9f),new Vector3(.72f,.93f,1.05f),-90);
            if(second)Box(root,"WC collision",new Vector3(10.9f,h+.45f,39.1f),new Vector3(.9f,.8f,.62f),porcelain,true).GetComponent<Renderer>().enabled=false;
            Model(root,"bath","Freestanding soaking tub",second?new Vector3(9.6f,h+.05f,36.7f):new Vector3(8.5f,h+.05f,34.4f),second?new Vector3(1.35f,.78f,2.3f):new Vector3(2.3f,.78f,1.35f),second?0:90);
            if(!second)
            {
                Box(root,"Soaking tub collision",new Vector3(8.5f,h+.35f,34.4f),new Vector3(2.1f,.65f,1.05f),porcelain,true).GetComponent<Renderer>().enabled=false;
                Model(root,"shower","Framed glass shower enclosure",new Vector3(4.05f,h+.19f,40.95f),new Vector3(1.4f,2.3f,1.5f),180);
                Model(root,"rainfall","Rainfall shower and arm",new Vector3(4.05f,h+1.75f,41.5f),new Vector3(.55f,.65f,.55f),180);
            }
            Model(root,"towel_rail","Heated nickel towel rail",second?new Vector3(11.7f,h+.65f,35f):new Vector3(11.7f,h+.65f,36.7f),new Vector3(.13f,1.1f,.65f),-90);
            if(PrefabUtility.SaveAsPrefabAsset(go,path)==null)throw new InvalidOperationException("Could not save suite");
        }
        finally{UnityEngine.Object.DestroyImmediate(go);}
    }
    private static void BuildPool()
    {
        string path=Folder+"RoofPool.prefab";if(File.Exists(path))return;
        var go=new GameObject("RoofPool");var root=go.transform;
        try
        {
            Box(root,"Deep tiled pool floor",new Vector3(-19,SaCalaPoolSurface.BottomHeight-.05f,.6f),new Vector3(5.4f,.1f,7),basin);
            foreach(float x in new[]{-21.72f,-16.28f})Box(root,"Deep pool side wall",new Vector3(x,6.72f,.6f),new Vector3(.07f,1.15f,7.05f),basin);
            foreach(float z in new[]{-2.93f,4.13f})Box(root,"Deep pool end wall",new Vector3(-19,6.72f,z),new Vector3(5.45f,1.15f,.07f),basin);
            var mesh=new Mesh{name="Pool water wave grid"};const int nx=32,nz=40;var v=new Vector3[(nx+1)*(nz+1)];var uv=new Vector2[v.Length];var tri=new int[nx*nz*6];
            for(int z=0;z<=nz;z++)for(int x=0;x<=nx;x++)
            {
                int i=z*(nx+1)+x;v[i]=new Vector3((x/(float)nx-.5f)*5.4f,0,(z/(float)nz-.5f)*7);uv[i]=new Vector2(x/(float)nx,z/(float)nz);
                if(x==nx || z==nz)continue;int p=(z*nx+x)*6;tri[p]=i;tri[p+1]=i+nx+1;tri[p+2]=i+1;tri[p+3]=i+1;tri[p+4]=i+nx+1;tri[p+5]=i+nx+2;
            }
            mesh.vertices=v;mesh.uv=uv;mesh.triangles=tri;mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,Folder+"Pool surface.asset");
            var surface=Group(root,"Water surface",new Vector3(-19,SaCalaPoolSurface.SurfaceHeight,.6f));surface.gameObject.layer=4;surface.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=surface.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=water;renderer.shadowCastingMode=ShadowCastingMode.Off;
            var probe=Group(root,"Pool surroundings reflection",new Vector3(-19,8.2f,.6f)).gameObject.AddComponent<ReflectionProbe>();probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;probe.resolution=128;probe.size=new Vector3(7,5,9);probe.boxProjection=true;probe.importance=18;probe.cullingMask=~(1<<4);probe.nearClipPlane=.1f;probe.farClipPlane=45;
            PrefabUtility.SaveAsPrefabAsset(go,path);
        }
        finally{UnityEngine.Object.DestroyImmediate(go);}
    }
    public static void Build()
    {Run();NeonGltfColorSpaceGuard.Validate();NeonVillaSevenBayBuild.Run();}
    private static void UpgradeBlueWater()
    {
        var existingPool=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"RoofPool.prefab");
        if(existingPool!=null && existingPool.transform.Find("Internet water asset v2")!=null)return;
        const string path=Folder+"Blue pool water.mat";
        var shader=Shader.Find("UberStylizedWater");if(shader==null)throw new InvalidOperationException("Imported Unity-6 water shader unavailable");
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(m==null)
        {
            m=new Material(shader){name="Blue pool water"};
            // Keep the tiled basin visible through the blue absorption tint.
            m.SetColor("_Color_Shallow",new Color(.035f,.50f,.85f,.08f));m.SetColor("_Color_Deep",new Color(.009f,.205f,.45f,.24f));
            m.SetFloat("_Water_Depth",1.3f);m.SetFloat("_WorldSpaceDepth",1);m.SetFloat("_ShoreFade",0);
            m.SetFloat("_Enable_SurfaceFoam",0);m.SetFloat("_Enable_Intersection",0);
            m.EnableKeyword("_ENABLENORMAL");m.SetFloat("_ENABLENORMAL",1);m.SetTexture("_Normal_Map",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ThirdParty/PoolWater/Textures/Normal 1.png"));m.SetFloat("_Normal_Strength",.115f);m.SetFloat("_Normal_Scale",2.6f);m.SetFloat("_Normal_Pan",.027f);
            m.EnableKeyword("_ENABLEWAVE");m.SetFloat("_ENABLEWAVE",1);m.SetFloat("_1st_Wave_Height",.009f);m.SetFloat("_2nd_Wave_Height",.006f);
            m.EnableKeyword("_ENABLECAUSTICS");m.SetFloat("_ENABLECAUSTICS",1);m.SetTexture("_Caustics_Map",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ThirdParty/PoolWater/Textures/Caustic 1.png"));m.SetFloat("_Caustics_Strength",.24f);m.SetFloat("_Caustics_Scale",1.4f);m.SetFloat("_Caustics_Depth",-1.2f);
            m.EnableKeyword("_ENABLEREFRACTION");m.SetFloat("_ENABLEREFRACTION",1);m.SetFloat("_Refraction_Strength",.027f);
            m.SetFloat("_Reflection_Strength",.18f);m.SetFloat("_Reflection_Fresnel",5);m.SetFloat("_Specular_Size",.35f);m.SetFloat("_Specular_Spread",.55f);m.SetFloat("_Specular_Hardness",.1f);
            AssetDatabase.CreateAsset(m,path);
        }
        basin.SetColor("_Tint",new Color(.22f,.56f,.73f));EditorUtility.SetDirty(basin);
        var root=PrefabUtility.LoadPrefabContents(Folder+"RoofPool.prefab");
        try
        {
            var surface=root.transform.Find("Water surface");surface.GetComponent<Renderer>().sharedMaterial=m;
            var mesh=surface.GetComponent<MeshFilter>().sharedMesh;
            if(mesh.tangents.Length!=mesh.vertexCount){var tangents=new Vector4[mesh.vertexCount];for(int i=0;i<tangents.Length;i++)tangents[i]=new Vector4(1,0,0,-1);mesh.tangents=tangents;EditorUtility.SetDirty(mesh);}
            Group(root.transform,"Internet water asset v2",Vector3.zero);
            PrefabUtility.SaveAsPrefabAsset(root,Folder+"RoofPool.prefab");
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
}
#endif
