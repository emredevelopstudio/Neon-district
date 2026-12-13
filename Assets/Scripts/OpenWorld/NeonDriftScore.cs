using System;
using UnityEngine;

public enum NeonDriftMedal { None, Bronze, Silver, Gold }

// Value type so a caller can inspect career progress without changing it.
[Serializable]
public struct NeonDriftProgress
{
    [SerializeField] private int highScore, cleanRuns;
    [SerializeField] private NeonDriftMedal bestMedal;
    [SerializeField] private string lastRun;

    public int HighScore => highScore;
    public NeonDriftMedal BestMedal => bestMedal;
    public int CleanRuns => cleanRuns;
    public bool HasMedal(NeonDriftMedal medal) => medal > NeonDriftMedal.None && medal <= bestMedal;

    internal bool IsValid() => highScore >= 0 && highScore <= NeonDriftScore.MaximumScore && cleanRuns >= 0 &&
        bestMedal >= NeonDriftMedal.None && bestMedal <= NeonDriftMedal.Gold &&
        (string.IsNullOrEmpty(lastRun) || ValidRunId(lastRun));

    internal bool TryRecord(string runId, int score, bool clean, out NeonDriftPayout payout)
    {
        payout = default;
        if (!ValidRunId(runId) || runId == lastRun || score < 0 || score > NeonDriftScore.MaximumScore) return false;
        NeonDriftMedal medal = NeonDriftScore.MedalFor(score);
        int previousBest = highScore;
        int newMedals = Math.Max(0, (int)medal - (int)bestMedal);
        bool record = score > highScore;
        if (record) highScore = score;
        if (medal > bestMedal) bestMedal = medal;
        if (clean && score > 0 && cleanRuns < int.MaxValue) cleanRuns++;
        lastRun = runId;
        int reward = NeonDriftScore.MedalCredits(medal) + newMedals * NeonDriftScore.FirstMedalCredits;
        payout = new NeonDriftPayout(medal, NeonPlayerPropertyCatalog.AddEventBonus(reward), previousBest, record, newMedals);
        return true;
    }

    private static bool ValidRunId(string id) => Guid.TryParseExact(id, "N", out Guid guid) && guid != Guid.Empty;
}

internal readonly struct NeonDriftPayout
{
    internal readonly NeonDriftMedal Medal;
    internal readonly int Credits;
    internal readonly int PreviousBest, NewMedals;
    internal readonly bool PersonalBest;

    internal NeonDriftPayout(NeonDriftMedal medal, int credits, int previousBest, bool personalBest, int newMedals)
    {
        Medal = medal;
        Credits = credits;
        PreviousBest = previousBest;
        NewMedals = newMedals;
        PersonalBest = personalBest;
    }
}

internal sealed class NeonDriftScore
{
    internal enum Change { None, Banked, Impact, Spin, Stop, LeftZone, Airborne }
    internal const float RunSeconds = 90f;
    internal const int FirstMedalCredits = 6000;
    internal const int MaximumScore = 120000;
    private const float MinimumDriftSpeed = 24f, MinimumDriftAngle = 17f, SpinAngle = 75f;
    private const float BankAngle = 10f, CleanExitSeconds = .4f, LinkTimeout = 1.1f;
    private float points, linkedSeconds, exitSeconds, gapSeconds, impactCooldown;
    private float feedbackSeconds;
    private bool inside = true;
    internal Change Feedback { get; private set; }
    internal int FeedbackPoints { get; private set; }

    internal float Remaining { get; private set; }
    internal NeonDriftScore(float duration = RunSeconds) => Remaining = duration;
    internal int Total { get; private set; }
    internal int Combo => Mathf.RoundToInt(points);
    internal int Multiplier => 1 + Mathf.Clamp((int)(linkedSeconds / 2.5f), 0, 3);
    internal bool HadFault { get; private set; }

    internal static int MedalTarget(NeonDriftMedal medal) => medal switch
    {
        NeonDriftMedal.Bronze => 3500, NeonDriftMedal.Silver => 8500, NeonDriftMedal.Gold => 15500, _ => 0
    };
    internal static int MedalCredits(NeonDriftMedal medal) => medal switch
    {
        NeonDriftMedal.Bronze => 3600, NeonDriftMedal.Silver => 8000, NeonDriftMedal.Gold => 14000, _ => 0
    };
    internal static NeonDriftMedal MedalFor(int score) => score >= MedalTarget(NeonDriftMedal.Gold) ? NeonDriftMedal.Gold :
        score >= MedalTarget(NeonDriftMedal.Silver) ? NeonDriftMedal.Silver :
        score >= MedalTarget(NeonDriftMedal.Bronze) ? NeonDriftMedal.Bronze : NeonDriftMedal.None;
    internal static string MedalLabel(NeonDriftMedal medal) => medal switch
    {
        NeonDriftMedal.Bronze => "Bronze", NeonDriftMedal.Silver => "Silber", NeonDriftMedal.Gold => "Gold", _ => "Keine Medaille"
    };

    internal bool Step(float seconds, float slipAngle, float speedKmh, bool grounded, bool timed, bool inZone = true)
    {
        if (timed)
        {
            seconds = Mathf.Min(seconds, Remaining);
            Remaining = Mathf.Max(0f, Remaining - seconds);
        }
        if (seconds <= 0f) return timed && Remaining == 0f;
        feedbackSeconds -= seconds;
        if (feedbackSeconds <= 0f) Feedback = Change.None;
        if (inZone) UpdateCombo(seconds, Mathf.Abs(slipAngle), speedKmh, grounded);
        else if (inside) BreakCombo(Change.LeftZone);
        inside = inZone;
        if (!timed || Remaining > 0f) return false;
        ClearCombo();
        return true;
    }

    private void UpdateCombo(float seconds, float angle, float speed, bool grounded)
    {
        if (impactCooldown > 0f)
        {
            impactCooldown -= seconds;
            return;
        }
        if ((speed >= MinimumDriftSpeed && angle >= SpinAngle) ||
            (points > 0f && (speed < 3f || angle >= SpinAngle)))
        {
            BreakCombo(speed < 3f ? Change.Stop : Change.Spin);
            return;
        }
        if (grounded && speed >= MinimumDriftSpeed && angle >= MinimumDriftAngle && angle < SpinAngle)
        {
            linkedSeconds += seconds;
            gapSeconds = exitSeconds = 0f;
            float angleQuality = Mathf.InverseLerp(MinimumDriftAngle, 52f, angle);
            float speedQuality = Mathf.InverseLerp(MinimumDriftSpeed, 105f, speed);
            points += (80f + 140f * angleQuality + 120f * speedQuality) * Multiplier * seconds;
            return;
        }
        if (points <= 0f) return;

        gapSeconds += seconds;
        exitSeconds = grounded && speed >= 14f && angle <= BankAngle ? exitSeconds + seconds : 0f;
        if (exitSeconds >= CleanExitSeconds || (grounded && gapSeconds >= LinkTimeout))
        {
            SetFeedback(Change.Banked);
            Total = Mathf.Min(MaximumScore, Total + Combo);
            ClearCombo();
        }
        else if (gapSeconds >= LinkTimeout) BreakCombo(Change.Airborne);
    }

    internal void Impact()
    {
        BreakCombo(Change.Impact);
        impactCooldown = .45f;
    }

    private void BreakCombo(Change reason)
    {
        HadFault = true;
        if (points > 0f || reason == Change.LeftZone) SetFeedback(reason);
        ClearCombo();
    }

    private void SetFeedback(Change change)
    {
        Feedback = change;
        FeedbackPoints = Combo;
        feedbackSeconds = 2.5f;
    }

    private void ClearCombo() => points = linkedSeconds = exitSeconds = gapSeconds = 0f;
}
