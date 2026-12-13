using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in Windows GPU check: exercises the regular menu without input or saves.
public sealed class NeonGaragePreloadCheck : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if ((Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-menu-preload-check") < 0 &&
             Array.IndexOf(Environment.GetCommandLineArgs(), "-loading-start-proof") < 0) || FindAnyObjectByType<NeonGaragePreloadCheck>() != null) return;
        var owner = new GameObject("Main menu GPU preload check");
        DontDestroyOnLoad(owner); owner.AddComponent<NeonGaragePreloadCheck>();
    }
    IEnumerator Start()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-loading-start-proof") >= 0)
        { yield return CheckRealStart(); yield break; }
        double start = Time.realtimeSinceStartupAsDouble;
        float maximum = 0;
        string directory = null;
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-menu-proof") directory = args[i + 1];
        if (string.IsNullOrEmpty(directory)) { Debug.LogError("Menu GPU proof directory missing"); Application.Quit(1); yield break; }
        Directory.CreateDirectory(directory);
        while (Time.realtimeSinceStartupAsDouble - start < 330)
        {
            var menu = FindAnyObjectByType<NeonPauseMenu>();
            if (menu != null && menu.MainMenuOpen) break;
            yield return null;
        }
        // Exercise the normal automatic menu preparation, without starting it
        // from this probe (which would mask a broken startup connection).
        bool automatic = NeonMenuPreloader.Running || NeonMenuPreloader.Ready;
        bool monotonic = true, prematureComplete = false;
        float previous = 0;
        bool captured = false;
        while (!NeonMenuPreloader.Ready && NeonMenuPreloader.Error == null && Time.realtimeSinceStartupAsDouble - start < 330)
        {
            maximum = Mathf.Max(maximum, NeonMenuPreloader.Progress);
            monotonic &= NeonMenuPreloader.Progress + .0001f >= previous;
            prematureComplete |= NeonMenuPreloader.Progress >= 1;
            previous = NeonMenuPreloader.Progress;
            if (!captured && maximum > .05f && maximum < .95f)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(directory, "Hauptmenue-Vorladen.png"));
                captured = true;
            }
            yield return null;
        }
        bool passed = automatic && monotonic && !prematureComplete && maximum > 0 && maximum < 1 &&
            NeonMenuPreloader.Ready && NeonWorldLoading.Succeeded && NeonWorldLoading.LastReleaseMissing == 0 &&
            NeonVegetationWarmup.Ready && NeonWorldShaderWarmup.Ready;
        string report = "result=" + (passed ? "PASS" : "FAIL") + "\nprogress=" + NeonMenuPreloader.Progress +
            "\nobservedIntermediate=" + maximum + "\nseconds=" + (Time.realtimeSinceStartupAsDouble - start).ToString("F2") +
            "\nusedCache=" + NeonMenuPreloader.UsedCache + "\nautomatic=" + automatic + "\nmonotonic=" + monotonic +
            "\nprematureComplete=" + prematureComplete + "\nworldShadersReady=" + NeonWorldShaderWarmup.Ready +
            "\nvegetationShadersReady=" + NeonVegetationWarmup.Ready + "\nerror=" + NeonMenuPreloader.Error + "\n";
        File.WriteAllText(Path.Combine(directory, NeonMenuPreloader.UsedCache ? "Windows-GPU-Vorladen-Cache.txt" : "Windows-GPU-Vorladen.txt"), report);
        Debug.Log("MENU GPU PRELOAD CHECK " + report);
        if (passed)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(directory, "Hauptmenue-Bereit.png"));
            yield return null;
            yield return null;
        }
        if (passed && Array.IndexOf(args, "-neon-loading-transition-check") >= 0)
        {
            int releases = NeonWorldLoading.ReleaseCount;
            NeonLaunchCover.Show();
            yield return null;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(directory, "Ladebildschirm.png"));
            yield return null;
            NeonStartMenu.FreshAfterReload = true;
            NeonWorldLoading.UseGarageLaunchCover();
            var oldMenu = FindAnyObjectByType<NeonPauseMenu>();
            typeof(NeonPauseMenu).GetMethod("Resume", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(oldMenu, null);
            NeonWorldLoading.ShowStartupCover();
            yield return SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex, LoadSceneMode.Single);
            double deadline = Time.realtimeSinceStartupAsDouble + 240;
            while ((NeonStartMenu.FreshAfterReload || NeonWorldLoading.IsLoading || Time.timeScale <= 0) &&
                Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            var car = FindAnyObjectByType<PrototypeCarController>();
            var camera = Camera.main;
            passed = NeonWorldLoading.ReleaseCount > releases && NeonWorldLoading.Succeeded &&
                NeonWorldLoading.LastReleaseMissing == 0 && NeonWorldShaderWarmup.Ready && NeonVegetationWarmup.Ready &&
                !NeonWorldLoading.IsLoading && !NeonPauseMenu.IsPaused && Time.timeScale > 0 && car != null &&
                camera != null && camera.isActiveAndEnabled && camera.cullingMask != 0 &&
                !NeonWorldLoading.SuppressCameraRendering(camera);
            File.WriteAllText(Path.Combine(directory, "Windows-Startuebergang.txt"), "result=" + (passed ? "PASS" : "FAIL") +
                "\nreleases=" + NeonWorldLoading.ReleaseCount + "\nmissing=" + NeonWorldLoading.LastReleaseMissing +
                "\nworldShadersReady=" + NeonWorldShaderWarmup.Ready + "\nvegetationShadersReady=" + NeonVegetationWarmup.Ready +
                "\nloading=" + NeonWorldLoading.IsLoading + "\ntimeScale=" + Time.timeScale + "\nerror=" + NeonWorldLoading.Error);
            ScreenCapture.CaptureScreenshot(Path.Combine(directory, "Spiel-nach-Laden.png"));
            yield return null;
            yield return null;
        }
        Application.Quit(passed ? 0 : 1);
    }

    // Opt-in regression of the real menu action, including real TryLoad or
    // TryStartNewGame. The external runner backs up and restores player state.
    // No -neon argument may be used: that would disable the normal save API.
    IEnumerator CheckRealStart()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-loading-start-proof");
        string directory = index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        if (string.IsNullOrEmpty(directory) || !Path.IsPathRooted(directory) || NeonSaveSystem.IsDiagnosticRun)
        { Debug.LogError("REAL MENU START CHECK: requires absolute output and the normal save API"); Application.Quit(2); yield break; }
        Directory.CreateDirectory(directory); AudioListener.volume = 0;
        bool previousBackground = Application.runInBackground;
        double started = Time.realtimeSinceStartupAsDouble;
        NeonPauseMenu menu = null;
        while (Time.realtimeSinceStartupAsDouble - started < 180)
        {
            menu = FindAnyObjectByType<NeonPauseMenu>();
            if (menu != null && menu.MainMenuOpen && NeonStartupFlow.MenuCanStart) break;
            if (NeonMenuPreloader.Error != null) break;
            yield return null;
        }
        bool fresh = Array.IndexOf(args, "-loading-start-fresh") >= 0;
        bool passed = menu != null && menu.MainMenuOpen && NeonStartupFlow.MenuCanStart;
        double menuSeconds = Time.realtimeSinceStartupAsDouble - started;
        int releases = NeonWorldLoading.ReleaseCount;
        double launched = Time.realtimeSinceStartupAsDouble;
        if (passed)
        {
            // Page navigation and the button's actual action; never synthesize
            // reload flags, skip TryLoad, or launch the scene from this probe.
            typeof(NeonPauseMenu).GetMethod("ActivateGarageItem", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(menu, new object[] { 0 });
            string method = fresh ? "StartGarageNewGame" : "LoadGarageSave";
            Debug.Log("REAL MENU START CHECK: invoking " + method + "; validSave=" + NeonSaveSystem.Instance.HasValidSave);
            typeof(NeonPauseMenu).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(menu, null);
            double diagnostic = launched;
            passed = false;
            while (Time.realtimeSinceStartupAsDouble - launched < 150)
            {
                menu = FindAnyObjectByType<NeonPauseMenu>();
                if (NeonWorldLoading.ReleaseCount > releases && NeonWorldLoading.Succeeded &&
                    !NeonWorldLoading.IsLoading && !NeonPauseMenu.IsPaused && Time.timeScale > 0 &&
                    menu != null && !menu.MainMenuOpen)
                { passed = true; break; }
                if (Time.realtimeSinceStartupAsDouble >= diagnostic)
                {
                    diagnostic = Time.realtimeSinceStartupAsDouble + 10;
                    Debug.Log("REAL MENU START STATE: loading=" + NeonWorldLoading.IsLoading + "; restore=" + NeonSaveSystem.PositionRestoreActive + "; time=" + Time.timeScale + "; stage=" + NeonWorldLoading.Stage);
                }
                yield return null;
            }
        }
        var camera = Camera.main;
        passed &= NeonWorldShaderWarmup.Ready && NeonVegetationWarmup.Ready && NeonWorldLoading.LastReleaseMissing == 0 &&
            camera != null && camera.isActiveAndEnabled && camera.cullingMask != 0 && !NeonWorldLoading.SuppressCameraRendering(camera);
        string report = "result=" + (passed ? "PASS" : "FAIL") + "\nfresh=" + fresh + "\nnormalSaveApi=" + !NeonSaveSystem.IsDiagnosticRun +
            "\nmenuSeconds=" + menuSeconds.ToString("F2") + "\nlaunchSeconds=" + (Time.realtimeSinceStartupAsDouble - launched).ToString("F2") +
            "\nmissing=" + NeonWorldLoading.LastReleaseMissing + "\nworldShadersReady=" + NeonWorldShaderWarmup.Ready +
            "\nvegetationShadersReady=" + NeonVegetationWarmup.Ready + "\nloading=" + NeonWorldLoading.IsLoading + "\ntimeScale=" + Time.timeScale;
        File.WriteAllText(Path.Combine(directory, "Real-Menu-Start.txt"), report);
        Debug.Log("REAL MENU START CHECK " + report);
        ScreenCapture.CaptureScreenshot(Path.Combine(directory, "Normaler-Spielstart.png"));
        yield return null; yield return null;
        Application.runInBackground = previousBackground;
        Application.Quit(passed ? 0 : 1);
    }
}
