#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Diagnostic: is the engine audio of selected vehicles attached, ready and
// playing on the player car? Read-only for the scene; isolated PlayerPrefs.
[InitializeOnLoad]
public static class NeonVehicleAudioPresenceAudit
{
    const string Key = "NeonVehicleAudioPresenceAudit.Running";
    static NeonVehicleAudioPresenceAudit() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        // Watchdog: never hold the shared project lock for long.
        double deadline = EditorApplication.timeSinceStartup + 240.0;
        EditorApplication.update += () =>
        {
            if (EditorApplication.timeSinceStartup < deadline) return;
            Debug.LogError("AUDIO PRESENCE WATCHDOG: timeout");
            try { File.AppendAllText("Projektmaterial/ToyotaSupraA80/Audio-Presence.txt", "WATCHDOG TIMEOUT\n"); } catch { }
            EditorApplication.Exit(3);
        };
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Key);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception e) { Debug.LogException(e); if (SessionState.GetBool(Key, false)) NeonPhase5AIsolatedPrefs.End(Key); EditorApplication.Exit(1); }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Vehicle audio presence audit").AddComponent<NeonVehicleAudioPresenceRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    internal static void Finish(bool pass) => NeonPhase5AIsolatedPrefs.Complete(Key, pass);
}

public sealed class NeonVehicleAudioPresenceRunner : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly StringBuilder log = new StringBuilder();
    void Log(string s) { Debug.Log(s); log.AppendLine(s); }
    IEnumerator Start()
    {
        IEnumerator run = Run(); Exception error = null;
        while (true)
        {
            bool more = false;
            try { more = run.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null || !more) break;
            yield return run.Current;
        }
        if (error != null) Log("AUDIO PRESENCE FAIL " + error);
        Directory.CreateDirectory("Projektmaterial/ToyotaSupraA80");
        File.WriteAllText("Projektmaterial/ToyotaSupraA80/Audio-Presence.txt", log.ToString());
        NeonVehicleAudioPresenceAudit.Finish(error == null);
    }
    PrototypeCarController car; VillaVehicleSelection selection;
    void State(string tag)
    {
        var cam = Camera.main; var tuning = car.GetComponent<VehicleTuning>(); var walker = car.GetComponent<GarageFirstPerson>();
        Log($"-- {tag}: active={selection.ActiveVehicleId} running={car.EngineRunning} audioRunning={(tuning != null && tuning.AudioRunning)} rpm={car.EngineRpm:F0} onFoot={(walker != null && walker.IsOnFoot)} inside={selection.IsInside} paused={NeonPauseMenu.IsPaused} timeScale={Time.timeScale} carPos={car.transform.position:F1} mainCamera={(cam != null ? cam.name + "@" + cam.transform.position.ToString("F1") + " dist=" + Vector3.Distance(cam.transform.position, car.transform.position).ToString("F1") : "none")} listeners={FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length} listenerVol={AudioListener.volume}");
        var supra = car.GetComponent<Supra900FmodEngine>();
        if (supra != null)
        {
            string fields = "";
            foreach (var n in new[] { "initialized", "ready", "playing", "failed", "gamePaused", "insideBlend" }) { var f = typeof(Supra900FmodEngine).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic); fields += n + "=" + f?.GetValue(supra) + " "; }
            var outside = (FMOD.Studio.EventInstance)typeof(Supra900FmodEngine).GetField("outside", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(supra);
            string ev = "";
            if (outside.isValid()) { outside.getVolume(out float vol); outside.getPlaybackState(out var ps); outside.get3DAttributes(out var at); ev = $" outsideVol={vol:F3} state={ps} eventPos=({at.position.x:F1},{at.position.y:F1},{at.position.z:F1})"; }
            Log("   Supra900FmodEngine enabled=" + supra.enabled + " PlaybackReady=" + supra.PlaybackReady + " " + fields + ev);
        }
        var chiron = car.GetComponent<ChironEngineAudio>();
        if (chiron != null)
        {
            int playing = 0; float maxVol = 0f;
            foreach (var s in chiron.GetComponentsInChildren<AudioSource>(true)) { if (s.gameObject.name != "Recorded Chiron W16 engine") continue; if (s.isPlaying) playing++; maxVol = Mathf.Max(maxVol, s.volume); }
            Log($"   Chiron enabled={chiron.enabled} Ready={chiron.Ready} drivenRpm={chiron.DrivenRpm:F0} playing={playing} maxVolume={maxVol:F3}");
        }
        var f82 = car.GetComponent<M4F82FmodEngine>();
        if (f82 != null) Log("   M4F82FmodEngine PlaybackReady=" + f82.PlaybackReady);
    }
    IEnumerator Run()
    {
        for (int i = 0; i < 60; i++) yield return null;
        car = null;
        foreach (var c in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None)) if (c.GetComponent<VillaVehicleSelection>() != null) car = c;
        selection = car.GetComponent<VillaVehicleSelection>();
        var transition = car.GetComponent<VillaGarageTransition>() ?? FindFirstObjectByType<VillaGarageTransition>();
        var walker = car.GetComponent<GarageFirstPerson>() ?? FindFirstObjectByType<GarageFirstPerson>();
        car.EngineRunning = true;
        State("start (road)");
        Log("EnterVilla=" + transition.EnterVilla());
        for (float t = 0; t < 4f; t += Time.unscaledDeltaTime) yield return null;
        while (transition.IsEntrySequencePlaying) yield return null;
        State("in villa, seated");
        Log("TryStartInGarage=" + walker.TryStartInGarage());
        for (float t = 0; t < 2f; t += Time.unscaledDeltaTime) yield return null;
        State("in villa, on foot");
        foreach (string id in new[] { "bmw_m4_f82", "toyota_supra_a80", "bugatti_chiron" })
        {
            Log("TrySelectFromTablet " + id + " = " + selection.TrySelectFromTablet(id));
            for (float t = 0; t < 8f; t += Time.unscaledDeltaTime) yield return null;
            State(id + " selected, on foot in garage");
            bool entered = walker.TryEnterNearbyVehicle(false);
            for (float t = 0; t < 4f; t += Time.unscaledDeltaTime) yield return null;
            State(id + " entered=" + entered);
            if (!walker.IsOnFoot) { Log("back on foot=" + walker.TryStartInGarage()); for (float t = 0; t < 2f; t += Time.unscaledDeltaTime) yield return null; }
        }
    }
}
#endif
