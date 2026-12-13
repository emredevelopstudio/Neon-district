using System;
using UnityEngine;

// Saved with the wallet so a payout or fine can consume the same risk balance atomically.
[Serializable] internal struct NeonCityHeatState
{
    internal const float SecondsPerLevel = 18f;
    private const float StopSeconds = 2f;
    private const double MaxRiskCredits = 1000000d;
    public int level, peak, pursuitPeak;
    public double pending;
    public float calm, stopped;
    public bool hasSearchCenter;
    public Vector3 searchCenter;

    internal int PendingCredits => (int)Math.Floor(pending);
    internal int Peak => Math.Max(level, peak);
    internal float Cooldown => Mathf.Clamp01(calm / SecondsPerLevel);
    internal int Rate => level switch { 1 => 10, 2 => 25, 3 => 40, _ => 0 };
    internal bool Valid => level >= 0 && level <= 3 && (peak == 0 || peak >= level && peak <= 3) &&
        (pursuitPeak == 0 || level > 0 && pursuitPeak is 2 or 3 && pursuitPeak <= Peak) &&
        (!hasSearchCenter || level > 0 && Peak >= 2 && float.IsFinite(searchCenter.y) && NeonWorldBounds.Playable(searchCenter)) &&
        double.IsFinite(pending) && pending >= 0 && pending <= MaxRiskCredits &&
        float.IsFinite(calm) && calm >= 0 && calm < SecondsPerLevel && float.IsFinite(stopped) && stopped >= 0 && stopped < StopSeconds &&
        (level != 0 || (peak == 0 && pending == 0 && calm == 0 && stopped == 0));

    internal void Raise()
    {
        level = Math.Min(3, level + 1);
        peak = Peak;
        calm = stopped = 0;
    }

    internal void MarkPursued()
    {
        peak = Peak;
        if (peak >= 2) pursuitPeak = Math.Max(pursuitPeak, Math.Max(2, level));
        stopped = 0f;
    }

    internal int TickPursuitCooldown(float dt, float rate, bool paused)
    {
        stopped = 0f;
        return level > 0 && !paused ? Cool(dt, rate) : 0;
    }

    internal void AddDistance(float metres)
    {
        if (float.IsFinite(metres) && metres > 0)
            AddRisk(metres * (NeonGarageInventory.KilometreBonus / 1000d));
    }

    internal void AddRisk(double baseCredits)
    {
        if (level > 0 && double.IsFinite(baseCredits) && baseCredits > 0)
            pending = Math.Min(MaxRiskCredits, pending + baseCredits * Rate / 100d);
    }

    // Returns the proposed wallet change. The owner publishes a transition
    // into Heat 0 only after the paired wallet update has been saved.
    internal int Tick(float dt, float speed, float shelterRate, bool onMainAxis, bool inControl, bool sprintActive)
    {
        if (level == 0 || dt <= 0 || !float.IsFinite(dt) || !float.IsFinite(speed)) return 0;
        peak = Peak;
        if (inControl && shelterRate == 0 && level >= 2 && speed < 2f)
        {
            stopped += dt;
            if (stopped < StopSeconds) return 0;
            int fine = level == 3 ? 1200 : 600;
            this = default;
            return -fine;
        }
        stopped = 0;
        if (sprintActive) return 0;
        float rate = shelterRate > 0 && speed < 45f ? shelterRate :
            speed <= 55f ? (!onMainAxis && speed < 3f ? 1.5f : 1f) : 0f;
        if (rate == 0)
        {
            calm = Mathf.Max(0, calm - dt);
            return 0;
        }
        return Cool(dt, rate);
    }

    private int Cool(float dt, float rate)
    {
        calm += dt * rate;
        while (calm >= SecondsPerLevel)
        {
            calm -= SecondsPerLevel;
            if (--level != 0) continue;
            int earned = PendingCredits;
            this = default;
            return earned;
        }
        return 0;
    }
}
