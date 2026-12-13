using System;
using UnityEngine;

// Original events from the selected Porsche bank. Trigger decisions use the
// existing vehicle controls; no engine or turbo physics are simulated here.
internal sealed class NissanR35FmodEffects : IDisposable
{
    private static readonly string[] Ids = {
        "{8a26ae30-1c55-449b-9804-fbfeb7c6d65b}", // backfire exterior
        "{05ed9c33-ef28-43ab-8d18-5be9aa6b9f31}", // backfire interior
        "{583dba63-97d1-44bf-b063-786d23d6b6ae}", // shift exterior
        "{df1e5335-7d93-4e74-934c-e1c57b04733e}", // shift interior
        "{cb0ca628-c06d-4961-a2d3-fd5688225387}"  // limiter
    };
    private static readonly string[] Gt3RsIds = {
        "{52c29e8a-4d82-4dee-9eb1-1d01dd7e35e0}",
        "{9dd020da-8068-45bc-ab9a-d26b332645b8}",
        "{d4a5997c-2f43-47eb-8707-80567f58d62e}",
        "{495652b8-5c5b-4c8c-a936-0851c6f591e9}",
        "{f272bde3-53bb-4cfd-80e4-1922f7111834}"
    };
    private readonly FMOD.Studio.EventInstance[] events = new FMOD.Studio.EventInstance[5];
    private bool primed, throttleArmed, limiterPlaying, paused;
    private string lastGear;
    private float lastBackfire = -100f, lastStrongThrottle = -100f;

    internal NissanR35FmodEffects(FMOD.Studio.System system, bool gt3Rs = false)
    {
        var ids = new[] { "{7d481228-872a-4342-bc83-a8b0390eb643}", "{11f4ddcd-027f-4729-82e2-95fe610fbc32}", "{e18c1a40-ffbb-4852-947b-e0b3977c7dd1}", "{2236d1a9-cbf6-45fa-b822-e00849ce9e79}", "{3b9487f2-971c-495f-861a-8ac079dad854}" };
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
        float maxRpm, string gear, bool limiter, bool workshop, bool backfireEnabled, float now)
    {
        if (paused) return;
        throttle = Mathf.Clamp01(Mathf.Abs(throttle));
        var position = FMODUnity.RuntimeUtils.To3DAttributes(source);
        float gain = .15f * NeonGameSettings.MasterVolume * NeonGameSettings.EngineVolume;
        for (int i = 0; i < events.Length; i++)
        {
            if (!events[i].isValid()) continue;
            float view = i == 4 ? 1f : (i % 2 == 0 ? NissanR35FmodEngine.OutsideWeight(insideBlend) : NissanR35FmodEngine.InsideWeight(insideBlend));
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
