#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Existing scene, volatile Editor preferences. This exercises actual physics
// contacts and CharacterController movement, but injects actions through APIs;
// it does not claim physical keyboard or visual verification.
[InitializeOnLoad]
public static class NeonWorkshopWalkValidation
{
    private const string Running = "NeonWorkshopWalkValidation.Running";
    static NeonWorkshopWalkValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            foreach (Type type in typeof(NeonWorkshopWalkValidation).Assembly.GetTypes())
            {
                if (type == typeof(NeonWorkshopWalkValidation) || !Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
                foreach (string name in new[] { "Flag", "Running", "RunningKey" })
                {
                    var field = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (field != null && field.IsLiteral && field.FieldType == typeof(string) &&
                        SessionState.GetBool((string)field.GetRawConstantValue(), false))
                        throw new InvalidOperationException("Another validation is pending: " + type.Name);
                }
            }
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved open scene");
            foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
            {
                string normalized = path.Replace('\\', '/');
                if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
                string source = File.ReadAllText(path);
                if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
                if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
                throw new InvalidOperationException("Unisolated runtime preference use: " + path);
            }
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Running, true);
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
            Debug.LogError("WORKSHOP WALK NOT RUN: " + ex.Message);
            EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Workshop walk validation (temporary)").AddComponent<NeonWorkshopWalkValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
    }
}

public sealed class NeonWorkshopWalkValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private bool done;
    private float started;
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private IEnumerator Start()
    {
        started = Time.realtimeSinceStartup;
        IEnumerator test = RunTest();
        while (true)
        {
            bool next;
            try { next = test.MoveNext(); }
            catch (Exception ex) { Finish(false, ex.ToString()); yield break; }
            if (!next) yield break;
            yield return test.Current;
        }
    }
    private IEnumerator RunTest()
    {
        yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        var shop = car != null ? car.GetComponent<VehicleTuning>() : null;
        var profile = car != null ? car.GetComponent<NeonTuningProfile>() : null;
        var workshop = FindFirstObjectByType<NeonTuningWorkshop>();
        Check(car != null && walker != null && body != null && shop != null && profile != null && workshop != null,
            "scene car, walker, tuning profile or workshop missing");
        Check(!walker.IsOnFoot && !shop.ShopOpen, "test requires seated driver");
        // Position once as test setup, then allow actual suspension to settle.
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = new Vector3(-24f, .9f, -75f);
        body.rotation = Quaternion.Euler(0f, -90f, 0f);
        Physics.SyncTransforms();
        yield return new WaitForSeconds(2f);
        // Stopping in the bay can automatically open the seated workshop.
        // Close that visit before exercising the normal on-foot entry path;
        // otherwise reflection would bypass the game's no-exit-while-open guard.
        var close = typeof(VehicleTuning).GetMethod("CloseShop", Private);
        Check(close != null, "shop close method missing");
        if (shop.ShopOpen)
        {
            close.Invoke(shop, new object[] { false });
            yield return new WaitForFixedUpdate();
        }
        Check(!shop.ShopOpen && !body.isKinematic && car.SpeedKmh < 3f,
            "shop did not close or vehicle was not stationary and dynamic before exit");
        Check(NeonTuningWorkshop.IsAtEntrance(body.position) && car.SpeedKmh < 3f, "vehicle did not settle in real bay");
        bool grounded = false;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) grounded = true;
        Check(grounded, "no grounded vehicle wheel in bay");
        var exit = typeof(GarageFirstPerson).GetMethod("ExitCar", Private);
        Check(exit != null, "exit method missing");
        exit.Invoke(walker, null);
        Check(walker.IsOnFoot && !car.enabled && walker.PlayerTransform != null, "could not exit parked car");
        var capsule = walker.PlayerTransform.GetComponent<CharacterController>();
        Check(capsule != null, "pedestrian controller unavailable");
        // Walk through collision geometry; this does not teleport the person.
        IEnumerator walk = Walk(capsule, new Vector2(-29f, -73f));
        while (walk.MoveNext()) yield return walk.Current;
        walk = Walk(capsule, new Vector2(-31f, -68f));
        while (walk.MoveNext()) yield return walk.Current;
        Check(NeonTuningWorkshop.IsAtWorkBench(walker.PlayerTransform.position), "workbench not reached");
        Check(shop.TryOpenShop() && shop.ShopOpen && walker.IsOnFoot && walker.VehicleMenuOpen,
            "shop did not open at workbench");
        int original = profile.GetLevel(16);
        int preview = original == 0 ? 1 : 0;
        string key = "NeonDistrict.Workshop.Profile.v1." + profile.VehicleId + ".16";
        bool hadSaved = NeonEditorTestPlayerPrefs.HasKey(key);
        int saved = NeonEditorTestPlayerPrefs.GetInt(key, 0);
        profile.SetPreviewLevel(16, preview);
        Check(profile.GetLevel(16) == preview, "available engine preview did not change");
        close.Invoke(shop, new object[] { false });
        Check(!shop.ShopOpen && walker.IsOnFoot && !walker.VehicleMenuOpen && profile.GetLevel(16) == original &&
            NeonEditorTestPlayerPrefs.HasKey(key) == hadSaved && NeonEditorTestPlayerPrefs.GetInt(key, 0) == saved,
            "cancel did not restore preview or changed persisted state");
        walk = Walk(capsule, new Vector2(-29f, -73f));
        while (walk.MoveNext()) yield return walk.Current;
        walk = Walk(capsule, new Vector2(-26f, -73f));
        while (walk.MoveNext()) yield return walk.Current;
        Check(walker.TryEnterNearbyVehicle() && !walker.IsOnFoot && car.enabled, "could not return to parked car");
        Finish(true, "existing bay and wheel contacts; API exit, CharacterController walk to workbench, preview/cancel with isolated preferences, walk back and API entry. No physical E/F keys, visual or audio verification");
    }
    private IEnumerator Walk(CharacterController capsule, Vector2 target)
    {
        while (true)
        {
            if (Time.realtimeSinceStartup - started > 60f) throw new InvalidOperationException("pedestrian route timed out");
            Vector3 p = capsule.transform.position;
            Vector2 delta = target - new Vector2(p.x, p.z);
            if (delta.magnitude <= .20f) yield break;
            Vector2 step = Vector2.ClampMagnitude(delta, Mathf.Min(.12f, 3f * Time.deltaTime));
            capsule.Move(new Vector3(step.x, -.03f, step.y));
            yield return null;
        }
    }
    private void Finish(bool pass, string detail)
    {
        if (done) return;
        done = true;
        if (pass) Debug.Log("WORKSHOP WALK PASS: " + detail);
        else Debug.LogError("WORKSHOP WALK FAIL: " + detail);
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
