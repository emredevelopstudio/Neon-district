using System;
using UnityEngine;

// Events from mboyd5's RB26 bank. Trigger decisions use the
// existing vehicle controls; no engine or turbo physics are simulated here.
internal sealed class SkylineRB26Effects : IDisposable
{
    private static readonly string[] Ids = {
        "{894c2ee3-8ef1-49cd-b65b-b307ae27d867}", // backfire exterior
        "{40c1fa3a-71df-4081-b066-54c2845ee0de}", // backfire interior
        "{ff48757e-2086-4f65-87be-8c326add75a2}", // shift exterior
        "{79053c8e-b974-409f-9d38-bacce8bad70d}", // shift interior
        "{3140cdba-17b2-418f-88b7-c6f44783b4c3}"  // limiter
    };
    private readonly FMOD.Studio.EventInstance[] events = new FMOD.Studio.EventInstance[5];
    private bool primed, throttleArmed, limiterPlaying, paused;
    private string lastGear;
    private float lastBackfire = -100f, lastStrongThrottle = -100f;

    internal SkylineRB26Effects(FMOD.Studio.System system)
    {
        for (int i = 0; i < Ids.Length; i++)
        {
            var result = FMOD.Studio.Util.parseID(Ids[i], out var id);
            FMOD.Studio.EventDescription description = default;
            if (result == FMOD.RESULT.OK) result = system.getEventByID(id, out description);
            if (result == FMOD.RESULT.OK) result = description.createInstance(out events[i]);
            if (result != FMOD.RESULT.OK) Debug.LogWarning("Skyline RB26 original effect unavailable: " + Ids[i] + " (" + result + ")");
        }
    }

    internal void Update(Transform source, float insideBlend, float throttle, float rpm,
        float maxRpm, string gear, bool limiter, bool workshop, bool backfireEnabled, float now)
    {
        if (paused) return;
        throttle = Mathf.Clamp01(Mathf.Abs(throttle));
        var position = FMODUnity.RuntimeUtils.To3DAttributes(source);
        float gain = .15f * NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume;
        // The separate turbo/blow-off loop was audible continuously; the RB26
        // engine recording now plays without this additional hiss layer.
        for (int i = 0; i < events.Length; i++)
        {
            if (!events[i].isValid()) continue;
            float view = i == 4 ? 1f : (i % 2 == 0 ? SkylineRB26FmodEngine.OutsideWeight(insideBlend) : SkylineRB26FmodEngine.InsideWeight(insideBlend));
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
                // A stock car should not add a recorded exhaust bang on each
                // lift. Only an explicitly enabled tuning profile requests it.
                if (backfireEnabled && !shifted && rpm >= maxRpm * .45f && now - lastStrongThrottle <= .6f && now - lastBackfire >= 3f)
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
