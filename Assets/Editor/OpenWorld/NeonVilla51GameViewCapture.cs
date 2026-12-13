#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Automated screenshots of the actual OpenWorld Playmode GameView and its
// existing first-person camera/OnGUI. The walker is moved to collision-checked
// test positions; this is not a real keyboard or native-player test.
[InitializeOnLoad]
public static class NeonVilla51GameViewCapture
{
    private const string Running = "NeonVilla51GameViewCapture.Running";
    private static double deadline;
    private static bool finished;
    private static bool lastPass;
    static NeonVilla51GameViewCapture()
    {
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.update += CheckDeadline;
    }

    [MenuItem("Neon District/Tests/Villa 5.1 GameView screenshots")]
    public static void Run()
    {
        if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("A foreground graphics-enabled Unity Editor is required: WaitForEndOfFrame and real GameView screenshots do not work in batch mode.");
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-muteaudio") < 0 || Array.IndexOf(args, "-neon-mute-audio") < 0)
            throw new InvalidOperationException("Start the isolated Editor with -muteaudio -neon-mute-audio for silent tests.");
        if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Another Playmode or isolated test session is active.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene: screenshot session cancelled.");
        foreach (Type type in typeof(NeonVilla51GameViewCapture).Assembly.GetTypes())
        {
            if (!Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
            foreach (string fieldName in new[] { "Flag", "Running", "RunningKey" })
            {
                FieldInfo field = type.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null && field.IsLiteral && field.FieldType == typeof(string) &&
                    SessionState.GetBool((string)field.GetRawConstantValue(), false))
                    throw new InvalidOperationException("Another Editor test is pending: " + type.Name);
            }
        }
        // Fail closed if a runtime script might write the real PlayerPrefs.
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string code = File.ReadAllText(path);
            if (Regex.IsMatch(code, @"\bPlayerPrefs\s*\.") &&
                (!code.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") || code.Contains("UnityEngine.PlayerPrefs")))
                throw new InvalidOperationException("Unisolated PlayerPrefs: " + path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            deadline = EditorApplication.timeSinceStartup + 90;
            finished = false;
            new GameObject("TEMP Villa51 real GameView capture").AddComponent<NeonVilla51GameViewCaptureRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }

    private static void CheckDeadline()
    {
        if (!SessionState.GetBool(Running, false) || !EditorApplication.isPlaying || finished || deadline <= 0) return;
        if (EditorApplication.timeSinceStartup <= deadline) return;
        Finish(false, "Timed out waiting for GameView rendering; select/focus the Game tab and retry in a foreground Editor.");
    }

    public static void Finish(bool pass, string message)
    {
        if (finished) return;
        finished = true;
        lastPass = pass;
        if (pass) Debug.Log("VILLA 5.1 GAMEVIEW CAPTURE PASS: " + message);
        else Debug.LogError("VILLA 5.1 GAMEVIEW CAPTURE FAIL: " + message);
        EditorApplication.isPlaying = false;
    }

    private static void Cleanup()
    {
        // Do not disarm until OnDisable/OnDestroy have finished in Playmode.
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        deadline = 0;
        finished = false;
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-executeMethod") >= 0)
            EditorApplication.Exit(lastPass ? 0 : 1);
    }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonVilla51GameViewCaptureRunner : MonoBehaviour
{
    private EditorWindow testGameView;
    private PropertyInfo gameViewSizeProperty;
    private int originalGameViewSizeIndex = -1;
    private string folder;
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private Camera gameplayCamera;
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    private IEnumerator Start()
    {
        IEnumerator work = RunTest();
        while (true)
        {
            bool more = false;
            Exception failure = null;
            try { more = work.MoveNext(); } catch (Exception e) { failure = e; }
            if (failure != null)
            {
                CloseTemporaryGameView();
                NeonVilla51GameViewCapture.Finish(false, failure.ToString());
                yield break;
            }
            if (!more) yield break;
            yield return work.Current;
        }
    }

    private IEnumerator RunTest()
    {
        Application.runInBackground = true;
        Type viewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        Check(viewType != null, "Unity GameView class unavailable.");
        testGameView = (EditorWindow)ScriptableObject.CreateInstance(viewType);
        testGameView.titleContent = new GUIContent("Neon Villa 5.1 – echte Spielkamera");
        testGameView.position = new Rect(40, 40, 1280, 760);
        testGameView.ShowUtility();
        // Use the real 16:9 GameView aspect without a fixed oversized output.
        // This temporary view restores its earlier setting on cleanup; its
        // actual captured pixels are checked and reported without upscaling.
        gameViewSizeProperty = viewType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Check(gameViewSizeProperty != null && gameViewSizeProperty.CanRead && gameViewSizeProperty.CanWrite,
              "GameView size selector unavailable; cannot verify 16:9.");
        originalGameViewSizeIndex = (int)gameViewSizeProperty.GetValue(testGameView);
        gameViewSizeProperty.SetValue(testGameView, 1);
        testGameView.Focus();
        Debug.Log("VILLA 5.1 GAMEVIEW PHASE: wait for runtime installation; timeScale=" + Time.timeScale);
        // The real start menu pauses time in GUI mode. Never wait for a physics
        // tick before StartInHouse() has resumed that menu.
        yield return null; yield return null;
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "Preference isolation missing.");
        MethodInfo isolated = typeof(NeonSaveSystem).GetMethod("IsIsolatedTest", BindingFlags.Static | BindingFlags.NonPublic);
        Check(isolated != null && (bool)isolated.Invoke(null, null), "Save-system isolation missing.");
        // Unity audio is muted by command line; stop the separate optional FMOD
        // engine test component too. Only this temporary Playmode is affected.
        foreach (M4F82FmodEngine fmod in FindObjectsByType<M4F82FmodEngine>(FindObjectsSortMode.None)) fmod.enabled = false;
        AudioListener.volume = 0f;
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        walker = FindFirstObjectByType<GarageFirstPerson>();
        selection = FindFirstObjectByType<VillaVehicleSelection>();
        var owned = FindFirstObjectByType<GarageVehicleCollection>();
        Check(owned != null && owned.TryAddOwnedVehicle("bugatti_chiron") && owned.TryAddOwnedVehicle("lamborghini_svj"), "Isolated test vehicles missing.");
        Debug.Log("VILLA 5.1 GAMEVIEW PHASE: start normal house session; paused=" + NeonPauseMenu.IsPaused + ", timeScale=" + Time.timeScale);
        Check(pause != null && transition != null && walker != null && selection != null && pause.StartInHouse() &&
              transition.InVilla && walker.IsOnFoot && walker.PlayerTransform != null, "Real villa entry failed.");
        Check(Time.timeScale > 0f, "House start did not resume time; cannot await physics.");
        Debug.Log("VILLA 5.1 GAMEVIEW PHASE: house entered; timeScale=" + Time.timeScale);
        var daylight = FindFirstObjectByType<NeonCityLighting>();
        Check(daylight != null, "OpenWorld daylight controller missing.");
        daylight.SetNight(false); // only this unsaved test Playmode
        Check(!daylight.IsNight, "OpenWorld daylight preset did not activate.");
        var stopMouseLook = typeof(GarageFirstPerson).GetMethod("SetLooking", BindingFlags.Instance | BindingFlags.NonPublic);
        var pitchField = typeof(GarageFirstPerson).GetField("pitch", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(stopMouseLook != null && pitchField != null, "Walking-camera controls unavailable.");
        stopMouseLook.Invoke(walker, new object[] { false });
        yield return null; yield return new WaitForFixedUpdate();
        gameplayCamera = walker.PlayerTransform.GetComponentInChildren<Camera>(true);
        Check(gameplayCamera != null && gameplayCamera == Camera.main && gameplayCamera.isActiveAndEnabled,
              "Existing on-foot main gameplay camera missing.");
        Check(VillaInteriorEnvironment.ParkingPlaces.Length == 6 && selection.ParkedCount == 5,
              "Expected six actual bay anchors and six diagnostic owned vehicles.");
        Check(walker.TryTransferFoot(VillaInteriorEnvironment.LocalToWorld(new Vector3(0f, .12f, 12f)), VillaInteriorEnvironment.WorldRotation * Quaternion.Euler(0f, 180f, 0f)),
              "Collision-checked overview viewpoint is blocked.");
        pitchField.SetValue(walker, 0f);
        gameplayCamera.transform.localRotation = Quaternion.identity;
        for (int i = 0; i < 8; i++) yield return null;
        Check(Screen.width >= 600 && Screen.height > 0 && Mathf.Abs((float)Screen.width / Screen.height - 16f / 9f) < .02f,
              "Actual GameView is below 600 pixels wide or not 16:9: " + Screen.width + "x" + Screen.height);
        Check(Mathf.Abs(gameplayCamera.fieldOfView - 78f) < .1f, "The actual garage foot-camera FOV is not active.");
        // Let the real welcome message expire naturally; Say() uses game time.
        FieldInfo noticeUntilField = typeof(VillaGarageTransition).GetField("noticeUntil", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(noticeUntilField != null, "Welcome notice timing unavailable.");
        float noticeUntil = (float)noticeUntilField.GetValue(transition);
        Debug.Log("VILLA 5.1 GAMEVIEW PHASE: waiting for welcome notice until game time " + noticeUntil);
        while (Time.time <= noticeUntil + .1f) yield return null;
        folder = Path.Combine("Projektmaterial", "Vorschauen", "Villa51_GameView_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        testGameView.Focus();
        Debug.Log("VILLA 5.1 GAMEVIEW PHASE: waiting for overview frame");
        yield return new WaitForEndOfFrame();
        SaveFrame("01-sechs-stellplaetze.png");

        // Aim at a real owned parked C63 collider; use the same 3-m raycast as
        // the real prompt. No synthetic HUD text or extra vehicle is created.
        var display = GameObject.Find("Villa parked - c63_coupe");
        var target = display != null ? display.GetComponent<BoxCollider>() : null;
        Check(target != null, "The owned C63 display collider is missing.");
        Vector3 foot = target.transform.position + target.transform.rotation * new Vector3(0f, .06f, 2.7f);
        foot.y = VillaInteriorEnvironment.Level + .06f;
        Check(walker.TryTransferFoot(foot, Quaternion.Euler(0, 180, 0)), "Collision-checked target viewpoint is blocked.");
        Vector3 delta = target.bounds.center - gameplayCamera.transform.position;
        float yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(delta.y, new Vector2(delta.x, delta.z).magnitude) * Mathf.Rad2Deg;
        walker.PlayerTransform.rotation = Quaternion.Euler(0, yaw, 0);
        pitchField.SetValue(walker, pitch);
        gameplayCamera.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
        Physics.SyncTransforms();
        for (int i = 0; i < 3; i++) yield return null;
        Check(walker.TryGetAimedVehicle(out string aimed) && aimed == "c63_coupe", "Actual gameplay ray does not target the owned C63 within range.");
        Check(!walker.VehicleMenuOpen && walker.IsOnFoot, "Walking context or vehicle menu state changed.");
        testGameView.Focus();
        yield return new WaitForEndOfFrame();
        SaveFrame("02-tab-fahrzeugauswahl.png");
        // Use the real aimed-vehicle action to show the actual runtime menu;
        // this is not represented as a physical keyboard test.
        Check(walker.TryOpenAimedVehicle(), "Aimed vehicle menu could not be opened.");
        yield return new WaitForEndOfFrame();
        SaveFrame("03-fahrzeugmenue.png");
        CloseTemporaryGameView();
        NeonVilla51GameViewCapture.Finish(true, Path.GetFullPath(folder) +
            "; actual OpenWorld daytime GameView + existing on-foot camera and OnGUI; six diagnostic owned vehicles; positions/aim set by API, no keyboard or native Windows player interaction.");
    }

    private void CloseTemporaryGameView()
    {
        if (testGameView == null) return;
        try
        {
            if (gameViewSizeProperty != null && originalGameViewSizeIndex >= 0)
                gameViewSizeProperty.SetValue(testGameView, originalGameViewSizeIndex);
        }
        finally { testGameView.Close(); testGameView = null; }
    }

    private void OnDestroy() { CloseTemporaryGameView(); }
    private void SaveFrame(string file)
    {
        Texture2D screenshot = ScreenCapture.CaptureScreenshotAsTexture();
        Check(screenshot != null && screenshot.width > 0 && screenshot.height > 0, "GameView screenshot was empty.");
        try
        {
            Check(screenshot.width >= 600 && screenshot.height > 0 && Mathf.Abs((float)screenshot.width / screenshot.height - 16f / 9f) < .02f,
                  "Captured frame is below 600 pixels wide or not 16:9: " + screenshot.width + "x" + screenshot.height);
            string path = Path.Combine(folder, file);
            Check(!File.Exists(path), "Capture would overwrite an existing image: " + path);
            File.WriteAllBytes(path, screenshot.EncodeToPNG());
            Debug.Log("VILLA 5.1 GAMEVIEW FRAME " + path + ": " + screenshot.width + "x" + screenshot.height +
                      "; camera=" + gameplayCamera.transform.position.ToString("F2") + ", fov=" + gameplayCamera.fieldOfView.ToString("F1"));
        }
        finally { Destroy(screenshot); }
    }
}
#endif