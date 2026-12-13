#if UNITY_EDITOR
using System;
using System.IO;
using System.Text.RegularExpressions;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Execute in batch mode WITH -livingCityPilot and WITHOUT -quit. This test
// exercises the production installer and normal visibility-gated population.
[InitializeOnLoad]
public static class CityIntegrationValidation
{
    private const string Running = "LivingCity.IntegrationValidation.Running";
    private const string Started = "LivingCity.IntegrationValidation.Started";
    static CityIntegrationValidation()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.update += Watchdog;
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Integration validation requires batch mode.");
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-livingCityPilot") < 0 ||
            Array.IndexOf(Environment.GetCommandLineArgs(), "-noLivingCity") >= 0)
            throw new InvalidOperationException("Run this test with -livingCityPilot and without -noLivingCity.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Refusing to discard a dirty scene.");
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Another isolated validation is active.");
        try
        {
            ValidateInstallPolicy();
            // The same conservative isolation check used by the visual test:
            // never let this automated session write real game preferences.
            foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
            {
                string name = path.Replace('\\', '/');
                if (name.Contains("/Editor/") || name.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
                string source = File.ReadAllText(path);
                if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
                if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
                throw new InvalidOperationException("Unisolated PlayerPrefs access in " + path);
            }
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Running, true);
            SessionState.SetFloat(Started, (float)EditorApplication.timeSinceStartup);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            Finish(false, "startup: " + error);
            throw;
        }
    }

    private static void ValidateInstallPolicy()
    {
        Assert(CitySimulation.ShouldInstall(false, Array.Empty<string>()), "normal editor/player should install");
        Assert(!CitySimulation.ShouldInstall(true, Array.Empty<string>()), "batch should default to opt-out");
        Assert(CitySimulation.ShouldInstall(true, new[] { "-livingCityPilot" }), "batch pilot flag should install");
        Assert(!CitySimulation.ShouldInstall(false, new[] { "-noLivingCity" }), "normal opt-out ignored");
        Assert(!CitySimulation.ShouldInstall(true, new[] { "-livingCityPilot", "-noLivingCity" }), "opt-out must override batch flag");
    }

    public static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Watchdog()
    {
        if (SessionState.GetBool(Running, false) && EditorApplication.timeSinceStartup - SessionState.GetFloat(Started, 0) > 120f)
            Finish(false, "120-second wall-clock watchdog expired");
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Living City integration QA").AddComponent<CityIntegrationProbe>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            Finish(false, "Play mode ended before integration validation completed");
    }

    public static void Finish(bool pass, string details)
    {
        string result = "LIVING CITY INTEGRATION " + (pass ? "PASS: " : "FAIL: ") + details;
        try
        {
            Directory.CreateDirectory("Projektmaterial/LivingCity");
            File.WriteAllText("Projektmaterial/LivingCity/IntegrationResult.txt", result + Environment.NewLine);
            if (pass) Debug.Log(result); else Debug.LogError(result);
        }
        finally { Cleanup(); EditorApplication.Exit(pass ? 0 : 1); }
    }

    private static void Cleanup()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
        Time.timeScale = 1f;
    }
}

public sealed class CityIntegrationProbe : MonoBehaviour
{
    private CitySimulation simulation, oldSimulation;
    private CitySignalPresentation oldPresentation;
    private Renderer[] oldGreenLenses;
    private Camera view;
    private bool loadedAgain, finished;
    private float readySince = -1f;
    private int firstVehicles, firstPedestrians;
    private const float ObservationSeconds = 10f;

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
        Time.timeScale = 2f;
    }

    private void OnDestroy() { SceneManager.sceneLoaded -= OnSceneLoaded; }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != NeonOpenWorldEditor.ScenePath) return;
        loadedAgain = true;
        simulation = null;
        view = null;
        readySince = -1f;
    }

    private void Update()
    {
        if (finished) return;
        try
        {
            Scene scene = SceneManager.GetActiveScene();
            CityIntegrationValidation.Assert(scene.path == NeonOpenWorldEditor.ScenePath, "wrong active scene");
            CitySimulation[] all = FindObjectsByType<CitySimulation>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            CityIntegrationValidation.Assert(all.Length == 1 && all[0].gameObject.scene == scene, "expected one scene-owned auto-installed simulation, got " + all.Length);
            simulation = all[0];
            CityIntegrationValidation.Assert(simulation.AutomaticPopulation, "automatic population was disabled");
            if (loadedAgain)
            {
                CityIntegrationValidation.Assert(oldSimulation == null && oldPresentation == null, "old scene simulation or signal presentation survived reload");
                foreach (Renderer lens in oldGreenLenses) CityIntegrationValidation.Assert(lens == null, "old dynamic green lens survived scene reload");
            }
            PrepareObserver();
            if (!simulation.Ready) return;
            if (readySince < 0f) readySince = Time.time;
            if (Time.time - readySince < ObservationSeconds) return;
            int vehicles = 0, pedestrians = 0;
            foreach (var vehicle in simulation.Vehicles) if (vehicle != null && vehicle.gameObject.activeInHierarchy) vehicles++;
            foreach (var person in simulation.Pedestrians) if (person != null && person.gameObject.activeInHierarchy) pedestrians++;
            if ((vehicles < 1 || pedestrians < 1) && Time.time - readySince < 20f) return;
            CityIntegrationValidation.Assert(vehicles >= 1 && pedestrians >= 1, "normal visibility-gated auto-population did not create a vehicle and pedestrian");
            ValidateSignals();
            if (!loadedAgain)
            {
                firstVehicles = vehicles; firstPedestrians = pedestrians;
                oldSimulation = simulation;
                oldPresentation = simulation.GetComponent<CitySignalPresentation>();
                var lenses = new System.Collections.Generic.List<Renderer>();
                foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (renderer.gameObject.scene == scene && renderer.gameObject.activeInHierarchy &&
                        renderer.name == "Living City green lens" && renderer.transform.parent != null &&
                        renderer.transform.parent.name.StartsWith("Living City signal head ", StringComparison.Ordinal)) lenses.Add(renderer);
                CityIntegrationValidation.Assert(lenses.Count == 8, "expected eight dynamic green lenses before reload");
                oldGreenLenses = lenses.ToArray();
                int index = SceneUtility.GetBuildIndexByScenePath(NeonOpenWorldEditor.ScenePath);
                CityIntegrationValidation.Assert(index >= 0, "main scene missing from build settings");
                SceneManager.LoadScene(index, LoadSceneMode.Single);
                return;
            }
            finished = true;
            CityIntegrationValidation.Finish(true, "production installer and normal spawn before/after actual scene reload; " +
                "vehicles=" + firstVehicles + "/" + vehicles + ", pedestrians=" + firstPedestrians + "/" + pedestrians +
                ", 8 heads, environment physics=" + CityEnvironmentBridge.Available);
        }
        catch (Exception e) { finished = true; CityIntegrationValidation.Finish(false, e.ToString()); }
    }

    private void PrepareObserver()
    {
        if (view == null) view = Camera.main;
        if (view == null) return;
        var follow = view.GetComponent<PrototypeFollowCamera>();
        if (follow != null) follow.enabled = false;
        // QA only: look at the sky, leaving the player and streaming anchor in place.
        // Production visibility and distance gates remain enabled.
        view.transform.rotation = Quaternion.Euler(-89f, 0f, 0f);
    }

    private void ValidateSignals()
    {
        CitySignalPresentation presentation = simulation.GetComponent<CitySignalPresentation>();
        CityIntegrationValidation.Assert(presentation != null && presentation.ReadyForTraffic && presentation.HeadCount == 8, "missing ready signal presentation or eight heads");
        int heads = 0;
        foreach (Transform child in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (child.gameObject.scene == SceneManager.GetActiveScene() && child.name.StartsWith("Living City signal head ", StringComparison.Ordinal) && child.gameObject.activeInHierarchy) heads++;
        CityIntegrationValidation.Assert(heads == 8, "dynamic head objects != 8");
        int workshop = 0, city40 = 0;
        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string n = r.gameObject.name;
            bool oldWorkshop = n == "Workshop crossing signals" || n == "Workshop signal red" || n == "Workshop signal amber" || n == "Workshop signal green";
            bool oldCity = n == "City40 round red lenses" || n == "City40 round amber lenses" || n == "City40 round green lenses" || n == "City40 Rounded signal housings and posts" || n == "City40 Signal mounting hardware";
            if (!oldWorkshop && !oldCity) continue;
            if (oldWorkshop) workshop++; else city40++;
            CityIntegrationValidation.Assert(!r.enabled, "static original signal renderer remains enabled: " + n);
        }
        CityIntegrationValidation.Assert(workshop > 0, "no workshop signal renderers were inspected");
        Debug.Log("LIVING CITY INTEGRATION originals disabled workshop=" + workshop + " city40=" + city40);
        bool environment = CityEnvironmentBridge.Available;
        CityIntegrationValidation.Assert(presentation.UsesEnvironmentPhysics == environment, "incorrect environment physics binding");
        if (environment)
        {
            CityIntegrationValidation.Assert(FindObjectsByType<CityBreakableSignal>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 0, "duplicate local signal breakables alongside environment physics");
            foreach (Transform visualRoot in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (visualRoot.gameObject.scene != SceneManager.GetActiveScene() || !visualRoot.name.StartsWith("Living City controlled signal ", StringComparison.Ordinal)) continue;
                foreach (Collider collider in visualRoot.GetComponentsInChildren<Collider>(true))
                    CityIntegrationValidation.Assert(!collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy, "duplicate local signal visual collider");
            }
            // The presentation component shares the simulation root with legitimate NPC colliders.
            // Signal-only visual roots and the real pole overlap are checked separately.
            var positions = new[] { new Vector3(-10,0,90), new Vector3(-10,0,110), new Vector3(10,0,90), new Vector3(10,0,110) };
            var slots = new CityEnvironmentBridge.SignalReference[4];
            CityEnvironmentBridge.CollectSignals(positions, slots);
            for (int i = 0; i < slots.Length; i++)
            {
                CityIntegrationValidation.Assert(slots[i] != null && slots[i].ColliderReady, "missing environment signal collider " + i);
                int poles = 0;
                foreach (Collider c in Physics.OverlapSphere(positions[i] + Vector3.up * 1.1f, .05f, ~0, QueryTriggerInteraction.Ignore))
                    if (c != null && c.enabled && !c.isTrigger) poles++;
                CityIntegrationValidation.Assert(poles == 1, "duplicate or missing pole collider at " + positions[i] + ": " + poles);
            }
        }
        else CityIntegrationValidation.Assert(FindObjectsByType<CityBreakableSignal>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 4, "fallback signal physics missing");
    }
}
#endif
