#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// A foreground GameView observes legacy Input.GetKeyDown events. Optional
// Windows SendInput automation is enabled only by -neon-villa32-auto-keys.
// Test setup moves only the isolated player; this is not a manual drive test.
[InitializeOnLoad]
public static class NeonVillaTabNativeValidation
{
    private const string Running = "NeonVillaTabNativeValidation.Running";
    static NeonVillaTabNativeValidation() { EditorApplication.playModeStateChanged += Changed; }
    [MenuItem("Neon District/Tests/Villa 3.2 native TAB Eingabe")]
    public static void Run()
    {
        if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Native keyboard test requires a free, foreground Editor session.");
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-muteaudio") < 0 || Array.IndexOf(args, "-neon-mute-audio") < 0)
            throw new InvalidOperationException("Both -muteaudio and -neon-mute-audio are required.");
        if (Array.IndexOf(args, "-neon-villa32-auto-keys") >= 0 && Application.platform != RuntimePlatform.WindowsEditor)
            throw new InvalidOperationException("Automated native key input requires the Windows Editor.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene changes: test cancelled.");
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source = File.ReadAllText(path);
            if (Regex.IsMatch(source, @"\bPlayerPrefs\s*\.") &&
                (!source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") || source.Contains("UnityEngine.PlayerPrefs")))
                throw new InvalidOperationException("Unisolated PlayerPrefs: " + path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        try { EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true; }
        catch { Cleanup(); throw; }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP native villa TAB test").AddComponent<NeonVillaTabNativeValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    private static void Cleanup()
    {
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
    }
    public static void Finish(bool pass, string reason)
    {
        Debug.Log("VILLA TAB NATIVE " + (pass ? "PASS: " : "FAIL: ") + reason);
        EditorApplication.isPlaying = false;
    }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonVillaTabNativeValidationRunner : MonoBehaviour
{
    private static readonly string[] Ids = { "c63_coupe", "bmw_m4_f82", "bmw_m4_g82", "bmw" };
    private EditorWindow testGameView;
    private GarageFirstPerson testWalker;
    private bool AutoKeys => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-villa32-auto-keys") >= 0;
    private string mainWindowTitle;
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int dx, dy; public uint mouseData, flags, time; public UIntPtr extraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort key, scan; public uint flags, time; public UIntPtr extraInfo; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData { [FieldOffset(0)] public MouseInput mouse; [FieldOffset(0)] public KeyboardInput keyboard; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput { public uint type; public InputData data; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, NativeInput[] inputs, int size);

    // Focus the known test GameView only while the same Unity process already
    // owns the OS foreground. Strict main-window and GameView checks still run
    // after this request and again immediately before any native input.
    private void FocusTestGameViewFromOwnProcess()
    {
        Check(Application.platform == RuntimePlatform.WindowsEditor && testGameView != null,
              "native input aborted: test GameView unavailable");
        IntPtr window = GetForegroundWindow();
        Check(window != IntPtr.Zero, "native input aborted: no foreground window");
        GetWindowThreadProcessId(window, out uint pid);
        Check(pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id,
              "native input aborted: foreground does not belong to this Unity process");
        Check(GetForegroundWindow() == window, "native input aborted: foreground changed before GameView focus");
        testGameView.Focus();
    }

    private void ReleaseWalkingMouseLook()
    {
        if (testWalker == null || !testWalker.IsOnFoot || testWalker.VehicleMenuOpen) return;
        var looking = typeof(GarageFirstPerson).GetField("looking", BindingFlags.Instance | BindingFlags.NonPublic);
        var setLooking = typeof(GarageFirstPerson).GetMethod("SetLooking", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(looking != null && setLooking != null, "test mouse-look control missing");
        if ((bool)looking.GetValue(testWalker)) setLooking.Invoke(testWalker, new object[] { false });
    }

    private IEnumerator WaitForOwnGameView()
    {
        float deadline = Time.realtimeSinceStartup + 60f;
        int lastState = -1;
        while (Time.realtimeSinceStartup < deadline)
        {
            ReleaseWalkingMouseLook();
            IntPtr window = GetForegroundWindow();
            uint pid = 0;
            if (window != IntPtr.Zero) GetWindowThreadProcessId(window, out pid);
            bool ownPid = window != IntPtr.Zero && pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            var title = new StringBuilder(256);
            if (ownPid) GetWindowText(window, title, title.Capacity);
            IntPtr mainWindow = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            bool ownMainWindow = ownPid && mainWindow != IntPtr.Zero && window == mainWindow;
            if (ownMainWindow && mainWindowTitle == null && title.Length > 0) mainWindowTitle = title.ToString();
            bool ownTitle = ownMainWindow && mainWindowTitle != null && title.ToString() == mainWindowTitle;
            int state = (ownPid ? 1 : 0) | (ownMainWindow ? 2 : 0) | (ownTitle ? 4 : 0);
            if (state != lastState)
            {
                Debug.Log("VILLA TAB FOCUS ownPid=" + ownPid + " ownMainWindow=" + ownMainWindow + " ownTitle=" + ownTitle);
                lastState = state;
            }
            if (ownPid)
            {
                if (ownMainWindow && ownTitle && EditorWindow.focusedWindow == testGameView && GetForegroundWindow() == window)
                    yield break;
                FocusTestGameViewFromOwnProcess();
                yield return null;
                // The focused GameView may have a different HWND: resample PID,
                // title and Editor focus on the next iteration before proceeding.
            }
            else yield return null;
        }
        throw new InvalidOperationException("native input aborted: own foreground GameView not confirmed within 60 seconds");
    }

    private void SendGuardedKey(KeyCode key, string phase)
    {
        Check(Application.platform == RuntimePlatform.WindowsEditor && testGameView != null &&
              EditorWindow.focusedWindow == testGameView, "native input aborted: test GameView is not focused");
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "native input aborted: preference isolation missing");
        var isolatedSave = typeof(NeonSaveSystem).GetMethod("IsIsolatedTest", BindingFlags.Static | BindingFlags.NonPublic);
        Check(isolatedSave != null && (bool)isolatedSave.Invoke(null, null), "native input aborted: save isolation missing");
        CheckCentralMute();
        IntPtr window = GetForegroundWindow();
        Check(window != IntPtr.Zero, "native input aborted: no foreground window");
        GetWindowThreadProcessId(window, out uint pid);
        var title = new StringBuilder(256);
        GetWindowText(window, title, title.Capacity);
        IntPtr mainWindow = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
        Check(pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id && mainWindow != IntPtr.Zero &&
              window == mainWindow && mainWindowTitle != null && title.ToString() == mainWindowTitle,
              "native input aborted: foreground HWND is not the confirmed Unity main window");
        ushort virtualKey = key == KeyCode.Tab ? (ushort)0x09 : key == KeyCode.Escape ? (ushort)0x1B :
                            key == KeyCode.Return ? (ushort)0x0D : (ushort)0;
        Check(virtualKey != 0, "native input aborted: unsupported key");
        var inputs = new[] {
            new NativeInput { type = 1, data = new InputData { keyboard = new KeyboardInput { key = virtualKey } } },
            new NativeInput { type = 1, data = new InputData { keyboard = new KeyboardInput { key = virtualKey, flags = 2 } } }
        };
        // Never steal focus or activate another window. Recheck immediately before sending.
        Check(GetForegroundWindow() == window && window == System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle &&
              EditorWindow.focusedWindow == testGameView,
              "native input aborted: foreground changed before SendInput");
        Check(SendInput(2, inputs, Marshal.SizeOf(typeof(NativeInput))) == 2, "native input injection failed");
        Debug.Log("VILLA TAB AUTO KEY " + phase + " key=" + key + " hwnd=" + window + " pid=" + pid);
    }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    // Validate real output state without disabling components or starting audio systems.
    private static void CheckCentralMute()
    {
        Check(NeonAudioOutput.TestMuted && NeonAudioOutput.OutputMuted && Mathf.Approximately(AudioListener.volume, 0f),
              "native input aborted: central test output mute is inactive");
        Type[] privateEngines = { typeof(M4F82FmodEngine), typeof(C63RVW204FmodEngine),
            typeof(M3E92V22FmodEngine), typeof(M4G82KCMIR0FmodEngine), typeof(SVJFmodEngine) };
        var components = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Type engineType in privateEngines)
        {
            var coreField = engineType.GetField("coreSystem", BindingFlags.Instance | BindingFlags.NonPublic);
            Check(coreField != null && coreField.FieldType == typeof(FMOD.System),
                  "native input aborted: private FMOD core field unavailable: " + engineType.Name);
            foreach (var component in components)
            {
                if (component == null || !engineType.IsInstanceOfType(component)) continue;
                var core = (FMOD.System)coreField.GetValue(component);
                if (core.hasHandle()) CheckMasterMuted(core, engineType.Name);
            }
        }
        if (FMODUnity.RuntimeManager.IsInitialized)
            CheckMasterMuted(FMODUnity.RuntimeManager.CoreSystem, "FMOD runtime");
    }

    private static void CheckMasterMuted(FMOD.System system, string name)
    {
        Check(system.hasHandle(), "native input aborted: FMOD handle unavailable: " + name);
        Check(system.getMasterChannelGroup(out var master) == FMOD.RESULT.OK,
              "native input aborted: FMOD master unavailable: " + name);
        Check(master.getMute(out bool muted) == FMOD.RESULT.OK && muted,
              "native input aborted: FMOD master not muted: " + name);
    }
    private static void PlaceAndAim(GarageFirstPerson walker, BoxCollider target)
    {
        var player = walker.PlayerTransform;
        var controller = player.GetComponent<CharacterController>();
        var view = player.GetComponentInChildren<Camera>();
        Check(controller != null && view != null, "walking camera/controller missing");
        controller.enabled = false;
        player.position = target.transform.position + new Vector3(0f, .06f, 2.7f);
        controller.enabled = true;
        Vector3 delta = target.bounds.center - view.transform.position;
        float yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(delta.y, new Vector2(delta.x, delta.z).magnitude) * Mathf.Rad2Deg;
        player.rotation = Quaternion.Euler(0f, yaw, 0f);
        var pitchField = typeof(GarageFirstPerson).GetField("pitch", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(pitchField != null, "walking camera pitch missing");
        pitchField.SetValue(walker, pitch); view.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        Physics.SyncTransforms();
    }
    private IEnumerator Start()
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(RunTest());
        while (stack.Count > 0)
        {
            IEnumerator test = stack.Peek();
            bool more = false; Exception failure = null;
            try { more = test.MoveNext(); } catch (Exception error) { failure = error; }
            if (failure != null) { NeonVillaTabNativeValidation.Finish(false, failure.ToString()); yield break; }
            if (!more) { stack.Pop(); continue; }
            if (test.Current is IEnumerator nested) { stack.Push(nested); continue; }
            yield return test.Current;
        }
    }
    private IEnumerator AwaitKey(KeyCode key, string phase)
    {
        Debug.Log("VILLA TAB NATIVE READY " + phase + " key=" + key);
        if (AutoKeys)
        {
            yield return WaitForOwnGameView();
            SendGuardedKey(key, phase);
            yield return null;
        }
        float deadline = Time.realtimeSinceStartup + 120f;
        while (!Input.GetKeyDown(key) && Time.realtimeSinceStartup < deadline) yield return null;
        Check(Input.GetKeyDown(key), "timeout waiting for actual Unity key input: " + phase);
    }
    private IEnumerator RunTest()
    {
        Application.runInBackground = true;
        var gameType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        Check(gameType != null, "Unity GameView unavailable");
        var dockedProperty = typeof(EditorWindow).GetProperty("docked", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Check(dockedProperty != null && dockedProperty.PropertyType == typeof(bool), "cannot verify docked GameView");
        foreach (var candidate in Resources.FindObjectsOfTypeAll(gameType))
        {
            var view = candidate as EditorWindow;
            if (view == null || !(bool)dockedProperty.GetValue(view)) continue;
            Check(testGameView == null, "multiple docked GameViews; test cannot select one safely");
            testGameView = view;
        }
        Check(testGameView != null, "no existing docked GameView available");
        // The start menu can pause physics, so do not wait for FixedUpdate
        // until StartInHouse has resumed the scene.
        yield return null; yield return null;
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preference isolation missing");
        var saveCheck = typeof(NeonSaveSystem).GetMethod("IsIsolatedTest", BindingFlags.Static | BindingFlags.NonPublic);
        Check(saveCheck != null && (bool)saveCheck.Invoke(null, null), "save-system isolation missing");
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        var menu = FindFirstObjectByType<GarageVehicleUI>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        Check(pause != null && walker != null && selection != null && menu != null && transition != null, "systems missing");
        CheckCentralMute();
        Debug.Log("VILLA TAB setup uses automated player positioning; input mode=" + (AutoKeys ? "Windows SendInput automation" : "external keyboard"));
        Check(pause.StartInHouse() && transition.InVilla && walker.IsOnFoot && selection.ActiveVehicleId == "bmw", "garage setup failed");
        testWalker = walker;
        ReleaseWalkingMouseLook();
        var exit = typeof(GarageFirstPerson).GetMethod("ExitCar", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(exit != null, "normal exit method missing");
        yield return null; yield return new WaitForFixedUpdate();
        foreach (string id in Ids)
        {
            var display = GameObject.Find("Villa parked - " + id);
            var box = display != null ? display.GetComponent<BoxCollider>() : null;
            Check(box != null, id + ": owned parked target missing");
            PlaceAndAim(walker, box); yield return null;
            Check(walker.TryGetAimedVehicle(out string aimed) && aimed == id, id + ": target rig not aimed");
            string before = selection.ActiveVehicleId; Vector3 position = selection.transform.position;
            yield return AwaitKey(KeyCode.Tab, id + " OPEN");
            Check(menu.IsOpen && menu.SelectedVehicleId == id && selection.ActiveVehicleId == before,
                  id + ": native TAB did not open the aimed preview immediately or changed identity");
            yield return null; yield return AwaitKey(KeyCode.Tab, id + " REPEAT");
            Check(menu.IsOpen && menu.SelectedVehicleId == id && selection.ActiveVehicleId == before,
                  id + ": repeated TAB changed the open selection");
            yield return null; yield return AwaitKey(KeyCode.Escape, id + " CANCEL");
            yield return new WaitForEndOfFrame();
            Check(!menu.IsOpen && !NeonPauseMenu.IsPaused && selection.ActiveVehicleId == before &&
                  Vector3.Distance(selection.transform.position, position) < .01f,
                  id + ": native Escape changed vehicle or activated global pause");
            yield return null; PlaceAndAim(walker, box); yield return AwaitKey(KeyCode.Tab, id + " REOPEN");
            Check(menu.IsOpen && menu.SelectedVehicleId == id, id + ": native TAB failed to reopen");
            yield return null; yield return AwaitKey(KeyCode.Return, id + " ENTER");
            Check(!menu.IsOpen && !walker.IsOnFoot && transition.InVilla && selection.ActiveVehicleId == id,
                  id + ": native Enter failed to enter the selected garage car");
            yield return null; yield return AwaitKey(KeyCode.Tab, id + " DRIVING GUARD");
            Check(!menu.IsOpen && !walker.IsOnFoot && selection.ActiveVehicleId == id, id + ": native TAB acted while driving");
            exit.Invoke(walker, null);
            ReleaseWalkingMouseLook();
            yield return null;
            Check(walker.IsOnFoot, id + ": normal exit from parked vehicle failed");
            Debug.Log("VILLA TAB NATIVE MODEL PASS " + id + ": native TAB, repeat, Escape and Enter observed by legacy Input");
        }
        NeonVillaTabNativeValidation.Finish(true, "all four owned models; actual Unity key events; " + (AutoKeys ? "automated Windows SendInput" : "externally supplied input") + "; automated player positioning, no manual drive test");
    }
}
#endif
