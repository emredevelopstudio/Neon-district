#if UNITY_EDITOR || NEON_CAREER_QA
using System;
using System.IO;
using UnityEngine;

internal static class NeonCareerTestFiles
{
#if UNITY_EDITOR
    internal static bool Isolated => UnityEditor.SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
    internal static string DirectoryPath => Path.GetFullPath("Logs");
    internal static string SavePath
    {
        get => UnityEditor.SessionState.GetString("NeonDistrict.MapUi.SavePath", "");
        set => UnityEditor.SessionState.SetString("NeonDistrict.MapUi.SavePath", value);
    }
#else
    internal static readonly bool Story = Array.IndexOf(Environment.GetCommandLineArgs(), "-career-story-check") >= 0;
    internal static readonly bool ChapterThree = Array.IndexOf(Environment.GetCommandLineArgs(), "-career-chapter3-check") >= 0;
    static readonly bool Drive = Array.IndexOf(Environment.GetCommandLineArgs(), "-career-drive-check") >= 0;
    internal static bool Isolated => Drive || Story || ChapterThree;
    internal static string DirectoryPath
    {
        get
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, ChapterThree ? "-career-chapter3-check" : Story ? "-career-story-check" : "-career-drive-check");
            if (i < 0 || i + 1 >= args.Length || !Path.IsPathFullyQualified(args[i + 1]))
                throw new InvalidOperationException("Absolute career test output directory required.");
            return args[i + 1];
        }
    }
    static string savePath;
    internal static string SavePath
    {
        get => savePath ??= Path.Combine(Application.temporaryCachePath, "CareerQA", Guid.NewGuid().ToString("N"), "save.json");
        set => savePath = value;
    }
#endif
    internal static void Capture(string name)
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-career-metrics-only") < 0)
            ScreenCapture.CaptureScreenshot(Path.Combine(DirectoryPath, name));
    }
}
#endif
