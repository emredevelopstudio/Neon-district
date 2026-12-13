#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class NeonVillaLuxuryAuthoring
{
    private const string Folder="Assets/Resources/VillaLuxury/";
    private static Material oak,marble,basalt,red,bronze,black,glow,linen;
    [MenuItem("Neon District/Villa/Create missing luxury overlays")]
    public static void Run()
    {
        AssetDatabase.Refresh();
        foreach(string image in Directory.GetFiles(Folder,"*.jpg",SearchOption.AllDirectories))
        {
            string path=image.Replace('\\','/');var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            if(importer!=null && (path.Contains("_nor_gl_") || path.Contains("_arm_") || path.Contains("_rough_")))
            {importer.sRGBTexture=false;if(path.Contains("/textures/"))importer.textureType=TextureImporterType.Default;importer.SaveAndReimport();}
        }
        foreach(string model in Directory.GetFiles(Folder,"*.gltf",SearchOption.AllDirectories))AssetDatabase.ImportAsset(model.Replace('\\','/'),ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
        oak=Surface("Oak","wood_floor",new Color(.93f,.9f,.84f),.32f);
        marble=Surface("Marble","marble_01",new Color(.92f,.9f,.86f),.58f);
        basalt=Clone("Basalt",AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/SaCalaGarageFloor.mat"),new Color(.35f,.39f,.4f),.64f);
        red=Clone("Oxblood plaster",AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/VillaPremiumAssets/VillaFacadeStucco.mat"),new Color(.31f,.045f,.037f),.22f);
        bronze=Solid("Champagne bronze",new Color(.48f,.37f,.22f),.64f,.72f);black=Solid("Graphite",new Color(.035f,.043f,.05f),.42f,.4f);
        linen=Surface("Woven ivory","fabric_pattern_07",new Color(.92f,.89f,.82f),.12f);
        // Use the scan's fine woven relief with a plain ivory upholstery finish.
        // Its red printed albedo belongs to a different furnishing style.
        linen.SetTexture("_BaseMap",null);linen.SetColor("_BaseColor",new Color(.79f,.74f,.65f));linen.SetTextureScale("_BumpMap",new Vector2(8,8));linen.SetFloat("_BumpScale",.12f);EditorUtility.SetDirty(linen);
        glow=Solid("Warm diffuser",new Color(1f,.83f,.59f),.25f,0);glow.EnableKeyword("_EMISSION");glow.SetColor("_EmissionColor",new Color(1f,.7f,.38f)*1.4f);
        Build(false);Build(true);UpgradeFacade(false);UpgradeFacade(true);CorrectUpholstery(false);CorrectUpholstery(true);ClearTerminalApproach();AssetDatabase.SaveAssets();Debug.Log("VILLA LUXURY AUTHORING PASS: two editable overlays, four terminals, licensed furniture and 2K PBR finishes.");
    }
    private static Material Solid(string name,Color color,float smooth,float metal)
    {
        string path=Folder+name+".mat";var old=AssetDatabase.LoadAssetAtPath<Material>(path);if(old!=null)return old;
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name};m.SetColor("_BaseColor",color);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metal);AssetDatabase.CreateAsset(m,path);return m;
    }
    private static Material Clone(string name,Material source,Color color,float smooth)
    {
        string path=Folder+name+".mat";var old=AssetDatabase.LoadAssetAtPath<Material>(path);if(old!=null)return old;
        if(source==null)throw new InvalidOperationException("Missing material template "+name);
        var m=new Material(source){name=name};m.SetColor("_BaseColor",color);m.SetFloat("_Smoothness",smooth);AssetDatabase.CreateAsset(m,path);return m;
    }
    private static Material Surface(string name,string id,Color color,float smooth)
    {
        string path=Folder+name+".mat";var old=AssetDatabase.LoadAssetAtPath<Material>(path);if(old!=null)return old;
        var m=Solid(name,color,smooth,0);
        string maps=Folder+id+"/"+id;
        var diffuse=AssetDatabase.LoadAssetAtPath<Texture2D>(maps+"_diff_2k.jpg");
        string normalPath=maps+"_nor_gl_2k.jpg";var importer=(TextureImporter)AssetImporter.GetAtPath(normalPath);
        if(importer==null || diffuse==null)throw new InvalidOperationException("Missing PBR inputs "+id);
        importer.textureType=TextureImporterType.NormalMap;importer.sRGBTexture=false;importer.maxTextureSize=2048;importer.SaveAndReimport();
        m.SetTexture("_BaseMap",diffuse);m.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));m.SetFloat("_BumpScale",.35f);m.EnableKeyword("_NORMALMAP");
        string roughPath=maps+"_rough_2k.jpg";
        if(File.Exists(roughPath))
        {
            var image=new Texture2D(2,2,TextureFormat.RGBA32,false,true);image.LoadImage(File.ReadAllBytes(roughPath));var pixels=image.GetPixels32();
            for(int i=0;i<pixels.Length;i++)pixels[i]=new Color32(0,0,0,(byte)(255-pixels[i].r));
            image.SetPixels32(pixels);image.Apply();string packedPath=Folder+name+" smoothness.png";File.WriteAllBytes(packedPath,image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);AssetDatabase.ImportAsset(packedPath);
            var packedImporter=(TextureImporter)AssetImporter.GetAtPath(packedPath);packedImporter.sRGBTexture=false;packedImporter.maxTextureSize=2048;packedImporter.SaveAndReimport();
            m.SetTexture("_MetallicGlossMap",AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath));m.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        EditorUtility.SetDirty(m);return m;
    }
    private static Transform Group(Transform parent,string name,Vector3 pos,Quaternion rotation)
    {var t=new GameObject(name).transform;t.SetParent(parent,false);t.localPosition=pos;t.localRotation=rotation;return t;}
    private static GameObject Box(Transform parent,string name,Vector3 pos,Vector3 size,Material material)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=pos;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=material;UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());return go;
    }
    private static void Model(Transform parent,string resource,string name,Vector3 pos,Vector3 size,float yaw)
    {
        var source=Resources.Load<GameObject>(resource);if(source==null)throw new InvalidOperationException("Missing furniture "+resource);
        var go=(GameObject)PrefabUtility.InstantiatePrefab(source);go.name=name;go.transform.SetParent(parent,false);go.transform.localRotation=Quaternion.Euler(0,yaw,0);
        foreach(var collider in go.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(collider);
        var renderers=go.GetComponentsInChildren<Renderer>();if(renderers.Length==0)throw new InvalidOperationException("No furniture renderers "+name);
        Bounds b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);
        float scale=Mathf.Min(size.x/b.size.x,Mathf.Min(size.y/b.size.y,size.z/b.size.z));go.transform.localScale*=scale;
        b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);
        go.transform.position+=new Vector3(pos.x-b.center.x,pos.y-b.min.y,pos.z-b.center.z);
    }
    private static void Spot(Transform root,Vector3 pos,float range,float intensity,float angle=80)
    {
        var t=Group(root,"Warm architectural spot",pos,Quaternion.Euler(90,0,0));var light=t.gameObject.AddComponent<Light>();light.type=LightType.Spot;light.range=range;light.intensity=intensity;light.spotAngle=angle;light.innerSpotAngle=angle*.65f;light.color=new Color(1f,.86f,.69f);light.shadows=LightShadows.None;
    }
    private static void Board(Transform root,Vector3 pos,float yaw)
    {
        var t=Group(root,"Bestenlisten Tablet",pos,Quaternion.Euler(0,yaw,0));t.gameObject.AddComponent<NeonLeaderboardTablet>();
        Box(t,"Rounded surround",Vector3.zero,new Vector3(1.3f,.84f,.075f),bronze);
        Box(t,"Graphite bezel",new Vector3(0,0,-.042f),new Vector3(1.26f,.8f,.03f),black);
        Box(t,"Glass screen",new Vector3(0,0,-.062f),new Vector3(1.16f,.69f,.018f),black);
        Box(t,"Status light",new Vector3(.49f,-.31f,-.075f),new Vector3(.04f,.008f,.008f),glow);
        var text=Group(t,"Display typography",new Vector3(0,.05f,-.08f),Quaternion.identity).gameObject.AddComponent<TextMesh>();text.text="BESTENLISTEN\n\nSTRECKEN / FAHRER / ZEITEN";text.fontSize=64;text.characterSize=.014f;text.anchor=TextAnchor.MiddleCenter;text.alignment=TextAlignment.Center;text.color=new Color(.83f,.87f,.82f);
    }
    private static void Art(Transform root,Vector3 pos,float yaw)
    {
        var t=Group(root,"Sculptural stone triptych",pos,Quaternion.Euler(0,yaw,0));
        for(int i=0;i<3;i++)
        {
            float x=(i-1)*1.25f;Box(t,"Bronze floating frame",new Vector3(x,0,0),new Vector3(1.12f,2.1f,.09f),bronze);
            Box(t,"Honed marble artwork",new Vector3(x,0,-.06f),new Vector3(1.04f,2.02f,.055f),marble);
            var disc=GameObject.CreatePrimitive(PrimitiveType.Cylinder);disc.name="Bas relief bronze arc";disc.transform.SetParent(t,false);disc.transform.localPosition=new Vector3(x,.25f*(i-1),-.105f);disc.transform.localRotation=Quaternion.Euler(90,0,0);disc.transform.localScale=new Vector3(.65f,.025f,.65f);disc.GetComponent<Renderer>().sharedMaterial=i==1?black:bronze;UnityEngine.Object.DestroyImmediate(disc.GetComponent<Collider>());
        }
    }
    private static void Probe(Transform root,Vector3 pos,Vector3 size)
    {
        var probe=Group(root,"Bounded interior reflections",pos,Quaternion.identity).gameObject.AddComponent<ReflectionProbe>();probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;probe.size=size;probe.boxProjection=true;probe.resolution=128;probe.importance=14;probe.nearClipPlane=.12f;probe.farClipPlane=40;probe.hdr=true;
    }
    private static void Build(bool second)
    {
        string name=second?"MeditationLuxury":"FirstVillaLuxury",path=Folder+name+".prefab";
        if(File.Exists(path)){Debug.Log("Preserving authored overlay: "+path);return;}
        var go=new GameObject(name);var root=go.transform;
        try
        {
            var finish=go.AddComponent<NeonVillaLuxuryFinish>();finish.meditation=second;finish.oak=oak;finish.marble=marble;finish.basalt=basalt;finish.redPlaster=red;
            float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
            Model(root,"SaCalaLounge/sa_cala_sofa","CC0 sculpted lounge sofa",second?new Vector3(-5.3f,h+.05f,29.3f):new Vector3(-7.2f,h+.05f,27),new Vector3(second?4:4.9f,1.18f,1.4f),180);
            var sofa=root.Find("CC0 sculpted lounge sofa");
            foreach(var renderer in sofa.GetComponentsInChildren<Renderer>(true))
            {
                var materials=renderer.sharedMaterials;
                for(int i=0;i<materials.Length;i++)if(materials[i]!=null && materials[i].name.IndexOf("fabricBlue",StringComparison.OrdinalIgnoreCase)>=0)materials[i]=linen;
                renderer.sharedMaterials=materials;
            }
            Art(root,second?new Vector3(5.9f,h+2.8f,32.65f):new Vector3(-6.4f,h+2.8f,31.68f),0);
            Board(root,second?new Vector3(-11.75f,h+1.55f,25.1f):new Vector3(4.8f,h+1.55f,31.65f),second?-90:0);
            Board(root,second?new Vector3(-15.72f,1.55f,10.5f):new Vector3(10.5f,1.55f,13.55f),second?-90:0);
            // Continuous recessed coves, downlights and warm wall illumination.
            foreach(float side in new[]{-1f,1f})
            {
                Box(root,"Living cove bronze reveal",new Vector3(side*10.9f,h+(second?6.8f:5.12f),24),new Vector3(.12f,.1f,14),bronze);
                Box(root,"Living indirect diffuser",new Vector3(side*10.85f,h+(second?6.75f:5.08f),24),new Vector3(.045f,.045f,14),glow);
                Box(root,"Garage ceiling reveal",new Vector3(side*12.7f,5.22f,0),new Vector3(.14f,.09f,24),black);
                Box(root,"Garage soft linear light",new Vector3(side*12.7f,5.16f,0),new Vector3(.055f,.035f,24),glow);
                for(int j=0;j<3;j++)
                {
                    float z=-9+j*9;Spot(root,new Vector3(side*11,4.95f,z),7,2.5f,95);
                    var sconce=Group(root,"Exterior bronze wall luminaire",new Vector3(side*10.3f,2.7f,-14.25f),Quaternion.identity);
                    if(j==0){Box(sconce,"Bronze fixture",Vector3.zero,new Vector3(.14f,.6f,.14f),bronze);Box(sconce,"Opal diffuser",new Vector3(0,0,-.085f),new Vector3(.09f,.47f,.035f),glow);}
                }
                Spot(root,new Vector3(side*7,h+4.65f,28.8f),7,2.2f,90);
            }
            foreach(float x in new[]{-7f,7f})
            {
                Box(root,"Private bedroom wall panel",new Vector3(x,h+1.7f,second?40.75f:41.74f),new Vector3(5.6f,2.8f,.06f),x<0?oak:marble);
                Box(root,"Private wall light",new Vector3(x,h+3.1f,second?40.67f:41.65f),new Vector3(4.8f,.035f,.04f),glow);
                Spot(root,new Vector3(x,h+3.4f,38),6,1.5f,90);
            }
            Probe(root,new Vector3(0,2.7f,0),new Vector3(31.5f,6.8f,27.5f));
            Probe(root,new Vector3(0,h+2.4f,24),new Vector3(23.5f,5.2f,17.5f));
            if(PrefabUtility.SaveAsPrefabAsset(go,path)==null)throw new InvalidOperationException("Cannot save "+path);
        }
        finally{UnityEngine.Object.DestroyImmediate(go);}
    }
    private static void UpgradeFacade(bool second)
    {
        string path=Folder+(second?"MeditationLuxury":"FirstVillaLuxury")+".prefab";
        var go=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(go.transform.Find("Entrance landscaping")!=null)return;
            var root=Group(go.transform,"Entrance landscaping",Vector3.zero,Quaternion.identity);
            Box(root,"Continuous bronze roof edge",new Vector3(0,5.28f,-14.28f),new Vector3(31.2f,.11f,.09f),bronze);
            Box(root,"Recessed entrance light",new Vector3(0,5.18f,-14.28f),new Vector3(30.5f,.035f,.04f),glow);
            foreach(float side in new[]{-1f,1f})
            {
                var planter=Box(root,"Basalt entrance planter",new Vector3(side*12.5f,.3f,-15.15f),new Vector3(1.5f,.55f,.85f),basalt);
                planter.AddComponent<BoxCollider>();
                Box(root,"Planter bronze lip",new Vector3(side*12.5f,.59f,-15.15f),new Vector3(1.54f,.035f,.89f),bronze);
                Model(root,"SaCalaRoomDetails/potted_plant_02/potted_plant_02_1k","CC0 entrance planting",new Vector3(side*12.5f,.6f,-15.15f),new Vector3(.95f,1.6f,.7f),0);
            }
            PrefabUtility.SaveAsPrefabAsset(go,path);
        }
        finally{PrefabUtility.UnloadPrefabContents(go);}
    }
    private static void CorrectUpholstery(bool second)
    {
        string path=Folder+(second?"MeditationLuxury":"FirstVillaLuxury")+".prefab";var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Upholstery finish v2")!=null)return;
            var sofa=root.transform.Find("CC0 sculpted lounge sofa");
            var source=Resources.Load<GameObject>("SaCalaLounge/sa_cala_sofa");
            var originals=source.GetComponentsInChildren<Renderer>(true);var targets=sofa.GetComponentsInChildren<Renderer>(true);
            if(originals.Length!=targets.Length)throw new InvalidOperationException("Sofa renderer hierarchy changed");
            for(int i=0;i<targets.Length;i++)
            {
                var mats=originals[i].sharedMaterials;
                for(int j=0;j<mats.Length;j++)if(mats[j]!=null && mats[j].name.IndexOf("fabricBlue",StringComparison.OrdinalIgnoreCase)>=0)mats[j]=linen;
                targets[i].sharedMaterials=mats;
            }
            Group(root.transform,"Upholstery finish v2",Vector3.zero,Quaternion.identity);PrefabUtility.SaveAsPrefabAsset(root,path);
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    private static void ClearTerminalApproach()
    {
        string path=Folder+"FirstVillaLuxury.prefab";var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Terminal clearance v2")!=null)return;
            foreach(var board in root.GetComponentsInChildren<NeonLeaderboardTablet>(true))if(board.transform.localPosition.y>5)
            {board.transform.localPosition=new Vector3(4.8f,VillaInteriorEnvironment.HouseElevation+1.55f,31.65f);board.transform.localRotation=Quaternion.identity;}
            Group(root.transform,"Terminal clearance v2",Vector3.zero,Quaternion.identity);PrefabUtility.SaveAsPrefabAsset(root,path);
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
}
#endif
