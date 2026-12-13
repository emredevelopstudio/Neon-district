#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Isolated headless integration check; it does not synthesize keyboard input.
[InitializeOnLoad]
public static class NeonPauseValidation
{
    private const string Running = "NeonPauseValidation.Running";
    static NeonPauseValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        try
        {
            foreach (Type type in typeof(NeonPauseValidation).Assembly.GetTypes())
            {
                if (type == typeof(NeonPauseValidation) || !Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
                foreach (string name in new[] { "Flag", "Running", "RunningKey" })
                {
                    FieldInfo field = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (field != null && field.IsLiteral && field.FieldType == typeof(string) &&
                        SessionState.GetBool((string)field.GetRawConstantValue(), false))
                        throw new InvalidOperationException("Another validation is pending: " + type.Name);
                }
            }
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("An open scene has unsaved changes");
            foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
            {
                string normalized = path.Replace('\\', '/');
                if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
                string source = File.ReadAllText(path);
                if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
                if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
                throw new InvalidOperationException("Unisolated runtime PlayerPrefs use: " + path);
            }
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Running, true);
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
            Debug.LogError("PAUSE VALIDATION NOT RUN: " + e.Message);
            EditorApplication.Exit(1);
        }
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Running, false))
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
        else if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
            new GameObject("Pause validation (temporary)").AddComponent<NeonPauseValidationRunner>();
    }
}

public sealed class NeonPauseValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var menu = FindFirstObjectByType<NeonPauseMenu>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
        var villa = car != null ? car.GetComponent<VillaGarageTransition>() : null;
        var map = FindFirstObjectByType<NeonWorldMap>();
        var pause = typeof(NeonPauseMenu).GetMethod("Pause", Private);
        var resume = typeof(NeonPauseMenu).GetMethod("Resume", Private);
        var canPause = typeof(NeonPauseMenu).GetMethod("CanPause", Private);
        var openMap = typeof(NeonWorldMap).GetMethod("OpenMap", Private);
        var closeMap = typeof(NeonWorldMap).GetMethod("CloseMap", Private);
        bool ok = false;
        try
        {
            Check(menu != null && car != null && walker != null && villa != null && map != null &&
                  pause != null && resume != null && canPause != null && openMap != null && closeMap != null,
                  "missing scene components or methods");
            float originalScale = Time.timeScale;
            bool originalAudio = AudioListener.pause, originalCar = car.enabled, originalWalker = walker.enabled;
            Check(originalScale > 0f && originalCar && !walker.IsOnFoot, "unexpected initial scene state");
            openMap.Invoke(map, null);
            Check(map.IsOpen && !(bool)canPause.Invoke(menu, null), "map did not take pause priority");
            closeMap.Invoke(map, null);
            Check(!(bool)canPause.Invoke(menu, null), "map closing frame was not reserved");
        }
        catch (Exception e) { Debug.LogError("PAUSE VALIDATION FAIL: " + e); EditorApplication.Exit(1); yield break; }
        yield return null;
        try
        {
            float originalScale = Time.timeScale;
            bool originalAudio = AudioListener.pause, originalCar = car.enabled, originalWalker = walker.enabled;
            Check((bool)canPause.Invoke(menu, null), "pause remained blocked after map closed");
            pause.Invoke(menu, null);
            Check(NeonPauseMenu.IsPaused && Time.timeScale == 0f && AudioListener.pause && !car.enabled,
                "driving pause did not stop simulation or controls");
            resume.Invoke(menu, null);
            Check(!NeonPauseMenu.IsPaused && Mathf.Approximately(Time.timeScale, originalScale) &&
                  AudioListener.pause == originalAudio && car.enabled == originalCar && walker.enabled == originalWalker,
                  "driving resume did not restore prior states");
            // Main-menu failure must retain control and never change vehicle
            // selection or the old save. The runtime cache here is isolated.
            var selection = car.GetComponent<VillaVehicleSelection>();
            var activeId = typeof(VillaVehicleSelection).GetField("activeId", Private);
            var activate = typeof(NeonPauseMenu).GetMethod("Activate", Private);
            var settings = NeonGameSettings.Instance;
            var changeSetting = typeof(NeonGameSettings).GetMethod("Change", Private);
            Check(selection != null && activeId != null && activate != null, "main-menu test controls missing");
            Check(settings != null && changeSetting != null, "settings not installed");
            changeSetting.Invoke(settings, new object[] { 5, -1 });
            changeSetting.Invoke(settings, new object[] { 7, 1 });
            changeSetting.Invoke(settings, new object[] { 8, 1 });
            changeSetting.Invoke(settings, new object[] { 9, 1 }); // soft -> off
            changeSetting.Invoke(settings, new object[] { 10, 1 });
            changeSetting.Invoke(settings, new object[] { 11, 1 });
            changeSetting.Invoke(settings, new object[] { 12, -1 });
            changeSetting.Invoke(settings, new object[] { 13, -1 });
            changeSetting.Invoke(settings, new object[] { 14, 1 });
            changeSetting.Invoke(settings, new object[] { 15, -1 });
            changeSetting.Invoke(settings, new object[] { 16, -1 });
            var sun = RenderSettings.sun;
            if (sun == null) { var sunObject = GameObject.Find("Sun"); if (sunObject != null) sun = sunObject.GetComponent<Light>(); }
            var drivingCamera = FindFirstObjectByType<PrototypeFollowCamera>();
            Check(sun != null && sun.shadows == LightShadows.None && drivingCamera != null &&
                Mathf.Abs(drivingCamera.GetComponent<Camera>().farClipPlane - 1600f) < .1f &&
                !NeonGameSettings.MinimapEnabled && NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.Settings.v1.Minimap", -1) == 0 &&
                Mathf.Abs(NeonGameSettings.EngineVolume - .9f) < .001f && Mathf.Abs(NeonGameSettings.HornExhaustVolume - .9f) < .001f &&
                NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.Settings.v1.EngineVolume", -1) == 90,
                "shadow, viewing distance or minimap settings did not apply and persist");
            Check(Mathf.Abs(NeonDrivingSound.TyreGain - .9f) < .001f &&
                Mathf.Abs(NeonDrivingSound.EnvironmentGain - .9f) < .001f &&
                NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.Settings.v1.TyreVolume", -1) == 90 &&
                NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.Settings.v1.EnvironmentVolume", -1) == 90,
                "tyre and wind/road volume settings did not apply and persist");
            var additionalCameraData = drivingCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var blurVolume = settings.GetComponentInChildren<UnityEngine.Rendering.Volume>();
            Check(additionalCameraData != null && additionalCameraData.renderPostProcessing && blurVolume != null &&
                blurVolume.sharedProfile != null && blurVolume.sharedProfile.TryGet<UnityEngine.Rendering.Universal.MotionBlur>(out var blur) &&
                blur.intensity.value > 0f && NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.Settings.v1.MotionBlur", -1) == 1,
                "motion blur setting did not create a live URP volume and enable camera postprocessing");
            Check(Mathf.Abs(NeonGameSettings.MasterVolume - .9f) < .001f &&
                  Mathf.Abs(AudioListener.volume - (NeonAudioOutput.TestMuted ? 0f : .9f)) < .001f &&
                  Mathf.Abs(NeonGameSettings.LookSensitivity - 1.1f) < .001f &&
                  car.CurrentHandlingMode == PrototypeCarController.HandlingMode.Simulation &&
                  NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.Settings.v1.DriveMode", -1) == 2,
                "changed settings were not applied and stored in isolated preferences");
            changeSetting.Invoke(settings, new object[] { 5, 1 });
            changeSetting.Invoke(settings, new object[] { 7, -1 });
            changeSetting.Invoke(settings, new object[] { 8, -1 });
            changeSetting.Invoke(settings, new object[] { 9, -1 });
            changeSetting.Invoke(settings, new object[] { 10, -1 });
            changeSetting.Invoke(settings, new object[] { 11, 1 });
            changeSetting.Invoke(settings, new object[] { 12, 1 });
            changeSetting.Invoke(settings, new object[] { 13, 1 });
            changeSetting.Invoke(settings, new object[] { 14, -1 });
            changeSetting.Invoke(settings, new object[] { 15, 1 });
            changeSetting.Invoke(settings, new object[] { 16, 1 });
            Check(!additionalCameraData.renderPostProcessing && blurVolume.weight == 0f,
                "disabling motion blur did not restore camera and volume state");
            var openBindings = typeof(NeonGameSettings).GetMethod("OpenBindings", Private);
            var beginBinding = typeof(NeonGameSettings).GetMethod("BeginBinding", Private);
            var captureBinding = typeof(NeonGameSettings).GetMethod("CaptureBinding", Private);
            var restoreBindings = typeof(NeonGameSettings).GetMethod("RestoreBindings", Private);
            var waiting = typeof(NeonGameSettings).GetField("waitingForBinding", Private);
            var page = typeof(NeonGameSettings).GetField("bindingsOpen", Private);
            Check(openBindings != null && beginBinding != null && captureBinding != null && restoreBindings != null && waiting != null && page != null,
                "binding settings controls missing");
            NeonInputBindings.ResetDefaults();
            openBindings.Invoke(settings, null);
            beginBinding.Invoke(settings, new object[] { (int)NeonInputBindings.Action.DriveForward });
            captureBinding.Invoke(settings, new object[] { KeyCode.Z });
            Check(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward) == KeyCode.Z && (int)waiting.GetValue(settings) == -1,
                "binding settings did not apply captured key");
            beginBinding.Invoke(settings, new object[] { (int)NeonInputBindings.Action.SteerLeft });
            captureBinding.Invoke(settings, new object[] { KeyCode.Z });
            Check(NeonInputBindings.Key(NeonInputBindings.Action.SteerLeft) == KeyCode.A && (int)waiting.GetValue(settings) >= 0,
                "binding settings did not reject conflict");
            Check(settings.HandleBack() && (int)waiting.GetValue(settings) == -1 && (bool)page.GetValue(settings),
                "Escape failed to cancel capture without closing settings");
            Check(settings.HandleBack() && !(bool)page.GetValue(settings), "Escape failed to leave binding page");
            restoreBindings.Invoke(settings, null);
            Check(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward) == KeyCode.W,
                "restore defaults failed");
            string originalId = selection.ActiveVehicleId;
            Vector3 exterior = car.transform.position;
            activeId.SetValue(selection, "unassigned-test-vehicle");
            menu.ShowMainMenu(null);
            Check(menu.MainMenuOpen && NeonPauseMenu.IsPaused && !car.enabled && AudioListener.pause,
                "main menu did not block driving and audio");
            activate.Invoke(menu, new object[] { 0 });
            Check(menu.MainMenuOpen && NeonPauseMenu.IsPaused,
                "opening the save preview must not start the game");
            // The house restore API owns these Sa Cala door tests. The first drive starts outside.
            Check(!menu.StartInHouse() && !villa.InVilla &&
                  selection.ActiveVehicleId == "unassigned-test-vehicle" &&
                  Vector3.Distance(exterior, car.transform.position) < .01f,
                "failed house start did not preserve menu and vehicle state");
            activeId.SetValue(selection, originalId);
            Check(menu.StartInHouse() && !menu.MainMenuOpen && !NeonPauseMenu.IsPaused && villa.InVilla && walker.IsOnFoot,
                "main-menu start did not spawn on foot in the house");
            var door = FindFirstObjectByType<NeonVillaDoor>();
            var character = walker.PlayerTransform.GetComponent<CharacterController>();
            var leftDoor = GameObject.Find("House passage left door");
            Check(door != null && character != null && leftDoor != null &&
                  leftDoor.GetComponent<BoxCollider>() != null && GameObject.Find("House passage right door") == null,
                "automatic single house door or physical collider missing");
            // The dedicated automatic-passage validation walks both sides over
            // frames. This immediate check preserves pause-test coverage of the
            // physical threshold guard and explicit compatibility API.
            // The passage now sits at local x=-8 in the translated/rotated villa.
            character.enabled = false; character.transform.position = VillaInteriorEnvironment.LocalToWorld(new Vector3(-8f, VillaInteriorEnvironment.Level + .06f, 16.3f)); character.enabled = true;
            Physics.SyncTransforms();
            Check(door.TryToggle() && door.IsOpen, "single door could not request opening");
            character.enabled = false; character.transform.position = VillaInteriorEnvironment.LocalToWorld(new Vector3(-8f, VillaInteriorEnvironment.Level + .06f, 14.2f)); character.enabled = true;
            Physics.SyncTransforms();
            Check(!door.TryToggle() && door.IsOpen, "door accepted closing on a player in its threshold");
            character.enabled = false; character.transform.position = VillaInteriorEnvironment.LocalToWorld(new Vector3(-8f, VillaInteriorEnvironment.Level + .06f, 11.8f)); character.enabled = true;
            Physics.SyncTransforms();
            Check(door.TryToggle() && !door.IsOpen, "door could not request closing from garage side");
            character.enabled = false; character.transform.position = VillaInteriorEnvironment.HouseSpawn; character.enabled = true;
            Transform player = walker.PlayerTransform;
            CursorLockMode lockBefore = Cursor.lockState; bool visibleBefore = Cursor.visible;
            pause.Invoke(menu, null);
            Check(NeonPauseMenu.IsPaused && Time.timeScale == 0f && walker.IsOnFoot && walker.enabled &&
                  walker.PlayerTransform == player && !car.enabled, "pause destroyed or re-entered the on-foot player");
            resume.Invoke(menu, null);
            Check(!NeonPauseMenu.IsPaused && walker.IsOnFoot && walker.enabled && walker.PlayerTransform == player &&
                  !car.enabled && Cursor.lockState == lockBefore && Cursor.visible == visibleBefore,
                  "on-foot resume failed to restore player or cursor");
            ok = true;
        }
        catch (Exception e) { Debug.LogError("PAUSE VALIDATION FAIL: " + e); }
        if (ok) Debug.Log("PAUSE VALIDATION PASS: map priority, driving and on-foot pause/resume, main-menu failure preservation, house spawn, single-door API/threshold checks (automatic walking tested separately), settings application and isolated preference write, component/audio/cursor restoration; API-driven, no keyboard, mouse, FMOD listening or visual test");
        EditorApplication.Exit(ok ? 0 : 1);
    }
}
#endif
