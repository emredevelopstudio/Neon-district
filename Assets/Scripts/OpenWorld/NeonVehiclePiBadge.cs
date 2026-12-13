using UnityEngine;

internal static class NeonVehiclePiBadge
{
    private static GUIStyle classStyle;

    internal static Color Tint(string vehicleClass) => vehicleClass switch
    {
        "C" => new Color(.72f, .88f, .50f),
        "B" => new Color(.42f, .87f, .76f),
        "A" => new Color(.54f, .77f, 1f),
        "S1" => new Color(.82f, .67f, 1f),
        "S2" => new Color(1f, .65f, .43f),
        "X" => new Color(1f, .49f, .66f),
        _ => new Color(.80f, .83f, .87f)
    };

    internal static void Draw(Rect rect, NeonVehiclePerformance.Rating rating)
    {
        NeonGarageMenuTheme.Initialize();
        DrawBadge(rect, rating.Label, rating.Class, NeonGarageMenuTheme.Center);
    }

    internal static void DrawClass(Rect rect, NeonVehicleClassRecommendation recommendation, float scale = 1f)
    {
        if (!recommendation.Visible) return;
        NeonGarageMenuTheme.Initialize();
        classStyle ??= new GUIStyle(NeonGarageMenuTheme.Small) { alignment = TextAnchor.MiddleCenter };
        classStyle.fontSize = Mathf.Max(1, Mathf.RoundToInt(15f * scale));
        DrawBadge(rect, recommendation.Label, recommendation.Minimum, classStyle);
    }

    private static void DrawBadge(Rect rect, string label, string vehicleClass, GUIStyle style)
    {
        var tint = Tint(vehicleClass);
        NeonGarageMenuTheme.Fill(rect, new Color(tint.r, tint.g, tint.b, .13f));
        NeonGarageMenuTheme.Label(rect, "[" + label + "]", style, tint);
    }
}
