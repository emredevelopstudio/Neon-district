#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgeSessionValidation
{
    private const string Flag = "NeonRidgeSessionValidation.Active";
    static NeonRidgeSessionValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true); SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Ridge session validation").AddComponent<NeonRidgeSessionValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup() { SessionState.SetBool(Flag, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory(); }
}
public sealed class NeonRidgeSessionValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        try
        {
            Time.timeScale = 1;
            var car = FindFirstObjectByType<PrototypeCarController>();
            var session = car.GetComponent<NeonRidgeSession>(); var selection = car.GetComponent<VillaVehicleSelection>();
            var body = car.GetComponent<Rigidbody>(); var streamer = FindFirstObjectByType<NeonWorldStreamer>();
            if (session == null || selection == null || streamer == null || FindFirstObjectByType<NeonRidgeEntrance>() == null) throw new Exception("missing components or entrance");
            Physics.SyncTransforms();
            if (!Physics.Raycast(new Vector3(2013f, 5f, 650f), Vector3.down, out var apronHit, 10f) || apronHit.collider.name != "Raceway entrance apron") throw new Exception("entrance apron collider");
            if (session.OpenEntrance()) throw new Exception("entrance accepted at distant location");
            body.position = NeonRidgeEntrance.Center + Vector3.up * 50f; body.linearVelocity = Vector3.zero; Physics.SyncTransforms();
            if (session.OpenEntrance()) throw new Exception("entrance accepted from another height");
            body.position = NeonRidgeEntrance.Center + Vector3.up * .8f; body.linearVelocity = Vector3.zero; Physics.SyncTransforms();
            Vector3 original = body.position; Quaternion rotation = body.rotation; string vehicle = selection.ActiveVehicleId; Transform target = streamer.player;
            RigidbodyConstraints constraints = body.constraints;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(PrototypeCarController).GetField("manualTransmission", flags).SetValue(car, true);
            typeof(PrototypeCarController).GetField("displayGear", flags).SetValue(car, 0);
            car.EngineRunning = false; car.SetHandlingMode(PrototypeCarController.HandlingMode.Simulation);
            var nitro = car.GetComponent<VehicleNitro>(); var lights = car.GetComponent<NeonVehicleLightingSystem>();
            if (nitro == null || lights == null) throw new Exception("missing nitro or lights");
            typeof(VehicleNitro).GetField("charge", flags).SetValue(nitro, .42f);
            lights.SetControls(false, false, true, true, false);
            var oldTrial = car.GetComponent<PrototypeTimeTrial>(); bool trialEnabled = oldTrial != null && oldTrial.enabled;
            if (!session.OpenEntrance()) throw new Exception("entrance");
            if (trialEnabled && oldTrial.enabled) throw new Exception("world trial not suspended");
            var mode = typeof(NeonRidgeSession).GetField("mode", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (NeonRidgeTiming.RaceMode candidate in Enum.GetValues(typeof(NeonRidgeTiming.RaceMode)))
            {
                mode.SetValue(session, candidate);
                if (!session.StartRace()) throw new Exception("start " + candidate);
                var circuit = FindFirstObjectByType<NeonRidgeCircuit>();
                if (circuit == null || circuit.GetComponent<NeonRidgeEnvironment>() == null || body.position.y < 2400 || streamer.player == target) throw new Exception("track, environment or stream isolation " + candidate);
            }
            var track = FindFirstObjectByType<NeonRidgeCircuit>();
            if (!session.ReturnToPaddock() || Vector3.Distance(body.position, track.PitSpawn) > .05f) throw new Exception("training return to pits");
            var timing = (NeonRidgeTiming)typeof(NeonRidgeSession).GetField("timing", flags).GetValue(session);
            timing.Begin(0);
            var hud = car.GetComponent<PrototypeDrivingHUD>();
            typeof(PrototypeDrivingHUD).GetMethod("ResetCar", flags).Invoke(hud, null);
            if (body.position.y < 2400 || timing.LapValid || timing.RaceValid) throw new Exception("reset escaped track or did not invalidate");
            car.SetHandlingMode(PrototypeCarController.HandlingMode.Arcade);
            typeof(VehicleNitro).GetField("charge", flags).SetValue(nitro, .01f);
            lights.ResetForVehicleSelection();
            if (!session.Leave()) throw new Exception("leave");
            if (trialEnabled && !oldTrial.enabled) throw new Exception("world trial not restored");
            if ((body.position-original).sqrMagnitude > .001 || Quaternion.Angle(body.rotation, rotation) > .01 || body.constraints != constraints ||
                selection.ActiveVehicleId != vehicle || selection.RaceSelectionActive || streamer.player != target || car.GearLabel != "N" || !car.ManualTransmission || car.EngineRunning ||
                car.CurrentHandlingMode != PrototypeCarController.HandlingMode.Simulation || Mathf.Abs(nitro.Charge01 - .42f) > .001f || !lights.HazardOn || !lights.HeadlightsOn) throw new Exception("restore");
            Debug.Log("NEON RIDGE SESSION PASS modes=4 isolated track and return");
        }
        catch (Exception e) { Debug.LogError("NEON RIDGE SESSION FAIL " + e); NeonRidgeSessionValidation.Cleanup(); EditorApplication.Exit(1); yield break; }
        NeonRidgeSessionValidation.Cleanup(); EditorApplication.Exit(0);
    }
}
#endif
