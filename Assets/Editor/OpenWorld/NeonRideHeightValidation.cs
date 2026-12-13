#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRideHeightValidation
{
    private const string Running = "NeonRideHeightValidation.Running";
    static NeonRideHeightValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void RunPreview() { SessionState.SetBool("NeonRideHeightValidation.PreviewOnly", true); Run(); }
    public static void RunMultiPreview() { SessionState.SetBool("NeonRideHeightValidation.MultiPreview", true); Run(); }
    public static void RunStats() { SessionState.SetBool("NeonRideHeightValidation.StatsOnly", true); SessionState.SetBool("NeonRideHeightValidation.PreviewOnly", true); Run(); }
    public static void RunFleetDefaults()
    {
        SessionState.SetBool("NeonRideHeightValidation.FleetDefaults", true);
        Run();
    }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Ride height test").AddComponent<NeonRideHeightValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool("NeonRideHeightValidation.PreviewOnly", false);
        SessionState.SetBool("NeonRideHeightValidation.MultiPreview", false);
        SessionState.SetBool("NeonRideHeightValidation.StatsOnly", false);
        SessionState.SetBool("NeonRideHeightValidation.FleetDefaults", false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}
public sealed class NeonRideHeightValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var profile = car != null ? car.GetComponent<NeonTuningProfile>() : null;
        if (profile == null || car.wheels == null || car.wheels.Length != 4 || !profile.Available(9)) { Finish(false, "profile or wheels unavailable"); yield break; }
        var body = car.GetComponent<Rigidbody>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        var swap = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", BindingFlags.Instance | BindingFlags.NonPublic);
        if (body == null || selection == null || swap == null) { Finish(false, "vehicle selection unavailable"); yield break; }
        if (SessionState.GetBool("NeonRideHeightValidation.FleetDefaults", false))
        {
            yield return TestFleetDefaults(car, body, profile, selection, swap);
            yield break;
        }
        if (SessionState.GetBool("NeonRideHeightValidation.MultiPreview", false))
        {
            yield return StartCoroutine(TestMultiPreview(car, body, profile, selection, swap));
            yield break;
        }
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Temporary ride height test floor";
        floor.transform.position = new Vector3(150f, 99.75f, 150f);
        floor.transform.localScale = new Vector3(30f, .5f, 30f);
        Time.timeScale = 1f;
        car.enabled = false;
        string[] ids = SessionState.GetBool("NeonRideHeightValidation.PreviewOnly", false) ? new string[0] : new[] { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
        foreach (string id in ids)
        {
            if (!(bool)swap.Invoke(selection, new object[] { id, false })) { Finish(false, id + " model selection failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if (profile.VehicleId != id) { Finish(false, id + " profile not loaded"); yield break; }
            profile.BeginPreview(); profile.SetPreviewLevel(9, 0); profile.Commit();
            float baselineTarget = car.wheels[0].collider.suspensionSpring.targetPosition;
            profile.BeginPreview(); profile.SetPreviewLevel(9, 2);
            if (car.wheels[0].collider.suspensionSpring.targetPosition <= baselineTarget) { Finish(false, id + " preview failed"); yield break; }
            profile.Cancel();
            if (Mathf.Abs(car.wheels[0].collider.suspensionSpring.targetPosition - baselineTarget) > .001f) { Finish(false, id + " cancel failed"); yield break; }
            body.isKinematic = false; body.useGravity = true;
            body.position = new Vector3(150f, 101f, 150f); body.rotation = Quaternion.identity;
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms(); body.WakeUp();
            yield return new WaitForSeconds(4f);
            int contacts = 0; foreach (var w in car.wheels) if (w.collider.GetGroundHit(out _)) contacts++;
            float stockHeight = body.position.y;
            if (contacts < 4) { Finish(false, id + " stock contacts=" + contacts); yield break; }
            profile.BeginPreview(); profile.SetPreviewLevel(9, 3); profile.Commit(); body.WakeUp();
            yield return new WaitForSeconds(4f);
            contacts = 0; foreach (var w in car.wheels) if (w.collider.GetGroundHit(out _)) contacts++;
            float drop = stockHeight - body.position.y;
            if (contacts < 4 || drop < .015f || drop > .12f) { Finish(false, id + " measured drop=" + drop + " contacts=" + contacts); yield break; }
            typeof(NeonTuningProfile).GetMethod("LoadVehicle", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(profile, null);
            if (profile.GetLevel(9) != 3) { Finish(false, id + " saved setting not reloaded"); yield break; }
            Debug.Log("RIDE HEIGHT VEHICLE PASS " + id + " drop=" + drop.ToString("F3") + " m; contacts=" + contacts);
        }
        // Capture the actual IMGUI shop at the real workshop bay.
        if (!(bool)swap.Invoke(selection, new object[] { "bmw", false })) { Finish(false, "restore BMW failed"); yield break; }
        yield return null; yield return null;
        profile.BeginPreview();
        profile.SetPreviewLevel(NeonTuningProfile.RideHeightCategory, 0);
        profile.Commit();
        car.enabled = true;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = NeonTuningWorkshop.BayCenter + new Vector3(0f, .75f, 0f); body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        var shop = car.GetComponent<VehicleTuning>();
        if (shop == null || !shop.TryOpenShop()) { Finish(false, "shop could not open for UI preview"); yield break; }
        float stockPS = car.SimulatedPeakPowerPS(true), beforePS = car.SimulatedPeakPowerPS(false);
        if (stockPS < 100f || Mathf.Abs(beforePS / stockPS - 1f) > .01f) { Finish(false, "unexpected baseline power " + stockPS + "/" + beforePS); yield break; }
        profile.SetPreviewLevel(16, 1);
        PowertrainMetrics expectedPreview = car.PreviewPowertrain(profile.BuildPowertrainSetup(false));
        yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
        float previewPS = car.SimulatedPeakPowerPS(false);
        if (Mathf.Abs(previewPS - expectedPreview.PeakPowerPS) > expectedPreview.PeakPowerPS * .01f) { Finish(false, "preview power incorrect " + beforePS + "/" + previewPS); yield break; }
        typeof(VehicleTuning).GetMethod("SetComparison", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(shop, new object[] { true });
        yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
        if (Mathf.Abs(car.SimulatedPeakPowerPS(false) - beforePS) > .1f) { Finish(false, "comparison power incorrect"); yield break; }
        typeof(VehicleTuning).GetMethod("SetComparison", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(shop, new object[] { false });
        yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
        if (Mathf.Abs(car.SimulatedPeakPowerPS(false) - previewPS) > .1f) { Finish(false, "preview restoration incorrect"); yield break; }
        Debug.Log("TUNING POWER PASS stock=" + stockPS.ToString("F1") + " PS preview=" + previewPS.ToString("F1") + " PS; comparison and restoration verified");
        var pivot = car.transform.Find("BMW steering pivot 1");
        if (pivot == null) { Finish(false, "ride preview wheel missing"); yield break; }
        Vector3 baseBody = body.position, baseWheel = pivot.position;
        profile.SetPreviewLevel(9, 3);
        yield return null; yield return null;
        if (Mathf.Abs((baseBody.y - body.position.y) - .06f) > .003f || Vector3.Distance(baseWheel, pivot.position) > .01f)
        { Finish(false, "ride preview body/wheel alignment failed"); yield break; }
        typeof(VehicleTuning).GetMethod("SetComparison", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(shop, new object[] { true });
        yield return null; yield return null;
        if (Vector3.Distance(baseBody, body.position) > .003f) { Finish(false, "ride preview compare failed"); yield break; }
        typeof(VehicleTuning).GetMethod("SetComparison", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(shop, new object[] { false });
        yield return null; yield return null;
        if (Mathf.Abs((baseBody.y - body.position.y) - .06f) > .003f) { Finish(false, "ride preview restore failed"); yield break; }
        Debug.Log("TUNING RIDE PREVIEW PASS 6 cm body, fixed wheel, comparison and restore");
        if (SessionState.GetBool("NeonRideHeightValidation.StatsOnly", false))
        {
            typeof(VehicleTuning).GetMethod("CloseShop", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(shop, new object[] { false });
            if (Vector3.Distance(baseBody, body.position) > .003f) { Finish(false, "shop close did not restore body position"); yield break; }
            Finish(true, "shop opened, power and ride preview, compare, cancel and restoration tested; no visual assessment"); yield break;
        }
        typeof(VehicleTuning).GetMethod("SelectCategory", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(shop, new object[] { 9 });
        yield return new WaitForSecondsRealtime(2f);
        string path = System.IO.Path.GetFullPath("Projektmaterial/Vorschauen/Tuningwerkstatt-Tieferlegung-Pruefung.png");
        if (System.IO.File.Exists(path)) { Finish(false, "preview path already exists"); yield break; }
        ScreenCapture.CaptureScreenshot(path);
        for (int i = 0; i < 500 && !System.IO.File.Exists(path); i++) yield return null;
        if (!System.IO.File.Exists(path)) { Finish(false, "UI screenshot unavailable in batch mode"); yield break; }
        Debug.Log("TUNING UI SCREENSHOT " + path);
        Finish(true, "all four cars, level 3 measured, cancel and profile reload; UI capture saved; no road driving test");
    }

    private static IEnumerator TestFleetDefaults(PrototypeCarController car, Rigidbody body, NeonTuningProfile profile,
        VillaVehicleSelection selection, MethodInfo swap)
    {
        const int height = NeonTuningProfile.RideHeightCategory;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(150f, 99.75f, 150f);
        floor.transform.localScale = new Vector3(30f, .5f, 60f);
        Time.timeScale = 2f;
        car.enabled = false;
        foreach (string id in GarageVehicleCollection.StandardFleetIds)
        {
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1." + id + ".9", 0);
            if (!(bool)swap.Invoke(selection, new object[] { id, false }))
            { Finish(false, id + " model unavailable"); yield break; }
            yield return null;
            yield return null;
            if (profile.VehicleId != id || profile.OptionName(height) != "−8 cm")
            { Finish(false, id + " missing the 8 cm default"); yield break; }
            body.isKinematic = false;
            body.useGravity = true;
            body.position = new Vector3(150f, 100.85f, 150f);
            body.rotation = Quaternion.identity;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            body.WakeUp();
            yield return new WaitForSeconds(1.8f);
            float defaultY = body.position.y;
            if (!AllWheelsGrounded(car))
            { Finish(false, id + " lost wheel contact at the default height"); yield break; }

            profile.BeginPreview();
            profile.SetPreviewLevel(height, 0);
            body.WakeUp();
            yield return new WaitForSeconds(1.8f);
            float raise = body.position.y - defaultY;
            if (Mathf.Abs(raise - .08f) > .012f || !AllWheelsGrounded(car))
            { Finish(false, id + " raising measured " + raise.ToString("F3") + " m"); yield break; }

            profile.SetPreviewLevel(height, NeonTuningProfile.MaxRideHeightLevel);
            body.WakeUp();
            yield return new WaitForSeconds(1.8f);
            float lower = defaultY - body.position.y;
            if (Mathf.Abs(lower - .02f) > .012f || !AllWheelsGrounded(car))
            { Finish(false, id + " lowering measured " + lower.ToString("F3") + " m"); yield break; }
            profile.Commit();
            if (NeonTuningProfile.ReadSavedLevels(id)[height] != NeonTuningProfile.MaxRideHeightLevel)
            { Finish(false, id + " adjustment was not saved"); yield break; }

            profile.BeginPreview();
            profile.SetPreviewLevel(height, NeonTuningProfile.DefaultRideHeightLevel);
            profile.Commit();
            body.WakeUp();
            yield return new WaitForSeconds(1.8f);
            body.linearVelocity = Vector3.forward * 8f;
            yield return new WaitForSeconds(.45f);
            if (!AllWheelsGrounded(car) || Mathf.Abs(body.position.y - defaultY) > .025f)
            { Finish(false, id + " default height was unstable while rolling"); yield break; }
            Debug.Log("RIDE HEIGHT DEFAULT PASS " + id + " raised=" + raise.ToString("F3") +
                "m lowered=" + lower.ToString("F3") + "m; four wheel contacts while rolling");
        }
        Finish(true, GarageVehicleCollection.StandardFleetIds.Count + " vehicles at the workshop default, both adjustments, and saved levels");
    }

    private static bool AllWheelsGrounded(PrototypeCarController car)
    {
        foreach (var wheel in car.wheels)
            if (!wheel.collider.GetGroundHit(out _)) return false;
        return true;
    }

    private IEnumerator TestMultiPreview(PrototypeCarController car, Rigidbody body, NeonTuningProfile profile, VillaVehicleSelection selection, MethodInfo swap)
    {
        string[] ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
        string[] prefixes = { "BMW", "C63", "F82", "G82" };
        var close = typeof(VehicleTuning).GetMethod("CloseShop", BindingFlags.Instance | BindingFlags.NonPublic);
        var compare = typeof(VehicleTuning).GetMethod("SetComparison", BindingFlags.Instance | BindingFlags.NonPublic);
        if (close == null || compare == null) { Finish(false, "shop methods unavailable"); yield break; }
        Time.timeScale = 1f;
        for (int n = 0; n < ids.Length; n++)
        {
            body.isKinematic = false; body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            if (!(bool)swap.Invoke(selection, new object[] { ids[n], false })) { Finish(false, ids[n] + " swap failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if (profile.VehicleId != ids[n]) { Finish(false, ids[n] + " profile mismatch"); yield break; }
            profile.BeginPreview(); profile.SetPreviewLevel(9, 0); profile.Commit();
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            body.position = NeonTuningWorkshop.BayCenter + new Vector3(0f, .75f, 0f); body.rotation = Quaternion.identity;
            body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
            car.enabled = true;
            var shop = car.GetComponent<VehicleTuning>();
            if (shop == null || !shop.TryOpenShop()) { Finish(false, ids[n] + " shop failed"); yield break; }
            var pivots = new Transform[4]; var baseWheels = new Vector3[4];
            foreach (var part in car.GetComponentsInChildren<Transform>(true))
                for (int j = 0; j < 4; j++)
                    if (part.gameObject.activeInHierarchy && part.name == prefixes[n] + " steering pivot " + (j + 1))
                    { if (pivots[j] != null) { Finish(false, ids[n] + " duplicate wheel pivot"); yield break; } pivots[j] = part; }
            for (int j = 0; j < 4; j++) { if (pivots[j] == null) { Finish(false, ids[n] + " wheel pivot missing " + j); yield break; } baseWheels[j] = pivots[j].position; }
            Vector3 start = body.position;
            profile.SetPreviewLevel(9, 3); yield return null; yield return null;
            if (Mathf.Abs((start.y - body.position.y) - .06f) > .003f) { Finish(false, ids[n] + " incorrect preview body displacement"); yield break; }
            for (int j = 0; j < 4; j++) if (Vector3.Distance(baseWheels[j], pivots[j].position) > .01f) { Finish(false, ids[n] + " wheel moved " + j); yield break; }
            compare.Invoke(shop, new object[] { true }); yield return null; yield return null;
            if (Vector3.Distance(start, body.position) > .003f) { Finish(false, ids[n] + " compare did not restore"); yield break; }
            compare.Invoke(shop, new object[] { false }); yield return null; yield return null;
            if (Mathf.Abs((start.y - body.position.y) - .06f) > .003f) { Finish(false, ids[n] + " comparison preview restore failed"); yield break; }
            close.Invoke(shop, new object[] { false });
            if (Vector3.Distance(start, body.position) > .003f || profile.GetLevel(9) != 0) { Finish(false, ids[n] + " cancellation failed"); yield break; }
            Debug.Log("RIDE HEIGHT LIVE PREVIEW PASS " + ids[n] + " body=0.060 m, four fixed wheels, compare and cancel");
        }
        Finish(true, "all four vehicle live previews, four wheel pivots, comparison and cancel; no visual review");
    }
    private static void Finish(bool passed, string reason)
    {
        Debug.Log("NEON RIDE HEIGHT " + (passed ? "PASS: " : "FAIL: ") + reason);
        NeonRideHeightValidation.Cleanup();
        EditorApplication.Exit(passed ? 0 : 1);
    }
}
#endif
