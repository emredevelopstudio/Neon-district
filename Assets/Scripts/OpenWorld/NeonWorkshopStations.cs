using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Equipment belongs to the existing workshop. The dyno is a simulation;
// the paint door is controlled by the workshop presentation state.
[DisallowMultipleComponent]
public sealed class NeonWorkshopStations : MonoBehaviour
{
    public bool StationsReady { get; private set; }
    public int ActiveCategory { get; private set; } = -1;
    // The wider paired drums cradle the tyre visibly instead of making it appear to float.
    public const float DynoRollerRadius = .18f, DynoRollerHalfSpacing = .26f, DynoRollerCenterY = .15f;
    public float RollerTravelDegrees { get; private set; }
#if UNITY_EDITOR
    // Older 4.2 editor validations compile unchanged but no lift exists in 4.3.
    public float LiftHeight => 0f;
    public float LiftTargetHeight => 0f;
    public void SetLiftTarget(bool raised) { }
    public void ConfigureLift(Vector3[] wheelCentres) { }
#endif
    public float PaintDoorFraction { get; private set; }
    public bool DynoRestraintsVisible { get; private set; }
    public bool MechanismsMoving => Mathf.Abs(PaintDoorFraction - doorTarget) > .001f;
    readonly Transform[,] dynoDrums = new Transform[4,2], dynoSupports = new Transform[4,2];
    readonly float[] drumAngles = new float[4];
    readonly List<Material> materials = new List<Material>();
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly List<GameObject> solids = new List<GameObject>();
    readonly List<Light> lamps = new List<Light>();
    Transform paintDoor, fan;
    TextMesh dynoMonitor;
    LineRenderer dynoCurve, previousDynoCurve;
    readonly Transform[] dynoStraps=new Transform[4];
    float doorTarget;
    Material red, steel, dark, rubber, wall, screen, safety, lamp, floor, boothFloorMaterial, asphalt, wallTexture, wallDado, boothWall, facadeWall, dynoTread;
    VehicleTuning tuning;
    Light key;

    public static Vector3 ShowroomCenter => NeonExactPoiLayout.Workshop(new Vector3(-68f, .104f, -93f));
    public static Vector3 DynoCenter => NeonExactPoiLayout.Workshop(new Vector3(-82f, .1f, -110f));
    public static Vector3 PaintCenter => NeonExactPoiLayout.Workshop(new Vector3(-51f, .1f, -111f));
    public static Vector3 CenterForCategory(int category) => category == 3 ? PaintCenter : ShowroomCenter;
    public static Vector3 CenterForStation(int station) => station == 1 ? DynoCenter : station == 3 ? PaintCenter : ShowroomCenter;
    public static float FloorSurfaceForCategory(int category) => category == 3 ? .11f : .104f;
    public static float DynoWheelHeight(float radius) => DynoRollerCenterY +
        Mathf.Sqrt((radius+DynoRollerRadius)*(radius+DynoRollerRadius)-DynoRollerHalfSpacing*DynoRollerHalfSpacing);
    public Vector3 RollerCenter(int wheel, int pair) => dynoSupports[wheel,pair] != null ? dynoSupports[wheel,pair].position : Vector3.zero;
    public void SetDynoWheel(int wheel, Vector3 centre, float speed, float dt) {
        if(wheel<0 || wheel>=4) return;
        float angle=speed/DynoRollerRadius*Mathf.Rad2Deg*dt;
        drumAngles[wheel]=Mathf.Repeat(drumAngles[wheel]+angle,360f); RollerTravelDegrees+=Mathf.Abs(angle);
        for(int pair=0;pair<2;pair++) if(dynoSupports[wheel,pair]!=null) {
            dynoSupports[wheel,pair].position=new Vector3(centre.x+(pair==0?-DynoRollerHalfSpacing:DynoRollerHalfSpacing),DynoRollerCenterY,centre.z);
            dynoDrums[wheel,pair].localRotation=Quaternion.Euler(90,0,0)*Quaternion.AngleAxis(drumAngles[wheel],Vector3.up);
        }
    }
    public void ResetMechanismsImmediate(bool openPaintDoor)
    {
        PaintDoorFraction=doorTarget=openPaintDoor ? 1f : 0f;
        TickMechanisms(0f);
        SetDynoRunning(false,0f);
        SetDynoRestraintsVisible(false);
        Physics.SyncTransforms();
    }
    public void SetPaintDoor(bool open) { doorTarget=open?1f:0f; }
    public void TickMechanisms(float dt) {
        dt=Mathf.Max(0f,dt);
        PaintDoorFraction=Mathf.MoveTowards(PaintDoorFraction,doorTarget,.6f*dt);
        if(paintDoor!=null) paintDoor.position=NeonExactPoiLayout.Workshop(new Vector3(-43.35f,PaintDoorFraction*4.6f,-111f));
    }
    public void SetDynoRunning(bool running, float dt) { if(fan!=null && running) fan.Rotate(Vector3.right,300f*Mathf.Max(0,dt),Space.Self); }
    public void UpdateDynoMonitor(string text) { if(dynoMonitor!=null) dynoMonitor.text=text ?? ""; }

    public void UpdateDynoCurve(IReadOnlyList<NeonWorkshopDyno.Sample> current,IReadOnlyList<NeonWorkshopDyno.Sample> previous,float redline,float maxPower)
    {
        SetMonitorLine(dynoCurve,current,redline,maxPower);
        SetMonitorLine(previousDynoCurve,previous,redline,maxPower);
    }
    void SetMonitorLine(LineRenderer line,IReadOnlyList<NeonWorkshopDyno.Sample> samples,float redline,float maxPower)
    {
        if(line==null) return;
        int stride=Mathf.Max(1,samples.Count/256), count=(samples.Count+stride-1)/stride;
        line.positionCount=count;
        int point=0;
        for(int i=0;i<samples.Count;i+=stride) {
            var sample=samples[i];
            line.SetPosition(point++,NeonExactPoiLayout.Workshop(new Vector3(-89.79f,1.52f+.52f*Mathf.Clamp01(sample.PowerPS/Mathf.Max(1,maxPower)),-114.6f+2.4f*Mathf.Clamp01(sample.Rpm/Mathf.Max(1,redline)))));
        }
    }
    public void ConfigureDynoRestraints(Vector3[] wheelCentres)
    {
        if(wheelCentres==null || wheelCentres.Length<4) return;
        Vector3 centre=DynoCenter;
        for(int i=0;i<4;i++) {
            Vector3 wheel=wheelCentres[i];
            Vector3 attach=new Vector3(Mathf.Lerp(wheel.x,centre.x,.2f),wheel.y-.16f,Mathf.Lerp(wheel.z,centre.z,.15f));
            Vector3 anchor=new Vector3(centre.x+(wheel.x>centre.x ? 3f : -3f),.18f,centre.z+(wheel.z>centre.z ? 1.5f : -1.5f));
            Vector3 delta=attach-anchor;
            dynoStraps[i].position=(attach+anchor)*.5f;
            dynoStraps[i].rotation=Quaternion.FromToRotation(Vector3.up,delta);
            dynoStraps[i].localScale=new Vector3(.055f,delta.magnitude,.012f);
        }
        SetDynoRestraintsVisible(true);
    }
    void SetDynoRestraintsVisible(bool visible)
    {
        DynoRestraintsVisible=visible;
        foreach(var strap in dynoStraps) if(strap!=null) strap.gameObject.SetActive(visible);
    }

    void Start() {
        red=Mat("industrial red",new Color(.48f,.035f,.03f),.28f,.37f);
        steel=Mat("metal",new Color(.32f,.34f,.35f),.72f,.48f);
        dark=Mat("charcoal",new Color(.055f,.06f,.065f),.18f,.32f);
        rubber=Mat("rubber",new Color(.025f,.027f,.028f),0,.15f);
        wall=Mat("booth enamel",new Color(.48f,.49f,.48f),.08f,.35f);
        safety=Mat("safety yellow",new Color(.65f,.43f,.045f),.1f,.25f);
        screen=Mat("screen",new Color(.035f,.037f,.039f),.08f,.35f);
        lamp=Mat("lamp diffuser",new Color(.62f,.64f,.62f),.03f,.25f);
        lamp.EnableKeyword("_EMISSION"); lamp.SetColor("_EmissionColor",new Color(.45f,.46f,.45f));
        // The central hall uses photographed, worn concrete. The spray booth
        // keeps its cleaner finish; neither changes the underlying colliders.
        floor=Resources.Load<Material>("WorkshopRealistic/GarageFloor");
        if(floor==null) floor=Resources.Load<Material>("Workshop42/brushed_concrete_03");
        if(floor==null) floor=Mat("floor fallback",new Color(.25f,.26f,.25f),.1f,.18f);
        boothFloorMaterial=Resources.Load<Material>("Workshop42/brushed_concrete_03");
        if(boothFloorMaterial==null) boothFloorMaterial=floor;
        else { boothFloorMaterial=new Material(boothFloorMaterial); boothFloorMaterial.name="Workshop clean booth concrete"; boothFloorMaterial.SetFloat("_Smoothness",.14f); boothFloorMaterial.SetColor("_BaseColor",new Color(.55f,.59f,.61f)); materials.Add(boothFloorMaterial); }
        dynoTread=Resources.Load<Material>("WorkshopRealistic/DynoTread"); if(dynoTread==null) dynoTread=dark;
        asphalt=NeonRoadSurface.Shared;
        wallTexture=Resources.Load<Material>("Workshop42/concrete_wall_001"); if(wallTexture==null) wallTexture=wall;
        wallDado=new Material(wallTexture); wallDado.name="Workshop dark textured lower wall";
        wallDado.SetColor("_BaseColor",new Color(.32f,.35f,.37f)); materials.Add(wallDado);
        boothWall=new Material(wallTexture); boothWall.name="Workshop painted booth panels";
        boothWall.SetColor("_BaseColor",new Color(.72f,.74f,.73f)); boothWall.SetFloat("_BumpScale",.10f); materials.Add(boothWall);
        facadeWall=new Material(wallTexture); facadeWall.name="Workshop exterior concrete panels";
        facadeWall.SetColor("_BaseColor",new Color(.48f,.51f,.53f)); facadeWall.SetFloat("_BumpScale",.25f); materials.Add(facadeWall);
        BuildInterior(); BuildShowroom(); BuildDyno(); BuildPaint(); BuildOutside(); BuildExteriorDetails(); BuildDetailedEquipment();
        CombineSolids();
        var k=new GameObject("Workshop active key"); k.transform.SetParent(transform,false); key=k.AddComponent<Light>();
        key.type=LightType.Spot; key.range=15f; key.spotAngle=100f; key.color=Color.white; key.intensity=14f; key.shadows=LightShadows.Soft;
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) { StationsReady=true; return; }
        var go=new GameObject("Workshop reflection"); go.transform.SetParent(transform,false); go.transform.position=NeonExactPoiLayout.Workshop(new Vector3(-67,3.5f,-100.5f));
        var probe=go.AddComponent<ReflectionProbe>(); probe.mode=ReflectionProbeMode.Realtime; probe.refreshMode=ReflectionProbeRefreshMode.OnAwake;
        probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces; probe.size=new Vector3(60,7,45); probe.resolution=256; probe.boxProjection=true;
        probe.cullingMask=1<<2; probe.clearFlags=ReflectionProbeClearFlags.SolidColor; probe.backgroundColor=new Color(.28f,.28f,.28f); probe.farClipPlane=60;
        var boothReflection=new GameObject("Paint booth reflection");boothReflection.transform.SetParent(transform,false);
        boothReflection.transform.position=NeonExactPoiLayout.Workshop(new Vector3(-51f,2.1f,-111f));
        var boothProbe=boothReflection.AddComponent<ReflectionProbe>();boothProbe.mode=ReflectionProbeMode.Realtime;
        boothProbe.refreshMode=ReflectionProbeRefreshMode.OnAwake;boothProbe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
        boothProbe.size=new Vector3(14.8f,4.2f,12.2f);boothProbe.resolution=128;boothProbe.boxProjection=true;
        boothProbe.cullingMask=1<<2;boothProbe.clearFlags=ReflectionProbeClearFlags.SolidColor;boothProbe.backgroundColor=new Color(.4f,.4f,.4f);boothProbe.farClipPlane=20f;
        // Local probe prioritises reflections on the central vehicle; capture
        // only layer-2 workshop geometry so it cannot bake in the moving car.
        var showroomReflection=new GameObject("Presentation reflection");showroomReflection.transform.SetParent(transform,false);
        showroomReflection.transform.position=ShowroomCenter+Vector3.up*2.4f;
        var showroomProbe=showroomReflection.AddComponent<ReflectionProbe>();showroomProbe.mode=ReflectionProbeMode.Realtime;
        showroomProbe.refreshMode=ReflectionProbeRefreshMode.OnAwake;showroomProbe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
        showroomProbe.size=new Vector3(16f,5.5f,16f);showroomProbe.resolution=256;showroomProbe.boxProjection=true;showroomProbe.importance=2;
        showroomProbe.cullingMask=1<<2;showroomProbe.clearFlags=ReflectionProbeClearFlags.SolidColor;
        showroomProbe.backgroundColor=new Color(.32f,.32f,.32f);showroomProbe.farClipPlane=25f;
        StationsReady=true;
    }
    Material Mat(string name,Color c,float metallic,float smooth) {
        Shader shader=Shader.Find("Universal Render Pipeline/Lit"); if(shader==null) shader=Shader.Find("Standard");
        var m=new Material(shader){name="Workshop 4.2 "+name,color=c}; if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",c);
        if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",metallic); if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",smooth);
        materials.Add(m); return m;
    }
    GameObject Part(string name,Vector3 p,Vector3 size,Material mat,PrimitiveType type=PrimitiveType.Cube,Quaternion? rotation=null,bool batch=true) {
        var g=GameObject.CreatePrimitive(type); g.name=name; g.transform.SetParent(transform,false); g.transform.SetPositionAndRotation(NeonExactPoiLayout.Workshop(p),rotation??Quaternion.identity);
        g.transform.localScale=size; g.GetComponent<Renderer>().sharedMaterial=mat; Destroy(g.GetComponent<Collider>()); if(batch) solids.Add(g); return g;
    }
    void Box(string n,float x,float y,float z,float sx,float sy,float sz,Material m) => Part(n,new Vector3(x,y,z),new Vector3(sx,sy,sz),m);
    void Cyl(string n,Vector3 p,Vector3 size,Material m,Quaternion r) => Part(n,p,size,m,PrimitiveType.Cylinder,r);
    Transform Group(string name,Vector3 p) {var g=new GameObject(name);g.transform.SetParent(transform,false);g.transform.position=NeonExactPoiLayout.Workshop(p);return g.transform;}
    void ChildBox(Transform parent,string name,Vector3 p,Vector3 size,Material mat) {
        var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.SetParent(parent,false);g.transform.localPosition=p;g.transform.localScale=size;
        g.GetComponent<Renderer>().sharedMaterial=mat;Destroy(g.GetComponent<Collider>());
    }
    void Point(string name, Vector3 p,float range,float intensity, Color? tint=null) {
        var g=new GameObject(name);g.transform.SetParent(transform,false);g.transform.position=NeonExactPoiLayout.Workshop(p);var l=g.AddComponent<Light>();
        l.type=LightType.Spot;l.spotAngle=120f;l.innerSpotAngle=80f;g.transform.rotation=Quaternion.Euler(90f,0f,0f);
        l.color=tint??Color.white;l.range=range;l.intensity=intensity;l.shadows=LightShadows.None;lamps.Add(l);
        if(name.StartsWith("presentation side fill")) g.transform.LookAt(ShowroomCenter+Vector3.up*.85f);
        if(name.StartsWith("dyno side fill")) g.transform.LookAt(DynoCenter+Vector3.up*.85f);
    }
    void BuildInterior() {
        // Textured panels set just inside the load-bearing shell.
        Box("interior textured west",-96.82f,4.7f,-100.5f,.02f,5.5f,44.2f,wallTexture);
        foreach(float z in new[]{-122.81f,-78.19f}) Box("interior textured wall",-67,4.7f,z,59.5f,5.5f,.02f,wallTexture);
        // Thin finish over the original load-bearing floor.
        // Separate tiles keep each renderer's local light selection close to its
        // ceiling fixtures when the active URP quality uses forward rendering.
        foreach(float x in new[]{-86.933334f,-67f,-47.066666f}) foreach(float z in new[]{-115.433334f,-100.5f,-85.566666f}) {
            var tile=Part("concrete floor finish",new Vector3(x,.104f,z),new Vector3(19.933334f,14.933334f,1f),floor,PrimitiveType.Quad,Quaternion.Euler(90f,0f,0f),false);
            tile.layer=2;
            var block=new MaterialPropertyBlock(); block.SetVector("_BaseMap_ST",new Vector4(10f,8f,0f,0f));
            block.SetVector("_BumpMap_ST",new Vector4(10f,8f,0f,0f)); tile.GetComponent<Renderer>().SetPropertyBlock(block);
        }
        foreach(float z in new[]{-122.78f,-78.22f}) { Box("wall dado",-67,1.05f,z,59.6f,1.9f,.06f,wallDado);Box("red wall rail",-67,2.05f,z,59.5f,.09f,.08f,red); }
        Box("west wall dado",-96.79f,1.05f,-100.5f,.06f,1.9f,44.2f,wallDado);
        // Texture carries the concrete detail; avoid subpixel decorative joint stripes.
        // Reception is on the north wall, clear of the vehicle entrance.
        Box("reception counter",-42, .65f,-80.1f,3f,1.1f,1.2f,dark);
        Box("reception counter edge",-42,1.24f,-80.1f,3.1f,.1f,1.3f,red);
        Cabinet(-88,-80.0f);Cabinet(-84,-80.0f);Cabinet(-62,-80.0f);
        Shelf(-93,-82);Shelf(-94,-117);Shelf(-66,-121.4f);
        foreach(float x in new[]{-90f,-80f,-70f,-60f,-50f}) foreach(float z in new[]{-117f,-104f,-90f})
            Box("ceiling fixture",x,6.93f,z,3.2f,.07f,.16f,lamp);
        foreach(float x in new[]{-88f,-70f,-52f}) foreach(float z in new[]{-116f,-101f,-86f})
            Point("controlled ceiling work light",new Vector3(x,6.2f,z),22f,18f);
        foreach(float z in new[]{-63f,-112f}) {
            Box("forecourt lighting mast",-24f,2.9f,z,.16f,5.8f,.16f,dark);
            Box("forecourt fixture",-24f,5.8f,z,1.4f,.12f,.24f,lamp);
            Point("forecourt work light",new Vector3(-24f,5.55f,z),25f,45f);
        }
    }
    void Cabinet(float x,float z) {
        Box("tool cabinet",x,.75f,z,1.45f,1.3f,.65f,red);Box("cabinet top",x,1.43f,z,1.5f,.08f,.7f,steel);
        for(int i=0;i<5;i++){float y=.3f+i*.22f;Box("drawer front",x,y,z+.337f,1.31f,.17f,.025f,dark);Box("drawer pull",x,y+.02f,z+.36f,.9f,.025f,.03f,steel);}
        foreach(float dx in new[]{-.55f,.55f})Cyl("caster",new Vector3(x+dx,.14f,z),new Vector3(.18f,.045f,.18f),rubber,Quaternion.Euler(90,0,0));
    }
    void Shelf(float x,float z) {
        foreach(float dx in new[]{-.9f,.9f}) foreach(float dz in new[]{-.35f,.35f}) Box("rack leg",x+dx,1.55f,z+dz,.07f,2.9f,.07f,steel);
        for(int i=0;i<4;i++)Box("rack shelf",x,.25f+i*.75f,z,1.9f,.08f,.8f,steel);
        for(int i=0;i<3;i++)Part("stored tyre",new Vector3(x-.58f+i*.57f,.63f,z),new Vector3(.62f,.12f,.62f),rubber,PrimitiveType.Cylinder,Quaternion.Euler(90,0,0));
        for(int i=0;i<3;i++)Box("parts crate",x-.55f+i*.55f,1.52f,z,.48f,.36f,.54f,dark);
    }
    // The display area shares the level workshop floor.
    void BuildShowroom() {
        var neutral = Mat("showroom neutral frame", new Color(.72f,.73f,.72f), 0f, .25f);
        neutral.EnableKeyword("_EMISSION"); neutral.SetColor("_EmissionColor", new Color(.32f,.32f,.31f));
        // Suspended rectangular 12 x 10 m frame, with slim non-emissive housing.
        foreach(float z in new[]{-98f,-88f}) {
            Box("presentation frame housing",-68,5.83f,z,12.2f,.12f,.2f,dark);
            Box("presentation frame diffuser",-68,5.755f,z,12f,.025f,.11f,neutral);
        }
        foreach(float x in new[]{-74f,-62f}) {
            Box("presentation frame housing",x,5.83f,-93,.2f,.12f,10f,dark);
            Box("presentation frame diffuser",x,5.755f,-93,.11f,.025f,9.9f,neutral);
        }
        foreach(float x in new[]{-74f,-62f}) foreach(float z in new[]{-98f,-88f})
            Box("presentation frame suspension",x,6.42f,z,.045f,1.05f,.045f,steel);
        // The presentation area uses the continuous workshop finish without floor stripes.
        Point("presentation side fill left",new Vector3(-72.5f,3.4f,-94.5f),9.5f,15f,new Color(.81f,.89f,1f));
        Point("presentation side fill right",new Vector3(-64f,4.5f,-89.5f),10f,17f,new Color(1f,.92f,.80f));
        Point("presentation side fill front",new Vector3(-64.2f,2.8f,-96.3f),10f,17f);

        var partition = Mat("service bay painted steel", new Color(.19f,.24f,.28f), .2f, .38f);
        Box("service bay divider", -76.5f, 2.67f, -85.45f, 14f, 5.1f, .18f, partition);
        Box("service bay shutter recess", -77.9f, 2.15f, -85.57f, 5.25f, 4.05f, .17f, dark);
        for (int i = 0; i < 14; i++)
            Box("service bay shutter slat", -77.9f, .33f + .273f * i, -85.69f, 4.98f, .22f, .07f, steel);
        foreach (float x in new[]{-82.75f, -74.9f, -70.1f})
            Box("service bay steel upright", x, 2.64f, -85.73f, .16f, 5f, .25f, dark);
        Box("service bay overhead raceway", -76.5f, 4.52f, -85.72f, 13.7f, .19f, .27f, dark);
        Box("service bay overhead fixture", -77.9f, 4.46f, -85.92f, 4.8f, .12f, .27f, dark);
        Box("service bay overhead diffuser", -77.9f, 4.38f, -85.94f, 4.6f, .04f, .13f, neutral);
        Box("service bay pegboard", -72.5f, 2.16f, -85.62f, 4.15f, 1.3f, .07f, dark);
        Box("service bay worktop", -72.5f, 1.11f, -86.04f, 4.15f, .11f, .95f, steel);
        foreach (float x in new[]{-73.92f, -71.08f}) {
            Box("service bay tool cabinet", x, .59f, -85.99f, 1.22f, .99f, .82f, red);
            for (int drawer = 0; drawer < 4; drawer++)
                Box("service bay cabinet handle", x, .29f + drawer * .193f, -86.43f, .82f, .04f, .04f, steel);
        }
        Point("service bay ceiling light",new Vector3(-76.3f,4.38f,-86.35f),7f,8f,new Color(.79f,.88f,1f));
    }

    void BuildDyno() {
        Box("dyno platform",-82,.12f,-110,7f,.04f,3.8f,dark);
        var tread=Part("dyno anti-slip steel surface",new Vector3(-82f,.142f,-110f),new Vector3(7f,3.8f,1f),dynoTread,PrimitiveType.Quad,Quaternion.Euler(90f,0f,0f),false);
        tread.layer=2;
        var treadBlock=new MaterialPropertyBlock();
        treadBlock.SetVector("_BaseMap_ST",new Vector4(14f,7.6f,0f,0f));
        treadBlock.SetVector("_BumpMap_ST",new Vector4(14f,7.6f,0f,0f));
        tread.GetComponent<Renderer>().SetPropertyBlock(treadBlock);
        var deck=new GameObject("dyno deck collider");deck.transform.SetParent(transform,false);var dc=deck.AddComponent<BoxCollider>();
        dc.center=NeonExactPoiLayout.Workshop(new Vector3(-82,.12f,-110));dc.size=new Vector3(7,.04f,3.8f);
        for(int i=0;i<4;i++)for(int p=0;p<2;p++) {
            var support=Group("dyno roller mount",new Vector3(i<2?-80.65f:-83.35f,DynoRollerCenterY,-110+(i%2==0?-.8f:.8f)));
            support.position+=Vector3.right*(p==0?-DynoRollerHalfSpacing:DynoRollerHalfSpacing);dynoSupports[i,p]=support;
            var collider=support.gameObject.AddComponent<CapsuleCollider>();collider.direction=2;collider.radius=DynoRollerRadius;collider.height=1.01f;
            var drum=Part("rotating roller",NeonExactPoiLayout.WorkshopSource(support.position),new Vector3(.36f,.325f,.36f),steel,PrimitiveType.Cylinder,Quaternion.Euler(90,0,0),false);
            drum.transform.SetParent(support,true);dynoDrums[i,p]=drum.transform;
            ChildBox(drum.transform,"drum index stripe",new Vector3(0,0,.502f),new Vector3(.07f,2f,.015f),dark);
        }
        Box("dyno console cabinet",-90,.8f,-113.4f,1.5f,1.4f,.8f,red);
        Box("dyno display bezel",-89.95f,2.1f,-113.4f,.16f,1.6f,2.8f,dark);
        Box("dyno display glass",-89.84f,2.1f,-113.4f,.02f,1.46f,2.65f,screen);
        var display=new GameObject("dyno monitor text");display.transform.SetParent(transform,false);display.transform.position=NeonExactPoiLayout.Workshop(new Vector3(-89.81f,2.45f,-113.4f));
        display.transform.rotation=Quaternion.Euler(0,-90,0);dynoMonitor=display.AddComponent<TextMesh>();dynoMonitor.text="LEISTUNGSPRÜFSTAND";
        dynoMonitor.fontSize=48;dynoMonitor.characterSize=.024f;dynoMonitor.anchor=TextAnchor.MiddleCenter;dynoMonitor.color=new Color(.78f,.79f,.78f);
        dynoCurve=MonitorLine("Live power curve",new Color(.85f,.04f,.035f));
        previousDynoCurve=MonitorLine("Previous power curve",new Color(.42f,.44f,.46f));
        for(int i=0;i<4;i++) {
            var strap=GameObject.CreatePrimitive(PrimitiveType.Cube);strap.name="Dyno chassis safety strap";
            strap.transform.SetParent(transform,false);strap.GetComponent<Renderer>().sharedMaterial=red;
            Destroy(strap.GetComponent<Collider>());dynoStraps[i]=strap.transform;
            strap.transform.position=NeonExactPoiLayout.Workshop(new Vector3(-82f,.19f,-110f));strap.transform.localScale=Vector3.zero;
        }
        Point("dyno side fill",new Vector3(-82f,3.4f,-113.5f),9f,14f);
        Point("dyno side fill front",new Vector3(-78.5f,2.8f,-113.4f),10f,18f);
        Point("dyno side fill rear",new Vector3(-85.5f,3.2f,-106.8f),10f,14f);
        var deckFinish=Mat("dyno powdercoat",new Color(.065f,.069f,.071f),.38f,.3f);
        foreach(float z in new[]{-111.1f,-108.9f}) {
            Box("dyno service cover",-82,.146f,z,6.3f,.009f,.38f,deckFinish);
            for(int i=0;i<18;i++) Box("dyno traction rib",-85f+i*.35f,.154f,z,.022f,.005f,.3f,steel);
        }
        Box("console plinth",-90,.14f,-113.4f,1.6f,.12f,.9f,dark);
        for(int i=0;i<7;i++) Box("console cooling slot",-89.23f,.5f+i*.1f,-113.4f,.015f,.025f,.48f,dark);
        Cyl("emergency stop collar",new Vector3(-89.22f,1.15f,-113.2f),new Vector3(.13f,.025f,.13f),safety,Quaternion.Euler(0,0,90));
        Cyl("emergency stop button",new Vector3(-89.19f,1.15f,-113.2f),new Vector3(.08f,.03f,.08f),red,Quaternion.Euler(0,0,90));
        Box("fan trolley frame",-77.5f,.19f,-110,.9f,.12f,1.5f,red);
        foreach(float z in new[]{-110.55f,-109.45f}) {
            Cyl("fan trolley caster",new Vector3(-77.5f,.14f,z),new Vector3(.19f,.06f,.19f),rubber,Quaternion.Euler(90,0,0));
            Box("fan support",-77.5f,.58f,z,.08f,.85f,.08f,steel);
        }
        FanRing(new Vector3(-77.3f,1f,-110));
        fan=Group("fan impeller",new Vector3(-77.68f,1f,-110));
        for(int i=0;i<4;i++){var blade=GameObject.CreatePrimitive(PrimitiveType.Cube);blade.name="fan blade";blade.transform.SetParent(fan,false);blade.transform.localRotation=Quaternion.Euler(i*45,0,0);blade.transform.localScale=new Vector3(.05f,1.15f,.08f);blade.GetComponent<Renderer>().sharedMaterial=dark;Destroy(blade.GetComponent<Collider>());}
        for(int i=0;i<6;i++)Box("fan safety grill",-77.72f,.5f+i*.2f,-110,.03f,.025f,1.25f,steel);
    }
    LineRenderer MonitorLine(string name,Color color)
    {
        var obj=new GameObject(name);obj.transform.SetParent(transform,false);
        var line=obj.AddComponent<LineRenderer>();line.useWorldSpace=true;line.widthMultiplier=.012f;
        var material=Mat(name,color,0,.1f);material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",color*.8f);
        line.sharedMaterial=material;line.positionCount=0;line.shadowCastingMode=ShadowCastingMode.Off;
        return line;
    }
    void BuildPaint() {
        // Physical walls match the booth visuals; only the central door opening is unobstructed.
        ColliderBox("paint south collider",new Vector3(-51,2.25f,-117.2f),new Vector3(15f,4.3f,.15f));
        ColliderBox("paint north collider",new Vector3(-51,2.25f,-104.8f),new Vector3(15f,4.3f,.15f));
        ColliderBox("paint rear collider",new Vector3(-58.5f,2.25f,-111),new Vector3(.15f,4.3f,12.5f));
        ColliderBox("paint east south collider",new Vector3(-43.5f,2.25f,-115.1f),new Vector3(.15f,4.3f,4.2f));
        ColliderBox("paint east north collider",new Vector3(-43.5f,2.25f,-106.9f),new Vector3(.15f,4.3f,4.2f));
        ColliderBox("paint ceiling collider",new Vector3(-51,4.5f,-111),new Vector3(15f,.15f,12.5f));
        ColliderBox("paint lintel collider",new Vector3(-43.5f,4.1f,-111),new Vector3(.18f,.6f,4f));
        // Thin neutral finish over the hall surface; no additional car collider.
        var boothFloor=Part("paint booth neutral floor",new Vector3(-51,.11f,-111),new Vector3(14.8f,12.1f,1f),boothFloorMaterial,PrimitiveType.Quad,Quaternion.Euler(90f,0f,0f),false);
        boothFloor.layer=2;
        var boothFloorBlock=new MaterialPropertyBlock();
        boothFloorBlock.SetVector("_BaseMap_ST",new Vector4(7.4f,6.05f,0f,0f));
        boothFloorBlock.SetVector("_BumpMap_ST",new Vector4(7.4f,6.05f,0f,0f));
        boothFloor.GetComponent<Renderer>().SetPropertyBlock(boothFloorBlock);
        // Separate enclosure, large enough for the whole vehicle and camera.
        Box("paint booth south",-51,2.25f,-117.2f,15f,4.3f,.15f,boothWall);
        Box("paint booth north",-51,2.25f,-104.8f,15f,4.3f,.15f,boothWall);
        Box("paint booth west",-58.5f,2.25f,-111,.15f,4.3f,12.5f,boothWall);
        Box("paint booth east south",-43.5f,2.25f,-115.1f,.15f,4.3f,4.2f,boothWall);
        Box("paint booth east north",-43.5f,2.25f,-106.9f,.15f,4.3f,4.2f,boothWall);
        Box("paint booth lintel",-43.5f,4.1f,-111,.18f,.6f,4f,red);
        Box("paint booth ceiling",-51,4.5f,-111,15f,.15f,12.5f,boothWall);
        paintDoor=Group("paint door mechanism",new Vector3(-43.35f,0,-111));
        ChildBox(paintDoor,"paint roll door",new Vector3(0,2.1f,0),new Vector3(.12f,4f,4f),steel);
        var doorCollider=paintDoor.gameObject.AddComponent<BoxCollider>();doorCollider.center=new Vector3(0,2.1f,0);doorCollider.size=new Vector3(.12f,4f,4f);
        for(int i=0;i<10;i++)ChildBox(paintDoor,"door horizontal rib",new Vector3(.07f,.35f+i*.39f,0),new Vector3(.025f,.025f,3.95f),dark);
        foreach(float z in new[]{-116.9f,-105.1f})foreach(float x in new[]{-56f,-52f,-48f}) {
            Box("booth light frame",x,2.5f,z,.33f,2.7f,.08f,dark);Box("booth light diffuser",x,2.5f,z+(z < -111f?.05f:-.05f),.25f,2.55f,.03f,lamp);
        }
        foreach(float x in new[]{-55f,-51f,-47f})Box("booth ceiling diffuser",x,4.38f,-111,.2f,.05f,8f,lamp);
        foreach(float z in new[]{-115.5f,-106.5f}) {
            Box("paint vent",-51,.115f,z,10f,.025f,.7f,steel);
            for(int i=0;i<20;i++)Box("vent slot",-55.7f+i*.49f,.131f,z,.04f,.008f,.65f,dark);
        }
        Point("neutral booth work light",new Vector3(-51,4,-111),9,6);
    }
    void BuildOutside() {
        // Thin visual finish lies above the existing load-bearing court.
        Box("asphalt court finish",-57.5f,.091f,-87.5f,84.95f,.002f,74.95f,asphalt);
        // Low edging and parking markers leave the road connection at z=-75 clear.
        foreach(float z in new[]{-125f,-50f})Box("site fence",-57.5f,.7f,z,85f,1.2f,.07f,dark);
        Box("site rear fence",-100,.7f,-87.5f,.07f,1.2f,75f,dark);
        for(int i=0;i<6;i++) {
            float z=-54f-i*3.2f;
            Box("parking bay stripe",-21,.095f,z,8f,.012f,.08f,lamp);
        }
        foreach(float z in new[]{-70f,-60f})Cyl("bollard",new Vector3(-18,.5f,z),new Vector3(.18f,.45f,.18f),red,Quaternion.identity);
    }
    // The following are render-only finishes on the existing building. They do
    // not change the entrance clearance, animated doors or building colliders.
    void FacadePanel(string name, Vector3 position, Vector3 size, Vector2 tiles) {
        var panel=Part(name,position,size,facadeWall,PrimitiveType.Cube,null,false);
        panel.layer=2;
        var block=new MaterialPropertyBlock();
        var scale=new Vector4(tiles.x,tiles.y,0f,0f);
        block.SetVector("_BaseMap_ST",scale); block.SetVector("_BumpMap_ST",scale);
        panel.GetComponent<Renderer>().SetPropertyBlock(block);
    }
    void BuildExteriorDetails() {
        FacadePanel("facade south",new Vector3(-67f,3.75f,-123.16f),new Vector3(59.9f,7.45f,.018f),new Vector2(30f,3.75f));
        FacadePanel("facade north",new Vector3(-67f,3.75f,-77.84f),new Vector3(59.9f,7.45f,.018f),new Vector2(30f,3.75f));
        FacadePanel("facade rear",new Vector3(-97.16f,3.75f,-100.5f),new Vector3(.018f,7.45f,44.9f),new Vector2(22.5f,3.75f));
        FacadePanel("facade front south",new Vector3(-36.81f,3.75f,-109.5f),new Vector3(.018f,7.45f,26.9f),new Vector2(13.5f,3.75f));
        FacadePanel("facade front north",new Vector3(-36.81f,3.75f,-81f),new Vector3(.018f,7.45f,5.9f),new Vector2(3f,3.75f));
        // Low, neutral wall washers make the entrance legible at night.
        foreach(float z in new[]{-116f,-104f,-90f,-80f}) {
            Box("facade downlight housing",-36.6f,6.4f,z,.36f,.16f,.75f,dark);
            Box("facade downlight lens",-36.45f,6.3f,z,.15f,.025f,.58f,lamp);
            Point("facade downlight",new Vector3(-35.65f,6.15f,z),10f,4.5f);
            lamps[lamps.Count-1].transform.LookAt(NeonExactPoiLayout.Workshop(new Vector3(-36.81f,2.5f,z)));
        }
        var shutter=Resources.Load<Material>("Workshop50/Shutter");
        if(shutter!=null) foreach(var child in GetComponentsInChildren<Transform>(true)) {
            if(child.name!="Workshop gate south" && child.name!="Workshop gate north") continue;
            var r=child.GetComponent<Renderer>(); if(r==null) continue;
            r.sharedMaterial=shutter;
            var block=new MaterialPropertyBlock(); var scale=new Vector4(3f,2.5f,0f,0f);
            block.SetVector("_BaseMap_ST",scale);block.SetVector("_BumpMap_ST",scale);r.SetPropertyBlock(block);
        }
    }
    // These small CC0 assets use the project glTF importer and are fitted by
    // their real renderer bounds, so the imported model remains unmodified.
    void PlaceResource(string name, Vector3 position, float height, float yaw, string family="Workshop42") {
        var source=Resources.Load<GameObject>(family+"/"+name+"/"+name+"_1k");
        if(source==null) { Debug.LogWarning("Workshop prop unavailable: "+name); return; }
        var root=Instantiate(source,transform,false); root.name="CC0 workshop prop "+name;
        root.transform.SetPositionAndRotation(NeonExactPoiLayout.Workshop(position),Quaternion.Euler(0,yaw,0));
        var renderers=root.GetComponentsInChildren<Renderer>(true);
        if(renderers.Length==0) { Destroy(root); return; }
        Bounds b=renderers[0].bounds;for(int i=1;i<renderers.Length;i++)b.Encapsulate(renderers[i].bounds);
        if(b.size.y < .001f) { Destroy(root); return; }
        root.transform.localScale*=height/b.size.y;
        b=renderers[0].bounds;for(int i=1;i<renderers.Length;i++)b.Encapsulate(renderers[i].bounds);
        root.transform.position+=Vector3.up*(position.y-b.min.y);
        foreach(var c in root.GetComponentsInChildren<Collider>(true))Destroy(c);
    }
    // Existing prepared workshop props are already fitted to a useful scale.
    void PlacePrepared(string name, Vector3 position, float yaw) {
        var source=Resources.Load<GameObject>("NeonWorldLife/Prefabs/"+name);
        if(source==null) return;
        var root=Instantiate(source,transform,false); root.name="Workshop detail "+name;
        root.transform.SetPositionAndRotation(NeonExactPoiLayout.Workshop(position),Quaternion.Euler(0,yaw,0));
        foreach(var c in root.GetComponentsInChildren<Collider>(true)) Destroy(c);
    }
    void BuildDetailedEquipment() {
        // Real scanned spare tyres and crates remain against the wall, outside
        // the driving lane and the central vehicle and dynamometer areas.
        PlacePrepared("old_tyre",new Vector3(-88.7f,.1f,-82.3f),25f);
        PlacePrepared("old_tyre",new Vector3(-89.4f,.1f,-82.2f),-15f);
        PlacePrepared("plastic_crate_02",new Vector3(-86.3f,.1f,-82.4f),12f);
        PlaceResource("metal_tool_chest",new Vector3(-80.5f,.1f,-80.6f),.9f,0f);
        PlaceResource("tool_cart",new Vector3(-87.3f,.1f,-106.8f),.95f,30f);
        PlaceResource("steel_frame_shelves_01",new Vector3(-94.5f,.1f,-86f),2.1f,90f);
        PlaceResource("old_military_compressor",new Vector3(-92f,.1f,-117.5f),1.05f,90f);
        PlaceResource("metal_tool_chest",new Vector3(-74f,.1f,-116f),.9f,180f);
        PlaceResource("metal_tool_chest",new Vector3(-58f,.1f,-83.5f),.9f,90f);
        PlaceResource("tool_cart",new Vector3(-80.5f,.1f,-83f),.95f,-35f);
        PlaceResource("tool_cart",new Vector3(-54f,.1f,-83.7f),.95f,20f);
        PlaceResource("steel_frame_shelves_01",new Vector3(-93.5f,.1f,-120.6f),2.1f,0f);
        PlaceResource("steel_frame_shelves_01",new Vector3(-89.5f,.1f,-120.6f),2.1f,0f);
        PlaceResource("old_military_compressor",new Vector3(-95f,.1f,-103f),1.05f,90f);
        PlaceResource("modern_arm_chair_01",new Vector3(-56f,.1f,-80.4f),.85f,0f,"SaCalaFurniture");
        PlaceResource("modern_arm_chair_01",new Vector3(-54.7f,.1f,-80.4f),.85f,0f,"SaCalaFurniture");
        PlaceResource("modern_arm_chair_01",new Vector3(-53.4f,.1f,-80.4f),.85f,0f,"SaCalaFurniture");
        PlaceResource("modern_arm_chair_01",new Vector3(-52.1f,.1f,-80.4f),.85f,0f,"SaCalaFurniture");
        PlaceResource("side_table_01",new Vector3(-54.1f,.1f,-82f),.5f,0f,"SaCalaFurniture");
        Point("reception fill",new Vector3(-48f,3.2f,-81f),8f,2f);
        Brand("NEON / PERFORMANCE",new Vector3(-36.53f,5.72f,-90f),.047f,Quaternion.Euler(0,-90,0));
        Brand("NEON / PERFORMANCE",new Vector3(-41.8f,2.7f,-78.42f),.025f,Quaternion.identity);
        RoofEquipment();
        // Dyno access hatch, fasteners and cable trays are surface details; they
        // do not add colliders in the driving or walking lane.
        foreach(float z in new[]{-112.05f,-107.95f}) {
            Box("dyno steel edge rail",-82,.16f,z,7.3f,.09f,.13f,steel);
            for(int i=0;i<15;i++)Cyl("dyno rail fastener",new Vector3(-85.4f+i*.48f,.215f,z),new Vector3(.07f,.015f,.07f),dark,Quaternion.identity);
        }
        for(int i=0;i<8;i++)Box("dyno power cable",-88.8f+i*.21f,.145f,-112.65f+i*.085f,.3f,.04f,.045f,rubber);
        // Façade fins, red structural bands and recessed glazing avoid the
        // impression of a single featureless wall; no collider over the gate.
        foreach(float z in new[]{-120f,-115f,-110f,-105f,-100f,-80f}) {
            Box("facade vertical rib",-36.77f,3.7f,z,.14f,7.1f,.14f,steel);
            Box("facade red inset",-36.70f,5.85f,z,.16f,.65f,3.8f,red);
            Box("facade dark glazing",-36.71f,3.25f,z,.10f,2.0f,3.7f,screen);
            Box("facade glazing mullion",-36.64f,3.25f,z,.05f,2.0f,.08f,steel);
        }
    }

    void ColliderBox(string name,Vector3 p,Vector3 size) {
        var g=new GameObject(name);g.transform.SetParent(transform,false);g.transform.position=NeonExactPoiLayout.Workshop(p);
        g.AddComponent<BoxCollider>().size=size;
    }
    void Brand(string text,Vector3 p,float size,Quaternion rotation) {
        var g=new GameObject("Workshop branding");g.transform.SetParent(transform,false);g.transform.SetPositionAndRotation(NeonExactPoiLayout.Workshop(p),rotation);
        var label=g.AddComponent<TextMesh>();label.text=text;label.anchor=TextAnchor.MiddleCenter;label.alignment=TextAlignment.Center;
        label.fontStyle=FontStyle.Bold;label.fontSize=64;label.characterSize=size;label.color=new Color(.78f,.79f,.77f);
    }
    void RoofEquipment() {
        foreach(float x in new[]{-88f,-70f,-52f}) {
            Box("roof ventilation plinth",x,7.79f,-102f,5.3f,.24f,3.2f,dark);
            Box("roof ventilation unit",x,8.3f,-102f,4.9f,.9f,2.8f,steel);
            for(int i=0;i<12;i++) Box("ventilation louvre",x-2.15f+i*.39f,8.33f,-100.58f,.12f,.68f,.045f,dark);
            Box("duct roof collar",x,8.79f,-102f,4.5f,.08f,2.4f,dark);
            foreach(float z in new[]{-102.7f,-101.3f})Cyl("ventilator cover",new Vector3(x,8.85f,z),new Vector3(1f,.04f,1f),steel,Quaternion.identity);
        }
    }
    // Annular fan housing: no opaque disk behind the visible moving blades.
    void FanRing(Vector3 centre) {
        const int radial=40, tube=10; var verts=new Vector3[(radial+1)*(tube+1)];
        var tris=new int[radial*tube*6];int t=0;
        for(int a=0;a<=radial;a++)for(int b=0;b<=tube;b++) {
            float theta=2f*Mathf.PI*a/radial, phi=2f*Mathf.PI*b/tube;
            float r=.66f+.085f*Mathf.Cos(phi);
            verts[a*(tube+1)+b]=new Vector3(.085f*Mathf.Sin(phi),r*Mathf.Cos(theta),r*Mathf.Sin(theta));
            if(a<radial&&b<tube) {int i=a*(tube+1)+b,j=i+tube+1;tris[t++]=i;tris[t++]=j;tris[t++]=i+1;tris[t++]=i+1;tris[t++]=j;tris[t++]=j+1;}
        }
        var mesh=new Mesh{name="Open cooling fan shroud"};mesh.vertices=verts;mesh.triangles=tris;mesh.RecalculateNormals();mesh.RecalculateBounds();meshes.Add(mesh);
        var g=new GameObject("Open fan shroud");g.transform.SetParent(transform,false);g.transform.position=NeonExactPoiLayout.Workshop(centre);g.layer=2;
        g.AddComponent<MeshFilter>().sharedMesh=mesh;g.AddComponent<MeshRenderer>().sharedMaterial=steel;
    }

    void CombineSolids() {
        var used=new HashSet<Material>();foreach(var g in solids)if(g!=null)used.Add(g.GetComponent<Renderer>().sharedMaterial);
        foreach(Material m in used) {
            var list=new List<CombineInstance>();foreach(var g in solids)if(g!=null&&g.GetComponent<Renderer>().sharedMaterial==m)
                list.Add(new CombineInstance{mesh=g.GetComponent<MeshFilter>().sharedMesh,transform=transform.worldToLocalMatrix*g.transform.localToWorldMatrix});
            if(list.Count==0)continue;var mesh=new Mesh{name="Workshop 4.2 batch",indexFormat=IndexFormat.UInt32};mesh.CombineMeshes(list.ToArray(),true,true);meshes.Add(mesh);
            var batch=new GameObject("Workshop batch "+m.name);batch.transform.SetParent(transform,false);batch.layer=2;
            batch.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=batch.AddComponent<MeshRenderer>();renderer.sharedMaterial=m;
            if(m==floor || m==asphalt || m==wallTexture || m==wallDado || m==boothWall) { var block=new MaterialPropertyBlock();
                Vector4 tiling=m==asphalt?new Vector4(28.33f,25f,0f,0f):m==wallTexture?new Vector4(22f,2.75f,0f,0f):m==wallDado?new Vector4(22f,.95f,0f,0f):m==boothWall?new Vector4(7.5f,2.15f,0f,0f):new Vector4(30f,22.5f,0f,0f);
                block.SetVector("_BaseMap_ST",tiling);block.SetVector("_BumpMap_ST",tiling);renderer.SetPropertyBlock(block); }
        }
        foreach(var g in solids)if(g!=null)Destroy(g);solids.Clear();
    }
    void LateUpdate() {
        if(tuning==null)tuning=FindAnyObjectByType<VehicleTuning>();
        ActiveCategory=tuning!=null&&tuning.ShopOpen?tuning.ShopCategoryIndex:-1;
        int station=tuning!=null&&tuning.ShopOpen?tuning.WorkshopStationIndex:0;
        if(station!=1 && DynoRestraintsVisible) SetDynoRestraintsVisible(false);
        bool near=tuning!=null&&(tuning.transform.position-CenterForCategory(0)).sqrMagnitude<14400f;
        foreach(var l in lamps)if(l!=null)l.enabled=near;
        if(key!=null){key.enabled=near;Vector3 c=CenterForStation(station);key.transform.position=c+new Vector3(2.5f,5.5f,-1);key.transform.LookAt(c+Vector3.up*.6f);}
    }
    void OnDestroy(){foreach(var m in materials)if(m!=null)Destroy(m);foreach(var m in meshes)if(m!=null)Destroy(m);}
}
