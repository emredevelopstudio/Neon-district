#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Interactive test: key input must arrive from the real Editor Game view.
// The test never injects key events or validation throttle.
[InitializeOnLoad]
public static class NeonWorkshop43NativeInputValidation
{
    const string Running = "NeonWorkshop43NativeInput.Running";
    const string Once = "NeonWorkshop43NativeInput.Once";
    static NeonWorkshop43NativeInputValidation()
    {
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.quitting += Cleanup;
        if (Environment.GetCommandLineArgs().Contains("-neon-workshop43-key-test") && !SessionState.GetBool(Once, false))
        {
            SessionState.SetBool(Once, true);
            EditorApplication.delayCall += Run;
        }
    }
    [MenuItem("Neon District/QA/Werkstatt 4.3 native W Eingabepruefung")]
    public static void RunFromMenu() { if (!EditorApplication.isPlaying) Run(); }
    static void Run()
    {
        if (SessionState.GetBool(Running, false)) Cleanup();
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
        { Debug.LogError("WORKSHOP43 NATIVE FAIL: another isolated test is active"); return; }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        try
        {
            typeof(NeonWorkshop40Validation).GetMethod("SetGameViewResolution", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Workshop 4.3 native W validation").AddComponent<NeonWorkshop43NativeInputRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        if (!SessionState.GetBool(Running, false)) return;
        try { typeof(NeonWorkshop40Validation).GetMethod("RestoreGameViewResolution", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null); }
        catch (Exception ex) { Debug.LogError("WORKSHOP43 NATIVE Game view cleanup: " + ex); }
        finally
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
    }
}

[DefaultExecutionOrder(32700)]
public sealed class NeonWorkshop43NativeInputRunner : MonoBehaviour
{
    static readonly string[] Ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    bool done, oldRunInBackground;
    EditorWindow nativeView;

    IEnumerator Start()
    {
        oldRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        var gameType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        if (gameType == null) { Finish(false, "Game view type missing"); yield break; }
        nativeView = (EditorWindow)ScriptableObject.CreateInstance(gameType);
        nativeView.titleContent = new GUIContent("Neon Werkstatt 4.3 W-Test");
        nativeView.position = new Rect(100, 70, 1280, 760);
        nativeView.ShowUtility(); nativeView.Focus();
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car = FindAnyObjectByType<PrototypeCarController>();
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        var shop = car != null ? car.GetComponent<VehicleTuning>() : null;
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var profile = car != null ? car.GetComponent<NeonTuningProfile>() : null;
        var swap = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", BindingFlags.NonPublic | BindingFlags.Instance);
        if (car == null || body == null || shop == null || selection == null || profile == null || swap == null)
        { Finish(false, "vehicle, profile, tuning or selection missing"); yield break; }
        foreach (string id in Ids)
        {
            if (!(bool)swap.Invoke(selection, new object[] { id, false })) { Finish(false, id + ": swap failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if (profile.VehicleId != id) { Finish(false, id + ": wrong active profile"); yield break; }
            body.isKinematic = true; body.position = NeonTuningWorkshop.BayCenter + Vector3.up * .75f;
            body.rotation = Quaternion.identity; body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
            GameObject originalVehicle = car.gameObject;
            if (!shop.TryOpenShop()) { Finish(false, id + ": open failed"); yield break; }
            float deadline = Time.realtimeSinceStartup + 25f;
            while (shop.WorkshopTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
            if (shop.WorkshopTransitioning) { Finish(false, id + ": initial transition timeout"); yield break; }
            foreach (int category in new[] { 0, 1, 2 })
            {
                shop.PreviewWorkshopCategory(category);
                yield return null;
                deadline = Time.realtimeSinceStartup + 25f;
                while (shop.WorkshopTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
                if (shop.WorkshopTransitioning || shop.ShopCategoryIndex != category || shop.WorkshopStationIndex != 0 || car.gameObject != originalVehicle)
                { Finish(false, id + ": showroom category " + category + " failed"); yield break; }
            }
            shop.PreviewWorkshopCategory(1);
            yield return null;
            deadline = Time.realtimeSinceStartup + 25f;
            while (shop.WorkshopTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
            if (shop.WorkshopTransitioning || shop.WorkshopStationIndex != 0) { Finish(false, id + ": performance showroom unavailable"); yield break; }
            shop.StartDynoRun();
            deadline = Time.realtimeSinceStartup + 30f;
            while ((shop.WorkshopTransitioning || shop.WorkshopStationIndex != 1 || shop.Dyno == null || !shop.Dyno.IsActive) && Time.realtimeSinceStartup < deadline) yield return null;
            if (shop.WorkshopTransitioning || shop.WorkshopStationIndex != 1 || shop.Dyno == null || !shop.Dyno.IsActive || car.gameObject != originalVehicle)
            { Finish(false, id + ": async dyno start failed"); yield break; }
            Transform rolling = null;
            foreach (var t in car.GetComponentsInChildren<Transform>(true))
                if (t.gameObject.activeInHierarchy && t.name.EndsWith("rolling pivot 3")) { rolling = t; break; }
            if (rolling == null) { Finish(false, id + ": rear rolling pivot missing"); yield break; }
            nativeView.Focus();
            Quaternion before = rolling.localRotation;
            Debug.Log("WORKSHOP43 NATIVE READY FOR W " + id);
            bool nativeKey = false, moved = false;
            float maximumPower = 0f, maximumSpeed = 0f;
            deadline = Time.realtimeSinceStartup + 180f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (Input.GetKey(KeyCode.W)) nativeKey = true;
                moved |= Quaternion.Angle(before, rolling.localRotation) > .1f;
                maximumPower = Mathf.Max(maximumPower, shop.Dyno.EnginePowerPS);
                maximumSpeed = Mathf.Max(maximumSpeed, shop.WorkshopDynoSpeed);
                if (nativeKey && moved && maximumPower > .5f && maximumSpeed > .01f) break;
                yield return null;
            }
            if (!nativeKey || !moved || maximumPower <= .5f || maximumSpeed <= .01f)
            { Finish(false, id + ": nativeKey=" + nativeKey + " wheel=" + moved + " PS=" + maximumPower + " speed=" + maximumSpeed); yield break; }
            Debug.Log("WORKSHOP43 NATIVE PASS " + id + " actual W observed; wheel motion; peakPS=" + maximumPower + " speed=" + maximumSpeed);
            shop.StopDynoRun(false);
            deadline = Time.realtimeSinceStartup + 40f;
            while ((shop.Dyno.IsActive || shop.WorkshopTransitioning || shop.WorkshopStationIndex != 0) && Time.realtimeSinceStartup < deadline) yield return null;
            if (shop.Dyno.IsActive || shop.WorkshopTransitioning || shop.WorkshopStationIndex != 0 || car.gameObject != originalVehicle)
            { Finish(false, id + ": dyno coastdown or return to showroom timed out"); yield break; }
            shop.RequestWorkshopClose(false);
            deadline = Time.realtimeSinceStartup + 25f;
            while (shop.ShopOpen && Time.realtimeSinceStartup < deadline) yield return null;
            if (shop.ShopOpen) { Finish(false, id + ": close timeout"); yield break; }
        }
        Finish(true, "native W, dyno power and rear-wheel movement for four vehicles; navigation and start/stop invoked by API");
    }
    void Finish(bool pass, string reason)
    {
        if (done) return;
        done = true;
        Application.runInBackground = oldRunInBackground;
        if (nativeView != null) nativeView.Close();
        Debug.Log("WORKSHOP43 NATIVE " + (pass ? "PASS: " : "FAIL: ") + reason);
        NeonWorkshop43NativeInputValidation.Cleanup();
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
