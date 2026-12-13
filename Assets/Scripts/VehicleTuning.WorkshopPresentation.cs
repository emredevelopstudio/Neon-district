using UnityEngine;

public sealed partial class VehicleTuning
{
    private void DrawWorkshopSummary(PowertrainMetrics motor, PowertrainMetrics baseline,
        IdealPerformance shown, IdealPerformance installed, bool preview)
    {
        const float start = 704f, width = 217.6f;
        Metric(0, "Leistung [PS]", motor.PeakPowerPS.ToString("0"), preview ? Trend(baseline.PeakPowerPS, motor.PeakPowerPS) : 0);
        Metric(1, "Drehmoment [Nm]", motor.PeakTorqueNm.ToString("0"), preview ? Trend(baseline.PeakTorqueNm, motor.PeakTorqueNm) : 0);
        Metric(2, "0–100 km/h [s]", EstimateNumber(shown.zeroTo100, "0.00"), preview ? Trend(shown.zeroTo100, installed.zeroTo100) : 0);
        Metric(3, "Vmax [km/h]", EstimateNumber(shown.topSpeed, "0"), preview ? Trend(installed.topSpeed, shown.topSpeed) : 0);
        // Actual per-wheel brake torque used by the controller. No invented
        // stopping distance: tyre adhesion, ABS and road surface also matter.
        float brake = profile.ServiceBrakeTorque(!preview);
        Metric(4, "Bremsmoment [Nm]", brake.ToString("0"), preview ? Trend(profile.ServiceBrakeTorque(true), brake) : 0);
        void Metric(int index, string title, string value, int trend)
        {
            float x = start + index * width;
            WorkshopLabel(new Rect(x, 125, width, 39), title, 27, SoftInk, TextAnchor.MiddleCenter);
            WorkshopLabel(new Rect(x, 164, width, 46), value, 40,
                trend > 0 ? Lime : trend < 0 ? Loss : Ink, TextAnchor.MiddleCenter);
            if (trend != 0) WorkshopLabel(new Rect(x, 208, width, 29), trend > 0 ? "▴" : "▾", 25,
                trend > 0 ? Lime : Loss, TextAnchor.MiddleCenter);
        }
    }

    private readonly System.Collections.Generic.Dictionary<(Font, int, char), float> workshopGlyphWidths =
        new System.Collections.Generic.Dictionary<(Font, int, char), float>();

    private void WorkshopGlyphLabel(Rect area, string value, Font bodyFont, int size, TextAnchor align, float tracking)
    {
        float Width(char c)
        {
            Font font = System.Array.IndexOf(WorkshopSymbolCharacters, c) >= 0 ? workshopSymbols : bodyFont;
            var key = (font, size, c);
            if (!workshopGlyphWidths.TryGetValue(key, out float width))
            {
                workshopText.font = font; workshopText.fontSize = size;
                width = workshopText.CalcSize(new GUIContent(c.ToString())).x;
                workshopGlyphWidths[key] = width;
            }
            return width;
        }
        float total = 0f;
        foreach (char c in value) total += Width(c) + tracking;
        total = Mathf.Max(0f, total - tracking);
        float x = align == TextAnchor.MiddleCenter ? area.center.x - total / 2f :
            align == TextAnchor.MiddleRight ? area.xMax - total : area.x;
        workshopText.alignment = TextAnchor.MiddleLeft;
        foreach (char c in value)
        {
            float width = Width(c);
            workshopText.font = System.Array.IndexOf(WorkshopSymbolCharacters, c) >= 0 ? workshopSymbols : bodyFont;
            workshopText.fontSize = size;
            GUI.Label(new Rect(x, area.y, width + 1f, area.height), c.ToString(), workshopText);
            x += width + tracking;
        }
    }
}
