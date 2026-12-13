#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class VehicleAudioValidation
{
    private const string Running = "VehicleAudioValidation.Running";
    static VehicleAudioValidation() { EditorApplication.playModeStateChanged += OnState; }
    public static void Run()
    {
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void OnState(PlayModeStateChange state)
    {
        if (SessionState.GetBool(Running, false) && state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Vehicle audio validation").AddComponent<VehicleAudioValidationRunner>();
    }
    public static void Finish(bool success, string message)
    {
        SessionState.SetBool(Running, false);
        Debug.Log("VEHICLE AUDIO VALIDATION " + (success ? "PASS: " : "FAIL: ") + message);
        EditorApplication.Exit(success ? 0 : 1);
    }
}
public sealed class VehicleAudioValidationRunner : MonoBehaviour
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private IEnumerator Start()
    {
        yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>();
        var selection = car == null ? null : car.GetComponent<VillaVehicleSelection>();
        var controller = car == null ? null : car.GetComponent<VehicleAudioController>();
        if (car == null || selection == null || controller == null) { VehicleAudioValidation.Finish(false, "scene components missing"); yield break; }
        var field = typeof(VillaVehicleSelection).GetField("activeId", Private);
        string original = selection.ActiveVehicleId;
        var clip = AudioClip.Create("temporary test signal", 22050, 1, 22050, false);
        string[] ids = { "c63_coupe", "bmw", "bmw_m4_g82" };
        string[] names = { "C63W205", "M3E92", "M4G82" };
        for (int i = 0; i < ids.Length; i++)
        {
            var profile = Resources.Load<VehicleAudioProfile>("VehicleAudio/Profiles/" + names[i]);
            if (profile == null || profile.vehicleId != ids[i] || (i == 1 && profile.turbocharged) || (i != 1 && !profile.turbocharged))
            { VehicleAudioValidation.Finish(false, "profile identity or turbo configuration: " + ids[i]); yield break; }
            field.SetValue(selection, ids[i]); yield return null;
            if (controller.HasEngineAudio != profile.HasEngineClips || controller.HasExhaustAudio != profile.HasExhaustClips)
            { VehicleAudioValidation.Finish(false, "profile ownership: " + ids[i]); yield break; }
            var originalIdle = profile.idle.clip; var originalBackfire = profile.backfire;
            profile.idle.clip = clip; profile.backfire = clip;
            if (!controller.HasEngineAudio || !controller.HasExhaustAudio)
            { VehicleAudioValidation.Finish(false, "assigned clip ownership: " + ids[i]); yield break; }
            // Reload profile on an ID change so the sources bind the test clip.
            field.SetValue(selection, "bmw_m4_f82"); yield return null;
            if (controller.HasEngineAudio || controller.HasExhaustAudio)
            { VehicleAudioValidation.Finish(false, "F82 must not use a target profile"); yield break; }
            field.SetValue(selection, ids[i]); yield return null;
            var sources = controller.GetComponentsInChildren<AudioSource>();
            bool bound = false;
            foreach (var source in sources) if (source.clip == clip && source.loop) bound = true;
            if (!bound) { VehicleAudioValidation.Finish(false, "loop binding: " + ids[i]); yield break; }
            car.EngineRunning = false; yield return null;
            car.EngineRunning = true; yield return null;
            profile.idle.clip = originalIdle; profile.backfire = originalBackfire;
        }
        field.SetValue(selection, original);
        Object.Destroy(clip);
        VehicleAudioValidation.Finish(true, "three identities, turbo flag, clip ownership, loop binding, F82 isolation and engine state transitions; no listening test");
    }
}
#endif
