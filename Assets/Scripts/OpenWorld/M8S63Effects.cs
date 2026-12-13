using System;
using UnityEngine;

// Original events from the selected M8 bank. Trigger decisions use the
// existing vehicle controls; no engine or turbo physics are simulated here.
internal sealed class M8S63Effects : IDisposable
{
    private static readonly string[] Ids = {
        "{dd79b10a-5c00-4be1-8c9e-06a2d8296584}", // backfire exterior
        "{54669e1d-e890-483e-868b-95fe22c7f385}", // backfire interior
        "{6258fa14-24cb-417b-9e45-7071ef839e1c}", // shift exterior
        "{1f998ee6-26d9-44ae-8431-19662a67e721}", // shift interior
        "{be9b51d2-eaee-4ddf-9f96-ad1b037b3e02}"  // limiter
    };
    private readonly FMOD.Studio.EventInstance[] events = new FMOD.Studio.EventInstance[5];
    private bool primed, throttleArmed, limiterPlaying, paused;
    private string lastGear;
    private float lastBackfire = -100f, lastStrongThrottle = -100f;

    internal M8S63Effects(FMOD.Studio.System system)
    {
        for (int i = 0; i < Ids.Length; i++)
        {
            var result = FMOD.Studio.Util.parseID(Ids[i], out var id);
            FMOD.Studio.EventDescription description = default;
            if (result == FMOD.RESULT.OK) result = system.getEventByID(id, out description);
            if (result == FMOD.RESULT.OK) result = description.createInstance(out events[i]);
            if (result != FMOD.RESULT.OK) Debug.LogWarning("M8 original effect unavailable: " + Ids[i] + " (" + result + ")");
        }
    }

    internal void Update(Transform source, float insideBlend, float throttle, float rpm,
        float maxRpm, string gear, bool limiter, bool workshop, float now)
    {
        if (paused) return;
        throttle = Mathf.Clamp01(Mathf.Abs(throttle));
        var position = FMODUnity.RuntimeUtils.To3DAttributes(source);
        float gain = .15f * NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume;
        for (int i = 0; i < events.Length; i++)
        {
            if (!events[i].isValid()) continue;
            float view = i == 4 ? 1f : (i % 2 == 0 ? M8S63FmodEngine.OutsideWeight(insideBlend) : M8S63FmodEngine.InsideWeight(insideBlend));
            events[i].setVolume(gain * view);
            events[i].set3DAttributes(position);
        }
        // Only real forward gear changes have a recorded shift sound. Selecting
        // neutral or reverse while parking must not trigger a race-car shift.
        int current = 0, previous = 0;
        bool numeric = int.TryParse(gear, out current) && int.TryParse(lastGear, out previous);
        bool shifted = primed && numeric && current > 0 && previous > 0 && current != previous && !workshop;
        if (shifted)
        {
            float state = current < previous ? 0f : 1f;
            Fire(2, "state", state);
            Fire(3, "state", state);
        }
        if (!workshop)
        {
            if (throttle >= .6f && rpm >= maxRpm * .45f) { throttleArmed = true; lastStrongThrottle = now; }
            if (primed && throttleArmed && throttle <= .16f)
            {
                throttleArmed = false;
                if (!shifted && rpm >= maxRpm * .45f && now - lastStrongThrottle <= .6f && now - lastBackfire >= 3f)
                {
                    Fire(0, "throttle", throttle);
                    Fire(1, "throttle", throttle);
                    lastBackfire = now;
                }
            }
        }
        else throttleArmed = false;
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
        lastGear = gear;
        primed = true;
    }

    private void Fire(int index, string parameter, float value)
    {
        if (index == 0 || index == 1) return; // Exhaust pops disabled globally.
        if (!events[index].isValid()) return;
        events[index].stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        events[index].setParameterByName(parameter, value);
        events[index].start();
    }

    internal void SetPaused(bool value)
    {
        paused = value;
        foreach (var instance in events) if (instance.isValid()) instance.setPaused(value);
        if (!value) { primed = false; throttleArmed = false; }
    }

    internal void Stop()
    {
        foreach (var instance in events) if (instance.isValid()) instance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        primed = false;
        throttleArmed = false;
        limiterPlaying = false;
        lastBackfire = -100f;
        lastStrongThrottle = -100f;
    }

    public void Dispose()
    {
        Stop();
        for (int i = 0; i < events.Length; i++)
        {
            if (events[i].isValid()) events[i].release();
            events[i].clearHandle();
        }
    }
}
