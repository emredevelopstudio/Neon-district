#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Play-mode integration check. Backs up all preferences it touches.
[InitializeOnLoad]
public static class NeonTuningShopValidation
{
    const string Flag = "NeonTuningShopValidation.Running";
    const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    const string Prefix = "NeonDistrict.Workshop.Profile.v1.bmw.";
    static NeonTuningShopValidation() { EditorApplication.playModeStateChanged += Changed; EditorApplication.quitting += Restore; }
    public static void Run()
    {
        Save(Active, "active", true);
        Save(Owned, "owned", true);
        for (int i = 0; i < 25; i++) Save(Prefix + i, "p" + i, false);
        SessionState.SetBool(Flag, true);
        PlayerPrefs.SetString(Active, "bmw");
        for (int i = 0; i < 25; i++) PlayerPrefs.DeleteKey(Prefix + i);
        PlayerPrefs.Save();
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    static void Save(string key, string name, bool text)
    {
        SessionState.SetBool(Flag + name + "had", PlayerPrefs.HasKey(key));
        if (text) SessionState.SetString(Flag + name, PlayerPrefs.GetString(key, ""));
        else SessionState.SetInt(Flag + name, PlayerPrefs.GetInt(key, 0));
    }
    static void RestoreOne(string key, string name, bool text)
    {
        if (!SessionState.GetBool(Flag + name + "had", false)) PlayerPrefs.DeleteKey(key);
        else if (text) PlayerPrefs.SetString(key, SessionState.GetString(Flag + name, ""));
        else PlayerPrefs.SetInt(key, SessionState.GetInt(Flag + name, 0));
    }
    public static void Restore()
    {
        if (!SessionState.GetBool(Flag, false)) return;
        RestoreOne(Active, "active", true);
        RestoreOne(Owned, "owned", true);
        for (int i = 0; i < 25; i++) RestoreOne(Prefix + i, "p" + i, false);
        PlayerPrefs.Save(); SessionState.SetBool(Flag, false);
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP tuning integration validation").AddComponent<NeonTuningShopValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonTuningShopValidationRunner : MonoBehaviour
{
    PrototypeCarController car;
    Rigidbody body;
    FieldInfo throttle, steering, braking, handbraking;
    bool driving, stop, done, exiting;
    float minX, maxSpeed, start, exitStartX, exitMaxSpeed;
    int grounded, exitGrounded;
    IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        yield return null; yield return null; yield return null; yield return new WaitForFixedUpdate();
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        throttle = typeof(PrototypeCarController).GetField("throttle", flags);
        steering = typeof(PrototypeCarController).GetField("steering", flags);
        braking = typeof(PrototypeCarController).GetField("braking", flags);
        handbraking = typeof(PrototypeCarController).GetField("handbraking", flags);
        if (body == null || throttle == null || steering == null || braking == null || handbraking == null || FindFirstObjectByType<NeonTuningWorkshop>() == null)
        { Finish(false, "vehicle, workshop, or controller missing"); yield break; }
        body.isKinematic = false; body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(-5f, .85f, -75f); body.rotation = Quaternion.Euler(0f, -90f, 0f);
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms(); body.WakeUp();
        car.EngineRunning = true; minX = body.position.x; start = Time.realtimeSinceStartup; driving = true;
        while (driving && !done) yield return null;
        if (done) yield break;
        if (grounded == 0 || maxSpeed < 1f)
        { Finish(false, "approach did not exercise grounded driving"); yield break; }
        var shop = car.GetComponent<VehicleTuning>();
        var profile = car.GetComponent<NeonTuningProfile>();
        if (shop == null || profile == null || !shop.TryOpenShop() || !shop.ShopOpen || !body.isKinematic || !profile.Available(10))
        { Finish(false, "could not open stationary shop or BMW paint unavailable at " + body.position); yield break; }
        yield return null;
        Camera cam = Camera.main;
        if (cam == null || Vector3.Distance(cam.transform.position, car.transform.position) < 2f)
        { Finish(false, "shop camera not positioned around vehicle"); yield break; }
        var paints = new Dictionary<Material, Color>();
        foreach (var renderer in car.GetComponentsInChildren<Renderer>())
            if (renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.bounds.size.sqrMagnitude > .0001f)
                foreach (var mat in renderer.sharedMaterials)
                    if (mat != null && mat.name.ToLowerInvariant().StartsWith("e92_paint") && !paints.ContainsKey(mat))
                        paints.Add(mat, PaintColor(mat));
        if (paints.Count == 0) { Finish(false, "paint material missing"); yield break; }
        profile.SetPreviewLevel(10, 1);
        yield return null;
        bool changed = false;
        foreach (var entry in paints)
        {
            Color now = PaintColor(entry.Key);
            if (now != entry.Value) changed = true;
        }
        if (!changed || PlayerPrefs.HasKey("NeonDistrict.Workshop.Profile.v1.bmw.10"))
        { Finish(false, "paint preview failed: candidates=" + paints.Count + " level=" + profile.GetLevel(10) + " prematurelySaved=" + PlayerPrefs.HasKey("NeonDistrict.Workshop.Profile.v1.bmw.10")); yield break; }
        // Ride height previews must be reversible and applied from the original spring values.
        float stockTarget = car.wheels[0].collider.suspensionSpring.targetPosition;
        profile.SetPreviewLevel(9, 2);
        float raisedTarget = car.wheels[0].collider.suspensionSpring.targetPosition;
        if (!profile.Available(9) || raisedTarget >= stockTarget || PlayerPrefs.HasKey(PrefixForRide()))
        { Finish(false, "ride height preview failed"); yield break; }
        profile.Cancel();
        if (Mathf.Abs(car.wheels[0].collider.suspensionSpring.targetPosition - stockTarget) > .001f)
        { Finish(false, "ride height cancel did not restore spring"); yield break; }
        profile.BeginPreview(); profile.SetPreviewLevel(10, 1); profile.SetPreviewLevel(9, 2);
        float initialTorque = car.motorTorque;
        profile.SetPreviewLevel(16, 1);
        if (car.motorTorque <= initialTorque) { Finish(false, "engine upgrade did not affect torque"); yield break; }
        var close = typeof(VehicleTuning).GetMethod("CloseShop", BindingFlags.NonPublic | BindingFlags.Instance);
        if (close == null) { Finish(false, "shop confirmation method missing"); yield break; }
        close.Invoke(shop, new object[] { true });
        if (shop.ShopOpen || body.isKinematic || PlayerPrefs.GetInt("NeonDistrict.Workshop.Profile.v1.bmw.10", 0) != 1 || PlayerPrefs.GetInt(PrefixForRide(), 0) != 2)
        { Finish(false, "confirmation or control restore failed"); yield break; }
        // Reverse out of the actual bay under WheelCollider power. No teleport
        // or velocity injection is used after closing the shop.
        exiting = true; stop = false; exitStartX = body.position.x;
        exitMaxSpeed = 0f; exitGrounded = 0; start = Time.realtimeSinceStartup; driving = true;
        while (driving && !done) yield return null;
        if (done) yield break;
        if (exitGrounded == 0 || exitMaxSpeed < 1f || body.position.x - exitStartX < 8f)
        { Finish(false, "no grounded post-shop drive: distance=" + (body.position.x - exitStartX) + " speed=" + exitMaxSpeed + " contacts=" + exitGrounded); yield break; }
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        yield return null; yield return null; yield return null; yield return null;
        car = FindFirstObjectByType<PrototypeCarController>();
        profile = car != null ? car.GetComponent<NeonTuningProfile>() : null;
        if (profile == null || profile.VehicleId != "bmw" || profile.GetLevel(10) != 1 || profile.GetLevel(9) != 2 || profile.GetLevel(16) != 1 || !profile.Available(10))
        { Finish(false, "profile or paint unavailable after scene reload"); yield break; }
        bool reloadedBlue = false;
        foreach (var renderer in car.GetComponentsInChildren<Renderer>())
            if (renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.bounds.size.sqrMagnitude > .0001f)
                foreach (var mat in renderer.sharedMaterials)
                    if (mat != null && mat.name.ToLowerInvariant().StartsWith("e92_paint")) {
                        Color c = PaintColor(mat);
                        if (c.b > c.r + .2f && c.b > c.g + .2f) reloadedBlue = true;
                    }
        if (!reloadedBlue) { Finish(false, "saved paint is not visible on active BMW materials after reload"); yield break; }
        var reloadPaint = new Dictionary<Material, Color>();
        foreach (var renderer in car.GetComponentsInChildren<Renderer>())
            if (renderer.enabled && renderer.gameObject.activeInHierarchy)
                foreach (var mat in renderer.sharedMaterials)
                    if (mat != null && mat.name.ToLowerInvariant().StartsWith("e92_paint") && !reloadPaint.ContainsKey(mat))
                        reloadPaint.Add(mat, PaintColor(mat));
        profile.BeginPreview(); profile.SetPreviewLevel(10, 2); profile.Cancel();
        if (profile.GetLevel(10) != 1 || PlayerPrefs.GetInt("NeonDistrict.Workshop.Profile.v1.bmw.10", 0) != 1)
        { Finish(false, "cancel changed saved profile"); yield break; }
        foreach (var entry in reloadPaint)
            if (PaintColor(entry.Key) != entry.Value)
            { Finish(false, "cancel did not restore paint material"); yield break; }
        Finish(true, "road setup teleport; real WheelCollider drive to bay (injected throttle), stopped and opened via API; camera, paint preview, torque, commit, grounded reverse drive out, reload and cancel verified; no keyboard or visual inspection");
    }
    private static string PrefixForRide() => NeonTuningProfile.LevelKey("bmw", NeonTuningProfile.RideHeightCategory);
    void LateUpdate()
    {
        if (!driving || done) return;
        if (exiting)
        {
            exitMaxSpeed = Mathf.Max(exitMaxSpeed, car.SpeedKmh);
            bool regulate = car.SpeedKmh > 8f;
            throttle.SetValue(car, regulate ? 0f : -.22f); steering.SetValue(car, 0f);
            braking.SetValue(car, regulate); handbraking.SetValue(car, false);
            if (body.position.x - exitStartX >= 9f) driving = false;
            else if (body.position.y < -2f || Time.realtimeSinceStartup - start > 35f)
                Finish(false, "exit drive failed: position=" + body.position + " speed=" + car.SpeedKmh + " contacts=" + exitGrounded);
            return;
        }
        minX = Mathf.Min(minX, body.position.x); maxSpeed = Mathf.Max(maxSpeed, car.SpeedKmh);
        if (body.position.x < -21f) stop = true;
        bool regulateSpeed = car.SpeedKmh > 8f;
        throttle.SetValue(car, stop || regulateSpeed ? 0f : .12f); steering.SetValue(car, 0f);
        braking.SetValue(car, stop || regulateSpeed); handbraking.SetValue(car, false);
        if (stop && car.SpeedKmh < 2f && NeonTuningWorkshop.IsAtEntrance(body.position)) driving = false;
        else if (body.position.x < -29f || body.position.y < -2f || Time.realtimeSinceStartup - start > 30f)
            Finish(false, "drive failed: position=" + body.position + " speed=" + car.SpeedKmh + " minX=" + minX + " maxSpeed=" + maxSpeed + " grounded=" + grounded);
    }
    void FixedUpdate()
    {
        if (!driving || car == null || car.wheels == null) return;
        foreach (var wheel in car.wheels) if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) {
            if (exiting) exitGrounded++; else grounded++;
            break;
        }
    }
    static Color PaintColor(Material material)
    {
        if (material.HasProperty("baseColorFactor")) return material.GetColor("baseColorFactor");
        if (material.HasProperty("_BaseColor")) return material.GetColor("_BaseColor");
        if (material.HasProperty("_Color")) return material.GetColor("_Color");
        return Color.clear;
    }
    void Finish(bool pass, string detail)
    {
        if (done) return;
        done = true; driving = false; NeonTuningShopValidation.Restore();
        Debug.Log("NEON TUNING SHOP " + (pass ? "PASS: " : "FAIL: ") + detail + "; grounded=" + grounded + "; maxSpeed=" + maxSpeed.ToString("F1"));
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
