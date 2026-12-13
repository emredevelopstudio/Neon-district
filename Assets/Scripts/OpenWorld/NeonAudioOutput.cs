#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections.Generic;
using UnityEngine;

// Output muting never changes saved gains or pauses the simulation/audio events.
// Private vehicle FMOD systems must register before starting their first event.
[DefaultExecutionOrder(32000)]
public sealed class NeonAudioOutput : MonoBehaviour
{
    private const string Prefix = "NeonDistrict.Settings.v1.";
    private static readonly List<FMOD.System> Systems = new List<FMOD.System>();
    private static bool commandLineMuted;
    private static bool playerMuted;
    private static float playerVolume = 1f;
    public static bool TestMuted => commandLineMuted || Application.isBatchMode
#if UNITY_EDITOR
        || UnityEditor.SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)
#endif
        ;
    public static bool OutputMuted => playerMuted || TestMuted;
    public static float EffectiveVolume => OutputMuted ? 0f : playerVolume;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        Systems.Clear();
        playerVolume = 1f;
        playerMuted = false;
        commandLineMuted = false;
        foreach (string argument in Environment.GetCommandLineArgs())
            if (argument.Equals("-muteaudio", StringComparison.OrdinalIgnoreCase) ||
                argument.Equals("-neon-mute-audio", StringComparison.OrdinalIgnoreCase) ||
                argument.Equals("-executeMethod", StringComparison.OrdinalIgnoreCase) ||
                argument.Equals("-runTests", StringComparison.OrdinalIgnoreCase))
                commandLineMuted = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        Configure(PlayerPrefs.GetInt(Prefix + "Volume", 100) / 100f,
            PlayerPrefs.GetInt(Prefix + "Muted", 0) != 0);
        var output = new GameObject("Neon audio output");
        DontDestroyOnLoad(output);
        output.AddComponent<NeonAudioOutput>();
    }

    public static void Configure(float volume, bool muted)
    {
        playerVolume = Mathf.Clamp01(volume);
        playerMuted = muted;
        Apply();
    }

    public static FMOD.RESULT Register(FMOD.System system)
    {
        var result = MuteSystem(system);
        if (result == FMOD.RESULT.OK && !Systems.Contains(system)) Systems.Add(system);
        return result;
    }

    public static void Unregister(FMOD.System system) => Systems.Remove(system);

    private static FMOD.RESULT MuteSystem(FMOD.System system)
    {
        var result = system.getMasterChannelGroup(out var master);
        return result == FMOD.RESULT.OK ? master.setMute(OutputMuted) : result;
    }

    private static void Apply()
    {
        AudioListener.volume = EffectiveVolume;
        foreach (var system in Systems) MuteSystem(system);
        // Do not create a new FMOD runtime merely to mute it.
        if (FMODUnity.RuntimeManager.IsInitialized)
            MuteSystem(FMODUnity.RuntimeManager.CoreSystem);
    }

    private void LateUpdate() => Apply();
}
