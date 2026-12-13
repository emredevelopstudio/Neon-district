using System;
using UnityEngine;

// Original events from the selected Porsche bank. Trigger decisions use the
// existing vehicle controls; no engine or turbo physics are simulated here.
internal sealed class PorscheGabeEffects : IDisposable
{
    private static readonly string[] Ids = {
        "{8a26ae30-1c55-449b-9804-fbfeb7c6d65b}", // backfire exterior
        "{05ed9c33-ef28-43ab-8d18-5be9aa6b9f31}", // backfire interior
        "{583dba63-97d1-44bf-b063-786d23d6b6ae}", // shift exterior
        "{df1e5335-7d93-4e74-934c-e1c57b04733e}", // shift interior
        "{cb0ca628-c06d-4961-a2d3-fd5688225387}"  // limiter
    };
    private static readonly string[] Gt3RsIds = {
        "{8e45bce8-f639-4a09-ab1a-72d8eeedacb8}",
        "{14862ac3-c31f-40b1-b0cc-674cc360caae}",
        "{19a5f1a7-f4fe-451c-b1b5-fe18799ee0c7}",
        "{cdd033b6-0cec-474c-a9b9-8b32f409767b}",
        "{c7d604cb-910a-4d43-b5ff-3164a4f5100e}"
    };
    private readonly FMOD.Studio.EventInstance[] events = new FMOD.Studio.EventInstance[5];
    private bool primed, throttleArmed, limiterPlaying, paused;
    private string lastGear;
    private float lastBackfire = -100f, lastStrongThrottle = -100f;

    internal PorscheGabeEffects(FMOD.Studio.System system, bool gt3Rs = false)
    {
        var ids = gt3Rs ? Gt3RsIds : Ids;
        for (int i = 0; i < ids.Length; i++)
        {
            var result = FMOD.Studio.Util.parseID(ids[i], out var id);
            FMOD.Studio.EventDescription description = default;
            if (result == FMOD.RESULT.OK) result = system.getEventByID(id, out description);
            if (result == FMOD.RESULT.OK) result = description.createInstance(out events[i]);
            if (result != FMOD.RESULT.OK) Debug.LogWarning("Porsche original effect unavailable: " + ids[i] + " (" + result + ")");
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
            float view = i == 4 ? 1f : (i % 2 == 0 ? PorscheGabeFmodEngine.OutsideWeight(insideBlend) : PorscheGabeFmodEngine.InsideWeight(insideBlend));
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
