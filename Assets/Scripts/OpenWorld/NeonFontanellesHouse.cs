using UnityEngine;

// Architecture reconstructed from the specifically identified TDU2 screenshots.
// The apartment block (four storeys) is intentional; see the reference analysis.
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed partial class NeonFontanellesHouse : MonoBehaviour
{
    public const string PropertyId = "fontanelles";
    public const int Capacity = 2;
    public const float ApartmentLevel = 9.75f;
    public static readonly Vector3 OriginalOrigin = new Vector3(-875f, 0f, 790f);
    public static Vector3 Origin => NeonExactPoiLayout.Fontanelles(OriginalOrigin);
    public static readonly Quaternion Rotation = Quaternion.identity;
    public static readonly Rect OriginalReservedPlot = Rect.MinMaxRect(-904f, 756f, -846f, 812f);
    public static readonly Rect OriginalDrivewayMouth = Rect.MinMaxRect(-899f, 755f, -891f, 760f);
    public static Rect ReservedPlot => NeonExactPoiLayout.Fontanelles(OriginalReservedPlot);
    public static Rect DrivewayMouth => NeonExactPoiLayout.Fontanelles(OriginalDrivewayMouth);
    public static Vector3 Point(Vector3 p) => Origin + Rotation * p;
    public static Vector3 Local(Vector3 p) => Quaternion.Inverse(Rotation) * (p - Origin);
    public static Vector3 RoadArrival => NeonExactPoiLayout.Enabled?NeonExactPoiLayout.FontanellesRoadAnchor+Vector3.up*.8f:new Vector3(-895f, .8f, 750f);
    public static Vector3 GpsEntrance => Point(new Vector3(-20, 0, -39));
    internal static void ApplyParkedAppearance(GameObject model,string id)
    {
        // The existing static display loader supplies the authored model;
        // reuse the existing visual actuator with its saved v1 category IDs.
        int[] p=NeonTuningProfile.ReadSavedLevels(id);
        int style=p[10]+5*(p[11]+3*(p[7]+4*(p[8]+4*p[12])));
        NeonTuningProfile.ApplyOnlineAppearance(model,id,style);
    }
    public static bool Contains(Vector3 p)
    {
        p = Local(p);
        return Finite(p.x) && Finite(p.y) && Finite(p.z) &&
            p.x > -28 && p.x < 28 && p.z > -34 && p.z < 20 && p.y > -1 && p.y < 14;
    }
    static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
    public Collider GarageFloor { get; private set; }
    public bool IsCaravan { get; private set; }
    public static double LastSpawnMilliseconds { get; private set; }
    // Just inside the open door, looking out over the deck and the pool to the garage (2026-12-03:
    // the furnished caravan has its bed where the old spawn stood).
    public static Vector3 CaravanInside => Point(new Vector3(-4,.10f,8.85f));
    public Vector3 HouseSpawn => IsCaravan ? CaravanInside : Point(new Vector3(-2, ApartmentLevel + .06f, .7f));
    public Quaternion HouseFacing => Rotation * Quaternion.Euler(0, IsCaravan ? 168 : -90, 0);
    public Vector3 GarageFootSpawn => Point(new Vector3(-2,.1f,-3));
    public Quaternion GarageFootFacing => Rotation * Quaternion.Euler(0,55,0);
    public static bool AccessibleFootPosition(Vector3 world)
    {
        if(!Contains(world))return false;
        Vector3 p=Local(world);
        return p.y<2.8f || (Mathf.Abs(p.y-ApartmentLevel)<.7f && p.x<-.7f && p.x>-12.9f && Mathf.Abs(p.z)<7.8f);
    }
    public static readonly Vector3 GarageEntryLocal = new Vector3(-6, .8f, -2);
    public Vector3 GarageEntry => Point(GarageEntryLocal);
    // Cars enter through the western shutter heading east, towards the bays.
    public Quaternion GarageEntryRotation => Rotation * Quaternion.Euler(0, 90, 0);
    // Short apron in front of the shutter. A car inside it, aimed at the
    // opening, starts the shared drive-in presentation.
    // West limit keeps the car body clear of the low boundary wall at x=-26.
    static bool InEntryApron(float x, float z) => x >= -23.4f && x <= -14.6f && z >= -3.4f && z <= -.6f;
    static bool NearEntry(Vector3 local) => local.y > -1 && local.y < 4 && local.x > -27 && local.x < -13.5f && local.z > -8 && local.z < 4;
    public Vector3 ExitPosition => Point(new Vector3(-20, .8f, -25));
    public Quaternion ExitRotation => Rotation * Quaternion.Euler(0, 180, 0);
    [SerializeField] Transform[] parkingAnchors = new Transform[Capacity];
    public Vector3[] ParkingPlaces => new[] {
        parkingAnchors != null && parkingAnchors.Length == Capacity && parkingAnchors[0] != null ? parkingAnchors[0].position : Point(new Vector3(5.5f, .04f, 3.5f)),
        parkingAnchors != null && parkingAnchors.Length == Capacity && parkingAnchors[1] != null ? parkingAnchors[1].position : Point(new Vector3(9.7f, .04f, 3.5f)) };
    public Quaternion[] ParkingRotations => new[] {
        parkingAnchors != null && parkingAnchors.Length == Capacity && parkingAnchors[0] != null ? parkingAnchors[0].rotation : ExitRotation,
        parkingAnchors != null && parkingAnchors.Length == Capacity && parkingAnchors[1] != null ? parkingAnchors[1].rotation : ExitRotation };
    public bool GateOpen => IsCaravan || gate != null && gate.localPosition.y > 3.19f;
    public bool GateRequestedOpen => IsCaravan || requestedOpen;
    public bool RestoreGateRequest(bool open)
    {
        if (IsCaravan) return true;
        if (!open && !GateAreaClear()) return false;
        requestedOpen = open; return true;
    }
    Transform gate;
    NeonRaceSignal entrySignal;
    bool requestedOpen = true;
    GarageFirstPerson walker;
    VillaGarageTransition transition;
    Rigidbody carBody;
    bool carNearEntry;
    NeonVillaDoor[] passageDoors;
    float nextInteraction;
    readonly RaycastHit[] cameraObstacles = new RaycastHit[128];
    Camera garageCamera;
    PrototypeFollowCamera garageFollow;

    void LateUpdate()
    {
        // Reuse the existing driving/showroom views. Only the smaller room's
        // collision boundary differs from the original open villa garage.
        if(transition==null || !transition.InFontanelles || walker==null || walker.IsOnFoot || Time.timeScale<=0)return;
        if(garageCamera==null){garageCamera=Camera.main;if(garageCamera!=null)garageFollow=garageCamera.GetComponent<PrototypeFollowCamera>();}
        if(garageCamera==null || garageFollow==null || !garageFollow.enabled || garageFollow.target!=transition.transform)return;
        Vector3 focus=transition.transform.position+Vector3.up*garageFollow.lookHeight;
        Vector3 delta=garageCamera.transform.position-focus;float length=delta.magnitude;
        if(length<1.3f)return; // Cockpit and bonnet positions remain authored.
        int count=Physics.SphereCastNonAlloc(focus,.16f,delta/length,cameraObstacles,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        float distance=length;
        for(int i=0;i<count;i++)
        {
            var hit=cameraObstacles[i];
            if(hit.collider!=null && hit.collider.transform.IsChildOf(transform))distance=Mathf.Min(distance,Mathf.Max(.55f,hit.distance-.05f));
        }
        if(distance>=length)return;
        Vector3 safe=focus+delta/length*distance;
        garageCamera.transform.SetPositionAndRotation(safe,Quaternion.LookRotation(focus-safe,Vector3.up));
    }

    public static void BuildChunk(Transform parent, int x, int z)
    {
        NeonQuartierArt.Streetfronts(parent,x,z);
        if (NeonWorldStreamer.Cell(Origin) != new Vector2Int(x, z)) return;
        long started=System.Diagnostics.Stopwatch.GetTimestamp();
        bool caravan = Application.isPlaying && NeonVillaGarageStorage.UsesStarterCaravan;
        string resource = caravan ? "FontanellesStarter/Wohnhof" : "FontanellesHouse/House";
        var asset = caravan ? CaravanModel() : null;
        if (asset == null) asset = Resources.Load<GameObject>(resource);
        if (asset == null) { Debug.LogError("Fontanelles: " + resource + " fehlt."); return; }
        var house = Instantiate(asset, Origin, Rotation, parent);
        if (caravan)
        {
            house.name = "Wohnhof Fontanelles";
            house.SetActive(false);
            house.AddComponent<NeonFontanellesHouse>().IsCaravan = true;
            house.SetActive(true);
        }
        else house.name = "Fontanelles House (TDU2)";
        LastSpawnMilliseconds=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000d/System.Diagnostics.Stopwatch.Frequency;
    }
    // 2026-12-03: the furnished caravan and garage (CC0 models, Tools/Wohnwagen20261203) ship as the asset
    // bundle StreamingAssets/NeonVillen/neonwohnhof, built in Buildkopien/Villen-20261203/BundleProjekt from
    // Assets/Resources/FontanellesStarter/Wohnhof.districtmodel. Its materials carry a placeholder shader;
    // the game's own URP Lit takes over here. Without the bundle the built-in Wohnhof stays in use.
    static GameObject caravanModel;
    static bool caravanBundleTried;
    static GameObject CaravanModel()
    {
        if (caravanBundleTried) return caravanModel;
        caravanBundleTried = true;
        try
        {
            string path = System.IO.Path.Combine(Application.streamingAssetsPath, "NeonVillen", "neonwohnhof");
            var bundle = System.IO.File.Exists(path) ? AssetBundle.LoadFromFile(path) : null;
            var model = bundle != null ? bundle.LoadAsset<GameObject>("Wohnhof") : null;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (model == null || lit == null)
            {
                Debug.LogWarning("Fontanelles: Wohnhof-Paket fehlt, der eingebaute Wohnhof bleibt.");
                return null;
            }
            var done = new System.Collections.Generic.HashSet<Material>();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && done.Add(material)) UseGameLit(material, lit);
            caravanModel = model;
        }
        catch (System.Exception e) { Debug.LogWarning("Fontanelles: Wohnhof-Paket nicht lesbar: " + e.Message); }
        return caravanModel;
    }
    static void UseGameLit(Material m, Shader lit)
    {
        string[] keywords = m.shaderKeywords;
        m.shader = lit;
        m.shaderKeywords = keywords;
        void Key(string keyword, bool on) { if (on) m.EnableKeyword(keyword); else m.DisableKeyword(keyword); }
        Key("_NORMALMAP", m.GetTexture("_BumpMap") != null);
        Key("_METALLICSPECGLOSSMAP", m.GetTexture("_MetallicGlossMap") != null);
        Key("_OCCLUSIONMAP", m.GetTexture("_OcclusionMap") != null);
        if (m.GetTexture("_EmissionMap") != null) m.EnableKeyword("_EMISSION");
        bool clip = m.GetFloat("_AlphaClip") > .5f, transparent = m.GetFloat("_Surface") > .5f;
        Key("_ALPHATEST_ON", clip);
        Key("_SURFACE_TYPE_TRANSPARENT", transparent);
        m.renderQueue = transparent ? 3000 + (int)m.GetFloat("_QueueOffset") : clip ? 2450 : -1;
    }
    void Awake()
    {
        transform.SetPositionAndRotation(Origin,Rotation);
        var floor = transform.Find("Fontanelles garage floor");
        GarageFloor = IsCaravan ? GetComponent<BoxCollider>() : floor != null ? floor.GetComponent<Collider>() : null;
        gate = transform.Find("Garage shutter");
        if (gate != null)
        {
            requestedOpen = gate.localPosition.y > 1;
            if (Application.isPlaying)
            {
                entrySignal = NeonRaceSignal.FindOrMount(transform, Point(new Vector3(-13.51f, 0, -2)),
                    Rotation * Vector3.right, 2.96f, .65f, 0);
                entrySignal.name = "Torampel Fontanelles";
                entrySignal.transform.localScale = Vector3.one * .34f;
            }
        }
        passageDoors = GetComponentsInChildren<NeonVillaDoor>();
        foreach (var door in passageDoors)
            door.Initialize(door.transform, door.GetComponentInChildren<BoxCollider>());
    }
    public void RequestGateOpen() => requestedOpen = true;
    public bool IsGateCollider(Collider c) => gate != null && (c.transform == gate || c.transform.IsChildOf(gate));
    public void ToggleGate() { if (!requestedOpen || GateAreaClear()) requestedOpen = !requestedOpen; }
    bool GateAreaClear()
    {
        foreach (var c in Physics.OverlapBox(Point(new Vector3(-13, 1.5f, -2)), new Vector3(2.2f, 1.25f, 2.9f), Rotation,
                     Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (c != null && !IsGateCollider(c)) return false;
        return true;
    }
    void Update()
    {
        if (Time.timeScale <= 0 || NeonPauseMenu.IsPaused) return;
        bool owned = NeonVillaGarageStorage.IsOwned(PropertyId);
        if (!owned)
        {
            requestedOpen = false;
            if (passageDoors != null) foreach (var door in passageDoors)
                if (door.RestoreSavedPose(false, 0)) door.enabled = false;
        }
        else if (passageDoors != null) foreach (var door in passageDoors) if (!door.enabled) door.enabled = true;
        if (gate != null)
        {
            if (!requestedOpen && !GateAreaClear()) requestedOpen = true;
            var p = gate.localPosition;
            p.y = Mathf.MoveTowards(p.y, requestedOpen ? 3.2f : 0f, 1.6f * Time.deltaTime);
            gate.localPosition = p;
            gate.localScale = new Vector3(1, Mathf.Lerp(1, .02f, p.y / 3.2f), 1);
            if (entrySignal != null)
            {
                Color indication = GateOpen && requestedOpen ? new Color(.18f, .85f, .48f) :
                    p.y > .01f && requestedOpen ? new Color(1f, .57f, .12f) : new Color(.94f, .16f, .08f);
                if (entrySignal.Displayed != indication) entrySignal.Show(indication);
            }
        }
        if (!owned) return;
        FindDriver();
        if (transition == null || walker == null || walker.VehicleMenuOpen || Time.time < nextInteraction) return;
        var subject = walker.IsOnFoot ? walker.PlayerTransform : transition.transform;
        if (subject == null) return;
        Vector3 local = Local(subject.position);
        if (IsCaravan)
        {
            if (walker.IsOnFoot && transition.InFontanelles &&
                (local.x < -24.5f || local.x > 14.9f || local.z < -7.6f || local.z > 13.6f))
                transition.WalkOutOfCaravanLot();
            if (walker.IsOnFoot && !transition.InVilla && carBody != null && Contains(carBody.position) && local.z > 7.85f && local.z < 11.55f &&
                local.x > -11f && local.x < -.4f && walker.CanSaveVillaFootPose(transform))
                transition.EnterFontanelles();
            return;
        }
        if(transition.InFontanelles && walker.IsOnFoot)
        {
            bool use=NeonInputBindings.GetDown(NeonInputBindings.Action.Interact);
            bool apartmentDoor=Mathf.Abs(local.y-ApartmentLevel)<.7f && local.x>-1.9f && local.x<.1f && Mathf.Abs(local.z-.7f)<.75f;
            bool garageDoor=local.y<2 && Mathf.Abs(local.x+5)<1.2f && local.z>5.8f && local.z<7.6f;
            if(apartmentDoor && (use || local.x>-1.05f))
            {
                bool moved=transition.TryFontanellesApartmentToGarage();nextInteraction=Time.time+(moved?1.2f:.5f);return;
            }
            // Trigger before the character capsule meets the closed portal leaf.
            if(garageDoor && (use || local.z>6.75f))
            {
                bool moved=transition.TryFontanellesGarageToApartment();nextInteraction=Time.time+(moved?1.2f:.5f);return;
            }
        }
        if (!transition.InVilla && walker.IsOnFoot && local.y < 2 && local.z > -7.6f && local.z < -6.5f && Mathf.Abs(local.x - .7f) < .7f)
        {
            transition.EnterFontanelles(true); nextInteraction = Time.time + 1; return;
        }
        if (walker.IsOnFoot && NeonInputBindings.GetDown(NeonInputBindings.Action.Interact))
        {
            if (!transition.InVilla && local.y < 2 && Mathf.Abs(local.x - .7f) < 1.8f && local.z < -7.4f && local.z > -11)
            {
                if (transition.EnterFontanelles(true)) nextInteraction = Time.time + 1;
                return;
            }
            if (local.y < 2.5f && Mathf.Abs(local.x + 13) < 3 && Mathf.Abs(local.z + 2) < 3) ToggleGate();
            if (transition.InFontanelles && local.y < 2 && Mathf.Abs(local.x - .7f) < 1.8f && local.z < -7.4f && local.z > -11)
                transition.TryLeaveFontanellesOnFoot();
        }
    }
    void FindDriver()
    {
        if (transition != null && carBody != null) return;
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car == null) return;
        transition = car.GetComponent<VillaGarageTransition>(); walker = car.GetComponent<GarageFirstPerson>(); carBody = car.GetComponent<Rigidbody>();
    }
    // Sampled in physics time like the other homes, including the next step,
    // so a car cannot skip across the short apron between two frames.
    void FixedUpdate()
    {
        carNearEntry = false;
        if (Time.timeScale <= 0 || NeonPauseMenu.IsPaused || !NeonVillaGarageStorage.IsOwned(PropertyId)) return;
        FindDriver();
        if (transition == null || walker == null || carBody == null || walker.IsOnFoot || transition.InVilla ||
            transition.IsEntrySequencePlaying || transition.IsDirectDrivePending) return;
        Vector3 p = Local(carBody.position);
        if (!NearEntry(p)) return;
        carNearEntry = true;
        Vector3 heading = Quaternion.Inverse(Rotation) * transition.transform.forward; heading.y = 0;
        Vector3 v = Quaternion.Inverse(Rotation) * carBody.linearVelocity;
        if (heading.sqrMagnitude < .01f || heading.normalized.x < .75f || v.x < -.25f) return;
        // Open in time for a car rolling towards the shutter.
        if (!requestedOpen && p.x > -26 && v.x > .5f) RequestGateOpen();
        float nx = p.x + v.x * Time.fixedDeltaTime, nz = p.z + v.z * Time.fixedDeltaTime;
        if (!InEntryApron(p.x, p.z) && !InEntryApron(nx, nz)) return;
        transition.TryStartFontanellesEntrySequence(this);
    }
    void OnGUI()
    {
        if (carNearEntry && walker != null && !walker.IsOnFoot && transition != null && !transition.InVilla &&
            !transition.IsEntrySequencePlaying && !NeonDroneMode.IsActive && Time.timeScale > 0)
        {
            GUI.Box(new Rect((Screen.width - 420f) * .5f, 24f, 420f, 30f), IsCaravan ? "Wohnhof Fontanelles · Zu den Stellplätzen" : "Fontanelles-Garage · gerade auf das Tor zufahren");
            return;
        }
        if (IsCaravan || walker == null || !walker.IsOnFoot || walker.PlayerTransform == null || walker.VehicleMenuOpen || !NeonVillaGarageStorage.IsOwned(PropertyId)) return;
        Vector3 p = Local(walker.PlayerTransform.position);
        if(transition!=null && transition.InFontanelles && Mathf.Abs(p.y-ApartmentLevel)<.7f && p.x>-1.9f && Mathf.Abs(p.z-.7f)<.75f)
            GUI.Label(new Rect(Screen.width/2-120,Screen.height-85,340,35),"Interagieren · Haustür → Garage");
        else if(transition!=null && transition.InFontanelles && p.y<2 && Mathf.Abs(p.x+5)<1.2f && p.z>5.8f)
            GUI.Label(new Rect(Screen.width/2-120,Screen.height-85,340,35),"Interagieren · Wohnung betreten");
        else if (p.y < 2 && Mathf.Abs(p.x + 13) < 3 && Mathf.Abs(p.z + 2) < 3)
            GUI.Label(new Rect(Screen.width / 2 - 130, Screen.height - 85, 330, 35), "Interagieren · Garagentor öffnen / schließen");
        else if (transition != null && p.y < 2 && Mathf.Abs(p.x - .7f) < 1.8f && p.z < -7.4f && p.z > -11)
            GUI.Label(new Rect(Screen.width / 2 - 100, Screen.height - 85, 300, 35), transition.InFontanelles ? "Interagieren · Haus verlassen" : "Interagieren · Fontanelles House betreten");
    }
}
