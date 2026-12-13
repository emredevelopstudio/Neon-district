// Pruefmodul fuer die Story-Ueberarbeitung vom 01.12.2026. Nur fuer Testkopien mit umbenanntem Produkt
// (eigener Spielstand-Ordner, eigene Registry); wird ueber ScriptingAssemblies.json + RuntimeInitializeOnLoads.json
// eingehaengt (siehe pruefen.sh).
//
// NEON_STORYQA=<ordner>  1. JIT aller Methoden der geaenderten Typen, 2. Story-Daten (lose Kopien unter StreamingAssets),
//                        3. Spiel starten, Auto zur Stadtterrasse Fontanelles, Nacht, Fenster von Nikos Vater suchen
//                        und anzeigen, Fotos in <ordner>. Beendet sich selbst.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

public static class NeonStoryQa
{
    public const string IsolatedProduct = "NeonStoryQaProbe1";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
        BindingFlags.Static | BindingFlags.DeclaredOnly;
    private static readonly string[] StoryTypes =
    {
        "NeonSceneAwakens", "NeonFinalEpilogue", "NeonPrologueData", "NeonJourneyData", "NeonLateShiftData",
        "NeonNightRun", "NeonFirstDrive"
    };

    private static Assembly game;
    private static string photos;
    private static bool dataOk, jitOk;
    private static Type T(string name) => game.GetType(name, true);
    private static object Get(Type t, string member, object target = null)
    {
        var flags = All & ~BindingFlags.DeclaredOnly | BindingFlags.FlattenHierarchy;
        var p = t.GetProperty(member, flags);
        if (p != null) return p.GetValue(target);
        return t.GetField(member, flags).GetValue(target);
    }
    private static object Field(object o, string name) => o.GetType().GetField(name, All).GetValue(o);
    private static UnityEngine.Object Find(string type) => UnityEngine.Object.FindAnyObjectByType(T(type));

    public static void Guard()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_STORYQA"))) return;
        if (!Application.persistentDataPath.Replace('\\', '/').EndsWith("/" + IsolatedProduct, StringComparison.Ordinal))
        {
            Debug.LogError("NEON STORYQA FAIL: kein Testprofil, persistentDataPath=" + Application.persistentDataPath);
            Application.Quit(3);
        }
        else Debug.Log("NEON STORYQA: Testprofil " + Application.persistentDataPath);
    }

    public static void Run()
    {
        photos = Environment.GetEnvironmentVariable("NEON_STORYQA");
        if (string.IsNullOrEmpty(photos)) return;
        game = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
        Application.runInBackground = true;
        Directory.CreateDirectory(photos);
        var host = new GameObject("Neon story QA");
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.AddComponent<NeonStoryQaRunner>().StartCoroutine(Flow());
    }

    private static void Finish(string message)
    {
        bool pass = jitOk && dataOk;
        Debug.Log((pass ? "NEON STORYQA PASS: " : "NEON STORYQA FAIL: ") + message);
        Application.Quit(pass ? 0 : 1);
    }

    private static void Jit()
    {
        int compiled = 0, failed = 0;
        foreach (var type in game.GetTypes())
        {
            var root = type; while (root.DeclaringType != null) root = root.DeclaringType;
            if (!StoryTypes.Contains(root.FullName)) continue;
            foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
            {
                if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null) continue;
                try { RuntimeHelpers.PrepareMethod(method.MethodHandle); compiled++; }
                catch (Exception e) { failed++; Debug.LogError("NEON STORYQA JIT " + type.FullName + "." + method.Name + ": " + e); }
            }
        }
        jitOk = failed == 0 && compiled > 200;
        Debug.Log("NEON STORYQA: " + compiled + " Methoden uebersetzt, " + failed + " Fehler");
    }

    private static bool Expect(bool condition, string what)
    {
        Debug.Log("NEON STORYQA " + (condition ? "ok   " : "FEHLER ") + what);
        return condition;
    }

    private static void Data()
    {
        bool ok = true;
        try
        {
            var prologue = Get(T("NeonPrologueData"), "Current");
            var cassette = Field(Field(prologue, "pickup"), "cassette");
            ok &= Expect((string)Field(cassette, "speaker") == "Kassette · Seite A", "Prolog: Seite A aus StreamingAssets");
            ok &= Expect(((string)Field(Field(prologue, "opening"), "text")).StartsWith("Du bist neu in der Stadt"), "Prolog: Mira begruesst den Neuling");

            var finale = Get(T("NeonFinalEpilogue"), "Current");
            var tapes = (Array)Field(finale, "tapes");
            ok &= Expect(tapes.Length == 4, "Archiv: vier Kassettenseiten");
            ok &= Expect((string)Field(tapes.GetValue(0), "title") == "Seite A · Donnerstag" &&
                ((string)Field(tapes.GetValue(1), "text")).Contains("Martins Kleine"), "Archiv: Seite A und neue Seite B");

            var journey = Get(T("NeonJourneyData"), "Current");
            ok &= Expect((string)Field(journey, "briefingTitle") == "7.3 · Seite B für Leyla", "Nachtfahrt-Daten: Kapitel 7.3");

            var book = (Array)Get(T("NeonSceneAwakens"), "book");
            object Moment(int episode, int moment) => ((Array)Field(book.GetValue(episode), "moments")).GetValue(moment);
            ok &= Expect(book.Length == 15, "Fahrtenbuch: 15 Episoden");
            ok &= Expect((string)Field(Moment(8, 1), "who") == "Leyla", "7.3: Leyla hoert Seite B");
            ok &= Expect((string)Field(Moment(11, 0), "who") == "Leyla", "8.3: Leyla am Fox");
            ok &= Expect(Field(Moment(13, 1), "kind").ToString() == "Signal" &&
                ((string)Field(Moment(13, 0), "words")).StartsWith("Die Schranke ist unten"), "8.5: Seite C, dann Hupen unterm Fenster");
            for (int e = 0; e < book.Length; e++)
                Debug.Log("NEON STORYQA Episode " + Field(book.GetValue(e), "id") + " · " + Field(book.GetValue(e), "title") +
                    " · " + ((Array)Field(book.GetValue(e), "moments")).Length + " Schritte");

            var journalType = T("NeonMissionJournal").GetNestedType("State", All);
            var journal = Activator.CreateInstance(journalType, true);
            var unlocked = T("NeonFinalEpilogue").GetMethod("TapeUnlocked", All);
            bool locked = !(bool)unlocked.Invoke(null, new[] { "prologue_niko_kassette", journal });
            journalType.GetField("introVehicleId").SetValue(journal, "bmw_m3_e46");
            ok &= Expect(locked && (bool)unlocked.Invoke(null, new[] { "prologue_niko_kassette", journal }), "Archiv: Seite A nach dem Prolog frei");
        }
        catch (Exception e) { ok = false; Debug.LogError("NEON STORYQA Daten: " + e); }
        dataOk = ok;
    }

    private static IEnumerator Wait(Func<bool> condition, float seconds, string what)
    {
        float deadline = Time.realtimeSinceStartup + seconds, next = Time.realtimeSinceStartup + 30f;
        while (!condition())
        {
            if (Time.realtimeSinceStartup > next)
            {
                next += 30f;
                Debug.Log("NEON STORYQA wartet (" + what + "): laedt=" + Get(T("NeonWorldLoading"), "IsLoading") +
                    " sitzung=" + Get(T("NeonSaveSystem"), "SessionRunning") + " timeScale=" + Time.timeScale);
            }
            if (Time.realtimeSinceStartup > deadline)
            {
                Shot("x-zeitueberschreitung.png");
                yield return new WaitForSecondsRealtime(1f);
                Finish("Zeitueberschreitung: " + what);
                yield break;
            }
            yield return null;
        }
        Debug.Log("NEON STORYQA: " + what + " nach " + Time.realtimeSinceStartup.ToString("F0") + " s");
    }

    private static void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(photos, name));

    private static IEnumerator Flow()
    {
        yield return null;
        Jit();
        Data();
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_STORYQA_QUICK")))
        {
            yield return new WaitForSecondsRealtime(1f);
            Finish("kurz: jit=" + jitOk + " daten=" + dataOk);
            yield break;
        }

        var menuType = T("NeonPauseMenu");
        Func<UnityEngine.Object> menu = () => Find("NeonPauseMenu");
        Func<bool> mainMenu = () => menu() != null && (bool)Get(menuType, "MainMenuOpen", menu()) && !(bool)Get(T("NeonWorldLoading"), "IsLoading");
        yield return Wait(mainMenu, 400f, "Hauptmenue offen");
        if (!mainMenu()) yield break;
        yield return new WaitForSecondsRealtime(2f);
        menuType.GetMethod("Activate", All).Invoke(menu(), new object[] { 0 });
        yield return new WaitForSecondsRealtime(2f);
        menuType.GetMethod("LoadGarageSave", All).Invoke(menu(), null);   // "Neues Spiel starten" im frischen Testprofil

        Func<bool> playing = () => (bool)Get(T("NeonSaveSystem"), "SessionRunning") && !(bool)Get(T("NeonWorldLoading"), "IsLoading") &&
            Find("PrototypeCarController") != null && Find("NeonSceneAwakens") != null;
        yield return Wait(playing, 600f, "Spiel geladen");
        if (!playing()) yield break;
        yield return new WaitForSecondsRealtime(4f);
        Shot("1-spielstart.png");

        var car = (Component)Find("PrototypeCarController");
        var body = car.GetComponent<Rigidbody>();
        var lookout = T("NeonFontanellesLookout");
        var parking = (Vector3)Get(lookout, "Parking");
        var returnBay = (Vector3)Get(lookout, "ReturnBay");
        var heading = Quaternion.LookRotation(Vector3.left);
        float hold = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < hold)
        {
            if ((car.transform.position - parking).sqrMagnitude > 4f)
            {
                body.position = parking; body.rotation = heading;
                car.transform.SetPositionAndRotation(parking, heading);
            }
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            yield return null;
        }
        Debug.Log("NEON STORYQA: Auto an der Terrasse " + car.transform.position.ToString("F1"));
        Shot("2-terrasse.png");

        var lighting = Find("NeonCityLighting");
        if (lighting != null) lighting.GetType().GetMethod("TransitionToNight", All).Invoke(lighting, new object[] { true });
        yield return new WaitForSecondsRealtime(10f);

        // Survey(returnBay + new Vector3(-2.5f, 2.2f, 0f), (Vector3)Get(lookout, "Skyline"));
        var story = Find("NeonSceneAwakens");
        var args = new object[] { Vector3.zero, Vector3.zero };
        bool found = (bool)T("NeonSceneAwakens").GetMethod("FindFatherWall", All).Invoke(null, args);
        var point = (Vector3)args[0]; var normal = (Vector3)args[1];
        Vector3 eye = returnBay + new Vector3(-2.5f, 2.2f, 0f);
        string wall = "-";
        if (found && Physics.Raycast(eye, (point - eye).normalized, out RaycastHit hit, 260f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            wall = hit.collider.name + " (" + hit.collider.GetType().Name + ", Groesse " + hit.collider.bounds.size.ToString("F0") +
                ", Pfad " + TransformPath(hit.collider.transform) + ")";
        Debug.Log("NEON STORYQA Fenster: gefunden=" + found + " Punkt=" + point.ToString("F1") + " Normale=" + normal.ToString("F2") +
            " Entfernung=" + Vector3.Distance(eye, point).ToString("F0") + " m Wand=" + wall);
        T("NeonSceneAwakens").GetMethod("ShowFatherWindow", All).Invoke(story, new object[] { false });
        yield return new WaitForSecondsRealtime(1f);

        var lens = Camera.main;
        var follow = Find("PrototypeFollowCamera") as Behaviour;
        if (follow != null) follow.enabled = false;
        if (found && lens != null)
        {
            lens.transform.SetPositionAndRotation(eye + Vector3.down * .5f, Quaternion.LookRotation(point - eye));
            yield return new WaitForSecondsRealtime(1.5f);
            Shot("3-fenster-dunkel.png");
            yield return new WaitForSecondsRealtime(1f);
            T("NeonSceneAwakens").GetMethod("ShowFatherWindow", All).Invoke(story, new object[] { true });
            yield return new WaitForSecondsRealtime(1.5f);
            Shot("4-fenster-licht.png");
            yield return new WaitForSecondsRealtime(1f);
            float fov = lens.fieldOfView;
            lens.fieldOfView = 24f;
            yield return new WaitForSecondsRealtime(1.5f);
            Shot("6-fenster-zoom.png");
            yield return new WaitForSecondsRealtime(1f);
            lens.fieldOfView = fov;
            Vector3 near = point + normal * 22f + Vector3.up * 2f;
            lens.transform.SetPositionAndRotation(near, Quaternion.LookRotation(point - near));
            yield return new WaitForSecondsRealtime(1.5f);
            Shot("5-fenster-nah.png");
            yield return new WaitForSecondsRealtime(1f);
        }
        Finish("jit=" + jitOk + " daten=" + dataOk + " fenster=" + found);
    }

    // Lists every collider the terrace sees towards the city (all layers, triggers included), nearest hit per collider.
    private static void Survey(Vector3 eye, Vector3 skyline)
    {
        Vector3 toward = skyline - eye; toward.y = 0; toward.Normalize();
        var seen = new System.Collections.Generic.Dictionary<Collider, RaycastHit>();
        int rays = 0;
        for (float yaw = -60f; yaw <= 60f; yaw += 3f)
            for (float pitch = -4f; pitch <= 14f; pitch += 3f)
            {
                rays++;
                var dir = Quaternion.Euler(-pitch, yaw, 0) * toward;
                foreach (var h in Physics.RaycastAll(eye, dir, 300f, ~0, QueryTriggerInteraction.Collide))
                    if (!seen.TryGetValue(h.collider, out var old) || h.distance < old.distance) seen[h.collider] = h;
            }
        Debug.Log("NEON STORYQA Umgebung: " + rays + " Strahlen, " + seen.Count + " Collider");
        foreach (var pair in seen.OrderBy(p => p.Value.distance).Take(80))
        {
            var c = pair.Key; var h = pair.Value;
            Debug.Log("NEON STORYQA Umgebung " + h.distance.ToString("F0") + " m · " + c.GetType().Name +
                (c.isTrigger ? " (Trigger)" : "") + " · Ebene " + LayerMask.LayerToName(c.gameObject.layer) +
                " · Groesse " + c.bounds.size.ToString("F0") + " · Normale " + h.normal.ToString("F1") +
                " · Punkt " + h.point.ToString("F0") + " · " + TransformPath(c.transform));
        }
    }

    private static string TransformPath(Transform t)
    {
        string path = t.name;
        for (int i = 0; i < 4 && t.parent != null; i++) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }
}

public sealed class NeonStoryQaRunner : MonoBehaviour { }
