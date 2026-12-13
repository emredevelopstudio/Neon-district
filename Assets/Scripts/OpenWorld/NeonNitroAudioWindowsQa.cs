using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

// Opt-in, save-protected Windows diagnostics. No player preferences are written.
public sealed class NeonNitroAudioWindowsQa : MonoBehaviour
{
    string output;
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-neon-nitro-audio-qa");
        if (!Application.isEditor && index >= 0 && index + 1 < args.Length)
            new GameObject("Nitro audio QA").AddComponent<NeonNitroAudioWindowsQa>().output = args[index + 1];
    }
    static void Check(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        var run = Run();
        while (true)
        {
            bool more; object current = null; Exception error = null;
            try { more = run.MoveNext(); if (more) current = run.Current; }
            catch (Exception e) { more = false; error = e; }
            if (error != null)
            {
                File.WriteAllText(Path.Combine(output, "result.txt"), "FAIL " + error);
                Debug.LogError("NITRO AUDIO QA FAIL " + error); Application.Quit(1); yield break;
            }
            if (!more)
            {
                File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: save-protected simulated nitro transitions, empty supply, rapid repeated activations, fade-out and independent zero-volume; no listening or manual driving.");
                Debug.Log("NITRO AUDIO QA PASS"); Application.Quit(0); yield break;
            }
            yield return current;
        }
    }
    IEnumerator Run()
    {
        for (int i = 0; i < 50; i++) yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun, "save protection unavailable");
        var car = FindAnyObjectByType<PrototypeCarController>();
        var settings = NeonGameSettings.Instance;
        var sound = car != null ? car.GetComponent<NeonDrivingSound>() : null;
        var nitro = car != null ? car.GetComponent<VehicleNitro>() : null;
        Check(sound != null && nitro != null && settings != null, "vehicle components missing");
        var villa = car.GetComponent<VillaGarageTransition>();
        Check(villa == null || !villa.InVilla, "test requires outdoor scene");
        Check(!NeonPauseMenu.IsPaused && Time.timeScale > 0, "test requires running simulation");
        var update = typeof(NeonDrivingSound).GetMethod("Update", Private);
        var boost = typeof(VehicleNitro).GetMethod("UpdateBoost", Private);
        var volume = typeof(NeonGameSettings).GetField("nitroVolume", Private);
        var apply = typeof(NeonGameSettings).GetMethod("ApplyAudio", Private);
        Check(update != null && boost != null && volume != null && apply != null, "test hooks missing");
        int originalVolume = (int)volume.GetValue(settings);
        var original = nitro.CaptureState();
        volume.SetValue(settings, 70); apply.Invoke(settings, null);
        var state = original; state.charge = 1f; state.boosting = false;
        nitro.RestoreState(state); update.Invoke(sound, null);
        Check(sound.NitroTarget == 0f, "nitro audible while inactive");
        var hiss = sound.NitroHissSource; var flow = sound.NitroSource;
        Check(hiss != null && flow != null && !hiss.loop && flow.loop, "nitro source configuration");
        for (int i = 0; i < 12; i++)
        {
            state.boosting = true; nitro.RestoreState(state); update.Invoke(sound, null);
            Check(sound.NitroTarget > 0 && hiss.isPlaying, "activation hiss or flow missing");
            state.boosting = false; nitro.RestoreState(state); update.Invoke(sound, null);
            Check(sound.NitroTarget == 0, "release not observed");
            yield return null;
        }
        int hissVoices = 0;
        foreach (var source in car.GetComponentsInChildren<AudioSource>(true))
            if (source.name == "Nitro activation hiss") hissVoices++;
        Check(hissVoices == 1, "activation voices stacked");
        state.boosting = true; nitro.RestoreState(state); update.Invoke(sound, null);
        yield return new WaitForSecondsRealtime(.25f);
        state.charge = 0f; state.boosting = true; nitro.RestoreState(state);
        boost.Invoke(nitro, new object[] { true, .02f });
        Check(!nitro.IsBoosting, "empty nitro still boosting");
        update.Invoke(sound, null);
        Check(sound.NitroTarget == 0f, "empty nitro still targets flow");
        float deadline = Time.realtimeSinceStartup + 1.6f;
        while (Time.realtimeSinceStartup < deadline) { update.Invoke(sound, null); yield return null; }
        Check(flow.volume <= .0011f && !flow.isPlaying && !hiss.isPlaying, "nitro did not fade out");
        state.charge = 1f; state.boosting = true; nitro.RestoreState(state); update.Invoke(sound, null);
        volume.SetValue(settings, 0); apply.Invoke(settings, null); update.Invoke(sound, null);
        Check(sound.NitroTarget == 0f && flow.volume == 0f && !flow.isPlaying && !hiss.isPlaying, "zero nitro volume failed");
        volume.SetValue(settings, originalVolume); apply.Invoke(settings, null); nitro.RestoreState(original);
    }
}
