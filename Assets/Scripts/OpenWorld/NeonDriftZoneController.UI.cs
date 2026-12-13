using UnityEngine;
using Action = NeonInputBindings.Action;

public sealed partial class NeonDriftZoneController
{
    private static readonly Color Panel = new Color(.027f, .061f, .071f, .95f);

    internal NeonCareerHud.EventLevel HudLevel
    {
        get
        {
            if (!body || !car || !CanDrive || MenuOpen) return NeonCareerHud.EventLevel.None;
            if (Running) return NeonCareerHud.EventLevel.Running;
            if (mode == Mode.Result && (savePending || Time.unscaledTime < noticeUntil)) return NeonCareerHud.EventLevel.Result;
            return Contains(body.position) && (car.SpeedKmh < MenuSpeed || (notice != null && Time.unscaledTime < noticeUntil))
                ? NeonCareerHud.EventLevel.Hint : NeonCareerHud.EventLevel.None;
        }
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint && !MenuOpen) return;
        if (body == null || (!Contains(body.position) && !Running && mode != Mode.Result) || OverlayOpen || !CanDrive) return;
        NeonGarageMenuTheme.Initialize();
        Rect safe = Screen.safeArea;
        float scale = Mathf.Min(safe.width / 480f, Mathf.Clamp(safe.height / 820f, .66f, 1.35f));
        float top = Screen.height - safe.yMax;
        float center = safe.center.x;
        if (!MenuOpen)
        {
            var layout = NeonCareerHud.For(car, map);
            if (!layout.Visible || layout.Panel != NeonCareerHud.EventPanel.Drift) return;
            scale = layout.Scale;
            center = layout.Event.center.x;
            top = layout.Event.yMin - 16f * scale;
        }
        var matrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(center, top, 0f), Quaternion.identity, Vector3.one * scale) * matrix;
        try
        {
            if (MenuOpen) DrawMenu(safe.height / scale);
            else if (Running) DrawRunHud();
            else if (mode == Mode.Result && (savePending || Time.unscaledTime < noticeUntil)) DrawResult();
            else if (car.SpeedKmh < MenuSpeed || (mode == Mode.Idle && Time.unscaledTime < noticeUntil && notice != null))
            {
                string hint = Time.unscaledTime < noticeUntil && mode == Mode.Idle && notice != null ? notice :
                    NeonInputBindings.Label(Action.Interact) + "  Driftkai-Menü";
                DrawPanel(new Rect(-155f, 16f, 310f, 35f));
                NeonGarageMenuTheme.Label(new Rect(-144f, 16f, 288f, 35f), hint, NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Ink);
            }
        }
        finally { GUI.matrix = matrix; }
    }

    private void DrawMenu(float height)
    {
        float y = (height - 260f) * .5f;
        DrawPanel(new Rect(-218f, y, 436f, 260f));
        NeonGarageMenuTheme.Label(new Rect(-196f, y + 15f, 392f, 48f), "Driftkai Südhafen", NeonGarageMenuTheme.Heading);
        var best = NeonRaceLeaderboard.HarborDrift;
        NeonGarageMenuTheme.Label(new Rect(-196f, y + 71f, 392f, 24f),
            $"Highscore {best.HighScore:N0} · {NeonDriftScore.MedalLabel(best.BestMedal)}", NeonGarageMenuTheme.Small);
        if (NeonGarageMenuTheme.Button(new Rect(-196f, y + 109f, 392f, 41f), "90-Sekunden-Drift-Run", selected: !practiceSelected))
            BeginRun(false);
        if (NeonGarageMenuTheme.Button(new Rect(-196f, y + 159f, 392f, 41f), "Freies Driften", selected: practiceSelected))
            BeginRun(true);
        NeonGarageMenuTheme.Label(new Rect(-196f, y + 216f, 392f, 23f),
            "TAB Auswahl    ENTER Start    ESC Zurück", NeonGarageMenuTheme.Small);
    }

    private void DrawRunHud()
    {
        int seconds = Mathf.CeilToInt(score.Remaining);
        string clock = mode == Mode.Practice ? "Freies Driften" : $"Restzeit {seconds / 60}:{seconds % 60:00}";
        NeonDriftMedal reached = NeonDriftScore.MedalFor(score.Total);
        NeonDriftMedal target = reached < NeonDriftMedal.Gold ? reached + 1 : reached;
        string goal = reached == NeonDriftMedal.Gold ? "Gold erreicht" :
            $"Ziel {NeonDriftScore.MedalLabel(target)} · {NeonDriftScore.MedalTarget(target):N0}";

        DrawPanel(new Rect(-185f, 16f, 370f, 100f));
        NeonGarageMenuTheme.Label(new Rect(-154f, 23f, 308f, 21f),
            $"DRIFTKAI  ·  {clock}", NeonGarageMenuTheme.Small, NeonDestinations.Drift.Accent);
        NeonGarageMenuTheme.Label(new Rect(-154f, 45f, 308f, 28f), $"{score.Total:N0} Punkte");
        NeonGarageMenuTheme.Label(new Rect(-154f, 75f, 308f, 19f),
            $"Combo +{score.Combo:N0} ×{score.Multiplier}  ·  {goal}", NeonGarageMenuTheme.Small);
        string feedback = score.Feedback switch
        {
            NeonDriftScore.Change.Banked => $"+{score.FeedbackPoints:N0} Punkte gesichert",
            NeonDriftScore.Change.Impact => "Kollision",
            NeonDriftScore.Change.Spin => "Dreher",
            NeonDriftScore.Change.Stop => "Stillstand",
            NeonDriftScore.Change.LeftZone => "Wertungszone verlassen",
            NeonDriftScore.Change.Airborne => "Bodenkontakt verloren",
            _ => null
        };
        bool lost = feedback != null && score.Feedback != NeonDriftScore.Change.Banked;
        if (lost && score.FeedbackPoints > 0) feedback += $" · Combo −{score.FeedbackPoints:N0}";
        string hint = feedback ?? (!Contains(body.position) ? "Zurück in die Wertungszone fahren" :
            car.SpeedKmh < MenuSpeed ? NeonInputBindings.Label(Action.Interact) + "  Versuch beenden" :
            score.Combo > 0 ? "Sauber ausleiten zum Sichern" : null);
        if (hint != null) NeonGarageMenuTheme.Label(new Rect(-173f, 95f, 346f, 19f), hint, NeonGarageMenuTheme.Small,
            lost ? new Color(1f,.67f,.44f) : NeonGarageMenuTheme.Ink);
    }

    private void DrawResult()
    {
        string medal = NeonDriftScore.MedalLabel(NeonDriftScore.MedalFor(score.Total));
        DrawPanel(new Rect(-215f, 16f, 430f, 100f));
        NeonGarageMenuTheme.Label(new Rect(-184f, 23f, 368f, 27f), $"{score.Total:N0} Punkte · {medal}");
        if (savePending)
        {
            NeonGarageMenuTheme.Label(new Rect(-199f, 61f, 398f, 24f), "Speichern ausstehend · ENTER erneut versuchen", NeonGarageMenuTheme.Small);
            return;
        }
        string record = result.PersonalBest ? $"Neuer Rekord · bisher {result.PreviousBest:N0}" : $"Highscore {result.PreviousBest:N0}";
        NeonGarageMenuTheme.Label(new Rect(-184f, 54f, 385f, 24f), record, NeonGarageMenuTheme.Small);
        string reward = result.NewMedals > 0 ? " · inkl. Erstbonus" : result.Credits > 0 ? " · Wiederholungsbonus" : "";
        NeonGarageMenuTheme.Label(new Rect(-184f, 82f, 385f, 23f), $"+{result.Credits:N0} Cr{reward}", NeonGarageMenuTheme.Small);
    }

    private static void DrawPanel(Rect rect)
    {
        NeonGarageMenuTheme.Fill(rect, Panel);
        NeonGarageMenuTheme.Fill(new Rect(rect.x, rect.y, 3f, rect.height), NeonDestinations.Drift.Accent);
    }
}
