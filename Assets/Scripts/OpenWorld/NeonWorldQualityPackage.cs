using System;

// The opt-in reference mode permits before/after captures from the same player.
// Ordinary games always receive the approved presentation and streaming fixes.
public static class NeonWorldQualityPackage
{
    static readonly bool referenceRequested=Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-world-quality-before")>=0;
    public static bool Enabled => !NeonSaveSystem.IsDiagnosticRun || !referenceRequested;
}
