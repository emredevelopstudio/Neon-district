// Pruefmodul Story 03.12.2026, dritter Stand: neue Story "Die Stadt gehoert den Schnellsten", Stufe 1
// (Neustart beim Haendler ohne Kundenwagen, Prolog am Midnight Yard, Rennen gegen Niko mit Polizei und Flucht).
// Nur fuer Testkopien mit umbenanntem Produkt (eigener Spielstand-Ordner, eigene Registry); wird ueber
// ScriptingAssemblies.json + RuntimeInitializeOnLoads.json eingehaengt (siehe pruefen.sh).
//
// NEON_STORYQA=<ordner>  1. JIT aller Methoden der geaenderten Typen, 2. Story-Daten aus den losen Kopien,
//                        3. neues Spiel: Start beim Haendler, erstes Auto kaufen, Heimfahrt abschliessen,
//                        4. Midnight Yard (Gespraech), 5. Rennen gegen Niko (Start, Polizei-Stelle, Ziel),
//                        6. Flucht: Heat auf null, Preisgeld und naechster Schritt, Karriere-Seite. Fotos von allem.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

public static class NeonStoryQa
{
    public const string IsolatedProduct = "NeonStoryQaProbe2";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
        BindingFlags.Static | BindingFlags.DeclaredOnly;
    private static readonly string[] StoryTypes =
    {
        "NeonCityStory", "NeonCityStoryRace", "NeonCityStoryData", "NeonSaveSystem", "NeonMissionJournal", "NeonPrologue",
        "NeonPauseMenu", "NeonCityPreview"
    };

    private static Assembly game;
    private static string photos;
    private static bool dataOk, jitOk, flowOk = true;
    private static int shots;
    private static Type T(string name) => game.GetType(name, true);
    private static object Get(Type t, string member, object target = null)
    {
        var flags = All & ~BindingFlags.DeclaredOnly | BindingFlags.FlattenHierarchy;
        var p = t.GetProperty(member, flags);
        if (p != null) return p.GetValue(target);
        return t.GetField(member, flags).GetValue(target);
    }
    private static object Field(object o, string name) =>
        o.GetType().GetField(name, All | BindingFlags.FlattenHierarchy).GetValue(o);
    private static object Call(Type t, string method, params object[] args) =>
        t.GetMethods(All).First(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(null, args);
    private static object Invoke(object o, string method, params object[] args) =>
        o.GetType().GetMethods(All).First(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(o, args);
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
        bool pass = jitOk && dataOk && flowOk;
        Debug.Log((pass ? "NEON STORYQA PASS: " : "NEON STORYQA FAIL: ") + message);
        Application.Quit(pass ? 0 : 1);
    }

    private static bool Expect(bool condition, string what)
    {
        Debug.Log("NEON STORYQA " + (condition ? "ok   " : "FEHLER ") + what);
        if (!condition) flowOk = false;
        return condition;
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
        jitOk = failed == 0 && compiled > 300;
        Debug.Log("NEON STORYQA: " + compiled + " Methoden uebersetzt, " + failed + " Fehler");
    }

    private static void Data()
    {
        bool ok = true;
        try
        {
            var book = Get(T("NeonCityStoryData"), "Current");
            ok &= Expect(book != null, "Stadt-Story-Daten geladen (lose Kopie)");
            var steps = (Array)Field(book, "steps");
            ok &= Expect(steps.Length == 6, "6 Schritte in Stufe 1: " + string.Join(", ", steps.Cast<object>().Select(s => (string)Field(s, "id"))));
            var preview = Field(book, "preview");
            ok &= Expect(preview != null && (string)Field(preview, "model") == "nissan_gtr_r35_nismo", "Vorschau-Daten geladen (GT-R)");
            var prologue = Get(T("NeonPrologueData"), "Current");
            var opening = Field(prologue, "opening");
            ok &= Expect((string)Field(opening, "speaker") == "Martin" && !((string)Field(opening, "text")).Contains("SVJ"),
                "Startsatz ohne Kundenwagen: " + Field(opening, "text"));
        }
        catch (Exception e) { ok = false; Debug.LogError("NEON STORYQA Daten: " + e); }
        dataOk = ok;
    }

    private static IEnumerator Wait(Func<bool> condition, float seconds, string what)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (!condition())
        {
            if (Time.realtimeSinceStartup > deadline)
            {
                Shot("x-zeitueberschreitung");
                yield return new WaitForSecondsRealtime(1f);
                flowOk = false;
                Finish("Zeitueberschreitung: " + what);
                yield break;
            }
            yield return null;
        }
        Debug.Log("NEON STORYQA: " + what + " nach " + Time.realtimeSinceStartup.ToString("F0") + " s");
    }

    private static void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(photos, (++shots) + "-" + name + ".png"));

    private static Component Story => (Component)Find("NeonCityStory");
    private static int Step => (int)Get(T("NeonCityStory"), "CurrentStep");
    private static string Stage => Story != null ? Field(Story, "stage").ToString() : "-";
    private static object Garage => Get(T("NeonSaveSystem"), "LocalGarage");
    private static int Credits => Garage != null ? (int)Get(Garage.GetType(), "Credits", Garage) : -1;
    private static int Heat => Garage != null ? (int)Field(Get(Garage.GetType(), "NightHeat", Garage), "level") : -1;

    private static void Place(Rigidbody body, Vector3 position, Quaternion rotation)
    {
        var hits = Physics.RaycastAll(position + Vector3.up * 8f, Vector3.down, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = float.PositiveInfinity;
        foreach (var hit in hits)
            if (hit.collider.attachedRigidbody != body && hit.distance < best && hit.normal.y > .8f) { best = hit.distance; position.y = hit.point.y + .6f; }
        Call(T("NeonPrologue"), "PlaceTemporaryVehicle", body, new Pose(position, rotation));
    }

    // Faehrt den Wagen in jedem Physikschritt ein Stueck die Strecke entlang und gibt ihm die passende
    // Geschwindigkeit, damit Kamera, Fahrtwind und Positionssuche wie bei echter Fahrt arbeiten.
    private static IEnumerator DriveAlong(Rigidbody body, object course, float from, float to, float speed, Action<float> each)
    {
        float s = from;
        while (s < to)
        {
            yield return new WaitForFixedUpdate();
            s = Mathf.Min(to, s + speed * Time.fixedDeltaTime);
            var heading = (Quaternion)Invoke(course, "Heading", s);
            Place(body, (Vector3)Invoke(course, "At", s), heading);
            body.linearVelocity = heading * Vector3.forward * speed;
            each?.Invoke(s);
        }
    }

    // Zweite Kamera ueber der Spielkamera, mit deren Einstellungen (auch URP-Nachbearbeitung).
    private static Camera BackCamera(Camera view)
    {
        var look = new GameObject("StoryQa Blick zurueck").AddComponent<Camera>();
        look.CopyFrom(view);
        look.depth = view.depth + 50f;
        var source = view.GetComponent("UniversalAdditionalCameraData");
        if (source != null)
        {
            var copy = look.GetComponent(source.GetType()) ?? look.gameObject.AddComponent(source.GetType());
            foreach (string name in new[] { "renderPostProcessing", "antialiasing", "renderShadows", "volumeLayerMask" })
            {
                var p = source.GetType().GetProperty(name);
                if (p != null && p.CanWrite) p.SetValue(copy, p.GetValue(source));
            }
        }
        return look;
    }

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

        // 1. Neues Spiel: Start beim Haendler mit Erspartem, kein Kundenwagen.
        var menuType = T("NeonPauseMenu");
        Func<UnityEngine.Object> menu = () => Find("NeonPauseMenu");
        Func<bool> mainMenu = () => menu() != null && (bool)Get(menuType, "MainMenuOpen", menu()) && !(bool)Get(T("NeonWorldLoading"), "IsLoading");
        yield return Wait(mainMenu, 400f, "Hauptmenue offen");
        if (!mainMenu()) yield break;
        yield return new WaitForSecondsRealtime(2f);
        menuType.GetMethod("Activate", All).Invoke(menu(), new object[] { 0 });
        yield return new WaitForSecondsRealtime(2f);
        menuType.GetMethod("LoadGarageSave", All).Invoke(menu(), null);   // "Neues Spiel starten" im frischen Testprofil
        var prologue = T("NeonPrologueData");
        Func<bool> playing = () => (bool)Get(T("NeonSaveSystem"), "SessionRunning") && !(bool)Get(T("NeonWorldLoading"), "IsLoading") &&
            Find("PrototypeCarController") != null;
        yield return Wait(playing, 600f, "Spiel geladen");
        if (!playing()) yield break;

        // 1a. Vorschau "In drei Monaten": GT-R nachts hinter Rafa, Streifen, am Ziel "Drei Monate vorher".
        var previewType = T("NeonCityPreview");
        var preview = (Component)Find("NeonCityPreview");
        Expect(preview != null && (bool)Get(previewType, "Running"), "Vorschau-Fahrt laeuft nach dem Neustart");
        yield return new WaitForSecondsRealtime(1.5f);
        Shot("vorschau-titel");
        if (preview != null)
        {
            var previewCar = ((Component)Find("PrototypeCarController")).gameObject;
            string model = (string)Field(previewCar.GetComponent(T("VillaVehicleSelection")), "activeId");
            Expect(model == "nissan_gtr_r35_nismo", "Vorschau im GT-R: " + model);
            var lighting = Find("NeonCityLighting");
            Expect(lighting != null && (bool)Get(lighting.GetType(), "IsNight", lighting), "Vorschau spielt nachts");
            yield return Wait(() => Field(preview, "stage").ToString() == "Racing", 30f, "Vorschau-Rennen laeuft");
            yield return new WaitForSecondsRealtime(4f);
            Shot("vorschau-start");
            var course = Field(preview, "race");
            float finish = (float)Get(course.GetType(), "FinishStation", course);
            var previewBody = previewCar.GetComponent<Rigidbody>();
            var rafa = (float[])Field(course, "RivalStation");
            Action<float> rafaAhead = s => rafa[0] = s + 30f;
            // Bild fuer Bild ueber die Strecke, mit Geschwindigkeit: die Verfolgerkamera bleibt hinter dem GT-R, Rafa vorne.
            float from = (float)Field(preview, "playerStation");
            yield return DriveAlong(previewBody, course, from, finish * .5f, 42f, rafaAhead);
            var patrols = (IList)Field(preview, "patrols");
            Expect(patrols.Count == 2, "Streifen in der Vorschau: " + patrols.Count);
            Shot("vorschau-rafa");
            if (patrols.Count > 0 && Camera.main != null)
            {
                // Eigene Kamera vor dem GT-R, Blick zurueck auf die Streifen: die Spielkamera bleibt unberuehrt.
                var look = BackCamera(Camera.main);
                var chaser = ((GameObject)Field(patrols[0], "root")).transform;
                yield return DriveAlong(previewBody, course, finish * .5f, finish * .5f + 50f, 42f, s =>
                {
                    rafaAhead(s);
                    look.transform.position = previewBody.position + previewBody.rotation * new Vector3(2.6f, 2.3f, 8.5f);
                    look.transform.rotation = Quaternion.LookRotation(chaser.position + Vector3.up - look.transform.position);
                });
                Shot("vorschau-polizei");
                yield return null;
                yield return null;
                UnityEngine.Object.Destroy(look.gameObject);
            }
            yield return DriveAlong(previewBody, course, finish * .5f + 50f, finish + 12f, 42f, rafaAhead);
            yield return Wait(() => Field(preview, "stage").ToString() != "Racing", 15f, "Ziel der Vorschau erreicht");
            yield return new WaitForSecondsRealtime(1f);
            Shot("vorschau-hana");
            yield return Wait(() => (float)Field(preview, "fade") >= 1f, 20f, "Schwarzblende");
            yield return new WaitForSecondsRealtime(.8f);
            Shot("drei-monate-vorher");
            yield return Wait(() => !(bool)Get(previewType, "Running") && !(bool)Get(T("NeonWorldLoading"), "IsLoading"), 300f,
                "Ankunft beim Haendler nach der Vorschau");
            var after = Find("NeonCityLighting");
            Expect(after != null && !(bool)Get(after.GetType(), "IsNight", after), "beim Haendler ist wieder Tag");
        }
        yield return new WaitForSecondsRealtime(3f);
        var save = Find("NeonSaveSystem");
        var collection = Find("GarageVehicleCollection");
        int savings = (int)Get(collection.GetType(), "Credits", collection);
        Expect(Get(prologue, "Stage").ToString() == "Shopping" && savings == (int)Get(prologue, "Fee"),
            "neues Spiel beginnt beim Haendler mit " + savings + " Cr Erspartem");
        Shot("start-beim-haendler");
        yield return new WaitForSecondsRealtime(4f);

        // 2. Erstes Auto kaufen (guenstigstes Angebot), danach die Heimfahrt.
        var market = T("NeonUsedCarMarket");
        var offers = ((IEnumerable)Call(market, "At", "westbogen")).Cast<object>().OrderBy(o => (int)Field(o, "price")).ToList();
        var offer = offers.First(o => (int)Field(o, "price") <= savings);
        var quoteType = T("NeonVehicleTrade").GetNestedType("Quote", All);
        var quote = Activator.CreateInstance(quoteType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new object[] { false, (string)Field(offer, "model"), null, (string)Get(offer.GetType(), "Id", offer) }, null);
        string bought = (string)Invoke(save, "Purchase", quote);
        Debug.Log("NEON STORYQA: Kauf " + Field(offer, "model") + ": " + bought);
        yield return Wait(() => Get(prologue, "Stage").ToString() == "None", 30f, "Prolog-Kauf abgeschlossen");
        yield return new WaitForSecondsRealtime(3f);
        var firstDrive = Get(T("NeonFirstDrive"), "Active");
        Expect(firstDrive != null && !(bool)Get(T("NeonCityStory"), "Running"), "Heimfahrt nach Fontanelles laeuft, Stadt-Story wartet");
        Shot("erstes-auto");
        if (firstDrive != null) Invoke(firstDrive, "Finish");   // Ankunft in Fontanelles nachgestellt

        // 3. Stadt-Story startet, alte Story aus.
        yield return Wait(() => Step == 1, 30f, "Stadt-Story Schritt 1");
        if (Step != 1) yield break;
        yield return new WaitForSecondsRealtime(2f);
        var carObject = ((Component)Find("PrototypeCarController")).gameObject;
        Expect(!((Behaviour)carObject.GetComponent(T("NeonNightRun"))).enabled && !((Behaviour)carObject.GetComponent(T("NeonSceneAwakens"))).enabled,
            "alte Nachtfahrt und alte Story sind abgeschaltet");
        var objective = Call(T("NeonMissionJournal"), "ActiveObjective", Find("NeonWorldMap"), null);
        Expect(((string)Field(objective, "Instruction")).Contains("Midnight Yard"), "Ziel: " + Field(objective, "Title") + " / " + Field(objective, "Instruction"));
        var body = carObject.GetComponent<Rigidbody>();

        // 4. Midnight Yard: Martin, Niko, Leyla.
        var meeting = Get(T("NeonDestinations"), "Meeting");
        Vector3 yard = (Vector3)Invoke(meeting, "At", 0f, 34f, 0f);
        Place(body, yard, Quaternion.identity);
        yield return Wait(() => Stage == "Talking", 40f, "Gespraech am Yard");
        yield return new WaitForSecondsRealtime(5f);
        Shot("midnight-yard");
        yield return new WaitForSecondsRealtime(6f);
        Shot("midnight-yard-niko");
        yield return Wait(() => Step == 2, 90f, "Rennen gegen Niko freigeschaltet");
        if (Step != 2) yield break;

        // 5. Rennen gegen Niko.
        yield return Wait(() => Field(Story, "race") != null, 60f, "Rennstrecke geplant");
        var race = Field(Story, "race");
        var grid = (Pose)Get(race.GetType(), "Grid", race);
        float length = (float)Get(race.GetType(), "FinishStation", race);
        Debug.Log("NEON STORYQA: Strecke " + length.ToString("F0") + " m");
        Place(body, grid.position, grid.rotation);
        yield return Wait(() => Stage == "Countdown", 40f, "Countdown am Start");
        yield return new WaitForSecondsRealtime(1.2f);
        Shot("start-gegen-niko");
        yield return Wait(() => Stage == "Racing", 10f, "Rennen laeuft");
        bool photographed = false;
        for (float station = 120f; station < length - 12f; station += 110f)
        {
            Vector3 p = (Vector3)Invoke(race, "At", station);
            Quaternion q = (Quaternion)Invoke(race, "Heading", station);
            Place(body, p, q);
            yield return new WaitForSecondsRealtime(.45f);
            if (!photographed && station > length * .7f)
            {
                yield return new WaitForSecondsRealtime(1.5f);
                Shot("rennen-polizei");
                photographed = true;
                Expect(Heat >= 2, "Polizei-Stelle hat die Heat auf " + Heat + " gehoben");
            }
        }
        foreach (float station in new[] { length - 8f, length + 6f })
        {
            Place(body, (Vector3)Invoke(race, "At", station), (Quaternion)Invoke(race, "Heading", station));
            yield return new WaitForSecondsRealtime(.4f);
        }
        yield return Wait(() => Stage == "Escape" || Stage == "Settling", 15f, "Ziel erreicht, Flucht beginnt");
        yield return new WaitForSecondsRealtime(3f);
        Shot("polizei-abhaengen");
        Expect(Stage == "Escape" && Step == 2, "Preisgeld wartet, bis die Polizei abgehaengt ist (Heat " + Heat + ")");

        // 6. Flucht nachgestellt: Heat faellt auf null, dann Preisgeld und naechster Schritt.
        int before = Credits;
        var garage = Garage;
        garage.GetType().GetProperty("NightHeat", All | BindingFlags.FlattenHierarchy)
            .SetValue(garage, Activator.CreateInstance(T("NeonCityHeatState")));
        yield return Wait(() => Step == 3, 20f, "Schritt 3 nach der Flucht");
        yield return new WaitForSecondsRealtime(1f);
        Expect(Credits - before >= 2500, "Preisgeld gutgeschrieben: " + before + " -> " + Credits);
        Shot("preisgeld");
        yield return new WaitForSecondsRealtime(4f);

        menuType.GetMethod("Pause", All).Invoke(menu(), null);
        yield return new WaitForSecondsRealtime(1f);
        menuType.GetMethod("OpenPhone", All).Invoke(menu(), null);
        yield return new WaitForSecondsRealtime(1f);
        var tabType = menuType.GetNestedType("PhoneTab", All);
        menuType.GetMethod("ShowPhoneTab", All).Invoke(menu(), new[] { Enum.Parse(tabType, "Career") });
        yield return new WaitForSecondsRealtime(1.5f);
        Expect((string)Get(T("NeonCityStory"), "ProgressLabel") == "Prolog · Neu in der Stadt", "Karriere zeigt die neue Story");
        Shot("karriere");
        yield return new WaitForSecondsRealtime(1f);
        Finish("jit=" + jitOk + " daten=" + dataOk + " ablauf=" + flowOk + " fotos=" + shots);
    }
}

public sealed class NeonStoryQaRunner : MonoBehaviour { }
