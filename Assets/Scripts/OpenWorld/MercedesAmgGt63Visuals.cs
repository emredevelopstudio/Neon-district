using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Presentation of the user-supplied Mercedes-AMG GT 63 S 4MATIC+ (X290) model.
// The GLB is prepared by Tools/AmgGt63S20261115/prepare_amg.py: real 5.054 m
// length, one wheel object per corner with its pivot on the hub, fixed
// calipers, an animated steering wheel, named lamp meshes, four exhaust
// markers, a decimated distant body (LOD1) and a separate cabin group.
public sealed class MercedesAmgGt63Visuals : MonoBehaviour
{
    public const string Id = "mercedes_amg_gt63s";
    public const string DisplayName = "Mercedes-AMG GT 63 S";
    // Car-local exhaust outlet centres measured on the prepared model before
    // the body offset (outer pair set 2.4 cm forward of the inner pair).
    public static readonly Vector3[] AuthoredOutlets =
    {
        new Vector3(-.6445f, -.347f, -2.475f), new Vector3(-.5035f, -.347f, -2.499f),
        new Vector3(.5035f, -.347f, -2.499f), new Vector3(.6445f, -.347f, -2.475f)
    };
    // Default body offset for static displays; the driven car measures its own.
    public const float DefaultBodyOffset = -.112f; // measured resting offset (Windows QA)
    static readonly string[] Corners = { "FL", "FR", "RL", "RR" };

    sealed class Wheel { public WheelCollider collider; public Transform steer, roll; public NeonWheelVisualPose pose; }
    readonly List<Wheel> wheels = new List<Wheel>();
    readonly List<Material> created = new List<Material>();
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    PrototypeCarController car;
    NeonVehicleLightingSystem lights;
    Transform body, steeringWheel;
    Vector3 shaftLocal;
    Quaternion steeringRest;
    float bodyOffset, settleTime;
    bool bodyCalibrated, appearanceDone;
    Renderer[] mirrorSignals = Array.Empty<Renderer>();
    Renderer plateLamp;
    Material signalMaterial, plateMaterial, signalOff, plateOff;
    Light plateLight;

    public int ConnectedWheelCount => wheels.Count;
    public float BodyOffset => bodyOffset;
    public bool BodyCalibrated => bodyCalibrated;
    public Transform SteeringWheel => steeringWheel;

    // Car-local outlet centres including the visual body offset in use.
    public static Vector3[] OutletPositions(float offset)
    {
        var result = new Vector3[AuthoredOutlets.Length];
        for (int i = 0; i < result.Length; i++) result[i] = AuthoredOutlets[i] + Vector3.up * offset;
        return result;
    }

    public void ConfigureAppearance()
    {
        if (appearanceDone) return;
        appearanceDone = true;
        body = transform.childCount > 0 ? transform.GetChild(0) : null;
        var paintShader = Resources.Load<Shader>("NeonM4ControlledPaint");
        var lens = Resources.Load<Material>("E92GtsLampLens");
        var copies = new Dictionary<Material, Material>();
        Material screenCover = null;
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            var slots = renderer.sharedMaterials; bool changed = false, transparent = false, window = false;
            bool cabin = false;
            for (Transform t = renderer.transform; t != null && t != transform; t = t.parent) if (t.name == "AMG_Interior") { cabin = true; break; }
            for (int i = 0; i < slots.Length; i++)
            {
                var source = slots[i]; if (source == null) continue;
                string n = source.name.Replace(" (Instance)", "").Trim();
                foreach (string key in new[] { "baseColorTexture", "metallicRoughnessTexture", "normalTexture", "emissiveTexture" })
                    if (source.HasProperty(key) && source.GetTexture(key) is Texture texture && texture.mipmapCount > 1)
                    { texture.filterMode = FilterMode.Trilinear; texture.anisoLevel = Mathf.Max(texture.anisoLevel, 8); }
                // In the cabin the model uses "Headlight glass" for the cover glass
                // 1 cm in front of the two displays; as a lamp lens it veiled them grey.
                if (cabin && n == "Headlight glass")
                {
                    if (screenCover == null)
                    {
                        screenCover = NeonAutomotiveGlass.Create("AMG GT 63 S display glass", new Color(.02f, .02f, .025f, .05f), .80f, CullMode.Back);
                        if (screenCover != null) created.Add(screenCover);
                    }
                    if (screenCover != null) { slots[i] = screenCover; changed = true; transparent = true; }
                    continue;
                }
                if (!copies.TryGetValue(source, out var copy))
                {
                    copy = CreateMaterial(n, source, paintShader, lens);
                    copies[source] = copy;
                    if (copy != null) created.Add(copy);
                }
                if (copy == null) continue;
                slots[i] = copy; changed = true;
                transparent |= n == "Glass" || n == "Rear glass" || n == "Headlight glass" || n == "Tail glass";
                window |= n == "Glass" || n == "Rear glass";
            }
            if (changed) renderer.sharedMaterials = slots;
            // Windows cast the sun shadow (as the M4 F82 cabin is shaded): sunlight
            // through them left soft shadow-map patches on the dash that swam with
            // every frame while driving. Lamp covers stay without shadows.
            if (transparent) { renderer.shadowCastingMode = window ? ShadowCastingMode.On : ShadowCastingMode.Off; renderer.receiveShadows = false; }
        }
        BuildLods();
        LimitShadowCasters();
    }

    // The cabin (shaded by the windows), lamps, badges and small trim sit inside the body silhouette:
    // their shadow passes cost draw calls without a visible contribution.
    void LimitShadowCasters()
    {
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            bool cast = true, cabin = false;
            for (Transform t = renderer.transform; t != null && t != transform; t = t.parent)
            {
                string n = t.name;
                if (n == "AMG_Interior" || n.Contains("_Interior_")) { cabin = true; break; }
                if (n.StartsWith("AMG_Lamp_", StringComparison.Ordinal) ||
                    n.StartsWith("AMG_Caliper_", StringComparison.Ordinal)) { cast = false; break; }
            }
            var filter = renderer.GetComponent<MeshFilter>();
            float size = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds.size.magnitude : 0f;
            // Only the large cabin panels (dash, door cards, floor, headliner) close
            // the gaps between glass and body; small cabin parts stay unshadowed.
            if (cabin) cast = size >= .8f;
            else if (cast && filter != null && size < .25f) cast = false;
            if (!cast) renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    Material CreateMaterial(string n, Material source, Shader paintShader, Material lens)
    {
        switch (n)
        {
            case "Carpaint":
            {
                // Obsidian black metallic in the project's clear-coat paint shader.
                // The name keeps the shared paint/tuning material identity.
                Material paint = paintShader != null ? new Material(paintShader) : new Material(source);
                paint.name = "Carpaint AMG GT 63 S";
                SetColor(paint, "baseColorFactor", new Color(.030f, .031f, .034f, 1f));
                SetFloat(paint, "metallicFactor", .72f);
                SetFloat(paint, "roughnessFactor", .30f);
                SetFloat(paint, "_HighlightStrength", .52f);
                return paint;
            }
            case "Glass":
            case "Rear glass":
            {
                var glass = NeonAutomotiveGlass.Create("Glass", n == "Glass" ? new Color(.10f, .12f, .14f, .16f) : new Color(.07f, .08f, .09f, .30f), .94f, CullMode.Back);
                if (glass != null) { glass.name = "Glass"; glass.SetShaderPassEnabled("ShadowCaster", true); } // NeonTuningProfile window-tint identity
                return glass;
            }
            case "Headlight glass":
            case "Tail glass":
            {
                if (lens == null) return null;
                var cover = new Material(lens) { name = "AMG GT 63 S " + (n == "Tail glass" ? "red" : "clear") + " lamp cover" };
                cover.SetColor("_BaseColor", n == "Tail glass" ? new Color(.45f, .015f, .012f, .14f) : new Color(.75f, .80f, .85f, .035f));
                if (cover.HasProperty("_SpecColor")) cover.SetColor("_SpecColor", new Color(.12f, .12f, .12f));
                return cover;
            }
            case "Steering wheel": case "Dash": case "Central console":
            {
                // The source authored these textured cabin trims as metal
                // (metallic 1): bright atlas areas are silver trim, not chalk.
                var trim = new Material(source) { name = source.name };
                SetFloat(trim, "metallicFactor", .85f);
                SetFloat(trim, "roughnessFactor", .48f);
                if (n == "Steering wheel") SetColor(trim, "baseColorFactor", new Color(.7f, .7f, .7f, 1f));
                return trim;
            }
            // Large cabin panels: the dashboard band (carbon), leather and the
            // satin trim were smooth enough to mirror the environment, which
            // moved over their curvature as wavy patches while driving. Match
            // the matte cabins of the other cars (e.g. M4 F82).
            // The windows shade the cabin (no swimming sun patches), so the dark
            // trims get a little more albedo and their satin sheen back.
            case "Carbon Fiber Interior":
            case "Leather Black": case "Leather Perforated":
            case "Alcantara Black": case "Matte Plastic Interior":
            case "Satin Interior":
            {
                var cabin = new Material(source) { name = source.name };
                switch (n)
                {
                    case "Satin Interior": SetFloat(cabin, "roughnessFactor", .40f); break;
                    case "Carbon Fiber Interior": SetColor(cabin, "baseColorFactor", new Color(.035f, .035f, .04f, 1f)); SetFloat(cabin, "metallicFactor", .3f); SetFloat(cabin, "roughnessFactor", .36f); break;
                    case "Alcantara Black": SetColor(cabin, "baseColorFactor", new Color(.045f, .045f, .045f, 1f)); SetFloat(cabin, "roughnessFactor", .9f); break;
                    case "Matte Plastic Interior": SetColor(cabin, "baseColorFactor", new Color(.04f, .04f, .042f, 1f)); SetFloat(cabin, "roughnessFactor", .6f); break;
                    default: SetColor(cabin, "baseColorFactor", new Color(.055f, .053f, .05f, 1f)); SetFloat(cabin, "metallicFactor", 0f); SetFloat(cabin, "roughnessFactor", n == "Leather Perforated" ? .62f : .58f); break;
                }
                return cabin;
            }
            case "Chrome": case "Chrome 2": case "Aluminum": case "Rims":
            {
                var metal = new Material(source) { name = source.name };
                SetFloat(metal, "roughnessFactor", n == "Chrome" ? .06f : n == "Chrome 2" ? .12f : .26f);
                return metal;
            }
            default: return null;
        }
    }

    static void SetColor(Material m, string p, Color c) { if (m.HasProperty(p)) m.SetColor(p, c); }
    static void SetFloat(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }

    // Full detail near the camera (including the cabin), the decimated
    // closed body with simplified wheels further away.
    void BuildLods()
    {
        if (GetComponent<LODGroup>() != null) return;
        var near = new List<Renderer>(); var far = new List<Renderer>();
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            // glTFast may place primitives on child objects: classify by the
            // nearest named ancestor, not only the renderer's own name.
            bool distant = false, shared = false;
            for (Transform t = renderer.transform; t != null && t != transform; t = t.parent)
            {
                string n = t.name;
                if (n.StartsWith("AMG_LOD1_", StringComparison.Ordinal) || n.EndsWith("_LOD1", StringComparison.Ordinal)) { distant = true; break; }
                if (n.StartsWith("AMG_Caliper_", StringComparison.Ordinal)) { shared = true; break; }
            }
            if (distant) far.Add(renderer); else near.Add(renderer);
            if (shared) far.Add(renderer);
        }
        if (far.Count == 0) return;
        var group = gameObject.AddComponent<LODGroup>();
        group.fadeMode = LODFadeMode.None;
        group.SetLODs(new[] { new LOD(.22f, near.ToArray()), new LOD(.008f, far.ToArray()) });
        group.RecalculateBounds();
    }

    public void Configure(PrototypeCarController controller, NeonVehicleLightingSystem lighting)
    {
        car = controller; lights = lighting;
        ConfigureAppearance();
        BindWheels();
        // Static displays keep the authored wheel/body relation; only the
        // driven car, whose wheels now follow the colliders, moves its body.
        if (wheels.Count == 4) SetBodyOffset(DefaultBodyOffset);
        BindSteeringWheel();
        BindLampExtras();
        CreateCabinDaylight();
        if (car != null) { var cluster = GetComponent<MercedesAmgGt63Cluster>(); if (cluster == null) cluster = gameObject.AddComponent<MercedesAmgGt63Cluster>(); cluster.Configure(car); }
    }

    void BindWheels()
    {
        if (car == null || car.wheels == null || car.wheels.Length != 4) return;
        var groups = new Transform[4]; var calipers = new Transform[4];
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            for (int j = 0; j < 4; j++)
            {
                if (t.name == "AMG_Wheel_" + Corners[j]) groups[j] = t;
                if (t.name == "AMG_Caliper_" + Corners[j]) calipers[j] = t;
            }
        for (int j = 0; j < 4; j++) if (groups[j] == null) { Debug.LogWarning("AMG GT 63 S wheel missing: " + Corners[j]); return; }
        if (body != null)
        {
            var rs = body.GetComponentsInChildren<Renderer>(); Bounds bb = rs[0].bounds; foreach (var r in rs) bb.Encapsulate(r.bounds);
            Debug.Log("AMG GT 63 S model local pos " + body.localPosition.ToString("F3") + " scale " + body.localScale.ToString("F4") + " rot " + body.localEulerAngles.ToString("F1") +
                " bounds(car) centre " + car.transform.InverseTransformPoint(bb.center).ToString("F3") + " size " + bb.size.ToString("F3"));
        }
        // Match by quadrant (front/rear, left/right in chassis space). The
        // wheel visuals are then placed on the collider mounts exactly.
        var match = new int[4]; var used = new bool[4];
        for (int i = 0; i < 4; i++)
        {
            var wc = car.wheels[i]?.collider; if (wc == null) return;
            Vector3 p = car.transform.InverseTransformPoint(wc.transform.TransformPoint(wc.center));
            int k = (p.z > 0f ? 0 : 2) + (p.x < 0f ? 0 : 1);
            Vector3 g = car.transform.InverseTransformPoint(groups[k].position);
            if (used[k] || (g.z > 0f) != (p.z > 0f) || (g.x < 0f) != (p.x < 0f))
            { Debug.LogWarning("AMG GT 63 S wheel quadrant mismatch: collider " + p.ToString("F3") + " wheel " + Corners[k] + " " + g.ToString("F3")); return; }
            Vector3 delta = g - p; delta.y = 0f;
            if (delta.magnitude > .08f) Debug.Log("AMG GT 63 S wheel " + Corners[k] + " offset from collider " + delta.ToString("F3") + " (collider " + p.ToString("F3") + ", model " + g.ToString("F3") + ")");
            match[i] = k; used[k] = true;
        }
        for (int i = 0; i < 4; i++)
        {
            int k = match[i];
            var steer = new GameObject("AMG GT 63 S steering pivot " + Corners[k]).transform;
            steer.SetParent(transform, false); steer.position = groups[k].position; steer.rotation = transform.rotation;
            var roll = new GameObject("AMG GT 63 S rolling pivot " + Corners[k]).transform;
            roll.SetParent(steer, false);
            groups[k].SetParent(roll, true);
            if (calipers[k] != null) calipers[k].SetParent(steer, true);
            var wheel = new Wheel { collider = car.wheels[i].collider, steer = steer, roll = roll };
            // The prepared object origin is the hub and its X axis the axle.
            wheel.pose = new NeonWheelVisualPose(wheel.collider, steer, roll, transform.right, true, transform.InverseTransformDirection(transform.right), Vector3.zero);
            wheels.Add(wheel);
        }
        Debug.Log("AMG GT 63 S wheels connected: " + wheels.Count);
    }

    void BindSteeringWheel()
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name == "AMG_SteeringWheel") { steeringWheel = t; break; }
        if (steeringWheel == null) { Debug.LogWarning("AMG GT 63 S steering wheel not found"); return; }
        // Column axis measured from the rim plane (PCA), car space: forward and down.
        Vector3 shaftCar = new Vector3(0f, -.454f, .891f).normalized; // rim-plane normal (prepare_amg.py)
        Vector3 shaftWorld = transform.TransformDirection(shaftCar);
        // The prepared object's origin is the centroid of all wheel parts,
        // which the heavy lower spoke and paddles pull below the hub. Turn
        // the wheel about the centre of its rim (Alcantara submesh) instead.
        if (TryRimFrame(steeringWheel, out Vector3 rimCentre, out Vector3 rimNormal))
        {
            if (Vector3.Dot(rimNormal, shaftWorld) < 0f) rimNormal = -rimNormal;
            if (Vector3.Angle(rimNormal, shaftWorld) < 15f) shaftWorld = rimNormal;
            var pivot = new GameObject("AMG GT 63 S steering column pivot").transform;
            pivot.SetParent(steeringWheel.parent, false);
            pivot.position = rimCentre; pivot.rotation = steeringWheel.parent.rotation;
            steeringWheel.SetParent(pivot, true);
            steeringWheel = pivot;
            Debug.Log("AMG GT 63 S steering pivot on rim centre " + transform.InverseTransformPoint(rimCentre).ToString("F3") +
                ", axis " + transform.InverseTransformDirection(shaftWorld).ToString("F3"));
        }
        shaftLocal = steeringWheel.parent.InverseTransformDirection(shaftWorld).normalized;
        steeringRest = steeringWheel.localRotation;
    }

    // Centre (AABB of the centrally symmetric rim) and plane normal (PCA)
    // of the rim submesh, in world space.
    static bool TryRimFrame(Transform wheel, out Vector3 centre, out Vector3 normal)
    {
        centre = normal = Vector3.zero;
        var filter = wheel.GetComponent<MeshFilter>(); var renderer = wheel.GetComponent<MeshRenderer>();
        if (filter == null || renderer == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) return false;
        var mesh = filter.sharedMesh; var mats = renderer.sharedMaterials; var vertices = mesh.vertices;
        var points = new List<Vector3>();
        for (int sub = 0; sub < mesh.subMeshCount && sub < mats.Length; sub++)
        {
            if (mats[sub] == null || !mats[sub].name.StartsWith("Alcantara", StringComparison.Ordinal)) continue;
            foreach (int index in mesh.GetTriangles(sub)) points.Add(wheel.TransformPoint(vertices[index]));
        }
        if (points.Count < 30) return false;
        Vector3 min = points[0], max = points[0], mean = Vector3.zero;
        foreach (var p in points) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); mean += p; }
        mean /= points.Count; centre = (min + max) * .5f;
        // Covariance; the two largest principal directions span the rim plane.
        float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
        foreach (var q in points) { Vector3 d = q - mean; xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z; }
        Vector3 Mul(Vector3 v) => new Vector3(xx * v.x + xy * v.y + xz * v.z, xy * v.x + yy * v.y + yz * v.z, xz * v.x + yz * v.y + zz * v.z);
        Vector3 e1 = new Vector3(1f, .3f, .2f).normalized; for (int i = 0; i < 60; i++) e1 = Mul(e1).normalized;
        Vector3 e2 = Vector3.Cross(e1, Vector3.up).normalized;
        for (int i = 0; i < 60; i++) { e2 = Mul(e2); e2 = (e2 - Vector3.Dot(e2, e1) * e1).normalized; }
        normal = Vector3.Cross(e1, e2).normalized;
        return normal.sqrMagnitude > .5f;
    }

    // Diagnostics only (NeonAmgGt63WindowsQa): show a fixed road-wheel angle.
    internal float? QaSteeringAngle;

    void BindLampExtras()
    {
        var mirrors = new List<Renderer>();
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.name.StartsWith("AMG_Lamp_MirrorSignal_", StringComparison.Ordinal)) mirrors.Add(renderer);
            if (renderer.name == "AMG_Lamp_Plate") plateLamp = renderer;
        }
        mirrorSignals = mirrors.ToArray();
        var template = Resources.Load<Material>("NeonVillaCityWindow");
        if (template != null)
        {
            signalMaterial = new Material(template) { name = "AMG GT 63 S mirror indicator" };
            SetColor(signalMaterial, "_BaseColor", new Color(1f, .30f, .02f, 1f));
            signalMaterial.EnableKeyword("_EMISSION"); SetColor(signalMaterial, "_EmissionColor", new Color(1f, .22f, .004f) * 2.2f);
            plateMaterial = new Material(template) { name = "AMG GT 63 S licence plate lamp" };
            SetColor(plateMaterial, "_BaseColor", new Color(.95f, .97f, 1f, 1f));
            plateMaterial.EnableKeyword("_EMISSION"); SetColor(plateMaterial, "_EmissionColor", new Color(.92f, .95f, 1f) * 1.4f);
            created.Add(signalMaterial); created.Add(plateMaterial);
        }
        if (mirrorSignals.Length > 0) signalOff = mirrorSignals[0].sharedMaterial;
        if (plateLamp != null)
        {
            plateOff = plateLamp.sharedMaterial;
            var go = new GameObject("AMG GT 63 S licence plate light");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, .17f + bodyOffset, -2.30f);
            // Points down onto the plate recess; the short range keeps the
            // light on the plate and bumper, never as a pool on the road.
            go.transform.localRotation = Quaternion.Euler(80f, 180f, 0f);
            plateLight = go.AddComponent<Light>();
            plateLight.type = LightType.Spot; plateLight.spotAngle = 110f; plateLight.innerSpotAngle = 60f;
            plateLight.range = .45f; plateLight.intensity = 1.2f; plateLight.color = new Color(.95f, .97f, 1f);
            plateLight.shadows = LightShadows.None; plateLight.enabled = false;
            owned.Add(go);
        }
    }

    void SetBodyOffset(float value)
    {
        if (body == null) return;
        body.localPosition += Vector3.up * (value - bodyOffset);
        bodyOffset = value;
        if (plateLight != null) plateLight.transform.localPosition = new Vector3(0f, .17f + bodyOffset, -2.30f);
    }

    // Skylight through the (shadow-casting) glass: a soft, shadowless fill that
    // keeps the cabin readable by day and follows the sun's intensity, so it
    // fades out at night. Exterior panels face away from it and stay unlit.
    Light cabinDaylight;
    void CreateCabinDaylight()
    {
        if (car == null || cabinDaylight != null) return;
        var go = new GameObject("AMG GT 63 S cabin daylight");
        go.transform.SetParent(car.transform, false);
        // A wide spot from the headliner pointing down and forward: it lights
        // dash, wheel and seats like the sky does, while the rear-view mirror
        // (above and in front of it) stays outside the cone.
        go.transform.localPosition = new Vector3(0f, .52f, .15f);
        go.transform.localRotation = Quaternion.Euler(68f, 0f, 0f);
        cabinDaylight = go.AddComponent<Light>();
        cabinDaylight.type = LightType.Spot; cabinDaylight.spotAngle = 110f; cabinDaylight.innerSpotAngle = 70f; cabinDaylight.range = 1.4f; cabinDaylight.shadows = LightShadows.None;
        cabinDaylight.color = new Color(1f, .97f, .93f); cabinDaylight.intensity = 0f;
        owned.Add(go);
    }

    void UpdateCabinDaylight()
    {
        if (cabinDaylight == null) return;
        var sun = RenderSettings.sun;
        float daylight = sun != null && sun.isActiveAndEnabled ? Mathf.Clamp(sun.intensity, 0f, 3f) * Mathf.Clamp01(-sun.transform.forward.y * 3f) : 0f;
        cabinDaylight.intensity = CabinDaylightStrength * daylight;
        cabinDaylight.enabled = cabinDaylight.intensity > .01f;
    }
    internal static float CabinDaylightStrength = .35f;

    void LateUpdate()
    {
        UpdateCabinDaylight();
        foreach (var wheel in wheels) wheel.pose?.Update();
        CalibrateBody();
        if (steeringWheel != null && car != null)
        {
            // About 13.5:1 overall: the X290 rack with 4MATIC+ front axle.
            float angle = Mathf.Clamp((QaSteeringAngle ?? car.SteeringAngle) * 13.5f, -450f, 450f);
            steeringWheel.localRotation = Quaternion.AngleAxis(-angle, shaftLocal) * steeringRest;
        }
        UpdateLampExtras();
    }

    // The wheels follow the WheelColliders exactly (hub on the collider mount),
    // so the tyre always meets the road. Once the parked car has settled,
    // place the body so its arches sit over the measured resting hubs.
    void CalibrateBody()
    {
        if (bodyCalibrated || wheels.Count != 4 || car == null) return;
        if (Mathf.Abs(car.SpeedKmh) > 1f) { settleTime = 0f; return; }
        int grounded = 0; float sum = 0f;
        foreach (var wheel in wheels)
        {
            if (!wheel.collider.GetGroundHit(out _)) continue;
            grounded++;
            sum += transform.InverseTransformPoint(wheel.steer.position).y;
        }
        if (grounded < 4) { settleTime = 0f; return; }
        settleTime += Time.deltaTime;
        if (settleTime < .6f) return;
        // Authored hub height relative to the model: 0.3618 m above its base,
        // whose base sits at -0.70 m (VillaVehicleSelection.CreateModel).
        float authoredHub = .3618f - .7f - .0009f;
        float measured = sum / 4f, previous = bodyOffset;
        SetBodyOffset(Mathf.Clamp(measured - authoredHub, -.20f, .12f));
        bodyCalibrated = true;
        // The lamp overlays are generated from the body geometry: rebuild
        // them once if the settled body moved noticeably.
        if (lights != null && Mathf.Abs(bodyOffset - previous) > .003f) lights.NotifyVehicleVisualChanged();
        Debug.Log("AMG GT 63 S body offset calibrated: " + bodyOffset.ToString("F3") + " m");
    }

    void UpdateLampExtras()
    {
        if (lights == null) return;
        bool blink = NeonVehicleLightProfile.BlinkOn;
        for (int i = 0; i < mirrorSignals.Length; i++)
        {
            var r = mirrorSignals[i]; if (r == null || signalMaterial == null) continue;
            bool left = r.name.EndsWith("_L", StringComparison.Ordinal);
            bool on = blink && (left ? lights.LeftIndicatorOn : lights.RightIndicatorOn);
            var want = on ? signalMaterial : signalOff;
            if (r.sharedMaterial != want) r.sharedMaterial = want;
        }
        bool position = lights.PositionLightsOn || lights.HeadlightsOn;
        if (plateLamp != null && plateMaterial != null)
        {
            var want = position ? plateMaterial : plateOff;
            if (plateLamp.sharedMaterial != want) plateLamp.sharedMaterial = want;
        }
        if (plateLight != null) plateLight.enabled = position;
    }

    void OnDestroy()
    {
        foreach (var m in created) if (m != null) Destroy(m);
        foreach (var o in owned) if (o != null) Destroy(o);
    }
}
