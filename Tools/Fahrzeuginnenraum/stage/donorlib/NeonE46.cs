using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

// BMW M3 E46 (2005 coupe, model by OUTPISTON, CC BY-NC-SA 4.0, private project only) as a new car without a new
// Unity player build: the GLB in StreamingAssets/Fahrzeuge is loaded once (glTFast) into a template, which
// NeonHiddenVehicles (ResourcesAPI) hands out for "GarageVehicles/bmw_m3_e46"; the id is added to the fleet list.
// The generic car builder of the game then scales and places it; this component connects wheels to the colliders.
[DefaultExecutionOrder(32000)]   // after NeonLampLensDetail (31500), which forces one red level on every lamp
public sealed class NeonE46 : MonoBehaviour
{
    const string Old = "mercedes_s65_w222";
    public const string Id = "bmw_m3_e46", Resource = "GarageVehicles/" + Id;
    public static bool Ready; public static string Status = "";
    static GameObject template; GLTFast.GltfImport import;
    PrototypeCarController car;

    public static UnityEngine.Object Asset(string path) => Ready && string.Equals(path, Resource, StringComparison.OrdinalIgnoreCase) ? template : null;

    async void Start()
    {
        string file = Path.Combine(Application.streamingAssetsPath, "Fahrzeuge", Id + ".glb");
        if (!File.Exists(file)) { Status = "Datei fehlt"; return; }
        try
        {
            import = new GLTFast.GltfImport();
            if (!await import.LoadFile(file)) { Status = "Laden fehlgeschlagen"; return; }
            // Inactive parent, active template: a copy placed under a car is active like one of a prefab.
            var shelf = new GameObject("Neon vehicle library"); shelf.transform.SetParent(transform, false); shelf.SetActive(false);
            template = new GameObject(Id); template.transform.SetParent(shelf.transform, false);
            if (!await import.InstantiateMainSceneAsync(template.transform)) { Status = "Instanz fehlgeschlagen"; return; }
            Register(); Ready = true; Status = "bereit";
            Debug.Log("E46 ready: " + template.GetComponentsInChildren<Renderer>(true).Length + " Renderer; " + regInfo);
        }
        catch (Exception e) { Status = e.Message; Debug.LogException(e); }
    }
    void OnDestroy() { import?.Dispose(); }

    static string regInfo = "";
    static void Register()
    {
        try
        {
            var f = typeof(GarageVehicleCollection).GetField("StandardFleetIds", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            var list = new List<string>((IReadOnlyList<string>)f.GetValue(null));
            if (!list.Contains(Id))
            {
                // Compiled game code keeps the original list object (static readonly): the slot of the removed S65 is
                // reused in place; replacing the field only reaches readers that go through reflection.
                var inner = f.GetValue(null).GetType().GetField("list", Private)?.GetValue(f.GetValue(null)) as string[];
                int k = inner != null ? Array.IndexOf(inner, Old) : -1;
                if (k >= 0) { inner[k] = Id; regInfo = "Platz S65, "; }
                else { list.Add(Id); f.SetValue(null, list.AsReadOnly()); regInfo = "neues Feld, "; }
            }
            regInfo += "Flotte " + ((IReadOnlyList<string>)f.GetValue(null)).Count;
        }
        catch (Exception e) { regInfo = "Flotte Fehler " + e.Message; }
        try
        {
            // Lamp profile (xenon projectors with corona rings, no daytime running light).
            var t = typeof(NeonVehicleLightProfile); var f = t.GetField("profiles", Private);
            var old = (NeonVehicleLightProfile[])f.GetValue(null);
            if (Array.FindIndex(old, p => p.Id == Id) < 0)
            {
                var p = (NeonVehicleLightProfile)Make(t, new Dictionary<string, object> { { "id", Id },
                    { "signature", "E46: twin round xenon/halogen optics with corona rings; L-shaped rear lamps" }, { "reference", "BMW M3 E46 press photos 2001-2006" },
                    { "drl", false }, { "low", 75f }, { "high", 130f }, { "spread", 50f }, { "highSpread", 29f } });
                int k = Array.FindIndex(old, q => q.Id == Old);
                if (k >= 0) old[k] = p; else { var now = new List<NeonVehicleLightProfile>(old) { p }; f.SetValue(null, now.ToArray()); regInfo += ", Licht nur neues Feld"; }
            }
            regInfo += ", Licht ok";
        }
        catch (Exception e) { regInfo += ", Licht Fehler " + (e.InnerException ?? e).Message; }
        try
        {
            // Factory data 2005 M3 coupe (S54B32, 6-speed manual): 252 kW at 7900, 365 Nm at 4900, 1570 kg (EU), 250 km/h.
            // Handling values: the shared F82 set, as for the Supra (similar mass, rear drive).
            var t = typeof(PrototypeCarController).Assembly.GetType("NeonVehicleCalibration"); var f = t.GetField("Profiles", Private);
            var map = (System.Collections.IDictionary)f.GetValue(null);
            if (!map.Contains(Id))
                map[Id] = Make(t, new Dictionary<string, object> {
                    { "geometry", new PrototypeCarController.VehiclePhysicsProfile(2.731f, 1.508f, 1.525f, .333f, .118f, 0f, 1.20f, 1.16f, 1.04f, 1.04f, .60f, 1f, 1f) },
                    { "ratios", new[] { 4.227f, 2.528f, 1.669f, 1.226f, 1f, .828f } },
                    { "topSpeed", 250f }, { "mass", 1570f }, { "finalDrive", 3.62f }, { "reverse", 3.746f }, { "redline", 8000f },
                    { "torque", 365f }, { "power", 252f }, { "torqueFrom", 4000f }, { "torqueUntil", 5500f }, { "powerFrom", 7400f }, { "powerUntil", 7900f },
                    { "absMinimum", .1f }, { "longitudinalGrip", 1.47f },
                    { "tunedTorqueNm", new[] { 365f, 400f, 450f, 520f } }, { "tunedPowerKw", new[] { 252f, 280f, 320f, 380f } }, { "nitroExtraNm", 380f },
                    { "componentTorqueNm", new[] { 365f, 420f, 500f, 600f, 700f } }, { "componentPowerPs", new[] { 0f, 400f, 480f, 580f, 700f } },
                    { "eliteTopSpeed", 310f }, { "engineInertia", .22f }, { "neutralTorqueBudget", 220f },
                    { "steeringReserveDeg", 3.5f }, { "steeringLockSeconds", .17f }, { "normalFrontSideGrip", .90f }, { "lowSpeedFrontSideGrip", .88f } });
            regInfo += ", Fahrwerte ok";
            var sheet = typeof(PrototypeCarController).Assembly.GetType("NeonVehicleSpecSheet"); var table = sheet?.GetField("Table", Private)?.GetValue(null) as System.Collections.IDictionary;
            var series = sheet?.GetNestedType("Series", BindingFlags.Public | BindingFlags.NonPublic);
            if (table != null && series != null && !table.Contains(Id))
            {
                table[Id] = Make(series, new Dictionary<string, object> { { "maker", "BMW" }, { "model", "M3 Coup\u00e9 (E46)" }, { "body", "Sportcoup\u00e9" }, { "layout", "R6" }, { "cc", 3246 },
                    { "aspiration", "Saugmotor" }, { "gearbox", "Schaltgetriebe (6 G\u00e4nge)" }, { "front", "225/45 ZR18" }, { "rear", "255/40 ZR18" } });
                regInfo += ", Datenblatt ok";
            }
        }
        catch (Exception e) { regInfo += ", Fahrwerte Fehler " + (e.InnerException ?? e).Message; }
    }
    const BindingFlags Private = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    // Calls the (private) constructor with the most parameters; named values, everything else at its default.
    static object Make(Type t, Dictionary<string, object> values)
    {
        ConstructorInfo best = null;
        foreach (var c in t.GetConstructors(Private)) if (best == null || c.GetParameters().Length > best.GetParameters().Length) best = c;
        var ps = best.GetParameters(); var args = new object[ps.Length]; int used = 0;
        for (int i = 0; i < ps.Length; i++)
        {
            if (values.TryGetValue(ps[i].Name, out var v)) { args[i] = v; used++; }
            else if (ps[i].HasDefaultValue) args[i] = ps[i].DefaultValue;
            else throw new Exception("Parameter fehlt: " + ps[i].Name);
        }
        if (used != values.Count) throw new Exception("unbekannter Parametername");
        return best.Invoke(args);
    }

    sealed class Wheel { public WheelCollider collider; public Transform steer, roll; public NeonWheelVisualPose pose; public float hubY, radius; public Vector3 hubModel; public Transform model; }
    readonly List<Wheel> wheels = new List<Wheel>(); Transform holder;
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    Transform steering; Quaternion steeringRest; Vector3 steeringAxis; float steerAngle;
    PrototypeFollowCamera follow; float nextRig;
    static readonly bool NativeE46 = (typeof(GarageVehicleCollection).GetField("E46Id", Private)
        ?.GetRawConstantValue() as string) == Id;
    bool granted; float nextGrant, nextBay; string bayInfo = "?";
    // Every home keeps its own saved list of cars; a newly owned car is in none of them and so stood nowhere.
    // It gets the second parking bay of every home the player owns (the car that was last there moves to the
    // collection on the tablet; nothing is removed from ownership).
    void Bay()
    {
        try
        {
            var f = typeof(NeonVillaGarageStorage).GetField("state", Private); var st = f != null ? f.GetValue(null) as NeonVillaGarageStorage.State : null;
            if (st == null || st.homes == null) return;
            string info = "";
            foreach (var home in st.homes)
            {
                if (home == null || home.vehicles == null || !NeonVillaGarageStorage.IsOwned(home.homeId)) continue;
                int at = home.vehicles.IndexOf(Id);
                if (at < 0) { home.vehicles.Insert(Mathf.Min(1, home.vehicles.Count), Id); info += " " + home.homeId + "+"; }
                else if (at > 1) { home.vehicles.RemoveAt(at); home.vehicles.Insert(1, Id); info += " " + home.homeId + " " + (at + 1) + "->2"; }
                else info += " " + home.homeId + "=" + (at + 1);
            }
            if (info != bayInfo) { bayInfo = info; Debug.Log("E46 Stellplatz:" + info); }
        }
        catch (Exception e) { if (bayInfo != "Fehler") { bayInfo = "Fehler"; Debug.LogException(e); } }
    }
    static readonly FieldInfo EyeField = typeof(PrototypeFollowCamera).GetField("driverEye", Private), PitchField = typeof(PrototypeFollowCamera).GetField("cockpitPitch", Private);
    // Driver's eye: 0.52 m behind the steering-wheel centre (-.34, .19, .34), like the other BMW cockpits.
    public static Vector3 Eye = new Vector3(-.34f, .37f, -.17f);
    static readonly bool TrackFromChassis = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-chassis-track") >= 0;
    // WheelInset: owner 27.11. (third time) - straight rear/front photo: tyres 4 cm past the bumper corners (BMW photo:
    // 2 cm at most) -> 6 mm became 31 mm
    public static float WheelInset = .031f, WidthFront = .849f, WidthRear = .962f, RimScale = .955f, TyreScale = .992f;
    static readonly bool WheelReshape = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-model-wheels") < 0;
    static readonly FieldInfo RestField = typeof(NeonWheelVisualPose).GetField("restPosition", BindingFlags.NonPublic | BindingFlags.Instance);
    const float Length = 4.492f, BuilderLength = 4.58f;   // real M3 coupe length; the generic builder scales unknown cars to 4.58 m

    void LateUpdate()
    {
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; }
        if (!NativeE46 && Ready && !granted && Time.unscaledTime > nextGrant)
        {
            // The car is not at a dealer (their lists are fixed in the game code): it is put into the player's garage.
            nextGrant = Time.unscaledTime + 3f;
            var fleet = FindAnyObjectByType<GarageVehicleCollection>();
            if (fleet != null)
            {
                granted = fleet.TryAddOwnedVehicle(Id); string pi;
                // The tablet lists a car only if the game can rate it (fixed table in Assembly-CSharp, added by Tools/Fahrzeuginnenraum/e46patch).
                try { pi = NeonVehiclePerformance.Saved(Id).Label + ", Name " + VillaVehicleSelection.DisplayName(Id); } catch (Exception e) { pi = "Bewertung fehlt (" + e.GetType().Name + "): Spiel-DLL ohne E46-Ergaenzung"; }
                Debug.Log("E46 in garage: " + granted + "; " + pi);
            }
        }
        if (!NativeE46 && granted && Time.unscaledTime > nextBay) { nextBay = Time.unscaledTime + 5f; Bay(); }
        var h = car.transform.Find("Selected car - " + Id);
        if (h == null) { if (holder != null) Release(); holder = null; return; }
        if (h != holder) { Release(); holder = h; connectTime = Time.time; connectUnscaled = Time.unscaledTime; try { Connect(h); } catch (Exception e) { Debug.LogException(e); } }
        foreach (var w in wheels)
        {
            if (w.collider == null || w.steer == null) continue;
            if (w.pose == null)
            {
                w.pose = new NeonWheelVisualPose(w.collider, w.steer, w.roll, default, true);
                // Owner 27.11.: "die Reifen stehen zu weit draussen". The pose puts each wheel on its collider, and the E46
                // runs on a borrowed chassis with a wider track than the real car. So: height from the collider (spring
                // travel, ground contact) as before, but across and along the car the model's own hub - its wheel arches.
                if (!TrackFromChassis && RestField != null)
                {
                    Vector3 hub = w.steer.localPosition, rest = (Vector3)RestField.GetValue(w.pose); w.hubY = hub.y;
                    // measured in the model: rim lip 1.1 cm (front) / 0.1 cm (rear) inside the arch flare - 6 mm more, so the
                    // tyre bulge stays under the flare
                    RestField.SetValue(w.pose, new Vector3(hub.x - Mathf.Sign(hub.x) * WheelInset, rest.y, hub.z));
                    Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "E46 Rad {0}: Modell x {1:F3} z {2:F3}, Fahrwerk x {3:F3} z {4:F3}", wheels.IndexOf(w), hub.x, hub.z, rest.x, rest.z));
                }
            }
            w.pose.Update();
        }
        LiftBody(h);
        if (steering != null)
        {
            steerAngle = Mathf.Lerp(steerAngle, car.SteeringAngle * 14f, Time.deltaTime * 12f);
            steering.localRotation = steeringRest * Quaternion.AngleAxis(steerAngle * SteerSign, steeringAxis);   // owner 26.11.: it turned the wrong way round
        }
        Needles();
        if (follow == null) follow = FindAnyObjectByType<PrototypeFollowCamera>();
        // The camera only allows the cockpit view for cars it knows; for any other id it forces the outside view.
        if (follow != null && follow.ForceChaseView) follow.SetForceChaseView(false);
        if (follow != null && EyeField != null && (Vector3)EyeField.GetValue(follow) != Eye + eyeLift) { EyeField.SetValue(follow, Eye + eyeLift); if (PitchField != null) PitchField.SetValue(follow, 3f); }
        LightLamps(); Beams(); MoveDazzle(); MoveExhaust();
        if (!leatherOff && !leatherDone && Time.unscaledTime > nextLeather) { nextLeather = Time.unscaledTime + 1f; try { Leather(h); } catch (Exception e) { leatherDone = true; Debug.LogException(e); } }
        if (grainWanted && !grainDone && Time.unscaledTime > nextGrain) { nextGrain = Time.unscaledTime + 1f; Grain(h); }
        if (Time.unscaledTime > nextRig) { nextRig = Time.unscaledTime + 1f; HideRig(); }
    }

    // Owner 27.11. (second time): "Radabstand passt nicht, Felgen zu gross, Reifen auch". Side photo: the tyres filled the
    // arches with no gap and the car measured 1.30 m high instead of 1.37 m - the body sat ~6 cm too low on its wheels,
    // because the wheels stand where the borrowed chassis puts them. Once the car stands, everything of the car except
    // the wheels (body, steering wheel, lamps, the lamp rig of the game, exhaust points, driver's eye) is lifted by
    // the difference between the wheel height and the model's own hub height. Physics unchanged.
    bool bodyLifted; float connectTime, connectUnscaled, settleSince = -1f; Vector3 liftCar; Transform liftedRig;
    // Owner 27.11. (fourth time): "Fahrwerkshoehe wie beim echten M3 E46". Straight side photo, measured: the gap between
    // tyre top and arch lip was 11 cm front / 8 cm rear after lifting the body to the model's own hub height (the model
    // is built with big gaps); a stock E46 M3 shows about 2.3 cm (photo, tyre 66 cm as scale). Before any lift it was
    // 2.2 cm front and -1.1 cm rear. So the body is set per axle: once the car stands, the gap above every tyre is
    // measured on the body itself (lowest paint vertex over the tyre centre) and the body is lifted/pitched so that
    // front and rear both get RideGap. Everything of the car except the wheels moves (body, steering wheel, lamps,
    // lamp rig, exhaust points, driver's eye). Physics unchanged.
    public static float RideGapFront = .025f, RideGapRear = .025f;
    void LiftBody(Transform h)
    {
        if (bodyLifted)
        {
            var rg = car.transform.Find("Vehicle lights");
            if (rg != null && rg != liftedRig) { liftedRig = rg; rg.localPosition = LiftCarPoint(h, rg.localPosition); rg.localRotation = liftRot * rg.localRotation; }
            return;
        }
        if (TrackFromChassis || wheels.Count != 4 || RestField == null) return;
        foreach (var w in wheels) if (w.pose == null) return;
        var rb = car.GetComponent<Rigidbody>(); bool grounded = true; foreach (var w in wheels) grounded &= w.collider != null && w.collider.isGrounded;
        bool still = rb != null && rb.linearVelocity.magnitude < .3f && grounded;
        if (still) { if (settleSince < 0f) settleSince = Time.time; } else settleSince = -1f;
        bool ready = (still && Time.time - settleSince > 1f && Time.time - connectTime > 2f) || Time.time - connectTime > 15f;
        // photo test: the QA freezes game time (the car hovers) - "-neon-e46-lift <m>" applies a uniform lift at once
        float forced = 0f; int fi = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-lift");
        if (fi >= 0 && fi + 1 < Environment.GetCommandLineArgs().Length) float.TryParse(Environment.GetCommandLineArgs()[fi + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out forced);
        if (forced != 0f && Time.unscaledTime - connectUnscaled > 1f) ready = true; else if (forced != 0f) return;
        if (!ready) return;
        bodyLifted = true;
        // body paint vertices in car space (arch lips)
        var pts = new List<Vector3>(); var w2c = car.transform.worldToLocalMatrix;
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (IsWheelPart(r.transform)) continue;
            string rn = r.name.ToLowerInvariant(); if (!rn.Contains("body") && !rn.Contains("bumper")) continue;
            bool paint = false; foreach (var m in r.sharedMaterials) if (m != null && m.name.ToLowerInvariant().StartsWith("body", StringComparison.Ordinal)) paint = true;
            if (!paint) continue;
            var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            var M = w2c * r.transform.localToWorldMatrix; foreach (var v in mf.sharedMesh.vertices) pts.Add(M.MultiplyPoint3x4(v));
        }
        float lf = 0f, lr = 0f, zf = 0f, zr = 0f, yh = 0f; int nf = 0, nr = 0; var sb = new System.Text.StringBuilder();
        foreach (var w in wheels)
        {
            Vector3 hub = car.transform.InverseTransformPoint(w.steer.position); float R = w.radius > .1f ? w.radius : .33f;
            float lip = float.MaxValue;
            foreach (var p in pts)
                // photo test: the M3 arch lip flares out ~15 cm beyond the hub - a +-10 cm window missed it and found a
                // higher crease (gap read 10.5 cm, body went 8 cm down into the tyres)
                if (Mathf.Abs(p.z - hub.z) < .05f && Mathf.Abs(p.x) > Mathf.Abs(hub.x) - .05f && Mathf.Abs(p.x) < Mathf.Abs(hub.x) + .28f && p.y > hub.y + .5f * R && p.y < hub.y + 2.2f * R) lip = Mathf.Min(lip, p.y);
            if (lip == float.MaxValue) { sb.Append(" [kein Radlauf gefunden]"); continue; }
            float gap = lip - (hub.y + R); bool front = hub.z > 0f; float want = (front ? RideGapFront : RideGapRear) - gap;
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [{0} Luft {1:F3} m, Radius {2:F3}]", front ? "vorn" : "hinten", gap, R);
            Vector3 hh = h.InverseTransformPoint(w.steer.position); yh += hh.y / 4f;
            if (front) { lf += want; zf += hh.z; nf++; } else { lr += want; zr += hh.z; nr++; }
        }
        Debug.Log("E46 Radlauf vorher:" + sb);
        if (nf == 0 || nr == 0) return;
        lf /= nf; lr /= nr; zf /= nf; zr /= nr;
        if (forced != 0f) { lf = lr = forced; }
        lf = Mathf.Clamp(lf, -.12f, .15f); lr = Mathf.Clamp(lr, -.12f, .15f);
        // h-space: lift (lf+lr)/2 and pitch about the middle between the axles (small angle; +z = front)
        float zm = (zf + zr) * .5f, ang = -Mathf.Atan2(lf - lr, zf - zr) * Mathf.Rad2Deg;
        liftPivot = new Vector3(0f, yh, zm); liftRot = Quaternion.AngleAxis(ang, Vector3.right); liftUp = (lf + lr) * .5f;
        foreach (Transform c in h)
        {
            if (c.name.StartsWith("E46 wheel steer", StringComparison.Ordinal)) continue;
            c.localPosition = LiftH(c.localPosition); c.localRotation = liftRot * c.localRotation;
        }
        for (int i = 0; i < dazzle.Count; i++) dazzle[i] = LiftCarPoint(h, dazzle[i]);
        dazzleMoved = false;
        if (outlets != null) for (int i = 0; i < outlets.Length; i++) outlets[i] = LiftCarPoint(h, outlets[i]);
        nextExhaust = 0f;
        eyeLift = LiftCarPoint(h, Eye) - Eye;
        Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "E46 Karosserie gesetzt: vorn {0:+0.000;-0.000} m, hinten {1:+0.000;-0.000} m, Neigung {2:F2} Grad (still {3})", lf, lr, ang, still));
    }
    Vector3 liftPivot; Quaternion liftRot = Quaternion.identity; float liftUp;
    Vector3 LiftH(Vector3 p) => liftPivot + liftRot * (p - liftPivot) + new Vector3(0f, liftUp, 0f);
    Vector3 LiftCarPoint(Transform h, Vector3 q) => car.transform.InverseTransformPoint(h.TransformPoint(LiftH(h.InverseTransformPoint(car.transform.TransformPoint(q)))));
    bool IsWheelPart(Transform t) { for (; t != null; t = t.parent) if (t.name.StartsWith("E46 wheel", StringComparison.Ordinal)) return true; return false; }
    Vector3 eyeLift;
    void Release()
    {
        grainDone = false; leatherDone = false; bodyLifted = false; settleSince = -1f; eyeLift = Vector3.zero; liftCar = Vector3.zero; liftedRig = null; liftRot = Quaternion.identity; liftUp = 0f; liftPivot = Vector3.zero;
        wheels.Clear(); steering = null; nSpeed = nTach = nFuel = null; mInner = mLed = null; ledKnown = false; tailParts.Clear(); blinkL.Clear(); blinkR.Clear(); mGauge = mNeedle = mWide = null; outlets = null; mHead = mHigh = mTail = mStop = mReverse = null; mLens = null; lowLenses.Clear(); mSprAmberHalo = mSprHalo = mSprWarm = mSprAmberFront = mSprTail = mSprAmber = mSprXenon = mSprHigh = null; tailSprites.Clear(); xenonGlare.Clear(); highGlare.Clear(); warmGlow.Clear(); dazzle.Clear(); dazzleMoved = false; lampState = -1;
        foreach (var o in owned) if (o != null) Destroy(o);
        owned.Clear();
    }

    // The lighting system has no lamp geometry rules for this car and draws plain boxes: hidden; the lamps of the
    // model are lit by this component instead.
    void HideRig()
    {
        var rig = car.transform.Find("Vehicle lights"); if (rig == null) return;
        foreach (var r in rig.GetComponentsInChildren<MeshRenderer>(true)) if (!r.forceRenderingOff) r.forceRenderingOff = true;
    }

    void Connect(Transform h)
    {
        if (car.wheels == null || car.wheels.Length != 4 || h.childCount == 0) return;
        Transform model = h.GetChild(0);
        // True size: scale down from the builder's 4.58 m, keep centre and ground contact.
        {
            Bounds before = BoundsOf(model);
            model.localScale *= Length / BuilderLength;
            Bounds after = BoundsOf(model);
            model.position += new Vector3(before.center.x - after.center.x, before.min.y - after.min.y, before.center.z - after.center.z);
        }
        Glass(h); Lamps(h); Tyres(h); Outlets(h);
        try { nSpeed = NeedlePivot(h, "speed_min", out aSpeed); nTach = NeedlePivot(h, "tach_min", out aTach); nFuel = NeedlePivot(h, "fuel_min", out aFuel); speedDeg = tachDeg = 0f; }
        catch (Exception e) { Debug.LogException(e); }
        Debug.Log("E46 Zeiger: Tacho " + (nSpeed != null) + ", Drehzahl " + (nTach != null) + ", Tank " + (nFuel != null) + ", Achse " + aSpeed.ToString("F2"));
        // Owner 27.11.: wheels too big / too far out. Measured in the model: tyres 265 mm wide on both axles (real E46 M3:
        // 225 front, 255 rear), rim with lip 50.4 cm (18-inch Style 67: about 48 cm), so the sidewall was 8 cm instead
        // of 10 cm. Per wheel (car space): width scaled about the tyre centre, rim radius x RimScale, tyre bead follows
        // the rim while the outer diameter stays (x TyreScale).
        var wc4 = new Vector3[4]; var wr4 = new Vector2[4]; var wn4 = new int[4];   // centre, (inner, outer) tyre radius
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = r.name.ToLowerInvariant(); if (!n.Contains("_wheel_") || !n.Contains("tire")) continue;
            var mf = r.GetComponent<MeshFilter>(); var src = mf != null ? mf.sharedMesh : null; if (src == null || !src.isReadable) continue;
            var M = car.transform.worldToLocalMatrix * r.transform.localToWorldMatrix; var pts = new List<Vector3>(); foreach (var q in src.vertices) pts.Add(M.MultiplyPoint3x4(q));
            for (int k = 0; k < 4; k++)
            {
                bool left = (k & 1) == 0, front = k < 2; Vector3 lo = Vector3.one * 99f, hi = -lo; int c = 0;
                foreach (var p in pts) if ((p.x < 0f) == left && (p.z > 0f) == front) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); c++; }
                if (c == 0) continue;
                wc4[k] = (lo + hi) * .5f; wn4[k] = c; float rin = 9f, rout = 0f;
                foreach (var p in pts) if ((p.x < 0f) == left && (p.z > 0f) == front) { float rr = new Vector2(p.y - wc4[k].y, p.z - wc4[k].z).magnitude; rin = Mathf.Min(rin, rr); rout = Mathf.Max(rout, rr); }
                wr4[k] = new Vector2(rin, rout);
            }
        }
        // Both wheels of an axle are one mesh in this model: split left/right.
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!r.name.ToLowerInvariant().Contains("_wheel_")) continue;
            var mf = r.GetComponent<MeshFilter>(); var src = mf != null ? mf.sharedMesh : null;
            if (src == null || !src.isReadable || r.bounds.size.x < 1f) continue;
            var v = src.vertices; var toCar = car.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
            var copy = Instantiate(r.gameObject, r.transform.parent); copy.name = r.name + " R"; r.name += " L";
            for (int side = 0; side < 2; side++)
            {
                var m = Instantiate(src); m.name = src.name + (side == 0 ? " L" : " R"); owned.Add(m);
                Vector3 lo = Vector3.one * 1e9f, hi = -lo;
                for (int sub = 0; sub < src.subMeshCount; sub++)
                {
                    var t = src.GetTriangles(sub); var keep = new List<int>(t.Length / 2);
                    for (int k = 0; k + 2 < t.Length; k += 3)
                        if ((toCar.MultiplyPoint3x4(v[t[k]]).x < 0f) == (side == 0)) { for (int q = 0; q < 3; q++) { keep.Add(t[k + q]); lo = Vector3.Min(lo, v[t[k + q]]); hi = Vector3.Max(hi, v[t[k + q]]); } }
                    m.SetTriangles(keep, sub, false);
                }
                m.bounds = new Bounds((lo + hi) * .5f, hi - lo);   // only the used half (the vertices of both wheels stay in the copy)
                if (WheelReshape)
                {
                    bool tyreMesh = r.name.ToLowerInvariant().Contains("tire"); var inv = toCar.inverse; var vv = m.vertices;
                    for (int q = 0; q < vv.Length; q++)
                    {
                        Vector3 p = toCar.MultiplyPoint3x4(vv[q]); int k = (p.z > 0f ? 0 : 2) + (p.x < 0f ? 0 : 1); if (wn4[k] == 0) continue;
                        Vector3 c = wc4[k]; float wsc = k < 2 ? WidthFront : WidthRear;
                        float dy = p.y - c.y, dz = p.z - c.z, rr = Mathf.Sqrt(dy * dy + dz * dz), rn = rr;
                        float rin = wr4[k].x, rout = wr4[k].y, rin2 = rin * RimScale, rout2 = rout * TyreScale;
                        if (!tyreMesh) rn = rr * RimScale;
                        else if (rr >= rin * .98f) rn = rin2 + (rr - rin) * (rout2 - rin2) / Mathf.Max(.01f, rout - rin);
                        else rn = rr * RimScale;
                        float f = rr > 1e-5f ? rn / rr : 1f;
                        p = new Vector3(c.x + (p.x - c.x) * wsc, c.y + dy * f, c.z + dz * f);
                        vv[q] = inv.MultiplyPoint3x4(p);
                    }
                    m.vertices = vv;   // bounds stay those of the used half (slightly larger now)
                }
                (side == 0 ? mf : copy.GetComponent<MeshFilter>()).sharedMesh = m;
            }
        }
        var parts = new List<Renderer>[4]; var centre = new Vector3[4]; var count = new int[4];
        for (int i = 0; i < 4; i++) parts[i] = new List<Renderer>();
        int Nearest(Vector3 p)
        {
            int best = -1; float d = 9f;
            for (int i = 0; i < 4; i++)
            {
                var wc = car.wheels[i]?.collider; if (wc == null) continue;
                Vector3 delta = p - wc.transform.TransformPoint(wc.center); delta.y = 0f;
                if (delta.sqrMagnitude < d) { d = delta.sqrMagnitude; best = i; }
            }
            return d < .45f * .45f ? best : -1;
        }
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = r.name.ToLowerInvariant();
            if (!n.StartsWith("bmw_e46m3", StringComparison.Ordinal)) continue;
            bool tyre = n.Contains("_wheel_"), brake = n.Contains("rotor") || n.Contains("caliper");
            if (!tyre && !brake) continue;
            int k = Nearest(r.bounds.center); if (k < 0) continue;
            parts[k].Add(r);
            if (n.Contains("tire_0")) { centre[k] += r.bounds.center; count[k]++; }
        }
        for (int i = 0; i < 4; i++)
        {
            if (count[i] == 0) continue;
            var steer = new GameObject("E46 wheel steer " + i).transform; steer.SetParent(h, false); steer.position = centre[i] / count[i];
            var roll = new GameObject("E46 wheel roll " + i).transform; roll.SetParent(steer, false);
            foreach (var r in parts[i]) r.transform.SetParent(r.name.ToLowerInvariant().Contains("caliper") ? steer : roll, true);
            Vector3 cc = car.transform.InverseTransformPoint(steer.position); int kk = (cc.z > 0f ? 0 : 2) + (cc.x < 0f ? 0 : 1);
            float rad = wn4[kk] > 0 ? wr4[kk].y * (WheelReshape ? TyreScale : 1f) : 0f;
            wheels.Add(new Wheel { collider = car.wheels[i].collider, steer = steer, roll = roll, model = model, hubModel = model.InverseTransformPoint(steer.position), radius = rad });
        }
        // Steering wheel: one pivot in its centre, turning about the column (rim plane normal from the leather rim).
        var rim = new List<Renderer>(); Bounds sb = default; bool any = false;
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
            if (r.name.StartsWith("bmw_e46m3_05_cockpit_steering_wheel", StringComparison.Ordinal)) { rim.Add(r); if (r.name.Contains("bump_leather")) { sb = r.bounds; any = true; } }
        if (any)
        {
            var pivot = new GameObject("E46 steering wheel").transform; pivot.SetParent(h, false); pivot.position = sb.center;
            // The rim is tilted: its thin direction lies in the y/z plane.
            Vector3 size = h.InverseTransformVector(sb.size); float tilt = Mathf.Atan2(Mathf.Abs(size.z), Mathf.Abs(size.y));
            steeringAxis = new Vector3(0f, Mathf.Sin(tilt), -Mathf.Cos(tilt)).normalized;
            foreach (var r in rim) r.transform.parent.SetParent(pivot, true);
            steering = pivot; steeringRest = pivot.localRotation; steerAngle = 0f;
        }
        Debug.Log("E46 wheels connected: " + wheels.Count + ", Lenkrad " + (steering != null) + ", Achse " + steeringAxis.ToString("F2"));
    }

    // Instrument needles (26.11.2026, owner: "tacho funktioniert nicht"): the model has rigid needles at their rest
    // position (nodes speed_min / tach_min / fuel_min: needle + hub). Each pair gets a pivot in the hub centre and turns
    // about the dial normal. Dial scale measured on the model's own dial texture: speedometer .94 deg per km/h (needle
    // rests just below the 20 mark), rev counter 26.2 deg per 1000 rpm from 0, fuel 81 deg from empty to full.
    // -neon-e46-gauge <km/h> <rpm> shows fixed values for a photo.
    public static float SteerSign = 1f;
    Transform nSpeed, nTach, nFuel; Vector3 aSpeed, aTach, aFuel; float speedDeg, tachDeg;
    static readonly float[] gaugeTest = GaugeTest();
    static float[] GaugeTest()
    {
        var a = Environment.GetCommandLineArgs(); int k = Array.IndexOf(a, "-neon-e46-gauge"); var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (k < 0 || k + 2 >= a.Length || !float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, inv, out float v) || !float.TryParse(a[k + 2], System.Globalization.NumberStyles.Float, inv, out float r)) return null;
        return new[] { v, r };
    }
    Transform NeedlePivot(Transform h, string part, out Vector3 axis)
    {
        axis = Vector3.back; MeshRenderer needle = null, hub = null;
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
            if (r.name.Contains("cockpit_" + part + "_")) { if (r.name.Contains("gauge_needle")) needle = r; else hub = r; }
        if (needle == null || hub == null) return null;
        // Axis = normal of the dial face around the hub (area weighted). The needle's own normals were tried first:
        // 9 degrees off, the needle tips sank into the dial.
        Vector3 n = Vector3.zero, centre = h.InverseTransformPoint(hub.bounds.center);
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!r.name.Contains("gauge_emissive")) continue;
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null; if (mesh == null || !mesh.isReadable) continue;
            var toH = h.worldToLocalMatrix * r.transform.localToWorldMatrix; var v = mesh.vertices; var t = mesh.triangles;
            for (int k = 0; k + 2 < t.Length; k += 3)
            {
                Vector3 a = toH.MultiplyPoint3x4(v[t[k]]), b = toH.MultiplyPoint3x4(v[t[k + 1]]), c = toH.MultiplyPoint3x4(v[t[k + 2]]);
                if (((a + b + c) / 3f - centre).magnitude > .075f) continue;
                Vector3 q = Vector3.Cross(b - a, c - a); if (q.z > 0f) q = -q; n += q;
            }
        }
        if (n.sqrMagnitude < 1e-12f) n = new Vector3(0f, .3f, -1f);
        n.Normalize(); if (n.z > 0f) n = -n;                    // towards the driver
        var p = new GameObject("E46 Zeiger " + part).transform; p.SetParent(h, false); p.position = hub.bounds.center;
        needle.transform.SetParent(p, true); hub.transform.SetParent(p, true); axis = n; return p;
    }
    void Needles()
    {
        if (nSpeed == null && nTach == null) return;
        float v = gaugeTest != null ? gaugeTest[0] : Mathf.Abs(car.SpeedKmh), rpm = gaugeTest != null ? gaugeTest[1] : car.EngineRpm;
        float k = gaugeTest != null ? 1f : 1f - Mathf.Exp(-Time.deltaTime * 14f);
        speedDeg = Mathf.Lerp(speedDeg, Mathf.Clamp(v * .94f - 16f, 0f, 268f), k);
        tachDeg = Mathf.Lerp(tachDeg, Mathf.Clamp(rpm * .0262f, 0f, 240f), k);
        if (nSpeed != null) nSpeed.localRotation = Quaternion.AngleAxis(speedDeg * GaugeSign, aSpeed);
        if (nTach != null) nTach.localRotation = Quaternion.AngleAxis(tachDeg * GaugeSign, aTach);
        if (nFuel != null) nFuel.localRotation = Quaternion.AngleAxis(58f * GaugeSign, aFuel);
    }
    public static float GaugeSign = 1f;

    // Lamps of the model itself: lit by emission with their own texture (first version: low beam, tail, brake,
    // third brake light, reversing light; indicators follow).
    public static float XenonGlare = .085f; readonly List<Vector3> dazzle = new List<Vector3>(); readonly List<Renderer> warmGlow = new List<Renderer>(); bool dazzleMoved; float nextDazzle;
    // The lighting system puts its beam dazzle (the glare when looking into the low beam, same as on every other car)
    // at a default spot for a car it does not know: moved onto the real projectors.
    void MoveDazzle()
    {
        if (dazzleMoved || dazzle.Count == 0 || Time.unscaledTime < nextDazzle) return;
        nextDazzle = Time.unscaledTime + 1f;
        var rig = car.transform.Find("Vehicle lights"); if (rig == null || NeonLampGlare.ActiveSourceCount == 0) return;
        foreach (var c in dazzle) NeonLampGlare.MoveFrontDazzle(rig, c.x < 0f, rig.InverseTransformPoint(car.transform.TransformPoint(c + Vector3.forward * .03f)));
        dazzleMoved = true; Debug.Log("E46 Blendung an die Projektoren gesetzt: " + NeonLampGlare.DescribeSources(car.transform));
    }
    public static float LensRadius = .041f, LensForward = .012f; Material mLens; readonly List<Renderer> lowLenses = new List<Renderer>();
    Material mHead, mHigh, mTail, mStop, mReverse; int lampState = -1; NeonVehicleLightingSystem lights;
    void Lamps(Transform h)
    {
        Material Lit(Material src, string name)
        {
            var m = new Material(src) { name = src.name + " E46 " + name };
            var tex = m.HasProperty("baseColorTexture") ? m.GetTexture("baseColorTexture") : null;
            if (tex != null && m.HasProperty("emissiveTexture")) m.SetTexture("emissiveTexture", tex);
            m.EnableKeyword("_EMISSIVE"); m.SetColor("emissiveFactor", Color.black); owned.Add(m); return m;
        }
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            var m = r.sharedMaterial; if (m == null || !m.HasProperty("emissiveFactor")) continue;
            string n = r.name;
            if (n.Contains("_taillight") && m.name == "tail_light_lod0") LedSprites(r, h, true, n.Contains("taillightL"));
            if (n.Contains("_taillight") && m.name == "reverse_light_lod0") LedSprites(r, h, false, n.Contains("taillightL"));
            if (n.Contains("_headlight") && m.name == "head_light")
            {
                // Real E46 (xenon): the OUTER round lamp is the low-beam projector, the inner one the high beam. The mesh
                // holds both: the projector lens (outer fifth) and the inner reflector -> two submeshes.
                if (mHigh == null) mHigh = Lit(m, "Fernlicht");
                if (mHead == null) { mHead = Lit(m, "Abblendlicht"); if (mHead.HasProperty("emissiveTexture")) mHead.SetTexture("emissiveTexture", null); }
                var mf = r.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh != null && mesh.isReadable && mesh.subMeshCount == 1)
                {
                    var toCar = car.transform.worldToLocalMatrix * r.transform.localToWorldMatrix; var v = mesh.vertices; var t = mesh.triangles;
                    float lo = 99f, hi = 0f; foreach (var q in v) { float x = Mathf.Abs(toCar.MultiplyPoint3x4(q).x); lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x); }
                    float cut = Mathf.Lerp(lo, hi, .8f); var inner = new List<int>(); var outer = new List<int>();
                    for (int k = 0; k + 2 < t.Length; k += 3)
                    {
                        float x = Mathf.Abs(toCar.MultiplyPoint3x4((v[t[k]] + v[t[k + 1]] + v[t[k + 2]]) / 3f).x);
                        var list = x > cut ? outer : inner; list.Add(t[k]); list.Add(t[k + 1]); list.Add(t[k + 2]);
                    }
                    var split = Instantiate(mesh); split.name = mesh.name + " geteilt"; split.subMeshCount = 2; split.SetTriangles(inner, 0, false); split.SetTriangles(outer, 1, false); owned.Add(split);
                    mf.sharedMesh = split; r.sharedMaterials = new[] { mHigh, mHead };
                    // The projector part of the model is only the small bulb (64 triangles): photo test showed one white
                    // dot. The lit projector LENS of the real car is a bright disc of about 7 cm -> own disc in front of it.
                    if (outer.Count > 0)
                    {
                        Vector3 c = Vector3.zero; foreach (int i in outer) c += toCar.MultiplyPoint3x4(v[i]); c /= outer.Count;
                        if (mLens == null)
                        {
                            mLens = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "E46 Projektorlinse" };
                            mLens.SetColor("_BaseColor", new Color(15f, 16.5f, 19f, 1f)); if (mLens.HasProperty("_Cull")) mLens.SetFloat("_Cull", 0f); owned.Add(mLens);
                        }
                        const int seg = 28; var dv = new Vector3[seg + 1]; var dt = new int[seg * 3];
                        for (int i = 0; i < seg; i++) { float a = i * Mathf.PI * 2f / seg; dv[i + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * LensRadius; dt[i * 3] = 0; dt[i * 3 + 1] = i + 1; dt[i * 3 + 2] = (i + 1) % seg + 1; }
                        var disc = new Mesh { name = "E46 Projektorlinse" }; disc.vertices = dv; disc.triangles = dt; disc.RecalculateBounds(); owned.Add(disc);
                        var go = new GameObject("E46 Projektorlinse"); go.transform.SetParent(car.transform, false); go.transform.localPosition = c + Vector3.forward * LensForward; go.transform.SetParent(h, true);
                        go.AddComponent<MeshFilter>().sharedMesh = disc; var dr = go.AddComponent<MeshRenderer>(); dr.sharedMaterial = mLens; dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; dr.enabled = false;
                        lowLenses.Add(dr); owned.Add(go);
                        dazzle.Add(c);
                        var gx = Glow(h, "E46 Xenon Schein", new List<Vector4> { new Vector4(c.x, c.y, c.z, XenonGlare) }, Vector3.forward, mSprXenon ?? (mSprXenon = GlowMat("E46 Xenon Schein", false, new Color(.85f, 1f, 1.35f, 1f))), .06f);
                        if (gx != null) xenonGlare.Add(gx);
                    }
                    if (inner.Count > 0)
                    {
                        Vector3 ci = Vector3.zero; foreach (int i in inner) ci += toCar.MultiplyPoint3x4(v[i]); ci /= inner.Count;
                        var gw = Glow(h, "E46 Standlicht", new List<Vector4> { new Vector4(ci.x, ci.y, ci.z, .05f) }, Vector3.forward, mSprWarm ?? (mSprWarm = GlowMat("E46 Standlicht", false, new Color(1.5f, 1.05f, .5f, 1f))), .05f);
                        if (gw != null) warmGlow.Add(gw);
                        var gh = Glow(h, "E46 Fernlicht Schein", new List<Vector4> { new Vector4(ci.x, ci.y, ci.z, XenonGlare * 1.15f) }, Vector3.forward, mSprHigh ?? (mSprHigh = GlowMat("E46 Fernlicht Schein", false, new Color(1.15f, 1.12f, 1.02f, 1f))), .07f);
                        if (gh != null) highGlare.Add(gh);
                    }
                    Debug.Log("E46 Scheinwerfer " + n.Substring(Mathf.Max(0, n.Length - 40)) + ": innen " + inner.Count / 3 + ", Projektor " + outer.Count / 3 + " Dreiecke");
                }
                else r.sharedMaterial = mHigh;
            }
            else if (n.Contains("_taillight") && m.name == "tail_light_lod0") { bool fresh = mTail == null; r.sharedMaterial = mTail ?? (mTail = Lit(m, "Ruecklicht")); if (fresh && mTail.HasProperty("emissiveTexture")) mTail.SetTexture("emissiveTexture", null); }   // the LED domes themselves: plain red light, their texture is dark
            else if (n.Contains("_glassR_tail_light")) r.sharedMaterial = mStop ?? (mStop = Lit(m, "Bremsleuchte 3"));
            // Reversing light: only the clear field of the inner lamps on the boot lid. The mesh of the same material in
            // the outer lamps is the LED indicator strip (it lit up white with the reversing light before).
            else if (m.name == "reverse_light_lod0" && n.Contains("_trunk_")) r.sharedMaterial = mReverse ?? (mReverse = Lit(m, "Rueckfahrlicht"));
            else if (m.name == "gauge_emissive") r.sharedMaterial = mGauge ?? (mGauge = Lit(m, "Instrumente"));
            else if (m.name == "gauge_needle") r.sharedMaterial = mNeedle ?? (mNeedle = Lit(m, "Zeiger"));
            else if (m.name == "textured_reflector" && n.Contains("_trunk_")) r.sharedMaterial = mInner ?? (mInner = Lit(m, "Ruecklicht innen"));
            if (r.sharedMaterial == mTail || r.sharedMaterial == mStop || (mInner != null && r.sharedMaterial == mInner)) tailParts.Add(r);
            // Indicators: clear strip at the top of each outer rear lamp, outer corner of each headlamp (amber bulbs).
            if (m.name == "textured_reflector" && (n.Contains("_taillightL") || n.Contains("_taillightR") || n.Contains("_headlightL") || n.Contains("_headlightR")))
            {
                bool rear = n.Contains("_taillight");
                var o = Overlay(r, rear, h);
                // Red part of the outer lamp in two overlays: the LED field (tail and brake light) and the rest of the lens.
                if (rear)
                {
                    var w = Overlay(r, true, h, mWide ?? (mWide = Lit(m, "Ruecklicht Streulicht")), 2); if (w != null) tailParts.Add(w);
                    var led = Overlay(r, true, h, mLed ?? (mLed = Lit(m, "Ruecklicht LED")), 1); if (led != null) tailParts.Add(led);
                }
                // Rear indicator of the real LED lamp: single amber LED points in the clear strip (LedSprites), no evenly
                // lit field. Front: amber bulb behind the clear corner lens -> lit field plus a glare.
                if (o != null && rear) o.gameObject.SetActive(false);
                else if (o != null)
                {
                    var list = n.Contains("L_textured") ? blinkL : blinkR; list.Add(o);
                    // Centre of the indicator part itself (the overlay mesh keeps the bounds of the whole reflector: the
                    // glare sat next to the projector in the first photo test).
                    Vector3 c = car.transform.InverseTransformPoint(o.bounds.center);
                    var om = o.GetComponent<MeshFilter>().sharedMesh;
                    if (om != null) { var ov = om.vertices; var ot = om.triangles; Vector3 sum = Vector3.zero; foreach (int i in ot) sum += ov[i]; if (ot.Length > 0) c = car.transform.InverseTransformPoint(o.transform.TransformPoint(sum / ot.Length)); }
                    var g = Glow(h, "E46 Blinker vorn", new List<Vector4> { new Vector4(c.x, c.y, c.z, .055f) }, new Vector3(Mathf.Sign(c.x) * .6f, 0f, .8f), mSprAmberFront ?? (mSprAmberFront = GlowMat("E46 Blinker vorn Schein", false, new Color(2.6f, 1.2f, .03f, 1f))), .012f);
                    if (g != null) list.Add(g);
                }
            }
        }
    }
    readonly List<Renderer> tailParts = new List<Renderer>(), blinkL = new List<Renderer>(), blinkR = new List<Renderer>();
    // Real E46 coupe with LED lamps (owner 26.11.: "da leuchtet alles"): tail light = LED field of the outer lamp plus the
    // bulb of the inner lamp; brake = only the LED field gets bright; the rest of the red lens just scatters a little.
    public static float WideTail = 0f, WideBrake = 0f, InnerTail = 2.4f, LedTail = 1.2f, LedBrake = 1.6f, FieldTail = 0f, FieldBrake = 0f, LowBeam = 7f, InnerStray = .3f; Material mInner;
    static readonly bool testBrake = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-brake") >= 0, testReverse = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-reverse") >= 0, testLights = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-lights") >= 0;
    Material mGauge, mNeedle, mBlink, mWide; static bool testBlink = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-blink") >= 0;
    // Copy of the part of a lamp reflector that is the indicator, drawn 1.5 mm in front of it, amber, only while it blinks.
    // part: 0 = indicator strip, 1 = LED field of the outer rear lamp (where the model's tail_light mesh sits behind
    // the lens), 2 = rest of the red lens.
    Material mLed; Vector3 ledLo, ledHi; bool ledKnown;
    Renderer Overlay(MeshRenderer src, bool rear, Transform h, Material wide = null, int part = 0)
    {
        if (!ledKnown)
        {
            ledKnown = true; ledLo = Vector3.one * 99f; ledHi = -ledLo;
            foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.name.Contains("_taillight") || !r.name.Contains("tail_light_lod0")) continue;
                var f0 = r.GetComponent<MeshFilter>(); if (f0 == null || f0.sharedMesh == null) continue;
                var m0 = car.transform.worldToLocalMatrix * r.transform.localToWorldMatrix; var b0 = f0.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = m0.MultiplyPoint3x4(b0.center + Vector3.Scale(b0.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    c.x = Mathf.Abs(c.x); ledLo = Vector3.Min(ledLo, c); ledHi = Vector3.Max(ledHi, c);
                }
            }
            Debug.Log("E46 LED-Feld " + ledLo.ToString("F3") + " .. " + ledHi.ToString("F3"));
        }
        var mf = src.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null;
        if (mesh == null || !mesh.isReadable) return null;
        var toCar = car.transform.worldToLocalMatrix * src.transform.localToWorldMatrix; var v = mesh.vertices; var t = mesh.triangles;
        Vector3 lo = Vector3.one * 99f, hi = -lo;
        foreach (var q in v) { var c = toCar.MultiplyPoint3x4(q); c.x = Mathf.Abs(c.x); lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c); }
        var keep = new List<int>();
        for (int k = 0; k + 2 < t.Length; k += 3)
        {
            Vector3 c = toCar.MultiplyPoint3x4((v[t[k]] + v[t[k + 1]] + v[t[k + 2]]) / 3f); c.x = Mathf.Abs(c.x);
            bool pick = rear ? c.y > Mathf.Lerp(lo.y, hi.y, .70f) : c.x > Mathf.Lerp(lo.x, hi.x, .88f);
            bool led = !pick && c.x > ledLo.x - .006f && c.x < ledHi.x + .006f && c.y > ledLo.y - .006f && c.y < ledHi.y + .006f;
            bool take = part == 0 ? pick : part == 1 ? led : !pick && !led;
            if (take) { keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]); }
        }
        if (keep.Count == 0) return null;
        var m = Instantiate(mesh); m.name = mesh.name + " Blinker"; m.triangles = keep.ToArray(); owned.Add(m);
        if (mBlink == null)
        {
            mBlink = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "E46 Blinker" };
            mBlink.SetColor("_BaseColor", new Color(.75f, .30f, .01f, 1f));   // lit lens, the bulb itself is the glow sprite if (mBlink.HasProperty("_Cull")) mBlink.SetFloat("_Cull", 0f); owned.Add(mBlink);
        }
        var go = new GameObject(src.name + " Blinker"); go.transform.SetParent(src.transform, false);
        go.transform.position += car.transform.forward * (rear ? -.0015f : .0015f);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = wide != null ? wide : mBlink; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.enabled = wide != null;
        return mr;
    }

    // Leather grain: the cabin atlas (512 px) has no grain. Box-projected real surfaces made the low-poly seats faceted,
    // so the leather keeps its own UVs and colour and only gets a real leather normal map, tiled finely through the
    // texture transform of the glTF shader. Runs once the cabin materials are tuned (NeonCabinNamed).
    // Photo test 25.11.: OFF by default. With recalculated tangents the seats and the wheel rim shaded wrongly (shiny,
    // crumpled look); the model has no usable tangents for a normal map. Only with -neon-e46-grain, for experiments.
    static readonly bool grainWanted = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-grain") >= 0;
    public static float GrainTiles = 40f, GrainStrength = .9f; bool grainDone; float nextGrain;
    void Grain(Transform h)
    {
        if (h.Find(Id + " cabin upgrade") == null || !NeonCabinOverhaul.SurfacesReady) return;
        grainDone = true;
        Texture grain = null; int n = 0; bool transform = false; var seen = new HashSet<Material>();
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            var m = r.sharedMaterial; if (m == null || !(m.name.StartsWith("Tuned leather", StringComparison.Ordinal) || m.name.StartsWith("Tuned bump_leather", StringComparison.Ordinal))) continue;
            if (grain == null)
            {
                var surface = NeonCabinOverhaul.SurfaceMaterial("Nappa", m); grain = surface != null ? surface.GetTexture("normalTexture") : null;
                if (grain == null) { Debug.LogWarning("E46 grain: no leather normal map"); return; }
            }
            var mf = r.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable) mf.sharedMesh.RecalculateTangents();
            if (!seen.Add(m)) continue;
            m.SetTexture("normalTexture", grain); m.SetFloat("normalTexture_scale", GrainStrength);
            if (m.HasProperty("normalTexture_ST")) { m.SetVector("normalTexture_ST", new Vector4(GrainTiles, GrainTiles, 0f, 0f)); transform = true; }
            if (m.HasProperty("baseColorTexture_ST")) m.SetVector("baseColorTexture_ST", new Vector4(1f, 1f, 0f, 0f));
            m.EnableKeyword("_TEXTURE_TRANSFORM"); n++;
        }
        Debug.Log("E46 grain: " + n + " Materialien, eigene Kachelung " + transform);
    }

    // Leather with real grain (third way, 25.11.2026). Found while trying to paint the grain into the cabin atlas: the
    // leather of this model has no texture layout at all - nearly all its triangles point at one colour swatch (only
    // the headrest logos and a few details are really mapped). So those unmapped triangles get new texture coordinates
    // here (box projection in real size, chosen per triangle but with the model's own smooth normals kept, so the
    // shading stays as it is) and a second material: the project's Nappa / smooth leather in colour and roughness,
    // without its normal map (no usable tangents). Mapped triangles (logos) stay on the original material.
    static readonly bool leatherOff = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-noleather") >= 0;
    public static float LeatherTone = 1f, LeatherFine = 1.3f; static Texture2D leatherColour; static bool leatherTried;
    bool leatherDone; float nextLeather; readonly Dictionary<string, Material> leatherMats = new Dictionary<string, Material>();
    void Leather(Transform h)
    {
        if (h.Find(Id + " cabin upgrade") == null || !NeonCabinOverhaul.SurfacesReady) return;
        leatherDone = true; int parts = 0, moved = 0, kept = 0;
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            var m = r.sharedMaterial; if (m == null || r.sharedMaterials.Length != 1 || !r.name.Contains("cockpit")) continue;
            bool wheel = r.name.Contains("steering_wheel");
            bool seat = m.name.StartsWith("Tuned leather", StringComparison.Ordinal), dash = m.name.StartsWith("Tuned bump_leather", StringComparison.Ordinal);
            // Rest of the cabin (26.11.2026): plastics, headliner, seat-back cloth and carpet are unmapped in the same way
            // (all on two near-black swatches: 13 = normal, 6 = deep black at u > .9) and get real surfaces the same way.
            // The large dash / console / door plastic part is not treated as cabin by the material tuning (name stays "plastic").
            bool plastic = m.name.StartsWith("Tuned plastic", StringComparison.Ordinal) || m.name == "plastic" || m.name.StartsWith("plastic ", StringComparison.Ordinal) || m.name.StartsWith("plastic(", StringComparison.Ordinal), roof = m.name.StartsWith("Tuned headliner", StringComparison.Ordinal);
            bool cloth = m.name.StartsWith("Tuned cloth", StringComparison.Ordinal), carpet = m.name.StartsWith("Tuned mottled", StringComparison.Ordinal);
            if (restOff && !seat && !dash) continue;
            if (!seat && !dash && !plastic && !roof && !cloth && !carpet) continue;
            if (wheel && !plastic) continue;
            var mf = r.GetComponent<MeshFilter>(); var src = mf != null ? mf.sharedMesh : null;
            if (src == null || !src.isReadable || src.subMeshCount != 1) continue;
            Material grain = null;
            string kind = seat ? "Nappa" : dash ? "Glattleder" : plastic ? "Kunststoff matt" : roof ? "Alcantara" : cloth ? "Sitzbezug" : "Teppich";
            bool leather = seat || dash; Material deep = null;
            if (!leather)
            {
                float tone = plastic ? PlasticTone : roof ? RoofTone : cloth ? ClothTone : CarpetTone;
                grain = Rest(kind, m, tone, plastic); if (grain == null) continue;
                if (plastic) deep = Rest(kind, m, tone * DeepTone, true, " tief");
            }
            else if (!leatherMats.TryGetValue(kind, out grain) || grain == null)
            {
                var surface = NeonCabinOverhaul.SurfaceMaterial(kind, m); if (surface == null || !surface.HasProperty("baseColorTexture")) continue;
                grain = new Material(surface) { name = "E46 Leder " + kind };
                if (grain.HasProperty("normalTexture")) grain.SetTexture("normalTexture", null);
                // Photo test: at the surface's own tint the black leather read grey and mottled like suede -> darker.
                // Owner (25.11.): grain more visible -> own black leather colour texture with amplified grain
                // (Tools/Fahrzeuginnenraum/e46_leder.py); without the file the surface's own colour, darkened.
                if (leatherColour == null && !leatherTried)
                {
                    leatherTried = true; string f = Path.Combine(Application.streamingAssetsPath, "Fahrzeuge", Id + "-leder.png");
                    if (File.Exists(f))
                    {
                        var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, false) { name = Id + "-leder", anisoLevel = 8, wrapMode = TextureWrapMode.Repeat };
                        if (t.LoadImage(File.ReadAllBytes(f), true)) leatherColour = t; else Destroy(t);
                    }
                }
                if (leatherColour != null) { grain.SetTexture("baseColorTexture", leatherColour); grain.SetColor("baseColorFactor", new Color(LeatherTone, LeatherTone, LeatherTone, 1f)); }
                else if (grain.HasProperty("baseColorFactor")) { var c = grain.GetColor("baseColorFactor"); grain.SetColor("baseColorFactor", new Color(c.r * .74f, c.g * .74f, c.b * .74f, 1f)); }
                leatherMats[kind] = grain; owned.Add(grain);
            }
            float tiles = NeonCabinOverhaul.Tiles(kind) * (leather ? LeatherFine : plastic ? PlasticFine : 1f);
            var v = new List<Vector3>(src.vertices); var nr = new List<Vector3>(src.normals); var uv = new List<Vector2>(src.uv); var col = new List<Color32>(src.colors32);
            if (nr.Count != v.Count || uv.Count != v.Count) continue;
            bool hasCol = col.Count == v.Count; var tris = src.triangles; var toH = h.worldToLocalMatrix * r.transform.localToWorldMatrix;
            var keep = new List<int>(); var fresh = new List<int>(); var dark = new List<int>(); var map = new Dictionary<int, int>();
            for (int k = 0; k + 2 < tris.Length; k += 3)
            {
                int a = tris[k], b = tris[k + 1], c = tris[k + 2];
                float area = Mathf.Abs((uv[b].x - uv[a].x) * (uv[c].y - uv[a].y) - (uv[c].x - uv[a].x) * (uv[b].y - uv[a].y));
                if (area > 2e-6f) { keep.Add(a); keep.Add(b); keep.Add(c); kept++; continue; }
                Vector3 d = toH.MultiplyVector(nr[a] + nr[b] + nr[c]);
                int axis = Mathf.Abs(d.x) >= Mathf.Abs(d.y) && Mathf.Abs(d.x) >= Mathf.Abs(d.z) ? 0 : Mathf.Abs(d.y) >= Mathf.Abs(d.z) ? 1 : 2;
                for (int q = 0; q < 3; q++)
                {
                    int i = tris[k + q], key = i * 3 + axis;
                    if (!map.TryGetValue(key, out int at))
                    {
                        at = v.Count; map[key] = at; v.Add(v[i]); nr.Add(nr[i]); if (hasCol) col.Add(col[i]);
                        uv.Add(NeonCabinOverhaul.BoxProject(toH.MultiplyPoint3x4(v[i]), d, tiles));
                    }
                    (deep != null && uv[a].x > .9f ? dark : fresh).Add(at);
                }
                moved++;
            }
            if (fresh.Count + dark.Count == 0) continue;
            var mesh = new Mesh { name = src.name + " Leder", indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(nr); mesh.SetUVs(0, uv); if (hasCol) mesh.SetColors(col);
            mesh.subMeshCount = dark.Count > 0 ? 3 : 2; mesh.SetTriangles(keep, 0, false); mesh.SetTriangles(fresh, 1, false);
            if (dark.Count > 0) mesh.SetTriangles(dark, 2, false);
            mesh.RecalculateBounds();
            owned.Add(mesh); mf.sharedMesh = mesh; r.sharedMaterials = dark.Count > 0 ? new[] { m, grain, deep } : new[] { m, grain }; parts++;
        }
        Debug.Log("E46 leather: " + parts + " Teile, " + moved + " Dreiecke neu belegt, " + kept + " mit eigener Textur");
    }

    // Surfaces of the rest of the cabin: the project's own surface in colour and roughness, darkened to the black E46 cabin,
    // no normal map (no usable tangents). -neon-e46-norest keeps the plain swatch colours.
    static readonly bool restOff = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-norest") >= 0;
    public static float PlasticTone = .9f, PlasticFine = 1f, DeepTone = .55f, RoofTone = 1.5f, ClothTone = 1f, CarpetTone = .8f;
    Material Rest(string kind, Material source, float tone, bool plastic, string tag = "")
    {
        string key = kind + tag;
        if (leatherMats.TryGetValue(key, out var have) && have != null) return have;
        var surface = NeonCabinOverhaul.SurfaceMaterial(kind, source); if (surface == null || !surface.HasProperty("baseColorTexture")) return null;
        var mat = new Material(surface) { name = "E46 " + kind + tag };
        if (mat.HasProperty("normalTexture")) mat.SetTexture("normalTexture", null);
        if (mat.HasProperty("baseColorFactor")) { var c = mat.GetColor("baseColorFactor"); mat.SetColor("baseColorFactor", new Color(c.r * tone, c.g * tone, c.b * tone, 1f)); }
        leatherMats[key] = mat; owned.Add(mat); return mat;
    }

    // Tyres: new 1024 px texture with tread and sidewall lettering (Tools/Fahrzeuginnenraum/e46_reifen.py); the
    // original is 256 px without a visible tread.
    static Texture2D tyreColour, tyreNormal; static bool tyreTried;
    void Tyres(Transform h)
    {
        if (!tyreTried)
        {
            tyreTried = true;
            Texture2D Load(string file, bool linear)
            {
                string f = Path.Combine(Application.streamingAssetsPath, "Fahrzeuge", file); if (!File.Exists(f)) return null;
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = file, anisoLevel = 8, wrapMode = TextureWrapMode.Repeat };
                if (!t.LoadImage(File.ReadAllBytes(f), true)) { Destroy(t); return null; }
                return t;
            }
            tyreColour = Load(Id + "-reifen.png", false); tyreNormal = Load(Id + "-reifen-normal.png", true);
        }
        if (tyreColour == null) return;
        Material tyre = null;
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            var m = r.sharedMaterial; if (m == null || m.name != "tire") continue;
            if (tyre == null)
            {
                tyre = new Material(m) { name = "tire E46 Profil" }; owned.Add(tyre);
                tyre.SetTexture("baseColorTexture", tyreColour); tyre.SetFloat("roughnessFactor", .86f); tyre.SetFloat("metallicFactor", 0f);
                if (tyreNormal != null && tyre.HasProperty("normalTexture")) { tyre.SetTexture("normalTexture", tyreNormal); tyre.SetFloat("normalTexture_scale", 1.4f); tyre.EnableKeyword("_NORMALMAP"); }
            }
            r.sharedMaterial = tyre;
            var mf = r.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable) mf.sharedMesh.RecalculateTangents();
        }
    }

    // Exhaust: the game only knows two default outlets for an unknown car; its flame and nitro rigs are moved to the
    // middle of each of the two real pipe pairs of the M3.
    Vector3[] outlets; float nextExhaust;
    void Outlets(Transform h)
    {
        var found = new List<Vector3>();
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
            if (r.name.Contains("_exhaustLa_chrome") || r.name.Contains("_exhaustRa_chrome"))
            {
                var toCar = car.transform.worldToLocalMatrix; Vector3 c = toCar.MultiplyPoint3x4(r.bounds.center), e = toCar.MultiplyVector(r.bounds.extents);
                found.Add(new Vector3(c.x, c.y, c.z - Mathf.Abs(e.z) - .01f));
            }
        if (found.Count == 2) { found.Sort((a, b) => a.x.CompareTo(b.x)); outlets = found.ToArray(); }
    }
    void MoveExhaust()
    {
        if (outlets == null || Time.unscaledTime < nextExhaust) return;
        nextExhaust = Time.unscaledTime + .5f;
        foreach (Transform c in car.transform)
        {
            string n = c.name; int k = n.EndsWith(" 1", StringComparison.Ordinal) ? 0 : n.EndsWith(" 2", StringComparison.Ordinal) ? 1 : -1;
            if (k >= 0 && (n.StartsWith("Pop exhaust flame", StringComparison.Ordinal) || n.StartsWith("Nitro exhaust sparks", StringComparison.Ordinal))) { if (c.localPosition != outlets[k]) c.localPosition = outlets[k]; }
            else if (n == "Exhaust flame glow" || n == "Nitro exhaust glow") { var g = (outlets[0] + outlets[1]) * .5f + Vector3.back * .28f; if (c.localPosition != g) c.localPosition = g; }
        }
    }

    // Owner 26.11.: xenon too dark -> lens brighter and larger, and the road beams of the game stronger than the
    // standard halogen-like level of the other cars (xenon: about 1.5 times the light).
    public static float XenonBeam = 1.5f; readonly List<Light> beams = new List<Light>(); readonly List<float> beamSet = new List<float>(); bool beamsFound;
    void Beams()
    {
        if (!beamsFound)
        {
            beamsFound = true; beams.Clear(); beamSet.Clear();
            var rig = car.transform.Find("Vehicle lights");
            if (rig != null) foreach (var l in rig.GetComponentsInChildren<Light>(true)) if (l.type == LightType.Spot) { beams.Add(l); beamSet.Add(-1f); }
        }
        for (int i = 0; i < beams.Count; i++)
        {
            var l = beams[i]; if (l == null || !l.enabled) continue;
            if (!Mathf.Approximately(l.intensity, beamSet[i])) { beamSet[i] = l.intensity * XenonBeam; l.intensity = beamSet[i]; }
        }
    }
    static readonly bool testHigh = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-e46-high") >= 0;
    bool HighOn => testHigh || (lights != null && lights.HighBeamOn);

    // ---- Light points like on the real car (owner 26.11.: "genau so wie in Real Life"; reference photos of original
    // E46 coupe LED lamps and of an M3 with xenon at night): every LED of the model gets a small glow sprite with a hot
    // core and a soft halo (a lit LED is a bright point with a glow, not an evenly coloured disc), the xenon projector
    // and the high beam get a wide glare, the indicators amber points.
    static Texture2D glowHot, glowWhite;
    internal static Texture2D GlowTex(bool hot)
    {
        if (hot ? glowHot != null : glowWhite != null) return hot ? glowHot : glowWhite;
        const int N = 64; var t = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = hot ? "E46 Leuchtpunkt rot" : "E46 Leuchtpunkt", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float r = new Vector2((x + .5f) / N * 2f - 1f, (y + .5f) / N * 2f - 1f).magnitude;
                float edge = Mathf.Clamp01((1f - r) / .25f), core = Mathf.Exp(-r * r / .035f), halo = .22f * Mathf.Exp(-r * r / .30f);
                float all = (core + halo) * edge;
                // hot: red channel carries core and halo, green/blue only the core -> red halo, orange-white core
                px[y * N + x] = hot ? new Color(all, core * edge, core * edge, 1f) : new Color(all, all, all, 1f);
            }
        t.SetPixels(px); t.Apply(true, true);
        if (hot) glowHot = t; else glowWhite = t;
        return t;
    }
    Material GlowMat(string name, bool hot, Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2); m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 1); m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0);
        if (m.HasProperty("_SrcBlendAlpha")) { m.SetFloat("_SrcBlendAlpha", 1); m.SetFloat("_DstBlendAlpha", 1); }
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3100;
        var tex = GlowTex(hot); m.SetTexture("_BaseMap", tex); m.mainTexture = tex; m.SetColor("_BaseColor", c);
        owned.Add(m); return m;
    }
    // pts: car space, w = sprite radius. One mesh of quads facing along normal, moved "push" along it.
    Renderer Glow(Transform h, string name, List<Vector4> pts, Vector3 normal, Material mat, float push)
    {
        if (pts.Count == 0) return null;
        Vector3 right = Vector3.Cross(Vector3.up, normal).normalized, up = Vector3.Cross(normal, right);
        var v = new Vector3[pts.Count * 4]; var uv = new Vector2[pts.Count * 4]; var t = new int[pts.Count * 6];
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 c = (Vector3)pts[i] + normal * push; float r = pts[i].w;
            v[i * 4] = c - right * r - up * r; v[i * 4 + 1] = c + right * r - up * r; v[i * 4 + 2] = c + right * r + up * r; v[i * 4 + 3] = c - right * r + up * r;
            uv[i * 4] = new Vector2(0, 0); uv[i * 4 + 1] = new Vector2(1, 0); uv[i * 4 + 2] = new Vector2(1, 1); uv[i * 4 + 3] = new Vector2(0, 1);
            t[i * 6] = i * 4; t[i * 6 + 1] = i * 4 + 1; t[i * 6 + 2] = i * 4 + 2; t[i * 6 + 3] = i * 4; t[i * 6 + 4] = i * 4 + 2; t[i * 6 + 5] = i * 4 + 3;
        }
        var mesh = new Mesh { name = name }; mesh.vertices = v; mesh.uv = uv; mesh.triangles = t; mesh.RecalculateBounds(); owned.Add(mesh);
        var go = new GameObject(name); go.transform.SetParent(car.transform, false); go.transform.SetParent(h, true);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false; owned.Add(go);
        return mr;
    }
    // The single LEDs of a lamp mesh: connected pieces of the mesh (car space centre, w = piece radius).
    List<Vector4> Domes(MeshRenderer r)
    {
        var res = new List<Vector4>(); var mf = r.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null;
        if (mesh == null || !mesh.isReadable) return res;
        var toCar = car.transform.worldToLocalMatrix * r.transform.localToWorldMatrix; var v = mesh.vertices; var t = mesh.triangles;
        var p = new Vector3[v.Length]; var id = new int[v.Length]; var weld = new Dictionary<Vector3Int, int>(); var parent = new List<int>();
        for (int i = 0; i < v.Length; i++)
        {
            p[i] = toCar.MultiplyPoint3x4(v[i]); var key = new Vector3Int(Mathf.RoundToInt(p[i].x * 4000f), Mathf.RoundToInt(p[i].y * 4000f), Mathf.RoundToInt(p[i].z * 4000f));
            if (!weld.TryGetValue(key, out id[i])) { id[i] = parent.Count; weld[key] = id[i]; parent.Add(id[i]); }
        }
        int Root(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
        for (int k = 0; k + 2 < t.Length; k += 3) { int a = Root(id[t[k]]), b = Root(id[t[k + 1]]), c = Root(id[t[k + 2]]); parent[b] = a; parent[Root(c)] = a; }
        var sum = new Dictionary<int, Vector4>();
        for (int i = 0; i < v.Length; i++) { int a = Root(id[i]); sum.TryGetValue(a, out var q); sum[a] = q + new Vector4(p[i].x, p[i].y, p[i].z, 1f); }
        var rad = new Dictionary<int, float>();
        for (int i = 0; i < v.Length; i++) { int a = Root(id[i]); var q = sum[a]; float d = ((Vector3)q / q.w - p[i]).magnitude; rad.TryGetValue(a, out float m); if (d > m) rad[a] = d; }
        foreach (var kv in sum) { float m = rad[kv.Key]; if (m < .0015f || m > .03f) continue; Vector3 c = (Vector3)kv.Value / kv.Value.w; res.Add(new Vector4(c.x, c.y, c.z, m)); }
        return res;
    }
    Material mSprAmberFront;
    Material mSprAmberHalo;
    Material mSprHalo, mSprWarm; public static float HaloSize = 1.9f;
    Material mSprTail, mSprAmber, mSprXenon, mSprHigh;
    readonly List<Renderer> tailSprites = new List<Renderer>(), xenonGlare = new List<Renderer>(), highGlare = new List<Renderer>();
    public static float SprTail = 1.5f, SprBrake = 5f, SprSize = 2.4f;
    void LedSprites(MeshRenderer r, Transform h, bool red, bool left)
    {
        var pts = Domes(r); if (pts.Count == 0) return;
        for (int i = 0; i < pts.Count; i++) { var q = pts[i]; q.w = Mathf.Clamp(q.w * SprSize, .008f, .03f); pts[i] = q; }
        if (red)
        {
            var g = Glow(h, "E46 LED Rueck", pts, Vector3.back, mSprTail ?? (mSprTail = GlowMat("E46 LED rot", true, Color.black)), .012f);
            if (g != null) tailSprites.Add(g);
            // Second, wide and weak layer: the points melt into one glowing red field, as the real lamp reads from a few
            // metres (night photo of an M3 from behind: red glowing lamps, no single orange dots).
            var wide = new List<Vector4>(pts); for (int i = 0; i < wide.Count; i++) { var q = wide[i]; q.w = Mathf.Min(q.w * HaloSize, .045f); wide[i] = q; }
            var g2 = Glow(h, "E46 LED Rueck Schein", wide, Vector3.back, mSprHalo ?? (mSprHalo = GlowMat("E46 LED rot Schein", false, Color.black)), .014f);
            if (g2 != null) tailSprites.Add(g2);
        }
        else
        {
            var g = Glow(h, "E46 LED Blinker", pts, Vector3.back, mSprAmber ?? (mSprAmber = GlowMat("E46 LED gelb", false, new Color(2.6f, 1.25f, .03f, 1f))), .012f);
            if (g != null) (left ? blinkL : blinkR).Add(g);
            var wide = new List<Vector4>(pts); for (int i = 0; i < wide.Count; i++) { var q = wide[i]; q.w = Mathf.Min(q.w * 2.2f, .045f); wide[i] = q; }
            var g2 = Glow(h, "E46 LED Blinker Schein", wide, Vector3.back, mSprAmberHalo ?? (mSprAmberHalo = GlowMat("E46 LED gelb Schein", false, new Color(.55f, .24f, .0f, 1f))), .014f);
            if (g2 != null) (left ? blinkL : blinkR).Add(g2);
        }
        Debug.Log("E46 LED " + (red ? "rot " : "Blinker ") + (left ? "links" : "rechts") + ": " + pts.Count + " Punkte");
    }

    void LightLamps()
    {
        if (lights == null) lights = car.GetComponent<NeonVehicleLightingSystem>();
        if (lights == null || mTail == null) return;
        bool tail = lights.PositionLightsOn || testLights, brake = lights.BrakeLightsOn || testBrake, head = lights.FrontLightsOn || testLights, rev = lights.ReverseLightsOn || testReverse;
        int state = (tail ? 1 : 0) | (brake ? 2 : 0) | (head ? 4 : 0) | (rev ? 8 : 0) | (HighOn ? 16 : 0);
        // NeonLampLensDetail (order 31500) gives every lit red lamp material one common tail or brake level through a
        // property block PER MATERIAL INDEX; clearing only the renderer block left it in place: every red part glowed
        // alike and the brake light did not stand out (owner 26.11.: "da leuchtet alles").
        foreach (var q in tailParts) if (q != null && q.HasPropertyBlock()) { q.SetPropertyBlock(null); q.SetPropertyBlock(null, 0); }
        bool blink = NeonVehicleLightProfile.BlinkOn;
        foreach (var q in blinkL) if (q != null) q.enabled = testBlink || (lights.LeftIndicatorOn && blink);
        foreach (var q in blinkR) if (q != null) q.enabled = testBlink || (lights.RightIndicatorOn && blink);
        if (state == lampState) return;
        lampState = state;
        if (mGauge != null) mGauge.SetColor("emissiveFactor", tail ? new Color(1.5f, .62f, .30f, 1f) : Color.black);   // E46: orange-red instrument light
        if (mNeedle != null) mNeedle.SetColor("emissiveFactor", tail ? new Color(1.6f, .35f, .12f, 1f) : Color.black);
        float t = brake ? LedBrake : tail ? LedTail : 0f, f = head ? (HighOn ? 4.5f : 3.2f) : 0f;
        mTail.SetColor("emissiveFactor", new Color(t, .02f * t, .01f * t, 1f));   // pure red: at 12 with a little green the points turned salmon
        float w = brake ? WideBrake : tail ? WideTail : 0f;
        if (mWide != null) mWide.SetColor("emissiveFactor", new Color(w, .03f * w, .015f * w, 1f));
        // Real lamp (photo of an original LED lamp, 26.11.): single LED points shine, the field between them only glows.
        float fd = brake ? FieldBrake : tail ? FieldTail : 0f;
        if (mLed != null) mLed.SetColor("emissiveFactor", new Color(fd, .03f * fd, .015f * fd, 1f));
        float inner = tail ? InnerTail : 0f;
        if (mInner != null) mInner.SetColor("emissiveFactor", new Color(inner, .03f * inner, .015f * inner, 1f));
        if (mStop != null) mStop.SetColor("emissiveFactor", brake ? new Color(2.6f, .04f, .02f, 1f) : Color.black);
        // Low beam: projector bright (xenon, slightly blue), inner reflector only catches a little stray light;
        // high beam: the inner lamp shines as well.
        foreach (var q in lowLenses) if (q != null) q.enabled = head;
        foreach (var q in xenonGlare) if (q != null) q.enabled = head;
        foreach (var q in highGlare) if (q != null) q.enabled = head && HighOn;
        foreach (var q in warmGlow) if (q != null) q.enabled = tail && !HighOn;
        foreach (var q in tailSprites) if (q != null) q.enabled = tail || brake;
        // Red, not orange (first version .5 green: orange dots). Red above about 1.6 turns orange in the tone mapping,
        // so the brake light gets brighter through a lighter core and a much stronger field glow instead.
        if (mSprTail != null) mSprTail.SetColor("_BaseColor", brake ? new Color(1.6f, .50f, .36f, 1f) : new Color(1.15f, .13f, .08f, 1f));
        if (mSprHalo != null) mSprHalo.SetColor("_BaseColor", brake ? new Color(.95f, .035f, .02f, 1f) : new Color(.30f, .010f, .006f, 1f));
        beamsFound = false;
        float low = head ? LowBeam : 0f, high = !head ? 0f : HighOn ? f : InnerStray;
        if (mHead != null) mHead.SetColor("emissiveFactor", new Color(low * .92f, low * .97f, low * 1.08f, 1f));
        if (mHigh != null) mHigh.SetColor("emissiveFactor", HighOn && head ? new Color(high, high, high * 1.04f, 1f) : tail ? new Color(.34f, .25f, .12f, 1f) : Color.black);
        if (mReverse != null) mReverse.SetColor("emissiveFactor", rev ? new Color(1.8f, 1.8f, 1.7f, 1f) : Color.black);
    }

    static Bounds BoundsOf(Transform t)
    {
        Bounds b = default; bool first = true;
        foreach (var r in t.GetComponentsInChildren<Renderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
        return b;
    }

    // glTFast gives the transmission glass of this file as opaque black: real transparent glass instead.
    void Glass(Transform h)
    {
        var template = Resources.Load<Material>("NeonVillaOutlookGlass");
        if (template == null) { Debug.LogWarning("E46 glass template missing"); return; }
        Material Make(string name, Color c)
        {
            var m = new Material(template) { name = name, renderQueue = 3000 };
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_SrcBlend", 5); m.SetFloat("_DstBlend", 10); m.SetFloat("_ZWrite", 0);
            m.SetFloat("_Cull", 0); m.SetFloat("_Metallic", 0); m.SetFloat("_Smoothness", .9f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.SetColor("_BaseColor", c);
            owned.Add(m); return m;
        }
        var lenses = new Dictionary<Material, Material>();
        Material windows = Make("E46 window glass", new Color(.22f, .30f, .30f, .14f)), lens = Make("E46 lamp glass", new Color(.85f, .9f, .95f, .08f));
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            var m = r.sharedMaterial; if (m == null) continue;
            if (m.name == "window") r.sharedMaterial = windows; else if (m.name == "glass") r.sharedMaterial = lens;
            else if (m.name == "detail_glass_red" || m.name == "detail_glass_clear")
            {
                // Patterned lamp lenses: transparent with their own texture (red ones denser).
                bool red = m.name.EndsWith("red", StringComparison.Ordinal);
                if (!lenses.TryGetValue(m, out var lm))
                {
                    lm = Make("E46 " + m.name, red ? new Color(1f, .16f, .14f, .50f) : new Color(1f, 1f, 1f, .22f));
                    var tex = m.HasProperty("baseColorTexture") ? m.GetTexture("baseColorTexture") : null;
                    if (tex != null) { lm.SetTexture("_BaseMap", tex); lm.mainTexture = tex; }
                    lenses[m] = lm;
                }
                r.sharedMaterial = lm;
            }
            else continue;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}

// Lamp corrections for the other cars of the fleet (26.11.2026, fleet photo run with the real light states):
//  - indicators: on many cars the lit indicator was not or hardly visible at night (R8, GT-R, Supra, M5, C63, GT 63,
//    Turbo S ...). Every indicator lens of the lighting rig gets an amber glow point (bulb / LED behind the lens) that
//    is lit exactly while the game lights that lens, sequential segments included;
//  - Nissan GT-R: with the tail light on only arcs of the four rings were lit; the full rings were drawn for the brake
//    light only. The real car shows four full rings as tail light -> the ring lens is also lit (dimmer) as tail light;
//  - Toyota Supra: the round lamps were only small red dots -> soft red glow over each lit lamp.
[DefaultExecutionOrder(32050)]
public sealed class NeonFleetLamps : MonoBehaviour
{
    public static bool Off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-fleetlamps-off") >= 0;
    PrototypeCarController car; VillaVehicleSelection selection; NeonVehicleLightingSystem lights; Transform rig;
    sealed class Spot { public Renderer source, glow; public Mesh mesh; public bool custom, left; }
    // Cars whose indicators are parts of the model itself (the rig has no indicator lens there): glow points at the
    // real indicator of the lamp, car space of the left side (x mirrored for the right), radius, front.
    // Positions from the lamp parts of the models (material dumps), to be checked by photo.
    static readonly Dictionary<string, Vector4[]> Extra = new Dictionary<string, Vector4[]>
    {
        { "bmw_m5_f90", new[] { new Vector4(-.70f, .155f, -2.24f, .05f), new Vector4(-.77f, .15f, -2.14f, .04f), new Vector4(-.60f, -.115f, 2.31f, .04f), new Vector4(-.70f, -.11f, 2.25f, .04f) } },   // front: first photo had them 7 cm too low, on the bumper
        // Bugatti Chiron: OPEN. Two tries (rear z -2.20..-2.25 and -2.29..-2.33, front z 1.94 and 2.02) showed no glow
        // in the photos; the positions have to be measured on the lamp meshes ("taillights", "headlights") first.
    };
    readonly List<Spot> spots = new List<Spot>(); float nextScan; string scanned;
    Material white; readonly List<Renderer> f82Paint = new List<Renderer>(), f82Rims = new List<Renderer>(); Renderer f82Body, f82Rim; float nextF82;
    Material amber, red; MeshRenderer ringCopy; Material ringMat; float nextRing; public static float RingTail = .8f, RingLift = .012f;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor");

    Material Mat(string name, Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2); m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 1); m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0);
        if (m.HasProperty("_SrcBlendAlpha")) { m.SetFloat("_SrcBlendAlpha", 1); m.SetFloat("_DstBlendAlpha", 1); }
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3100;
        var tex = NeonE46.GlowTex(false); m.SetTexture("_BaseMap", tex); m.mainTexture = tex; m.SetColor("_BaseColor", c);
        return m;
    }
    void Clear()
    {
        foreach (var s in spots) { if (s.glow != null) Destroy(s.glow.gameObject); if (s.mesh != null) Destroy(s.mesh); }
        spots.Clear();
    }
    void OnDisable() { Clear(); foreach (var e in eyes) { if (e.r != null) Destroy(e.r.gameObject); if (e.r2 != null) Destroy(e.r2.gameObject); } eyes.Clear(); ClearWash(); ClearF82Signals(); if (ringGlow != null) Destroy(ringGlow.gameObject); if (ringGlowR != null) Destroy(ringGlowR.gameObject); if (lampInnerGlow != null) Destroy(lampInnerGlow.gameObject); for (int k = 0; k < 2; k++) { NeonLampGlare.Unregister(myDz[k]); myDz[k] = null; } }
    void ClearWash()
    {
        foreach (var w in washes) if (w != null) Destroy(w.gameObject);
        foreach (var l in housing) if (l != null) Destroy(l.gameObject);
        washes.Clear(); housing.Clear(); housingOuter.Clear();
    }

    // BMW M4 F82 headlamps, low and high beam.
    // Round 1 (glow at the rig's projector lenses): those are empty for this car, nothing was drawn.
    // Round 2 (soft discs over the ring area): owner 26.11.: "sieht scheisse aus, als haette er 2 Punkte im Scheinwerfer".
    // Reference: close-up of a real F82 headlamp (M4 GTS): inside each ring sits a round projector LENS in a silver bezel;
    // when lit, the lens itself is the light - a crisp, evenly bright glass disc with a bright edge, nothing outside it.
    // The model has the projector optics (ND_P2_OpticBezel/Reflector/Baffle, 9 cm outer, 7 cm inner) but no lens.
    // So each bezel gets a lit lens: a flat disc exactly in the bezel opening, with its own lens texture.
    sealed class Eye { public MeshRenderer r, r2; public bool outer; public float rad, R; public Vector3 c; }
    readonly List<Eye> eyes = new List<Eye>(); Material eyeOuter, eyeInner; bool eyesTried, lensLogged; float nextEyes, nextDazzleF82; static Texture2D lensTex, lensTexLow, washTex;
    readonly List<MeshRenderer> washes = new List<MeshRenderer>(); readonly List<Light> housing = new List<Light>(); readonly NeonLampGlare.Source[] gameDz = new NeonLampGlare.Source[2], myDz = new NeonLampGlare.Source[2];
    readonly HashSet<NeonLampGlare.Source> shrunk = new HashSet<NeonLampGlare.Source>(); public static float DazzleScale = .45f; readonly List<bool> housingOuter = new List<bool>(); Material washMat, eyeRingMat, lampInnerMat; MeshRenderer ringGlow, ringGlowR, lampInnerGlow; static Texture2D lampInnerTex;
    public static float InnerLow = 1.7f, InnerHigh = 2.2f, InnerReach = 1.0f, InnerDepth = .12f; public static float FillInset = .97f, FillWide = 1.30f, FillTop = .80f, FillBottom = .78f, FillNTop = 4f, FillNBottom = 2.2f, RingLow = 2.0f, RingHigh = 2.4f, RingDrl = 1.1f;
    public static float LensLow = 0f, LensInnerLow = 0f, LensHigh = 0f, LensHighExtra = 0f, WashLow = .14f, WashHigh = .20f, HousingLight = 5f, HousingInner = 5f, HousingHigh = 7f, HousingRange = .26f, LensOpen = 1.10f, LensLift = .004f;
    // Round 6, owner again: "die Position vom Licht passt nicht ... genauso wie beim echten". Reference enlarged 2.5x:
    // each module is a reflector box behind the glass ring with a cross shelf in the middle. The LEDs sit at the very
    // top (12 o'clock, right under the ring) and light the reflector ABOVE the shelf - in both modules alike. No
    // ball in the middle. So: low beam = upper half of both modules with the emitter on top; the lower half (below
    // the shelf) only comes on with the high beam.
    static Texture2D LensTex(bool lower)
    {
        if (lower ? lensTexLow != null : lensTex != null) return lower ? lensTexLow : lensTex;
        const int N = 128; var tex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = lower ? "F82 Reflektor unten" : "F82 Reflektor oben", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float u = (x + .5f) / N * 2f - 1f, w = (y + .5f) / N * 2f - 1f, r = new Vector2(u, w).magnitude;
            // Round 7, owner's own photo of a real lit F8x lamp: each module is lit over its WHOLE ring opening -
            // a bright, nearly even white field, hottest in the middle, both modules alike, blooming over the cover.
            // (lower = the extra layer for the high beam, same shape.)
            // photo 9: an even field read as two flat white coins - the owner's photo has a gradient (hot middle,
            // softer toward the ring) and the ring itself stays visible around the field
            float body = .60f + .40f * Mathf.Exp(-r * r / .30f);
            body *= 1f + .04f * Mathf.Cos(u * 26f);                                                    // reflector flutes
            // (Mathf.SmoothStep is an interpolation, not GLSL smoothstep - own one.)
            float e = Mathf.Clamp01((r - .80f) / .20f); e = e * e * (3f - 2f * e);
            float a = Mathf.Clamp01(body * (1f - e));
            px[y * N + x] = new Color(a, a, a, 1f);
        }
        tex.SetPixels(px); tex.Apply(true, true);
        if (lower) lensTexLow = tex; else lensTex = tex;
        return tex;
    }
    // The milky light that fills the whole lamp behind the cover glass (reference photo): soft field over the lamp.
    static Texture2D WashTex()
    {
        if (washTex != null) return washTex;
        const int N = 64; washTex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "F82 Lampeninneres", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float u = Mathf.Abs((x + .5f) / N * 2f - 1f), w = Mathf.Abs((y + .5f) / N * 2f - 1f);
            float d = Mathf.Pow(u * u * u + w * w * w, 1f / 3f), e = Mathf.Clamp01((d - .45f) / .55f); e = e * e * (3f - 2f * e);
            float a = 1f - e; px[y * N + x] = new Color(a, a, a, 1f);
        }
        washTex.SetPixels(px); washTex.Apply(true, true); return washTex;
    }
    void BuildWash(List<Vector3> guideV)
    {
        ClearWash();
        if (washMat == null) { washMat = Mat("F82 Lampeninneres", Color.black); var t = WashTex(); washMat.SetTexture("_BaseMap", t); washMat.mainTexture = t; washMat.renderQueue = 2989; }
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 lo = Vector3.one * 99f, hi = -lo; int n = 0;
            foreach (var q in guideV) if (q.x * side > 0f) { lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); n++; }
            foreach (var e in eyes) if (e.r != null) { var c = car.transform.InverseTransformPoint(e.r.bounds.center); if (c.x * side > 0f) { lo = Vector3.Min(lo, c - Vector3.one * .05f); hi = Vector3.Max(hi, c + Vector3.one * .05f); } }
            if (n < 8) continue;
            float padX = (hi.x - lo.x) * .04f, padY = (hi.y - lo.y) * .12f; lo.x -= padX; hi.x += padX; lo.y -= padY; hi.y += padY;
            const int cols = 12; var v = new Vector3[(cols + 1) * 2]; var uv = new Vector2[v.Length]; var tr = new int[cols * 6];
            float step = (hi.x - lo.x) / cols;
            for (int i = 0; i <= cols; i++)
            {
                float x = lo.x + step * i, z = float.MinValue;
                foreach (var q in guideV) if (q.x * side > 0f && Mathf.Abs(q.x - x) < step * 1.5f) z = Mathf.Max(z, q.z);
                if (z == float.MinValue) z = hi.z;
                z += .002f;
                v[i * 2] = new Vector3(x, lo.y, z); v[i * 2 + 1] = new Vector3(x, hi.y, z);
                uv[i * 2] = new Vector2((float)i / cols, 0f); uv[i * 2 + 1] = new Vector2((float)i / cols, 1f);
            }
            for (int i = 0; i < cols; i++)
            {
                int k = i * 6, p = i * 2;
                tr[k] = p; tr[k + 1] = p + 1; tr[k + 2] = p + 2; tr[k + 3] = p + 1; tr[k + 4] = p + 3; tr[k + 5] = p + 2;
            }
            var mesh = new Mesh { name = "F82 Lampeninneres" }; mesh.vertices = v; mesh.uv = uv; mesh.triangles = tr; mesh.RecalculateBounds();
            var go = new GameObject("F82 Lampeninneres"); go.transform.SetParent(car.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = washMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false; washes.Add(mr);
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "F82 Lampeninneres Seite {0}: x {1:F3}..{2:F3} y {3:F3}..{4:F3} z {5:F3}", side, lo.x, hi.x, lo.y, hi.y, hi.z));
        }
    }
    // Round 10, owner: "dieser Kreis passt null dazu ... mach das schoener". Every painted field (disc, oval) sits ON the
    // lamp and never fits it. So now the lamp's own parts inside each ring light up: an additive copy of every
    // triangle of the model's reflectors, optics and housing that lies inside a ring (1.5 mm in front of it). The light
    // then has exactly the shape and structure of our headlamp; brightness falls off from the module centre and with
    // the surface turning away from the front (u = distance / ring radius, v = facing).
    static Texture2D LampInnerTex()
    {
        if (lampInnerTex != null) return lampInnerTex;
        const int N = 64; lampInnerTex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "F82 Lampeninneres leuchtend", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float u = (x + .5f) / N, v = (y + .5f) / N;
            float a = (.35f + .65f * Mathf.Exp(-u * u / .30f)) * (.30f + .70f * v);
            float e = Mathf.Clamp01((u - .90f) / .10f); a *= 1f - e * e * (3f - 2f * e);
            px[y * N + x] = new Color(a, a, a, 1f);
        }
        lampInnerTex.SetPixels(px); lampInnerTex.Apply(true, true); return lampInnerTex;
    }
    void BuildLampInner()
    {
        if (lampInnerGlow != null) Destroy(lampInnerGlow.gameObject);
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        var sb = new System.Text.StringBuilder("F82 Lampeninneres leuchtend:"); var w2c = car.transform.worldToLocalMatrix;
        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.name.StartsWith("F82 ", StringComparison.Ordinal) || r.name.IndexOf("light guide", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (rig != null && r.transform.IsChildOf(rig)) continue;
            // photo 14: hidden parts were lit too - the E92 cabin donor keeps its own (hidden) headlamps at the same spot
            if (!r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff) continue;
            var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
            Vector3 bc = w2c.MultiplyPoint3x4(r.bounds.center), be = r.bounds.extents; bool near = false;
            foreach (var e in eyes)
                if (e.r != null && Mathf.Abs(bc.z - e.c.z) < InnerDepth + be.z + .02f && Mathf.Abs(bc.x - e.c.x) < e.R + be.x + .02f && Mathf.Abs(bc.y - e.c.y) < e.R + be.y + .02f) near = true;
            if (!near) continue;
            string mats = ""; foreach (var m in r.sharedMaterials) if (m != null) mats += m.name + ";";
            if (mats.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0 || mats.IndexOf("DRL", StringComparison.OrdinalIgnoreCase) >= 0 || mats.IndexOf("Carpaint", StringComparison.OrdinalIgnoreCase) >= 0 || mats.IndexOf("paint", StringComparison.OrdinalIgnoreCase) >= 0)
            { sb.Append(" [ohne " + r.name + " " + mats + "]"); continue; }
            var mesh = mf.sharedMesh;
            if (!mesh.isReadable) { sb.Append(" [nicht lesbar " + r.name + " " + mats + "]"); continue; }
            var mv = mesh.vertices; var mt = mesh.triangles; var M = w2c * r.transform.localToWorldMatrix; int added = 0;
            for (int i = 0; i + 2 < mt.Length && verts.Count < 120000; i += 3)
            {
                Vector3 a = M.MultiplyPoint3x4(mv[mt[i]]), b = M.MultiplyPoint3x4(mv[mt[i + 1]]), c = M.MultiplyPoint3x4(mv[mt[i + 2]]), g = (a + b + c) / 3f;
                Eye best = null; float bd = 9f;
                foreach (var e in eyes) { if (e.r == null) continue; float d = new Vector2(g.x - e.c.x, g.y - e.c.y).magnitude / e.R; if (d < bd) { bd = d; best = e; } }
                if (best == null || bd > InnerReach || g.z > best.c.z + .005f || g.z < best.c.z - InnerDepth) continue;
                Vector3 n = Vector3.Cross(b - a, c - a); float face = n.sqrMagnitude > 1e-14f ? Mathf.Abs(n.normalized.z) : 0f;
                int k = verts.Count;
                verts.Add(a + new Vector3(0f, 0f, .0015f)); verts.Add(b + new Vector3(0f, 0f, .0015f)); verts.Add(c + new Vector3(0f, 0f, .0015f));
                uvs.Add(new Vector2(Mathf.Clamp01(new Vector2(a.x - best.c.x, a.y - best.c.y).magnitude / best.R), face));
                uvs.Add(new Vector2(Mathf.Clamp01(new Vector2(b.x - best.c.x, b.y - best.c.y).magnitude / best.R), face));
                uvs.Add(new Vector2(Mathf.Clamp01(new Vector2(c.x - best.c.x, c.y - best.c.y).magnitude / best.R), face));
                tris.Add(k); tris.Add(k + 1); tris.Add(k + 2); added++;
            }
            if (added > 0) sb.AppendFormat(" [{0} {1} {2} Dreiecke]", r.name, mats, added);
        }
        Debug.Log(sb.ToString());
        if (tris.Count == 0) return;
        var lm = new Mesh { name = "F82 Lampeninneres leuchtend", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        lm.SetVertices(verts); lm.SetUVs(0, uvs); lm.SetTriangles(tris, 0); lm.RecalculateBounds();
        if (lampInnerMat == null) { lampInnerMat = Mat("F82 Lampeninneres leuchtend", Color.black); var t = LampInnerTex(); lampInnerMat.SetTexture("_BaseMap", t); lampInnerMat.mainTexture = t; }
        var go = new GameObject("F82 Lampeninneres leuchtend"); go.transform.SetParent(car.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = lm; lampInnerGlow = go.AddComponent<MeshRenderer>(); lampInnerGlow.sharedMaterial = lampInnerMat;
        lampInnerGlow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lampInnerGlow.receiveShadows = false; lampInnerGlow.enabled = false;
    }
    // BMW M4 F82 indicators (owner 26.11.: "die Blinker passen beim M4 vorne und hinten nicht"). Reference photos of a
    // real pre-LCI F82 with the indicator on: rear = amber light filling the UPPER chamber of the outer tail lamp, above
    // the red L bars (the trunk part stays dark); front = amber at the outer end of the eyebrow strip (upper outer
    // corner of the headlamp) and the side repeater in the M gill; nothing blinks in the bumper.
    // The game lit the outer red tail bars orange (its rear indicator lens is a clip of Mesh.083 "Tail lights") and the
    // amber bumper glass Mesh.303 (front), and its signal glow followed both. For this car those are switched off and
    // the real parts light up instead: reflector + glass of the upper chamber, the eyebrow end, the gill repeater.
    sealed class Sig { public MeshRenderer r; public bool left; }
    readonly List<Sig> f82Sig = new List<Sig>(); bool f82SigTried; float nextF82Sig; Material sigMat, sigGlowMat, sigRearMat, sigCoreMat; static Texture2D rearBulbTex;
    static readonly bool SigSteady = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-f82-blink-steady") >= 0;
    public static float SigLevel = 2.6f, SigGlow = 1.4f, SigRearGlowR = .040f, SigFrontGlowR = .030f, SigRear = 1.7f, RibPitch = .0055f, BrowBand = .007f;
    // Owner 28.11.: "Blinker beim M4 noch nicht optimal". Photos (night + day, steady hazard): the amber eyebrow was a faint
    // thread next to the white rings (amber 2.6 vs. the rings' emitter boost 9), plus a lone orange dot at the outer end;
    // by day nearly invisible. Real F32/F82 adaptive LED (BMW press photo): the whole thin light guide burns saturated
    // amber, evenly, a little stronger at the outer end, with a glow along the line. Now: strip 4.6 with a flat gradient,
    // and a soft amber seam along the whole strip instead of the end dot (-neon-f82-sig-v2 = old look).
    static readonly bool SigOld = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-f82-sig-v2") >= 0;
    public static float GillLevel = 1.0f, GillU = .10f, SigLevelV3 = 5.2f, SigHalo = 1.45f, SigHaloW = .016f, SigHaloLift = .004f, SigGreen = .31f, SigHaloGreen = .40f;
    // Side repeater (round 3): the model's "orange" side parts (Mesh.183/184 "Orange glass", Mesh.350/351 "Satin Metallic
    // Orange") are strips UNDER THE MIRRORS - the real F82 has no mirror indicator; its repeater is a slim amber lens in
    // the horizontal bar of the M gill, ahead of the M4 badge (OEM part photos of the F80/F82 fender grille turn signal).
    // Now: mirror strips stay dark, the gill bar (Mesh.103 "Glossy Plastic", outer face, from the badge (Mesh.145
    // "Satin Metallic") forwards) lights amber.
    readonly List<Renderer> f82MirrorStrips = new List<Renderer>(); MaterialPropertyBlock mirrorDark; Material sigGillMat;
    // photo v6: the gill still read lemon yellow - the bar is a fin only millimetres thick, outer face, inner face and
    // bevels overlap from the side and all add up. Own mesh + weaker material per layer (sum ~ the eyebrow's amber).
    Material sigHaloMat; static Texture2D sigHaloTex;
    static Texture2D SigHaloTex()
    {
        if (sigHaloTex != null) return sigHaloTex;
        const int W = 8, H = 64; sigHaloTex = new Texture2D(W, H, TextureFormat.RGBA32, true, true) { name = "F82 Blinker Saum", wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Clamp };
        var px = new Color[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            float v = (y + .5f) / H * 2f - 1f, u = (x + .5f) / W;             // v -1..1 across the strip, u 0..1 = inner..outer end
            float a = Mathf.Exp(-v * v / .10f) * .75f + Mathf.Exp(-v * v / .45f) * .25f;
            a *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / .12f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / .05f)) * (.80f + .20f * u);
            px[y * W + x] = new Color(a, a, a, 1f);
        }
        sigHaloTex.SetPixels(px); sigHaloTex.Apply(true, true); return sigHaloTex;
    }
    static System.Reflection.FieldInfo fSlots, fKind, fGroups;
    // Rear round 3 (owner 28.11.: "Blinker hinten auch verbessern"; photos v5): the amber field had a ragged outer edge
    // (glass triangles of uneven reach, level never below 22 %), read yellow-white and carried a big white bulb blob.
    // Real pre-LCI F82: the upper chamber glows evenly orange-amber, a little brighter round the bulb, soft towards the
    // chamber walls. Now: elliptic distance over the chamber (half width/height of the reflector) and a fade to zero at
    // the rim, deeper amber, warm core instead of white, smaller bulb sprite.
    static Texture2D rearBulbTex3;
    static float RearV(Vector3 p, Vector3 bulb, float R, float hw, float hh)
    {
        if (SigOld) return Mathf.Clamp01(new Vector2(p.x - bulb.x, p.y - bulb.y).magnitude / R);
        return Mathf.Clamp01(new Vector2((p.x - bulb.x) / (hw * 1.18f), (p.y - bulb.y) / (hh * 1.30f)).magnitude);
    }
    static Texture2D RearBulbTex3()
    {
        if (rearBulbTex3 != null) return rearBulbTex3;
        const int W = 32, H = 64; rearBulbTex3 = new Texture2D(W, H, TextureFormat.RGBA32, true, true) { name = "F82 Blinker hinten v3", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
        var px = new Color[W * H];
        Color core = new Color(1f, .66f, .20f), mid = new Color(1f, .44f, .045f), edge = new Color(.92f, .24f, .03f);
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            float u = (x + .5f) / W, v = (y + .5f) / H;
            float rib = .82f + .18f * (.5f + .5f * Mathf.Cos(u * Mathf.PI * 2f));
            float level = (.42f + .58f * Mathf.Exp(-v * v / .10f)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((v - .72f) / .28f)));
            Color c = v < .30f ? Color.Lerp(core, mid, v / .30f) : Color.Lerp(mid, edge, Mathf.Clamp01((v - .30f) / .60f));
            c *= level * rib; c.a = 1f; px[y * W + x] = c;
        }
        rearBulbTex3.SetPixels(px); rearBulbTex3.Apply(true, true); return rearBulbTex3;
    }
    static Texture2D RearBulbTex()
    {
        if (rearBulbTex != null) return rearBulbTex;
        const int W = 32, H = 64; rearBulbTex = new Texture2D(W, H, TextureFormat.RGBA32, true, true) { name = "F82 Blinker hinten", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
        var px = new Color[W * H];
        Color core = new Color(1f, .86f, .48f), mid = new Color(1f, .52f, .07f), edge = new Color(.95f, .22f, .04f);
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            float u = (x + .5f) / W, v = (y + .5f) / H;
            float rib = .74f + .26f * (.5f + .5f * Mathf.Cos(u * Mathf.PI * 2f));
            float level = .22f + .78f * Mathf.Exp(-v * v / .16f);
            Color c = v < .35f ? Color.Lerp(core, mid, v / .35f) : Color.Lerp(mid, edge, Mathf.Clamp01((v - .35f) / .55f));
            c *= level * rib; c.a = 1f; px[y * W + x] = c;
        }
        rearBulbTex.SetPixels(px); rearBulbTex.Apply(true, true); return rearBulbTex;
    }
    // the white eyebrow overlay of the game goes off while an indicator runs (the eyebrow is the indicator then)
    Renderer f82GuideOverlay;
    // Photo 20: the eyebrow stayed white - the game's white DRL lens (rig "Left/Right headlamp") and its HDR emitter boost
    // (NeonLampGlare emitter group, boost 9) lie on the same strip. While a side indicates, both go off on that side,
    // as on the real BMW (DRL dims on the indicating side).
    static System.Reflection.FieldInfo fEmGroups, fEmSource, fEmAnchor;
    readonly Dictionary<NeonLampGlare.Group, Vector3> emCentre = new Dictionary<NeonLampGlare.Group, Vector3>();
    readonly Dictionary<NeonLampGlare.Group, float> emScale = new Dictionary<NeonLampGlare.Group, float>();
    // Photo 22: still white - the glow groups were already off. The white is the eyebrow base itself (Mesh.349 "Front
    // DRL": white albedo + emission, lit by the housing spots). While an indicator runs it is darkened (property block,
    // every frame, also per material index), so the amber eyebrow copy shows.
    Renderer f82DrlBase; MaterialPropertyBlock drlBlock; bool drlDark;
    void F82DrlBaseDark(bool dark)
    {
        if (f82DrlBase == null)
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name != "Mesh.349") continue;
                foreach (var m in r.sharedMaterials) if (m != null && m.name.IndexOf("DRL", StringComparison.OrdinalIgnoreCase) >= 0) { f82DrlBase = r; break; }
                if (f82DrlBase != null) break;
            }
        if (f82DrlBase == null) return;
        int n = f82DrlBase.sharedMaterials.Length;
        if (dark)
        {
            if (drlBlock == null)
            {
                drlBlock = new MaterialPropertyBlock(); Color d = new Color(.06f, .06f, .06f, 1f);
                drlBlock.SetColor("baseColorFactor", d); drlBlock.SetColor("_BaseColor", d);
                drlBlock.SetColor("emissiveFactor", Color.black); drlBlock.SetColor("_EmissionColor", Color.black);
            }
            f82DrlBase.SetPropertyBlock(drlBlock); for (int i = 0; i < n; i++) f82DrlBase.SetPropertyBlock(drlBlock, i);
            drlDark = true;
        }
        else if (drlDark)
        {
            f82DrlBase.SetPropertyBlock(null); for (int i = 0; i < n; i++) f82DrlBase.SetPropertyBlock(null, i);
            drlDark = false;
        }
    }
    static string anchorName(NeonLampGlare.Group g) { var t = fEmAnchor?.GetValue(g) as Transform; return t != null ? t.name : "-"; }
    void F82DrlOffWhileIndicating()
    {
        bool L = lights.LeftIndicatorOn, R = lights.RightIndicatorOn;
        if (rig != null) foreach (Transform t in rig)
        {
            if (t.name != "Left headlamp" && t.name != "Right headlamp") continue;
            var rr = t.GetComponent<Renderer>(); bool off = t.name[0] == 'L' ? L : R;
            if (rr != null && rr.forceRenderingOff != off) rr.forceRenderingOff = off;
        }
        const BindingFlags NPI = BindingFlags.NonPublic | BindingFlags.Instance;
        if (fEmGroups == null) fEmGroups = typeof(NeonLampGlare).GetField("emitterGroups", BindingFlags.NonPublic | BindingFlags.Static);
        if (fEmSource == null) { fEmSource = typeof(NeonLampGlare.Group).GetField("emitterSource", NPI); fEmAnchor = typeof(NeonLampGlare.Group).GetField("emitterAnchor", NPI); }
        if (!(fEmGroups?.GetValue(null) is List<NeonLampGlare.Group> groups) || fEmSource == null || fEmAnchor == null) return;
        foreach (var g in groups)
        {
            if (g == null) continue;
            if (!emCentre.TryGetValue(g, out var c))
            {
                var anchor = fEmAnchor.GetValue(g) as Transform; var src = fEmSource.GetValue(g) as List<Vector3>;
                c = new Vector3(0f, 0f, -99f);
                if (anchor != null && src != null && src.Count > 0 && anchor.IsChildOf(car.transform))
                {
                    Vector3 sum = Vector3.zero; foreach (var p in src) sum += p;
                    c = car.transform.InverseTransformPoint(anchor.TransformPoint(sum / src.Count));
                }
                emCentre[g] = c; emScale[g] = g.EmitterScale;
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "F82 Glanzgruppe: Mitte ({0:F3},{1:F3},{2:F3}) Staerke {3:F2} Anker {4}", c.x, c.y, c.z, g.EmitterScale, anchorName(g)));
            }
            if (c.z < 1.2f) continue;   // front lamps only
            // photo 21: the DRL emitter is one group for both lamps (centre x ~ 0) - off while any side indicates
            bool both = Mathf.Abs(c.x) < .25f;
            float want = (both ? (L || R) : (c.x < 0f ? L : R)) ? 0f : emScale[g];
            if (!Mathf.Approximately(g.EmitterScale, want)) g.EmitterScale = want;
        }
    }
    void ClearF82Signals() { foreach (var mr in f82MirrorStrips) if (mr != null) { mr.SetPropertyBlock(null); for (int i = 0; i < mr.sharedMaterials.Length; i++) mr.SetPropertyBlock(null, i); } f82MirrorStrips.Clear(); mirrorDark = null; foreach (var q in f82Sig) if (q.r != null) Destroy(q.r.gameObject); f82Sig.Clear(); f82SigTried = false; foreach (var kv in emScale) if (kv.Key != null) kv.Key.EmitterScale = kv.Value; emCentre.Clear(); emScale.Clear(); if (f82GuideOverlay != null) f82GuideOverlay.forceRenderingOff = false; f82GuideOverlay = null; if (f82DrlBase != null) F82DrlBaseDark(false); f82DrlBase = null; }
    void KillGameSignalGlow()
    {
        var sg = car.GetComponent<NeonLampSignalGlow>(); if (sg == null) return;
        const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
        if (fSlots == null) fSlots = typeof(NeonLampSignalGlow).GetField("slots", NP);
        if (!(fSlots?.GetValue(sg) is Array slots)) return;
        foreach (var slot in slots)
        {
            if (slot == null) continue;
            if (fKind == null) fKind = slot.GetType().GetField("kind"); if (fGroups == null) fGroups = slot.GetType().GetField("groups");
            if (fKind == null || fGroups == null || Convert.ToInt32(fKind.GetValue(slot)) > 1) continue;   // 0/1 = indicators
            if (!(fGroups.GetValue(slot) is NeonLampGlare.Group[] groups)) continue;
            for (int i = 0; i < groups.Length; i++) if (groups[i] != null) { NeonLampGlare.Unregister(groups[i]); groups[i] = null; }
        }
    }
    void F82Signals()
    {
        if (rig != null) foreach (Transform t in rig)
            if (t.name.EndsWith("indicator", StringComparison.Ordinal)) { var rr = t.GetComponent<Renderer>(); if (rr != null && !rr.forceRenderingOff) rr.forceRenderingOff = true; }
        KillGameSignalGlow();
        F82DrlOffWhileIndicating();
        F82DrlBaseDark(lights.LeftIndicatorOn || lights.RightIndicatorOn);
        if (f82GuideOverlay == null)
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == "Mesh.349 exact light guide") { f82GuideOverlay = r; break; }
        if (f82GuideOverlay != null)
        {
            bool ind = lights.LeftIndicatorOn || lights.RightIndicatorOn;
            if (f82GuideOverlay.forceRenderingOff != ind) f82GuideOverlay.forceRenderingOff = ind;
        }
        foreach (var q in f82Sig) if (q.r == null) { ClearF82Signals(); break; }
        if (!f82SigTried && eyes.Count >= 4 && Time.unscaledTime > nextF82Sig) { nextF82Sig = Time.unscaledTime + 2f; BuildF82Signals(); }
        if (f82MirrorStrips.Count > 0 && mirrorDark == null)
        {
            mirrorDark = new MaterialPropertyBlock(); Color d = new Color(.025f, .025f, .027f, 1f);
            mirrorDark.SetColor("baseColorFactor", d); mirrorDark.SetColor("_BaseColor", d); mirrorDark.SetColor("emissiveFactor", Color.black); mirrorDark.SetColor("_EmissionColor", Color.black);
            foreach (var mr in f82MirrorStrips) if (mr != null) { mr.SetPropertyBlock(mirrorDark); for (int i = 0; i < mr.sharedMaterials.Length; i++) mr.SetPropertyBlock(mirrorDark, i); }
        }
        bool blink = SigSteady || NeonVehicleLightProfile.BlinkOn;
        foreach (var q in f82Sig) if (q.r != null) q.r.enabled = blink && (q.left ? lights.LeftIndicatorOn : lights.RightIndicatorOn);
    }
    void BuildF82Signals()
    {
        f82SigTried = true;
        var w2c = car.transform.worldToLocalMatrix; var sb = new System.Text.StringBuilder("F82 Blinker:");
        Eye outerL = null, outerR = null; foreach (var e in eyes) if (e.r != null && e.outer) { if (e.c.x < 0f) outerL = e; else outerR = e; }
        if (outerL == null || outerR == null) { sb.Append(" keine Scheinwerferoptik"); Debug.Log(sb.ToString()); return; }
        float frontZ = Mathf.Max(outerL.c.z, outerR.c.z);
        var tris = new List<Vector3>[2] { new List<Vector3>(), new List<Vector3>() };    // 0 = left (x < 0), 1 = right
        var us = new List<float>[2] { new List<float>(), new List<float>() };
        var glows = new List<Vector4>[2] { new List<Vector4>(), new List<Vector4>() };   // xyz + radius (negative = rear)
        var rearRefl = new List<Vector3>(); var rearGlass = new List<Vector3>(); var side = new List<Vector3>(); var brow = new List<Vector3>();
        var gillBar = new List<Vector3>(); var badge = new List<Vector3>(); var gtris = new List<Vector3>[2] { new List<Vector3>(), new List<Vector3>() };
        var rtris = new List<Vector3>[2] { new List<Vector3>(), new List<Vector3>() }; var ruv = new List<Vector2>[2] { new List<Vector2>(), new List<Vector2>() };
        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff) continue;
            if (rig != null && r.transform.IsChildOf(rig)) continue;
            if (r.name.StartsWith("F82 ", StringComparison.Ordinal)) continue;
            var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            string mats = ""; foreach (var m in r.sharedMaterials) if (m != null) mats += m.name + ";";
            List<Vector3> into = null;
            if (mats.IndexOf("REFLECTOR - Orange", StringComparison.OrdinalIgnoreCase) >= 0) into = rearRefl;
            else if (r.name == "Mesh.227" && mats.IndexOf("Tail glass", StringComparison.OrdinalIgnoreCase) >= 0) into = rearGlass;
            else if (mats.IndexOf("Orange", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (SigOld) into = side;      // old: "gill repeater" (really the mirror strips; bumper glass dropped below)
                else if (r.name != "Mesh.303") { f82MirrorStrips.Add(r); sb.AppendFormat(" [Spiegelstreifen dunkel {0}]", r.name); }
            }
            else if (!SigOld && r.name == "Mesh.103" && mats.IndexOf("Glossy Plastic", StringComparison.OrdinalIgnoreCase) >= 0) into = gillBar;
            else if (!SigOld && (r.name == "Mesh.145" || r.name == "Mesh.146") && mats.IndexOf("Satin Metallic", StringComparison.OrdinalIgnoreCase) >= 0) into = badge;
            if (into == null) continue;
            var mv = mf.sharedMesh.vertices; var mt = mf.sharedMesh.triangles; var M = w2c * r.transform.localToWorldMatrix; int n0 = into.Count;
            for (int i = 0; i + 2 < mt.Length; i += 3) { into.Add(M.MultiplyPoint3x4(mv[mt[i]])); into.Add(M.MultiplyPoint3x4(mv[mt[i + 1]])); into.Add(M.MultiplyPoint3x4(mv[mt[i + 2]])); }
            sb.AppendFormat(" [{0} {1} {2}]", r.name, mats, (into.Count - n0) / 3);
        }
        // eyebrow: from the ring/eyebrow light guide copy built for the headlamps (car space, readable)
        foreach (var rgl in new[] { ringGlow, ringGlowR })
        {
            if (rgl == null) continue;
            var gm = rgl.GetComponent<MeshFilter>().sharedMesh; var gv = gm.vertices; var gt = gm.triangles;
            for (int i = 0; i + 2 < gt.Length; i += 3) { brow.Add(gv[gt[i]]); brow.Add(gv[gt[i + 1]]); brow.Add(gv[gt[i + 2]]); }
            sb.AppendFormat(" [Lichtleiter {0}]", gt.Length / 3);
        }
        // rear: per side the reflector of the upper chamber and the tail glass in front of it
        for (int sd = 0; sd < 2; sd++)
        {
            float sg = sd == 0 ? -1f : 1f; Vector3 lo = Vector3.one * 99f, hi = -lo; int cnt = 0;
            for (int i = 0; i < rearRefl.Count; i += 3) { var g = (rearRefl[i] + rearRefl[i + 1] + rearRefl[i + 2]) / 3f; if (g.x * sg <= 0f || g.z > 0f) continue; lo = Vector3.Min(lo, g); hi = Vector3.Max(hi, g); cnt++; }
            if (cnt == 0) { sb.Append(" [kein Reflektor Seite " + sd + "]"); continue; }
            Vector3 cc = (lo + hi) * .5f; float R = Mathf.Max(.02f, new Vector2(hi.x - lo.x, hi.y - lo.y).magnitude * .5f);
            Vector3 bulb = cc - new Vector3(sg * (hi.x - lo.x) * (SigOld ? .12f : .06f), 0f, 0f);
            float hw = Mathf.Max(.01f, (hi.x - lo.x) * .5f), hh = Mathf.Max(.008f, (hi.y - lo.y) * .5f);
            for (int i = 0; i < rearRefl.Count; i += 3)
            {
                var g = (rearRefl[i] + rearRefl[i + 1] + rearRefl[i + 2]) / 3f; if (g.x * sg <= 0f || g.z > 0f) continue;
                for (int k = 0; k < 3; k++) { var p = rearRefl[i + k]; rtris[sd].Add(p + new Vector3(0f, 0f, -.0015f)); ruv[sd].Add(new Vector2((p.x - cc.x) / RibPitch, RearV(p, bulb, R, hw, hh))); }
            }
            int gl = 0;
            for (int i = 0; i < rearGlass.Count; i += 3)
            {
                var g = (rearGlass[i] + rearGlass[i + 1] + rearGlass[i + 2]) / 3f;
                if (g.x * sg <= 0f || g.x * sg < Mathf.Min(lo.x * sg, hi.x * sg) - .012f || g.x * sg > Mathf.Max(lo.x * sg, hi.x * sg) + .012f) continue;
                if (g.y < lo.y - .012f || g.y > hi.y + .014f || g.z < lo.z - .05f || g.z > hi.z + .04f) continue;
                // photo 17: long glass triangles reached below the chamber as a jagged amber star - every corner must
                // lie in the chamber
                float vy0 = Mathf.Min(rearGlass[i].y, Mathf.Min(rearGlass[i + 1].y, rearGlass[i + 2].y)), vy1 = Mathf.Max(rearGlass[i].y, Mathf.Max(rearGlass[i + 1].y, rearGlass[i + 2].y));
                if (vy0 < lo.y - .006f || vy1 > hi.y + .016f) continue;
                for (int k = 0; k < 3; k++) { var p = rearGlass[i + k]; rtris[sd].Add(p + new Vector3(0f, 0f, -.0015f)); ruv[sd].Add(new Vector2((p.x - cc.x) / RibPitch, RearV(p, bulb, R, hw, hh))); }
                gl++;
            }
            glows[sd].Add(new Vector4(bulb.x, bulb.y, lo.z - .02f, -(SigOld ? SigRearGlowR : SigRearGlowR * .7f)));
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [hinten {0}: Kammer ({1:F3},{2:F3},{3:F3}) {4} Glas-Dreiecke]", sd == 0 ? "links" : "rechts", cc.x, cc.y, cc.z, gl);
        }
        var browCount = new int[2];
        for (int sd = 0; sd < 2; sd++)
        {
            // Owner 26.11. (round 2): "vorne falsche Stelle, zu klein". Reference (BMW press photo, F32/F82 adaptive LED):
            // the whole upper eyebrow light guide lights amber, a thin line over both modules into the outer corner.
            // The eyebrow is the topmost part of the guide in every cm of x; the rings lie at least 1.5 cm lower.
            float sg = sd == 0 ? -1f : 1f; var oe = sd == 0 ? outerL : outerR; Vector3 sum = Vector3.zero; int cnt = 0;
            var top = new Dictionary<int, float>(); float xMin = 9f, xMax = 0f; var pick = new List<int>();
            for (int i = 0; i < brow.Count; i += 3)
            {
                var g = (brow[i] + brow[i + 1] + brow[i + 2]) / 3f; if (g.x * sg <= 0f || g.z < oe.c.z - .2f) continue;
                int bin = Mathf.FloorToInt(g.x * sg * 100f); top[bin] = top.TryGetValue(bin, out var t0) ? Mathf.Max(t0, g.y) : g.y;
            }
            for (int i = 0; i < brow.Count; i += 3)
            {
                var g = (brow[i] + brow[i + 1] + brow[i + 2]) / 3f; if (g.x * sg <= 0f || g.z < oe.c.z - .2f) continue;
                if (g.y < top[Mathf.FloorToInt(g.x * sg * 100f)] - BrowBand) continue;
                pick.Add(i); xMin = Mathf.Min(xMin, g.x * sg); xMax = Mathf.Max(xMax, g.x * sg);
            }
            foreach (int i in pick)
            {
                var g = (brow[i] + brow[i + 1] + brow[i + 2]) / 3f;
                for (int k = 0; k < 3; k++)
                {
                    float t = Mathf.Clamp01((brow[i + k].x * sg - xMin) / Mathf.Max(.01f, xMax - xMin));
                    tris[sd].Add(brow[i + k] + new Vector3(0f, 0f, .0025f)); us[sd].Add(SigOld ? Mathf.Lerp(.55f, .05f, t) : Mathf.Lerp(.32f, .05f, t));
                }
                if (g.x * sg > xMax - .03f) { sum += g; cnt++; }
            }
            if (SigOld && cnt > 0) { var gc = sum / cnt; glows[sd].Add(new Vector4(gc.x, gc.y, gc.z + .012f, SigFrontGlowR)); }
            if (!SigOld && pick.Count > 0) BuildF82BrowHalo(sd, sg, pick, brow, xMin, xMax, sb);
            browCount[sd] = pick.Count;
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [vorn {0}: Lichtleiste {1} Dreiecke, x {2:F3}..{3:F3}]", sd == 0 ? "links" : "rechts", pick.Count, xMin, xMax);
            // side repeater in the gill: orange parts along the flank, not at the front end (bumper glass Mesh.303)
            int sc = 0;
            for (int i = 0; i < side.Count; i += 3)
            {
                var g = (side[i] + side[i + 1] + side[i + 2]) / 3f;
                if (g.x * sg <= .3f || g.z > frontZ - .35f || g.z < -1.2f) continue;
                for (int k = 0; k < 3; k++) { tris[sd].Add(side[i + k] + new Vector3(sg * .0015f, 0f, 0f)); us[sd].Add(.1f); }
                sc++;
            }
            sb.AppendFormat(" [Seite {0}: {1} Dreiecke]", sd == 0 ? "links" : "rechts", sc);
            if (!SigOld)
            {
                // gill repeater: outer face of the gill bar from just ahead of the M4 badge forwards
                Vector3 blo = Vector3.one * 99f, bhi = -blo; int bc = 0;
                for (int i = 0; i < badge.Count; i += 3) { var g = (badge[i] + badge[i + 1] + badge[i + 2]) / 3f; if (g.x * sg <= .3f) continue; blo = Vector3.Min(blo, g); bhi = Vector3.Max(bhi, g); bc++; }
                int gc = 0;
                if (bc > 0)
                {
                    // photo v5: still lemon yellow at a third of the level - the bar is several stacked skins (outer,
                    // inner, bevels) that all add up. Keep only the outermost skin: per 1 cm (z) x 4 mm (y) cell the
                    // triangles within 3 mm of the cell's outermost x.
                    var cand = new List<int>(); var outer = new Dictionary<long, float>();
                    for (int i = 0; i < gillBar.Count; i += 3)
                    {
                        Vector3 a = gillBar[i], b = gillBar[i + 1], c = gillBar[i + 2], g = (a + b + c) / 3f;
                        if (g.x * sg <= .3f || g.z < bhi.z + .006f || g.z > bhi.z + .28f || g.y < blo.y - .022f || g.y > bhi.y + .022f) continue;
                        var n = Vector3.Cross(b - a, c - a); if (n.sqrMagnitude < 1e-14f || Mathf.Abs(n.normalized.x) < .45f) continue;   // side faces only
                        if (g.x * sg < Mathf.Max(blo.x * sg, bhi.x * sg) - .02f) continue;
                        long key = (long)Mathf.FloorToInt(g.z / .01f) * 100000L + Mathf.FloorToInt(g.y / .004f);
                        outer[key] = outer.TryGetValue(key, out var ox) ? Mathf.Max(ox, g.x * sg) : g.x * sg; cand.Add(i);
                    }
                    foreach (int i in cand)
                    {
                        var g = (gillBar[i] + gillBar[i + 1] + gillBar[i + 2]) / 3f;
                        long key = (long)Mathf.FloorToInt(g.z / .01f) * 100000L + Mathf.FloorToInt(g.y / .004f);
                        if (g.x * sg < outer[key] - .003f) continue;
                        for (int k = 0; k < 3; k++) gtris[sd].Add(gillBar[i + k] + new Vector3(sg * .0015f, 0f, 0f));
                        gc++;
                    }
                }
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [Kieme {0}: {1} Dreiecke, Emblem z {2:F3}]", sd == 0 ? "links" : "rechts", gc, bc > 0 ? bhi.z : 0f);
            }
        }
        if (sigMat == null)
        {
            sigMat = Mat("F82 Blinker", Color.black); var t = LampInnerTex(); sigMat.SetTexture("_BaseMap", t); sigMat.mainTexture = t;
            sigMat.SetColor(BaseColor, SigOld ? new Color(SigLevel, SigLevel * .27f, SigLevel * .015f, 1f)   // photo 23: .36 read yellow after tone mapping
                                              : new Color(SigLevelV3, SigLevelV3 * SigGreen, SigLevelV3 * .014f, 1f)); // .245 read red-orange at 4.6
            sigGlowMat = Mat("F82 Blinker Schein", new Color(SigGlow, SigGlow * .40f, SigGlow * .03f, 1f));
            sigRearMat = Mat("F82 Blinker hinten", Color.black); var rt = SigOld ? RearBulbTex() : RearBulbTex3(); sigRearMat.SetTexture("_BaseMap", rt); sigRearMat.mainTexture = rt;
            float sr = SigOld ? SigRear : SigRear * .85f; sigRearMat.SetColor(BaseColor, new Color(sr, sr, sr, 1f));
        }
        for (int sd = 0; sd < 2; sd++)
        {
            if (rtris[sd].Count >= 3)
            {
                var m = new Mesh { name = "F82 Blinker hinten", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; var idx = new int[rtris[sd].Count];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                m.vertices = rtris[sd].ToArray(); m.uv = ruv[sd].ToArray(); m.triangles = idx; m.RecalculateBounds();
                var go = new GameObject("F82 Blinker hinten " + (sd == 0 ? "links" : "rechts")); go.transform.SetParent(car.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = sigRearMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
                f82Sig.Add(new Sig { r = mr, left = sd == 0 });
            }
            if (tris[sd].Count >= 3)
            {
                var m = new Mesh { name = "F82 Blinker", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; var idx = new int[tris[sd].Count]; var uv = new Vector2[tris[sd].Count];
                for (int i = 0; i < idx.Length; i++) { idx[i] = i; uv[i] = new Vector2(us[sd][i], 1f); }
                m.vertices = tris[sd].ToArray(); m.uv = uv; m.triangles = idx; m.RecalculateBounds();
                var go = new GameObject("F82 Blinker " + (sd == 0 ? "links" : "rechts")); go.transform.SetParent(car.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = sigMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
                f82Sig.Add(new Sig { r = mr, left = sd == 0 });
            }
            if (gtris[sd].Count >= 3)
            {
                if (sigGillMat == null)
                {
                    sigGillMat = Mat("F82 Blinker Kieme", new Color(GillLevel, GillLevel * SigGreen, GillLevel * .014f, 1f));
                    var t = LampInnerTex(); sigGillMat.SetTexture("_BaseMap", t); sigGillMat.mainTexture = t;
                }
                var m = new Mesh { name = "F82 Blinker Kieme" }; var idx = new int[gtris[sd].Count]; var uv = new Vector2[idx.Length];
                for (int i = 0; i < idx.Length; i++) { idx[i] = i; uv[i] = new Vector2(GillU, 1f); }
                m.vertices = gtris[sd].ToArray(); m.uv = uv; m.triangles = idx; m.RecalculateBounds();
                var go = new GameObject("F82 Blinker Kieme " + (sd == 0 ? "links" : "rechts")); go.transform.SetParent(car.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = sigGillMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
                f82Sig.Add(new Sig { r = mr, left = sd == 0 });
            }
            foreach (var gw in glows[sd])
            {
                float rr = Mathf.Abs(gw.w); Vector3 c = new Vector3(gw.x, gw.y, gw.z), right = Vector3.right * rr, up = Vector3.up * rr;
                var m = new Mesh { name = "F82 Blinker Schein" };
                m.vertices = new[] { c - right - up, c + right - up, c + right + up, c - right + up };
                m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) }; m.triangles = new[] { 0, 1, 2, 0, 2, 3 }; m.RecalculateBounds();
                var go = new GameObject("F82 Blinker Schein"); go.transform.SetParent(car.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = gw.w < 0f ? (sigCoreMat ?? (sigCoreMat = Mat("F82 Blinker Gluehlampe", SigOld ? new Color(1.25f, .80f, .30f, 1f) : new Color(1.0f, .50f, .10f, 1f)))) : sigGlowMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
                f82Sig.Add(new Sig { r = mr, left = sd == 0 });
            }
        }
        Debug.Log(sb.ToString());
    }
    // Amber seam along the eyebrow: centre line of the picked strip (5 mm bins along x), ribbon of +-SigHaloW across it,
    // a few mm in front of the guide, soft profile (SigHaloTex), additive. Parented like the strip, blinks with it.
    void BuildF82BrowHalo(int sd, float sg, List<int> pick, List<Vector3> brow, float xMin, float xMax, System.Text.StringBuilder sb)
    {
        var bins = new SortedDictionary<int, Vector4>();
        foreach (int i in pick)
        {
            var g = (brow[i] + brow[i + 1] + brow[i + 2]) / 3f; int b = Mathf.FloorToInt(g.x * sg / .005f);
            bins.TryGetValue(b, out var acc); bins[b] = acc + new Vector4(g.x, g.y, g.z, 1f);
        }
        var line = new List<Vector3>(); foreach (var kv in bins) line.Add(new Vector3(kv.Value.x, kv.Value.y, kv.Value.z) / kv.Value.w);
        if (line.Count < 3) return;
        for (int pass = 0; pass < 2; pass++)   // light smoothing (bins of a curved strip zig-zag in y)
        {
            var sm = new List<Vector3>(line);
            for (int k = 1; k + 1 < line.Count; k++) sm[k] = (line[k - 1] + line[k] * 2f + line[k + 1]) * .25f;
            line = sm;
        }
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int k = 0; k < line.Count; k++)
        {
            Vector3 dir = line[Mathf.Min(k + 1, line.Count - 1)] - line[Mathf.Max(k - 1, 0)]; dir.z = 0f; dir.Normalize();
            Vector3 across = new Vector3(-dir.y, dir.x, 0f); if (across.y < 0f) across = -across;
            Vector3 p = line[k] + new Vector3(0f, 0f, SigHaloLift);
            float u = Mathf.Clamp01((line[k].x * sg - xMin) / Mathf.Max(.01f, xMax - xMin));
            v.Add(p + across * SigHaloW); uv.Add(new Vector2(u, 1f)); v.Add(p - across * SigHaloW); uv.Add(new Vector2(u, 0f));
            if (k > 0) { int a = 2 * k - 2; t.Add(a); t.Add(a + 2); t.Add(a + 1); t.Add(a + 1); t.Add(a + 2); t.Add(a + 3); }
        }
        if (sigHaloMat == null)
        {
            sigHaloMat = Mat("F82 Blinker Saum", new Color(SigHalo, SigHalo * SigHaloGreen, SigHalo * .03f, 1f));
            var ht = SigHaloTex(); sigHaloMat.SetTexture("_BaseMap", ht); sigHaloMat.mainTexture = ht;
        }
        var m = new Mesh { name = "F82 Blinker Saum" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds();
        var go = new GameObject("F82 Blinker Saum " + (sd == 0 ? "links" : "rechts")); go.transform.SetParent(car.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = sigHaloMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
        f82Sig.Add(new Sig { r = mr, left = sd == 0 });
        sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [Saum {0}: {1} Punkte]", sd == 0 ? "links" : "rechts", line.Count);
    }
    Material LensMat(string name, bool lower)
    {
        var m = Mat(name, Color.black); var t = LensTex(lower); m.SetTexture("_BaseMap", t); m.mainTexture = t;
        m.renderQueue = 2990; return m;   // under the lamp cover (queue 3000), so the cover's reflections lie on top
    }
    void F82Eyes()
    {
        foreach (var e in eyes) if (e.r == null) { eyes.Clear(); eyesTried = false; break; }
        if (!eyesTried && Time.unscaledTime > nextEyes)
        {
            nextEyes = Time.unscaledTime + 2f;
            var log = new System.Text.StringBuilder("F82 Projektorlinsen (Superellipse):");
            var bezels = new List<MeshFilter>();
            foreach (var mf in car.GetComponentsInChildren<MeshFilter>(true))
                if (mf.name.StartsWith("ND_P2_OpticBezel_", StringComparison.Ordinal) && mf.sharedMesh != null) bezels.Add(mf);
            if (bezels.Count < 4) return;
            eyesTried = true;
            List<Vector3> guideV = null; int[] guideT = null;
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name != "Mesh.349 exact light guide") continue;
                var gf = r.GetComponent<MeshFilter>(); if (gf == null || gf.sharedMesh == null || !gf.sharedMesh.isReadable) continue;
                var gm = car.transform.worldToLocalMatrix * r.transform.localToWorldMatrix; guideV = new List<Vector3>();
                foreach (var q in gf.sharedMesh.vertices) guideV.Add(gm.MultiplyPoint3x4(q));
                guideT = gf.sharedMesh.triangles;
                break;
            }
            var bc = new Dictionary<string, Vector3>();
            foreach (var mf in bezels) bc[mf.name] = (car.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix).MultiplyPoint3x4(mf.sharedMesh.bounds.center);
            foreach (var mf in bezels)
            {
                var toCar = car.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix; var mb = mf.sharedMesh.bounds;
                Vector3 lo = Vector3.one * 99f, hi = -lo;
                for (int i = 0; i < 8; i++)
                {
                    var c = toCar.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c);
                }
                Vector3 centre = (lo + hi) * .5f; float rad = Mathf.Min(hi.x - lo.x, hi.y - lo.y) * .5f * LensOpen;
                bool outer = mf.name.EndsWith("_0", StringComparison.Ordinal);   // _x_0 = outer (9 cm), _x_1 = inner (7 cm)
                // In front of the whole optic: the dark baffle of the same optic sits up to 5 mm in front of the bezel and
                // hid the lens at 3 mm (photo 2).
                float front = hi.z; string suffix = mf.name.Substring("ND_P2_OpticBezel".Length);
                foreach (var o2 in car.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (o2.sharedMesh == null || !o2.name.EndsWith(suffix, StringComparison.Ordinal) || !o2.name.StartsWith("ND_P2_Optic", StringComparison.Ordinal)) continue;
                    var m2 = car.transform.worldToLocalMatrix * o2.transform.localToWorldMatrix; var b2 = o2.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++) front = Mathf.Max(front, m2.MultiplyPoint3x4(b2.center + Vector3.Scale(b2.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))).z);
                }
                // Photos 2-4: the lens was still invisible - the outer optic sits behind an opaque satin shroud
                // ("F82 Phase2 fixed parts - Satin Metallic"), the inner one behind merged optic parts. The real lens is
                // the front of the projector, just behind the light ring: so it goes 6 mm behind the front of the ring
                // guide around it (measured on the guide), never behind the optic.
                if (guideV != null)
                {
                    float ringFront = float.MinValue;
                    foreach (var q in guideV) if (new Vector2(q.x - centre.x, q.y - centre.y).magnitude < rad * 2.2f) ringFront = Mathf.Max(ringFront, q.z);
                    // Photos 1-6: inside the lamp the model covers the projector with an opaque satin shroud and merged
                    // optic parts - the lens was hidden at every depth behind the ring front (URP Unlit has no depth-test
                    // switch). So the lens lies 3 mm in front of the ring guide, centred on the optic.
                    if (ringFront > front) front = ringFront + .003f - LensLift;
                }
                Vector3 c0 = new Vector3(centre.x, centre.y, front + LensLift);
                // Round 8, owner: "passt sowas von null, sieht gar nicht so aus wie auf dem Referenzbild". In the photo the
                // light fills each module in the shape of its RING (a D, wider than tall), not as a round coin. So the
                // field follows the inner contour of the ring, measured per direction on the model's ring light guide.
                const int seg = 64; var v = new Vector3[seg + 1]; var uv = new Vector2[seg + 1]; var t = new int[seg * 3];
                float rB = rad / LensOpen; var cont = new float[seg]; int found = 0;
                for (int i = 0; i < seg; i++) cont[i] = float.MaxValue;
                if (guideV != null)
                    foreach (var q in guideV)
                    {
                        Vector2 d = new Vector2(q.x - centre.x, q.y - centre.y); float m = d.magnitude;
                        if (m < rB * .55f || m > rB * 1.9f) continue;
                        int bin = (int)Mathf.Floor((Mathf.Atan2(d.y, d.x) / (Mathf.PI * 2f) + 1f) * seg) % seg;
                        if (m < cont[bin]) cont[bin] = m;
                    }
                for (int i = 0; i < seg; i++) if (cont[i] < float.MaxValue) found++;
                if (found < seg / 3) for (int i = 0; i < seg; i++) cont[i] = rad;
                else
                {
                    var src = (float[])cont.Clone();
                    for (int i = 0; i < seg; i++)
                    {
                        if (src[i] < float.MaxValue) continue;
                        for (int k = 1; k <= seg / 2; k++)
                        {
                            float l = src[(i - k + seg) % seg], r2 = src[(i + k) % seg];
                            if (l < float.MaxValue || r2 < float.MaxValue) { cont[i] = Mathf.Min(l, r2); break; }
                        }
                    }
                    for (int pass = 0; pass < 2; pass++)
                    {
                        var c2 = (float[])cont.Clone();
                        for (int i = 0; i < seg; i++) cont[i] = .25f * c2[(i - 1 + seg) % seg] + .5f * c2[i] + .25f * c2[(i + 1) % seg];
                    }
                }
                float cMin = float.MaxValue, cMax = 0f; foreach (var cv in cont) { cMin = Mathf.Min(cMin, cv); cMax = Mathf.Max(cMax, cv); }
                // Round 9, owner: "der Kreis ist noch zu rund, passt nicht zum Scheinwerfer". Photo: each module's light is
                // wider than tall, flat on top (under the eyebrow), a U below, and follows the slant of the lamp (the
                // outer module sits higher). So: a superellipse around the ring's mean size, tilted like the line from
                // the inner to the outer optic.
                float baseR = 0f; foreach (var cv in cont) baseR += cv; baseR = baseR / seg * FillInset;
                string partner = mf.name.Substring(0, mf.name.Length - 1) + (outer ? "1" : "0"); float slant = 0f;
                if (bc.TryGetValue(partner, out var pc))
                {
                    Vector3 oc = outer ? bc[mf.name] : pc, ic = outer ? pc : bc[mf.name];
                    slant = Mathf.Atan2(oc.y - ic.y, Mathf.Abs(oc.x - ic.x)) * Mathf.Sign(oc.x);
                }
                float sc = Mathf.Cos(slant), ss = Mathf.Sin(slant);
                v[0] = c0; uv[0] = new Vector2(.5f, .5f);
                for (int i = 0; i < seg; i++)
                {
                    float ang = (i + .5f) * Mathf.PI * 2f / seg, cx = Mathf.Cos(ang), cy = Mathf.Sin(ang);
                    bool top = cy > 0f; float rx = baseR * FillWide, ry = baseR * (top ? FillTop : FillBottom), n = top ? FillNTop : FillNBottom;
                    float rr = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(cx) / rx, n) + Mathf.Pow(Mathf.Abs(cy) / ry, n), 1f / n);
                    float px = cx * rr, py = cy * rr;
                    v[i + 1] = c0 + new Vector3(px * sc - py * ss, px * ss + py * sc, 0f); uv[i + 1] = new Vector2(.5f + .5f * cx, .5f + .5f * cy);
                    t[i * 3] = 0; t[i * 3 + 1] = i + 1; t[i * 3 + 2] = (i + 1) % seg + 1;
                }
                var mesh = new Mesh { name = "F82 Projektorlinse" }; mesh.vertices = v; mesh.uv = uv; mesh.triangles = t; mesh.RecalculateBounds();
                // On the car itself: the lighting system rebuilds its lamp rig and destroyed objects placed there.
                var go = new GameObject("F82 Projektorlinse"); go.transform.SetParent(car.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = eyeOuter ?? (eyeOuter = LensMat("F82 Reflektor oben", false));
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
                var go2 = new GameObject("F82 Reflektor unten"); go2.transform.SetParent(car.transform, false);
                go2.AddComponent<MeshFilter>().sharedMesh = mesh; var mr2 = go2.AddComponent<MeshRenderer>();
                mr2.sharedMaterial = eyeInner ?? (eyeInner = LensMat("F82 Reflektor unten", true));
                mr2.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr2.receiveShadows = false; mr2.enabled = false;
                eyes.Add(new Eye { r = mr, r2 = mr2, outer = outer, rad = rad, c = c0, R = baseR / FillInset });
                log.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [{0} {1} c=({2:F3},{3:F3},{4:F3}) r={5:F3} Ringkontur {6}/64 {7:F3}..{8:F3}]", mf.name, outer ? "aussen" : "innen", c0.x, c0.y, c0.z, rad, found, cMin, cMax);
            }
            Debug.Log(log.ToString());
            if (guideV != null) BuildWash(guideV);
            // Photo: the rings are the brightest part of the lamp - thick, glowing white D shapes.
            if (ringGlow != null) Destroy(ringGlow.gameObject);
            if (ringGlowR != null) Destroy(ringGlowR.gameObject);
            if (guideV != null && guideT != null && guideT.Length > 0)
            {
                var rv = new Vector3[guideV.Count]; for (int i = 0; i < rv.Length; i++) rv[i] = guideV[i] + new Vector3(0f, 0f, .002f);
                if (eyeRingMat == null) { eyeRingMat = Mat("F82 Ringe leuchtend", Color.black); eyeRingMat.SetTexture("_BaseMap", Texture2D.whiteTexture); eyeRingMat.mainTexture = Texture2D.whiteTexture; }
                for (int sd = 0; sd < 2; sd++)
                {
                    var tl = new List<int>();
                    for (int i = 0; i + 2 < guideT.Length; i += 3)
                        if (((rv[guideT[i]].x + rv[guideT[i + 1]].x + rv[guideT[i + 2]].x) < 0f) == (sd == 0)) { tl.Add(guideT[i]); tl.Add(guideT[i + 1]); tl.Add(guideT[i + 2]); }
                    var rm = new Mesh { name = "F82 Ringe leuchtend", indexFormat = rv.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                    rm.vertices = rv; rm.triangles = tl.ToArray(); rm.RecalculateBounds();
                    var rg = new GameObject("F82 Ringe leuchtend " + (sd == 0 ? "links" : "rechts")); rg.transform.SetParent(car.transform, false);
                    rg.AddComponent<MeshFilter>().sharedMesh = rm; var rr = rg.AddComponent<MeshRenderer>(); rr.sharedMaterial = eyeRingMat;
                    rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rr.receiveShadows = false; rr.enabled = false;
                    if (sd == 0) ringGlow = rr; else ringGlowR = rr;
                }
                Debug.Log("F82 Ringe leuchtend: " + rv.Length + " Punkte, " + guideT.Length / 3 + " Dreiecke");
            }
            BuildLampInner();
            // Real light inside the housing: the projector bowls, rings and slats of the model catch it - the lit
            // structure of the reference photo. Photo 1 (one light per lamp, range 30 cm) also lit the bumper below
            // bright yellow: so one small light per module, right at the lens.
            foreach (var l in housing) if (l != null) Destroy(l.gameObject);
            housing.Clear(); housingOuter.Clear();
            foreach (var e in eyes)
            {
                if (e.r == null) continue;
                var lg = new GameObject("F82 Lampenlicht"); lg.transform.SetParent(car.transform, false);
                // Photos 2-3: a point light at the lens lit the yellow bumper below (as a patch, then as two discs).
                // So a spot from 13 cm in front of the module, shining back into the lamp: its cone ends at the ring,
                // the bumper lip below and the bonnet above stay outside.
                lg.transform.localPosition = car.transform.InverseTransformPoint(e.r.bounds.center) + new Vector3(0f, .0f, .13f);
                lg.transform.localRotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
                var l = lg.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 50f; l.innerSpotAngle = 24f;   // photo 4: 58 degrees still touched the bonnet edge
                l.range = HousingRange; l.color = new Color(1f, .97f, .90f);
                l.shadows = LightShadows.None; l.enabled = false; housing.Add(l); housingOuter.Add(e.outer);
            }
        }
        // Photo 6: the game's beam dazzle lay as one big white patch over the outer module. Reference: both modules
        // shine alike, from the cross bar on top. So the game's dazzle shrinks and moves to the bar of the outer
        // module, and the inner module gets an equal one of its own (anchored on the car: MoveFrontDazzle only
        // touches sources on the lamp rig).
        if (rig != null && eyes.Count > 0 && Time.unscaledTime > nextDazzleF82)
        {
            nextDazzleF82 = Time.unscaledTime + 1f;
            const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
            var st = typeof(NeonLampGlare.Source);
            FieldInfo fA = st.GetField("anchor", NP), fG = st.GetField("group", NP), fF = st.GetField("localForward", NP), fL = st.GetField("local", NP);
            var list = typeof(NeonLampGlare).GetField("sources", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as List<NeonLampGlare.Source>;
            if (list != null && fA != null && fG != null && fF != null && fL != null)
            {
                gameDz[0] = gameDz[1] = null;
                foreach (var q in list)
                {
                    if ((Transform)fA.GetValue(q) != rig || fG.GetValue(q) != null || ((Vector3)fF.GetValue(q)).z <= .5f) continue;
                    int side = ((Vector3)fL.GetValue(q)).x < 0f ? 0 : 1; gameDz[side] = q;
                    if (!shrunk.Contains(q)) { shrunk.Add(q); q.Size *= DazzleScale; }
                }
                foreach (var e in eyes)
                {
                    if (e.r == null) continue;
                    Vector3 c = car.transform.InverseTransformPoint(e.r.bounds.center) + new Vector3(0f, .0f, .01f); int side = c.x < 0f ? 0 : 1;
                    var g = gameDz[side]; if (g == null) continue;
                    if (e.outer) fL.SetValue(g, rig.InverseTransformPoint(car.transform.TransformPoint(c)));
                    else if (myDz[side] == null || !list.Contains(myDz[side]))
                    {
                        myDz[side] = NeonLampGlare.Register(car.transform, c, Vector3.forward, g.Colour, g.Size);
                        if (myDz[side] != null) { myDz[side].ConeStart = g.ConeStart; myDz[side].ConeFull = g.ConeFull; }
                    }
                }
                shrunk.RemoveWhere(x => !list.Contains(x));
            }
        }
        for (int k = 0; k < 2; k++) if (myDz[k] != null) myDz[k].Power = gameDz[k] != null ? gameDz[k].Power : 0f;
        bool low = lights.FrontLightsOn, high = lights.HighBeamOn;
        float o = high ? LensHigh : low ? LensLow : 0f, i2 = high ? LensHighExtra : 0f;   // whole modules / extra layer on high beam
        if (eyeOuter != null) eyeOuter.SetColor(BaseColor, new Color(o, .96f * o, .88f * o, 1f));
        if (eyeInner != null) eyeInner.SetColor(BaseColor, new Color(i2, .96f * i2, .88f * i2, 1f));
        foreach (var e in eyes) if (e.r != null) { e.r.enabled = (low || high) && o > 0f; if (e.r2 != null) e.r2.enabled = high && i2 > 0f; }
        if (lampInnerGlow != null)
        {
            float li = high ? InnerHigh : low ? InnerLow : 0f; lampInnerGlow.enabled = low || high;
            if (lampInnerMat != null) lampInnerMat.SetColor(BaseColor, new Color(li, .97f * li, .90f * li, 1f));
        }
        float wl = high ? WashHigh : low ? WashLow : 0f;
        if (washMat != null) washMat.SetColor(BaseColor, new Color(wl, .97f * wl, .92f * wl, 1f));
        foreach (var w in washes) if (w != null) w.enabled = low || high;
        if (ringGlow != null || ringGlowR != null)
        {
            bool li = lights.LeftIndicatorOn, ri = lights.RightIndicatorOn;
            float rl = high ? RingHigh : low ? RingLow : (li || ri) ? RingDrl : 0f;
            if (ringGlow != null) ringGlow.enabled = rl > 0f && !li;
            if (ringGlowR != null) ringGlowR.enabled = rl > 0f && !ri;
            if (eyeRingMat != null) eyeRingMat.SetColor(BaseColor, new Color(rl, .98f * rl, .94f * rl, 1f));
        }
        for (int k = 0; k < housing.Count; k++) if (housing[k] != null) { housing[k].enabled = low || high; housing[k].intensity = high ? HousingHigh : housingOuter[k] ? HousingLight : HousingInner; }
    }
    static void Same(Renderer r, Renderer like, bool material)
    {
        if (r == null) return;
        if (r.lightProbeUsage != like.lightProbeUsage) r.lightProbeUsage = like.lightProbeUsage;
        if (r.probeAnchor != like.probeAnchor) r.probeAnchor = like.probeAnchor;
        if (r.reflectionProbeUsage != like.reflectionProbeUsage) r.reflectionProbeUsage = like.reflectionProbeUsage;
        if (r.HasPropertyBlock()) { r.SetPropertyBlock(null); for (int i = 0; i < r.sharedMaterials.Length; i++) r.SetPropertyBlock(null, i); }
        if (material && r.sharedMaterial != like.sharedMaterial) r.sharedMaterial = like.sharedMaterial;
    }

    void AddPoint(Vector3 c, float r, bool front, bool left)
    {
        Vector3 n = front ? Vector3.forward : Vector3.back, right = Vector3.right * r, up = Vector3.up * r;
        var mesh = new Mesh { name = "Fleet lamp glow" };
        mesh.vertices = new[] { c - right - up, c + right - up, c + right + up, c - right + up };
        mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) }; mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 }; mesh.RecalculateBounds();
        var go = new GameObject("Indicator glow"); go.transform.SetParent(car.transform, false); go.transform.SetParent(rig, true);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = amber;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
        spots.Add(new Spot { glow = mr, mesh = mesh, custom = true, left = left });
    }
    void Add(Renderer src, Material mat, bool front, float min, float max, float scale, float extra = 0f)
    {
        foreach (var s in spots) if (s.source == src) return;
        var b = src.localBounds; if (b.size.sqrMagnitude < 1e-8f) return;
        // rig space; the rig sits on the car without rotation or scale
        Vector3 c = rig.InverseTransformPoint(src.transform.TransformPoint(b.center)), size = b.size;
        float r = Mathf.Clamp(Mathf.Max(size.x, size.y) * scale, min, max);
        Vector3 n = front ? Vector3.forward : Vector3.back; c += n * (size.z * .5f + .015f + extra);
        Vector3 right = Vector3.right * r, up = Vector3.up * r;
        var mesh = new Mesh { name = "Fleet lamp glow" };
        mesh.vertices = new[] { c - right - up, c + right - up, c + right + up, c - right + up };
        mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) }; mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 }; mesh.RecalculateBounds();
        var go = new GameObject(src.name + " glow"); go.transform.SetParent(rig, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; mr.enabled = false;
        spots.Add(new Spot { source = src, glow = mr, mesh = mesh });
    }

    void LateUpdate()
    {
        if (Off) return;
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; selection = car.GetComponent<VillaVehicleSelection>(); lights = car.GetComponent<NeonVehicleLightingSystem>(); }
        if (selection == null || lights == null) return;
        string id = selection.ActiveVehicleId;
        if (id == NeonE46.Id || string.IsNullOrEmpty(id)) { if (spots.Count > 0) Clear(); scanned = null; return; }   // the E46 has its own lamps
        if (rig == null || id != scanned || Time.unscaledTime > nextScan)
        {
            if (id != scanned) { Clear(); foreach (var e in eyes) { if (e.r != null) Destroy(e.r.gameObject); if (e.r2 != null) Destroy(e.r2.gameObject); } eyes.Clear(); eyesTried = false; ClearF82Signals(); }
            for (int i = spots.Count - 1; i >= 0; i--) if (spots[i].source == null && !spots[i].custom) { if (spots[i].glow != null) Destroy(spots[i].glow.gameObject); if (spots[i].mesh != null) Destroy(spots[i].mesh); spots.RemoveAt(i); }
            scanned = id; nextScan = Time.unscaledTime + 2f; rig = car.transform.Find("Vehicle lights");
            if (rig == null) return;
            if (amber == null) { white = Mat("Fleet beam glow", new Color(2.3f, 2.5f, 3f, 1f)); amber = Mat("Fleet indicator glow", new Color(2.4f, 1.1f, .03f, 1f)); red = Mat("Fleet tail glow", new Color(.9f, .03f, .015f, 1f)); }
            // Own list first: the glow objects become children of the rig too (enumerating the rig while adding to it
            // never ended on the R8 - its "sequential segment ... glow" matched again).
            var parts = new List<Transform>(); foreach (Transform t in rig) parts.Add(t);
            bool have = false; foreach (var q in spots) have |= q.custom;
            if (!have && Extra.TryGetValue(id, out var pts))
                foreach (var p in pts) { bool front = p.z > 0f; AddPoint(new Vector3(p.x, p.y, p.z), p.w, front, true); AddPoint(new Vector3(-p.x, p.y, p.z), p.w, front, false); }
            foreach (var t in parts)
            {
                var r = t.GetComponent<MeshRenderer>(); if (r == null) continue; string n = t.name;
                if (n.EndsWith(" glow", StringComparison.Ordinal)) continue;
                bool front = n.Contains("front");
                // GT-R: the rear indicator bulb sits deep in the centre of the outer lamp, 19 cm behind the lens.
                // F82 front: the real indicator is the lit eyebrow strip on top of the lamp (the game lights it); a glow at
                // the rig lens centre sat below the lamp as an orange blob (photo 26.11.).
                if (n.EndsWith("indicator", StringComparison.Ordinal) && id == "bmw_m4_f82") continue;
                if (n.EndsWith("indicator", StringComparison.Ordinal) && !front && id == NeonE92Lamps.Id && !NeonE92Lamps.Off) continue;   // E92 GTS: own amber LED grid
                if (n.EndsWith("indicator", StringComparison.Ordinal) && id == NeonR34Lamps.Id && !NeonR34Lamps.Off) continue;   // Skyline R34: own indicator lamps (NeonR34Lamps)
                if (n.EndsWith("indicator", StringComparison.Ordinal)) Add(r, amber, front, .04f, .075f, .7f, id == "nissan_gtr_r35_nismo" && !front ? .19f : 0f);
                else if (n.Contains("sequential segment")) Add(r, amber, front, .03f, .045f, 1.2f);
                else if (id == "toyota_supra_a80" && (n == "Left tail" || n == "Right tail")) Add(r, red, false, .09f, .12f, .65f);
                // BMW M4 F82 (owner 26.11.: "es leuchten nur die Ringe, aber nicht das Innere"): the real LED headlamp
                // has a bright projector inside each ring - outer = low beam, inner = high beam (reference photo of
                // lit F82 LED headlamps). Glow at the rig's projector lenses, lit exactly while the game lights them.

            }
        }
        foreach (var s in spots)
            if (s.glow != null) s.glow.enabled = s.custom ? NeonVehicleLightProfile.BlinkOn && (s.left ? lights.LeftIndicatorOn : lights.RightIndicatorOn)
                                                        : s.source != null && s.source.enabled && s.source.gameObject.activeInHierarchy;
        // Skyline R34: OPEN. The lit indicator lenses are flat pale yellow; an amber property block on them held only
        // in some frames (something later sets them again) and flickered between amber and yellow -> taken out again.
        // BMW M4 F82 (owner 26.11.: body in different yellows, wheels look odd). Photo and scan list: the game's cabin
        // lighting counts the outer door panels (Mesh.056/.075/.064/.071) and the two rear rims (Mesh.004/.033) as
        // cabin parts - they get the cabin's own light (brighter, flatter) and the rims a cabin material and an
        // occlusion mesh. They are put back to exactly what the body shell and the front rims have, every frame.
        if (id == "bmw_m4_f82")
        {
            F82Eyes();
            F82Signals();
            if (Time.unscaledTime > nextF82)
            {
                nextF82 = Time.unscaledTime + 2f; f82Paint.Clear(); f82Rims.Clear(); f82Body = f82Rim = null;
                var h = car.transform.Find("Selected car - bmw_m4_f82");
                if (h != null) foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string n = r.name;
                    if (n == "Mesh.056" || n == "Mesh.075" || n == "Mesh.064" || n == "Mesh.071" || n == "Mesh.055" || n == "Mesh.074") f82Paint.Add(r);
                    else if (n == "Mesh.004" || n == "Mesh.033") f82Rims.Add(r);
                    else if (n == "Mesh.058") f82Body = r; else if (n == "Mesh.329") f82Rim = r;
                }
                // occlusion copy of the rim mesh: vertex colours back to white (the shader multiplies with them)
                foreach (var r in f82Rims)
                {
                    var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null;
                    if (m == null || !m.isReadable || m.name.EndsWith(" hell", StringComparison.Ordinal) || m.colors32.Length == 0) continue;
                    var copy = Instantiate(m); copy.name = m.name + " hell"; var c = new Color32[copy.vertexCount]; for (int i = 0; i < c.Length; i++) c[i] = new Color32(255, 255, 255, 255); copy.colors32 = c; mf.sharedMesh = copy;
                }
            }
            if (f82Body != null) foreach (var r in f82Paint) Same(r, f82Body, false);
            if (f82Rim != null) foreach (var r in f82Rims) Same(r, f82Rim, true);
        }
        // Nissan GT-R tail rings. With the tail light only arcs of the four rings were lit, the full rings only while
        // braking. Four tries on 26.11. changed nothing (rig brake lens; "exact light guide" overlay; emission block on
        // the ring mesh; own copy 1.5 mm in front). Reading NeonLampGlare explained it: what one sees is drawn 2.5 mm in
        // front of the ring mesh (its "emitter" redraw), the mesh itself and anything closer than about 2 mm is hidden
        // by the lamp cover - the arcs are that cover cutting through. So: own copy of the ring mesh 4 mm in front.
        if (id == "nissan_gtr_r35_nismo")
        {
            bool tailOnly = lights.PositionLightsOn && !lights.BrakeLightsOn;
            if (ringCopy == null && Time.unscaledTime > nextRing)
            {
                nextRing = Time.unscaledTime + 1f;
                foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name != "Taillights.001_Red Light_0" || !r.gameObject.activeInHierarchy) continue;
                    var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                    ringMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "GT-R Ruecklichtringe" };
                    ringMat.SetColor("_BaseColor", new Color(RingTail, .012f * RingTail, .006f * RingTail, 1f)); if (ringMat.HasProperty("_Cull")) ringMat.SetFloat("_Cull", 0f);
                    var go = new GameObject("GT-R Ruecklichtringe"); go.transform.SetParent(r.transform, false);
                    go.transform.position -= car.transform.forward * RingLift;
                    go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh; ringCopy = go.AddComponent<MeshRenderer>(); ringCopy.sharedMaterial = ringMat;
                    ringCopy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; ringCopy.enabled = false;
                    Debug.Log("GT-R Ruecklichtringe angelegt, " + mf.sharedMesh.triangles.Length / 3 + " Dreiecke");
                    break;
                }
            }
            // 4 mm made the arcs thicker but not full (the rings lie in grooves of the housing); lighting the ring
            // material itself (keyword + colour) changed nothing either. -> copy 12 mm in front.
            if (ringCopy != null) ringCopy.enabled = tailOnly;
        }
        else if (ringCopy != null) { Destroy(ringCopy.gameObject); ringCopy = null; }
    }
}
