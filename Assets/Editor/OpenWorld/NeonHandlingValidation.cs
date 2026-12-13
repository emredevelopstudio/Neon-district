#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Real open-world colliders and WheelColliders, scripted controls; this does
// not claim visual handling quality, keyboard coverage, or road testing.
[InitializeOnLoad]
public static class NeonHandlingValidation
{
    private const string Running = "NeonHandlingValidation.Running";
    static NeonHandlingValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        foreach (Type type in typeof(NeonHandlingValidation).Assembly.GetTypes())
        {
            if (type == typeof(NeonHandlingValidation) || !Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
            foreach (string name in new[] { "Flag", "Running", "RunningKey" })
            {
                var field = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null && field.IsLiteral && field.FieldType == typeof(string) && SessionState.GetBool((string)field.GetRawConstantValue(), false))
                { Debug.LogError("HANDLING NOT RUN: another validation is pending: " + type.Name); EditorApplication.Exit(1); return; }
            }
        }
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source = File.ReadAllText(path);
            if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
            if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
            Debug.LogError("HANDLING NOT RUN: unisolated storage in " + path); EditorApplication.Exit(1); return;
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Running, true);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("TEMP handling validation").AddComponent<NeonHandlingValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonHandlingValidationRunner : MonoBehaviour
{
    private PrototypeCarController car;
    private Rigidbody body;
    private FieldInfo steering, braking, angle;
    private float steeringInput;
    private bool done;
    private IEnumerator Start()
    {
        yield return new WaitForSeconds(1f);
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        var assist = car != null ? car.GetComponent<VehicleAssistSystem>() : null;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        steering = typeof(PrototypeCarController).GetField("steering", flags);
        braking = typeof(PrototypeCarController).GetField("braking", flags);
        angle = typeof(PrototypeCarController).GetField("currentSteeringAngle", flags);
        if (car == null || body == null || assist == null || steering == null || braking == null || angle == null || car.wheels == null || car.wheels.Length < 4)
        { Finish(false, "vehicle or actual wheels unavailable"); yield break; }
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport);
        bool baselineEsp = assist.EspEnabled, baselineTcs = assist.TcsEnabled;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, .8f, 200f); body.rotation = Quaternion.identity;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(2f);
        if (!car.wheels[0].collider.GetGroundHit(out WheelHit road) || VehicleAssistSystem.SurfaceGrip(road.collider) != 1f)
        { Finish(false, "real road wheel contact unavailable"); yield break; }
        float roadForward = car.wheels[0].collider.forwardFriction.stiffness;
        float roadSide = car.wheels[0].collider.sidewaysFriction.stiffness;
        // Preview a real workshop tyre upgrade, then cancel it. Both friction
        // directions must change and return to their original values.
        var profile = car.GetComponent<NeonTuningProfile>();
        if (profile == null) profile = car.gameObject.AddComponent<NeonTuningProfile>();
        profile.BeginPreview();
        profile.SetPreviewLevel(22, 3);
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        float upgradedForward = car.wheels[0].collider.forwardFriction.stiffness;
        float upgradedSide = car.wheels[0].collider.sidewaysFriction.stiffness;
        profile.Cancel();
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        if (upgradedForward < roadForward * 1.2f || upgradedSide < roadSide * 1.2f ||
            Mathf.Abs(car.wheels[0].collider.forwardFriction.stiffness - roadForward) > .02f ||
            Mathf.Abs(car.wheels[0].collider.sidewaysFriction.stiffness - roadSide) > .02f)
        { Finish(false, "tyre preview did not affect both grip directions or cancel cleanly"); yield break; }
        // R4 removes mode-dependent tyre compounds. Exercise every electronic
        // aid combination against the same actual curves, including both values
        // of the front driven flag. This replaces the obsolete Drift .90 bias
        // contract; it does not relax any driven handling or grip threshold.
        var frontWheel = car.wheels[0];
        var rearWheel = car.wheels[2];
        if (!frontWheel.steering || rearWheel.steering)
        { Finish(false, "grip regression requires actual front/rear axle wheels"); yield break; }
        bool wasFrontDriven = frontWheel.driven;
        WheelFrictionCurve frontSide = frontWheel.collider.sidewaysFriction;
        WheelFrictionCurve rearSide = rearWheel.collider.sidewaysFriction;
        WheelFrictionCurve frontForward = frontWheel.collider.forwardFriction;
        WheelFrictionCurve rearForward = rearWheel.collider.forwardFriction;
        foreach (bool espEnabled in new[] { true, false })
        foreach (bool tcsEnabled in new[] { true, false })
        {
            assist.SetAssists(espEnabled, tcsEnabled);
            foreach (bool frontDriven in new[] { true, false })
            {
                frontWheel.driven = frontDriven;
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                if (frontWheel.driven != frontDriven || assist.EspEnabled != espEnabled || assist.TcsEnabled != tcsEnabled ||
                    !SameFriction(frontSide, frontWheel.collider.sidewaysFriction) ||
                    !SameFriction(rearSide, rearWheel.collider.sidewaysFriction) ||
                    !SameFriction(frontForward, frontWheel.collider.forwardFriction) ||
                    !SameFriction(rearForward, rearWheel.collider.forwardFriction))
                { Finish(false, $"electronic aid switches or front driven flag changed mechanical tyres: ESP={espEnabled}, TCS={tcsEnabled}, frontDriven={frontDriven}"); yield break; }
            }
        }
        frontWheel.driven = wasFrontDriven;
        assist.SetAssists(baselineEsp, baselineTcs);
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        if (!SameFriction(frontSide, frontWheel.collider.sidewaysFriction) ||
            !SameFriction(rearSide, rearWheel.collider.sidewaysFriction) ||
            !SameFriction(frontForward, frontWheel.collider.forwardFriction) ||
            !SameFriction(rearForward, rearWheel.collider.forwardFriction))
        { Finish(false, "mechanical tyre curves did not restore after electronic aid combinations"); yield break; }
        Debug.Log($"HANDLING GRIP TRANSITIONS: all four ESP/TCS combinations retain identical longitudinal/lateral curves, front driven flag independent; front/rear side stiffness {frontSide.stiffness:F3}/{rearSide.stiffness:F3}; original flags restored");
        float[] rates = new float[3];
        for (int i = 0; i < 3; i++)
        {
            car.SetHandlingMode((PrototypeCarController.HandlingMode)i);
            if (assist.EspEnabled != baselineEsp || assist.TcsEnabled != baselineTcs) { Finish(false, "handling change altered electronic aid settings"); yield break; }
            angle.SetValue(car, 0f);
            steeringInput = 1f;
            for (int step = 0; step < 6; step++) yield return new WaitForFixedUpdate();
            rates[i] = car.SteeringAngle;
            steeringInput = 0f;
            yield return null;
        }
        if (!(rates[0] < rates[1] && rates[1] < rates[2]))
        { Finish(false, $"mode steering responses not distinct: {rates[0]:F2}/{rates[1]:F2}/{rates[2]:F2}"); yield break; }
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport);
        Vector3 ground = Vector3.zero;
        bool found = false;
        for (float x = 45f; x <= 445f && !found; x += 40f)
            for (float z = 45f; z <= 445f && !found; z += 40f)
                if (Physics.Raycast(new Vector3(x, 100f, z), Vector3.down, out RaycastHit hit, 150f) && hit.collider.name == "Ground" && hit.normal.y > .95f)
                { ground = hit.point; found = true; }
        if (!found) { Finish(false, "streamed ground sample unavailable"); yield break; }
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = ground + Vector3.up * .8f; body.rotation = Quaternion.identity;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(2f);
        if (!car.wheels[0].collider.GetGroundHit(out WheelHit grass) || grass.collider.name != "Ground")
        { Finish(false, "wheel did not settle on the real Ground collider"); yield break; }
        float groundForward = car.wheels[0].collider.forwardFriction.stiffness;
        float groundSide = car.wheels[0].collider.sidewaysFriction.stiffness;
        if (!(groundForward < roadForward * .8f && groundSide < roadSide * .8f))
        { Finish(false, $"ground grip was not reduced: forward {roadForward:F2}/{groundForward:F2}, side {roadSide:F2}/{groundSide:F2}"); yield break; }
        Finish(true, $"actual road/Ground WheelCollider contacts; road->ground forward {roadForward:F2}->{groundForward:F2}, side {roadSide:F2}->{groundSide:F2}; tyre preview forward {roadForward:F2}->{upgradedForward:F2}, side {roadSide:F2}->{upgradedSide:F2}, cancel restored; mode steering {rates[0]:F2}/{rates[1]:F2}/{rates[2]:F2}; electronic aid settings preserved; scripted controls, no visual or subjective handling test");
    }
    private static bool SameFriction(WheelFrictionCurve expected, WheelFrictionCurve actual)
    {
        return Mathf.Abs(expected.extremumSlip - actual.extremumSlip) < .0001f &&
            Mathf.Abs(expected.extremumValue - actual.extremumValue) < .0001f &&
            Mathf.Abs(expected.asymptoteSlip - actual.asymptoteSlip) < .0001f &&
            Mathf.Abs(expected.asymptoteValue - actual.asymptoteValue) < .0001f &&
            Mathf.Abs(expected.stiffness - actual.stiffness) < .02f;
    }

    private void LateUpdate()
    {
        if (done || steering == null || braking == null) return;
        steering.SetValue(car, steeringInput);
        braking.SetValue(car, true);
    }
    private void Finish(bool pass, string detail)
    {
        if (done) return;
        done = true;
        if (pass) Debug.Log("HANDLING VALIDATION PASS: " + detail); else Debug.LogError("HANDLING VALIDATION FAIL: " + detail);
        NeonHandlingValidation.Cleanup();
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
