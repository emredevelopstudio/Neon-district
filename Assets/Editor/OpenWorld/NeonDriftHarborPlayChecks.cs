using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

// Rendered career smoke test. Only the isolated test car receives seeded slide
// entry velocities. Banking, ground contact, timekeeping, settlement and UI
// input all go through the normal gameplay components.
[InitializeOnLoad]
internal static class NeonDriftHarborPlayChecks
{
    const string Pending = "Neon.Driftkai.PlayCheck";
    static IEnumerator suite;
    static double deadline;
    static int frame = -1;
    static string phase;
    static NeonDriftZoneController drift;
    static readonly FieldInfo ScoreField = typeof(NeonDriftZoneController).GetField("score", BindingFlags.NonPublic | BindingFlags.Instance);
    static NeonDriftScore Score => (NeonDriftScore)ScoreField.GetValue(drift);

    static NeonDriftHarborPlayChecks() => EditorApplication.playModeStateChanged += state =>
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        AssetDatabase.DisallowAutoRefresh();
        EditorApplication.LockReloadAssemblies();
        suite = Exercise();
        deadline = EditorApplication.timeSinceStartup + 600;
        EditorApplication.update += Tick;
    };

    public static void Run()
    {
        Check(NeonSaveSystem.IsIsolatedUiTest, "isolated editor");
        var manifest = Resources.Load<TextAsset>("NeonMap/ExactNavigationInputs");
        var saved = JsonUtility.FromJson<NeonEuropeanRoadNetwork.ExactInputManifest>(manifest.text);
        string digest = NeonEuropeanRoadNetwork.ExactProducerInputsDigest(saved);
        Check(NeonExactNavigationBakeTool.CreateInputManifest().sourceRevision == digest, "navigation revision " + digest);
        var folder = Directory.CreateDirectory(Path.Combine("Library","Driftkai-Score", Guid.NewGuid().ToString("N")));
        var file = Path.Combine(folder.FullName, "save.json");
        File.Copy("Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json", file);
        SessionState.SetString(NeonMapUiIsolation.SavePathKey, file);
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(Pending, true);
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        EditorApplication.isPlaying = true;
    }

    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(phase);
            if (Time.frameCount == frame) return;
            frame = Time.frameCount;
            if (suite.MoveNext()) return;
            Debug.Log("DRIFTKAI NIGHT PLAY PASS");
            Finish(0);
        }
        catch (Exception e) { Debug.LogException(e); Finish(1); }
    }

    static void Phase(string value)
    {
        phase = value;
        deadline = EditorApplication.timeSinceStartup + 300;
        Debug.Log("DRIFTKAI PLAY · " + value);
    }
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Driftkai Play Mode: " + detail);
        Debug.Log("DRIFTKAI PASS · " + detail);
    }

    static IEnumerator Exercise()
    {
        Phase("Load original Martin career");
        NeonPauseMenu menu;
        while (!(menu = Object.FindFirstObjectByType<NeonPauseMenu>()) || !menu.MainMenuOpen || !NeonSaveSystem.Instance) yield return null;
        menu.SendMessage("LoadGarageSave");
        while (!NeonSaveSystem.SessionRunning || NeonPauseMenu.IsPaused || NeonWorldLoading.IsLoading ||
            NeonSaveSystem.PositionRestoreActive || !NeonWorldLoading.Succeeded) yield return null;
        var car = Object.FindFirstObjectByType<PrototypeCarController>();
        var body = car.GetComponent<Rigidbody>();
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker && walker.IsOnFoot) Check(walker.TryEnterNearbyVehicle(false), "driver enters car");
        var sky = Object.FindFirstObjectByType<NeonCityLighting>();
        QualitySettings.SetQualityLevel(3,true);
        NeonGraphicsQuality.Apply(3);
        Object.FindFirstObjectByType<NeonGraphicsPresentation>().Configure(100,100,true,3,2,false);
        NeonWeatherSettings.SetRain(false);
        sky.SetNight(true);
        Phase("Stream real harbor asphalt at night");
        Vector3 start = NeonDestinations.Drift.At(10,116,NeonDestinations.RoadY+.7f);
        body.position = start; body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(start,Quaternion.identity);
        Physics.SyncTransforms();
        car.StartCoroutine(NeonWorldLoading.Prepare(start,100));
        yield return null;
        while (NeonWorldLoading.IsLoading || car.SpeedKmh >= 2 || body.isKinematic) yield return null;
        Check(NeonWorldLoading.Succeeded && NeonDriftZoneController.Contains(body.position), "streamed scoring area");
        var pipeline = (UniversalRenderPipelineAsset)QualitySettings.renderPipeline;
        Check(sky.IsNight && RenderSettings.fog && RenderSettings.fogMode == FogMode.ExponentialSquared &&
            Camera.main.GetUniversalAdditionalCameraData().scriptableRenderer == pipeline.GetRenderer(0), "night haze and Forward+");
        drift = car.GetComponent<NeonDriftZoneController>();
        Check(drift && NeonRaceLeaderboard.HarborDrift.HighScore == 0, "legacy save, installed player controller");
        while (NeonLateShift.CurrentTransmission != null || NeonFirstDrive.HidesObjective || NeonSceneAwakens.HidesObjective ||
            car.GetComponent<NeonNightRun>()?.Speaking == true) yield return null;
        NeonInputBindings.BeginValidationInput();
        KeyCode interact = NeonInputBindings.Key(NeonInputBindings.Action.Interact);
        Phase("Open free drift from the quay menu");
        foreach (var wait in Press(interact)) yield return wait;
        Check(drift.MenuOpen,"kai interaction opened menu");
        foreach (var wait in Press(KeyCode.Tab)) yield return wait;
        foreach (var wait in Press(KeyCode.Return)) yield return wait;
        Check(!drift.MenuOpen && !drift.TimedRunActive && Score != null && Score.Remaining == 90, "free mode");
        foreach (var wait in Press(interact)) yield return wait;
        foreach (var wait in Press(interact)) yield return wait;
        Check(drift.MenuOpen,"returned from free drift");
        foreach (var wait in Press(KeyCode.Return)) yield return wait;
        Check(drift.TimedRunActive,"normal 90-second menu launch");
        var hud = NeonCareerHud.For(car, Object.FindFirstObjectByType<NeonWorldMap>());
        Check(hud.Visible && hud.Panel == NeonCareerHud.EventPanel.Drift, "drift HUD selected for the driving camera");
        Phase("Score with actual BMW wheel contacts");
        var score = Score;
        // Repeat the same seeded manoeuvre on the original asphalt until a
        // payable medal has actually been banked. No score or clock is injected.
        int slides = 0;
        while (score.Total < NeonDriftScore.MedalTarget(NeonDriftMedal.Bronze) && score.Remaining > 12)
        {
            body.position = start;
            body.rotation = Quaternion.identity;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            float began = score.Remaining;
            while (began-score.Remaining < .55f) yield return null;
            body.WakeUp();
            body.linearVelocity = new Vector3(21,0,19);
            while (began-score.Remaining < 1.35f) yield return null;
            body.linearVelocity = Vector3.ProjectOnPlane(body.rotation*Vector3.forward,Vector3.up).normalized * 15f;
            while (began-score.Remaining < 2.15f) yield return null;
            slides++;
        }
        Check(score.Total >= NeonDriftScore.MedalTarget(NeonDriftMedal.Bronze) && score.Combo == 0,
            $"BMW banked {score.Total} points in {slides} seeded physical slides");
        float beforeLastSlide = score.Remaining;
        body.linearVelocity = body.rotation * new Vector3(-11,0,14);
        while (score.Combo == 0 && beforeLastSlide-score.Remaining < 3) yield return null;
        Check(score.Combo > 0, "second unfinished combo");
        int banked = score.Total;
        int credits = NeonSaveSystem.LocalGarage.Credits;
        body.position = NeonDestinations.Drift.At(40,290,NeonDestinations.RoadY+.7f);
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
        while (score.Feedback != NeonDriftScore.Change.LeftZone && beforeLastSlide-score.Remaining < 6) yield return null;
        Check(score.Total == banked && score.Combo == 0 && drift.TimedRunActive &&
            score.Feedback == NeonDriftScore.Change.LeftZone,"zone exit feedback, secured score retained");
        Phase("Finish the timed run outside the scoring boundary");
        while (drift.TimedRunActive) yield return null;
        Check(score.Remaining == 0 && NeonRaceLeaderboard.HarborDrift.HighScore == banked,
            "timed finish and personal best " + banked);
        int reward = NeonSaveSystem.LocalGarage.Credits - credits;
        Check(reward == NeonPlayerPropertyCatalog.AddEventBonus(NeonDriftScore.MedalCredits(NeonDriftMedal.Bronze) +
            NeonDriftScore.FirstMedalCredits), "first bronze credited " + reward);
        var save = NeonSaveSystem.Instance;
        Check(save.TryLoad(out string why),"load finished run: " + why);
        Check(NeonRaceLeaderboard.HarborDrift.HighScore == banked &&
            NeonRaceLeaderboard.HarborDrift.BestMedal == NeonDriftScore.MedalFor(banked) &&
            NeonSaveSystem.LocalGarage.Credits == credits + reward, "saved personal best, medal and balance");
    }

    static IEnumerable Press(KeyCode key)
    {
        NeonInputBindings.SetValidationKeys(key);
        yield return null; yield return null;
        NeonInputBindings.SetValidationKeys();
        yield return null; yield return null;
    }

    static void Finish(int code)
    {
        EditorApplication.update -= Tick;
        NeonInputBindings.EndValidationInput();
        SessionState.EraseBool(Pending);
        AssetDatabase.AllowAutoRefresh();
        EditorApplication.UnlockReloadAssemblies();
        EditorApplication.Exit(code);
    }
}
