using UnityEngine;

internal struct NeonPoliceWarning
{
    internal enum Impact { Ignored, Warned, Dispatch }

    internal float Fill { get; private set; }
    private float lastImpact;

    internal Impact Register(float impulsePerKg, float now, NeonPolicePursuitData.Warning settings)
    {
        if (!float.IsFinite(impulsePerKg) || impulsePerKg < settings.minimumImpulsePerKg ||
            Fill > 0f && now - lastImpact < settings.debounceSeconds) return Impact.Ignored;
        lastImpact = now;
        if (Fill > 0f) { Fill = 1f; return Impact.Dispatch; }
        Fill = settings.firstFill;
        return Impact.Warned;
    }

    internal void Cool(float dt, float now, NeonPolicePursuitData.Warning settings)
    {
        if (Fill > 0f && now - lastImpact >= settings.decayDelay)
            Fill = Mathf.MoveTowards(Fill, 0f, settings.firstFill * dt / settings.decaySeconds);
    }

    internal float Flash(float now, NeonPolicePursuitData.Warning settings) =>
        Mathf.Clamp01(1f - (now - lastImpact) / settings.flashSeconds);
}
