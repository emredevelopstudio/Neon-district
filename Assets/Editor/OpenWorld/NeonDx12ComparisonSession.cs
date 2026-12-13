#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using UnityEditor;
using UnityEngine;

// Own the normal Unity project lock while the external Windows players run.
[InitializeOnLoad]
public static class NeonDx12ComparisonSession
{
    const string Key = "NeonDistrict.DX12Comparison.Stage";
    const string Folder = "Projektmaterial/DX12-Standard-20261107";

    static NeonDx12ComparisonSession()
    {
        EditorApplication.delayCall += Resume;
    }

    public static void Run()
    {
        SessionState.SetString(Key, "BuildBefore");
        Resume();
    }

    public static void RunOptimized()
    {
        SessionState.SetString(Key, "BuildAfter");
        Resume();
    }

    static void Resume()
    {
        if (string.IsNullOrEmpty(SessionState.GetString(Key, ""))) return;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (File.Exists(Folder + "/Abbruch.request"))
        {
            SessionState.SetString(Key, "");
            EditorApplication.update -= Tick;
            EditorApplication.Exit(1);
            return;
        }
        string stage = SessionState.GetString(Key, "");
        try
        {
            switch (stage)
            {
                case "BuildBefore":
                    SessionState.SetString(Key, "Building");
                    EditorApplication.update -= Tick;
                    NeonDx12PresentationBuild.RunBaseline();
                    Ready("Vorher");
                    break;
                case "WaitVorher":
                    if (!File.Exists(Folder + "/Nachher.request")) break;
                    SessionState.SetString(Key, "BuildAfter");
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    break;
                case "BuildAfter":
                    SessionState.SetString(Key, "Building");
                    EditorApplication.update -= Tick;
                    NeonDx12PresentationBuild.Run();
                    Ready("Nachher");
                    break;
                case "WaitNachher":
                    if (!File.Exists(Folder + "/Abschluss.request")) break;
                    SessionState.SetString(Key, "");
                    EditorApplication.update -= Tick;
                    EditorApplication.Exit(0);
                    return;
            }
        }
        catch (Exception error)
        {
            File.WriteAllText(Folder + "/Sitzung-Fehler.txt", error.ToString());
            SessionState.SetString(Key, "");
            UnityEngine.Debug.LogException(error);
            EditorApplication.Exit(1);
        }
        // This controller has no graphics device and does no measured work.
        Thread.Sleep(50);
    }

    static void Ready(string name)
    {
        SessionState.SetString(Key, "Wait" + name);
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        File.WriteAllText(Folder + "/" + name + ".ready",
            Process.GetCurrentProcess().Id + Environment.NewLine +
            Application.unityVersion + Environment.NewLine +
            File.ReadAllText("Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data/boot.config"));
    }
}
#endif
