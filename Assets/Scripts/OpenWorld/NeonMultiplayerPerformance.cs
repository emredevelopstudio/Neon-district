using UnityEngine;

// The original path exists only for same-build diagnostic comparisons.
internal static class NeonMultiplayerPerformance
{
    internal static bool Baseline { get; set; }
    internal static bool Enabled => !NeonSaveSystem.IsDiagnosticRun || !Baseline;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){Baseline=false;}
}
