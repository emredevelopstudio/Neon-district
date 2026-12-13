// Pruefmodul fuer den Entwicklermodus im Windows-Player. Nur fuer Testkopien: wird ueber
// ScriptingAssemblies.json + RuntimeInitializeOnLoads.json eingehaengt (siehe nachruesten.sh).
//
// -neon-devqa            Diagnoselauf (keine Spielstaende): uebersetzt jede Methode der Entwicklermodus-Typen
//                        (JIT), haengt NeonDeveloperMode per AddComponent an, prueft den Menuepunkt. Beendet sich.
// NEON_DEVQA_FLOW=<ordner> (Umgebung) echter Ablauf in einer Testkopie mit umbenanntem Produkt: Hauptmenue ->
//                        Entwicklermodus -> Tablet in der Villa (Flotte zaehlen, Foto) -> zurueck ins Hauptmenue.
//                        Bricht sofort ab, wenn persistentDataPath nicht das Testprofil ist.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

public static class NeonDevQa
{
    public const string IsolatedProduct = "NeonDevQaIsolated";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
        BindingFlags.Static | BindingFlags.DeclaredOnly;
    private static readonly string[] DeveloperTypes =
    {
        "NeonDeveloperMode", "NeonSaveSystem", "NeonStartMenu", "NeonPauseMenu", "NeonVillaTablet",
        "NeonMeditationVilla", "GarageVehicleCollection", "NeonCityQaPlayerPrefs", "NeonVillaGarageAccess",
        "NeonVillaGarageStorage"
    };

    private static Assembly game;
    private static Type T(string name) => game.GetType(name, true);
    private static object Get(Type t, string member, object target = null)
    {
        var p = t.GetProperty(member, All & ~BindingFlags.DeclaredOnly | BindingFlags.FlattenHierarchy);
        if (p != null) return p.GetValue(target);
        return t.GetField(member, All & ~BindingFlags.DeclaredOnly | BindingFlags.FlattenHierarchy).GetValue(target);
    }

    // Laeuft vor dem ersten Szenenladen: schuetzt den echten Spielstand im Ablauf-Test.
    public static void Guard()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_DEVQA_FLOW"))) return;
        if (!Application.persistentDataPath.Replace('\\', '/').EndsWith("/" + IsolatedProduct, StringComparison.Ordinal))
        {
            Debug.LogError("NEON DEVQA FAIL: kein Testprofil, persistentDataPath=" + Application.persistentDataPath);
            Application.Quit(3);
        }
        else Debug.Log("NEON DEVQA: Testprofil " + Application.persistentDataPath);
    }

    public static void Run()
    {
        game = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
        bool check = Environment.GetCommandLineArgs().Contains("-neon-devqa");
        string flow = Environment.GetEnvironmentVariable("NEON_DEVQA_FLOW");
        if (!check && string.IsNullOrEmpty(flow)) return;
        var host = new GameObject("Neon developer QA");
        UnityEngine.Object.DontDestroyOnLoad(host);
        var runner = host.AddComponent<NeonDevQaRunner>();
        runner.StartCoroutine(check ? Check(runner) : Flow(flow));
    }

    private static void Finish(bool pass, string message)
    {
        Debug.Log((pass ? "NEON DEVQA PASS: " : "NEON DEVQA FAIL: ") + message);
        Application.Quit(pass ? 0 : 1);
    }

    private static IEnumerator Check(MonoBehaviour runner)
    {
        yield return null;
        int compiled = 0, failed = 0;
        foreach (var type in game.GetTypes())
        {
            var root = type; while (root.DeclaringType != null) root = root.DeclaringType;
            if (!DeveloperTypes.Contains(root.FullName)) continue;
            foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
            {
                if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null) continue;
                try { RuntimeHelpers.PrepareMethod(method.MethodHandle); compiled++; }
                catch (Exception e) { failed++; Debug.LogError("NEON DEVQA JIT " + type.FullName + "." + method.Name + ": " + e); }
            }
        }
        Debug.Log($"NEON DEVQA: {compiled} Methoden uebersetzt, {failed} Fehler");

        var go = new GameObject("dev mode component probe");
        bool added = go.AddComponent(T("NeonDeveloperMode")) != null;   // vor Destroy auswerten (Unity-Null nach Zerstoerung)
        Debug.Log("NEON DEVQA: AddComponent NeonDeveloperMode = " + added);
        UnityEngine.Object.Destroy(go);

        var items = (string[])Get(T("NeonPauseMenu"), "DeveloperMainItems");
        var shown = (string[])Get(T("NeonPauseMenu"), "MainItems");
        bool available = (bool)Get(T("NeonDeveloperMode"), "Available");
        Debug.Log("NEON DEVQA: Entwickler-Menue = " + string.Join(" | ", items) + "; angezeigt (Diagnoselauf) = " +
            string.Join(" | ", shown) + "; Available = " + available);
        yield return null;
        bool ok = failed == 0 && compiled > 500 && added && items.Contains("Entwicklermodus") && !available;
        Finish(ok, $"jit={compiled}/{failed} addComponent={added}");
    }

    private static UnityEngine.Object Find(string type) => UnityEngine.Object.FindAnyObjectByType(T(type));

    private static string photos;
    private static string State()
    {
        var tablet = Find("NeonVillaTablet");
        bool near = tablet != null && (bool)T("NeonVillaTablet").GetMethod("NearTablet", All).Invoke(tablet, null);
        var cam = Camera.main;
        return $"aktiv={Get(T("NeonDeveloperMode"), "Active")} tablet={tablet != null} nah={near} " +
            $"sitzung={Get(T("NeonSaveSystem"), "SessionRunning")} laedt={Get(T("NeonWorldLoading"), "IsLoading")} " +
            $"pause={Get(T("NeonPauseMenu"), "IsPaused")} timeScale={Time.timeScale} frame={Time.frameCount} " +
            $"kamera={(cam != null ? cam.transform.position.ToString() : "-")}";
    }

    private static IEnumerator Wait(Func<bool> condition, float seconds, string what)
    {
        float deadline = Time.realtimeSinceStartup + seconds, next = Time.realtimeSinceStartup + 30f;
        while (!condition())
        {
            if (Time.realtimeSinceStartup > next) { next += 30f; Debug.Log("NEON DEVQA wartet (" + what + "): " + State()); }
            if (Time.realtimeSinceStartup > deadline)
            {
                if (photos != null) ScreenCapture.CaptureScreenshot(Path.Combine(photos, "x-zeitueberschreitung.png"));
                yield return new WaitForSecondsRealtime(1f);
                Finish(false, "Zeitueberschreitung: " + what + " · " + State()); yield break;
            }
            yield return null;
        }
        Debug.Log("NEON DEVQA: " + what + " nach " + Time.realtimeSinceStartup.ToString("F0") + " s");
    }

    private static IEnumerator Flow(string photoFolder)
    {
        Directory.CreateDirectory(photoFolder);
        photos = photoFolder;
        var menuType = T("NeonPauseMenu");
        var devType = T("NeonDeveloperMode");
        Func<UnityEngine.Object> menu = () => Find("NeonPauseMenu");
        Func<bool> mainMenu = () => menu() != null && (bool)Get(menuType, "MainMenuOpen", menu()) && !(bool)Get(T("NeonWorldLoading"), "IsLoading");
        yield return Wait(mainMenu, 300f, "Hauptmenue offen");
        if (!mainMenu()) yield break;
        yield return new WaitForSecondsRealtime(3f);
        ScreenCapture.CaptureScreenshot(Path.Combine(photoFolder, "1-hauptmenue.png"));
        var items = (string[])Get(menuType, "MainItems");
        Debug.Log("NEON DEVQA: Hauptmenue = " + string.Join(" | ", items));
        int devItem = Array.IndexOf(items, "Entwicklermodus");
        if (devItem < 0) { Finish(false, "Menuepunkt Entwicklermodus fehlt"); yield break; }
        yield return new WaitForSecondsRealtime(1f);
        menuType.GetMethod("Activate", All).Invoke(menu(), new object[] { devItem });

        Func<bool> atTablet = () =>
        {
            var tablet = Find("NeonVillaTablet");
            return (bool)Get(devType, "Active") && tablet != null &&
                (bool)T("NeonVillaTablet").GetMethod("NearTablet", All).Invoke(tablet, null) &&
                (bool)Get(T("NeonSaveSystem"), "SessionRunning") && !(bool)Get(T("NeonWorldLoading"), "IsLoading");
        };
        yield return Wait(atTablet, 300f, "Entwicklersitzung am Tablet");
        if (!atTablet()) yield break;
        var collection = Find("GarageVehicleCollection");
        var owned = ((IEnumerable<string>)Get(T("GarageVehicleCollection"), "OwnedVehicleIds", collection)).ToList();
        var fleet = ((IEnumerable<string>)Get(T("GarageVehicleCollection"), "StandardFleetIds")).ToList();
        var selection = Find("VillaVehicleSelection");
        int parked = (int)Get(T("VillaVehicleSelection"), "ParkedCount", selection);
        Debug.Log($"NEON DEVQA: Flotte {owned.Count} von {fleet.Count} Standardautos, {parked} geparkt: " + string.Join(", ", owned));
        yield return new WaitForSecondsRealtime(4f);
        ScreenCapture.CaptureScreenshot(Path.Combine(photoFolder, "2-entwicklergarage.png"));
        yield return new WaitForSecondsRealtime(2f);
        bool fleetOk = fleet.All(owned.Contains) && parked == owned.Count - 1;

        menuType.GetMethod("Pause", All).Invoke(menu(), null);
        bool creditsOk = true;
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_DEVQA_CREDITS")))
        {
            yield return new WaitForSecondsRealtime(2f);
            ScreenCapture.CaptureScreenshot(Path.Combine(photoFolder, "3-pause-guthaben.png"));
            yield return new WaitForSecondsRealtime(1f);
            creditsOk = Wallet(true, out string detail);
            Debug.Log("NEON DEVQA: Entwickler-Guthaben " + detail);
        }
        yield return null;
        menuType.GetMethod("Activate", All).Invoke(menu(), new object[] { 5 });
        yield return Wait(() => mainMenu() && !(bool)Get(devType, "Active"), 300f, "zurueck im Hauptmenue der Karriere");
        if (!mainMenu()) yield break;
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_DEVQA_CREDITS")))
        {
            bool career = Wallet(false, out string detail);
            Debug.Log("NEON DEVQA: Karriere-Guthaben " + detail);
            creditsOk &= career;
        }
        yield return new WaitForSecondsRealtime(2f);
        Finish(fleetOk && creditsOk, $"Entwicklermodus betreten und verlassen, Flotte {owned.Count}/{fleet.Count}, geparkt {parked}, Credits {(creditsOk ? "ok" : "FEHLER")}");
    }

    // Spielt die Geldwege der Spielstand-Logik an einer frischen Geldboerse nach (Kauf, Strafe, Fehlbetrag, Anzeige).
    private static bool Wallet(bool unlimited, out string detail)
    {
        var inventory = T("NeonGarageInventory");
        var wallet = Activator.CreateInstance(inventory, true);
        inventory.GetField("credits").SetValue(wallet, 0);
        string shown = (string)inventory.GetMethod("FormatCredits", All).Invoke(null, new object[] { 0, "Cr" });
        int missing = (int)inventory.GetMethod("MissingCredits", All).Invoke(wallet, new object[] { 2000000 });
        bool bought = (bool)inventory.GetMethod("TrySpend", All).Invoke(wallet, new object[] { 2000000 });
        int fine = (int)inventory.GetMethod("PayFine", All).Invoke(wallet, new object[] { 500 });
        int left = (int)inventory.GetField("credits").GetValue(wallet);
        var garage = Get(T("NeonSaveSystem"), "LocalGarage");
        int sessionMissing = garage == null ? -1 :
            (int)T("GarageVehicleCollection").GetMethod("MissingCredits", All).Invoke(garage, new object[] { int.MaxValue });
        // Rangsperren: Legende-Teil/-Auto (Chiron) bei aktuellem Rang.
        var club = T("NeonClubUnlocks");
        int rank = (int)Get(T("NeonLateShift"), "Rank");
        int chiron = (int)club.GetMethod("VehicleRank", All).Invoke(null, new object[] { "bugatti_chiron" });
        int rankMissing = (int)club.GetMethod("MissingRank", All).Invoke(null, new object[] { chiron, rank, false });
        detail = $"Anzeige '{shown}', Fehlbetrag {missing}, Kauf 2 Mio {bought}, Strafe {fine}, Rest {left}, Sitzung fehlt {sessionMissing}, " +
            $"Rang {rank}, Chiron-Sperre {rankMissing}";
        return unlimited
            ? shown.StartsWith("∞") && missing == 0 && bought && fine == 500 && left == 0 && sessionMissing == 0 && rankMissing == 0
            : !shown.Contains("∞") && missing == 2000000 && !bought && fine == 0 && left == 0 && (rank >= chiron || rankMissing == chiron);
    }
}

public sealed class NeonDevQaRunner : MonoBehaviour { }
