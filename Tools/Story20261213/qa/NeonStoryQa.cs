// Pruefmodul Story 13.12.2026: Kapitel 5 "Neon Ridge" (Vier gegen dich, Plan am Yard, Finale gegen Rafa, Ende am Yard, Epilog).
// Nur fuer Testkopien mit umbenanntem Produkt (eigener Spielstand-Ordner, eigene Registry); eingehaengt ueber
// ScriptingAssemblies.json + RuntimeInitializeOnLoads.json (siehe ../pruefen.sh). Basis: Tools/Story20261203/qa.
//
// NEON_STORYQA=<ordner>  1. Story-Daten aus der losen Kopie (21 Schritte), 2. neues Spiel, Vorschau uebersprungen,
//                        erstes Auto, Heimfahrt, 3. Story bis Schritt 17 vorgespult (Club-Rang, Karriere, Haendler),
//                        4. Rennen und Gespraeche von Kapitel 5: Strecke geplant, Start, Polizei-Stellen, Ziel, Flucht,
//                        Preisgeld, Gespraeche am Yard, 5. Schritt 21 Epilog: Legende, Karriere fertig, voller Haendler.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

public static class NeonStoryQa
{
    public const string IsolatedProduct = "NeonStoryQaProbe2";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
        BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static Assembly game;
    private static string photos;
    private static bool flowOk = true;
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
        // NEON_STORYQA_EN=1: Spiel auf Englisch (wie das Sprach-Menue), Fotos zeigen die uebersetzten Story-Texte.
        if (Environment.GetEnvironmentVariable("NEON_STORYQA_EN") == "1") game.GetType("NeonLanguage", true).GetProperty("English", All).SetValue(null, true);
        Directory.CreateDirectory(photos);
        var host = new GameObject("Neon story QA");
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.AddComponent<NeonStoryQaRunner>().StartCoroutine(Flow());
    }

    private static void Finish(string message)
    {
        Debug.Log((flowOk ? "NEON STORYQA PASS: " : "NEON STORYQA FAIL: ") + message);
        Application.Quit(flowOk ? 0 : 1);
    }

    private static bool Expect(bool condition, string what)
    {
        Debug.Log("NEON STORYQA " + (condition ? "ok   " : "FEHLER ") + what);
        if (!condition) flowOk = false;
        return condition;
    }

    private static bool done;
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
                done = true;
                Finish("Zeitueberschreitung: " + what + " (Schritt " + SafeStep() + ", Stufe " + Stage + ")");
                yield break;
            }
            yield return null;
        }
        Debug.Log("NEON STORYQA: " + what + " nach " + Time.realtimeSinceStartup.ToString("F0") + " s");
    }

    private static void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(photos, (++shots).ToString("00") + "-" + name + ".png"));

    private static Component Story => (Component)Find("NeonCityStory");
    private static int Step => (int)Get(T("NeonCityStory"), "CurrentStep");
    private static int SafeStep() { try { return Step; } catch { return -1; } }
    private static string Stage => Story != null ? Field(Story, "stage").ToString() : "-";
    private static object Garage => Get(T("NeonSaveSystem"), "LocalGarage");
    private static int Credits => Garage != null ? (int)Get(Garage.GetType(), "Credits", Garage) : -1;
    private static int ClubRank => (int)Get(T("NeonLateShift"), "Rank");
    // Karriere-Seite: Kapitel auf der alten 1..9-Skala, Prozent, empfohlene Klasse (frisches Testprofil: keine Sprints/Drift/Haeuser).
    private static object Overview => Call(T("NeonCareerOverview"), "Capture");
    private static string Recommended => (string)Field(Get(Overview.GetType(), "RecommendedClass", Overview), "Minimum");
    private static bool Career(int chapter, int percent, string recommended) =>
        (int)Field(Overview, "Chapter") == chapter && (int)Get(Overview.GetType(), "Percent", Overview) == percent && Recommended == recommended;
    private static string CareerText() => "Kapitel " + Field(Overview, "Chapter") + ", " + Get(Overview.GetType(), "Percent", Overview) +
        " %, empfohlen " + Recommended;
    // Gebrauchtwagenhof Westbogen: 3 Starter, je Freischaltung ein Platz mehr; Hinweis "ab Kapitel N" in Story-Kapiteln.
    private static int StockCount => ((IEnumerable)Call(T("NeonUsedCarMarket"), "VisibleAt", "westbogen")).Cast<object>().Count();
    private static int NextStock => (int)Get(T("NeonUsedCarMarket"), "NextExpansionChapter");
    private static bool Dealer(int count, int next) => StockCount == count && NextStock == next;
    private static string DealerText() => "Haendler " + StockCount + " Angebote, naechstes ab Kapitel " + NextStock;
    // Handy-Tipps (career_milestones.json, lose Kopie): "id=Sprecher" aller schon zugestellten Tipps.
    private static string Tips()
    {
        var inbox = Field(Get(T("NeonMissionJournal"), "Current"), "lateShift");
        if (inbox == null) return "-";
        return string.Join(", ", ((IEnumerable)Field(inbox, "messages")).Cast<object>()
            .Where(m => ((string)Field(m, "reactionId") ?? "").StartsWith("career_")).Select(m => Field(m, "reactionId") + "=" + Field(m, "speaker")));
    }
    private static int Heat => Garage != null ? (int)Field(Get(Garage.GetType(), "NightHeat", Garage), "level") : -1;
    private static string Caption => Story != null && Field(Story, "caption") is object c ? Field(c, "speaker") + ": " + Field(c, "text") : "-";

    private static void Place(Rigidbody body, Vector3 position, Quaternion rotation)
    {
        var hits = Physics.RaycastAll(position + Vector3.up * 8f, Vector3.down, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = float.PositiveInfinity;
        foreach (var hit in hits)
            if (hit.collider.attachedRigidbody != body && hit.distance < best && hit.normal.y > .8f) { best = hit.distance; position.y = hit.point.y + .6f; }
        Call(T("NeonPrologue"), "PlaceTemporaryVehicle", body, new Pose(position, rotation));
    }

    private static IEnumerator Flow()
    {
        yield return null;
        // 1. Daten
        var book = Get(T("NeonCityStoryData"), "Current");
        Expect(book != null, "Stadt-Story-Daten geladen (lose Kopie)");
        if (book == null) { Finish("keine Daten"); yield break; }
        var steps = (Array)Field(book, "steps");
        string ids = string.Join(", ", steps.Cast<object>().Select(s => (string)Field(s, "id")));
        Expect(steps.Length == 21 && ids.EndsWith("k4_yard, k5_vier, k5_plan, k5_rafa, k5_ende, k5_frei"), "21 Schritte: " + ids);
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_STORYQA_ROADS")))
        {
            yield return Roads(steps);
            Finish("Strassen ausgelesen");
            yield break;
        }

        // 2. Neues Spiel im frischen Testprofil, Vorschau ueberspringen.
        var menuType = T("NeonPauseMenu");
        Func<UnityEngine.Object> menu = () => Find("NeonPauseMenu");
        Func<bool> mainMenu = () => menu() != null && (bool)Get(menuType, "MainMenuOpen", menu()) && !(bool)Get(T("NeonWorldLoading"), "IsLoading");
        yield return Wait(mainMenu, 400f, "Hauptmenue offen");
        if (done) yield break;
        yield return new WaitForSecondsRealtime(2f);
        menuType.GetMethod("Activate", All).Invoke(menu(), new object[] { 0 });
        yield return new WaitForSecondsRealtime(2f);
        menuType.GetMethod("LoadGarageSave", All).Invoke(menu(), null);
        Func<bool> playing = () => (bool)Get(T("NeonSaveSystem"), "SessionRunning") && !(bool)Get(T("NeonWorldLoading"), "IsLoading") &&
            Find("PrototypeCarController") != null;
        yield return Wait(playing, 600f, "Spiel geladen");
        if (done) yield break;
        var previewType = T("NeonCityPreview");
        if ((bool)Get(previewType, "Running"))
        {
            yield return new WaitForSecondsRealtime(3f);
            Invoke(Find("NeonCityPreview"), "BeginEnding", false);
            yield return Wait(() => !(bool)Get(previewType, "Running") && !(bool)Get(T("NeonWorldLoading"), "IsLoading"), 300f,
                "Vorschau uebersprungen, beim Haendler");
            if (done) yield break;
        }
        yield return new WaitForSecondsRealtime(4f);

        // Erstes Auto kaufen, Heimfahrt beenden.
        var save = Find("NeonSaveSystem");
        var prologue = T("NeonPrologueData");
        var collection = Find("GarageVehicleCollection");
        int savings = (int)Get(collection.GetType(), "Credits", collection);
        var market = T("NeonUsedCarMarket");
        var offers = ((IEnumerable)Call(market, "At", "westbogen")).Cast<object>().OrderBy(o => (int)Field(o, "price")).ToList();
        var offer = offers.First(o => (int)Field(o, "price") <= savings);
        var quoteType = T("NeonVehicleTrade").GetNestedType("Quote", All);
        var quote = Activator.CreateInstance(quoteType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new object[] { false, (string)Field(offer, "model"), null, (string)Get(offer.GetType(), "Id", offer) }, null);
        Debug.Log("NEON STORYQA: Kauf " + Field(offer, "model") + ": " + Invoke(save, "Purchase", quote));
        yield return Wait(() => Get(prologue, "Stage").ToString() == "None", 30f, "Prolog-Kauf abgeschlossen");
        if (done) yield break;
        yield return new WaitForSecondsRealtime(3f);
        var firstDrive = Get(T("NeonFirstDrive"), "Active");
        if (firstDrive != null) Invoke(firstDrive, "Finish");
        yield return Wait(() => Step == 1, 30f, "Stadt-Story Schritt 1");
        if (done) yield break;

        // 3. Prolog und Kapitel 1 vorspulen (je ein Schritt, wie beim echten Fortschritt).
        for (int n = 2; n <= 17; n++)
        {
            bool ok = false;
            for (int attempt = 0; attempt < 10 && !ok; attempt++)
            {
                ok = (bool)Invoke(save, "CommitCityStory", n, 0, null);
                if (!ok) yield return new WaitForSecondsRealtime(1f);
            }
            if (!Expect(ok && Step == n, "vorgespult auf Schritt " + n)) { Finish("Vorspulen"); yield break; }
            yield return new WaitForSecondsRealtime(.3f);
            string tips = Tips();
            if (n == 2) Expect(tips.Contains("career_workshop=Martin") && !tips.Contains("career_ridge"), "Handy-Tipp Prolog: " + tips);
            if (n == 4) Expect(tips.Contains("career_ridge=Leyla") && !tips.Contains("career_stadtblick"), "Handy-Tipp Kapitel 1: " + tips);
            if (n == 6) Expect(tips.Contains("career_stadtblick=Lea") && !tips.Contains("career_night_events"), "Handy-Tipp Kapitel 2: " + tips);
            if (n == 9) Expect(tips.Contains("career_night_events=Niko") && !tips.Contains("career_sa_cala"), "Handy-Tipp Kapitel 3: " + tips);
            if (n == 16) Expect(tips.Contains("career_sa_cala=Martin"), "Handy-Tipp vor dem Finale: " + tips);
            if (n == 5) Expect(ClubRank == 0 && Dealer(3, 2), "vor Kapitel 2: Club-Rang " + ClubRank + " " + Get(T("NeonLateShift"), "RankName") +
                ", " + DealerText());
            if (n == 6) Expect(ClubRank == 1 && (int)Field(Overview, "Rank") == 1 && Career(4, 20, "B"),
                "ab Kapitel 2: Club-Rang " + ClubRank + " " + Get(T("NeonLateShift"), "RankName") + ", " + CareerText());
            if (n == 6) Expect(Dealer(4, 4), "ab Kapitel 2: " + DealerText());
            if (n == 9) Expect(ClubRank == 1 && Career(5, 26, "A") && Dealer(4, 4), "Kapitel 3: Club-Rang " + ClubRank + ", " + CareerText() + ", " + DealerText());
            if (n == 13) Expect(ClubRank == 2 && Career(6, 33, "A") && Dealer(5, 5), "Kapitel 4: Club-Rang " + ClubRank + ", " + CareerText() + ", " + DealerText());
        }
        Expect(ClubRank == 2 && Career(8, 46, "S1") && Dealer(5, 5), "Kapitel 5: Club-Rang " + ClubRank + ", " + CareerText() + ", " + DealerText());
        yield return new WaitForSecondsRealtime(2f);
        var carObject = ((Component)Find("PrototypeCarController")).gameObject;
        var body = carObject.GetComponent<Rigidbody>();
        var objective = Call(T("NeonMissionJournal"), "ActiveObjective", Find("NeonWorldMap"), null);
        Expect(((string)Field(objective, "Title")).StartsWith("Kapitel 5"), "Ziel: " + Field(objective, "Title") + " / " + Field(objective, "Instruction"));

        // 4. Kapitel 5: Vier gegen dich am Ridge, Plan am Yard, Finale gegen Rafa (Ridge bis Innenstadt), Ende am Yard.
        var plan = Call(T("NeonMasterPlan"), "Load");
        yield return Race(body, plan, 17, "vier-gegen-dich", 2, 20000, "Neon Ridge");
        if (done) yield break;
        yield return Talk(body, 18, "plan", "Finale", 3);
        if (done) yield break;
        yield return Race(body, plan, 19, "die-krone", 3, 50000, null);
        if (done) yield break;
        yield return Talk(body, 20, "ende", "Crew", 3);
        if (done) yield break;

        // 5. Epilog: Legende, Karriere-Story fertig, voller Haendlerbestand.
        yield return new WaitForSecondsRealtime(2f);
        Expect((string)Get(T("NeonCityStory"), "ProgressLabel") == "Epilog · Die Stadt gehört dir", "Karriere: " + Get(T("NeonCityStory"), "ProgressLabel"));
        Expect(ClubRank == 3 && Career(9, 60, "S1") && Dealer(6, 0), "Epilog: Club-Rang " + ClubRank + " " + Get(T("NeonLateShift"), "RankName") +
            ", " + CareerText() + ", " + DealerText());

        // 6. Handy: Nachrichten von David, Rafa, den Nachrichten und Hana.
        menuType.GetMethod("Pause", All).Invoke(menu(), null);
        yield return new WaitForSecondsRealtime(1f);
        menuType.GetMethod("OpenPhone", All).Invoke(menu(), null);
        yield return new WaitForSecondsRealtime(1.5f);
        Shot("handy");
        var tabType = menuType.GetNestedType("PhoneTab", All);
        menuType.GetMethod("ShowPhoneTab", All).Invoke(menu(), new[] { Enum.Parse(tabType, "Career") });
        yield return new WaitForSecondsRealtime(1.5f);
        Shot("karriere");
        Finish("ablauf=" + flowOk + " fotos=" + shots);
    }

    // Strassennetz als Text (eine Zeile je Strasse: id kind oneWay x,z x,z ...) und jede Renn-Etappe einzeln per GPS geplant.
    private static IEnumerator Roads(Array steps)
    {
        object network = null;
        float deadline = Time.realtimeSinceStartup + 400f;
        while (network == null && Time.realtimeSinceStartup < deadline)
        {
            try { network = Get(T("NeonEuropeanRoadNetwork"), "Shared"); } catch (Exception e) { Debug.Log("NEON STORYQA: Netz noch nicht da: " + e.GetType().Name); }
            if (network == null) yield return new WaitForSecondsRealtime(2f);
        }
        if (!Expect(network != null, "Strassennetz geladen")) yield break;
        var lines = new List<string>();
        foreach (var road in (IEnumerable)Field(network, "Roads"))
        {
            var points = ((IEnumerable)Field(road, "Points")).Cast<Vector3>();
            lines.Add(Field(road, "Id") + " " + Field(road, "Kind") + " " + Field(road, "OneWay") + " " +
                string.Join(" ", points.Select(p => p.x.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "," +
                    p.z.ToString("F1", System.Globalization.CultureInfo.InvariantCulture))));
        }
        File.WriteAllLines(Path.Combine(photos, "strassen.txt"), lines);
        Debug.Log("NEON STORYQA: " + lines.Count + " Strassen geschrieben");
        var gpsType = T("NeonGpsRoute");
        var ground = Enum.Parse(gpsType.GetNestedType("TargetLevel", All), "Ground");
        var calc = gpsType.GetMethods(All).First(m => m.Name == "Calculate" && m.GetParameters().Length == 3);
        var raceType = T("NeonCityStoryRace");
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var step in steps)
        {
            if ((string)Field(step, "kind") != "race") continue;
            string id = (string)Field(step, "id");
            try
            {
                var race = Field(step, "race");
                var stops = new List<object> { Field(race, "start") };
                if (Field(race, "via") is Array via) stops.AddRange(via.Cast<object>());
                stops.Add(Field(race, "finish"));
                var legs = new List<string>();
                Vector3 from = (Vector3)Get(stops[0].GetType(), "Road", stops[0]);
                for (int i = 1; i < stops.Count; i++)
                {
                    var gps = Activator.CreateInstance(gpsType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { network }, null);
                    Vector2 to = (Vector2)Get(stops[i].GetType(), "Flat", stops[i]);
                    bool ok = (bool)calc.Invoke(gps, new object[] { from, to, ground });
                    var world = ((IEnumerable)Get(gpsType, "WorldPoints", gps)).Cast<Vector3>().ToList();
                    float length = 0f; for (int k = 1; k < world.Count; k++) length += Vector3.Distance(world[k - 1], world[k]);
                    legs.Add(ok ? length.ToString("F0") + " m" : "KEIN WEG");
                    File.WriteAllLines(Path.Combine(photos, "etappe-" + id + "-" + i + ".txt"),
                        world.Select(p => p.x.ToString("F1", inv) + "," + p.z.ToString("F1", inv) + "," + p.y.ToString("F1", inv)));
                    if (ok && world.Count > 0) from = world[world.Count - 1];   // wie NeonCityStoryRace.Plan: weiter vom Etappenende
                    else from = (Vector3)Get(stops[i].GetType(), "Road", stops[i]);
                }
                var planned = raceType.GetMethod("Plan", All).Invoke(null, new[] { race,
                    Activator.CreateInstance(gpsType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { network }, null) });
                Debug.Log("NEON STORYQA: Etappen " + id + ": " + string.Join(" | ", legs) + " -> Plan " +
                    (planned != null ? ((float)Get(raceType, "Length", planned)).ToString("F0") + " m" : "abgelehnt"));
            }
            catch (Exception e) { Expect(false, "Etappen " + id + ": " + e); }
            yield return null;
        }
    }

    // Gespraech am Yard: Ziel nennt die Person, Auto zum Treffpunkt, Fotos waehrend der Zeilen, danach naechster Schritt.
    private static IEnumerator Talk(Rigidbody body, int number, string name, string who, int shotsWanted)
    {
        yield return Wait(() => Step == number, 30f, "Schritt " + number + " (Gespraech " + who + ")");
        if (done) yield break;
        var objective = Call(T("NeonMissionJournal"), "ActiveObjective", Find("NeonWorldMap"), null);
        Expect(((string)Field(objective, "Instruction")).Contains(who), "Ziel vor dem Gespraech: " + Field(objective, "Instruction"));
        var meeting = Get(T("NeonDestinations"), "Meeting");
        Place(body, (Vector3)Invoke(meeting, "At", 0f, 34f, 0f), Quaternion.identity);
        yield return Wait(() => Stage == "Talking", 60f, "Gespraech am Yard (" + who + ")");
        if (done) yield break;
        for (int i = 0; i < shotsWanted; i++)
        {
            yield return new WaitForSecondsRealtime(i == 0 ? 5f : 14f);
            Shot("yard-" + name + "-" + (i + 1));
            Debug.Log("NEON STORYQA: Untertitel " + Caption);
        }
        yield return Wait(() => Step == number + 1, 180f, "Schritt " + (number + 1) + " nach dem Gespraech mit " + who);
    }

    private static IEnumerator Race(Rigidbody body, object plan, int number, string name, int heatAfterSpots, int prize, string district)
    {
        yield return Wait(() => Step == number && Field(Story, "race") != null, 60f, "Strecke Schritt " + number + " geplant");
        if (done) yield break;
        var race = Field(Story, "race");
        var settings = Field(race, "Settings");
        var start = Field(settings, "start");
        var grid = (Pose)Get(race.GetType(), "Grid", race);
        float length = (float)Get(race.GetType(), "FinishStation", race);
        Vector2 wanted = new Vector2((float)Field(start, "x"), (float)Field(start, "z"));
        float off = Vector2.Distance(wanted, new Vector2(grid.position.x, grid.position.z));
        Expect(off < 60f, name + ": Start " + grid.position.ToString("F0") + ", " + off.ToString("F0") + " m vom geplanten Punkt");
        var areas = new Dictionary<string, int>();
        for (float s = 0f; s <= length; s += 50f)
        {
            Vector3 p = (Vector3)Invoke(race, "At", s);
            string area = plan != null ? (string)Invoke(plan, "AreaName", new Vector2(p.x, p.z)) : "?";
            areas[area] = areas.TryGetValue(area, out int c) ? c + 1 : 1;
        }
        int total = areas.Values.Sum();
        int inside = district != null && areas.TryGetValue(district, out int h) ? h : 0;
        Expect(district == null || inside * 2 >= total, name + ": Strecke " + length.ToString("F0") + " m, Viertel: " +
            string.Join(", ", areas.Select(a => a.Key + " " + (a.Value * 100 / total) + "%")));

        Place(body, grid.position + grid.rotation * Vector3.back * 60f, grid.rotation);
        yield return new WaitForSecondsRealtime(6f);   // Viertel nachladen lassen
        Place(body, grid.position, grid.rotation);
        yield return Wait(() => Stage == "Countdown", 40f, name + ": Countdown am Start");
        if (done) yield break;
        yield return new WaitForSecondsRealtime(1.2f);
        Shot(name + "-start");
        Debug.Log("NEON STORYQA: Untertitel " + Caption);
        yield return Wait(() => Stage == "Racing", 10f, name + ": Rennen laeuft");
        if (done) yield break;
        bool middle = false;
        for (float station = 120f; station < length - 12f; station += 110f)
        {
            Place(body, (Vector3)Invoke(race, "At", station), (Quaternion)Invoke(race, "Heading", station));
            yield return new WaitForSecondsRealtime(.5f);
            if (!middle && station > length * .45f)
            {
                yield return new WaitForSecondsRealtime(1.5f);
                Shot(name + "-mitte");
                middle = true;
            }
        }
        yield return new WaitForSecondsRealtime(1.5f);
        Shot(name + "-polizei");
        Debug.Log("NEON STORYQA: Untertitel " + Caption);
        Expect(Heat >= heatAfterSpots, name + ": Polizei-Stellen haben die Heat auf " + Heat + " gehoben (erwartet " + heatAfterSpots + ")");
        foreach (float station in new[] { length - 8f, length + 6f })
        {
            Place(body, (Vector3)Invoke(race, "At", station), (Quaternion)Invoke(race, "Heading", station));
            yield return new WaitForSecondsRealtime(.4f);
        }
        yield return Wait(() => Stage == "Escape" || Stage == "Settling", 15f, name + ": Ziel erreicht");
        if (done) yield break;
        yield return new WaitForSecondsRealtime(3f);
        Shot(name + "-ziel");
        Debug.Log("NEON STORYQA: Untertitel " + Caption);
        Expect(Stage == "Escape" && Step == number, name + ": Preisgeld wartet auf die Flucht (Heat " + Heat + ")");

        int before = Credits;
        var garage = Garage;
        garage.GetType().GetProperty("NightHeat", All | BindingFlags.FlattenHierarchy)
            .SetValue(garage, Activator.CreateInstance(T("NeonCityHeatState")));
        yield return Wait(() => Step == number + 1, 20f, name + ": naechster Schritt nach der Flucht");
        if (done) yield break;
        yield return new WaitForSecondsRealtime(1.5f);
        Expect(Credits - before >= prize, name + ": Preisgeld " + before + " -> " + Credits);
        Shot(name + "-preisgeld");
        Debug.Log("NEON STORYQA: Untertitel " + Caption);
        yield return new WaitForSecondsRealtime(4f);
    }
}

public sealed class NeonStoryQaRunner : MonoBehaviour { }
