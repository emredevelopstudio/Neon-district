using UnityEngine;

internal readonly struct NeonVehicleClassRecommendation
{
    internal const string FirstCareerClass = "B";
    internal enum Fit { Unknown, Ready, OneBelow, TwoOrMoreBelow }

    internal readonly string Minimum, Maximum;
    internal bool Visible => Minimum != null;
    internal string Label => Maximum == null ? Minimum : Minimum + "–" + Maximum;

    internal NeonVehicleClassRecommendation(string minimum, string maximum = null)
    {
        Minimum = OptionalClass(minimum);
        Maximum = Minimum != null && Level(maximum) > Level(Minimum) ? maximum : null;
    }

    private static int Level(string vehicleClass) => vehicleClass switch
    {
        "D" => 0, "C" => 1, "B" => 2, "A" => 3, "S1" => 4, "S2" => 5, "X" => 6, _ => -1
    };

    internal static string OptionalClass(string value) => Level(value) >= Level(FirstCareerClass) ? value : null;

    internal static string ActiveClass(PrototypeCarController car) =>
        NeonVehiclePerformance.TrySaved(car != null ? car.GetComponent<VillaVehicleSelection>()?.ActiveVehicleId : null, out var rating)
            ? rating.Class : null;

    internal Fit Compare(string vehicleClass)
    {
        int actual = Level(vehicleClass);
        if (!Visible || actual < 0) return Fit.Unknown;
        int difference = Level(Minimum) - actual;
        return difference <= 0 ? Fit.Ready : difference == 1 ? Fit.OneBelow : Fit.TwoOrMoreBelow;
    }

    internal string Text(string vehicleClass)
    {
        if (!Visible) return null;
        string label = "Empfohlen: " + Label;
        return Compare(vehicleClass) switch
        {
            Fit.Ready => label + " · Bereit",
            Fit.OneBelow => label + $" · Dein Wagen: {vehicleClass} · Upgrade ratsam",
            Fit.TwoOrMoreBelow => label + $" · Dein Wagen: {vehicleClass} · deutlich darunter",
            _ => label
        };
    }

    internal string ShortStatus(string vehicleClass) => Compare(vehicleClass) switch
    {
        Fit.Ready => "Bereit",
        Fit.OneBelow => "Upgrade",
        Fit.TwoOrMoreBelow => "Deutlich ↓",
        _ => null
    };

    internal Color StatusTint(string vehicleClass) => Compare(vehicleClass) switch
    {
        Fit.Ready => NeonGarageMenuTheme.Accent,
        Fit.OneBelow => new Color(1f, .85f, .45f),
        Fit.TwoOrMoreBelow => new Color(1f, .64f, .43f),
        _ => NeonGarageMenuTheme.Muted
    };
}
