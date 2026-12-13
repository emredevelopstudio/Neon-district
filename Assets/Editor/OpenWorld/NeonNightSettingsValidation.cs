#if UNITY_EDITOR
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Run in batch mode with -executeMethod NeonNightSettingsValidation.Run (without -quit).
[InitializeOnLoad]
public static class NeonNightSettingsValidation
{
    private const string Flag = "NeonNightSettingsValidation.Running";
    static NeonNightSettingsValidation() { EditorApplication.playModeStateChanged += OnPlayModeChanged; }

    public static void Run()
    {
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        SessionState.SetBool(Flag, false);
        new GameObject("TEMP night settings validation").AddComponent<NeonNightSettingsValidationRunner>();
    }
}

public sealed class NeonNightSettingsValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        yield return null;
        var settings = FindFirstObjectByType<NeonGameSettings>();
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        if (settings == null || lighting == null) { Finish(false, "settings or lighting controller missing"); yield break; }

        lighting.SetNight(false);
        var daySky = Resources.Load<Material>("NeonNature/DaySky");
        if (daySky == null || RenderSettings.skybox != daySky)
        { Finish(false, "visible daylight sky was not applied synchronously"); yield break; }
        double deadline = Time.realtimeSinceStartupAsDouble + 25d;
        while (!lighting.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
        if (!lighting.SkyReflectionReady || RenderSettings.defaultReflectionMode != DefaultReflectionMode.Custom ||
            RenderSettings.customReflectionTexture == null || RenderSettings.customReflectionTexture.dimension != TextureDimension.Cube)
        { Finish(false, "daylight has no completed sky cubemap reflection"); yield break; }
        int captures = lighting.SkyReflectionCaptures;
        lighting.enabled = false;
        Time.timeScale = 0f;
        settings.ToggleNightMode();
        if (!lighting.IsNight) { Finish(false, "settings did not activate night while paused and lighting component disabled"); yield break; }
        if (RenderSettings.ambientSkyColor != new Color(.19f, .23f, .34f))
        { Finish(false, "night state did not apply the expected ambient lighting"); yield break; }
        if (RenderSettings.skybox == daySky)
        { Finish(false, "night retained the daylight sky"); yield break; }
        deadline = Time.realtimeSinceStartupAsDouble + 25d;
        while (!lighting.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
        if (!lighting.SkyReflectionReady || lighting.SkyReflectionCaptures != captures + 1)
        { Finish(false, "night did not refresh the sky reflection while paused"); yield break; }

        settings.ToggleNightMode();
        if (lighting.IsNight) { Finish(false, "settings did not restore daylight while paused and lighting component disabled"); yield break; }
        if (RenderSettings.ambientSkyColor != new Color(.64f, .72f, .82f))
        { Finish(false, "day state did not restore the expected ambient lighting"); yield break; }
        if (RenderSettings.skybox != daySky)
        { Finish(false, "daylight did not immediately restore its sky"); yield break; }
        deadline = Time.realtimeSinceStartupAsDouble + 25d;
        while (!lighting.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
        if (!lighting.SkyReflectionReady || lighting.SkyReflectionCaptures != captures + 2)
        { Finish(false, "restored daylight retained the night reflection"); yield break; }
        captures = lighting.SkyReflectionCaptures;
        lighting.SetNight(false);
        for (int i = 0; i < 20; i++) yield return null;
        if (lighting.SkyReflectionCaptures != captures)
        { Finish(false, "unchanged daylight unnecessarily recaptured reflections"); yield break; }
        Finish(true, "paused day/night switches synchronously update sky, refresh its reflection once per change and preserve ambient lighting");
    }

    private static void Finish(bool pass, string detail)
    {
        Time.timeScale = 1f;
        Debug.Log("NEON NIGHT SETTINGS " + (pass ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
