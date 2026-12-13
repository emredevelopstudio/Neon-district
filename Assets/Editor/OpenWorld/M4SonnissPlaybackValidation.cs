#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class M4SonnissPlaybackValidation
{
    private const string Key = "M4SonnissPlaybackValidation.Running";
    static M4SonnissPlaybackValidation() { EditorApplication.playModeStateChanged += State; }
    public static void Run()
    {
        SessionState.SetBool(Key, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void State(PlayModeStateChange state)
    {
        if (SessionState.GetBool(Key, false) && state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("M4 audio playback validation").AddComponent<M4SonnissPlaybackRunner>();
    }
    public static void Finish(bool success, string detail)
    {
        SessionState.SetBool(Key, false);
        Debug.Log("M4 SONNISS PLAYMODE " + (success ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(success ? 0 : 1);
    }
}
public sealed class M4SonnissPlaybackRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>();
        var controller = car == null ? null : car.GetComponent<VehicleAudioController>();
        var selection = car == null ? null : car.GetComponent<VillaVehicleSelection>();
        if (controller == null || selection == null) { M4SonnissPlaybackValidation.Finish(false, "scene components missing"); yield break; }
        var idField = typeof(VillaVehicleSelection).GetField("activeId", BindingFlags.Instance | BindingFlags.NonPublic);
        var layersField = typeof(VehicleAudioController).GetField("layers", BindingFlags.Instance | BindingFlags.NonPublic);
        var update = typeof(VehicleAudioController).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        string original = selection.ActiveVehicleId;
        idField.SetValue(selection, "bmw_m4_g82"); update.Invoke(controller, null);
        var profile = Resources.Load<VehicleAudioProfile>("VehicleAudio/Profiles/M4G82");
        if (profile == null || !controller.HasEngineAudio || profile.idle.clip == null || profile.low.clip == null || profile.high.clip == null)
        { M4SonnissPlaybackValidation.Finish(false, "profile or clips missing"); yield break; }
        var layers = (EngineAudioLayers)layersField.GetValue(controller);
        foreach (var clip in new[] { profile.idle.clip, profile.low.clip, profile.high.clip })
        {
            var samples = new float[Mathf.Min(clip.samples, 12000)];
            if (!clip.GetData(samples, 0)) { M4SonnissPlaybackValidation.Finish(false, "clip data unavailable"); yield break; }
            float sum = 0; foreach (float v in samples) sum += Mathf.Abs(v);
            if (sum < .01f) { M4SonnissPlaybackValidation.Finish(false, "clip is silent"); yield break; }
        }
        float[] rpms = { 850f, 2200f, 4000f, 6500f };
        foreach (float rpm in rpms)
        {
            layers.Update(rpm, 7200f, .8f, true, false, false, 0f);
            bool positive = false;
            foreach (var source in controller.GetComponentsInChildren<AudioSource>())
                if (source.loop && (source.clip == profile.idle.clip || source.clip == profile.low.clip || source.clip == profile.high.clip) && source.volume > 0f) positive = true;
            if (!positive) { M4SonnissPlaybackValidation.Finish(false, "no active loop at RPM " + rpm); yield break; }
            yield return null;
        }
        idField.SetValue(selection, "bmw_m4_f82"); update.Invoke(controller, null);
        if (controller.HasEngineAudio) { M4SonnissPlaybackValidation.Finish(false, "F82 profile isolation"); yield break; }
        idField.SetValue(selection, original); update.Invoke(controller, null);
        M4SonnissPlaybackValidation.Finish(true, "loaded non-silent licensed F82 clips for G82 fallback, RPM layer volume and F82 isolation; no acoustic hearing test");
    }
}
#endif
