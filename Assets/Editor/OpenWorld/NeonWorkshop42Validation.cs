#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Play-mode integration checks. Prefs and the external save file are isolated.
[InitializeOnLoad]
public static class NeonWorkshop42Validation
{
    const string Running = "NeonWorkshop42Validation.Running";
    const string Graphics = "NeonWorkshop42Validation.Graphics";
    static readonly BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    static NeonWorkshop42Validation()
    {
        EditorApplication.playModeStateChanged += StateChanged;
        EditorApplication.quitting += Cleanup;
    }
    public static void RunLogic() { Run(false); }
    public static void RunGraphics() { Run(true); }
    public static bool Capture => SessionState.GetBool(Graphics, false);
    static void Run(bool graphics)
    {
        if (SessionState.GetBool(Running, false)) Cleanup();
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("Another isolated test is active.");
        if (graphics && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) throw new InvalidOperationException("Graphics device required.");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        SessionState.SetBool(Graphics, graphics);
        try
        {
            if (graphics) typeof(NeonWorkshop40Validation).GetMethod("SetGameViewResolution", PrivateStatic).Invoke(null, null);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    static void StateChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Workshop 4.2 validation").AddComponent<NeonWorkshop42ValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        if (!SessionState.GetBool(Running, false)) return;
        try
        {
            if (Capture) typeof(NeonWorkshop40Validation).GetMethod("RestoreGameViewResolution", PrivateStatic).Invoke(null, null);
        }
        catch (Exception ex) { Debug.LogError("Game view cleanup: " + ex); }
        SessionState.SetBool(Running, false); SessionState.SetBool(Graphics, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonWorkshop42ValidationRunner : MonoBehaviour
{
    static readonly string[] Ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    static readonly string[] Labels = { "Optik", "Leistung", "Fahrwerk", "Lack" };
    static readonly string[] WheelPrefixes = { "BMW", "C63", "F82", "G82" };
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    const float StepTimeout = 15f;
    bool done, waitFailed;
    PrototypeCarController car;
    Rigidbody body;
    VehicleTuning shop;
    NeonTuningProfile profile;
    VillaVehicleSelection selection;
    NeonWorkshopStations stations;
    MethodInfo swap;
    readonly Dictionary<string, int> savedPaint = new Dictionary<string, int>();
    readonly Dictionary<string, int> savedEngine = new Dictionary<string, int>();

    IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        StartCoroutine(Watchdog());
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        if (!Bind()) { Finish(false, "vehicle/workshop/station bindings missing"); yield break; }
        if (NeonWorkshop42Validation.Capture)
        {
            // Overview is a camera-only image and is not labelled a UI screenshot.
            if (!Overview("Aussen", NeonTuningWorkshop.BayCenter + new Vector3(27f, 12f, 21f), NeonTuningWorkshop.BayCenter))
            { Finish(false, "exterior camera capture failed"); yield break; }
            if (!Overview("Grundstueck", NeonTuningWorkshop.BayCenter + new Vector3(35f, 42f, 32f), NeonTuningWorkshop.BayCenter))
            { Finish(false, "plot camera capture failed"); yield break; }
            if (!Overview("Innenraum", NeonTuningWorkshop.BayCenter + new Vector3(5f, 5f, 0f), NeonTuningWorkshop.BayCenter + new Vector3(-8f, 1f, 0f)))
            { Finish(false, "interior camera capture failed"); yield break; }
        }
        for (int model = 0; model < Ids.Length; model++)
        {
            string id = Ids[model];
            if (!(bool)swap.Invoke(selection, new object[] { id, false })) { Finish(false, id + ": swap failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if (profile.VehicleId != id) { Finish(false, id + ": wrong profile"); yield break; }
            GameObject vehicleInstance = car.gameObject;
            // Check outside the actual trigger first. This is a positioned test, not a driven pass-by.
            Place(NeonTuningWorkshop.BayCenter + new Vector3(20f, .75f, 0f));
            yield return new WaitForSecondsRealtime(.9f);
            if (shop.ShopOpen) { Finish(false, id + ": opened outside entrance"); yield break; }
            Place(NeonTuningWorkshop.BayCenter + Vector3.up * .75f);
            Vector3 entry = body.position;
            Quaternion entryRotation = body.rotation;
            float until = Time.realtimeSinceStartup + 5f;
            while (!shop.ShopOpen && Time.realtimeSinceStartup < until) yield return null;
            if (!shop.ShopOpen || !body.isKinematic) { Finish(false, id + ": automatic entry did not open"); yield break; }
            foreach (int category in new[] { 0, 2, 1, 3 })
            {
                shop.PreviewWorkshopCategory(category);
                yield return WaitStation();
                if (waitFailed) { Finish(false, id + ": station transition timeout " + category); yield break; }
                if (shop.ShopCategoryIndex != category || car.gameObject != vehicleInstance || !body.isKinematic)
                { Finish(false, id + ": station identity/category/body incorrect " + category); yield break; }
                Vector3 centre = NeonWorkshopStations.CenterForCategory(category);
                if (new Vector2(body.position.x - centre.x, body.position.z - centre.z).magnitude > 1f)
                { Finish(false, id + ": car outside station " + category); yield break; }
                if (category == 0 || category == 1 || category == 3)
                {
                    // Wait through LateUpdate, which aligns visual wheels and rollers.
                    yield return null;
                    string supportError = CheckWheelSupport(model, category);
                    if (supportError != null) { Finish(false, id + ": " + supportError); yield break; }
                }
                if (category == 0)
                {
                    var light = UnderbodyLight();
                    if (!profile.Available(15) || light == null)
                    { Finish(false, id + ": underbody lighting not available"); yield break; }
                    int previous = profile.GetSavedLevel(15);
                    bool previousEnabled = light.enabled;
                    Color previousColor = light.color;
                    profile.SetPreviewLevel(15, 1);
                    if (!GlowIsCyan(light) || profile.GetLevel(15) != 1)
                    { Finish(false, id + ": optical light preview failed"); yield break; }
                    shop.RequestWorkshopClose(false);
                    yield return WaitClose();
                    if (waitFailed || profile.GetLevel(15) != previous || light.enabled != previousEnabled || light.color != previousColor)
                    { Finish(false, id + ": optical light cancel failed"); yield break; }
                    Place(entry);
                    if (!shop.TryOpenShop()) { Finish(false, id + ": reopen after optical cancel failed"); yield break; }
                    yield return WaitStation();
                    if (waitFailed) { Finish(false, id + ": optical reopen transition timed out"); yield break; }
                    profile.SetPreviewLevel(15, 1);
                    if (!GlowIsCyan(light)) { Finish(false, id + ": optical light second preview failed"); yield break; }
                }
                if (category == 2)
                {
                    if (stations.LiftHeight < 1.3f || stations.LiftTargetHeight < 1.3f)
                    { Finish(false, id + ": lift did not rise"); yield break; }
                    for (int w = 0; w < 4; w++)
                        if (shop.WorkshopWheelCenter(w).y - shop.WorkshopWheelRadius(w) < .5f)
                        { Finish(false, id + ": lifted wheel not clear of floor " + w); yield break; }
                    shop.enabled=false;
                    yield return null;
                    if(shop.ShopOpen || stations.LiftHeight>.005f || stations.LiftTargetHeight>.005f || Vector3.Distance(body.position,entry)>.15f)
                    { Finish(false,id+": disable left lift or car unrestored"); yield break; }
                    shop.enabled=true;
                    if(!shop.TryOpenShop()) { Finish(false,id+": reopen after disable failed"); yield break; }
                    yield return WaitStation();
                    shop.PreviewWorkshopCategory(2); yield return WaitStation();
                    if(waitFailed || stations.LiftHeight<1.3f) { Finish(false,id+": lift reactivation failed"); yield break; }
                    // Disabling the shop intentionally cancels the earlier preview.
                    profile.SetPreviewLevel(15, 1);
                    if (!GlowIsCyan(UnderbodyLight())) { Finish(false, id + ": light preview after reopen failed"); yield break; }
                }
                if (category == 1 && stations.LiftHeight > .05f)
                { Finish(false, id + ": lift not lowered before dyno"); yield break; }
                if (category == 1 && !stations.DynoRestraintsVisible)
                { Finish(false, id + ": dyno restraints not visible"); yield break; }
                if (category == 1)
                {
                    var stepDyno = typeof(VehicleTuning).GetMethod("StepDynoPresentation", PrivateInstance);
                    if (stepDyno == null || shop.Dyno == null) { Finish(false, id + ": dyno API unavailable"); yield break; }
                    shop.StartDynoRun();
                    if (!shop.Dyno.IsActive) { Finish(false, id + ": dyno failed to start"); yield break; }
                    Transform[] rolling = new Transform[4];
                    foreach (Transform t in car.GetComponentsInChildren<Transform>(true))
                        if (t.gameObject.activeInHierarchy)
                            for (int w = 0; w < 4; w++)
                                if (t.name == WheelPrefixes[model] + " rolling pivot " + (w + 1)) rolling[w] = t;
                    for (int w = 0; w < 4; w++)
                        if (rolling[w] == null) { Finish(false, id + ": rolling pivot missing " + w); yield break; }
                    Vector3 lockedPosition = body.position;
                    float maxSpeed = 0f, maxPower = 0f;
                    float rollerStart = stations.RollerTravelDegrees;
                    bool[] observedRotation = new bool[4];
                    Quaternion[] lastRotation = new Quaternion[4];
                    for (int w = 0; w < 4; w++) lastRotation[w] = rolling[w].localRotation;
                    for (int i = 0; i < 80; i++)
                    {
                        stepDyno.Invoke(shop, new object[] { 1f, 4000f, .1f });
                        for (int w = 0; w < 4; w++)
                        {
                            if (Quaternion.Angle(lastRotation[w], rolling[w].localRotation) > .05f) observedRotation[w] = true;
                            lastRotation[w] = rolling[w].localRotation;
                        }
                        float rpm = shop.Dyno.EngineRpm, torque = shop.Dyno.EngineTorqueNm, ps = shop.Dyno.EnginePowerPS;
                        float expected = torque * rpm / 9549f * 1.35962f;
                        if (shop.Dyno.PeakPowerPS + .001f < ps || shop.Dyno.PeakTorqueNm + .001f < torque)
                        { Finish(false,id+": dyno peak below current value"); yield break; }
                        if (float.IsNaN(ps) || Mathf.Abs(ps - expected) > Mathf.Max(.1f, expected * .01f))
                        { Finish(false, id + ": invalid dyno PS calculation"); yield break; }
                        maxPower = Mathf.Max(maxPower, ps); maxSpeed = Mathf.Max(maxSpeed, shop.WorkshopDynoSpeed);
                    }
                    if (maxSpeed <= .01f || maxPower <= 1f || Vector3.Distance(body.position, lockedPosition) > .01f ||
                        stations.RollerTravelDegrees - rollerStart < .1f)
                    { Finish(false, id + ": dyno speed/power/body lock failed"); yield break; }
                    for (int w = 0; w < 4; w++)
                        if (!car.wheels[w].steering && !observedRotation[w])
                        { Finish(false, id + ": rear driving wheel did not rotate " + w); yield break; }
                    if (NeonWorkshop42Validation.Capture &&
                        !RenderCamera(Camera.main, "Dyno-" + id + "-Rotation1"))
                    { Finish(false, id + ": dyno camera capture failed"); yield break; }
                    for (int i = 0; i < 4; i++) stepDyno.Invoke(shop, new object[] { 1f, 4000f, .1f });
                    if (NeonWorkshop42Validation.Capture &&
                        !RenderCamera(Camera.main, "Dyno-" + id + "-Rotation2"))
                    { Finish(false, id + ": second dyno camera capture failed"); yield break; }
                    shop.SetWorkshopValidationThrottle(null);
                    shop.StopDynoRun(false);
                    for (int i = 0; i < 1200 && shop.Dyno.IsActive; i++) stepDyno.Invoke(shop, new object[] { 0f, 850f, .1f });
                    if (shop.Dyno.IsActive || shop.WorkshopDynoSpeed > .05f)
                    { Finish(false, id + ": dyno coastdown did not finish"); yield break; }
                    // A second run supplies a readable live point and retains
                    // the first curve for comparison on the monitor.
                    shop.StartDynoRun();
                    if (!shop.Dyno.IsActive || shop.Dyno.PreviousSamples.Count == 0)
                    { Finish(false, id + ": second dyno comparison run did not start"); yield break; }
                    float targetRpm = car.MaxEngineRpm * .55f;
                    for (int i = 0; i < 500 && shop.Dyno.EngineRpm < targetRpm; i++)
                        stepDyno.Invoke(shop, new object[] { .65f, 4000f, .05f });
                    if (!shop.Dyno.IsActive || shop.Dyno.EngineRpm < targetRpm || shop.Dyno.EngineTorqueNm <= 0f || shop.Dyno.EnginePowerPS <= 0f)
                    { Finish(false, id + ": second dyno run did not reach a positive-power live point"); yield break; }
                    if (NeonWorkshop42Validation.Capture)
                    {
                        if (!Overview("Monitor-" + id, new Vector3(-86.8f, 2.1f, -113.4f), new Vector3(-89.8f, 2.1f, -113.4f)))
                        { Finish(false, id + ": physical monitor rendering failed"); yield break; }
                        shop.SetWorkshopValidationThrottle(.65f);
                        yield return null;
                        yield return new WaitForEndOfFrame();
                        if (shop.Dyno.EngineTorqueNm <= 0f || shop.Dyno.EnginePowerPS <= 0f)
                        { Finish(false, id + ": live monitor point has no power"); yield break; }
                        yield return CaptureUI("Dyno-" + id + "-Monitor");
                        if (waitFailed) { Finish(false, id + ": dyno monitor screenshot failed"); yield break; }
                    }
                    shop.SetWorkshopValidationThrottle(null);
                    shop.StopDynoRun(false);
                    for (int i = 0; i < 1200 && shop.Dyno.IsActive; i++) stepDyno.Invoke(shop, new object[] { 0f, 850f, .1f });
                    if (shop.Dyno.IsActive || shop.WorkshopDynoSpeed > .05f)
                    { Finish(false, id + ": second dyno coastdown did not finish"); yield break; }
                    Debug.Log("WORKSHOP42 DYNO " + id + " maxPS=" + maxPower + " maxSpeedMps=" + maxSpeed + " (injected throttle; not a real W-key test)");
                }
                if (category == 3 && stations.PaintDoorFraction > .05f)
                { Finish(false, id + ": paint booth door not closed"); yield break; }
                if (category == 3 && stations.DynoRestraintsVisible)
                { Finish(false, id + ": dyno restraints remained visible after leaving dyno"); yield break; }
                if (NeonWorkshop42Validation.Capture)
                {
                    yield return new WaitForSecondsRealtime(1f);
                    yield return CaptureUI(id + "-" + Labels[category]);
                    if (waitFailed) { Finish(false, id + ": UI screenshot " + Labels[category]); yield break; }
                }
            }
            if (!profile.Available(10)) { Finish(false, id + ": body paint unavailable"); yield break; }
            List<MaterialSnapshot> protectedMaterials = id == "c63_coupe" ? SnapshotProtected() : null;
            int paint = model + 1;
            profile.SetPreviewLevel(10, paint);
            if (profile.GetLevel(10) != paint) { Finish(false, id + ": paint preview failed"); yield break; }
            if (protectedMaterials != null && (protectedMaterials.Count == 0 || !ProtectedUnchanged(protectedMaterials)))
            { Finish(false, id + ": protected C63 material changed or test found none"); yield break; }
            if (NeonWorkshop42Validation.Capture) {
                yield return new WaitForSecondsRealtime(.3f);
                yield return CaptureUI(id + "-Lackvorschau");
                if(waitFailed) { Finish(false,id+": paint preview image failed"); yield break; }
            }
            profile.SetPreviewLevel(16, 1);
            PowertrainMetrics preview = car.PreviewPowertrain(profile.BuildPowertrainSetup(false));
            yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            if (car.PowertrainChangePending || Mathf.Abs(car.AppliedPowertrain.PeakPowerPS - preview.PeakPowerPS) > .1f)
            { Finish(false, id + ": preview power not applied at fixed boundary"); yield break; }
            savedPaint[id] = paint; savedEngine[id] = 1;
            shop.RequestWorkshopClose(true);
            yield return WaitClose();
            if (waitFailed || Vector3.Distance(body.position, entry) > .15f || Quaternion.Angle(body.rotation, entryRotation) > 1f)
            { Finish(false, id + ": close/entry pose restore failed"); yield break; }
            if (stations.DynoRestraintsVisible) { Finish(false, id + ": restraints visible after close"); yield break; }
            if (profile.GetSavedLevel(15) != 1 || !GlowIsCyan(UnderbodyLight()))
            { Finish(false, id + ": optical light commit failed"); yield break; }
            Place(NeonTuningWorkshop.BayCenter + new Vector3(20f, .75f, 0f));
            yield return null;
        }
        // A different staged preview must be discarded on close for every model.
        foreach (string id in Ids)
        {
            if (!(bool)swap.Invoke(selection, new object[] { id, false })) { Finish(false, id + ": revisit swap failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if (profile.VehicleId != id || profile.GetLevel(10) != savedPaint[id] || profile.GetLevel(16) != savedEngine[id] ||
                profile.GetLevel(15) != 1 || !GlowIsCyan(UnderbodyLight()))
            { Finish(false, id + ": committed vehicle-specific values lost on swap"); yield break; }
            Place(NeonTuningWorkshop.BayCenter + Vector3.up * .75f);
            if (!shop.TryOpenShop()) { Finish(false, id + ": revisit open failed"); yield break; }
            profile.SetPreviewLevel(10, (savedPaint[id] % 4) + 1);
            shop.RequestWorkshopClose(false); yield return WaitClose();
            if (waitFailed || profile.GetLevel(10) != savedPaint[id]) { Finish(false, id + ": cancellation failed"); yield break; }
        }
        // Destroy the scene while a real workshop dyno session is running.
        Place(NeonTuningWorkshop.BayCenter + Vector3.up * .75f);
        if (!shop.TryOpenShop()) { Finish(false, "reload test: shop did not open"); yield break; }
        yield return WaitStation();
        if (waitFailed) { Finish(false, "reload test: opening transition timed out"); yield break; }
        shop.PreviewWorkshopCategory(1);
        yield return WaitStation();
        if (waitFailed || shop.ShopCategoryIndex != 1 || !stations.DynoRestraintsVisible)
        { Finish(false, "reload test: dyno station or restraints unavailable"); yield break; }
        shop.StartDynoRun();
        var oldDyno = shop.Dyno;
        if (oldDyno == null || !oldDyno.IsActive) { Finish(false, "reload test: dyno failed to start"); yield break; }
        var reloadStep = typeof(VehicleTuning).GetMethod("StepDynoPresentation", PrivateInstance);
        for (int i = 0; i < 20; i++) reloadStep.Invoke(shop, new object[] { 1f, 4000f, .1f });
        if (!oldDyno.IsActive) { Finish(false, "reload test: dyno stopped before scene reload"); yield break; }
        string scene = SceneManager.GetActiveScene().path;
        SceneManager.LoadScene(scene);
        yield return null; yield return null; yield return null; yield return new WaitForFixedUpdate();
        if (oldDyno.IsActive) { Finish(false, "scene reload left old dyno active"); yield break; }
        if (!Bind()) { Finish(false, "scene reload did not recreate dependencies"); yield break; }
        if (shop.ShopOpen || stations.MechanismsMoving || stations.DynoRestraintsVisible)
        { Finish(false, "scene reload left shop, station mechanisms or restraints active"); yield break; }
        foreach (string id in Ids)
        {
            if (!(bool)swap.Invoke(selection, new object[] { id, false })) { Finish(false, id + ": reload swap failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if (profile.VehicleId != id || profile.GetLevel(10) != savedPaint[id] || profile.GetLevel(16) != savedEngine[id] ||
                profile.GetLevel(15) != 1 || !GlowIsCyan(UnderbodyLight()))
            { Finish(false, id + ": values lost after scene reload"); yield break; }
        }
        ReportPerformance();
        Finish(true, "four models; positioned auto-entry, station transitions, lift, paint, power, commit/cancel and scene reload. No physical road drive or interactive input test.");
    }

    bool Bind()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        var workshop = FindFirstObjectByType<NeonTuningWorkshop>();
        stations = workshop != null ? workshop.GetComponent<NeonWorkshopStations>() : null;
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        shop = car != null ? car.GetComponent<VehicleTuning>() : null;
        profile = car != null ? car.GetComponent<NeonTuningProfile>() : null;
        selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        swap = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", PrivateInstance);
        return car != null && stations != null && stations.StationsReady && body != null && shop != null && profile != null && selection != null && swap != null;
    }
    void Place(Vector3 position)
    {
        body.isKinematic = true;
        body.position = position; body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
    }
    IEnumerator WaitStation()
    {
        waitFailed = false;
        float until = Time.realtimeSinceStartup + StepTimeout;
        yield return null;
        while ((shop.WorkshopTransitioning || stations.MechanismsMoving) && Time.realtimeSinceStartup < until) yield return null;
        waitFailed = shop.WorkshopTransitioning || stations.MechanismsMoving;
    }
    IEnumerator WaitClose()
    {
        waitFailed = false;
        float until = Time.realtimeSinceStartup + StepTimeout;
        yield return null;
        while (shop.ShopOpen && Time.realtimeSinceStartup < until) yield return null;
        waitFailed = shop.ShopOpen;
    }
    Light UnderbodyLight()
    {
        Transform fixture = car != null ? car.transform.Find("Tuning underbody light") : null;
        return fixture != null ? fixture.GetComponent<Light>() : null;
    }
    static bool GlowIsCyan(Light light)
    {
        return light != null && light.enabled && light.color == new Color(.05f, .75f, 1f);
    }
    string CheckWheelSupport(int model, int category)
    {
        Transform[] rolling = new Transform[4];
        foreach (Transform t in car.GetComponentsInChildren<Transform>(true))
            if (t.gameObject.activeInHierarchy)
                for (int w = 0; w < 4; w++)
                    if (t.name == WheelPrefixes[model] + " rolling pivot " + (w + 1))
                    {
                        if (rolling[w] != null) return "duplicate rolling pivot " + w;
                        rolling[w] = t;
                    }
        for (int w = 0; w < 4; w++)
        {
            if (rolling[w] == null || rolling[w].parent == null) return "missing rolling pivot " + w;
            float bottom = float.PositiveInfinity;
            foreach (var r in rolling[w].parent.GetComponentsInChildren<Renderer>())
                if (r.enabled && r.gameObject.activeInHierarchy) bottom = Mathf.Min(bottom, r.bounds.min.y);
            if (float.IsInfinity(bottom)) return "no visible wheel renderer " + w;
            Vector3 wheel = rolling[w].parent.position;
            if (Vector3.Distance(wheel, shop.WorkshopWheelCenter(w)) > .005f)
                return "wheel visual position mismatch " + w;
            if (category == 1)
            {
                float radius = shop.WorkshopWheelRadius(w);
                if (radius <= 0f) return "invalid wheel radius " + w;
                for (int pair = 0; pair < 2; pair++)
                {
                    Vector3 roller = stations.RollerCenter(w, pair);
                    float error = Mathf.Abs(Vector3.Distance(wheel, roller) - radius - NeonWorkshopStations.DynoRollerRadius);
                    if (error > .02f || Mathf.Abs(wheel.z - roller.z) > .01f)
                        return "wheel/roller tangent " + w + "/" + pair + " error=" + error + " lateral=" + Mathf.Abs(wheel.z - roller.z);
                }
            }
            else
            {
                float floor = NeonWorkshopStations.FloorSurfaceForCategory(category);
                if (Mathf.Abs(bottom - floor) > .015f)
                    return "visible wheel bottom " + w + "=" + bottom + " floor=" + floor;
            }
        }
        return null;
    }
    sealed class MaterialSnapshot { public Material Material; public string Property; public Color Color; }
    List<MaterialSnapshot> SnapshotProtected()
    {
        var result = new List<MaterialSnapshot>();
        foreach (var r in car.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.gameObject.activeInHierarchy) continue;
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null) continue;
                string n = (r.name + " " + m.name).ToLowerInvariant();
                if (!(n.Contains("interior") || n.Contains("tire") || n.Contains("tyre") || n.Contains("glass") || n.Contains("lights"))) continue;
                string prop = m.HasProperty("baseColorFactor") ? "baseColorFactor" : m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
                if (prop != null) result.Add(new MaterialSnapshot { Material = m, Property = prop, Color = m.GetColor(prop) });
            }
        }
        return result;
    }
    static bool ProtectedUnchanged(List<MaterialSnapshot> materials)
    {
        foreach (var s in materials) if (s.Material == null || s.Material.GetColor(s.Property) != s.Color) return false;
        return true;
    }
    IEnumerator CaptureUI(string name)
    {
        waitFailed = false;
        string path = Path.GetFullPath("Projektmaterial/Vorschauen/Werkstatt42-Endstand-UI-" + name + ".png");
        if (File.Exists(path) || Screen.width != 1920 || Screen.height != 1080) { Debug.LogError("UI capture exists or Game view not 1920x1080: " + path); waitFailed = true; yield break; }
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        yield return null;
        ScreenCapture.CaptureScreenshot(path);
        for (int frame = 0; frame < 500 && !File.Exists(path); frame++) yield return null;
        yield return null; yield return null;
        if (!Is1080(path)) { Debug.LogError("Invalid UI capture: " + path); waitFailed = true; }
        else Debug.Log("WORKSHOP42 UI SCREENSHOT " + path);
    }
    static bool Is1080(string path)
    {
        try
        {
            using (var f = File.OpenRead(path))
            {
                byte[] h = new byte[24]; if (f.Read(h, 0, h.Length) != h.Length) return false;
                byte[] signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
                for (int i = 0; i < 8; i++) if (h[i] != signature[i]) return false;
                return ((h[16] << 24) | (h[17] << 16) | (h[18] << 8) | h[19]) == 1920 &&
                       ((h[20] << 24) | (h[21] << 16) | (h[22] << 8) | h[23]) == 1080;
            }
        }
        catch (Exception ex) { Debug.LogError(ex); return false; }
    }
    static bool Overview(string name, Vector3 position, Vector3 targetPosition)
    {
        var main = Camera.main; if (main == null) return false;
        var camera = new GameObject("Workshop 4.2 overview camera").AddComponent<Camera>();
        camera.CopyFrom(main); camera.transform.position = position; camera.transform.LookAt(targetPosition);
        bool result = RenderCamera(camera, name);
        Destroy(camera.gameObject);
        return result;
    }
    static bool RenderCamera(Camera camera, string name)
    {
        if (camera == null) return false;
        string path = Path.GetFullPath("Projektmaterial/Vorschauen/Werkstatt42-Endstand-Kamera-" + name + ".png");
        if (File.Exists(path)) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var previous = RenderTexture.active; var rt = new RenderTexture(1920, 1080, 24);
        var texture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
            texture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); texture.Apply(); File.WriteAllBytes(path, texture.EncodeToPNG());
            Debug.Log("WORKSHOP42 CAMERA RENDER WITHOUT UI " + path); return true;
        }
        catch (Exception ex) { Debug.LogError(ex); return false; }
        finally { camera.targetTexture = null; RenderTexture.active = previous; Destroy(texture); rt.Release(); Destroy(rt); }
    }
    static void ReportPerformance()
    {
        FrameTimingManager.CaptureFrameTimings();
        var timings = new FrameTiming[1];
        uint count = FrameTimingManager.GetLatestTimings(1, timings);
        Debug.Log("WORKSHOP42 PERFORMANCE allocatedBytes=" + Profiler.GetTotalAllocatedMemoryLong() +
                  (count > 0 ? " cpuFrameMs=" + timings[0].cpuFrameTime + " gpuFrameMs=" + timings[0].gpuFrameTime : " CPU/GPU frame timings unavailable") +
                  "; single sample, not a benchmark");
    }
    IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(300f); if (!done) Finish(false, "validation timeout"); }
    void Finish(bool success, string detail)
    {
        if (done) return; done = true;
        Debug.Log("WORKSHOP42 " + (success ? "PASS: " : "FAIL: ") + detail);
        NeonWorkshop42Validation.Cleanup(); EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
