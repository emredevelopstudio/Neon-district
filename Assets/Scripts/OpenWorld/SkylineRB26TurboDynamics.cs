using UnityEngine;

// Audio control approximation, not a simulated turbocharger. Keep the last
// built-up pressure on lift so a short release is not lost to frame timing.
public sealed class SkylineRB26TurboDynamics
{
    public float Boost { get; private set; }
    public float Release { get; private set; }
    public float ReleaseStrength { get; private set; }
    bool armed, hasPrevious;
    float previousThrottle, age, lastRelease = -100f;

    public void Step(float throttle, float rpm, float dt)
    {
        throttle = Mathf.Clamp01(throttle);
        dt = Mathf.Clamp(dt, 0f, .1f);
        age += dt;
        float before = Boost;
        float target = throttle * Mathf.InverseLerp(1800f, 5000f, rpm) * .475f;
        Boost = Mathf.MoveTowards(Boost, target, dt * (target > Boost ? .60f : .48f));

        if (throttle >= .45f && Boost >= .075f) armed = true;
        // Fire just once as the pedal crosses the release threshold, including
        // a workshop rev. Mild lifts and an uncharged turbo stay quiet.
        if (hasPrevious && armed && previousThrottle > .30f && throttle <= .30f &&
            before >= .075f && age - lastRelease >= .65f)
        {
            ReleaseStrength = Mathf.Lerp(.45f, 1f, Mathf.InverseLerp(.075f, .40f, before));
            Release = 1f;
            lastRelease = age;
            armed = false;
        }
        else if (Release > 0f)
            Release = Mathf.Max(0f, Release - dt / Mathf.Lerp(.38f, .65f, ReleaseStrength));

        if (Boost < .035f && throttle < .30f) armed = false;
        previousThrottle = throttle;
        hasPrevious = true;
    }

    public void Reset()
    {
        Boost = Release = ReleaseStrength = previousThrottle = age = 0f;
        lastRelease = -100f;
        armed = hasPrevious = false;
    }
}
