using System;
using System.Diagnostics;
using UnityEngine;

// Shared rules: clocks are monotonic wall time, never scaled Unity time.
public static class NeonRaceClock
{
    public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
}

public sealed class NeonLapRules
{
    [Serializable] public sealed class Settings
    {
        public float edgeTolerance = .18f;
        public double graceSeconds = .35, longExcursionSeconds = 1.5, severeExcursionSeconds = 4;
        public double shortPenalty = 3, longPenalty = 3, severePenalty = 3;
        public float maximumSpeed = 155f, maximumSampleGap = 1.5f;
        public float maximumSlowGap = 12f, slowGapDistance = 20f, slowGapSpeed = 5f;
    }
    public readonly Settings Config;
    public double Penalty { get; private set; }
    public string Notice { get; private set; }
    public double NoticeUntil { get; private set; }
    public bool Invalid { get; private set; }
    public string InvalidReason { get; private set; }
    private bool sampled, excursion;
    private double previousTime, excursionStart, charged, excursionProgress, excursionTravel;
    private Vector3 previousPosition;
    private float previousStation, entrySpeed;
    public NeonLapRules(Settings config = null) { Config = config ?? new Settings(); }
    public void Reset()
    {
        Penalty = 0; sampled = excursion = Invalid = false; InvalidReason = Notice = null;
        charged = excursionProgress = excursionTravel = 0; NoticeUntil = 0;
    }
    public void Invalidate(string reason) { Invalid = true; InvalidReason = reason; }
    // At least two wheel centres must be beyond asphalt + legal curbs + tolerance.
    // Airborne cars still use wheel positions: jumping across grass is no exemption.
    public double Sample(Vector3 position, float station, float length, int outsideWheels, double now, bool normalSpeed)
    {
        double before = Penalty;
        if (!normalSpeed) Invalidate("Spielgeschwindigkeit verändert");
        if (!sampled)
        {
            sampled = true; previousPosition = position; previousStation = station; previousTime = now;
            return 0;
        }
        double dt = now - previousTime;
        float movement = Vector3.Distance(position, previousPosition);
        float progress = Mathf.Repeat(station - previousStation + length * .5f, length) - length * .5f;
        bool slowGap = dt <= Config.maximumSlowGap && movement <= Config.slowGapDistance &&
            Math.Abs(progress) <= Config.slowGapDistance && movement <= Config.slowGapSpeed * dt + 2f;
        if (dt <= 0 || (dt > Config.maximumSampleGap && !slowGap) || movement > Config.maximumSpeed * dt + 4f)
            Invalidate("Bewegung oder Zeitabstand unplausibel");
        if (Math.Abs(progress) > movement * 1.8f + 8f) Invalidate("Streckenabschnitt übersprungen");
        if (outsideWheels >= 2)
        {
            if (!excursion)
            {
                excursion = true; excursionStart = previousTime; charged = excursionProgress = excursionTravel = 0;
                entrySpeed = Mathf.Clamp((float)(movement / Math.Max(.001, dt)), 5f, 10f);
            }
            excursionProgress += Math.Max(0, progress); excursionTravel += movement;
            double duration = now - excursionStart;
            // Fixed sporting rule also applies to scenes saved with older 1/2/3 settings.
            double target = duration < Config.graceSeconds ? 0 : 3;
            Charge(target, now);
            if (duration >= Config.graceSeconds && (excursionProgress-excursionTravel > 4 ||
                duration >= Config.severeExcursionSeconds && excursionProgress > 50))
                Invalidate("Bewusstes Abkürzen außerhalb der Strecke");
        }
        else if (excursion)
        {
            // Compensate for shortened path, not ordinary parallel grass travel.
            // Dense mandatory gates independently reject larger shortcuts.
            if (now - excursionStart >= Config.graceSeconds)
                {
                    excursionProgress += Math.Max(0, progress); excursionTravel += movement;
                    double savedDistance = Math.Max(0, excursionProgress - excursionTravel - 1);
                    if(savedDistance > 4) Invalidate("Bewusstes Abkürzen außerhalb der Strecke");
                }
            excursion = false;
        }
        previousPosition = position; previousStation = station; previousTime = now;
        return Penalty - before;
    }
    private void Charge(double target, double now)
    {
        if (target <= charged) return;
        Penalty += target - charged; charged = target;
        Notice = "Strecke verlassen: +" + target.ToString("F3", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) + " s";
        NoticeUntil = now + 5;
    }
    public static int OutsideWheels(PrototypeCarController car, Func<Vector3, bool> allowed)
    {
        int count = 0, total = 0;
        if (car.wheels != null) foreach (var wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            total++;
            if (!allowed(wheel.collider.transform.TransformPoint(wheel.collider.center))) count++;
        }
        return total >= 4 ? count : (allowed(car.transform.position) ? 0 : 4);
    }
}
