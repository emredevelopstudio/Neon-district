using System;
using UnityEngine;

// Testlaeufe am Entwicklungs-PC (Proben, QA, Messungen) laufen hoechstens mit 60 FPS.
// Erkennung wie NeonSaveSystem: ein "-neon-..."-Argument, "-executeMethod" oder eine
// Startzeit-Messung ("-loading-..."). Normales Spielen ist nicht betroffen.
// Viele Proben setzen das Limit selbst auf "unbegrenzt" (-1) oder hoeher; das wird
// in jedem Frame wieder auf 60 gezogen. Niedrigere Limits einer Probe bleiben.
// Abschalten fuer echte FPS-Messungen: -neon-uncapped-fps
public sealed class NeonTestFrameCap : MonoBehaviour
{
    public const int Limit = 60;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        if (!IsTestRun()) return;
        var owner = new GameObject("Neon test frame cap");
        owner.hideFlags = HideFlags.HideInHierarchy;
        DontDestroyOnLoad(owner);
        owner.AddComponent<NeonTestFrameCap>();
        Debug.Log("TEST FRAME CAP: Testlauf erkannt, FPS hoechstens " + Limit);
    }

    private static bool IsTestRun()
    {
        bool test = false;
        foreach (string arg in Environment.GetCommandLineArgs())
        {
            if (arg.Equals("-neon-uncapped-fps", StringComparison.OrdinalIgnoreCase)) return false;
            if (arg.StartsWith("-neon-", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("-loading-", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("-executeMethod", StringComparison.OrdinalIgnoreCase)) test = true;
        }
        return test;
    }

    private void Awake() => Clamp();
    private void LateUpdate() => Clamp();

    private static void Clamp()
    {
        int rate = Application.targetFrameRate;
        if (rate <= 0 || rate > Limit) Application.targetFrameRate = Limit;
        // VSync hat Vorrang vor targetFrameRate; bei 120/144-Hz-Monitoren mit
        // Intervall 1 waere das Limit sonst wirkungslos.
        if (QualitySettings.vSyncCount == 1 && Screen.currentResolution.refreshRateRatio.value > Limit + .5)
            QualitySettings.vSyncCount = 0;
    }
}
