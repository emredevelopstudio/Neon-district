using System;
using UnityEngine;

internal static partial class NeonDestinations
{
    // The legacy layout is accessible only to the opt-in, save-protected survey.
    internal static bool DealerBaseline => NeonSaveSystem.IsDiagnosticRun && baselineRequested;
    private static readonly bool baselineRequested = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-showroom-baseline") >= 0;
    private static readonly string[] WestStock = { "bmw", "bmw_m4_f82", "bmw_m4_g82", "c63_coupe", "bmw_m5_f90", "nissan_skyline_rb26", "nissan_gtr_r35_nismo", GarageVehicleCollection.E46Id };
    private static readonly string[] StadtStock = { "porsche_911_turbo_s", "audi_r8_v10_gt", "ferrari_laferrari", "lamborghini_svj", "porsche_911_gt2_rs", "bmw_m8_f92", "bugatti_chiron" };
    private static readonly string[] OstStock = { "toyota_supra_a80", "c63_coupe", "nissan_skyline_rb26", "bmw_m4_g82", "porsche_911_turbo_s", "bmw_m4_f82", "audi_r8_v10_gt", "porsche_911_gt3_rs_992" };
    private static string[] DealerStock(string id) => id == "westbogen" ? WestStock : id == "stadtblick" ? StadtStock : OstStock;
    internal static float DisplayHeight(Site site, int index) => site.Use == Purpose.Dealer && !DealerBaseline ?
        index == 7 ? DealerGallery + DealerPodiumRise : DealerFloor : RoadY + .025f;
    internal static float DisplayYaw(Site site, int index, float x) => site.Use == Purpose.Dealer && !DealerBaseline ?
        index == 7 ? 250 : 180 + (x < 0 ? -16 : x > 0 ? 16 : 0) : 180 + (x < 0 ? -19 : 19);
    internal static Vector3 SellerPosition(Site site) => DealerBaseline ? site.At(22,80,RoadY+.025f) : site.ContentAt(11.7f,86,DealerFloor);
}
