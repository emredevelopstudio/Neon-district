#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Graphical editor-only acceptance. Captures the actual GameView after both a
// gameplay-camera render and an IMGUI repaint; images still require human review.
// Run without -batchmode; optionally specify -neon-race-visual-output <absolute path>.
[InitializeOnLoad]
public static class NeonRaceVisualValidation
{
    private const string Flag = "NeonRaceVisualValidation.Active";
    static NeonRaceVisualValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (Application.isBatchMode) throw new InvalidOperationException("Real GameView screenshots require the graphical editor, not batch mode");
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("Another isolated test is active");
        Type gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        if (gameViewType == null) throw new InvalidOperationException("Unity GameView type unavailable");
        EditorWindow view = EditorWindow.GetWindow(gameViewType);
        if (view == null) throw new InvalidOperationException("Unity GameView could not be opened");
        view.Show(); view.Focus();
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
        {
            var owner = new GameObject("Race actual GameView screenshot validation");
            UnityEngine.Object.DontDestroyOnLoad(owner);
            owner.AddComponent<NeonRaceVisualValidationRunner>();
        }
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
public sealed class NeonRaceVisualValidationRunner : MonoBehaviour
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    [Serializable] private sealed class CaptureResult
    {
        public string track, view, path;
        public bool menuOpen, cameraRendered, uiRepainted, nonblank;
        public int width, height, darkSamples, lightSamples;
    }
    [Serializable] private sealed class Report
    {
        public bool passed, diagnostic, visualReviewRequired;
        public string reason, output;
        public List<CaptureResult> images = new List<CaptureResult>();
    }
    private readonly Report report = new Report();
    private PrototypeCarController car;
    private Rigidbody body;
    private NeonPauseMenu pause;
    private object session;
    private string track, output;
    private int cameraFrame = -1, repaintFrame = -1;
    private bool finished;

    private void OnEnable() { RenderPipelineManager.endCameraRendering += CameraRendered; }
    private void OnDisable() { RenderPipelineManager.endCameraRendering -= CameraRendered; }
    private void CameraRendered(ScriptableRenderContext context, Camera rendered)
    {
        if (rendered != null && rendered.isActiveAndEnabled && rendered.cameraType == CameraType.Game && rendered.targetTexture == null)
            cameraFrame = Time.frameCount;
    }
    private void OnGUI()
    {
        if (Event.current != null && Event.current.type == EventType.Repaint) repaintFrame = Time.frameCount;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static object Field(object target, string name)
    {
        var field = target.GetType().GetField(name, Flags);
        Require(field != null, target.GetType().Name + "." + name + " field missing");
        return field.GetValue(target);
    }
    private static object Invoke(object target, string name, params object[] args)
    {
        var method = target.GetType().GetMethod(name, Flags);
        Require(method != null, target.GetType().Name + "." + name + " method missing");
        try { return method.Invoke(target, args); }
        catch (TargetInvocationException e) { throw e.InnerException ?? e; }
    }
    private bool MenuOpen()
    {
        if (track == "ridge") return ((NeonRidgeSession)session).MenuOpen;
        if (track == "ring") return ((NeonRingSession)session).MenuOpen;
        var property = session.GetType().GetProperty("RaceMenuOpen", Flags);
        Require(property != null, "Suzuka menu property missing");
        return (bool)property.GetValue(session);
    }
    private IEnumerator Start()
    {
        Application.runInBackground = true;
        Exception initializationError = null;
        try
        {
            string requested = null, project = Directory.GetCurrentDirectory();
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-race-visual-output") requested = args[i + 1];
            string allowedRoot = Path.GetFullPath(Path.Combine(project, "Projektmaterial", "Vorschauen"));
            output = string.IsNullOrEmpty(requested)
                ? Path.Combine(allowedRoot, "Rennmenue-Editor-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"))
                : Path.GetFullPath(requested);
            Require(Path.IsPathRooted(output) && output.StartsWith(allowedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
                "Visual results must be placed in a dedicated Projektmaterial/Vorschauen folder");
            Require(!Directory.Exists(output), "Output folder already exists; refusing to overwrite");
            Directory.CreateDirectory(output); report.output = output;
        }
        catch (Exception e) { output = null; initializationError = e; }
        if (initializationError != null) { Finish(false, initializationError.ToString()); yield break; }
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        while (stack.Count > 0 && !finished)
        {
            IEnumerator current = stack.Peek(); object next = null; bool more = false; Exception error = null;
            try { more = current.MoveNext(); if (more) next = current.Current; }
            catch (Exception e) { error = e; }
            if (error != null) { Finish(false, error.ToString()); yield break; }
            if (!more) { (current as IDisposable)?.Dispose(); stack.Pop(); continue; }
            if (next is IEnumerator nested) stack.Push(nested); else yield return next;
        }
        if (!finished) Finish(true, null);
    }
    private IEnumerator Run()
    {
        report.diagnostic = NeonSaveSystem.IsDiagnosticRun;
        Require(report.diagnostic, "Diagnostic save protection inactive");
        string[] tracks = { "ridge", "ring", "suzuka" };
        for (int i = 0; i < tracks.Length; i++)
        {
            if (i > 0)
            {
                Time.timeScale = 1f;
                NeonEditorTestPlayerPrefs.ClearMemory();
                AsyncOperation load = SceneManager.LoadSceneAsync(0, LoadSceneMode.Single);
                Require(load != null, "Scene reload unavailable");
                while (!load.isDone) yield return null;
                yield return null;
            }
            track = tracks[i];
            yield return CaptureTrack(i);
        }
    }
    private IEnumerator CaptureTrack(int index)
    {
        yield return null; yield return null;
        double deadline = Time.realtimeSinceStartupAsDouble + 90d;
        while ((car = FindFirstObjectByType<PrototypeCarController>()) == null ||
               (pause = FindFirstObjectByType<NeonPauseMenu>()) == null || NeonWorldLoading.IsLoading)
        { Require(Time.realtimeSinceStartupAsDouble < deadline, "World initialization timeout"); yield return null; }
        body = car.GetComponent<Rigidbody>(); Require(body != null, "Car Rigidbody missing");
        if (!pause.MainMenuOpen) pause.ShowMainMenu(null);
        Require(pause.MainMenuOpen, "Main menu unavailable");
        Invoke(pause, "ActivateGarageItem", 1);
        Require((bool)Field(pause, "raceWizardOpen"), "Race wizard did not open");
        Invoke(pause, "RaceWizardChoose", index);
        var vehicles = (List<string>)Field(pause, "raceVehicles");
        Require(vehicles.Count > 0, "No available vehicle");
        Invoke(pause, "RaceWizardChoose", 0);
        Invoke(pause, "RaceWizardChoose", 0);
        Require((bool)Field(pause, "raceWizardOpen") && (int)Field(pause, "raceStep") == 3, "Race confirmation view unavailable");
        yield return Capture("wizard");
        Require((bool)Field(pause, "raceWizardOpen") && (int)Field(pause, "raceStep") == 3, "Wizard closed during capture");
        Invoke(pause, "Resume");
        yield return null;
        if (track == "ridge")
        {
            session = car.GetComponent<NeonRidgeSession>();
            Require(session != null && (bool)Invoke(session, "OpenFastTravelEntrance"), "Ridge choice menu could not open");
        }
        else if (track == "ring")
        {
            session = car.GetComponent<NeonRingSession>();
            Require(session != null && (bool)Invoke(session, "OpenFastTravelEntrance"), "Ring choice menu could not open");
        }
        else
        {
            session = FindFirstObjectByType<NeonSuzukaLapTimer>();
            Require(session != null, "Suzuka timing component missing");
            body.position = NeonSuzukaCircuit.Entrance + Vector3.up * .8f;
            body.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            body.linearVelocity = body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
            Invoke(session, "OpenRaceMenu");
        }
        Require(MenuOpen(), "Actual circuit selection did not open");
        yield return Capture("entry");
        Require(MenuOpen(), "Circuit selection closed during capture");
        Invoke(session, track == "ridge" ? "ContinueDriving" : track == "ring" ? "CloseMenu" : "CloseRaceMenu");
        Require(!MenuOpen(), "Continue did not close circuit selection");
    }
    private IEnumerator EndOfFrameCapture(Action<Texture2D, string> completed)
    {
        yield return new WaitForEndOfFrame();
        Texture2D image = null; string error = null;
        try { image = ScreenCapture.CaptureScreenshotAsTexture(); }
        catch (Exception e) { error = e.Message; }
        completed(image, error);
    }
    private IEnumerator Capture(string view)
    {
        var item = new CaptureResult { track = track, view = view, menuOpen = true };
        report.images.Add(item);
        string filename = "NeonRace-" + track + "-" + view + ".png";
        double deadline = Time.realtimeSinceStartupAsDouble + 25d;
        int since = Time.frameCount;
        string failure = "No real GameView camera frame and IMGUI repaint";
        while (Time.realtimeSinceStartupAsDouble < deadline)
        {
            item.cameraRendered = cameraFrame >= since; item.uiRepainted = repaintFrame >= since;
            if (!item.cameraRendered || !item.uiRepainted) { yield return null; continue; }
            Texture2D image = null; string issue = null; bool complete = false;
            Coroutine attempt = StartCoroutine(EndOfFrameCapture((texture, error) => { image = texture; issue = error; complete = true; }));
            while (!complete && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            if (!complete) { StopCoroutine(attempt); failure = "No end-of-frame callback from GameView"; break; }
            bool saved = false;
            try
            {
                if (image == null || image.width < 100 || image.height < 100) failure = issue ?? "GameView screenshot unavailable";
                else
                {
                    item.width = image.width; item.height = image.height;
                    var pixels = image.GetPixels32();
                    for (int i = 0; i < pixels.Length; i += Math.Max(1, pixels.Length / 4000))
                    {
                        int luma = pixels[i].r + pixels[i].g + pixels[i].b;
                        if (luma < 60) item.darkSamples++; if (luma > 140) item.lightSamples++;
                    }
                    item.nonblank = item.darkSamples > 5 && item.lightSamples > 5;
                    if (!item.nonblank) failure = "Captured GameView image is blank or lacks contrast";
                    else { item.path = Path.Combine(output, filename); File.WriteAllBytes(item.path, image.EncodeToPNG()); saved = true; }
                }
            }
            catch (Exception e) { failure = "GameView capture/readback failed: " + e.Message; }
            finally { if (image != null) Destroy(image); }
            if (saved) { Debug.Log("NEON RACE VISUAL CAPTURE " + item.path + " (human review required)"); yield break; }
            item.darkSamples = item.lightSamples = 0;
            yield return null;
        }
        throw new InvalidOperationException(track + "/" + view + ": " + failure);
    }
    private void Finish(bool pass, string reason)
    {
        if (finished) return;
        finished = true; report.passed = pass; report.reason = reason; report.visualReviewRequired = pass;
        if (!string.IsNullOrEmpty(output) && Directory.Exists(output))
            File.WriteAllText(Path.Combine(output, "NeonRace-Editor-Visual.json"), JsonUtility.ToJson(report, true));
        Debug.Log((pass ? "NEON RACE VISUAL CAPTURES PASS (human review required) " : "NEON RACE VISUAL FAIL ") + (reason ?? output));
        NeonRaceVisualValidation.Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
