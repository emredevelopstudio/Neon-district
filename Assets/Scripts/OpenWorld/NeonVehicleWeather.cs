using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Weather presentation follows the shared chassis, including every garage model swap.
// The windshield is world geometry: looking sideways never coats the whole camera.
[DefaultExecutionOrder(950)]
public sealed class NeonVehicleWeather : MonoBehaviour
{
    static readonly List<NeonVehicleWeather> liveVehicles=new List<NeonVehicleWeather>();
    public static IReadOnlyList<NeonVehicleWeather> LiveVehicles=>liveVehicles;
    public bool IsPlayerVehicle=>ambientId==null&&car!=null;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetVehicles()=>liveVehicles.Clear();
    void OnEnable(){if(!liveVehicles.Contains(this))liveVehicles.Add(this);}
    void OnDisable()=>liveVehicles.Remove(this);
    public struct GlassProfile
    {
        public float width, topWidth, bottomY, bottomZ, rise, rake;
        public GlassProfile(float w, float t, float y, float z, float h, float d)
        { width = w; topWidth = t; bottomY = y; bottomZ = z; rise = h; rake = d; }
        public float Height => Mathf.Sqrt(rise * rise + rake * rake);
        public Vector3 Point(Vector2 uv)
        {
            float curve = .045f * (1 - Mathf.Pow(uv.x * 2 - 1, 2));
            return new Vector3((uv.x - .5f) * Mathf.Lerp(width, topWidth, uv.y), bottomY + rise * uv.y, bottomZ + rake * uv.y + curve);
        }
        public Vector2 Project(Vector3 point)
        {
            float v = (point.y - bottomY) / rise;
            return new Vector2(.5f + point.x / Mathf.Lerp(width, topWidth, v), v);
        }
    }
    internal readonly struct OriginalWiper
    {
        readonly Transform pivot;
        readonly Vector3 inner, outer;
        readonly Quaternion rest;
        readonly float travel;

        public OriginalWiper(Transform pivot, Bounds blade, float travel, float trimFromHinge = 0)
        {
            this.pivot = pivot;
            this.travel = travel;
            rest = pivot.localRotation;
            Vector3 left = blade.center, right = blade.center;
            left.x = blade.min.x;
            right.x = blade.max.x;
            bool leftIsCloser = Mathf.Abs(left.x - pivot.localPosition.x) < Mathf.Abs(right.x - pivot.localPosition.x);
            Vector3 tip = leftIsCloser ? right : left;
            inner = pivot.InverseTransformPoint(pivot.parent.TransformPoint(Vector3.Lerp(leftIsCloser ? left : right, tip, trimFromHinge)));
            outer = pivot.InverseTransformPoint(pivot.parent.TransformPoint(tip));
        }

        public void Pose(float sweep, Transform chassis, out Vector3 start, out Vector3 tip)
        {
            pivot.localRotation = rest * Quaternion.AngleAxis(sweep * travel, new Vector3(0, .90f, .43f));
            start = chassis.InverseTransformPoint(pivot.TransformPoint(inner));
            tip = chassis.InverseTransformPoint(pivot.TransformPoint(outer));
        }
    }
    public static GlassProfile Profile(string id)
    {
        switch (id)
        {
            case "bmw_m4_f82": return new GlassProfile(1.43f, 1.21f, .10f, .89f, .57f, -.76f);
            case "bmw_m4_g82": return new GlassProfile(1.48f, 1.27f, .16f, .96f, .56f, -.75f);
            case "c63_coupe": return new GlassProfile(1.43f, 1.22f, .17f, 1.01f, .54f, -.75f);
            case "lamborghini_svj": return new GlassProfile(1.52f, 1.20f, .10f, 1.09f, .47f, -.72f);
            case "bugatti_chiron": return new GlassProfile(1.48f, 1.20f, .09f, 1.00f, .48f, -.64f);
            case "porsche_911_turbo_s": return new GlassProfile(1.36f, 1.14f, .02f, .70f, .51f, -.63f);
            case "bmw_m8_f92": return new GlassProfile(1.48f, 1.21f, .17f, .83f, .55f, -.70f);
            case "bmw_m5_f90": return new GlassProfile(1.48f, 1.21f, .17f, .90f, .55f, -.70f);
            case "audi_r8_v10_gt": return new GlassProfile(1.43f, 1.16f, .10f, .94f, .48f, -.68f);
            case "nissan_skyline_rb26": return new GlassProfile(1.38f, 1.17f, .21f, .90f, .55f, -.72f);
            case "porsche_911_gt2_rs": return new GlassProfile(1.36f, 1.14f, .17f, .83f, .55f, -.70f);
            default: return new GlassProfile(1.38f, 1.17f, .11f, .82f, .55f, -.72f);
        }
    }
    PrototypeCarController car;
    VillaVehicleSelection selection;
    GarageFirstPerson walker;
    GarageVehicleUI garageUi;
    VehicleTuning tuning;
    PrototypeFollowCamera follow;
    NeonWorldMap map;
    string ambientId;
    float ambientHeight;
    bool automatic;
    NeonDistrict.LivingCity.CityNpcMotor npc;
    GameObject rig;
    Mesh glassMesh;
    Material glassMaterial, bladeMaterial, maskMaterial;
    static int ambientBeadBuildFrame = -1;
    static int ambientMaskBuildFrame = -1;
    static int ambientRigBuildFrame = -1;
    Transform ambientBeadSource;
    RenderTexture maskA, maskB;
    readonly Transform[] arms = new Transform[2], blades = new Transform[2];
    OriginalWiper[] originalWipers;
    readonly Vector4[] bladeNow = new Vector4[2], bladeBefore = new Vector4[2];
    readonly float[] sprayRemainders = new float[4];
    GlassProfile profile;
    string vehicleId;
    float phase, angle = 6, nextShelter;
    bool sheltered, stopping;
    float noticeUntil;
    GUIStyle hint;
    MeshRenderer filmRenderer;
    float waterRemaining;
    NeonVehicleRainBeads exteriorBeads;
    public float WiperAngle => angle;
    public int VisibleBladeCount => rig != null && rig.activeInHierarchy ? 2 : 0;
    public string VehicleId => vehicleId;
    public RenderTexture DropMask => maskA;
    public GlassProfile Windshield => profile;
    public NeonVehicleRainBeads ExteriorBeads => exteriorBeads;
    public Vector4 CabinShape=>new Vector4(profile.bottomY,profile.bottomZ,profile.rise,profile.rake);
    public Vector4 CabinBounds
    {
        get
        {
            float eyeY=follow!=null?follow.DriverEyeLocal.y:profile.bottomY+.2f;
            float rear=vehicleId=="lamborghini_svj"||vehicleId=="bugatti_chiron"?-.90f:
                vehicleId=="porsche_911_turbo_s"||vehicleId=="porsche_911_gt2_rs"?-1.15f:-1.60f;
            return new Vector4(Mathf.Max(.80f,profile.width*.62f),profile.bottomY-1,
                Mathf.Max(profile.bottomY+profile.rise+.22f,eyeY+.58f),rear);
        }
    }
    public bool IsInsideCabin(Vector3 world)
    {
        Vector3 p=transform.InverseTransformPoint(world);Vector4 b=CabinBounds;
        float h=Mathf.Clamp01((p.y-profile.bottomY)/Mathf.Max(.1f,profile.rise));
        float front=profile.bottomZ+profile.rake*h+.07f;
        return Mathf.Abs(p.x)<b.x&&p.y>b.y&&p.y<b.z&&p.z>b.w&&p.z<front;
    }
    public bool FittedToModel { get; private set; }
    public static void AttachAmbient(GameObject owner, string id, float heightOffset, bool moving)
    {
        if (owner.GetComponent<NeonVehicleWeather>() != null) return;
        var effect = owner.AddComponent<NeonVehicleWeather>();
        effect.ambientId = id; effect.ambientHeight = heightOffset; effect.automatic = moving;
        effect.npc = owner.GetComponent<NeonDistrict.LivingCity.CityNpcMotor>();
    }

    void Awake()
    {
        car = GetComponent<PrototypeCarController>(); selection = GetComponent<VillaVehicleSelection>();
        npc = GetComponent<NeonDistrict.LivingCity.CityNpcMotor>();
        if (car != null)
        {
            walker = GetComponent<GarageFirstPerson>();
            garageUi = FindFirstObjectByType<GarageVehicleUI>();
            tuning = GetComponent<VehicleTuning>();
            follow = FindFirstObjectByType<PrototypeFollowCamera>();
        }
        if (npc == null && CreateMaterials()) CreateMasks();
    }
    bool CreateMaterials()
    {
        var shader = Resources.Load<Shader>("Weather/WetGlass");
        var maskShader = Resources.Load<Shader>("Weather/GlassMask");
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null || maskShader == null || lit == null)
        { Debug.LogError("Vehicle weather shaders missing"); enabled = false; return false; }
        glassMaterial = new Material(shader) { name = "Dynamic rain on windshield" };
        maskMaterial = new Material(maskShader) { name = "Wiper cleared drop memory" };
        bladeMaterial = new Material(lit) { name = "Graphite wiper arms and rubber" };
        bladeMaterial.SetColor("_BaseColor", new Color(.016f, .019f, .022f));
        bladeMaterial.SetFloat("_Metallic", .38f); bladeMaterial.SetFloat("_Smoothness", .38f);
        return true;
    }
    void CreateMasks()
    {
        maskA = MakeMask("Windshield water memory A"); maskB = MakeMask("Windshield water memory B");
        ClearMask(maskA); ClearMask(maskB);
    }
    RenderTexture MakeMask(string label)
    {
        var rt = new RenderTexture(256, 128, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) {
            name = label, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = false };
        rt.Create(); return rt;
    }
    static void ClearMask(RenderTexture texture)
    {
        var previous = RenderTexture.active; RenderTexture.active = texture; GL.Clear(false, true, Color.clear); RenderTexture.active = previous;
    }
    void Update()
    {
        if (CanControlWipers() && NeonInputBindings.GetDown(NeonInputBindings.Action.Wipers))
        { NeonWeatherSettings.CycleWipers(); noticeUntil = Time.unscaledTime + 2.4f; }
    }
    public bool CanControlWipers()
    {
        if (car == null || !car.isActiveAndEnabled || Time.timeScale <= 0 || NeonPauseMenu.IsPaused || NeonWorldLoading.IsLoading) return false;
        if (walker != null && (walker.IsOnFoot || walker.VehicleMenuOpen)) return false;
        if (follow != null && follow.ShowroomActive || garageUi != null && garageUi.IsOpen || tuning != null && tuning.ShopOpen) return false;
        if (map == null) map = FindFirstObjectByType<NeonWorldMap>();
        if (map != null && (map.IsOpen || map.ClosedFrame == Time.frameCount)) return false;
        var ring = GetComponent<NeonRingSession>(); if (ring != null && ring.MenuOpen) return false;
        var ridge = GetComponent<NeonRidgeSession>(); if (ridge != null && ridge.MenuOpen) return false;
        return true;
    }
    void LateUpdate()
    {
        if (npc != null)
        {
            var camera = Camera.main;
            bool near = camera != null && (camera.transform.position - transform.position).sqrMagnitude < 85 * 85;
            if (rig != null && rig.activeSelf != near) rig.SetActive(near);
            if (!near) return;
            if (rig == null)
            {
                // Traffic can spawn beyond the view. Build its windshield rig
                // on approach, with one initialization per rendered frame.
                if (ambientRigBuildFrame == Time.frameCount) return;
                ambientRigBuildFrame = Time.frameCount;
                if (glassMaterial == null && !CreateMaterials()) return;
            }
        }
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        string id = ambientId ?? (selection != null ? selection.ActiveVehicleId : "bmw");
        if (vehicleId != id || rig == null) Rebuild(id);
        if (rig == null) return;
        if (ambientId == null)
        {
            Shader.SetGlobalMatrix("_NeonWeatherCarMatrix", transform.worldToLocalMatrix);
            Shader.SetGlobalVector("_NeonWeatherCabin0", new Vector4(profile.bottomY,profile.bottomZ,profile.rise,profile.rake));
            Vector4 cabin=CabinBounds;
            Shader.SetGlobalVector("_NeonWeatherCabin1", new Vector4(cabin.x,cabin.y,cabin.z,1));
            Shader.SetGlobalFloat("_NeonWeatherCabinRear",cabin.w);
        }
        if (ambientId != null)
        {
            var camera = Camera.main;
            bool near = camera != null && (camera.transform.position - transform.position).sqrMagnitude < 85 * 85;
            if (rig.activeSelf != near) rig.SetActive(near);
            if (!near) return;
            // Civilian cars need the costly surface sampling only once their
            // individual drops could actually be visible. Stagger wet builds
            // when a group of cars enters range at the same time.
            if (ambientBeadSource != null && exteriorBeads == null && NeonWeatherSystem.Wetness > .03f &&
                (camera.transform.position - transform.position).sqrMagnitude < 30 * 30 && ambientBeadBuildFrame != Time.frameCount)
            {
                ambientBeadBuildFrame = Time.frameCount;
                exteriorBeads = gameObject.AddComponent<NeonVehicleRainBeads>();
                exteriorBeads.Configure(ambientBeadSource, transform, id, ambientHeight);
            }
        }
        // Display cars indoors keep their parked blades; rain never follows an interior camera.
        if (Time.time >= nextShelter)
        {
            nextShelter = Time.time + .1f;
            sheltered = NeonWeatherSystem.Instance == null || NeonWeatherSystem.Instance.HasRoof(transform.TransformPoint(profile.Point(new Vector2(.5f, .7f))), transform);
        }
        float dt = Mathf.Min(Time.deltaTime, .1f);
        float arrivingRain = sheltered || NeonWeatherSystem.Instance == null ? 0 : NeonWeatherSystem.Instance.CurrentRain;
        waterRemaining = arrivingRain > .001f ? 26f : Mathf.Max(0, waterRemaining - dt);
        float nextPhase = phase;
        var mode = ambientId == null ? NeonWeatherSettings.Wipers : !automatic || sheltered || NeonWeatherSettings.RainAmount <= 0
            ? NeonWeatherSettings.WiperMode.Off : NeonWeatherSettings.RainAmount > .65f ? NeonWeatherSettings.WiperMode.Fast : NeonWeatherSettings.WiperMode.Slow;
        if (mode != NeonWeatherSettings.WiperMode.Off)
        {
            stopping = true;
            nextPhase += dt / (mode == NeonWeatherSettings.WiperMode.Slow ? 1.65f : .72f);
        }
        else if (stopping)
        {
            nextPhase = Mathf.Min(1, phase + dt / 1.1f);
            stopping = nextPhase < 1;
        }

        // Include the reversal itself when a frame straddles the end of a stroke.
        float turn = (Mathf.Floor(phase * 2) + 1) * .5f;
        if (nextPhase > turn)
        {
            float first = dt * (turn - phase) / (nextPhase - phase);
            AdvanceGlass(turn, first, arrivingRain);
            dt -= first;
        }
        AdvanceGlass(nextPhase, dt, arrivingRain);
        phase = Mathf.Repeat(nextPhase, 1);
        if (filmRenderer != null) filmRenderer.enabled = waterRemaining > 0 && maskA != null;
    }
    void AdvanceGlass(float nextPhase, float dt, float arrivingRain)
    {
        float previousAngle = angle;
        angle = AngleForPhase(nextPhase);
        Array.Copy(bladeNow, bladeBefore, bladeNow.Length);
        PositionBlades();
        if (dt <= 0 || waterRemaining <= 0) return;
        if (maskA == null)
        {
            // A dry civilian spawn never allocates GPU textures. When several
            // wet cars enter range together, initialize just one per frame.
            if (ambientMaskBuildFrame == Time.frameCount) return;
            ambientMaskBuildFrame = Time.frameCount;
            CreateMasks();
        }

        var body = car != null ? car.GetComponent<Rigidbody>() : npc != null ? npc.Body : null;
        if (angle >= 103 && previousAngle < 103 && NeonWeatherSystem.Instance != null)
        {
            for (int i = 0; i < bladeNow.Length; i++)
            {
                Vector2 tip = new Vector2(bladeNow[i].z / profile.width, bladeNow[i].w / profile.Height);
                Vector3 point = transform.TransformPoint(profile.Point(tip) + new Vector3(0, .012f, .018f));
                NeonWeatherSystem.Instance.EmitWiperRunoff(point, transform.right * (i == 0 ? -1 : 1),
                    body != null ? body.GetPointVelocity(point) : Vector3.zero);
            }
        }
        maskMaterial.SetFloat("_Delta", dt);
        maskMaterial.SetFloat("_Rain", arrivingRain);
        maskMaterial.SetFloat("_Clock", Time.time);
        maskMaterial.SetVector("_GlassSize", new Vector4(profile.width, profile.Height, 0, 0));
        maskMaterial.SetVectorArray("_BladeNow", bladeNow);
        maskMaterial.SetVectorArray("_BladeBefore", bladeBefore);
        maskMaterial.SetFloat("_Wiping", Mathf.Abs(angle - previousAngle) > .0001f ? 1 : 0);
        Graphics.Blit(maskA, maskB, maskMaterial);
        var swap = maskA; maskA = maskB; maskB = swap;
        glassMaterial.SetTexture("_DropMask", maskA);
        glassMaterial.SetVector("_GlassSize", new Vector4(profile.width, profile.Height, 0, 0));
        glassMaterial.SetFloat("_Clock", Time.time);
        glassMaterial.SetFloat("_Airflow", body != null ? Mathf.Clamp01(transform.InverseTransformDirection(body.linearVelocity).z / 35) : 0);
    }
    public static float AngleForPhase(float value) => Mathf.Lerp(6, 108, .5f - .5f * Mathf.Cos(Mathf.Repeat(value, 1) * Mathf.PI * 2));
    void Rebuild(string id)
    {
        if (rig != null) Destroy(rig); if (glassMesh != null) Destroy(glassMesh);
        vehicleId = id; profile = Profile(id); phase = 0; angle = 6; stopping = false;
        profile.bottomY += ambientHeight;
        Transform source = ambientId == null ? transform.Find("Selected car - " + id) : transform;
        originalWipers = ambientId != null || source == null ? null :
            source.GetComponent<M5F90Visuals>()?.WeatherWipers ??
            source.GetComponent<SkylineRB26Visuals>()?.WeatherWipers;
        GlassProfile fitted = default;
        FittedToModel = source != null && TryFitGlass(source, out fitted);
        if (FittedToModel) profile = fitted;
        if (npc != null) ambientBeadSource = source;
        else
        {
            if (exteriorBeads == null) exteriorBeads = gameObject.AddComponent<NeonVehicleRainBeads>();
            exteriorBeads.Configure(source, transform, id, ambientHeight);
        }
        if (maskA != null) { ClearMask(maskA); ClearMask(maskB); }
        waterRemaining = 0;
        rig = new GameObject("Weather windshield and animated wipers · " + id); rig.transform.SetParent(transform, false);
        var surface = new GameObject("Rain film on front glass"); surface.transform.SetParent(rig.transform, false);
        var vertices = new Vector3[13 * 9]; var uv = new Vector2[vertices.Length]; var triangles = new int[12 * 8 * 6];
        for (int y = 0; y <= 8; y++) for (int x = 0; x <= 12; x++)
        { int i = y * 13 + x; uv[i] = new Vector2(x / 12f, y / 8f); vertices[i] = profile.Point(uv[i]); }
        int t = 0;
        for (int y = 0; y < 8; y++) for (int x = 0; x < 12; x++)
        { int a = y * 13 + x; triangles[t++] = a; triangles[t++] = a + 13; triangles[t++] = a + 1; triangles[t++] = a + 1; triangles[t++] = a + 13; triangles[t++] = a + 14; }
        glassMesh = new Mesh { name = "Curved front windshield rain film" }; glassMesh.vertices = vertices; glassMesh.uv = uv; glassMesh.triangles = triangles; glassMesh.RecalculateNormals(); glassMesh.RecalculateBounds();
        surface.AddComponent<MeshFilter>().sharedMesh = glassMesh;
        filmRenderer = surface.AddComponent<MeshRenderer>(); filmRenderer.sharedMaterial = glassMaterial; filmRenderer.shadowCastingMode = ShadowCastingMode.Off;
        for (int i = 0; i < 2 && originalWipers == null; i++)
        {
            arms[i] = MakeBladePart("Wiper arm " + i, new Vector3(.012f, .012f, 1));
            blades[i] = MakeBladePart("Wiper rubber blade " + i, new Vector3(.018f, .014f, 1));
        }
        PositionBlades(); nextShelter = 0;
    }
    bool TryFitGlass(Transform source, out GlassProfile fitted)
    {
        fitted = default;
        var points = new List<Vector3>();
        // Only genuine glass submeshes, forward of the driver, with windshield-facing normals.
        // Body paint, side/rear windows and lenses never contribute to this fit.
        foreach (var filter in source.GetComponentsInChildren<MeshFilter>(true))
        {
            Mesh mesh = filter.sharedMesh; var renderer = filter.GetComponent<Renderer>();
            if (mesh == null || !mesh.isReadable || renderer == null || rig != null && filter.transform.IsChildOf(rig.transform)) continue;
            var materials = renderer.sharedMaterials;
            Vector3[] vertices = null;
            for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
            {
                string label = materials[sub] != null ? materials[sub].name.ToLowerInvariant() : "";
                if (!label.Contains("glass") && !label.Contains("window") && !label.Contains("windscreen")) continue;
                if (label.Contains("light") || label.Contains("lamp") || label.Contains("mirror")) continue;
                if (vertices == null) vertices = mesh.vertices;
                int[] indices = mesh.GetTriangles(sub);
                Matrix4x4 matrix = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    Vector3 a = matrix.MultiplyPoint3x4(vertices[indices[i]]), b = matrix.MultiplyPoint3x4(vertices[indices[i+1]]), c = matrix.MultiplyPoint3x4(vertices[indices[i+2]]);
                    Vector3 mid = (a + b + c) / 3, n = Vector3.Cross(b - a, c - a).normalized;
                    if (mid.z < .12f || mid.z > 1.45f || mid.y < -.13f + ambientHeight || mid.y > 1.1f + ambientHeight || Mathf.Abs(mid.x) > .8f) continue;
                    if (Mathf.Abs(n.z) < .32f || Mathf.Abs(n.y) < .28f || Mathf.Abs(n.x) > .6f || n.z * n.y < 0) continue;
                    points.Add(a); points.Add(b); points.Add(c);
                }
            }
        }
        if (points.Count < 12) return false;
        points.Sort((a,b) => a.y.CompareTo(b.y));
        float low = points[Mathf.FloorToInt(points.Count*.03f)].y, high = points[Mathf.FloorToInt(points.Count*.97f)].y;
        if (high - low < .28f || high - low > .9f) return false;
        float sy = 0, sz = 0, syy = 0, syz = 0, lower = 0, upper = 0; int count = 0;
        foreach (var p in points)
        {
            if (p.y < low || p.y > high) continue;
            sy += p.y; sz += p.z; syy += p.y*p.y; syz += p.y*p.z; count++;
            if (p.y < Mathf.Lerp(low,high,.35f)) lower = Mathf.Max(lower,Mathf.Abs(p.x));
            if (p.y > Mathf.Lerp(low,high,.7f)) upper = Mathf.Max(upper,Mathf.Abs(p.x));
        }
        if (count < 9 || lower < .42f || upper < .38f) return false;
        float slope = (count*syz-sy*sz)/Mathf.Max(.0001f,count*syy-sy*sy);
        if (slope > -.4f || slope < -2.7f) return false;
        float intercept = (sz-slope*sy)/count;
        fitted = new GlassProfile(lower*1.96f,upper*1.96f,low+.004f,intercept+slope*low-.015f,high-low,slope*(high-low));
        return true;
    }
    Transform MakeBladePart(string label, Vector3 scale)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = label; go.transform.SetParent(rig.transform, false);
        var collider = go.GetComponent<Collider>(); collider.enabled = false; Destroy(collider);
        go.transform.localScale = scale; go.GetComponent<Renderer>().sharedMaterial = bladeMaterial;
        go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off; return go.transform;
    }
    Vector2 UVPoint(int index, float radius)
    {
        float radians = angle * Mathf.Deg2Rad;
        return new Vector2(index == 0 ? .14f : .59f, -.012f) + new Vector2(Mathf.Cos(radians) * radius / profile.width, Mathf.Sin(radians) * radius / profile.Height);
    }
    void PositionBlades()
    {
        for (int i = 0; i < 2; i++)
        {
            Vector2 start, tip;
            if (originalWipers != null)
            {
                originalWipers[i].Pose((angle - 6) / 102, transform, out var bladeStart, out var bladeTip);
                start = profile.Project(bladeStart);
                tip = profile.Project(bladeTip);
            }
            else
            {
                float length = Mathf.Min(.72f, profile.Height * .93f);
                start = UVPoint(i, length * .27f);
                tip = UVPoint(i, length);
                Vector3 offset = new Vector3(0, .007f, .007f);
                Segment(arms[i], profile.Point(UVPoint(i, 0)) + offset, profile.Point(UVPoint(i, length * .56f)) + offset, .011f);
                Segment(blades[i], profile.Point(start) + offset, profile.Point(tip) + offset, .018f);
            }
            bladeNow[i] = new Vector4(start.x * profile.width, start.y * profile.Height, tip.x * profile.width, tip.y * profile.Height);
        }
    }
    static void Segment(Transform part, Vector3 a, Vector3 b, float width)
    {
        if (part == null) return;
        part.localPosition = (a + b) * .5f; part.localRotation = Quaternion.LookRotation(b - a, Vector3.up);
        part.localScale = new Vector3(width, .012f, Vector3.Distance(a, b));
    }
    void FixedUpdate()
    {
        if (npc != null && NeonWeatherSystem.Instance != null)
        {
            for (int i = 0; i < 4; i++)
            {
                var wheel = npc.GetVisualWheelCollider(i);
                if (wheel == null || !wheel.GetGroundHit(out WheelHit contact)) continue;
                NeonWeatherSystem.Instance.EmitTyreSpray(contact.point, contact.normal, npc.Body.GetPointVelocity(contact.point),
                    NeonWeatherSystem.VisualWetness, Time.fixedDeltaTime, ref sprayRemainders[i]);
            }
            return;
        }
        if (car == null || car.wheels == null || NeonWeatherSystem.Instance == null) return;
        var body = car.GetComponent<Rigidbody>();
        for (int i = 0; i < car.wheels.Length && i < sprayRemainders.Length; i++)
        {
            var wheel = car.wheels[i]?.collider;
            if (wheel == null || !wheel.GetGroundHit(out WheelHit hit) || hit.force < 30) continue;
            float wet = NeonWeatherSystem.ContactSprayWetness(hit.collider, hit.point);
            NeonWeatherSystem.Instance.EmitTyreSpray(hit.point, hit.normal, body.GetPointVelocity(hit.point), wet, Time.fixedDeltaTime, ref sprayRemainders[i]);
        }
    }
    void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (Time.unscaledTime > noticeUntil || NeonPauseMenu.IsPaused) return;
        if (hint == null) { hint = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.MiddleCenter }; }
        GUI.Box(new Rect(Screen.width * .5f - 150, Screen.height - 115, 300, 34), "Scheibenwischer: " + NeonWeatherSettings.WiperLabel, hint);
    }
    void OnDestroy()
    {
        if (ambientId == null) Shader.SetGlobalVector("_NeonWeatherCabin1",Vector4.zero);
        if(exteriorBeads!=null)Destroy(exteriorBeads);
        if (rig != null) Destroy(rig); if (glassMesh != null) Destroy(glassMesh);
        if (glassMaterial != null) Destroy(glassMaterial); if (maskMaterial != null) Destroy(maskMaterial); if (bladeMaterial != null) Destroy(bladeMaterial);
        if (maskA != null) { maskA.Release(); Destroy(maskA); } if (maskB != null) { maskB.Release(); Destroy(maskB); }
    }
}
