#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonDriveInWorkshopValidation
{
    private const string Running = "NeonDriveInWorkshopValidation.Running";
    static NeonDriveInWorkshopValidation() { EditorApplication.playModeStateChanged += Changed; }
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
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Temporary drive-in workshop test").AddComponent<NeonDriveInWorkshopValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}
public sealed class NeonDriveInWorkshopValidationRunner : MonoBehaviour
{
    private static void Place(Rigidbody body, Vector3 position)
    {
        body.position = position; body.transform.position = position; Physics.SyncTransforms();
    }
    private IEnumerator Start()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var workshop = FindFirstObjectByType<NeonTuningWorkshop>();
        var walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
        var shop = car != null ? car.GetComponent<VehicleTuning>() : null;
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        if (car == null || workshop == null || walker == null || shop == null || body == null || walker.IsOnFoot)
        { Finish(false, "scene components or seated driver missing"); yield break; }
        Time.timeScale = 1f;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.isKinematic = true;
        Place(body, new Vector3(25f, .85f, -75f));
        yield return new WaitForSeconds(1.6f);
        if (workshop.GateOpenFraction > .01f || shop.ShopOpen) { Finish(false, "gate should remain shut away from bay"); yield break; }
        Place(body, new Vector3(-3f, .85f, -75f));
        yield return new WaitForSeconds(2f);
        if (workshop.GateOpenFraction < .99f || shop.ShopOpen) { Finish(false, "gate did not open on approach"); yield break; }
        foreach (var hit in Physics.RaycastAll(new Vector3(-9f, 1.2f, -76f), Vector3.left, 9f))
            if (hit.collider.name.StartsWith("Workshop gate")) { Finish(false, "open gate blocks entrance"); yield break; }
        Place(body, new Vector3(-24f, .85f, -75f));
        yield return new WaitForSeconds(1.2f);
        if (!shop.ShopOpen || walker.IsOnFoot) { Finish(false, "stationary seated driver did not open shop automatically"); yield break; }
        var close = typeof(VehicleTuning).GetMethod("CloseShop", BindingFlags.Instance | BindingFlags.NonPublic);
        if (close == null) { Finish(false, "shop close method missing"); yield break; }
        close.Invoke(shop, new object[] { false });
        yield return new WaitForSeconds(1.3f);
        if (shop.ShopOpen || walker.IsOnFoot) { Finish(false, "shop reopened without a new visit"); yield break; }
        Place(body, new Vector3(25f, .85f, -75f));
        yield return new WaitForSeconds(1.8f);
        if (workshop.GateOpenFraction > .01f) { Finish(false, "gate did not close after leaving"); yield break; }
        Place(body, new Vector3(-24f, .85f, -75f));
        yield return new WaitForSeconds(1.3f);
        if (!shop.ShopOpen || walker.IsOnFoot) { Finish(false, "shop did not reopen after a new visit"); yield break; }
        Finish(true, "automatic gate and clear passage, seated auto-open, no repeat until exit, new visit; test positioning uses teleports, no visual or real driving test");
    }
    private static void Finish(bool pass, string reason)
    {
        Debug.Log("NEON DRIVE-IN WORKSHOP " + (pass ? "PASS: " : "FAIL: ") + reason);
        NeonDriveInWorkshopValidation.Cleanup();
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
