#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// One real open-world scenario per invocation; no player save or PlayerPrefs is touched.
// -neon-race-track ridge|ring|suzuka
// -neon-race-path drive|travel|main|pause
// -neon-race-mode continue|free|timed
// -neon-race-matrix executes all 30 combinations in one editor session.
[InitializeOnLoad]
public static class NeonRaceFlowValidation
{
    private const string Flag = "NeonRaceFlowValidation.Active";
    static NeonRaceFlowValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("Another isolated test is active");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Race menu and entry validation").AddComponent<NeonRaceFlowValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        Time.timeScale = 1f;
        SessionState.SetBool(Flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonRaceFlowValidationRunner : MonoBehaviour
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private PrototypeCarController car;
    private Rigidbody body;
    private NeonPauseMenu pause;
    private NeonWorldMap map;
    private object session;
    private string track, path, mode;

    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static object Field(object target, string name)
    {
        var info = target.GetType().GetField(name, Flags);
        Require(info != null, target.GetType().Name + "." + name + " field missing");
        return info.GetValue(target);
    }
    private static void SetField(object target, string name, object value)
    {
        var info = target.GetType().GetField(name, Flags);
        Require(info != null, target.GetType().Name + "." + name + " field missing");
        info.SetValue(target, value);
    }
    private static object Invoke(object target, string name, params object[] args)
    {
        var info = target.GetType().GetMethod(name, Flags);
        Require(info != null, target.GetType().Name + "." + name + " method missing");
        try { return info.Invoke(target, args); }
        catch (TargetInvocationException e) { throw e.InnerException ?? e; }
    }
    private static string Argument(string key, string fallback)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == key) return args[i + 1].ToLowerInvariant();
        return fallback;
    }
    private sealed class Scenario
    {
        public string Track, Path, Mode;
        public Scenario(string track, string path, string mode) { Track = track; Path = path; Mode = mode; }
    }
    private IEnumerator Start()
    {
        bool matrix = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-race-matrix") >= 0;
        var scenarios = new List<Scenario>();
        if (matrix)
        {
            foreach (string t in new[] { "ridge", "ring", "suzuka" })
            {
                foreach (string p in new[] { "drive", "travel" })
                    foreach (string m in new[] { "continue", "free", "timed" }) scenarios.Add(new Scenario(t, p, m));
                foreach (string p in new[] { "main", "pause" })
                    foreach (string m in new[] { "free", "timed" }) scenarios.Add(new Scenario(t, p, m));
            }
        }
        else scenarios.Add(new Scenario(Argument("-neon-race-track", "ring"),
            Argument("-neon-race-path", "drive"), Argument("-neon-race-mode", "continue")));
        if (matrix)
        {
            string onlyPath = Argument("-neon-race-only-path", "all"), onlyMode = Argument("-neon-race-only-mode", "all");
            scenarios.RemoveAll(s => (onlyPath != "all" && s.Path != onlyPath) || (onlyMode != "all" && s.Mode != onlyMode));
            if (scenarios.Count == 0) { Debug.LogError("NEON RACE FLOW FAIL empty scenario filter"); NeonRaceFlowValidation.Cleanup(); EditorApplication.Exit(1); yield break; }
        }
        DontDestroyOnLoad(gameObject);
        int failures = 0;
        for (int i = 0; i < scenarios.Count; i++)
        {
            if (i > 0)
            {
                // Reset actual scene state, while preserving only this runner. Test
                // preferences remain in memory and never touch the player's save.
                if (NeonPauseMenu.IsPaused && pause != null) Invoke(pause, "Resume");
                Time.timeScale = 1f;
                NeonEditorTestPlayerPrefs.ClearMemory();
                AsyncOperation reload = SceneManager.LoadSceneAsync(0, LoadSceneMode.Single);
                if (reload == null) { Debug.LogError("NEON RACE FLOW FAIL cannot reload open-world scene"); failures++; break; }
                while (!reload.isDone) yield return null;
                yield return null;
            }
            Scenario scenario = scenarios[i];
            track = scenario.Track; path = scenario.Path; mode = scenario.Mode;
            var test = RunScenario(); Exception failure = null;
            while (true)
            {
                object next = null; bool more = false;
                try { more = test.MoveNext(); if (more) next = test.Current; }
                catch (Exception e) { failure = e; }
                if (!more || failure != null) break;
                yield return next;
            }
            if (failure == null) Debug.Log("NEON RACE FLOW PASS track=" + track + " path=" + path + " mode=" + mode);
            else { failures++; Debug.LogError("NEON RACE FLOW FAIL track=" + track + " path=" + path + " mode=" + mode + " " + failure); }
        }
        Debug.Log("NEON RACE FLOW MATRIX completed=" + scenarios.Count + " failed=" + failures);
        NeonRaceFlowValidation.Cleanup(); EditorApplication.Exit(failures == 0 ? 0 : 1);
    }
    private bool MenuOpen()
    {
        if (track == "ridge") return ((NeonRidgeSession)session).MenuOpen;
        if (track == "ring") return ((NeonRingSession)session).MenuOpen;
        var p = session.GetType().GetProperty("RaceMenuOpen", Flags);
        Require(p != null, "Suzuka race menu property missing");
        return (bool)p.GetValue(session);
    }
    private bool HasStartedSession()
    {
        if (track == "ridge") return Field(session, "timing") != null;
        if (track == "ring") return ((NeonRingSession)session).SessionActive;
        return (bool)Field(session, "timedSelected");
    }
    private void CheckPrototypeTrialSuppressed()
    {
        var trial = car.GetComponent<PrototypeTimeTrial>();
        Require(trial != null, "prototype time trial missing");
        bool active = (bool)Field(trial, "modeActive"), running = (bool)Field(trial, "running");
        bool finished = (bool)Field(trial, "finished"), invalid = (bool)Field(trial, "invalid");
        int gate = (int)Field(trial, "nextGate"); float elapsed = (float)Field(trial, "elapsed");
        Vector3 previous = (Vector3)Field(trial, "previousPosition");
        double previousTime = (double)Field(trial, "previousSampleTime");
        try
        {
            SetField(trial, "modeActive", true); SetField(trial, "running", true);
            SetField(trial, "finished", false); SetField(trial, "invalid", false);
            SetField(trial, "nextGate", 1); SetField(trial, "elapsed", 12.34f);
            Require((bool)Invoke(trial, "RaceSelectionOpen"), "prototype trial did not detect the open race menu");
            Invoke(trial, "Update");
            // Outside an IMGUI event, reaching GUI code would also fail; an open
            // race menu must return before any of the prototype HUD is drawn.
            Invoke(trial, "OnGUI");
            Require((bool)Field(trial, "modeActive") && (bool)Field(trial, "running") &&
                !(bool)Field(trial, "finished") && !(bool)Field(trial, "invalid") &&
                (int)Field(trial, "nextGate") == 1 && Mathf.Abs((float)Field(trial, "elapsed") - 12.34f) < .001f &&
                (Vector3)Field(trial, "previousPosition") == previous && (double)Field(trial, "previousSampleTime") == previousTime,
                "race menu changed the suspended prototype trial");
        }
        finally
        {
            SetField(trial, "modeActive", active); SetField(trial, "running", running);
            SetField(trial, "finished", finished); SetField(trial, "invalid", invalid);
            SetField(trial, "nextGate", gate); SetField(trial, "elapsed", elapsed);
            SetField(trial, "previousPosition", previous); SetField(trial, "previousSampleTime", previousTime);
        }
    }
    private IEnumerator RunScenario()
    {
        Require(track == "ridge" || track == "ring" || track == "suzuka", "unknown track");
        Require(path == "drive" || path == "travel" || path == "main" || path == "pause", "unknown path");
        Require(mode == "continue" || mode == "free" || mode == "timed", "unknown mode");
        Require(!((path == "main" || path == "pause") && mode == "continue"), "direct menu only starts timed or free mode");
        yield return null;
        double timeout = Time.realtimeSinceStartupAsDouble + 90;
        while ((car = FindFirstObjectByType<PrototypeCarController>()) == null ||
               (pause = FindFirstObjectByType<NeonPauseMenu>()) == null ||
               (map = FindFirstObjectByType<NeonWorldMap>()) == null || NeonWorldLoading.IsLoading)
        { Require(Time.realtimeSinceStartupAsDouble < timeout, "initial world did not become ready"); yield return null; }
        body = car.GetComponent<Rigidbody>(); Require(body != null, "car has no rigidbody");
        if (NeonPauseMenu.IsPaused) Invoke(pause, "Resume");
        yield return null;
        if (track == "ridge") session = car.GetComponent<NeonRidgeSession>();
        else if (track == "ring") session = car.GetComponent<NeonRingSession>();
        else session = FindFirstObjectByType<NeonSuzukaLapTimer>();
        Require(session != null, "circuit session missing");
        string selectedVehicle = null;

        if (path == "drive")
        {
            Vector3 position, forward;
            if (track == "ridge") { position = NeonRidgeEntrance.Center - Vector3.right * 5f + Vector3.up * .8f; forward = Vector3.right; }
            else if (track == "ring")
            {
                forward = Vector3.ProjectOnPlane(NeonRingCircuit.AccessLine[1] - NeonRingCircuit.AccessLine[0], Vector3.up).normalized;
                position = NeonRingCircuit.Entrance + Vector3.up * .8f;
            }
            else { position = NeonSuzukaCircuit.Entrance - Vector3.right * 5f + Vector3.up * .8f; forward = Vector3.right; }
            body.position = position; body.rotation = Quaternion.LookRotation(forward, Vector3.up);
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            body.linearVelocity = forward * 2f; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
            // Invoke the production trigger on the actual driving approach, before the next physics step.
            Invoke(session, "Update");
            Require(MenuOpen(), "approaching circuit did not open the choice menu");
            Require(!HasStartedSession(), "driving to the entrance started a race before confirmation");
        }
        else if (path == "travel")
        {
            timeout = Time.realtimeSinceStartupAsDouble + 90;
            while (!map.CanFastTravel) { Require(Time.realtimeSinceStartupAsDouble < timeout, "vehicle did not settle for fast travel: " + map.FastTravelBlockedReason); yield return null; }
            string id = track == "ridge" ? "raceway" : track == "ring" ? "neon_ring" : "suzuka";
            NeonFastTravelPoints.Point destination = null;
            foreach (var p in NeonFastTravelPoints.All) if (p.Id == id) destination = p;
            Require(destination != null, "fast-travel destination missing");
            NeonEditorTestPlayerPrefs.SetInt(destination.Key, 1);
            Require(map.OpenFastTravel(), "fast-travel map could not open");
            var travel = (IEnumerator)Invoke(map, "Travel", destination);
            StartCoroutine(travel);
            timeout = Time.realtimeSinceStartupAsDouble + 150;
            while (!MenuOpen())
            {
                Require(Time.realtimeSinceStartupAsDouble < timeout, "fast travel never opened the circuit menu; notice=" + Field(map, "travelNotice"));
                yield return null;
            }
            Require(!HasStartedSession(), "fast travel started a race before confirmation");
        }
        else
        {
            if (path == "main") { pause.ShowMainMenu(null); Require(pause.MainMenuOpen, "main menu unavailable"); Invoke(pause, "ActivateGarageItem", 1); }
            else { Invoke(pause, "Pause"); Require(NeonPauseMenu.IsPaused, "pause menu unavailable"); Invoke(pause, "Activate", 1); }
            Require((bool)Field(pause, "raceWizardOpen") && (int)Field(pause, "raceStep") == 0, "Rennen entry did not open track selection");
            int trackIndex = track == "ridge" ? 0 : track == "ring" ? 1 : 2;
            Invoke(pause, "RaceWizardChoose", trackIndex);
            Require((int)Field(pause, "raceStep") == 1, "vehicle choice missing");
            var vehicles = (List<string>)Field(pause, "raceVehicles");
            Require(vehicles.Count > 0, "no selectable vehicle");
            int vehicleIndex = vehicles.Count > 1 ? 1 : 0; selectedVehicle = vehicles[vehicleIndex];
            Invoke(pause, "RaceWizardChoose", vehicleIndex);
            Require((int)Field(pause, "raceStep") == 2, "mode choice missing");
            Invoke(pause, "RaceWizardChoose", mode == "timed" ? 0 : 1);
            Require((int)Field(pause, "raceStep") == 3 && !HasStartedSession(), "confirmation missing or race started prematurely");
            Invoke(pause, "RaceWizardChoose", 0);
            Require(!NeonPauseMenu.IsPaused, "confirmed direct start was rejected: " + Field(pause, "notice"));
        }

        if (path == "drive" || path == "travel")
        {
            CheckPrototypeTrialSuppressed();
            if (mode == "continue")
            {
                Invoke(session, track == "ridge" ? "ContinueDriving" : track == "ring" ? "CloseMenu" : "CloseRaceMenu");
                Require(!MenuOpen() && !HasStartedSession(), "continue did not close menu without starting a race");
                yield break;
            }
            bool timed = mode == "timed";
            if (track == "ridge")
            {
                SetField(session, "mode", timed ? NeonRidgeTiming.RaceMode.TimeAttack : NeonRidgeTiming.RaceMode.Free);
                Require((bool)Invoke(session, "StartRace"), "ridge selection rejected");
            }
            else if (track == "ring") Require((bool)Invoke(session, "StartSession", timed), "ring selection rejected");
            else Require((bool)Invoke(session, "StartModeFromRaceMenu", timed), "Suzuka selection rejected");
        }

        timeout = Time.realtimeSinceStartupAsDouble + 150;
        while (MenuOpen() || NeonWorldLoading.IsLoading || (track == "suzuka" && (bool)Field(session, "directLoading")))
        { Require(Time.realtimeSinceStartupAsDouble < timeout, "race start/loading did not finish"); yield return null; }
        var selection = car.GetComponent<VillaVehicleSelection>();
        if (selectedVehicle != null) Require(selection != null && selection.ActiveVehicleId == selectedVehicle, "chosen vehicle was not used");
        bool expectedTimed = mode == "timed";
        if (track == "ridge")
        {
            var timing = Field(session, "timing") as NeonRidgeTiming; var circuit = FindFirstObjectByType<NeonRidgeCircuit>();
            Require(timing != null && circuit != null && timing.Mode == (expectedTimed ? NeonRidgeTiming.RaceMode.TimeAttack : NeonRidgeTiming.RaceMode.Free), "ridge mode incorrect");
            Require(Vector3.Distance(body.position, NeonRidgeSession.GridPosition(circuit)) < 8f, "ridge car not at the starting grid");
        }
        else if (track == "ring")
        {
            var ring = (NeonRingSession)session;
            Require(ring.SessionActive && ring.IsTimed == expectedTimed, "ring mode incorrect");
            Require(Vector3.Distance(body.position, NeonRingSession.StartPosition) < 8f, "ring car not at the starting grid");
        }
        else
        {
            Require((bool)Field(session, "timedSelected") == expectedTimed, "Suzuka mode incorrect");
            Require(Vector3.Distance(body.position, NeonSuzukaCircuit.StartGridPosition) < 8f, "Suzuka car not at the starting grid");
        }
    }
}
#endif
