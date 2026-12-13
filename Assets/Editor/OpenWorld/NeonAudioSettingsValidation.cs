#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class NeonAudioSettingsValidation
{
    private const string Running = "NeonAudioSettingsValidation.Running";
    static NeonAudioSettingsValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode ||
            SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Another play/test session is active.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene changes.");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        if (!Application.isBatchMode)
        {
            var gameView = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (gameView != null) EditorWindow.GetWindow(gameView).Focus();
        }
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            var runner = new GameObject("Audio settings validation");
            UnityEngine.Object.DontDestroyOnLoad(runner);
            runner.AddComponent<NeonAudioSettingsValidationRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode) Clear();
    }
    private static void Clear()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
    public static void Finish(bool passed, string detail)
    {
        if (passed) Debug.Log("AUDIO SETTINGS PASS: " + detail);
        else Debug.LogError("AUDIO SETTINGS FAIL: " + detail);
        Clear();
        EditorApplication.Exit(passed ? 0 : 1);
    }
}

public sealed class NeonAudioSettingsValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Prefix = "NeonDistrict.Settings.v1.";
    private FMOD.System testSystem;
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private static object Call(NeonGameSettings settings, string method, params object[] args)
        => typeof(NeonGameSettings).GetMethod(method, Private).Invoke(settings, args);

    private IEnumerator Start()
    {
        Application.runInBackground = true;
        yield return null;
        yield return null;
        try
        {
            var settings = NeonGameSettings.Instance;
            Check(settings != null && NeonAudioOutput.TestMuted && AudioListener.volume == 0f, "test output was not muted at startup");
            Check(!NeonGameSettings.Muted && NeonGameSettings.MasterVolume == 1f &&
                !NeonEditorTestPlayerPrefs.HasKey(Prefix + "Muted"), "test mute changed player preferences");
            Check(FMOD.Factory.System_Create(out testSystem) == FMOD.RESULT.OK &&
                testSystem.setOutput(FMOD.OUTPUTTYPE.NOSOUND) == FMOD.RESULT.OK &&
                testSystem.init(16, FMOD.INITFLAGS.NORMAL, IntPtr.Zero) == FMOD.RESULT.OK &&
                NeonAudioOutput.Register(testSystem) == FMOD.RESULT.OK, "silent FMOD fixture initialization");
            Check(testSystem.getMasterChannelGroup(out var master) == FMOD.RESULT.OK &&
                master.getMute(out bool initialMute) == FMOD.RESULT.OK && initialMute, "FMOD was not muted before playback");
            bool paused = AudioListener.pause;
            Call(settings, "SetAudioValue", 5, 37);
            foreach (int row in new[] { 12, 13, 15, 16 }) Call(settings, "SetAudioValue", row, 63);
            Check(Mathf.Approximately(NeonGameSettings.MasterVolume, .37f) &&
                Mathf.Approximately(NeonGameSettings.EngineVolume, .63f) &&
                Mathf.Approximately(NeonGameSettings.HornExhaustVolume, .63f) &&
                Mathf.Approximately(NeonDrivingSound.TyreGain, .63f) &&
                Mathf.Approximately(NeonDrivingSound.EnvironmentGain, .63f), "audio sliders did not apply independent gains");
            Call(settings, "Change", 17, 1);
            Check(NeonGameSettings.Muted && NeonEditorTestPlayerPrefs.GetInt(Prefix + "Muted") == 1 &&
                NeonEditorTestPlayerPrefs.GetInt(Prefix + "Volume") == 37, "mute did not preserve and persist volume");
            Call(settings, "Change", 17, 1);
            Check(!NeonGameSettings.Muted && NeonAudioOutput.OutputMuted && AudioListener.volume == 0f &&
                AudioListener.pause == paused && master.getMute(out bool stillMuted) == FMOD.RESULT.OK && stillMuted,
                "player unmute bypassed test silence or changed pause state");
            Call(settings, "SetAudioValue", 5, -10);
            Check(NeonGameSettings.MasterVolume == 0f, "lower volume bound");
            Call(settings, "SetAudioValue", 5, 120);
            Check(NeonGameSettings.MasterVolume == 1f, "upper volume bound");
            Call(settings, "SetAudioValue", 5, 37);
            Call(settings, "Change", 17, 1);
            Call(settings, "OpenCategory", true);
            var rows = (int[])typeof(NeonGameSettings).GetProperty("VisibleRows", Private).GetValue(settings);
            Check(rows.Length == 10 && Array.IndexOf(rows,29)>=0 && rows[0] == 17 && rows[1] == 5 && Array.IndexOf(rows,26)>=0 && Array.IndexOf(rows,27)>=0 && Array.IndexOf(rows,28)>=0, "audio page mapping");
            foreach(int row in new[]{26,27,28,29})Call(settings,"SetAudioValue",row,0);
            Check(NeonGameSettings.TrafficAudioVolume==0f && NeonGameSettings.WorldAudioVolume==0f && NeonGameSettings.HornVolume==0f && NeonGameSettings.NitroVolume==0f,"new gains did not mute");
            Check(NeonEditorTestPlayerPrefs.GetInt(Prefix+"TrafficAudioVolume",-1)==0 && NeonEditorTestPlayerPrefs.GetInt(Prefix+"WorldAudioVolume",-1)==0 && NeonEditorTestPlayerPrefs.GetInt(Prefix+"HornVolume",-1)==0 && NeonEditorTestPlayerPrefs.GetInt(Prefix+"NitroVolume",-1)==0,"new gains not saved");
            Call(settings,"SetAudioValue",26,42);Call(settings,"SetAudioValue",27,53);Call(settings,"SetAudioValue",28,64);Call(settings,"SetAudioValue",29,31);
            Check(Mathf.Approximately(NeonGameSettings.TrafficAudioVolume,.42f)&&Mathf.Approximately(NeonGameSettings.WorldAudioVolume,.53f)&&Mathf.Approximately(NeonGameSettings.HornVolume,.64f)&&Mathf.Approximately(NeonGameSettings.NitroVolume,.31f),"new gain values incorrect");
            Check(!NeonDistrict.LivingCity.CityTrafficAudio.ShouldHonk(true,true,2,0,false,10,4,3),"red light horn suppression");
            Check(!NeonDistrict.LivingCity.CityTrafficAudio.ShouldHonk(false,false,2,0,false,10,4,3),"horn for non-player obstacle");
            Check(!NeonDistrict.LivingCity.CityTrafficAudio.ShouldHonk(true,false,2,0,false,2,4,3),"premature horn");
            Check(NeonDistrict.LivingCity.CityTrafficAudio.ShouldHonk(true,false,2,0,false,5,4,3),"blocked player horn missing");
            Check(NeonDistrict.LivingCity.CityTrafficAudio.ShouldHonk(true,false,5,12,true,0,4,3),"dangerous braking horn missing");
            Check(!NeonDistrict.LivingCity.CityTrafficAudio.ShouldHonk(true,false,30,12,true,0,4,3),"distant brake horn");
            Check(NeonDistrict.LivingCity.CityTrafficAudio.Engine()!=null,"fallback traffic engine missing");
            Check(NeonDistrict.LivingCity.CityTrafficAudio.TryHorn()&&NeonDistrict.LivingCity.CityTrafficAudio.TryHorn()&&!NeonDistrict.LivingCity.CityTrafficAudio.TryHorn(),"horn voice budget");
            Debug.Log("AUDIO SETTINGS CHECK: sliders, bounds, saved mute, retained gains, Unity silence, FMOD master mute and pause independence passed.");
        }
        catch (Exception error) { Finish(false, error.ToString()); yield break; }
        // An actual scene reload must restore both the settings UI and saved mute.
        yield return SceneManager.LoadSceneAsync(NeonOpenWorldEditor.ScenePath);
        yield return null;
        try
        {
            var settings = NeonGameSettings.Instance;
            Check(settings != null && NeonGameSettings.Muted && Mathf.Approximately(NeonGameSettings.MasterVolume, .37f) &&
                Mathf.Approximately(NeonGameSettings.EngineVolume, .63f) && Mathf.Approximately(NeonGameSettings.TrafficAudioVolume,.42f) && Mathf.Approximately(NeonGameSettings.WorldAudioVolume,.53f) && Mathf.Approximately(NeonGameSettings.HornVolume,.64f) && Mathf.Approximately(NeonGameSettings.NitroVolume,.31f) && AudioListener.volume == 0f,
                "settings, saved mute or gains were lost on scene reload");
            var menu = FindFirstObjectByType<NeonPauseMenu>();
            Check(menu != null, "pause menu missing after reload");
            menu.ShowMainMenu(null);
            typeof(NeonPauseMenu).GetMethod("Activate", Private).Invoke(menu, new object[] { 2 });
            Call(settings, "OpenCategory", true);
            Directory.CreateDirectory("Projektmaterial/Vorschauen");
        }
        catch (Exception error) { Finish(false, error.ToString()); yield break; }
        if (Application.isBatchMode)
        {
            Finish(true, "sliders/gain bounds, saved mute and volume, scene reload and Audio page, Unity and FMOD test silence; isolated preferences, no listening or visual test.");
            yield break;
        }
        yield return new WaitForSecondsRealtime(.5f);
        string preview = Path.GetFullPath("Projektmaterial/Vorschauen/Audio-Einstellungen-20261102.png");
        ScreenCapture.CaptureScreenshot(preview);
        float deadline = Time.realtimeSinceStartup + 10f;
        while (!File.Exists(preview) && Time.realtimeSinceStartup < deadline) yield return null;
        Finish(File.Exists(preview), "functional audio checks passed; screenshot " + (File.Exists(preview) ? "saved to " : "missing: ") + preview + "; no listening test.");
    }
    private void Finish(bool passed, string detail)
    {
        if (testSystem.hasHandle())
        {
            NeonAudioOutput.Unregister(testSystem);
            testSystem.release();
            testSystem.clearHandle();
        }
        NeonAudioSettingsValidation.Finish(passed, detail);
    }
}
#endif
