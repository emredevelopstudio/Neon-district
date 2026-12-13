using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Second property: an original, editable interpretation of TDU2's aquarium
// house. All dimensions below are local metres; no save or ownership data lives here.
[DisallowMultipleComponent]
public sealed class NeonMeditationVilla : MonoBehaviour
{
    public const string PropertyId = "meditation";
    public static readonly Vector3 OriginalOrigin = new Vector3(145f, 0f, 70f);
    public static Vector3 Origin => NeonExactPoiLayout.Meditation(OriginalOrigin);
    public static readonly Quaternion Rotation = Quaternion.Euler(0f, 90f, 0f);
    public const float HouseFloor = 5.6f;
    public const int GarageBayCount = 10;
    public static readonly Vector3 SeventhBayLocalPosition = new Vector3(-3.6f, .04f, 8.95f);
    public const float SeventhBayLocalYaw = 12f;
    public static readonly Vector3 EighthBayLocalPosition = new Vector3(12.05f, .04f, 8.60f);
    public const float EighthBayLocalYaw = 22f;
    // 2026-12-04: bays nine and ten, as in Sa Cala. The saved prefab holds anchors one to eight;
    // ParkingPlaces/ParkingRotations take the remaining bays from these tables.
    public static readonly Vector3 NinthBayLocalPosition = new Vector3(4.2f, .04f, 10.3f);
    public const float NinthBayLocalYaw = -8f;
    public static readonly Vector3 TenthBayLocalPosition = new Vector3(-12.0f, .04f, -10.4f);
    public const float TenthBayLocalYaw = 62f;
    private static readonly Vector3[] LocalBays = {
        new Vector3(-7.7f,.04f,4f), new Vector3(-11.7f,.04f,-3.3f),
        new Vector3(-5.3f,.04f,-8.9f), new Vector3(2.4f,.04f,-6.9f),
        new Vector3(10.4f,.04f,-4f), new Vector3(8.2f,.04f,3.7f), SeventhBayLocalPosition, EighthBayLocalPosition,
        NinthBayLocalPosition, TenthBayLocalPosition
    };
    private static readonly float[] BayAngles = { -32f,72f,33f,-28f,-65f,-34f,SeventhBayLocalYaw,EighthBayLocalYaw,NinthBayLocalYaw,TenthBayLocalYaw };
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Transform> parkingAnchors = new List<Transform>();
    private Transform gate;
    private BoxCollider gateCollider;
    private bool gateRequested;
    private readonly List<Transform> aquariumFish = new List<Transform>();
    private readonly List<Vector3> fishOrigins = new List<Vector3>();
    public Collider GarageFloor { get; private set; }
    public Vector3 GarageEntry => Point(new Vector3(0f,.8f,0f));
    public Vector3 HouseSpawn => Point(new Vector3(-9.8f,HouseFloor+.07f,25.1f));
    public Vector3 ExitPosition => Point(new Vector3(0f,.8f,-21f));
    public Quaternion ExitRotation => Rotation * Quaternion.Euler(0f,180f,0f);
    public bool GateOpen => gate != null && gate.localPosition.y >= 3.19f;
    public static Vector3 Point(Vector3 local) => Origin + Rotation * local;
    public static Vector3 Local(Vector3 world) => Quaternion.Inverse(Rotation) * (world-Origin);
    // Old saved poses on the removed aquarium gallery/extra stair return to
    // the supported living-room floor. The garage stair at x=-10 is retained.
    public static Vector3 ResolveRemovedGalleryPose(Vector3 world)
    {
        Vector3 p=Local(world);
        return p.x>2f && p.x<12.3f && p.z>13.5f && p.z<27.3f && p.y>HouseFloor+.45f && p.y<HouseFloor+5.8f
            ? Point(new Vector3(-9.8f,HouseFloor+.07f,25.1f)) : world;
    }
    public static bool Contains(Vector3 world)
    {
        Vector3 p=Local(world);
        return p.x>-16.5f && p.x<16.5f && p.z>-14.5f && p.z<41.5f && p.y>-.5f && p.y<13f;
    }
    // 2026-12-04: every mode uses the same ten staggered bays (also developer mode, which used to line up
    // eighteen cars in two straight rows). Cars beyond ten stay in the villa's storage list.
    public Vector3[] ParkingPlaces
    {
        get
        {
            var result=new Vector3[LocalBays.Length]; for(int i=0;i<result.Length;i++) result[i]=i < parkingAnchors.Count ? parkingAnchors[i].position : Point(LocalBays[i]); return result;
        }
    }
    public Quaternion[] ParkingRotations
    {
        get
        {
            var result=new Quaternion[BayAngles.Length]; for(int i=0;i<result.Length;i++) result[i]=i < parkingAnchors.Count ? parkingAnchors[i].rotation : Rotation*Quaternion.Euler(0f,BayAngles[i],0f); return result;
        }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Subscribe() { SceneManager.sceneLoaded-=SceneLoaded; SceneManager.sceneLoaded+=SceneLoaded; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install() { SceneLoaded(SceneManager.GetActiveScene(),LoadSceneMode.Single); }
    private static void SceneLoaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity")return;
        foreach(var root in scene.GetRootGameObjects()) if(root.GetComponentInChildren<NeonMeditationVilla>(true)!=null)return;
        var authored=Resources.Load<GameObject>("MeditationVillaV2/MeditationVilla");
        if(authored!=null)
        {
            var instance=Instantiate(authored);instance.name="Meditation Villa - aquarium residence";
            SceneManager.MoveGameObjectToScene(instance,scene);return;
        }
        var owner=new GameObject("Meditation Villa - aquarium residence");
        SceneManager.MoveGameObjectToScene(owner,scene); owner.AddComponent<NeonMeditationVilla>();
    }
    private Material Mat(string label,Color color,float smooth=.3f,float metal=0f,string texture=null)
    {
        var shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat=new Material(shader){name="Meditation "+label,color=color};
        if(mat.HasProperty("_Smoothness"))mat.SetFloat("_Smoothness",smooth);
        if(mat.HasProperty("_Metallic"))mat.SetFloat("_Metallic",metal);
        if(texture!=null){var tex=Resources.Load<Texture2D>(texture);if(tex!=null)mat.mainTexture=tex;}
        materials.Add(mat);return mat;
    }
    private GameObject Box(string name,Vector3 p,Vector3 size,Material material,bool solid=true)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;
        go.transform.SetParent(transform,false);go.transform.localPosition=p;go.transform.localScale=size;
        go.GetComponent<Renderer>().sharedMaterial=material;
        if(!solid)Destroy(go.GetComponent<Collider>());
        return go;
    }
    private void BayDownlight(int index)
    {
        string name = "Collection bay " + index + " downward light";
        if (transform.Find(name) != null) return;
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(LocalBays[index].x, 4.55f, LocalBays[index].z);
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var light = go.AddComponent<Light>();
        light.type = LightType.Spot; light.color = new Color(1f, .89f, .77f);
        light.intensity = 2.5f; light.range = 7f; light.spotAngle = 85f; light.innerSpotAngle = 55f;
        light.shadows = LightShadows.None;
    }
    private void Awake()
    {
        transform.SetPositionAndRotation(Origin,Rotation);
        bool furnished = transform.childCount > 0;
        NeonPropertyBroker.Install(transform);
        // 2026-12-04: CC0 furnishing layer (bundle neonvillen) on the house floor.
        NeonVillaEinrichtung.Mount(transform, "Stadtblick", new Vector3(0f, HouseFloor, 0f));
        // 2026-12-04: the completion prefab lights bays one to six from above; bays seven to ten get the same downlight.
        if (Application.isPlaying) for (int i = 6; i < LocalBays.Length; i++) BayDownlight(i);
        // A saved prefab is authoritative. Never regenerate over the user's
        // authored architecture, furniture or colliders on subsequent starts.
        if(furnished)
        {
            var floor=transform.Find("Meditation garage floor");
            GarageFloor=floor!=null?floor.GetComponent<Collider>():null;
            gate=transform.Find("Meditation garage gate");
            gateCollider=gate!=null?gate.GetComponentInChildren<BoxCollider>():null;
            gateRequested=gate!=null && gate.localPosition.y>1f;
            var anchors=transform.Find("Parking anchors");
            if(anchors!=null)foreach(Transform anchor in anchors)parkingAnchors.Add(anchor);
            foreach(Transform child in transform)
                if(child.name=="Aquarium fish"){aquariumFish.Add(child);fishOrigins.Add(child.localPosition);}
            return;
        }
        var bayGroup=new GameObject("Parking anchors").transform;bayGroup.SetParent(transform,false);
        for(int i=0;i<LocalBays.Length;i++)
        {
            var anchor=new GameObject("Stellplatz "+(i+1)).transform;anchor.SetParent(bayGroup,false);
            anchor.localPosition=LocalBays[i];anchor.localRotation=Quaternion.Euler(0f,BayAngles[i],0f);parkingAnchors.Add(anchor);
        }
        var wall=Mat("warm plaster",new Color(.91f,.89f,.84f),.18f,0f,"VillaPremiumAssets/white_stucco/white_stucco_diff_1k");
        var concrete=Mat("polished basalt",new Color(.46f,.48f,.48f),.72f);
        var floorTemplate=Resources.Load<Material>("SaCalaGarageFloor");
        if(floorTemplate!=null)
        {
            var finishedFloor=new Material(floorTemplate){name="Meditation honed stone floor",color=new Color(.72f,.74f,.73f)};
            finishedFloor.mainTextureScale=new Vector2(16f,14f);if(finishedFloor.HasProperty("_BumpMap"))finishedFloor.SetTextureScale("_BumpMap",new Vector2(16f,14f));
            if(finishedFloor.HasProperty("_Smoothness"))finishedFloor.SetFloat("_Smoothness",.76f);
            materials.Add(finishedFloor);concrete=finishedFloor;
        }
        var white=Mat("ceiling",new Color(.88f,.86f,.81f),.18f);
        var wood=Mat("warm oak",new Color(.73f,.65f,.54f),.32f,0f,"VillaPremiumAssets/exterior_wall_cladding_02/exterior_wall_cladding_02_diff_1k");
        var metal=Mat("dark metal",new Color(.09f,.12f,.13f),.52f,.65f);
        var glass=Mat("aquarium water",new Color(.035f,.40f,.48f,.32f),.9f,.05f);
        if(glass.HasProperty("_Surface"))glass.SetFloat("_Surface",1f);
        glass.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        glass.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        glass.SetInt("_ZWrite",0);glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");glass.renderQueue=3000;
        var clearGlass=Mat("window glass",new Color(.68f,.86f,.90f,.16f),.92f,.05f);
        if(clearGlass.HasProperty("_Surface"))clearGlass.SetFloat("_Surface",1f);
        clearGlass.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);clearGlass.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        clearGlass.SetInt("_ZWrite",0);clearGlass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");clearGlass.renderQueue=3000;
        var glow=Mat("warm diffuser",new Color(.95f,.76f,.48f),.3f);
        var sand=Mat("tank sand",new Color(.68f,.64f,.48f),.25f);
        GarageFloor=Box("Meditation garage floor",new Vector3(0,-.04f,0),new Vector3(32,.16f,28),concrete).GetComponent<Collider>();
        // A genuine framed skylight opens the showroom toward the sky;
        // glass remains collision-safe and the surrounding roof is continuous.
        Box("Meditation ceiling left",new Vector3(-11f,5.4f,0),new Vector3(10.2f,.2f,28.2f),white);
        Box("Meditation ceiling right",new Vector3(11f,5.4f,0),new Vector3(10.2f,.2f,28.2f),white);
        Box("Meditation ceiling front",new Vector3(0,5.4f,-11f),new Vector3(12,.2f,6.2f),white);
        Box("Meditation ceiling rear",new Vector3(0,5.4f,11f),new Vector3(12,.2f,6.2f),white);
        Box("Meditation skylight",new Vector3(0,5.42f,0),new Vector3(12,.10f,16),clearGlass);
        foreach(float x in new[]{-6f,-3f,0f,3f,6f})
            Box("Meditation skylight frame",new Vector3(x,5.31f,0),new Vector3(.10f,.15f,16),metal,false);
        foreach(float z in new[]{-8f,-4f,0f,4f,8f})
            Box("Meditation skylight crossbar",new Vector3(0,5.31f,z),new Vector3(12,.15f,.10f),metal,false);
        Box("Meditation garage left wall",new Vector3(-16f,2.7f,0),new Vector3(.3f,5.4f,28),wall);
        Box("Meditation garage right wall",new Vector3(16f,2.7f,0),new Vector3(.3f,5.4f,28),wall);
        Box("Meditation entrance left",new Vector3(-10f,2.7f,-14),new Vector3(12,5.4f,.3f),wall);
        Box("Meditation entrance right",new Vector3(10f,2.7f,-14),new Vector3(12,5.4f,.3f),wall);
        Box("Meditation entrance lintel",new Vector3(0,4.8f,-14),new Vector3(8,1.2f,.3f),wall);
        Box("Meditation rear left",new Vector3(-13.65f,2.7f,14),new Vector3(4.7f,5.4f,.3f),wall);
        Box("Meditation rear centre",new Vector3(-6.5f,2.7f,14),new Vector3(4.4f,5.4f,.3f),wall);
        Box("Meditation rear right",new Vector3(10.15f,2.7f,14),new Vector3(11.7f,5.4f,.3f),wall);
        Box("Meditation stair lintel",new Vector3(-10f,4f,14),new Vector3(2.6f,2.8f,.3f),wall);
        gate=new GameObject("Meditation garage gate").transform; gate.SetParent(transform,false);gate.localPosition=new Vector3(0,0,-14.06f);
        var leaf=GameObject.CreatePrimitive(PrimitiveType.Cube);leaf.name="Meditation gate leaf";leaf.transform.SetParent(gate,false);
        leaf.transform.localPosition=new Vector3(0,1.45f,0);leaf.transform.localScale=new Vector3(7.8f,2.9f,.15f);leaf.GetComponent<Renderer>().sharedMaterial=metal;
        gateCollider=leaf.GetComponent<BoxCollider>();
        gate.localPosition=new Vector3(0,0,-14.06f);gateRequested=false;
        Box("Meditation driveway",new Vector3(0,-.04f,-26),new Vector3(7.8f,.12f,30),concrete);
        Box("Meditation house floor west",new Vector3(-11.65f,HouseFloor-.1f,18.5f),new Vector3(.7f,.2f,9),wood);
        Box("Meditation house floor main",new Vector3(1.53f,HouseFloor-.1f,18.5f),new Vector3(20.94f,.2f,9),wood);
        Box("Meditation house floor rear",new Vector3(0,HouseFloor-.1f,28),new Vector3(24,.2f,10),wood);
        Box("Meditation house left wall",new Vector3(-12,9.4f,23.5f),new Vector3(.25f,7.6f,19),wall);
        // Real glazed city-facing wall: opaque piers and glass have separate
        // local colliders, so the view is open without a dangerous fall.
        Box("Meditation house right front pier",new Vector3(12,9.4f,15.8f),new Vector3(.25f,7.6f,3.6f),wall);
        Box("Meditation house right rear pier",new Vector3(12,9.4f,31.2f),new Vector3(.25f,7.6f,3.6f),wall);
        Box("Meditation window sill wall",new Vector3(12,6.05f,23.5f),new Vector3(.25f,.9f,11.8f),wall);
        Box("Meditation window upper wall",new Vector3(12,12.35f,23.5f),new Vector3(.25f,1.7f,11.8f),wall);
        Box("Meditation panoramic glazing",new Vector3(12,9.15f,23.5f),new Vector3(.08f,5.3f,11.8f),clearGlass);
        foreach(float z in new[]{17.6f,20.55f,23.5f,26.45f,29.4f})
            Box("Meditation window mullion",new Vector3(11.92f,9.15f,z),new Vector3(.12f,5.3f,.09f),metal,false);
        Box("Meditation house rear left",new Vector3(-6.7f,9.4f,33),new Vector3(10.6f,7.6f,.25f),wall);
        Box("Meditation house rear right",new Vector3(6.7f,9.4f,33),new Vector3(10.6f,7.6f,.25f),wall);
        Box("Meditation private hall lintel",new Vector3(0,10.7f,33),new Vector3(2.8f,5f,.25f),wall);
        Box("Meditation private floor",new Vector3(0,HouseFloor-.1f,37),new Vector3(24,.2f,8),wood);
        Box("Meditation private ceiling",new Vector3(0,9.65f,37),new Vector3(24,.2f,8),white);
        foreach(float side in new[]{-1f,1f})
        {
            Box("Meditation private side",new Vector3(side*12,7.6f,37),new Vector3(.25f,4f,8),wall);
            Box("Meditation private partition front",new Vector3(side*1.5f,7.6f,34.1f),new Vector3(.18f,4f,2.2f),wall);
            Box("Meditation private partition rear",new Vector3(side*1.5f,7.6f,39.9f),new Vector3(.18f,4f,2.2f),wall);
            Box("Meditation private doorway lintel",new Vector3(side*1.5f,9.0f,37),new Vector3(.18f,1.2f,3.6f),wall);
        }
        Box("Meditation private rear wall",new Vector3(0,7.6f,41),new Vector3(24,4f,.25f),wall);
        Box("Meditation house front left",new Vector3(-8.15f,9.4f,14),new Vector3(7.7f,7.6f,.25f),wall);
        Box("Meditation house front right",new Vector3(8.15f,9.4f,14),new Vector3(7.7f,7.6f,.25f),wall);
        Box("Meditation house ceiling",new Vector3(0,13.25f,23.5f),new Vector3(24.2f,.2f,19.2f),white);
        for(int i=0;i<28;i++)
        {
            float rise=HouseFloor/28f; float run=9f/28f;
            Box("Meditation stair tread "+(i+1),new Vector3(-10f,(i+.5f)*rise,14.15f+(i+.5f)*run),new Vector3(1.8f,rise,run+.01f),wood);
        }
        Box("Meditation stair side wall",new Vector3(-11.2f,2.8f,18.7f),new Vector3(.1f,5.6f,9.5f),wall);
        Box("Meditation stair handrail",new Vector3(-8.98f,3.4f,18.7f),new Vector3(.07f,.07f,9.3f),metal,false).transform.localRotation=Quaternion.Euler(32f,0,0);
        // Three-level aquarium: illuminated water column and frame are real
        // geometry visible from the vehicle gallery and both house levels.
        Box("Aquarium rear glazing",new Vector3(0,6.7f,15.2f),new Vector3(8.1f,12.4f,.10f),glass);
        var waterBack=Mat("aquarium deep water",new Color(.025f,.25f,.28f),.55f);
        if(waterBack.HasProperty("_EmissionColor")){waterBack.EnableKeyword("_EMISSION");waterBack.SetColor("_EmissionColor",new Color(.015f,.10f,.12f));}
        Box("Aquarium deep water",new Vector3(0,6.7f,14.25f),new Vector3(8f,12.4f,.08f),waterBack,false);
        Box("Aquarium front glazing",new Vector3(0,6.7f,13.32f),new Vector3(8f,12.4f,.08f),glass);
        Box("Aquarium sand",new Vector3(0,.6f,14.25f),new Vector3(7.9f,.3f,1.7f),sand,false);
        var fishWarm=Mat("reef fish amber",new Color(.95f,.48f,.15f),.48f);
        var fishCool=Mat("reef fish silver",new Color(.56f,.80f,.82f),.65f,.2f);
        var seaGreen=Mat("aquarium sea grass",new Color(.10f,.40f,.24f),.25f);
        var rock=Mat("aquarium reef stone",new Color(.46f,.43f,.33f),.22f);
        for(int i=0;i<24;i++)
        {
            float x=-3.3f+(i%6)*1.25f, y=1.4f+(i%4)*1.9f+(i%3)*.25f;
            float z=(i<12?13.78f:14.70f);
            var fish=new GameObject("Aquarium fish").transform;fish.SetParent(transform,false);fish.localPosition=new Vector3(x,y,z);
            var bodyPart=GameObject.CreatePrimitive(PrimitiveType.Sphere);bodyPart.name="Fish body";bodyPart.transform.SetParent(fish,false);
            bodyPart.transform.localScale=new Vector3(.48f,.22f,.13f);bodyPart.GetComponent<Renderer>().sharedMaterial=i%3==0?fishWarm:fishCool;Destroy(bodyPart.GetComponent<Collider>());
            var tail=GameObject.CreatePrimitive(PrimitiveType.Sphere);tail.name="Fish tail";tail.transform.SetParent(fish,false);
            tail.transform.localPosition=new Vector3(-.25f,0,0);tail.transform.localScale=new Vector3(.15f,.19f,.06f);
            tail.GetComponent<Renderer>().sharedMaterial=i%3==0?fishWarm:fishCool;Destroy(tail.GetComponent<Collider>());
            aquariumFish.Add(fish);fishOrigins.Add(fish.localPosition);
        }
        foreach(float z in new[]{13.72f,14.76f})for(int i=0;i<7;i++)
        {
            float x=-3.3f+i*1.1f;
            var reef=GameObject.CreatePrimitive(PrimitiveType.Sphere);reef.name="Aquarium reef stone";reef.transform.SetParent(transform,false);
            reef.transform.localPosition=new Vector3(x,.83f,z);reef.transform.localScale=new Vector3(.9f,.45f,.55f);
            reef.GetComponent<Renderer>().sharedMaterial=rock;Destroy(reef.GetComponent<Collider>());
            for(int j=0;j<3;j++)
            {
                var blade=GameObject.CreatePrimitive(PrimitiveType.Cylinder);blade.name="Aquarium sea grass";blade.transform.SetParent(transform,false);
                blade.transform.localPosition=new Vector3(x+(j-1)*.16f,1.35f,z);blade.transform.localScale=new Vector3(.045f,.48f,.045f);
                blade.transform.localRotation=Quaternion.Euler(0,0,(j-1)*13);blade.GetComponent<Renderer>().sharedMaterial=seaGreen;Destroy(blade.GetComponent<Collider>());
            }
        }
        var aquariumLight=new GameObject("Aquarium underwater lighting");aquariumLight.transform.SetParent(transform,false);
        aquariumLight.transform.localPosition=new Vector3(0,9.5f,13.1f);var blueLight=aquariumLight.AddComponent<Light>();
        blueLight.type=LightType.Point;blueLight.color=new Color(.24f,.70f,.85f);blueLight.range=12f;blueLight.intensity=4f;
        foreach(float x in new[]{-4.15f,4.15f})Box("Aquarium upright",new Vector3(x,6.7f,13.3f),new Vector3(.18f,13.0f,.25f),metal,false);
        foreach(float y in new[]{.25f,5.6f,13.15f})Box("Aquarium horizontal frame",new Vector3(0,y,13.3f),new Vector3(8.5f,.15f,.25f),metal,false);
        // Continuous soffits and timber fins give the large showroom a
        // residential scale without placing obstacles in the vehicle paths.
        foreach(float z in new[]{-11f,-5.5f,0f,5.5f,11f})
            Box("Gallery ceiling timber beam",new Vector3(0,5.22f,z),new Vector3(30.8f,.18f,.18f),wood,false);
        foreach(float side in new[]{-1f,1f})
        {
            Box("Gallery wood wainscot",new Vector3(side*15.79f,.62f,0),new Vector3(.06f,1.15f,27.5f),wood,false);
            Box("Gallery metal skirting",new Vector3(side*15.74f,.12f,0),new Vector3(.06f,.18f,27.5f),metal,false);
            foreach(float z in new[]{-10f,-5f,0f,5f,10f})Box("Gallery wall timber pilaster",new Vector3(side*15.72f,2.9f,z),new Vector3(.09f,4.45f,.12f),wood,false);
        }
        foreach(float x in new[]{-10f,-5f,0f,5f,10f})foreach(float z in new[]{-8f,0f,8f})
        {
            Box("Gallery pendant diffuser",new Vector3(x,5.24f,z),new Vector3(.65f,.08f,.65f),glow,false);
            if(Mathf.Abs(x)<9f && z!=0f){var light=new GameObject("Gallery warm light");light.transform.SetParent(transform,false);light.transform.localPosition=new Vector3(x,5.05f,z);var l=light.AddComponent<Light>();l.type=LightType.Spot;l.spotAngle=95f;l.transform.localRotation=Quaternion.Euler(90f,0f,0f);l.range=13f;l.intensity=6f;l.color=new Color(1f,.89f,.75f);}
        }
        Box("Meditation lounge rug",new Vector3(-3f,HouseFloor+.02f,28),new Vector3(7,.025f,4),sand,false);
        Box("Meditation sofa",new Vector3(-5.3f,HouseFloor+.48f,29.3f),new Vector3(4,.8f,1.3f),white);
        Box("Meditation coffee table",new Vector3(-4.7f,HouseFloor+.35f,27.2f),new Vector3(2.3f,.65f,1.1f),wood);
        Box("Meditation kitchen counter",new Vector3(8.8f,HouseFloor+.55f,31.2f),new Vector3(4.6f,1.1f,1.2f),wood);
        Box("Meditation dining tabletop",new Vector3(2.3f,HouseFloor+.78f,28),new Vector3(3.1f,.12f,1.45f),white);
        foreach(float x in new[]{1f,2.3f,3.6f})foreach(float z in new[]{26.8f,29.2f})
        {
            bool near=z<28f;
            if(!PlaceAsset("SaCalaFurniture/dining_chair_02/dining_chair_02_1k","Meditation dining chair",new Vector3(x,HouseFloor+.04f,z),new Vector3(.7f,1.05f,.7f),Quaternion.Euler(0,near?0:180,0)))
                Box("Meditation dining chair fallback",new Vector3(x,HouseFloor+.45f,z),new Vector3(.65f,.9f,.65f),white);
        }
        PlaceAsset("VillaPremiumAssets/modern_wooden_cabinet/modern_wooden_cabinet_1k","Meditation sideboard",new Vector3(-8.8f,HouseFloor+.04f,32f),new Vector3(3f,1.05f,.7f),Quaternion.identity);
        Box("Meditation kitchen island",new Vector3(8.2f,HouseFloor+.55f,28.2f),new Vector3(2.5f,1.1f,1.1f),wood);
        Box("Meditation kitchen island stone",new Vector3(8.2f,HouseFloor+1.13f,28.2f),new Vector3(2.65f,.08f,1.25f),white,false);
        foreach(float x in new[]{-7.7f,-3.0f})
            PlaceAsset("SaCalaFurniture/modern_arm_chair_01/modern_arm_chair_01_1k","Meditation lounge chair",new Vector3(x,HouseFloor+.04f,25.1f),new Vector3(1.15f,1.05f,1.15f),Quaternion.identity);
        Box("Meditation bedroom bed guard",new Vector3(-7f,HouseFloor+.42f,38.9f),new Vector3(2.4f,.8f,2.5f),white);
        if(PlaceAsset("SaCalaBedroom/king_bed","Meditation detailed bed",new Vector3(-7f,HouseFloor+.04f,38.9f),new Vector3(2.4f,1.25f,2.5f),Quaternion.Euler(0,180,0))) HideVisual("Meditation bedroom bed guard");
        Box("Meditation bathroom vanity",new Vector3(7f,HouseFloor+.5f,39.8f),new Vector3(3f,1f,.8f),wood);
        Box("Meditation bathroom vanity top",new Vector3(7f,HouseFloor+1.03f,39.8f),new Vector3(3.05f,.08f,.9f),white,false);
        Box("Meditation bathroom tub",new Vector3(9.6f,HouseFloor+.36f,36.7f),new Vector3(1.4f,.7f,2.4f),white);
        foreach(float x in new[]{-7f,7f})
        {
            var privateLight=new GameObject("Meditation private room light");privateLight.transform.SetParent(transform,false);
            privateLight.transform.localPosition=new Vector3(x,9.25f,37);var l=privateLight.AddComponent<Light>();
            l.type=LightType.Point;l.range=10f;l.intensity=3f;l.color=new Color(1f,.88f,.75f);
        }
        Box("Meditation feature wood wall left",new Vector3(-6.55f,9f,32.84f),new Vector3(9.1f,6.8f,.06f),wood,false);
        Box("Meditation feature wood wall right",new Vector3(6.55f,9f,32.84f),new Vector3(9.1f,6.8f,.06f),wood,false);
        foreach(float x in new[]{-8f,-4f,4f,8f})
            Box("Meditation feature wall brass inlay",new Vector3(x,9f,32.78f),new Vector3(.035f,6.4f,.025f),metal,false);
        foreach(float x in new[]{-7f,0f,7f})
        {
            var lamp=new GameObject("Meditation living light");lamp.transform.SetParent(transform,false);lamp.transform.localPosition=new Vector3(x,11.8f,24);
            var l=lamp.AddComponent<Light>();l.type=LightType.Point;l.range=17f;l.intensity=7f;l.color=new Color(1f,.87f,.72f);
        }
        foreach(float x in new[]{-8f,0f,8f})Box("Meditation house ceiling light",new Vector3(x,13.11f,25),new Vector3(.12f,.06f,4),glow,false);
        if(PlaceAsset("SaCalaLounge/sa_cala_sofa","Meditation detailed sofa",new Vector3(-5.3f,HouseFloor+.04f,29.3f),new Vector3(4f,1.2f,1.4f),Quaternion.Euler(0,180,0))) HideVisual("Meditation sofa");
        if(PlaceAsset("SaCalaFurniture/modern_coffee_table_01/modern_coffee_table_01_1k","Meditation detailed table",new Vector3(-4.7f,HouseFloor+.04f,27.2f),new Vector3(2.3f,.72f,1.1f),Quaternion.identity)) HideVisual("Meditation coffee table");
        PlaceAsset("SaCalaRoomDetails/potted_plant_04/potted_plant_04_1k","Meditation house plant",new Vector3(-10.7f,HouseFloor+.04f,31.5f),new Vector3(.9f,2.0f,.9f),Quaternion.identity);
        PlaceAsset("SaCalaRoomDetails/potted_plant_02/potted_plant_02_1k","Meditation house plant",new Vector3(10.8f,HouseFloor+.04f,22f),new Vector3(.8f,1.8f,.8f),Quaternion.identity);
        // Layered, textured street frontage and a sheltered driveway.
        foreach(float side in new[]{-1f,1f})
        {
            Box("Meditation facade timber",new Vector3(side*10f,2.3f,-14.19f),new Vector3(11.6f,4.45f,.07f),wood,false);
            Box("Meditation facade edge",new Vector3(side*15.84f,2.7f,-14.24f),new Vector3(.18f,5.3f,.18f),wall,false);
            Box("Meditation facade horizontal",new Vector3(side*10f,4.48f,-14.25f),new Vector3(11.5f,.1f,.12f),metal,false);
            PlaceAsset("SaCalaRoomDetails/potted_plant_04/potted_plant_04_1k","Meditation entry plant",new Vector3(side*7.2f,.03f,-18f),new Vector3(1.4f,2.3f,1.4f),Quaternion.identity);
        }
        Box("Meditation entrance canopy",new Vector3(0,5.5f,-14.75f),new Vector3(32.6f,.18f,2.0f),white,false);
        Box("Meditation entrance canopy edge",new Vector3(0,5.48f,-15.77f),new Vector3(32.6f,.13f,.12f),metal,false);
    }
    private bool PlaceAsset(string path,string name,Vector3 local,Vector3 size,Quaternion rotation)
    {
        var source=Resources.Load<GameObject>(path);if(source==null)return false;
        var model=Instantiate(source,transform);model.name=name;model.transform.localPosition=Vector3.zero;model.transform.localRotation=rotation;
        foreach(var collider in model.GetComponentsInChildren<Collider>(true))collider.enabled=false;
        var renderers=model.GetComponentsInChildren<Renderer>(true);if(renderers.Length==0){Destroy(model);return false;}
        Bounds bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
        if(bounds.size.x<.001f||bounds.size.y<.001f||bounds.size.z<.001f){Destroy(model);return false;}
        Vector3 scale=model.transform.localScale;
        scale.x*=size.x/bounds.size.z;scale.y*=size.y/bounds.size.y;scale.z*=size.z/bounds.size.x;
        if(float.IsNaN(scale.x)||float.IsInfinity(scale.x)||scale.x<=0f ||
           float.IsNaN(scale.y)||float.IsInfinity(scale.y)||scale.y<=0f ||
           float.IsNaN(scale.z)||float.IsInfinity(scale.z)||scale.z<=0f){Destroy(model);return false;}
        model.transform.localScale=scale;bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
        Vector3 target=transform.TransformPoint(local);
        model.transform.position+=new Vector3(target.x-bounds.center.x,target.y-bounds.min.y,target.z-bounds.center.z);
        return true;
    }
    private void HideVisual(string name)
    {
        foreach(Transform child in transform)if(child.name==name)foreach(Renderer renderer in child.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
    }
    public void RequestGateOpen(){gateRequested=true;}
    public bool IsGateCollider(Collider other) => other != null && gate != null && other.transform.IsChildOf(gate);
    private void Update()
    {
        if(gate==null || Time.timeScale<=0f)return;
        gate.localPosition=new Vector3(0,Mathf.MoveTowards(gate.localPosition.y,gateRequested?3.2f:0f,1.4f*Time.deltaTime),-14.06f);
        for(int i=0;i<aquariumFish.Count;i++)if(aquariumFish[i]!=null)
            aquariumFish[i].localPosition=fishOrigins[i]+new Vector3(Mathf.Sin(Time.time*.45f+i)*.22f,Mathf.Sin(Time.time*.3f+i)*.08f,0f);
    }
    private void OnDestroy(){foreach(var material in materials)if(material!=null)Destroy(material);}
}
