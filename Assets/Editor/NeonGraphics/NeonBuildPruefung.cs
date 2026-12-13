#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

// Runs every pre-build check of the project once, without exporting a player, and lists each failure.
// A full Windows build takes over half an hour and stops at the first failing check; this lists them all
// in a few minutes. Checks that need a real BuildReport (graphics API, physics mode, FMOD) are skipped.
// Batch mode: -executeMethod NeonBuildPruefung.Run
public static class NeonBuildPruefung
{
    public static void Run()
    {
        int failed = 0;
        var lines = new List<string>();
        NeonExactNavigationBakeTool.EvidenceTolerant = true; // as in NeonGrafikBuild.BuildInto
        try
        {
            NeonReferenceUrbanPhysicalValidation.PreparePublishedReport();
            lines.Add("PASS  PreparePublishedReport (wie NeonGrafikBuild)");
        }
        catch (Exception e) { failed++; lines.Add("FAIL  PreparePublishedReport: " + Flat(e)); }

        foreach (Type type in TypeCache.GetTypesDerivedFrom<IPreprocessBuildWithReport>())
        {
            if (type.IsAbstract || type.IsInterface || type.Namespace != null && type.Namespace.StartsWith("FMOD")) continue;
            IPreprocessBuildWithReport check;
            try { check = (IPreprocessBuildWithReport)Activator.CreateInstance(type, true); }
            catch (Exception e) { lines.Add("SKIP  " + type.FullName + " (nicht erzeugbar: " + e.GetType().Name + ")"); continue; }
            try
            {
                check.OnPreprocessBuild(null);
                lines.Add("PASS  " + type.FullName);
            }
            catch (NullReferenceException) { lines.Add("SKIP  " + type.FullName + " (braucht echten BuildReport)"); }
            catch (Exception e) { failed++; lines.Add("FAIL  " + type.FullName + ": " + Flat(e)); }
        }
        foreach (string line in lines) Debug.Log("NEON BUILD PRUEFUNG " + line);
        Debug.Log("NEON BUILD PRUEFUNG ENDE fehler=" + failed);
        if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 2);
    }

    static string Flat(Exception e)
    {
        while (e.InnerException != null && (e is System.Reflection.TargetInvocationException || e is TypeInitializationException)) e = e.InnerException;
        return e.GetType().Name + ": " + e.Message.Replace('\n', ' ').Replace('\r', ' ');
    }
}
#endif
