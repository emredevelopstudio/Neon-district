internal static class NeonClubUnlocks
{
    internal const int Regular = 1, ShiftLead = 2, Legend = 3, LegendBonus = 10;

    internal static int VehicleRank(string model) => model switch
    {
        "bmw_m4_f82" or "bmw_m4_g82" or "bmw_m5_f90" or
            "nissan_gtr_r35_nismo" => Regular,
        "porsche_911_turbo_s" or "porsche_911_gt2_rs" or "audi_r8_v10_gt" or "bmw_m8_f92" => ShiftLead,
        "lamborghini_svj" or "ferrari_laferrari" or "bugatti_chiron" or "porsche_911_gt3_rs_992" => Legend,
        _ => 0
    };

    // Developer sessions test every part and dealer car; club rank display and event bonus stay unchanged.
    internal static int MissingRank(int required, int rank, bool owned) => !owned && rank < required && !DeveloperUnlocked ? required : 0;

    private static bool DeveloperUnlocked
    {
        get
        {
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
            return NeonDeveloperMode.Active;
#else
            return false;
#endif
        }
    }
    internal static string RankName(int rank) => NeonLateShiftData.Current?.raenge[rank] ?? (rank switch
    {
        Regular => "Stammfahrer", ShiftLead => "Schichtleiter", Legend => "Legende am Midnight Yard", _ => "Neuling"
    });
    internal static string Requirement(int rank) => "Ab Rang: " + RankName(rank);
    internal static string Benefits(int rank) => rank switch
    {
        Legend => "Voller Händlerbestand · Club-Teile · +10 % Eventprämien",
        ShiftLead => "Sport- und High-End-Fahrzeuge · Club-Teile in der Werkstatt",
        Regular => "Basisbestand und zusätzliche Sportfahrzeuge",
        _ => "Basisbestand und Werkstatt"
    };
}
