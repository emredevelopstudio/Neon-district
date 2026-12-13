using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Brand-typical live centre screens instead of the developer-style pixel-text pages:
//  BMW M8 (iDrive 7 style), Porsche 911 GT3 RS (PCM 6 style), Porsche 911 GT2 RS (PCM 4 style),
//  Mercedes S65 W222 (COMAND style). Pictures and layout: StreamingAssets/Fahrzeuginnenraum/
//  Bildschirme/<id>-bildschirm.txt + PNGs (Tools/Fahrzeuginnenraum/bildschirme_live.py).
// The original display components keep their page state (NeonTwoCarCockpitControls still switches
// CAR/STATUS); only the surface shows the new picture. -neon-screens-off disables this.
public sealed class NeonCabinScreens : MonoBehaviour
{
    public static string Status = "";
    static bool off;
    PrototypeCarController car; float nextCheck; readonly HashSet<string> failed = new HashSet<string>();

    sealed class Ziel { public string Id, PageType, Material, Name, Layout, Hide; public bool Exclusive; }
    static readonly Ziel[] Ziele = {
        // Exclusive: the original component only drives this surface, so it can stop drawing.
        new Ziel { Id = "bmw_m8_f92", PageType = "M8CockpitDisplay", Name = "M8 iDrive screen", Exclusive = true },
        new Ziel { Id = "porsche_911_gt2_rs", PageType = "PorscheGt2CockpitDisplay", Material = "GT2 RS PCM touchscreen" },
        new Ziel { Id = "porsche_911_gt3_rs_992", PageType = "PorscheGt3RsCockpit", Material = "GT3 RS live PCM surface", Exclusive = true },
        new Ziel { Id = "mercedes_s65_w222", Material = "S65 live display 1" },
        // Instrument cluster (BMW Live Cockpit style): own layout file, no pages.
        new Ziel { Id = "bmw_m8_f92", PageType = "M8Gt2Dashboard", Name = "M8 live instruments", Layout = "bmw_m8_f92-kombi", Exclusive = true },
        // GT2 RS round instruments: real 991.2 GT2 RS dial faces with live needles (left speedo, centre rev counter,
        // right temperature/fuel). PorscheGt2CockpitDisplay keeps running for its page state.
        // M5 F90 (facelift): same BMW Live Cockpit Professional as the M8 -> the real M8/M5 cluster picture.
        new Ziel { Id = "bmw_m5_f90", PageType = "M8Gt2Dashboard", Name = "M8 live instruments", Layout = "bmw_m5_f90-kombi", Exclusive = true },
        // M5 centre screen: the donor cabin's BMW sport displays in German, live clock, PS/Nm needles.
        new Ziel { Id = "bmw_m5_f90", Name = "f_bmw_f90_m5_073_hpdisplay2_001_0", Layout = "bmw_m5_f90-mitte" },
        new Ziel { Id = "porsche_911_gt2_rs", Name = "GT2 RS instrument 0", Layout = "porsche_911_gt2_rs-speedo" },
        new Ziel { Id = "porsche_911_gt2_rs", Name = "GT2 RS instrument 1", Layout = "porsche_911_gt2_rs-tacho" },
        new Ziel { Id = "porsche_911_gt2_rs", Name = "GT2 RS instrument 2", Layout = "porsche_911_gt2_rs-rechts" },
        // Lamborghini SVJ (owner 27.11.2026: "Tacho funktioniert nicht wie beim echten SVJ"): the model's own Corsa display
        // (original UVs) with the rev segments lighting up to the current rpm, the gear large and red in the centre and the
        // speed in front of "km/h". The game's SVJDashboard overlays (gear/speed quads, drawn as red/white blocks) go.
        new Ziel { Id = "lamborghini_svj", PageType = "SVJDashboard", Material = "display", Layout = "lamborghini_svj-kombi", Exclusive = true, Hide = "SVJ speed,SVJ gear" },
    };

    void Awake() { off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-screens-off") >= 0; }

    void LateUpdate()
    {
        if (off || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .5f;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        if (car == null) return;
        var sel = car.GetComponent<VillaVehicleSelection>();
        string id = sel != null ? sel.ActiveVehicleId : null;
        var holder = car.transform.Find("Selected car - " + id);
        if (holder == null) return;
        foreach (var ziel in Ziele)
        {
            if (ziel.Id != id) continue;
            string key = ziel.Layout ?? id;
            if (failed.Contains(holder.GetEntityId().ToString() + key)) continue;
            Renderer target = null;
            foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = r.sharedMaterial;
                if (ziel.Name != null ? r.name == ziel.Name : m != null && m.name == ziel.Material) { target = r; break; }
            }
            if (target == null || target.GetComponent<NeonScreenDriver>() != null) continue;
            Component pager = null;
            if (ziel.PageType != null)
            {
                var t = Type.GetType(ziel.PageType + ", Assembly-CSharp");
                if (t != null) pager = holder.GetComponentInChildren(t, true);
            }
            var drv = target.gameObject.AddComponent<NeonScreenDriver>();
            string err = drv.Init(key, target, holder, car, pager);
            if (err != null)
            {
                Destroy(drv); failed.Add(holder.GetEntityId().ToString() + key);
                Status = key + ": " + err; Debug.LogWarning("Cabin screens " + Status); continue;
            }
            if (ziel.Exclusive && pager is Behaviour b) b.enabled = false;
            if (ziel.Hide != null)
                foreach (Transform ch in target.transform)
                    if (Array.IndexOf(ziel.Hide.Split(','), ch.name) >= 0) ch.gameObject.SetActive(false);
            Status = key + ": " + drv.Info; Debug.Log("Cabin screens " + Status);
        }

    }
}

// Owns the screen texture of one car; destroyed with the car.
public sealed class NeonScreenDriver : MonoBehaviour
{
    public static bool TestDrive;   // QA: show driving values (127 km/h, 5.400 U/min, 4th gear, low beam)
    public string Info = "";
    NeonScreenLayout layout; Texture2D tex; Material mat; Mesh mesh; Renderer target;
    Component pager; PropertyInfo pageProp; PrototypeCarController car; NeonVehicleLightingSystem lights;
    Color32[] px; string lastKey; float next;
    int draws; double drawMs, drawMax; string carId;
    // Needles as real geometry over the dial, turned every frame (smooth, like a stepper-motor needle).
    sealed class Hand { public NeonScreenLayout.Needle N; public Mesh Mesh; public float Angle = float.NaN; }
    readonly List<Hand> hands = new List<Hand>(); readonly List<GameObject> handObjects = new List<GameObject>();
    Vector3 planeP0, planeN; float minX, maxX, minY, maxY; bool needles3D; Material capMat; readonly List<Material> handMats = new List<Material>();

    public string Init(string id, Renderer r, Transform holder, PrototypeCarController c, Component pg)
    {
        layout = NeonScreenLayout.Get(id, out string err);
        if (layout == null) return err;
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit == null) return "Unlit fehlt";
        var mf = r.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return "kein Mesh";
        target = r; car = c; pager = pg; carId = id;
        pageProp = pg != null ? pg.GetType().GetProperty("Page", BindingFlags.Public | BindingFlags.Instance) : null;
        // UVs from the surface's extent in car space: the picture reads left-to-right for the
        // driver and stands upright, whatever the source UVs were.
        if (mf.sharedMesh.isReadable && !layout.ModelUv)
        {
            mesh = Instantiate(mf.sharedMesh); mesh.name = mf.sharedMesh.name + " Markenbildschirm";
            var v = mesh.vertices; var p = new Vector3[v.Length];
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (int i = 0; i < v.Length; i++) { p[i] = holder.InverseTransformPoint(r.transform.TransformPoint(v[i])); min = Vector3.Min(min, p[i]); max = Vector3.Max(max, p[i]); }
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++) uv[i] = new Vector2(Mathf.InverseLerp(min.x, max.x, p[i].x), Mathf.InverseLerp(min.y, max.y, p[i].y));
            mesh.uv = uv; mf.sharedMesh = mesh;
            var size = max - min;
            if (layout.Needles.Count > 0) needles3D = BuildHands(holder, p, min, max, unlit);
            Info = "Flaeche " + size.x.ToString("F3", CultureInfo.InvariantCulture) + " x " + new Vector2(size.y, size.z).magnitude.ToString("F3", CultureInfo.InvariantCulture) + " m, Bild " + layout.W + "x" + layout.H;
        }
        else Info = "Original-UV, Bild " + layout.W + "x" + layout.H;
        var orig = r.sharedMaterial;
        tex = new Texture2D(layout.W, layout.H, TextureFormat.RGBA32, true, false)
        { name = id + " Markenbildschirm", filterMode = FilterMode.Trilinear, anisoLevel = 8, wrapMode = TextureWrapMode.Clamp };
        // model UVs may run outside 0..1 (SVJ display: V 0..-1, the original texture repeats)
        if (layout.ModelUv) tex.wrapMode = TextureWrapMode.Repeat;
        px = new Color32[layout.W * layout.H];
        mat = new Material(unlit) { name = id + " Markenbildschirm" };
        mat.SetTexture("_BaseMap", tex); mat.mainTexture = tex;
        mat.SetColor("_BaseColor", new Color(layout.Level, layout.Level, layout.Level, 1f));
        // model UVs: glTFast flips V with the material's texture transform (SVJ display UVs run 0..-1) - take it over
        if (layout.ModelUv && orig != null)
            foreach (var prop in new[] { "baseColorTexture", "_BaseMap", "_MainTex" })
                if (orig.HasProperty(prop)) { mat.SetTextureScale("_BaseMap", orig.GetTextureScale(prop)); mat.SetTextureOffset("_BaseMap", orig.GetTextureOffset(prop)); Info += ", UV-Transform " + orig.GetTextureScale(prop) + " " + orig.GetTextureOffset(prop); break; }
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
        r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
        Draw(true);
        return null;
    }

    void LateUpdate()
    {
        if (target == null || layout == null) return;
        if (target.sharedMaterial != mat) target.sharedMaterial = mat;
        if (needles3D)
        {
            // Needles follow their display: hidden with it, and on a digital screen also with the engine off (screen dark).
            bool show = target.enabled && target.gameObject.activeInHierarchy && !target.forceRenderingOff;
            for (int i = 0; i < handObjects.Count; i++)
            {
                var nd = hands[i / 2].N;                           // two objects per needle: hand, cap
                bool on = show && (!(nd.Power || nd.Torque) || car.EngineRunning || TestDrive) && (nd.Cap > 0f || i % 2 == 0);
                if (handObjects[i] != null && handObjects[i].activeSelf != on) handObjects[i].SetActive(on);
            }
            TurnHands();
        }
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + (layout.HasNeedles && !needles3D ? .066f : .12f);
        Draw(false);
    }

    // Texture pixel (image coordinates) -> point on the dial surface in holder space, lifted towards the driver.
    Vector3 OnDial(float px, float py, float lift)
    {
        float x = Mathf.Lerp(minX, maxX, px / layout.W), y = Mathf.Lerp(maxY, minY, py / layout.H);
        float z = planeP0.z - (planeN.x * (x - planeP0.x) + planeN.y * (y - planeP0.y)) / planeN.z;
        return new Vector3(x, y, z) + planeN * lift;
    }

    bool BuildHands(Transform holder, Vector3[] p, Vector3 min, Vector3 max, Shader unlit)
    {
        // Plane through the surface (three vertices spanning it); normal towards the driver (-z).
        Vector3 a = p[0], b = p[0], c = p[0];
        foreach (var q in p) if ((q - a).sqrMagnitude > (b - a).sqrMagnitude) b = q;
        float best = 0f;
        foreach (var q in p) { float ar = Vector3.Cross(b - a, q - a).sqrMagnitude; if (ar > best) { best = ar; c = q; } }
        var n = Vector3.Cross(b - a, c - a).normalized;
        if (n.sqrMagnitude < .5f || Mathf.Abs(n.z) < .2f) return false;
        if (n.z > 0f) n = -n;
        planeP0 = a; planeN = n; minX = min.x; maxX = max.x; minY = min.y; maxY = max.y;
        capMat = new Material(unlit) { name = carId + " Zeigerkappe" };
        capMat.SetColor("_BaseColor", new Color(.15f, .15f, .16f, 1f));   // same tone as the painted cap (38,38,40)
        foreach (var nd in layout.Needles)
        {
            Color col = nd.Col;
            var hm = new Material(unlit) { name = carId + " Zeiger" };
            hm.SetColor("_BaseColor", new Color(col.r * layout.Level, col.g * layout.Level, col.b * layout.Level, 1f));
            if (hm.HasProperty("_Cull")) hm.SetFloat("_Cull", 0f);
            handMats.Add(hm);
            var go = new GameObject(carId + " Zeiger"); go.transform.SetParent(holder, false);
            var m = new Mesh { name = carId + " Zeiger" }; m.MarkDynamic();
            m.vertices = new Vector3[5]; m.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 3, 4 };
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = hm; mr.shadowCastingMode = ShadowCastingMode.Off;
            handObjects.Add(go); hands.Add(new Hand { N = nd, Mesh = m });
            // Hub cap: fixed disc just above the needle.
            var cg = new GameObject(carId + " Zeigerkappe"); cg.transform.SetParent(holder, false);
            var cm = new Mesh { name = carId + " Zeigerkappe" }; const int seg = 20;
            var cv = new Vector3[seg + 1]; var ct = new List<int>();
            cv[0] = OnDial(nd.Cx, nd.Cy, .0026f);
            for (int i = 0; i < seg; i++)
            {
                float t = i * Mathf.PI * 2f / seg;
                cv[i + 1] = OnDial(nd.Cx + Mathf.Cos(t) * nd.Cap, nd.Cy + Mathf.Sin(t) * nd.Cap, .0026f);
                int j = (i + 1) % seg + 1; ct.Add(0); ct.Add(i + 1); ct.Add(j); ct.Add(0); ct.Add(j); ct.Add(i + 1);
            }
            cm.vertices = cv; cm.triangles = ct.ToArray(); cm.RecalculateBounds();
            cg.AddComponent<MeshFilter>().sharedMesh = cm;
            var cr = cg.AddComponent<MeshRenderer>(); cr.sharedMaterial = capMat; cr.shadowCastingMode = ShadowCastingMode.Off;
            handObjects.Add(cg);
        }
        TurnHands();
        return true;
    }

    void TurnHands()
    {
        bool engine = car.EngineRunning || TestDrive;
        float kmh = TestDrive ? 127f : car.SpeedKmh, rpm = TestDrive ? 5400f : car.EngineRpm;
        float k = 1f - Mathf.Exp(-Time.deltaTime * 14f);           // light damping like a real needle
        var v = new Vector3[5];
        foreach (var h in hands)
        {
            var nd = h.N;
            float value = nd.Power ? (TestDrive ? 430f : car.CurrentEnginePowerKw * 1.35962f) : nd.Torque ? (TestDrive ? 620f : car.CurrentEngineTorqueNm) : nd.Speed ? kmh : rpm;
            float goal = nd.A0 + nd.Sweep * Mathf.Clamp01((engine ? value : 0f) / Mathf.Max(1f, nd.Max));
            h.Angle = float.IsNaN(h.Angle) || TestDrive ? goal : Mathf.Lerp(h.Angle, goal, k);
            float a = h.Angle * Mathf.Deg2Rad;
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), nrm = new Vector2(-d.y, d.x);
            float hw = nd.Width * .5f, tw = hw * .3f;
            Vector2 c = new Vector2(nd.Cx, nd.Cy), tail = c + d * nd.R0, tip = c + d * nd.R1;
            float lift = nd.Power || nd.Torque ? .0042f : .0014f;   // the M5 screen face is bent by 2.3 mm
            v[0] = nd.R0 > 0f ? OnDial(tail.x, tail.y, lift) : OnDial(c.x, c.y, lift);   // pointer without hub starts at R0
            v[1] = OnDial(tail.x + nrm.x * hw, tail.y + nrm.y * hw, lift);
            v[2] = OnDial(tip.x + nrm.x * tw, tip.y + nrm.y * tw, lift);
            v[3] = OnDial(tip.x - nrm.x * tw, tip.y - nrm.y * tw, lift);
            v[4] = OnDial(tail.x - nrm.x * hw, tail.y - nrm.y * hw, lift);
            h.Mesh.vertices = v; h.Mesh.RecalculateBounds();
        }
    }

    void Draw(bool force)
    {
        int page = 0;
        if (pageProp != null) { try { page = (int)pageProp.GetValue(pager); } catch (Exception) { page = 0; } }
        if (!layout.Pages.ContainsKey(page)) page = 0;
        if (lights == null) lights = car.GetComponent<NeonVehicleLightingSystem>();
        bool engine = car.EngineRunning;
        int speed = Mathf.Clamp(Mathf.RoundToInt(car.SpeedKmh), 0, 999);
        int rpm = Mathf.Clamp(Mathf.RoundToInt(car.EngineRpm / 100f) * 100, 0, 99900);
        string gear = car.GearLabel ?? "N";
        float frac = Mathf.Clamp01(car.EngineRpm / Mathf.Max(1f, car.MaxEngineRpm));
        int lamps = lights == null ? 0 : (lights.HeadlightsOn ? 1 : 0) | (lights.HighBeamOn ? 2 : 0) | (lights.HazardOn ? 4 : 0) | (lights.BrakeLightsOn ? 8 : 0);
        if (TestDrive) { engine = true; speed = 127; rpm = 5400; gear = "4"; frac = .72f; lamps |= 1; }
        string clock = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
        string key = page + "|" + engine + (layout.Driving ? "|" + speed + "|" + rpm + "|" + gear + "|" + lamps + "|" + layout.SweepState(page, frac) : "") + "|" + clock + (layout.HasNeedles && !needles3D ? "|" + Mathf.RoundToInt(car.EngineRpm / 40f) + "|" + Mathf.RoundToInt(car.SpeedKmh * 2f) : "");
        if (!force && key == lastKey) return;
        lastKey = key;
        string rpmText = rpm >= 1000 ? (rpm / 1000).ToString(CultureInfo.InvariantCulture) + "." + (rpm % 1000).ToString("000", CultureInfo.InvariantCulture) : rpm.ToString(CultureInfo.InvariantCulture);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        layout.Compose(px, page, engine, speed.ToString(CultureInfo.InvariantCulture), rpmText, gear, clock, lamps, frac, speed, TestDrive ? 5400f : car.EngineRpm, !needles3D);
        tex.SetPixels32(px); tex.Apply(true, false);
        double ms = watch.Elapsed.TotalMilliseconds;
        if (!force) { draws++; drawMs += ms; if (ms > drawMax) drawMax = ms; }
    }

    void OnDestroy()
    {
        if (draws > 0) Debug.Log("Cabin screens " + carId + ": " + draws + " Neuaufbauten, Mittel " + (drawMs / draws).ToString("F2", CultureInfo.InvariantCulture) + " ms, max " + drawMax.ToString("F2", CultureInfo.InvariantCulture) + " ms");
        if (tex != null) Destroy(tex);
        if (mat != null) Destroy(mat);
        if (mesh != null) Destroy(mesh);
        foreach (var go in handObjects)
            if (go != null) { var f = go.GetComponent<MeshFilter>(); if (f != null && f.sharedMesh != null) Destroy(f.sharedMesh); Destroy(go); }
        foreach (var hm in handMats) if (hm != null) Destroy(hm);
        if (capMat != null) Destroy(capMat);
    }
}

// Pictures + layout of one car's screen, loaded once. Image coordinates in the layout file are
// top-left based (like the PNGs); Unity's pixel rows run bottom-up.
public sealed class NeonScreenLayout
{
    public int W, H; public float Level = .8f; public bool ModelUv;   // modelluv: picture drawn in the model's own UV layout
    public readonly Dictionary<int, Color32[][]> Pages = new Dictionary<int, Color32[][]>();   // [0] all off, [1] all on
    sealed class Font { public Color32[] Px; public int AtlasW, CellW, CellH; public string Chars; public float[] Adv; }
    sealed class Field { public int Page, Font, X, Y; public string Value; public char Align; public Color32 Col; }
    sealed class Lamp { public int Page, Bit, X, Y, W, H; }
    public sealed class Needle { public int Page; public bool Speed, Power, Torque; public float Cx, Cy, R0, R1, A0, Sweep, Max, Width, Cap; public Color32 Col; }
    readonly List<Needle> needles = new List<Needle>();
    public IReadOnlyList<Needle> Needles => needles;
    public bool HasNeedles => needles.Count > 0;
    // Picture changes while driving (more than the clock): otherwise it is only rebuilt when the minute changes.
    public bool Driving => lamps.Count > 0 || sweeps.Count > 0 || fields.Exists(f => f.Value != "uhr");
    sealed class Sweep { public int Page, Segments; public bool Speed; public float Max; public int[] Index; public float[] Frac; }
    readonly List<Font> fonts = new List<Font>(); readonly List<Field> fields = new List<Field>();
    readonly List<Lamp> lamps = new List<Lamp>(); readonly List<Sweep> sweeps = new List<Sweep>();
    static readonly Dictionary<string, NeonScreenLayout> cache = new Dictionary<string, NeonScreenLayout>();

    public static NeonScreenLayout Get(string id, out string err)
    {
        err = null;
        if (cache.TryGetValue(id, out var l)) return l;
        string dir = Path.Combine(Application.streamingAssetsPath, "Fahrzeuginnenraum", "Bildschirme");
        string spec = Path.Combine(dir, id + "-bildschirm.txt");
        if (!File.Exists(spec)) { err = "Layout fehlt"; return null; }
        try { l = new NeonScreenLayout(); l.Load(dir, File.ReadAllLines(spec)); }
        catch (Exception e) { err = "Layout defekt: " + e.Message; return null; }
        cache[id] = l;
        return l;
    }

    static int I(string s) => int.Parse(s, CultureInfo.InvariantCulture);
    static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    static int Bit(string s) => s == "licht" ? 1 : s == "fern" ? 2 : s == "warn" ? 4 : s == "bremse" ? 8 : 0;

    static Color32[] Picture(string dir, string file, out int w, out int h)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        try
        {
            if (!t.LoadImage(File.ReadAllBytes(Path.Combine(dir, file)), false)) throw new Exception(file);
            w = t.width; h = t.height;
            return t.GetPixels32();
        }
        finally { UnityEngine.Object.Destroy(t); }
    }

    void Load(string dir, string[] lines)
    {
        var pending = new List<string[]>();
        foreach (var raw in lines)
        {
            var t = raw.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length == 0) continue;
            switch (t[0])
            {
                case "groesse": W = I(t[1]); H = I(t[2]); break;
                case "pegel": Level = F(t[1]); break;
                case "modelluv": ModelUv = true; break;
                case "seite":
                {
                    var b = Picture(dir, t[2], out int w1, out int h1); var o = Picture(dir, t[3], out int w2, out int h2);
                    if (w1 != W || h1 != H || w2 != W || h2 != H) throw new Exception("Bildgroesse " + t[2]);
                    Pages[I(t[1])] = new[] { b, o };
                    break;
                }
                case "schrift":
                {
                    var f = new Font { Px = Picture(dir, t[2], out int aw, out int ah), AtlasW = aw, Chars = t[3], CellW = I(t[4]), CellH = I(t[5]) };
                    if (ah != f.CellH || aw != f.CellW * f.Chars.Length) throw new Exception("Atlas " + t[2]);
                    f.Adv = new float[f.Chars.Length];
                    for (int i = 0; i < f.Adv.Length; i++) f.Adv[i] = F(t[6 + i]);
                    fonts.Add(f);
                    break;
                }
                case "feld":
                    fields.Add(new Field { Page = I(t[1]), Value = t[2], Font = I(t[3]), X = I(t[4]), Y = I(t[5]), Align = t[6][0],
                        Col = new Color32((byte)I(t[7]), (byte)I(t[8]), (byte)I(t[9]), 255) });
                    break;
                case "lampe": lamps.Add(new Lamp { Page = I(t[1]), Bit = Bit(t[2]), X = I(t[3]), Y = I(t[4]), W = I(t[5]), H = I(t[6]) }); break;
                case "balken": case "bogen": case "saeule": pending.Add(t); break;
                case "zeiger":
                    needles.Add(new Needle { Page = I(t[1]), Speed = t[2] == "tempo", Power = t[2] == "leistung", Torque = t[2] == "drehmoment", Cx = F(t[3]), Cy = F(t[4]), R0 = F(t[5]), R1 = F(t[6]), A0 = F(t[7]), Sweep = F(t[8]),
                        Max = F(t[9]), Width = F(t[10]), Col = new Color32((byte)I(t[11]), (byte)I(t[12]), (byte)I(t[13]), 255), Cap = F(t[14]) });
                    break;
            }
        }
        if (W <= 0 || H <= 0 || !Pages.ContainsKey(0)) throw new Exception("Seite 0 fehlt");
        foreach (var t in pending) sweeps.Add(MakeSweep(t));
    }

    // Pixels that differ between the off and on picture inside the box, sorted by how far along the
    // bar (or arc) they lie, so a reading lights them with one pass up to its fraction.
    Sweep MakeSweep(string[] t)
    {
        int page = I(t[1]);
        var pg = Pages[page]; Color32[] b = pg[0], o = pg[1];
        int x0 = I(t[2]), y0 = I(t[3]), w = I(t[4]), h = I(t[5]);
        bool arc = t[0] == "bogen", column = t[0] == "saeule";
        float cx = arc ? F(t[6]) : 0f, cy = arc ? F(t[7]) : 0f, a0 = arc ? F(t[8]) : 0f, sw = arc ? F(t[9]) : 1f;
        // saeule: vertical bar read bottom-up; y positions of n+1 equal value steps follow (curved scales).
        int steps = column ? I(t[6]) : 0; var marks = new float[steps + 1];
        for (int m = 0; m <= steps && column; m++) marks[m] = F(t[7 + m]);
        int seg = column ? 0 : I(t[arc ? 10 : 6]);
        var idx = new List<int>(); var fr = new List<float>();
        for (int y = Mathf.Max(0, y0); y < Mathf.Min(H, y0 + h); y++)
            for (int x = Mathf.Max(0, x0); x < Mathf.Min(W, x0 + w); x++)
            {
                int i = (H - 1 - y) * W + x;
                Color32 p = b[i], q = o[i];
                if (Mathf.Abs(p.r - q.r) + Mathf.Abs(p.g - q.g) + Mathf.Abs(p.b - q.b) < 3) continue;
                float f;
                if (arc)
                {
                    float a = Mathf.Atan2(y + .5f - cy, x + .5f - cx) * Mathf.Rad2Deg;
                    f = sw < 0f ? Mathf.Repeat(a0 - a, 360f) / -sw : Mathf.Repeat(a - a0, 360f) / sw;
                    if (f > 1f) continue;
                }
                else if (column)
                {
                    float yc = y + .5f; f = yc > marks[0] ? 0f : 2f;
                    for (int m = 0; m < steps; m++) if (yc <= marks[m] && yc >= marks[m + 1]) f = (m + (marks[m] - yc) / Mathf.Max(.001f, marks[m] - marks[m + 1])) / steps;
                    if (f > 1f) continue;
                }
                else f = (x + .5f - x0) / w;
                idx.Add(i); fr.Add(f);
            }
        var ia = idx.ToArray(); var fa = fr.ToArray();
        Array.Sort(fa, ia);
        int extra = column ? 8 + steps : arc ? 11 : 7;   // optional: "tempo <km/h at full scale>"
        bool own = t.Length > extra + 1 && (t[extra] == "tempo" || t[extra] == "drehzahl");
        return new Sweep { Page = page, Segments = seg, Index = ia, Frac = fa, Speed = own && t[extra] == "tempo", Max = own ? F(t[extra + 1]) : 0f };
    }

    // Visible state of the page's rpm display (lit segments), so idle wobble does not redraw.
    public int SweepState(int page, float frac)
    {
        foreach (var s in sweeps) if (s.Page == page && !s.Speed) return s.Segments > 0 ? Mathf.FloorToInt(frac * (s.Max > 0f ? 2f : 1f) * s.Segments + 1e-4f) : Mathf.RoundToInt(frac * 200f);
        return -1;
    }

    public void Compose(Color32[] px, int page, bool engine, string speed, string rpm, string gear, string clock, int lampBits, float frac, float kmh = 0f, float rpmRaw = 0f, bool drawNeedles = true)
    {
        if (!engine)
        {
            var dark = new Color32(3, 4, 6, 255);
            for (int i = 0; i < px.Length; i++) px[i] = dark;
            return;
        }
        var pg = Pages[page]; var on = pg[1];
        Array.Copy(pg[0], px, px.Length);
        foreach (var l in lamps)
        {
            if (l.Page != page || (lampBits & l.Bit) == 0) continue;
            int x0 = Mathf.Clamp(l.X, 0, W), x1 = Mathf.Clamp(l.X + l.W, 0, W);
            for (int y = Mathf.Max(0, l.Y); y < Mathf.Min(H, l.Y + l.H); y++)
            {
                int row = (H - 1 - y) * W;
                Array.Copy(on, row + x0, px, row + x0, x1 - x0);
            }
        }
        foreach (var s in sweeps)
        {
            if (s.Page != page) continue;
            float v = s.Speed ? Mathf.Clamp01(kmh / Mathf.Max(1f, s.Max)) : s.Max > 0f ? Mathf.Clamp01(rpmRaw / s.Max) : frac;
            float f = s.Segments > 0 ? Mathf.Floor(v * s.Segments + 1e-4f) / s.Segments : v;
            for (int i = 0; i < s.Frac.Length && s.Frac[i] < f; i++) px[s.Index[i]] = on[s.Index[i]];
        }
        foreach (var fd in fields)
        {
            if (fd.Page != page && fd.Page != -1) continue;
            if (fd.Value == null) continue;
            string v = fd.Value == "tempo" ? speed : fd.Value == "drehzahl" ? rpm : fd.Value == "gang" ? gear : fd.Value == "uhr" ? clock : null;
            if (v != null) Text(px, fonts[fd.Font], v, fd);
        }
        if (drawNeedles)
            foreach (var nd in needles)
                if (nd.Page == page) DrawNeedle(px, nd, nd.Speed ? kmh : rpmRaw);
    }

    // Tapered needle from the hub (R0 < 0: short tail) to R1, then the dark hub cap; antialiased by distance.
    void DrawNeedle(Color32[] px, Needle n, float value)
    {
        float a = (n.A0 + n.Sweep * Mathf.Clamp01(value / Mathf.Max(1f, n.Max))) * Mathf.Deg2Rad;
        Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), c = new Vector2(n.Cx, n.Cy);
        Vector2 p0 = c + dir * n.R0, p1 = c + dir * n.R1, seg = p1 - p0; float len2 = Mathf.Max(1e-4f, seg.sqrMagnitude);
        float hw = n.Width * .5f;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p0.x, p1.x) - hw - 1)), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(p0.x, p1.x) + hw + 1));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p0.y, p1.y) - hw - 1)), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(p0.y, p1.y) + hw + 1));
        for (int y = y0; y <= y1; y++)
        {
            // Only the span of this row that the thick segment can touch (keeps a long needle cheap).
            float yc = y + .5f, xa, xb;
            if (Mathf.Abs(seg.y) < 1e-3f) { xa = Mathf.Min(p0.x, p1.x); xb = Mathf.Max(p0.x, p1.x); }
            else
            {
                float ta = Mathf.Clamp01((yc - hw - 1f - p0.y) / seg.y), tb = Mathf.Clamp01((yc + hw + 1f - p0.y) / seg.y);
                xa = Mathf.Min(p0.x + seg.x * ta, p0.x + seg.x * tb); xb = Mathf.Max(p0.x + seg.x * ta, p0.x + seg.x * tb);
            }
            int xs = Mathf.Max(x0, Mathf.FloorToInt(xa - hw - 1f)), xe = Mathf.Min(x1, Mathf.CeilToInt(xb + hw + 1f));
            for (int x = xs; x <= xe; x++)
            {
                Vector2 q = new Vector2(x + .5f, y + .5f);
                float t = Mathf.Clamp01(Vector2.Dot(q - p0, seg) / len2);
                float d = (q - (p0 + seg * t)).magnitude, w = Mathf.Lerp(hw, hw * .36f, t);
                float cov = Mathf.Clamp01(w - d + .5f);
                if (cov <= 0f) continue;
                Blend(px, x, y, n.Col, cov);
            }
        }
        Color32 cap = new Color32(38, 38, 40, 255); int r = Mathf.CeilToInt(n.Cap + 1);
        for (int y = Mathf.Max(0, (int)n.Cy - r); y <= Mathf.Min(H - 1, (int)n.Cy + r); y++)
            for (int x = Mathf.Max(0, (int)n.Cx - r); x <= Mathf.Min(W - 1, (int)n.Cx + r); x++)
            {
                float cov = Mathf.Clamp01(n.Cap - (new Vector2(x + .5f, y + .5f) - c).magnitude + .5f);
                if (cov > 0f) Blend(px, x, y, cap, cov);
            }
    }

    void Blend(Color32[] px, int x, int y, Color32 col, float cov)
    {
        int i = (H - 1 - y) * W + x; var d = px[i];
        px[i] = new Color32((byte)(d.r + (col.r - d.r) * cov), (byte)(d.g + (col.g - d.g) * cov), (byte)(d.b + (col.b - d.b) * cov), 255);
    }

    void Text(Color32[] px, Font f, string v, Field fd)
    {
        float total = 0f;
        foreach (char ch in v) { int k = f.Chars.IndexOf(ch); if (k >= 0) total += f.Adv[k]; }
        float cur = fd.X - (fd.Align == 'r' ? total : fd.Align == 'c' ? total / 2f : 0f);
        foreach (char ch in v)
        {
            int k = f.Chars.IndexOf(ch);
            if (k < 0) continue;
            int gx = Mathf.RoundToInt(cur) - 1;
            for (int cy = 0; cy < f.CellH; cy++)
            {
                int y = fd.Y + cy;
                if ((uint)y >= (uint)H) continue;
                int row = (H - 1 - y) * W, arow = (f.CellH - 1 - cy) * f.AtlasW + k * f.CellW;
                for (int cx = 0; cx < f.CellW; cx++)
                {
                    int x = gx + cx;
                    if ((uint)x >= (uint)W) continue;
                    int a = f.Px[arow + cx].a;
                    if (a == 0) continue;
                    var d = px[row + x];
                    px[row + x] = new Color32((byte)(d.r + (fd.Col.r - d.r) * a / 255), (byte)(d.g + (fd.Col.g - d.g) * a / 255), (byte)(d.b + (fd.Col.b - d.b) * a / 255), 255);
                }
            }
            cur += f.Adv[k];
        }
    }
}
