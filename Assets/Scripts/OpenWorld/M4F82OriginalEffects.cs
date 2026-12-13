using System;
using UnityEngine;

// Original Marti M4-CS bank events. Trigger thresholds are Neon District's
// presentation choices; the Assetto Corsa game's trigger rules are not supplied.
internal sealed class M4F82OriginalEffects : IDisposable
{
    private const string BackfireExterior = "{665dbe48-c659-4de5-8050-0dce3d3428c1}";
    private const string BackfireInterior = "{0afecbce-6833-48c2-891c-47a4e0a7f59d}";
    private const string GearExterior = "{aaa22be8-d0e6-4255-8c14-b8a27e9b9fb8}";
    private const string GearInterior = "{b0679718-23be-49c2-b4f4-c88dac81459e}";
    private const string Limiter = "{0115a721-2586-42de-807c-9a983c2b7213}";
    // The supplied exterior backfire produces no measurable output with the
    // available mixer. Reuse the supplied interior recording outside as well.
    private readonly FMOD.Studio.EventInstance[] events = new FMOD.Studio.EventInstance[6];
    private readonly GameObject shiftObject;
    private readonly AudioSource shiftAudio;
    private readonly AudioClip shiftClip;
    private bool primed, limiterPlaying, paused, throttleArmed;
    private float lastBackfire = -100f;
    private string lastGear;

    // GabeIS300 S55 bank event IDs (same roles as the Marti events above).
    private const string GabeBackfireExterior = "{641501d9-1418-487d-b4de-b85ccfce5f97}";
    private const string GabeBackfireInterior = "{6d225f1d-eb4e-4c7b-8fe5-09e3d952d3c4}";
    private const string GabeGearExterior = "{70435439-c759-4a59-9593-6317b6b96148}";
    private const string GabeGearInterior = "{58ce47dd-c521-42d4-b7b8-a565b98407b0}";
    private const string GabeLimiter = "{c06d6396-ebc8-4752-8242-a74324721584}";

    internal M4F82OriginalEffects(FMOD.Studio.System system, Transform parent, bool gabe = false)
    {
        // This fixed clip is rendered from a non-silent variant of the same
        // approved M4 bank. Unlike its random event, it cannot select silence.
        shiftObject = new GameObject("M4 shift accent");
        shiftObject.transform.SetParent(parent, false);
        shiftAudio = shiftObject.AddComponent<AudioSource>();
        shiftAudio.playOnAwake = false;
        shiftAudio.spatialBlend = 0f;
        shiftClip = Resources.Load<AudioClip>("VehicleAudio/M4F82ShiftAccent");
        if (shiftClip == null) Debug.LogWarning("M4 shift accent clip is missing");
        else if (!shiftClip.LoadAudioData()) Debug.LogWarning("M4 shift accent could not be preloaded");
        shiftAudio.clip = shiftClip;
        string[] ids = gabe
            ? new[] { GabeBackfireExterior, GabeBackfireInterior, GabeGearExterior, GabeGearInterior, GabeLimiter, GabeBackfireInterior }
            : new[] { BackfireExterior, BackfireInterior, GearExterior, GearInterior, Limiter, BackfireInterior };
        for (int i = 0; i < ids.Length; i++)
        {
            FMOD.Studio.EventDescription description = default;
            var result = FMOD.Studio.Util.parseID(ids[i], out var id);
            if (result == FMOD.RESULT.OK) result = system.getEventByID(id, out description);
            else { Debug.LogWarning("M4 original effect ID failed: " + result); continue; }
            if (result == FMOD.RESULT.OK) result = description.createInstance(out events[i]);
            if (result != FMOD.RESULT.OK) Debug.LogWarning("M4 original effect unavailable: " + ids[i] + " (" + result + ")");
        }
    }

    internal void Update(Transform source, float insideBlend, float gain, float exhaustGain, float throttle, float rpm,
        float maxRpm, string gear, bool limiter, bool workshop, float now)
    {
        if (paused) return;
        throttle = Mathf.Clamp01(Mathf.Abs(throttle));
        // AudioListener already applies the master volume to this Unity voice.
        shiftAudio.volume = .10f * NeonGameSettings.EngineVolume;
        var position = FMODUnity.RuntimeUtils.To3DAttributes(source);
        for (int i = 0; i < events.Length; i++)
        {
            if (!events[i].isValid()) continue;
            float cameraGain = i == 4 ? 1f : (i == 5 || i % 2 == 0 ? 1f - insideBlend : insideBlend);
            float eventGain = i < 2 || i == 5 ? exhaustGain : gain;
            events[i].setVolume(eventGain * cameraGain);
            events[i].set3DAttributes(position);
        }
        bool shifted = TryForwardShift(primed, workshop, lastGear, gear, out float state);
        if (shifted)
        {
            Fire(2, "state", state); Fire(3, "state", state);
            if (shiftClip != null) { shiftAudio.Stop(); shiftAudio.Play(); }
        }
        if (primed && !workshop)
        {
            if (throttle >= .4f) throttleArmed = true;
            if (throttleArmed && throttle <= .16f)
            {
                throttleArmed = false;
                if (!shifted && rpm >= maxRpm * .35f && now - lastBackfire >= 1.4f)
                {
                    Fire(0, "throttle", throttle); Fire(1, "throttle", throttle);
                    Fire(5, "throttle", throttle);
                    lastBackfire = now;
                }
            }
        }
        else if (workshop) throttleArmed = false;
        bool useLimiter = limiter && !workshop;
        if (useLimiter && !limiterPlaying && events[4].isValid())
        {
            events[4].setParameterByName("decay", 1f);
            limiterPlaying = events[4].start() == FMOD.RESULT.OK;
        }
        else if (!useLimiter && limiterPlaying)
        {
            events[4].stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
            limiterPlaying = false;
        }
        if (!primed && throttle >= .4f && !workshop) throttleArmed = true;
        lastGear = gear;
        primed = true;
    }

    internal static bool TryForwardShift(bool primed, bool workshop, string previousGear, string currentGear, out float state)
    {
        state = 1f;
        if (!primed || workshop || !int.TryParse(previousGear, out int previous) ||
            !int.TryParse(currentGear, out int current) || previous <= 0 || current <= 0 || previous == current) return false;
        state = current < previous ? 0f : 1f;
        return true;
    }

    // Use only the physical cut envelope and shift timer, without generating
    // an independent limiter or altering the powertrain.
    internal static float EngineReaction(float cut, float shiftRemaining)
    {
        float ignition = Mathf.Lerp(1f, .45f, Mathf.Clamp01(cut));
        float shift = Mathf.Lerp(1f, .65f, Mathf.Clamp01(shiftRemaining / .1f));
        return ignition * shift;
    }

    private void Fire(int index, string parameter, float value)
    {
        if (index == 0 || index == 1 || index == 5) return; // Exhaust pops disabled globally.
        if (!events[index].isValid()) return;
        events[index].stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        events[index].setParameterByName(parameter, value);
        events[index].start();
    }

    internal void SetPaused(bool value)
    {
        paused = value;
        foreach (var instance in events) if (instance.isValid()) instance.setPaused(value);
        if (value) shiftAudio.Pause(); else shiftAudio.UnPause();
        if (!value) { primed = false; throttleArmed = false; }
    }

    internal void Stop()
    {
        foreach (var instance in events) if (instance.isValid()) instance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        shiftAudio.Stop();
        primed = false;
        throttleArmed = false;
        limiterPlaying = false;
        lastBackfire = -100f;
    }

    public void Dispose()
    {
        Stop();
        for (int i = 0; i < events.Length; i++)
        {
            if (events[i].isValid()) events[i].release();
            events[i].clearHandle();
        }
        UnityEngine.Object.Destroy(shiftObject);
    }
}
