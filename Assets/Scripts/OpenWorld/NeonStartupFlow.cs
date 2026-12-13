using System;

internal static class NeonStartupFlow
{
    private static readonly bool CompareFullMenuPreparation =
        Array.IndexOf(Environment.GetCommandLineArgs(), "-loading-full-menu-preparation") >= 0;

    // Diagnostic probes can still exercise the complete menu preparation.
    // Normal play prepares the actual destination behind the launch cover.
    internal static bool FullMenuPreparation => CompareFullMenuPreparation || NeonSaveSystem.IsDiagnosticRun;
    internal static bool MenuCanStart => !FullMenuPreparation || NeonMenuPreloader.Ready;
}
