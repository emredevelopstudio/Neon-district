using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

// New body for the Nissan Skyline GT-R R34 (id "nissan_skyline_rb26"); owner 01.12.2026: "der R34 ist net schoen", chose
// "Nissan Skyline GTR R34 V-Spec" by VTDAT23 (Sketchfab, CC BY 4.0, 433k triangles, Assetto-Corsa style hierarchy:
// WHEEL_xx / DISC_xx / SUSP_xx, STEER_HR, COCKPIT_HR, lamp meshes with emissive materials). No new Unity player build:
// the GLB in StreamingAssets/Fahrzeuge is loaded once with glTFast (like NeonE46) and placed under the R34 holder; the
// game's physics, wheel colliders, wheel poses (SkylineNeuVisuals) and tyre seating stay. The old Ruleta model, the donor
// cabin and the R34 overlays of NeonR34Lamps/NeonR34Cabin/NeonR34WheelSpokes are switched off while this body is shown.
//  - placement: true scale (the file is in metres, wheelbase 2.665 m like the real car), shifted so the mean hub matches
//    the mean wheel pivot; each steering pivot's rest position is then moved onto its model hub, so every wheel sits in
//    its own arch; tyre + rim + disc hang under the rolling pivot, caliper under the steering pivot;
//  - tyre seating: clean cylinder with the model's tyre radius round each rolling pivot;
//  - lamps: the model's lamp meshes have emissive materials that are always on in the file; here they follow the game's
//    light states (position, low, high, brake, reverse, indicators) through property blocks;
//  - cockpit: steering wheel STEER_HR turns with the steering, driver eye from the steering wheel position.
// Off switch -neon-r34body-off (old model as before).
[DefaultExecutionOrder(32060)]
public sealed class NeonR34Body : MonoBehaviour
{
    public const string Id = "nissan_skyline_rb26", FileName = "nissan_skyline_r34_vspec.glb";
    static readonly string[] Args = Environment.GetCommandLineArgs();
    static bool Has(string a) => Array.IndexOf(Args, a) >= 0;
    static readonly bool Off = Has("-neon-r34body-off");
    static string FilePath => Path.Combine(Application.streamingAssetsPath, "Fahrzeuge", FileName);
    /// <summary>The new body is (or will be) used: the old-model R34 helpers stay out of the way.</summary>
    public static bool Wanted => !Off && !failed && (fileThere ??= File.Exists(FilePath));
    static bool? fileThere;
    public static bool Active { get; private set; }
    public static string Status = "";
    public static float SteerRatio = 14f, SteerSign = -1f;   // glTF import mirrors the model: +1 turned the wheel the wrong way (photo test 01.12.)
    public static Vector3 EyeOffset = new Vector3(0f, .19f, -.52f);
    public static float LampLevel = 1f, BrakeLevel = 4f, IndicatorLevel = 1.4f;

    static GameObject template; static GLTFast.GltfImport import; static bool loading, failed;
    /// <summary>The loaded V-spec model (inactive library copy), for parked copies and the tablet picture (NeonR34Parked).</summary>
    public static GameObject Template => template;
    const BindingFlags I = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    PrototypeCarController car; VillaVehicleSelection selection; NeonVehicleLightingSystem lights; NeonCityLighting city; PrototypeFollowCamera follow;
    SkylineNeuVisuals attachedTo; GameObject body; Transform steer; Quaternion steerRest; Vector3 eye; float nextHide;
    readonly HashSet<Renderer> mine = new HashSet<Renderer>();
    readonly List<Renderer> hiddenOld = new List<Renderer>();
    sealed class Lamp { public Renderer r; public string prop; public Color on; public bool left, overlay; }
    public static Color SignalAmber = new Color(1f, .22f, .01f);
    public static float TailLevel = 2.6f, TailInner = .6f;
    Material glowMat;
    readonly Dictionary<string, List<Lamp>> lamps = new Dictionary<string, List<Lamp>>();
    MaterialPropertyBlock mpb;
    static FieldInfo fEye;

    // load at game start like NeonE46: no flash of the old body when the R34 is selected
    void Start() { if (!Off && File.Exists(FilePath) && template == null && !loading) Load(); }

    void LateUpdate()
    {
        if (Off || failed) return;
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; selection = car.GetComponent<VillaVehicleSelection>(); lights = car.GetComponent<NeonVehicleLightingSystem>(); }
        if (selection == null) return;
        if (selection.ActiveVehicleId != Id) { if (Active) Detach(); return; }
        if (template == null) { if (!loading && File.Exists(FilePath)) Load(); return; }
        var visuals = car.GetComponentInChildren<SkylineNeuVisuals>();
        if (visuals == null) { if (Active) Detach(); return; }
        if (attachedTo != visuals)
        {
            if (Active) Detach();
            var poses = typeof(SkylineNeuVisuals).GetField("poses", I)?.GetValue(visuals) as List<NeonWheelVisualPose>;
            if (poses == null || poses.Count != 4) return;
            try { Attach(visuals, poses); }
            catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); failed = true; Detach(); return; }
        }
        if (Time.unscaledTime > nextHide) { nextHide = Time.unscaledTime + 1f; HideOld(attachedTo.transform); }
        if (AB && AbStep()) return;
        foreach (var r in hiddenOld) if (r != null && r.enabled) r.enabled = false;
        Steering(); Eye(); Lights(); Tacho();
    }

    // rev counter needle (Tommy Kaira cluster, rest pose = 0): 0-3000 rpm on the first 45 degrees, then 30 degrees per 1000 rpm
    public static float TachLowDeg = 45f, TachDegPerK = 30f, TachSign = -1f;
    static readonly float TestRpm = TestValue("-neon-r34-tach");
    static readonly float TestSteer = Array.IndexOf(Args, "-neon-r34-steer") >= 0 ? TestValue("-neon-r34-steer") : -999f;   // steering wheel degrees, photo test
    static float TestValue(string flag) { int i = Array.IndexOf(Args, flag); return i >= 0 && i + 1 < Args.Length && float.TryParse(Args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : -1f; }
    Transform tach; Quaternion tachRest; Vector3 tachAxis, tachHub, tachRestPos;
    void FindTach(Transform root, Vector3 eyeWorld, System.Text.StringBuilder sb)
    {
        tach = Find(root, "ARROW_RPM"); if (tach == null) return;
        var needle = Find(tach, "rpm"); var mf = needle != null ? needle.GetComponent<MeshFilter>() : null;
        if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) { tach = null; return; }
        // the needle is a long thin plate: its normal (= the dial normal) is the direction of least spread (PCA)
        var frame = tach.parent; if (frame == null) { tach = null; return; }
        var v = mf.sharedMesh.vertices; var pts = new Vector3[v.Length]; Vector3 m = Vector3.zero;
        for (int i = 0; i < v.Length; i++) { pts[i] = frame.InverseTransformPoint(needle.TransformPoint(v[i])); m += pts[i]; }
        if (v.Length < 4) { tach = null; return; }
        m /= v.Length; float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
        foreach (var q0 in pts) { var q = q0 - m; xx += q.x * q.x; xy += q.x * q.y; xz += q.x * q.z; yy += q.y * q.y; yz += q.y * q.z; zz += q.z * q.z; }
        Vector3 Mul(Vector3 a) => new Vector3(xx * a.x + xy * a.y + xz * a.z, xy * a.x + yy * a.y + yz * a.z, xz * a.x + yz * a.y + zz * a.z);
        Vector3 e1 = new Vector3(.577f, .577f, .577f); for (int k = 0; k < 60; k++) e1 = Mul(e1).normalized;
        float l1 = Vector3.Dot(e1, Mul(e1));
        Vector3 e2 = Vector3.Cross(e1, Mathf.Abs(e1.y) < .9f ? Vector3.up : Vector3.right).normalized;
        for (int k = 0; k < 60; k++) { var a = Mul(e2) - e1 * (l1 * Vector3.Dot(e1, e2)); a -= e1 * Vector3.Dot(a, e1); if (a.sqrMagnitude < 1e-20f) break; e2 = a.normalized; }
        Vector3 n = Vector3.Cross(e1, e2).normalized;
        if (n.sqrMagnitude < .5f) { tach = null; return; }
        // axis pointing away from the driver: a positive angle then turns the needle clockwise as he sees it
        if (Vector3.Dot(frame.TransformDirection(n), eyeWorld - frame.TransformPoint(m)) > 0f) n = -n;
        var cap = Find(tach, "base_rpm"); var cf = cap != null ? cap.GetComponent<MeshFilter>() : null; Vector3 hub = Vector3.zero; int hn = 0;
        if (cf != null && cf.sharedMesh != null && cf.sharedMesh.isReadable) foreach (var q in cf.sharedMesh.vertices) { hub += frame.InverseTransformPoint(cap.TransformPoint(q)); hn++; }
        if (hn == 0)
        {   // no cap: the needle end farther from its own centre along the long axis is the tip, the other one the hub
            float lo = float.MaxValue, hi = float.MinValue; foreach (var q in pts) { float d = Vector3.Dot(q - m, e1); lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d); }
            hub = m + e1 * (Mathf.Abs(lo) < Mathf.Abs(hi) ? lo : hi);
        }
        else hub /= hn;
        // better axis: normal of the dial face (GEO_Dials / GEO_Dials_Background) within 4 cm of the hub
        Vector3 dn = Vector3.zero; var cockpit = tach; while (cockpit.parent != null && cockpit.name != "COCKPIT_HR") cockpit = cockpit.parent;
        foreach (var dname in new[] { "GEO_Dials_Background", "GEO_Dials" })
        {
            var dt = Find(cockpit, dname); var df = dt != null ? dt.GetComponent<MeshFilter>() : null; if (df == null || df.sharedMesh == null || !df.sharedMesh.isReadable) continue;
            var dv = df.sharedMesh.vertices; var dtri = df.sharedMesh.triangles;
            for (int i = 0; i + 2 < dtri.Length; i += 3)
            {
                Vector3 a = frame.InverseTransformPoint(dt.TransformPoint(dv[dtri[i]])), b = frame.InverseTransformPoint(dt.TransformPoint(dv[dtri[i + 1]])), c = frame.InverseTransformPoint(dt.TransformPoint(dv[dtri[i + 2]]));
                if (((a + b + c) / 3f - hub).magnitude > .04f) continue;
                var f = Vector3.Cross(b - a, c - a); dn += Vector3.Dot(f, n) >= 0f ? f : -f;
            }
            if (dn.sqrMagnitude > 1e-14f) break;
        }
        if (dn.sqrMagnitude > 1e-14f) n = dn.normalized;
        if (Vector3.Dot(frame.TransformDirection(n), eyeWorld - frame.TransformPoint(hub)) > 0f) n = -n;
        tachAxis = n; tachHub = hub; tachRest = tach.localRotation; tachRestPos = tach.localPosition;
        sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " Drehzahlnadel Achse ({0:F2},{1:F2},{2:F2}) Nabe ({3:F3},{4:F3},{5:F3}) Knoten-Abstand {6:F3}", n.x, n.y, n.z, hub.x, hub.y, hub.z, (tachRestPos - hub).magnitude);
    }
    void Tacho()
    {
        if (tach == null) return;
        float rpm = TestRpm >= 0f ? TestRpm : Mathf.Max(0f, car.EngineRpm);
        rpm = Mathf.Min(rpm, 10000f); float deg = rpm < 3000f ? TachLowDeg * rpm / 3000f : TachLowDeg + TachDegPerK * (rpm - 3000f) / 1000f;
        var R = Quaternion.AngleAxis(TachSign * deg, tachAxis);
        tach.localPosition = tachHub + R * (tachRestPos - tachHub); tach.localRotation = R * tachRest;
    }

    async void Load()
    {
        loading = true;
        try
        {
            import = new GLTFast.GltfImport();
            if (!await import.LoadFile(FilePath)) { Status = "Laden fehlgeschlagen"; failed = true; return; }
            var shelf = new GameObject("Neon R34 body library"); DontDestroyOnLoad(shelf); shelf.SetActive(false);
            var t = new GameObject("R34 V-spec Vorlage"); t.transform.SetParent(shelf.transform, false);
            if (!await import.InstantiateMainSceneAsync(t.transform)) { Status = "Instanz fehlgeschlagen"; failed = true; return; }
            template = t; Status = "geladen";
            Debug.Log("R34 Karosserie geladen: " + t.GetComponentsInChildren<Renderer>(true).Length + " Renderer");
        }
        catch (Exception e) { Status = "Ladefehler: " + e.Message; failed = true; Debug.LogException(e); }
        finally { loading = false; }
    }

    static bool Under(Transform t, string prefix) { for (; t != null; t = t.parent) if (t.name.StartsWith(prefix, StringComparison.Ordinal)) return true; return false; }
    static Transform Find(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform c in root) { var f = Find(c, name); if (f != null) return f; }
        return null;
    }

    void Attach(SkylineNeuVisuals visuals, List<NeonWheelVisualPose> poses)
    {
        var h = visuals.transform; var sb = new System.Text.StringBuilder("R34 Karosserie:"); var ci = System.Globalization.CultureInfo.InvariantCulture;
        var seating = typeof(SkylineNeuVisuals).GetField("seating", I)?.GetValue(visuals) as NeonTyreSeating;
        if (seating != null) seating.RestoreRig();
        var keepSteer = new Quaternion[4]; var keepRoll = new Quaternion[4];
        for (int w = 0; w < 4; w++) { keepSteer[w] = poses[w].Steering.localRotation; keepRoll[w] = poses[w].Rolling.localRotation; poses[w].Steering.localRotation = Quaternion.identity; poses[w].Rolling.localRotation = Quaternion.identity; }

        body = Instantiate(template, h, false); body.name = "R34 V-spec Karosserie"; body.SetActive(true);
        var ct = car.transform;
        body.transform.SetPositionAndRotation(ct.position, ct.rotation);
        var ls = h.lossyScale; body.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
        foreach (var r in body.GetComponentsInChildren<Renderer>(true)) mine.Add(r);
        // GFORCE meter segments of the source game: 80 tiny draw calls, hidden
        foreach (var r in mine) if (r.name.StartsWith("GFORCE", StringComparison.Ordinal)) r.enabled = false;
        // shadow casters: the 433k-triangle file cost ~9 ms per frame in the cockpit (QA 31.7 vs 44.9 fps), mostly in the
        // shadow cascades. Only the body shell and the tyres keep casting; cockpit, rim details, brakes and small parts not.
        int quiet = 0;
        foreach (var r in mine)
        {
            if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off) continue;
            bool keep = r.bounds.size.magnitude > .5f && !Under(r.transform, "COCKPIT_HR") || r.name.StartsWith("GEO_TYRE", StringComparison.Ordinal);
            if (Under(r.transform, "WHEEL_") && !r.name.StartsWith("GEO_TYRE", StringComparison.Ordinal) || Under(r.transform, "DISC_") || Under(r.transform, "SUSP_")) keep = false;
            if (!keep) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; quiet++; }
        }
        sb.Append(" Schatten aus " + quiet + "/" + mine.Count);

        // wheels: model hubs vs the game's pivots (car space)
        string[] wn = { "WHEEL_LF", "WHEEL_RF", "WHEEL_LR", "WHEEL_RR" };
        var wheel = new Transform[4]; var hubCar = new Vector3[4];
        for (int k = 0; k < 4; k++) { wheel[k] = Find(body.transform, wn[k]); if (wheel[k] == null) throw new Exception(wn[k] + " fehlt"); }
        Vector3 meanP = Vector3.zero, meanH = Vector3.zero;
        for (int w = 0; w < 4; w++) meanP += ct.InverseTransformPoint(poses[w].Steering.position) / 4f;
        for (int k = 0; k < 4; k++) meanH += ct.InverseTransformPoint(wheel[k].position) / 4f;
        body.transform.position += ct.TransformVector(meanP - meanH);
        sb.AppendFormat(ci, " Verschiebung ({0:F3},{1:F3},{2:F3})", (meanP - meanH).x, (meanP - meanH).y, (meanP - meanH).z);
        var restField = typeof(NeonWheelVisualPose).GetField("restPosition", I);
        var axisField = typeof(NeonWheelVisualPose).GetField("<SpinAxis>k__BackingField", I);
        var tread = seating != null ? typeof(NeonTyreSeating).GetField("tread", I)?.GetValue(seating) as Vector3[][] : null;
        for (int w = 0; w < 4; w++)
        {
            var p = ct.InverseTransformPoint(poses[w].Steering.position);
            int k = (p.x < 0f ? 0 : 1) + (p.z > 0f ? 0 : 2);
            string s = wn[k].Substring(6);
            var st = poses[w].Steering; var ro = poses[w].Rolling; var hub = wheel[k].position;
            st.position = hub; ro.localPosition = Vector3.zero; ro.localRotation = Quaternion.identity;
            restField?.SetValue(poses[w], st.localPosition);
            wheel[k].SetParent(ro, true);
            var disc = Find(body.transform, "DISC_" + s); if (disc != null) disc.SetParent(ro, true);
            var susp = Find(body.transform, "SUSP_" + s); if (susp != null) susp.SetParent(st, true);
            Vector3 axis = ro.InverseTransformDirection(wheel[k].right).normalized;
            axisField?.SetValue(poses[w], axis);
            // tyre radius and width round the hub, in rolling space
            float rMax = 0f, a0 = float.MaxValue, a1 = float.MinValue;
            var tyre = Find(wheel[k], "GEO_TYRE_" + s); var mf = tyre != null ? tyre.GetComponent<MeshFilter>() : null;
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable)
                foreach (var v in mf.sharedMesh.vertices)
                {
                    var q = ro.InverseTransformPoint(tyre.TransformPoint(v)); float ax = Vector3.Dot(q, axis);
                    rMax = Mathf.Max(rMax, (q - axis * ax).magnitude); a0 = Mathf.Min(a0, ax); a1 = Mathf.Max(a1, ax);
                }
            if (rMax < .2f || rMax > .5f) rMax = .325f;
            float half = a1 > a0 ? (a1 - a0) * .4f : .1f, mid = a1 > a0 ? (a0 + a1) * .5f : 0f;
            if (tread != null && w < tread.Length)
            {
                Vector3 U = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.forward).normalized, V = Vector3.Cross(axis, U);
                var cyl = new Vector3[192];
                for (int i = 0; i < 96; i++) { float a = i * Mathf.PI * 2f / 96f; var d = (U * Mathf.Cos(a) + V * Mathf.Sin(a)) * rMax; cyl[2 * i] = axis * (mid - half) + d; cyl[2 * i + 1] = axis * (mid + half) + d; }
                tread[w] = cyl;
            }
            sb.AppendFormat(ci, " [{0} {1}: Nabe ({2:F3},{3:F3},{4:F3}) Achse ({5:F2},{6:F2},{7:F2}) Reifen r {8:F3} b {9:F3}]", w, s,
                ct.InverseTransformPoint(hub).x, ct.InverseTransformPoint(hub).y, ct.InverseTransformPoint(hub).z, axis.x, axis.y, axis.z, rMax, (a1 - a0));
        }
        for (int w = 0; w < 4; w++) { poses[w].Steering.localRotation = keepSteer[w]; poses[w].Rolling.localRotation = keepRoll[w]; }

        // cockpit
        steer = Find(body.transform, "STEER_HR"); if (steer != null) steerRest = steer.localRotation;
        eye = steer != null ? ct.InverseTransformPoint(steer.position) + EyeOffset : new Vector3(.38f, .3f, -.25f);
        sb.AppendFormat(ci, " Auge ({0:F3},{1:F3},{2:F3})", eye.x, eye.y, eye.z);
        FindTach(body.transform, ct.TransformPoint(eye), sb);

        // lamps
        lamps.Clear();
        void Add(string kind, params string[] names)
        {
            var list = new List<Lamp>(); lamps[kind] = list;
            foreach (var n in names)
            {
                var t = Find(body.transform, n); if (t == null) { sb.Append(" [" + n + " fehlt]"); continue; }
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var m = r.sharedMaterial; if (m == null) continue;
                    string prop = m.HasProperty("emissiveFactor") ? "emissiveFactor" : m.HasProperty("_EmissionColor") ? "_EmissionColor" : null;
                    bool left = ct.InverseTransformPoint(r.bounds.center).x < 0f;
                    var c = prop != null ? m.GetColor(prop) : Color.black;
                    if (c.maxColorComponent < .01f)
                    {
                        // no emission in the file (front/side indicator lenses): additive glow copy of the lens
                        var g = Glow(r, kind + (left ? " links" : " rechts")); if (g == null) continue;
                        list.Add(new Lamp { r = g, prop = "_BaseColor", on = kind.StartsWith("Blink", StringComparison.Ordinal) ? SignalAmber : Color.white, left = left, overlay = true });
                        continue;
                    }
                    list.Add(new Lamp { r = r, prop = prop, on = c, left = left });
                }
            }
        }
        Add("Stand", "Lamp_A"); Add("Abblend", "Headlights_SUB0", "Refletor_A", "Refletor_B", "Lamp_B"); Add("Fern", "Lights_High");
        Add("Rueck", "Taillights", "Taillights_Refletor"); Add("Brems", "Taillights_Refletor_2", "lLight_Brake_Center");
        Add("Rueckfahr", "Reverse_Light"); Add("Nebel", "Fog_Taillight");
        Add("BlinkHinten", "Turn_LR", "Turn_RR"); Add("BlinkSeite", "Turn_L", "Turn_R"); Add("BlinkVorn", "Turn_LF", "Turn_RF");
        int nl = 0; foreach (var kv in lamps) nl += kv.Value.Count;
        sb.Append(" Lampen " + nl + " (Shader " + (lamps["Abblend"].Count > 0 ? lamps["Abblend"][0].r.sharedMaterial.shader.name + " " + lamps["Abblend"][0].prop : "-") + ")");

        attachedTo = visuals; Active = true; nextHide = 0f;
        HideOld(h);
        Status = sb.ToString(); Debug.Log(Status);
    }

    // everything of the old R34 under the holder: Ruleta model, donor cabin, steering wheels, wheel clones, R34 overlays
    void HideOld(Transform h)
    {
        int before = hiddenOld.Count;
        foreach (var r in h.GetComponentsInChildren<Renderer>(true))
        {
            if (mine.Contains(r) || !(r is MeshRenderer || r is SkinnedMeshRenderer) || hiddenOld.Contains(r)) continue;
            if (!OldPart(r.transform, h)) continue;
            hiddenOld.Add(r); r.enabled = false;
        }
        if (hiddenOld.Count != before) Debug.Log("R34 Karosserie: alte Teile aus " + hiddenOld.Count);
    }
    static bool OldPart(Transform t, Transform h)
    {
        if (t.name.StartsWith("R34 ", StringComparison.Ordinal) && !t.name.StartsWith("R34 V-spec", StringComparison.Ordinal)) return true;   // own overlays of the old model
        for (var x = t; x != null && x != h; x = x.parent)
        {
            string n = x.name;
            if (n.StartsWith("nissan_skyline_ztune_neu", StringComparison.Ordinal) || n == "R34 Z-Tune detailed cabin" || n.StartsWith("Original GT-R", StringComparison.Ordinal)
                || n.StartsWith("Skyline Z-Tune steering wheel", StringComparison.Ordinal) || n.Contains("Skyline Z-Tune rotating") || n.Contains("R34 Speichen") || n == "R34 Pralltopf") return true;
        }
        return false;
    }

    // -neon-r34-ab: frame-time A/B in one game - new and old body alternate every 3 s; outside load hits both alike
    static readonly bool AB = Has("-neon-r34-ab");
    bool abNew = true; int abSkip; readonly double[] abSum = new double[2]; readonly int[] abN = new int[2]; float abLog;
    bool AbStep()
    {
        bool wantNew = ((int)(Time.unscaledTime / 3f)) % 2 == 0;
        if (wantNew != abNew)
        {
            abNew = wantNew; abSkip = 20;
            foreach (var r in mine) if (r != null && !r.name.StartsWith("GFORCE", StringComparison.Ordinal) && !r.name.StartsWith("R34 V-spec Licht", StringComparison.Ordinal)) r.enabled = wantNew;
            foreach (var r in hiddenOld) if (r != null) r.enabled = !wantNew;
        }
        if (abSkip > 0) abSkip--; else { int k = abNew ? 0 : 1; abSum[k] += Time.unscaledDeltaTime; abN[k]++; }
        if (Time.unscaledTime > abLog && abN[0] > 50 && abN[1] > 50)
        {
            abLog = Time.unscaledTime + 15f;
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "R34 A/B: neu {0:F1} ms ({1} Bilder), alt {2:F1} ms ({3} Bilder)", abSum[0] / abN[0] * 1000.0, abN[0], abSum[1] / abN[1] * 1000.0, abN[1]));
        }
        return !abNew;   // old phase: no lamp/steer/eye updates of the new body
    }

    void Detach()
    {
        foreach (var r in hiddenOld) if (r != null) r.enabled = true;
        hiddenOld.Clear(); mine.Clear(); lamps.Clear();
        if (body != null) Destroy(body);
        // wheels/discs/calipers were moved under the pivots: they belong to the body copy
        if (attachedTo != null)
            foreach (var t in attachedTo.GetComponentsInChildren<Transform>(true))
                if (t != null && (t.name.StartsWith("WHEEL_", StringComparison.Ordinal) || t.name.StartsWith("DISC_", StringComparison.Ordinal) || t.name.StartsWith("SUSP_", StringComparison.Ordinal))) Destroy(t.gameObject);
        body = null; attachedTo = null; steer = null; tach = null; Active = false;
    }

    void Steering()
    {
        if (steer == null) return;
        float angle = TestSteer > -900f ? TestSteer : car.SteeringAngle * SteerRatio;
        steer.localRotation = steerRest * Quaternion.AngleAxis(SteerSign * angle, Vector3.up);
    }

    void Eye()
    {
        if (follow == null) follow = FindAnyObjectByType<PrototypeFollowCamera>(); if (follow == null) return;
        fEye ??= typeof(PrototypeFollowCamera).GetField("driverEye", BindingFlags.NonPublic | BindingFlags.Instance); if (fEye == null) return;
        if ((Vector3)fEye.GetValue(follow) != eye) fEye.SetValue(follow, eye);
    }

    void Lights()
    {
        if (lights == null) return;
        if (city == null) city = FindAnyObjectByType<NeonCityLighting>();
        mpb ??= new MaterialPropertyBlock();
        bool tail = lights.PositionLightsOn, low = lights.FrontLightsOn, high = lights.HighBeamOn, brake = lights.BrakeLightsOn, rev = lights.ReverseLightsOn;
        bool blink = NeonVehicleLightProfile.BlinkOn, L = lights.LeftIndicatorOn && blink, R = lights.RightIndicatorOn && blink;
        Set("Stand", tail || low ? LampLevel : 0f, null);
        Set("Abblend", low ? LampLevel : 0f, null); Set("Fern", high ? LampLevel : 0f, null);
        Set("Rueck", brake ? BrakeLevel : tail ? TailLevel : 0f, null); Set("Brems", brake ? BrakeLevel : tail ? TailInner : 0f, null);
        Set("Rueckfahr", rev ? LampLevel : 0f, null); Set("Nebel", 0f, null);
        foreach (var k in new[] { "BlinkHinten", "BlinkSeite", "BlinkVorn" }) { Set(k, L ? IndicatorLevel : 0f, true); Set(k, R ? IndicatorLevel : 0f, false); }
    }
    void Set(string kind, float level, bool? left)
    {
        if (!lamps.TryGetValue(kind, out var list)) return;
        foreach (var l in list)
        {
            if (l.r == null || (left.HasValue && l.left != left.Value)) continue;
            if (l.overlay) { bool on = level > 0f; if (l.r.enabled != on) l.r.enabled = on; if (!on) continue; }
            l.r.GetPropertyBlock(mpb); var c = l.on * level; if (l.overlay) c.a = 1f; mpb.SetColor(l.prop, c); l.r.SetPropertyBlock(mpb);
        }
    }

    // additive copy of a lens mesh (URP Unlit, one/one: the variant is in the build, see NeonR34Lamps)
    Renderer Glow(Renderer src, string name)
    {
        var mf = src.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) return null;
        if (glowMat == null)
        {
            glowMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "R34 V-spec Leuchtglas" };
            glowMat.SetFloat("_Surface", 1); glowMat.SetFloat("_Blend", 2); glowMat.SetFloat("_SrcBlend", 1); glowMat.SetFloat("_DstBlend", 1); glowMat.SetFloat("_ZWrite", 0); glowMat.SetFloat("_Cull", 0);
            if (glowMat.HasProperty("_SrcBlendAlpha")) { glowMat.SetFloat("_SrcBlendAlpha", 1); glowMat.SetFloat("_DstBlendAlpha", 1); }
            glowMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); glowMat.SetOverrideTag("RenderType", "Transparent"); glowMat.renderQueue = 3100; glowMat.SetColor("_BaseColor", Color.black);
        }
        var go = new GameObject("R34 V-spec Licht " + name); go.transform.SetParent(src.transform, false);
        go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one * 1.004f;
        go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
        var r = go.AddComponent<MeshRenderer>(); var mats = new Material[mf.sharedMesh.subMeshCount]; for (int i = 0; i < mats.Length; i++) mats[i] = glowMat; r.sharedMaterials = mats;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.enabled = false; mine.Add(r);
        return r;
    }

    void OnDestroy() { if (Active) Detach(); if (glowMat != null) Destroy(glowMat); }
}
