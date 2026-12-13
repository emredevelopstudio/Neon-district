using System;
using System.Collections;
using System.Reflection;
using System.Text;
using UnityEngine;

// Observer for a private hard-link copy, launched by hoeren.py WITHOUT -neon arguments and WITH sound:
// waits for the real main menu, presses "Weiter" through the menu's own methods (real save API),
// then stays still for 30 s. Logs wall-clock times (LISTEN lines) to align with the loopback recording.
public sealed class StartListenProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Install()
    {
        if (Environment.GetEnvironmentVariable("NEON_LISTEN") != "1") return;
        var owner = new GameObject("Start listen probe");
        DontDestroyOnLoad(owner);
        owner.AddComponent<StartListenProbe>();
    }

    static bool CanStart()
    {
        var t = typeof(NeonPauseMenu).Assembly.GetType("NeonStartupFlow");
        var p = t?.GetProperty("MenuCanStart", Any); var f = t?.GetField("MenuCanStart", Any);
        object v = p != null ? p.GetValue(null) : f?.GetValue(null);
        return v is bool b && b;
    }

    static void Log(string s) => Debug.Log("LISTEN " + DateTime.Now.ToString("HH:mm:ss.fff") + " " + s);

    IEnumerator Start()
    {
        Application.runInBackground = true;
        Log("process up");
        double started = Time.realtimeSinceStartupAsDouble;
        NeonPauseMenu menu = null;
        while (Time.realtimeSinceStartupAsDouble - started < 240)
        {
            menu = FindAnyObjectByType<NeonPauseMenu>();
            if (menu != null && menu.MainMenuOpen && CanStart()) break;
            yield return null;
        }
        Log("menu open=" + (menu != null && menu.MainMenuOpen));
        StartCoroutine(Watch());
        yield return new WaitForSecondsRealtime(8f);
        int releases = NeonWorldLoading.ReleaseCount;
        typeof(NeonPauseMenu).GetMethod("ActivateGarageItem", Any).Invoke(menu, new object[] { 0 });
        typeof(NeonPauseMenu).GetMethod("LoadGarageSave", Any).Invoke(menu, null);
        Log("Weiter pressed");
        double launched = Time.realtimeSinceStartupAsDouble;
        while (Time.realtimeSinceStartupAsDouble - launched < 200)
        {
            menu = FindAnyObjectByType<NeonPauseMenu>();
            if (NeonWorldLoading.ReleaseCount > releases && NeonWorldLoading.Succeeded && !NeonWorldLoading.IsLoading &&
                !NeonPauseMenu.IsPaused && Time.timeScale > 0 && menu != null && !menu.MainMenuOpen) break;
            yield return null;
        }
        Log("playable");
        yield return new WaitForSecondsRealtime(30f);
        Log("quit");
        Application.Quit(0);
    }

    IEnumerator Watch()
    {
        string last = "";
        while (true)
        {
            var sb = new StringBuilder();
            foreach (var s in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (s.isPlaying && s.volume > .002f) sb.Append(" [").Append(s.name).Append(':').Append(s.clip ? s.clip.name : "-").Append(' ').Append(s.volume.ToString("F2")).Append(']');
            var car = FindAnyObjectByType<PrototypeCarController>();
            string carInfo = "";
            if (car != null)
            {
                var sel = car.GetComponent<VillaVehicleSelection>();
                var synth = car.GetComponentInChildren<AmgGt63Synth>();
                float gain = synth != null ? (float)typeof(AmgGt63Synth).GetField("gain", Any).GetValue(synth) : -1f;
                float whistle = synth != null ? (float)typeof(AmgGt63Synth).GetField("whistleAmp", Any).GetValue(synth) : -1f;
                carInfo = " car=" + (sel ? sel.ActiveVehicleId : "?") + " kmh=" + car.SpeedKmh.ToString("F1") + " engine=" + car.EngineRunning +
                          " synthGain=" + gain.ToString("F3") + " whistle=" + whistle.ToString("F3");
            }
            string line = "ts=" + Time.timeScale + " paused=" + NeonPauseMenu.IsPaused + " loading=" + NeonWorldLoading.IsLoading + carInfo + " |" + sb;
            if (line != last) { Log(line); last = line; }
            yield return new WaitForSecondsRealtime(.25f);
        }
    }
}
