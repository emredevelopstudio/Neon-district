using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Cabin fill light for every player car.
// The windows cast the sun shadow (no swimming sun patches on the dash), so the
// cabin only received the plain scene ambient and rendered almost black. Cabin
// renderers now get their own spherical-harmonics ambient: the scene ambient
// lifted for bounce light inside the cabin, sky light through the windscreen
// and side windows, a dim floor, and at night the glow of the instruments.
[DefaultExecutionOrder(32050)]
public sealed class NeonCabinLighting : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly FieldInfo EyeField = typeof(PrototypeFollowCamera).GetField("driverEye", Private);
    static readonly string[] Outside = { "wheel", "tyre", "tire", "rim", "brake", "caliper", "disc", "rotor", "exhaust", "mirror", "wiper", "lamp", "light", "glass", "window", "windscreen", "windshield", "chrome", "paint", "projector", "indicator" };

    public static bool Disabled;            // QA: compare with the old cabin
    public static float DayGain = 2.6f, NightGain = 2.2f, WindowGain = .55f, GlowGain = .06f, GlowLight = .05f, BounceGain = .2f;

    // Light interiors (beige/ivory) need less lift than black ones.
    static float ModelGain(string id) => id == "bmw_m8_f92" || id == "bmw_m5_f90" ? .8f : 1f;
    PrototypeCarController car; PrototypeFollowCamera follow; VillaVehicleSelection selection; float modelGain = 1f;
    readonly List<Renderer> cabin = new List<Renderer>();
    readonly List<LightProbeUsage> before = new List<LightProbeUsage>();
    readonly List<SphericalHarmonicsL2> probe = new List<SphericalHarmonicsL2>(1) { default };
    MaterialPropertyBlock block;
    int signature, frame; bool applied;
    public static string LastScan = "";
    public static readonly List<string> ScannedNames = new List<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InstallOnSceneLoad()
    {
        if (FindAnyObjectByType<NeonCabinLighting>() != null) return;
        var go = new GameObject("Cabin lighting"); DontDestroyOnLoad(go); go.AddComponent<NeonCabinLighting>();
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Disabled = false; DayGain = 2.6f; NightGain = 2.2f; WindowGain = .55f; GlowGain = .06f; GlowLight = .05f; BounceGain = .2f; LastScan = ""; }

    void Awake()
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (!float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) continue;
            switch (args[i]) { case "-neon-cabin-day": DayGain = v; break; case "-neon-cabin-night": NightGain = v; break; case "-neon-cabin-window": WindowGain = v; break; case "-neon-cabin-glow": GlowGain = v; break; case "-neon-cabin-glowlight": GlowLight = v; break; case "-neon-cabin-bounce": BounceGain = v; break; }
        }
    }

    void LateUpdate()
    {
        if (car == null || !car) { car = FindAnyObjectByType<PrototypeCarController>(); follow = FindAnyObjectByType<PrototypeFollowCamera>(); selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null; cabin.Clear(); before.Clear(); signature = 0; if (car == null) return; }
        if (Disabled) { if (applied) Restore(); if (glow != null) glow.enabled = false; return; }
        // Rescan when the selected model changes (renderer set under the car).
        if ((frame++ & 3) == 0 || cabin.Count == 0)
        {
            int s = Signature();
            if (s != signature) { Restore(); signature = s; Scan(); }
        }
        if (cabin.Count == 0) return;
        DonorSteer(car);
        Compose();
        UpdateGlow();
        block ??= new MaterialPropertyBlock();
        for (int i = 0; i < cabin.Count; i++)
        {
            var r = cabin[i]; if (r == null) continue;
            int s = split.IndexOf(r);
            r.GetPropertyBlock(block);
            block.CopySHCoefficientArraysFrom(s < 0 ? probe : SceneProbe(r));
            r.SetPropertyBlock(block);
            if (s >= 0)
            {
                // Cabin materials of a shell renderer: own block with the cabin light.
                var mask = splitCabin[s]; part ??= new MaterialPropertyBlock();
                for (int k = 0; k < mask.Length; k++)
                {
                    if (!mask[k]) continue;
                    r.GetPropertyBlock(part, k); part.CopySHCoefficientArraysFrom(probe); r.SetPropertyBlock(part, k);
                }
            }
            if (r.lightProbeUsage != LightProbeUsage.CustomProvided) r.lightProbeUsage = LightProbeUsage.CustomProvided;
        }
        applied = true;
    }

    // What Unity would give the renderer without the cabin light.
    readonly List<SphericalHarmonicsL2> sceneProbe = new List<SphericalHarmonicsL2>(1) { default };
    List<SphericalHarmonicsL2> SceneProbe(Renderer r)
    {
        SphericalHarmonicsL2 sh;
        if (LightmapSettings.lightProbes != null && LightmapSettings.lightProbes.count > 0)
        {
            Vector3 at = r.probeAnchor != null ? r.probeAnchor.position : r.bounds.center;
            LightProbes.GetInterpolatedProbe(at, r, out sh);
        }
        else sh = RenderSettings.ambientProbe;
        sceneProbe[0] = sh; return sceneProbe;
    }

    int Signature()
    {
        // index loop: foreach over a Transform boxes an enumerator (garbage every fourth frame)
        int h = 17; var root = car.transform;
        for (int i = 0; i < root.childCount; i++) { var t = root.GetChild(i); h = h * 31 + (t.gameObject.activeSelf ? t.GetEntityId().GetHashCode() : 1); }
        return h;
    }

    Vector3 Eye()
    {
        Vector3 eye = follow != null && EyeField != null ? (Vector3)EyeField.GetValue(follow) : new Vector3(-.36f, .3f, -.15f);
        return eye;
    }

    // "mm_cab": cabin atlas of the M5 F90 pack, "movsteer": Chiron cabin leathers,
    // "parchi": fabric (Supra headliner, Persian material names).
    static readonly string[] InteriorNames = { "interior", "cabin", "seat", "leather", "alcantara", "carpet", "headliner", "nappa", "upholster", "mm_cab", "movsteer", "parchi" };
    static readonly string[] SteeringNames = { "steering wheel", "steering_wheel", "steeringwheel", "lenkrad" };

    // Renderers that also carry the outer skin (door shells of some models):
    // only their cabin materials get the cabin light, the rest keeps the scene probe.
    readonly List<Renderer> split = new List<Renderer>();
    readonly List<bool[]> splitCabin = new List<bool[]>();
    MaterialPropertyBlock scene, part;

    // Detailed donor cabins for cars whose driven model only has a painted
    // cabin. The donor model already ships in the build (Resources); it is
    // normalized like the driven model, only its cabin parts stay visible, the
    // original cabin is hidden and the donor steering wheel follows the
    // original steering animation. (Static methods only: deployable as a
    // method transplant into the running build.)
    static string ApplyDonor(Transform car, string id, Vector3 eye)
    {
        if (car == null) return "";
        // Per car: donor source (a model shipped in Resources, or a GLB loaded by
        // the NeonCabinDonors library from StreamingAssets/Fahrzeuginnenraum),
        // which original cabin parts to hide, the original steering transform,
        // the length the driven model is normalized to and its body drop.
        string resource = null, library = null, hideMaterial = null, hideNode = null, steeringPrefix;
        float length, lower; bool liveCluster = false;
        if (id == "bmw_m5_f90")
        {
            // OUTPISTON exterior (38k triangles, cabin is one painted atlas) with
            // the Res1n M5 F90 cabin (about 97k triangles).
            resource = "GarageVehicles/bmw_m5_f90"; hideMaterial = "mm_cab"; steeringPrefix = "LOD_A_STEERING_WHEEL_mm_cab_";
            length = 4.966f; lower = .09f; liveCluster = true;
        }
        else if (id == "bmw")
        {
            // E92 M3 GTS (13k-triangle cabin) with Black Snow's E92 M3 cabin.
            library = "bmw"; hideNode = "M_Internal"; steeringPrefix = "GTS steering wheel pivot";
            length = 4.58f; lower = .09f;   // E92GtsVisuals drops body and cockpit by 9 cm
        }
        else return "";
        Transform holder = car.Find("Selected car - " + id);
        if (holder == null) return "";
        if (holder.Find(id + " donor interior") != null) return id + ": Spender aktiv";
        GameObject asset = null;
        if (resource != null) asset = Resources.Load<GameObject>(resource);
        else
        {
            var lib = GameObject.Find("Neon cabin donor library");
            var entry = lib != null ? lib.transform.Find(library) : null;
            if (entry != null) asset = entry.gameObject;
        }
        if (asset == null) return id + ": Spender fehlt oder wird noch geladen (" + (resource ?? library) + ")";
        eye = holder.InverseTransformPoint(car.TransformPoint(eye));
        var root = new GameObject(id + " donor interior").transform; root.SetParent(holder, false);
        var model = UnityEngine.Object.Instantiate(asset, root, false);
        model.SetActive(true);   // library prototypes are kept inactive
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(c);
        var renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) { UnityEngine.Object.Destroy(root.gameObject); return "Spender leer"; }
        // Same normalization as VillaVehicleSelection.CreateModel, in holder
        // space, but measured on body paint and tyres only: the Res1n model
        // carries a stray 8 m gauge plane that would spoil the length.
        var bodyParts = new List<Renderer>();
        foreach (var r in renderers) foreach (var m in r.sharedMaterials)
            if (m != null && ((m.name.IndexOf("paint", StringComparison.OrdinalIgnoreCase) >= 0 && m.name.IndexOf("interior", StringComparison.OrdinalIgnoreCase) < 0 && m.name.IndexOf("leather", StringComparison.OrdinalIgnoreCase) < 0)
                || m.name.IndexOf("tyre", StringComparison.OrdinalIgnoreCase) >= 0)) { bodyParts.Add(r); break; }
        var body = bodyParts.Count > 0 ? bodyParts.ToArray() : renderers;
        // Imported root poses differ (this one lies with its length upright):
        // longest axis -> forward (z), shortest -> up (y); tyres below the body
        // paint, steering wheel in the front half.
        Bounds b = BoundsIn(body, holder);
        Vector3 sz = b.size; Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
        int longA = sz.x >= sz.y && sz.x >= sz.z ? 0 : sz.y >= sz.z ? 1 : 2, shortA = sz.x <= sz.y && sz.x <= sz.z ? 0 : sz.y <= sz.z ? 1 : 2;
        if (longA != shortA) model.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(axes[longA], axes[shortA])) * model.transform.localRotation;
        var tyres = new List<Renderer>(); var wheelParts = new List<Renderer>();
        foreach (var r in renderers) foreach (var m in r.sharedMaterials)
        {
            if (m == null) continue;
            if (m.name.IndexOf("tyre", StringComparison.OrdinalIgnoreCase) >= 0) { tyres.Add(r); break; }
            if (m.name.IndexOf("steer", StringComparison.OrdinalIgnoreCase) >= 0 || r.name.IndexOf("steer", StringComparison.OrdinalIgnoreCase) >= 0) { wheelParts.Add(r); break; }
        }
        b = BoundsIn(body, holder);
        if (tyres.Count > 0 && BoundsIn(tyres.ToArray(), holder).center.y > b.center.y) model.transform.localRotation = Quaternion.Euler(0f, 0f, 180f) * model.transform.localRotation;
        b = BoundsIn(body, holder);
        if (wheelParts.Count > 0 && BoundsIn(wheelParts.ToArray(), holder).center.z < b.center.z) model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * model.transform.localRotation;
        b = BoundsIn(body, holder);
        model.transform.localScale *= length / b.size.z;
        b = BoundsIn(body, holder);
        // Ground: the lowest point of the whole model (tyres), like CreateModel;
        // the paint alone ends at the sills.
        float bottom = BoundsIn(renderers, holder).min.y;
        model.transform.localPosition += new Vector3(-b.center.x, -.7f - bottom - lower, -b.center.z);

        // Original cabin: hide its renderers (transforms stay for the steering animation).
        Transform steering = null; int hidden = 0;
        foreach (var t in holder.GetComponentsInChildren<Transform>(true))
            if (!t.IsChildOf(root) && t.name.StartsWith(steeringPrefix, StringComparison.Ordinal)) { steering = t; break; }
        foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
        {
            if (r.transform.IsChildOf(root)) continue;
            bool hide = (hideNode != null && r.name.IndexOf(hideNode, StringComparison.Ordinal) >= 0) || (steering != null && r.transform.IsChildOf(steering));
            if (hideMaterial != null) foreach (var m in r.sharedMaterials)
                if (m != null && m.name.IndexOf(hideMaterial, StringComparison.OrdinalIgnoreCase) >= 0) hide = true;
            if (hide) { r.enabled = false; hidden++; }
        }
        Vector3 wheelCentre = new Vector3(eye.x, eye.y - .2f, eye.z + .45f);
        // The steering node itself has no mesh: use the geometry below it.
        // A pivot whose split wheel meshes keep the whole cabin's bounds (E92 GTS)
        // sits itself at the wheel centre.
        if (steering != null)
        {
            var sr = steering.GetComponentsInChildren<Renderer>(true);
            Bounds wb = sr.Length > 0 ? BoundsIn(sr, holder) : new Bounds(holder.InverseTransformPoint(steering.position), Vector3.one);
            wheelCentre = wb.size.magnitude < .8f ? wb.center : holder.InverseTransformPoint(steering.position);
        }

        // Fine alignment: both models are the same car, so the donor wheel
        // centre goes onto the original wheel centre (seats, dash and doors follow).
        // Measured on the rim stitching only (a full ring: its centre is the
        // wheel centre); other "steer" parts sit on the column.
        var rim = new List<Renderer>();
        foreach (var r in wheelParts) foreach (var m in r.sharedMaterials)
            if (m != null && (m.name.IndexOf("stich", StringComparison.OrdinalIgnoreCase) >= 0 || m.name.IndexOf("stitch", StringComparison.OrdinalIgnoreCase) >= 0)) { rim.Add(r); break; }
        if (rim.Count == 0) rim = wheelParts;
        Vector3 off = Vector3.zero, donorWheel = Vector3.zero;
        if (steering != null && rim.Count > 0)
        {
            donorWheel = BoundsIn(rim.ToArray(), holder).center;
            Vector3 d = wheelCentre - donorWheel;
            if (d.magnitude < .5f) off = d;
        }
        off = DonorOffset(off);
        model.transform.localPosition += off;

        // Own steering pivot: the original node turns about a wrong axis (the
        // wheel tipped over). The column axis is the normal of the rim stitching.
        Transform pivot = steering; string axisNote = "";
        if (steering != null && rim.Count > 0)
        {
            Vector3 axis = RingNormal(rim[0], holder);
            if (Vector3.Dot(axis, wheelCentre - eye) < 0f) axis = -axis;
            if (axis.sqrMagnitude > .5f)
            {
                var column = new GameObject(id + " donor steering column").transform; column.SetParent(holder, false);
                column.localPosition = wheelCentre; column.localRotation = Quaternion.LookRotation(axis, Vector3.up);
                pivot = new GameObject(id + " donor steering wheel").transform; pivot.SetParent(column, false);
                axisNote = ", Lenkachse " + axis.ToString("F2");
            }
        }

        // Donor: keep only cabin parts (inside the cabin box, no exterior material).
        string[] exteriorNames = { "carpaint", "paint", "ext_", "rim", "tyre", "tire", "brake", "caliper", "disk", "disc", "engine",
                                   "light", "lamp", "glass", "blinker", "rear", "badge", "grille", "bumper", "diffuser", "undercarriage",
                                   "chassis", "exhaust", "siulver", "mirror_001" };
        string[] cabinWords = { "interior", "leather", "carpet", "stitch", "alcantara", "gauge", "needle" };
        int kept = 0, wheel = 0;
        foreach (var r in renderers)
        {
            Bounds rb = BoundsIn(new[] { r }, holder);
            // Node names "INT_..." mark cabin parts even when their material has an
            // exterior-sounding name (the wheel pad INT_TOPLEATHER uses "Rim_Blurred").
            bool cabinNode = r.name.IndexOf("INT_", StringComparison.Ordinal) >= 0 || r.name.IndexOf("_int_", StringComparison.Ordinal) >= 0;
            // Cabin material words win over exterior ones ("e92_plastic_interior_paintable").
            foreach (var m in r.sharedMaterials) if (m != null && NeonCabinMaterials.Named(m.name, cabinWords)) cabinNode = true;
            bool exterior = !cabinNode && NeonCabinMaterials.Named(r.name, exteriorNames);
            foreach (var m in r.sharedMaterials) if (m == null || m.renderQueue >= 2500 || (!cabinNode && NeonCabinMaterials.Named(m.name, exteriorNames))) exterior = true;
            Vector3 c = rb.center, e = rb.extents;
            bool inside = e.x < .8f && e.z < 1.35f && Mathf.Abs(c.x) < .8f && c.y > eye.y - .9f && c.y + e.y < eye.y + .42f && c.z > eye.z - 1.3f && c.z < eye.z + 1.15f;
            bool keep = inside && !exterior;
            r.enabled = keep;
            // Wheel pieces inside meshes that are not kept as a whole (the roundel
            // shares a mesh with the outside badges, the pad one with the dash top).
            bool opaque = true; foreach (var m in r.sharedMaterials) if (m == null || m.renderQueue >= 2500) opaque = false;
            if (!keep && opaque && steering != null && Vector3.Distance(c, wheelCentre) < e.magnitude + .22f &&
                SplitWheel(r, pivot, holder.TransformPoint(wheelCentre), pivot.TransformDirection(Vector3.forward))) wheel++;
            if (!keep) continue;
            kept++;
            if (steering == null) continue;
            if (Vector3.Distance(c, wheelCentre) < .13f && e.magnitude < .3f) { r.transform.SetParent(pivot, true); BlackWheelLeather(r); wheel++; }
            // Rim, spokes and pad merged into large cabin meshes: cut the wheel
            // out (cylinder around the steering axis) and let it turn.
            else if (Vector3.Distance(c, wheelCentre) < e.magnitude + .22f && SplitWheel(r, pivot, holder.TransformPoint(wheelCentre), pivot.TransformDirection(Vector3.forward))) wheel++;
        }
        // Live BMW cluster (the M8 digital instrument display of the same
        // generation) on the donor's cluster screen.
        // Analogue instruments (E92): needle pivots at the cap centres; turned
        // every frame from speed and rpm (DonorSteer).
        int needles = 0;
        if (id == "bmw")
            foreach (string prefix in new[] { "e92_needle_speedo_", "e92_needle_tacho_" })
                if (NeedlePivot(root, renderers, prefix)) needles++;
        // Dial illumination: the dial artwork lights its own markings (emissive =
        // base texture), needles glow softly; visible at night like the real car.
        int lit = 0;
        if (id == "bmw")
            foreach (var r in renderers)
            {
                if (!r.enabled) continue;
                var mats = r.sharedMaterials; bool changed = false;
                for (int k = 0; k < mats.Length; k++)
                {
                    var m = mats[k]; if (m == null) continue;
                    bool dial = m.name.IndexOf("e92_gauges", StringComparison.OrdinalIgnoreCase) >= 0, needle = m.name.IndexOf("e92_needles", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!dial && !needle) continue;
                    // Runtime glTF materials ignore emission in this build: back-lit
                    // dials as URP/Unlit (black face, light markings), orange needles.
                    var unlit = Shader.Find("Universal Render Pipeline/Unlit");
                    if (unlit == null) continue;
                    Texture tex = m.HasProperty("baseColorTexture") ? m.GetTexture("baseColorTexture") : null;
                    var e = new Material(unlit) { name = m.name + " beleuchtet" };
                    if (dial && tex != null) { e.SetTexture("_BaseMap", tex); e.mainTexture = tex; e.SetColor("_BaseColor", new Color(.82f, .82f, .82f, 1f)); }
                    else e.SetColor("_BaseColor", new Color(1f, .33f, .08f, 1f));
                    mats[k] = e; changed = true; lit++;
                }
                if (changed) r.sharedMaterials = mats;
            }
        string cluster = (needles > 0 ? ", Nadeln " + needles : "") + (lit > 0 ? ", beleuchtet " + lit : "");
        var screens = new List<Renderer>();
        foreach (var r in renderers) if (r.enabled && (r.name.IndexOf("bright_2", StringComparison.Ordinal) >= 0 || r.name.IndexOf("whitetranspa", StringComparison.Ordinal) >= 0)) screens.Add(r);
        var controller = car.GetComponent<PrototypeCarController>();
        if (liveCluster && screens.Count > 0 && controller != null && holder.GetComponent<M8Gt2Dashboard>() == null)
        {
            Bounds sb = BoundsIn(screens.ToArray(), holder);
            holder.gameObject.AddComponent<M8Gt2Dashboard>().Configure(controller, true);
            var live = holder.Find("M8 live instruments");
            var lf = live != null ? live.GetComponent<MeshFilter>() : null;
            if (lf != null && lf.sharedMesh != null)
            {
                // Just in front of the screen, top edge leaning back like the real panel.
                float x0 = sb.min.x + .005f, x1 = sb.max.x - .005f, y0 = sb.min.y + .006f, y1 = sb.max.y - .006f, z = sb.min.z - .004f;
                var mesh = lf.sharedMesh;
                mesh.vertices = new[] { new Vector3(x0, y0, z), new Vector3(x0, y1, z + .018f), new Vector3(x1, y1, z + .018f), new Vector3(x1, y0, z) };
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                cluster = ", Kombi " + sb.center.ToString("F2") + " " + sb.size.ToString("F2");
            }
        }
        return id + ": Spender " + kept + " Teile, Lenkrad " + wheel + ", Original ausgeblendet " + hidden + ", Versatz " + off.ToString("F3") + ", Lenkrad original " + wheelCentre.ToString("F2") + " Spender " + donorWheel.ToString("F2") + axisNote + cluster;
    }

    // Donor steering wheel follows the steering angle of the M5 animation.
    // (Positive angle = clockwise for the driver: M5 turns its node by -angle,
    // the E92 turns +angle about an axis pointing at the driver.)
    // Ruckler 13.12.2026: the paths were built from strings every frame (garbage for the GC); kept per car model.
    static readonly Dictionary<string, string[]> donorPaths = new Dictionary<string, string[]>();
    static readonly FieldInfo E92SteerField = typeof(E92GtsVisuals).GetField("steeringAngle", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo M5SteerField = typeof(M5OutpistonVisuals).GetField("steerAngle", BindingFlags.Instance | BindingFlags.NonPublic);
    static void DonorSteer(PrototypeCarController controller)
    {
        var selection = controller.GetComponent<VillaVehicleSelection>();
        string id = selection != null ? selection.ActiveVehicleId : "";
        if (id != "bmw_m5_f90" && id != "bmw") return;
        if (!donorPaths.TryGetValue(id, out var paths))
            donorPaths[id] = paths = new[] { "Selected car - " + id, id + " donor steering column/" + id + " donor steering wheel", id + " donor interior" };
        var holder = controller.transform.Find(paths[0]);
        if (holder == null) return;
        var turn = holder.Find(paths[1]);
        if (turn == null) return;
        Component vis = id == "bmw" ? (Component)holder.GetComponent<E92GtsVisuals>() : holder.GetComponent<M5OutpistonVisuals>();
        if (vis == null) return;
        var field = id == "bmw" ? E92SteerField : M5SteerField;
        float angle = field != null ? (float)field.GetValue(vis) : 0f;
        turn.localRotation = Quaternion.AngleAxis(-angle, Vector3.forward);
        if (id != "bmw") return;
        // Calibration of BmwDashboardNeedles (same E92 dial artwork and needle meshes).
        var root = holder.Find(paths[2]);
        if (root == null) return;
        float kmh = controller.SpeedKmh, rpm = controller.EngineRpm;
        var speed = root.Find("e92_needle_speedo_ base/e92_needle_speedo_ turn");
        var tacho = root.Find("e92_needle_tacho_ base/e92_needle_tacho_ turn");
        if (speed != null) speed.localRotation = Quaternion.AngleAxis(kmh <= 100f ? Mathf.Lerp(-129f, -30.3f, kmh / 100f) : Mathf.Lerp(-30.3f, 130.85f, Mathf.InverseLerp(100f, 260f, kmh)), Vector3.up);
        if (tacho != null) tacho.localRotation = Quaternion.AngleAxis(rpm <= 4000f ? Mathf.Lerp(-122.8f, 2.3f, rpm / 4000f) : Mathf.Lerp(2.3f, 132.6f, Mathf.InverseLerp(4000f, 8000f, rpm)), Vector3.up);
    }

    // Needle hub and pointer onto a pivot at the centre of the round cap (the
    // mesh origins sit elsewhere), like BmwDashboardNeedles.
    static bool NeedlePivot(Transform root, Renderer[] renderers, string prefix)
    {
        Transform hub = null, pointer = null;
        foreach (var r in renderers)
        {
            if (!r.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (r.name.EndsWith("plastic_interior_0", StringComparison.OrdinalIgnoreCase)) hub = r.transform;
            else if (r.name.EndsWith("needles_0", StringComparison.OrdinalIgnoreCase)) pointer = r.transform;
        }
        if (hub == null || pointer == null) return false;
        Vector3 centre = hub.position;
        var mf = hub.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable && mf.sharedMesh.vertexCount > 0)
        {
            var v = mf.sharedMesh.vertices; Vector3 left = v[0], right = v[0];
            for (int i = 1; i < v.Length; i++) { if (v[i].x < left.x) left = v[i]; if (v[i].x > right.x) right = v[i]; }
            centre = hub.TransformPoint((left + right) * .5f);
        }
        var b = new GameObject(prefix + " base").transform; b.SetParent(root, false);
        b.SetPositionAndRotation(centre, hub.rotation);
        var turn = new GameObject(prefix + " turn").transform; turn.SetParent(b, false);
        hub.SetParent(turn, true); pointer.SetParent(turn, true);
        return true;
    }

    // Normal of a planar ring mesh (smallest principal axis), in the given space.
    static Vector3 RingNormal(Renderer r, Transform space)
    {
        var mf = r.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return Vector3.zero;
        var v = mf.sharedMesh.vertices; if (v.Length < 8) return Vector3.zero;
        var pts = new Vector3[v.Length]; Vector3 mean = Vector3.zero;
        for (int i = 0; i < v.Length; i++) { pts[i] = space.InverseTransformPoint(r.transform.TransformPoint(v[i])); mean += pts[i]; }
        mean /= v.Length;
        float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
        for (int i = 0; i < pts.Length; i++) { Vector3 d = pts[i] - mean; xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z; }
        // Two largest principal axes by power iteration; the normal is their cross product.
        Vector3 a = new Vector3(1f, .31f, .17f), b = new Vector3(.13f, 1f, .29f);
        for (int k = 0; k < 64; k++)
        {
            a = new Vector3(xx * a.x + xy * a.y + xz * a.z, xy * a.x + yy * a.y + yz * a.z, xz * a.x + yz * a.y + zz * a.z).normalized;
            b = new Vector3(xx * b.x + xy * b.y + xz * b.z, xy * b.x + yy * b.y + yz * b.z, xz * b.x + yz * b.y + zz * b.z);
            b = (b - Vector3.Dot(b, a) * a).normalized;
        }
        return Vector3.Cross(a, b).normalized;
    }

    // Moves the triangles of r inside the wheel cylinder (radius .2 m, +-.12 m
    // along the axis) into a new renderer below the steering transform.
    static bool SplitWheel(Renderer r, Transform steering, Vector3 centre, Vector3 axis)
    {
        var mf = r.GetComponent<MeshFilter>();
        if (!(r is MeshRenderer) || mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return false;
        var mesh = mf.sharedMesh; var verts = mesh.vertices; var toWorld = r.transform.localToWorldMatrix;
        axis = axis.normalized;
        var inWheel = new bool[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 d = toWorld.MultiplyPoint3x4(verts[i]) - centre; float a = Vector3.Dot(d, axis);
            inWheel[i] = Mathf.Abs(a) < .12f && (d - a * axis).magnitude < .2f;
        }
        int subs = mesh.subMeshCount, moved = 0;
        var keepTris = new List<int>[subs]; var wheelTris = new List<int>[subs];
        for (int s = 0; s < subs; s++)
        {
            keepTris[s] = new List<int>(); wheelTris[s] = new List<int>();
            var t = mesh.GetTriangles(s);
            for (int k = 0; k + 2 < t.Length; k += 3)
            {
                bool w = inWheel[t[k]] && inWheel[t[k + 1]] && inWheel[t[k + 2]];
                var list = w ? wheelTris[s] : keepTris[s]; list.Add(t[k]); list.Add(t[k + 1]); list.Add(t[k + 2]);
                if (w) moved++;
            }
        }
        if (moved < 8) return false;
        var rest = UnityEngine.Object.Instantiate(mesh); rest.name = mesh.name + " ohne Lenkrad";
        var part = UnityEngine.Object.Instantiate(mesh); part.name = mesh.name + " Lenkrad";
        for (int s = 0; s < subs; s++) { rest.SetTriangles(keepTris[s], s, false); part.SetTriangles(wheelTris[s], s, false); }
        rest.RecalculateBounds(); part.RecalculateBounds();
        mf.sharedMesh = rest;
        var go = new GameObject(r.name + " steering donor interior");
        go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
        go.transform.localScale = r.transform.lossyScale;
        go.transform.SetParent(steering, true);
        go.AddComponent<MeshFilter>().sharedMesh = part;
        var wr = go.AddComponent<MeshRenderer>(); wr.sharedMaterials = r.sharedMaterials;
        wr.shadowCastingMode = r.shadowCastingMode; wr.receiveShadows = r.receiveShadows;
        BlackWheelLeather(wr);
        return true;
    }

    // The F90 M steering wheel is black leather (the donor uses its seat colour).
    static void BlackWheelLeather(Renderer r)
    {
        var mats = r.sharedMaterials; bool changed = false;
        for (int k = 0; k < mats.Length; k++)
        {
            // Leather by material or by node name (the pad INT_TOPLEATHER uses "Rim_Blurred").
            var m = mats[k]; if (m == null || (m.name.IndexOf("leather", StringComparison.OrdinalIgnoreCase) < 0 && r.name.IndexOf("leather", StringComparison.OrdinalIgnoreCase) < 0)) continue;
            var b = new Material(m) { name = m.name + " Lenkrad schwarz" };
            if (b.HasProperty("baseColorFactor")) b.SetColor("baseColorFactor", new Color(.13f, .12f, .115f, 1f));
            if (b.HasProperty("_BaseColor")) b.SetColor("_BaseColor", new Color(.13f, .12f, .115f, 1f));
            mats[k] = b; changed = true;
        }
        if (changed) r.sharedMaterials = mats;
    }

    static Vector3 DonorOffset(Vector3 fallback)
    {
        var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-neon-donor-offset");
        if (i < 0 || i + 1 >= args.Length) return fallback;
        var p = args[i + 1].Split(',');
        if (p.Length != 3) return fallback;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        return new Vector3(float.Parse(p[0], ci), float.Parse(p[1], ci), float.Parse(p[2], ci));
    }

    static Bounds BoundsIn(Renderer[] rs, Transform space)
    {
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        foreach (var r in rs)
        {
            Bounds lb = r.localBounds; var t = r.transform;
            for (int k = 0; k < 8; k++)
            {
                Vector3 q = lb.center + Vector3.Scale(lb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                q = space.InverseTransformPoint(t.TransformPoint(q));
                min = Vector3.Min(min, q); max = Vector3.Max(max, q);
            }
        }
        var b = new Bounds(); b.SetMinMax(min, max); return b;
    }

    static bool Donor(Renderer r)
    {
        for (var t = r.transform; t != null; t = t.parent) if (t.name.EndsWith(" donor interior", StringComparison.Ordinal)) return true;
        return false;
    }

    static bool CabinMaterial(Renderer r, Material m) => Donor(r) || NeonCabinMaterials.Named(r.name, SteeringNames) || NeonCabinMaterials.Named(m.name, InteriorNames);

    void Scan()
    {
        cabin.Clear(); before.Clear(); ScannedNames.Clear(); split.Clear(); splitCabin.Clear();
        modelGain = ModelGain(selection != null ? selection.ActiveVehicleId : "");
        Vector3 eye = Eye(); var root = car.transform; int seen = 0;
        string donor = selection != null ? ApplyDonor(root, selection.ActiveVehicleId, eye) : "";
        MeasureShell(root);
        var outsideUse = new HashSet<Material>();
        var named = new HashSet<Renderer>();
        foreach (var r in car.GetComponentsInChildren<Renderer>(false))
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            if (r.lightProbeUsage == LightProbeUsage.Off) continue;
            seen++;
            if (Donor(r) && !r.enabled) continue;
            if (Donor(r)) { named.Add(r); cabin.Add(r); before.Add(r.lightProbeUsage); ScannedNames.Add(r.name + " (Spender)"); continue; }
            if (InCabin(r, root, eye)) { cabin.Add(r); before.Add(r.lightProbeUsage); ScannedNames.Add(r.name); continue; }
            bool interior = false, other = false;
            foreach (var m in r.sharedMaterials) if (m != null) { if (CabinMaterial(r, m)) interior = true; else if (m.renderQueue < 2500) other = true; }
            if (interior)
            {
                named.Add(r); cabin.Add(r); before.Add(r.lightProbeUsage); ScannedNames.Add(r.name + " (Material)");
                Bounds b = LocalBox(r, root);
                if (other && Mathf.Abs(b.center.x) + b.extents.x > skinX - .06f)
                {
                    var mats = r.sharedMaterials; var mask = new bool[mats.Length];
                    for (int k = 0; k < mats.Length; k++) mask[k] = mats[k] != null && CabinMaterial(r, mats[k]);
                    split.Add(r); splitCabin.Add(mask); ScannedNames[ScannedNames.Count - 1] += " (nur Innenmaterialien)";
                }
            }
            foreach (var m in r.sharedMaterials) if (m != null && !CabinMaterial(r, m)) outsideUse.Add(m);
        }
        // Correct the imported cabin materials (leather, plastics and carpet
        // authored as polished metal): in place where only the cabin uses the
        // material, otherwise on a cabin-only copy.
        int corrected = 0;
        foreach (var r in cabin)
        {
            bool byName = named.Contains(r);
            var mats = r.sharedMaterials; bool swapped = false;
            for (int k = 0; k < mats.Length; k++)
            {
                var m = mats[k]; if (m == null) continue;
                if (byName && !CabinMaterial(r, m)) continue;
                var result = NeonCabinMaterials.Correct(m, outsideUse.Contains(m));
                if (result == null) continue;
                corrected++;
                if (result != m) { mats[k] = result; swapped = true; }
            }
            if (swapped) r.sharedMaterials = mats;
        }
        LastScan = cabin.Count + "/" + seen + " renderer (Haut x " + skinX.ToString("F2") + ", Dach " + roofY.ToString("F2") + "), " + corrected + " Materialslots\n" + (donor.Length > 0 ? donor + "\n" : "") + NeonCabinMaterials.Report;
        NeonCabinMaterials.Report = "";
    }

    // Renderer box in car space (independent of the car's heading).
    static Bounds LocalBox(Renderer r, Transform root)
    {
        Bounds lb = r.localBounds; var t = r.transform;
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int k = 0; k < 8; k++)
        {
            Vector3 p = lb.center + Vector3.Scale(lb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
            p = root.InverseTransformPoint(t.TransformPoint(p));
            min = Vector3.Min(min, p); max = Vector3.Max(max, p);
        }
        var b = new Bounds(); b.SetMinMax(min, max); return b;
    }

    float skinX, roofY;

    bool InCabin(Renderer r, Transform root, Vector3 eye)
    {
        Bounds b = LocalBox(r, root); Vector3 c = b.center, e = b.extents;
        // Cabin tubs (floor, headliner, door cards) may be long but never
        // full-width; body shells span the car's width or length.
        if (e.x > .8f || e.z > 1.4f || e.y > .7f) return false;
        if (e.sqrMagnitude < 1e-6f) return false;   // empty lamp surfaces of the light system
        if (Mathf.Abs(c.x) > .84f || c.y < eye.y - .85f || c.y > eye.y + .45f || c.z < eye.z - 1.25f || c.z > eye.z + 1.2f) return false;
        // Door skins and the roof panel reach the car's outer surface.
        if (Mathf.Abs(c.x) + e.x > skinX - .06f || c.y + e.y > roofY - .025f) return false;
        string n = r.name.ToLowerInvariant();
        bool steering = n.Contains("steer") || n.Contains("lenk");
        if (!steering) foreach (string o in Outside) if (n.Contains(o) && !n.Contains("interior") && !n.Contains("internal") && !n.Contains("cabin")) return false;
        foreach (var m in r.sharedMaterials) if (m != null && m.renderQueue < 2500) return true;
        return false;
    }

    // Outer skin from the body panels (long, wide renderers of the model).
    void MeasureShell(Transform root)
    {
        skinX = 0f; roofY = -9f;
        foreach (var r in car.GetComponentsInChildren<Renderer>(false))
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            if (!r.enabled) continue;   // hidden donor parts and switched-off variants
            Bounds b = LocalBox(r, root);
            if (b.size.z < 2.5f || b.size.x < 1.4f) continue;
            skinX = Mathf.Max(skinX, Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)); roofY = Mathf.Max(roofY, b.max.y);
        }
        if (skinX < .7f) skinX = .92f;
        if (roofY < -8f) roofY = 9f;
    }

    void Restore()
    {
        for (int i = 0; i < cabin.Count; i++)
        {
            var r = cabin[i]; if (r == null) continue;
            r.lightProbeUsage = before[i];
            if (split.Contains(r)) for (int k = 0; k < r.sharedMaterials.Length; k++) r.SetPropertyBlock(null, k);
        }
        applied = false;
    }

    // Scene ambient (trilight) evaluated as SH, lifted for in-cabin bounce;
    // plus windscreen/side-window sky light and, at night, instrument glow.
    void Compose()
    {
        float night = Mathf.Clamp01((.6f - RenderSettings.ambientSkyColor.maxColorComponent) / .25f);
        float gain = Mathf.Lerp(DayGain, NightGain, night) * RenderSettings.ambientIntensity * modelGain;
        Color sky = RenderSettings.ambientSkyColor, equator = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor;
        if (RenderSettings.ambientMode != AmbientMode.Trilight) { sky = equator = ground = RenderSettings.ambientLight; }
        // The night sky ambient is deep blue; inside, street and screen light
        // mix in, so the cabin reads more neutral.
        sky = Neutral(sky, .45f * night); equator = Neutral(equator, .45f * night); ground = Neutral(ground, .45f * night);
        glowNight = night;
        var sh = new SphericalHarmonicsL2();
        Transform t = car.transform;
        // Equator light all round; sky from above (through the glass); the
        // floor reflects little.
        sh.AddAmbientLight(Lin(equator) * gain * .75f);
        sh.AddDirectionalLight(Vector3.up, Lin(sky) * gain, .9f);
        sh.AddDirectionalLight(Vector3.down, Lin(ground) * gain, .35f);
        // Window light bounced off seats, dash and floor reaches the headliner
        // and every surface facing down (the scene ground colour is far darker).
        sh.AddDirectionalLight(Vector3.down, Lin(Color.Lerp(sky, equator, .5f)) * gain * (1f - night * .5f), BounceGain);
        // Daylight through the windscreen and the side windows.
        Color through = Lin(Color.Lerp(sky, equator, .4f)) * WindowGain * (1f - night * .7f) * RenderSettings.ambientIntensity;
        sh.AddDirectionalLight((t.forward * .85f + t.up * .5f).normalized, through, 1f);
        sh.AddDirectionalLight((t.right * .9f + t.up * .3f).normalized, through, .45f);
        sh.AddDirectionalLight((-t.right * .9f + t.up * .3f).normalized, through, .45f);
        // Instruments and screens light the driver's side at night.
        if (night > 0f) sh.AddDirectionalLight(t.forward, new Color(.55f, .7f, 1f) * GlowGain * night, 1f);
        probe[0] = sh;
    }

    // Screens and instruments throw a soft light on the wheel, the driver
    // and the centre console at night (no shadows, cabin-sized range).
    Light glow; float glowNight;
    void UpdateGlow()
    {
        if (glow == null)
        {
            var go = new GameObject("Cabin instrument glow");
            glow = go.AddComponent<Light>(); glow.type = LightType.Spot; glow.shadows = LightShadows.None;
            glow.color = new Color(.82f, .88f, 1f); glow.range = 1.1f; glow.spotAngle = 130f; glow.innerSpotAngle = 40f;
        }
        if (glow.transform.parent != car.transform) glow.transform.SetParent(car.transform, false);
        Vector3 eye = Eye();
        // Shines back from the instrument panel, away from the windscreen.
        glow.transform.localPosition = new Vector3(eye.x * .45f, eye.y - .16f, eye.z + .52f);
        glow.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, -.35f, -1f));
        glow.intensity = GlowLight * glowNight;
        glow.enabled = glowNight > .02f && GlowLight > 0f;
    }

    static Color Neutral(Color c, float k) { float g = (c.r + c.g + c.b) / 3f; return Color.Lerp(c, new Color(g, g, g, c.a), k); }
    static Color Lin(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
}
