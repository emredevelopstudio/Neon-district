// Wohnhof-Fototour (Claude, 03.12.2026): eingerichteter Wohnwagen und Garage (Kopie von Tools/Villen20261201).
// Laeuft nur in einer isolierten Spielerkopie (villen_fotos.sh: eigener Produktname = eigener Spielstand-Ordner
// und Registry-Schluessel), wenn NEON_VILLA_FOTO einen Ausgabeordner nennt. Keine -neon- Schalter, damit der
// Entwicklermodus verfuegbar bleibt.
//   NEON_VILLA_FOTO_MODE=dev       Hauptmenue -> Entwicklermodus (Villen mit Flotte) -> Sa Cala + Villa Stadtblick
//   NEON_VILLA_FOTO_MODE=karriere  Hauptmenue -> Karriere laden -> Wohnhof Fontanelles (Wohnwagen)
// Die Kamera wird nur fuer das Bild versetzt (LateUpdate + beginCameraRendering); Spielfigur und Auto bleiben stehen.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

[DefaultExecutionOrder(32000)]
public sealed class WohnhofFotoProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static string output, mode;
    static bool overrideOn; static Vector3 camPos; static Quaternion camRot = Quaternion.identity; static float camFov = 62f;
    static float camNear = -1f, savedNear = -1f;
    Assembly game; Component car, walker, transition; Rigidbody body;

    public static void Install()
    {
        output = Environment.GetEnvironmentVariable("NEON_VILLA_FOTO");
        if (string.IsNullOrEmpty(output)) return;
        mode = Environment.GetEnvironmentVariable("NEON_VILLA_FOTO_MODE") ?? "dev";
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        var go = new GameObject("WohnhofFotoProbe"); DontDestroyOnLoad(go); go.AddComponent<WohnhofFotoProbe>();
    }
    static void Log(string s) => Debug.Log("VILLAFOTO " + s);
    Type T(string n) => game.GetType(n);
    static object Get(object owner, string name)
    {
        var type = owner as Type ?? owner.GetType(); var target = owner is Type ? null : owner;
        for (var t = type; t != null; t = t.BaseType)
        {
            var p = t.GetProperty(name, Any); if (p != null) return p.GetValue(target);
            var f = t.GetField(name, Any); if (f != null) return f.GetValue(target);
        }
        throw new MissingMemberException(type.Name + "." + name);
    }
    static object Call(object owner, string name, params object[] args)
    {
        var type = owner as Type ?? owner.GetType(); var target = owner is Type ? null : owner;
        var m = type.GetMethods(Any).First(x => x.Name == name && x.GetParameters().Length == args.Length);
        return m.Invoke(target, args);
    }

    void OnEnable() { RenderPipelineManager.beginCameraRendering += Before; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Before; }
    static void Apply(Camera cam)
    {
        cam.transform.SetPositionAndRotation(camPos, camRot); cam.fieldOfView = camFov;
        if (savedNear < 0f) savedNear = cam.nearClipPlane;
        cam.nearClipPlane = camNear > 0f ? camNear : savedNear;
    }
    static void Before(ScriptableRenderContext ctx, Camera cam) { if (overrideOn && cam != null && cam == Camera.main) Apply(cam); }
    void LateUpdate() { if (overrideOn && Camera.main != null) Apply(Camera.main); }

    IEnumerator Wait(Func<bool> done, float seconds, string what)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (true)
        {
            bool ok = false; try { ok = done(); } catch (Exception) { }
            if (ok) { Log(what + " nach " + Time.realtimeSinceStartup.ToString("F0") + " s"); yield break; }
            if (Time.realtimeSinceStartup > deadline) { Log("FAIL Zeitueberschreitung: " + what); Application.Quit(2); yield break; }
            yield return new WaitForSecondsRealtime(.25f);
        }
    }
    IEnumerator Shot(string name, Vector3 from, Vector3 to, float fov = 62f, float settle = 2.5f, float near = -1f)
    {
        Vector3 dir = to - from; camNear = near;
        camPos = from; camRot = Mathf.Abs(dir.normalized.y) > .99f ? Quaternion.LookRotation(dir, Vector3.forward) : Quaternion.LookRotation(dir, Vector3.up); camFov = fov; overrideOn = true;
        yield return new WaitForSecondsRealtime(settle); yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
        yield return new WaitForSecondsRealtime(.4f);
        camNear = -1f;
        Log("Foto " + name);
    }
    void Lighting(string phase)
    {
        var lighting = (Component)FindAnyObjectByType(T("NeonCityLighting"));
        if (lighting == null) { Log("Licht: NeonCityLighting fehlt"); return; }
        if (phase == "tag") Call(lighting, "SetNight", false); else if (phase == "abend") Call(lighting, "SetEvening"); else Call(lighting, "SetNight", true);
        Log("Licht " + phase);
    }
    void FindCar()
    {
        car = (Component)FindAnyObjectByType(T("PrototypeCarController"));
        if (car == null) return;
        body = car.GetComponent<Rigidbody>(); walker = car.GetComponent(T("GarageFirstPerson")); transition = car.GetComponent(T("VillaGarageTransition"));
    }
    bool Loading => (bool)Get(T("NeonWorldLoading"), "IsLoading");

    IEnumerator Start()
    {
        game = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
        Log("start Modus " + mode);
        var menuType = T("NeonPauseMenu");
        Func<Component> menu = () => (Component)FindAnyObjectByType(menuType);
        // Startfilm und Titelbild ueberspringen (wie Tools/Villen20261213/VillaEinrichtungProbe.cs).
        var intro = T("NeonStartIntro");
        try { intro.GetField("Disabled", Any).SetValue(null, true); } catch (Exception) { }
        yield return Wait(() =>
        {
            if (intro != null && (bool)Get(intro, "OnTitle")) Call(intro, "Complete");
            return menu() != null && (bool)Get(menu(), "MainMenuOpen") && !Loading;
        }, 300f, "Hauptmenue");
        yield return new WaitForSecondsRealtime(3f);
        yield return Career(menu());
        overrideOn = false;
        Log("COMPLETE"); yield return new WaitForSecondsRealtime(1f); Application.Quit(0);
    }

    // ---------------------------------------------------------------- Villen (Entwicklermodus, volle Flotte)
    IEnumerator Developer(Component menu)
    {
        var items = (string[])Get(T("NeonPauseMenu"), "MainItems");
        Log("Hauptmenue: " + string.Join(" | ", items));
        int dev = Array.IndexOf(items, "Entwicklermodus");
        if (dev < 0) { Log("FAIL Entwicklermodus fehlt"); Application.Quit(2); yield break; }
        Call(menu, "Activate", dev);
        yield return Wait(() =>
        {
            FindCar();
            return (bool)Get(T("NeonDeveloperMode"), "Active") && (bool)Get(T("NeonSaveSystem"), "SessionRunning") && !Loading &&
                   transition != null && (bool)Get(transition, "InVilla");
        }, 400f, "Entwicklersitzung in einer Villa");
        yield return new WaitForSecondsRealtime(8f);
        bool startInMeditation = (bool)Get(transition, "InMeditation");
        Log("Start in " + (startInMeditation ? "Villa Stadtblick" : "Sa Cala"));
        if (startInMeditation) { yield return Stadtblick(); yield return Switch(false); yield return SaCala(); }
        else { yield return SaCala(); yield return Switch(true); yield return Stadtblick(); }
    }
    IEnumerator Switch(bool toMeditation)
    {
        overrideOn = false;
        Call(walker, "EnterCar"); yield return new WaitForSecondsRealtime(1.5f);
        float deadline = Time.realtimeSinceStartup + 10f;
        while (!(bool)Call(transition, "LeaveVilla") && Time.realtimeSinceStartup < deadline) yield return new WaitForSecondsRealtime(.2f);
        yield return new WaitForSecondsRealtime(1.5f);
        car.GetType().GetProperty("EngineRunning", Any).SetValue(car, true);
        bool ok = false; deadline = Time.realtimeSinceStartup + 10f;
        while (!ok && Time.realtimeSinceStartup < deadline)
        {
            ok = (bool)Call(transition, toMeditation ? "EnterMeditation" : "EnterVilla");
            if (!ok) yield return new WaitForSecondsRealtime(.3f);
        }
        Log((toMeditation ? "EnterMeditation " : "EnterVilla ") + ok);
        yield return Wait(() => !Loading, 120f, "Weltteil geladen");
        yield return new WaitForSecondsRealtime(10f);
    }
    Vector3 S(float x, float y, float z) => (Vector3)Call(T("VillaInteriorEnvironment"), "LocalToWorld", new Vector3(x, y, z));
    Vector3 M(float x, float y, float z) => (Vector3)Call(T("NeonMeditationVilla"), "Point", new Vector3(x, y, z));
    IEnumerator SaCala()
    {
        float h = 7.28f;
        Lighting("tag"); yield return new WaitForSecondsRealtime(2f);
        yield return Shot("A01-SaCala-Fassade", S(-25, 14, -36), S(2, 4, 2), 55);
        yield return Shot("A02-SaCala-Luftbild", S(-38, 34, 62), S(0, 9, 22), 50);
        yield return Shot("A03-SaCala-Wohnen", S(-.8f, h + 1.7f, 21), S(-4, h + 1.2f, 28.3f));
        yield return Shot("A04-SaCala-Essbereich", S(0, h + 1.7f, 29), S(6.5f, h + 1.1f, 26.5f));
        yield return Shot("A05-SaCala-Kueche", S(10.6f, h + 1.7f, 25.3f), S(11.3f, h + 1.35f, 20.4f));
        yield return Shot("A06-SaCala-Bad", S(4.5f, h + 1.7f, 37), S(8.2f, h + 1.4f, 40.5f));
        yield return Shot("A07-SaCala-Schlafzimmer", S(-4.5f, h + 1.7f, 36.5f), S(-8, h + .6f, 39.5f));
        yield return Shot("A08-SaCala-Balkon-Ausblick", S(19.2f, h + 1.68f, 27.2f), S(55, h + 7, 12), 62);
        yield return Shot("A09-SaCala-Garage-zu-Fuss", S(13, 1.68f, -11.8f), S(-3, 1.2f, 2));
        yield return Shot("A10-SaCala-Garage-Ueberblick", S(12.8f, 4.95f, -10.5f), S(-1, .55f, 2.5f), 70);
        Lighting("nacht"); yield return new WaitForSecondsRealtime(3f);
        yield return Shot("A11-SaCala-Fassade-Nacht", S(-25, 14, -36), S(2, 4, 2), 55, 3.5f);
        yield return Shot("A12-SaCala-Wohnen-Nacht", S(-.8f, h + 1.7f, 21), S(-4, h + 1.2f, 28.3f), 62, 3f);
        Lighting("tag");
    }
    IEnumerator Stadtblick()
    {
        float h = 5.6f;
        Lighting("tag"); yield return new WaitForSecondsRealtime(2f);
        yield return Shot("B01-Stadtblick-Fassade", M(-29, 12, -29), M(0, 5, 11), 55);
        yield return Shot("B02-Stadtblick-Luftbild", M(36, 30, -22), M(0, 6, 16), 50);
        yield return Shot("B03-Stadtblick-Wohnen", M(-9.8f, h + 1.7f, 25.1f), M(4, h + 1.8f, 30.8f));
        yield return Shot("B04-Stadtblick-Aquarium", M(-5.6f, h + 1.68f, 25.2f), M(0, h + 2.15f, 15.25f));
        yield return Shot("B05-Stadtblick-Kueche", M(5.1f, h + 1.7f, 25.6f), M(8.8f, h + 1.4f, 30.7f));
        yield return Shot("B06-Stadtblick-Panoramafenster", M(2, h + 1.7f, 23.5f), M(30, h + 1, 23.5f));
        yield return Shot("B07-Stadtblick-Bad", M(4.5f, h + 1.7f, 37), M(8.2f, h + 1.4f, 40.5f));
        yield return Shot("B08-Stadtblick-Schlafzimmer", M(-4.5f, h + 1.7f, 36.5f), M(-8, h + .6f, 39.5f));
        yield return Shot("B09-Stadtblick-Vorraum-Treppe", M(-10, 1.72f, 8.5f), M(-10, 1.5f, 15.2f));
        yield return Shot("B10-Stadtblick-Garage-Gesamt", M(13.9f, 1.72f, -11.5f), M(-4, 2, 3), 70);
        yield return Shot("B11-Stadtblick-Garage-Fahrzeuge", M(3, 1.72f, 2), M(-8, 1.2f, -2));
        Lighting("nacht"); yield return new WaitForSecondsRealtime(3f);
        yield return Shot("B12-Stadtblick-Fassade-Nacht", M(-29, 12, -29), M(0, 5, 11), 55, 3.5f);
        yield return Shot("B13-Stadtblick-Wohnen-Nacht", M(-9.8f, h + 1.7f, 25.1f), M(4, h + 1.8f, 30.8f), 62, 3f);
        Lighting("tag");
    }

    // ---------------------------------------------------------------- Wohnwagen (Karriere-Spielstand)
    Vector3 W(float x, float y, float z) => (Vector3)Call(T("NeonFontanellesHouse"), "Point", new Vector3(x, y, z));
    IEnumerator Career(Component menu)
    {
        menu.SendMessage("ActivateGarageItem", 0); yield return new WaitForSecondsRealtime(.5f);
        menu.SendMessage("LoadGarageSave"); Log("Karriere laedt");
        bool sawLoading = false;
        yield return Wait(() =>
        {
            sawLoading |= Loading; FindCar();
            return sawLoading && body != null && !Loading && body.position.magnitude > 50f && (bool)Get(T("NeonSaveSystem"), "SessionRunning");
        }, 400f, "Karrierewelt");
        yield return new WaitForSecondsRealtime(4f);
        // Nur in dieser isolierten Kopie: der kopierte Spielstand wohnt im Fontanelles-Haus. Fuer die Fotos wird er
        // vor dem Laden des Gebiets auf den Wohnwagen der Neukarriere umgestellt.
        var storage = Get(T("NeonVillaGarageStorage"), "state");
        storage.GetType().GetField("version").SetValue(storage, 2);
        storage.GetType().GetField("starterCaravan").SetValue(storage, true);
        Log("Wohnwagen-Modus " + Get(T("NeonVillaGarageStorage"), "UsesStarterCaravan") + " Besitz " + Call(T("NeonVillaGarageStorage"), "IsOwned", "fontanelles"));
        var house = (Component)FindAnyObjectByType(T("NeonFontanellesHouse"));
        Log("Auto bei " + body.position.ToString("F0") + ", Hof bei " + W(0, 0, 0).ToString("F0"));
        if (house == null || !(bool)Get(house, "IsCaravan") || Vector3.Distance(body.position, W(0, 0, 0)) > 60f)
        {
            if ((bool)Get(walker, "IsOnFoot")) { Call(walker, "EnterCar"); yield return new WaitForSecondsRealtime(1.5f); }
            // Einfahrt des Wohnhofs (NeonFontanellesHouse.ExitPosition), Blick nach Sueden wie beim Verlassen.
            // Same arrival as the fast travel point "Fontanelles House" (the lot moved with NeonExactPoiLayout).
            Vector3 arrival = (Vector3)Get(T("NeonFontanellesHouse"), "RoadArrival");
            float yaw = 90f;
            var restore = gameObject.AddComponent(T("NeonSavedPositionRestore"));
            yield return (IEnumerator)Call(restore, "Restore", arrival, Quaternion.Euler(0, yaw, 0), 60f);
            Log("Umsetzen zum Wohnhof " + Get(restore, "Succeeded"));
            Call(restore, "RestoreInterpolation"); Destroy(restore);
            yield return (IEnumerator)Call(T("NeonWorldLoading"), "Prepare", arrival, 400f);
            yield return Wait(() => { var h2 = (Component)FindAnyObjectByType(T("NeonFontanellesHouse")); return h2 != null && (bool)Get(h2, "IsCaravan"); }, 60f, "Wohnhof gestreamt");
        }
        house = (Component)FindAnyObjectByType(T("NeonFontanellesHouse"));
        if ((bool)Get(transition, "InFontanelles"))
        {
            // Erst verlassen, damit der Einzug wie beim Spielstart von innen beginnt.
            if (!(bool)Get(walker, "IsOnFoot")) { Call(walker, "EnterCar"); yield return new WaitForSecondsRealtime(1.5f); }
        }
        // Nur in dieser isolierten Kopie: im Prolog laesst EnterFontanelles niemanden hinein (NeonPrologueData.Pending).
        var journal = Get(T("NeonMissionJournal"), "Current");
        var prologue = journal.GetType().GetField("prologue", Any);
        if (Convert.ToInt32(prologue.GetValue(journal)) != 0) { prologue.SetValue(journal, Enum.ToObject(prologue.FieldType, 0)); Log("Prolog fuer die Fotos beendet"); }
        bool inside = false; float deadline = Time.realtimeSinceStartup + 15f;
        while (!inside && Time.realtimeSinceStartup < deadline)
        {
            inside = (bool)Get(transition, "InFontanelles") || (bool)Call(transition, "EnterFontanelles", true);
            if (!inside) yield return new WaitForSecondsRealtime(.4f);
        }
        Log("Im Wohnhof " + inside);
        // Neues Modell aus dem Paket? (Die eingebaute Fassung hat keine Garage-* Materialien.)
        int garage = 0, lit = 0, total = 0;
        foreach (var r in house.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials) { if (m == null) continue; total++; if (m.name.StartsWith("Garage-")) garage++; if (m.shader != null && m.shader.name == "Universal Render Pipeline/Lit") lit++; }
        Log("Materialien " + total + " Garage " + garage + " URP-Lit " + lit + " Kollider " + house.GetComponents<BoxCollider>().Length);
        yield return new WaitForSecondsRealtime(6f);
        Lighting("tag"); yield return new WaitForSecondsRealtime(2f);
        var player = (Transform)Get(walker, "PlayerTransform");
        Vector3 spawn = (Vector3)Get(T("NeonFontanellesHouse"), "CaravanInside");
        Log("Spieler " + (player != null ? player.position.ToString("F2") : "-") + " Soll " + spawn.ToString("F2") + " zu Fuss " + Get(walker, "IsOnFoot"));
        yield return new WaitForSecondsRealtime(1f); yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(output, "D00-Startblick-Spieler.png")); yield return new WaitForSecondsRealtime(.5f);
        try { Sweep(); } catch (Exception e) { Log("Sweep Fehler " + e); }
        // Startpunkt im Wohnwagen: dieselbe Kapsel wie GarageFirstPerson.TryTransferFoot, Boden darunter, Blick wie HouseFacing.
        bool free = !Physics.CheckCapsule(spawn + Vector3.up * .31f, spawn + Vector3.up * 1.49f, .28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        bool floor = Physics.Raycast(spawn + Vector3.up, Vector3.down, out var ground, 1.8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Log("Startpunkt frei " + free + " Boden " + floor + (floor ? " " + ground.collider.name + " y " + ground.point.y.ToString("F2") : ""));
        var facing = Quaternion.Euler(0, 168, 0);
        yield return Shot("D00-Startblick", spawn + Vector3.up * 1.62f, spawn + Vector3.up * 1.4f + facing * Vector3.forward * 4f, 70);
        yield return Shot("D01-Wohnwagen-aussen", W(-5.6f, 1.6f, .8f), W(-5.6f, 1.3f, 9.5f));
        yield return Shot("D02-innen-Sitzecke-Esstisch", W(-3.3f, 1.62f, 9.0f), W(-8.8f, 1.0f, 10.0f), 70);
        yield return Shot("D03-innen-Bett", W(-6.6f, 1.62f, 9.0f), W(-2.3f, .9f, 10.8f), 70);
        yield return Shot("D04-innen-Kueche", W(-5.4f, 1.6f, 8.3f), W(-6.0f, 1.0f, 11.4f), 70);
        yield return Shot("D05-Blick-aus-der-Tuer", W(-4f, 1.62f, 8.6f), W(1.5f, 1.0f, 3.0f), 62);
        yield return Shot("D06-Weg-zur-Garage", W(-3.5f, 1.65f, 4.2f), W(5f, 1.2f, 2.2f), 66);
        yield return Shot("D07-Garage-innen-hinten", W(7.6f, 1.65f, .9f), W(7.6f, 1.0f, 7.6f), 70);
        yield return Shot("D08-Garage-Werkbank", W(8.3f, 1.6f, 3.2f), W(12.6f, 1.0f, 5.0f), 66);
        yield return Shot("D09-Garage-Sitzecke", W(6.9f, 1.6f, 3.0f), W(2.8f, .7f, 6.4f), 66);
        yield return Shot("D10-Garage-von-vorn", W(7.7f, 1.7f, -6.5f), W(7.7f, 1.2f, 3));
        yield return Shot("D11-Wohnhof-Luftbild", W(-2, 24, -24), W(-2, 0, 4), 55);
        yield return Shot("D18-Hof-Sitzplatz", W(-11.2f, 1.65f, -1.2f), W(-5, 1.1f, 5), 66);
        yield return Shot("D19-Hof-Boden-nah", W(-3.2f, 1.6f, -.8f), W(-1.5f, 0, 2.4f), 62);
        yield return Shot("D12-Gartenschlauch-Poolseite", W(-.2f, 1.5f, 7.4f), W(2.4f, 1.0f, 6.6f), 62);
        Lighting("nacht"); yield return new WaitForSecondsRealtime(3f);
        // 13.12.2026: Nachtlicht (NeonVillaNachtlicht) aus = alter Stand, an = neu.
        var nacht = T("NeonVillaNachtlicht");
        foreach (bool off in new[] { true, false })
        {
            nacht.GetField("Disabled", Any).SetValue(null, off); string v = off ? "-alt" : "-neu";
            yield return Shot("D13-innen-Nacht" + v, W(-3.3f, 1.62f, 9.0f), W(-8.8f, 1.0f, 10.0f), 70, 3f);
            yield return Shot("D14-Garage-Nacht" + v, W(7.6f, 1.65f, .9f), W(7.6f, 1.0f, 7.6f), 70, 3f);
            yield return Shot("D15-Bett-Nacht" + v, W(-6.6f, 1.62f, 9.0f), W(-2.3f, .9f, 10.8f), 70, 3f);
            yield return Shot("D16-Garage-Werkbank-Nacht" + v, W(8.3f, 1.6f, 3.2f), W(12.6f, 1.0f, 5.0f), 66, 3f);
            yield return Shot("D17-Deck-Nacht" + v, W(-4f, 1.62f, 6.4f), W(1.5f, 1.0f, 3.0f), 62, 3f);
            if (!off) yield return Shot("D18-Hof-Sitzplatz-Nacht", W(-11.2f, 1.65f, -1.2f), W(-5, 1.1f, 5), 66, 3f);
        }
        Lighting("tag");
        Log("fertig"); Application.Quit(0);
    }
    // Fussweg Wohnwagen -> Garage: Kapsel (r .3, 1.8 m) entlang der Strecke, jedes Hindernis wird gemeldet.
    void Sweep()
    {
        Vector3[] path = { W(-4f, .1f, 8.85f), W(-4f, .1f, 7.2f), W(-3.6f, .1f, 4.4f), W(-2.6f, .1f, 2.6f), W(1.2f, .1f, 2.4f),
                           W(3.6f, .1f, 2.4f), W(7.6f, .1f, 2.6f), W(7.6f, .1f, 6.3f), W(11.3f, .1f, 6.0f) };
        int blocked = 0;
        for (int i = 0; i + 1 < path.Length; i++)
        {
            Vector3 a = path[i] + Vector3.up * .45f, b = path[i] + Vector3.up * 1.55f, d = path[i + 1] - path[i];
            foreach (var hit in Physics.CapsuleCastAll(a, b, .3f, d.normalized, d.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || hit.collider.attachedRigidbody != null && hit.collider.attachedRigidbody.isKinematic == false) continue;
                if (hit.collider.GetType().Name == "TerrainCollider" || hit.normal.y > .7f) continue;
                blocked++;
                Log("Weg " + i + " blockiert: " + hit.collider.name + " bei " + hit.point.ToString("F2") + " lokal " + ((Vector3)Call(T("NeonFontanellesHouse"), "Local", hit.point)).ToString("F2") + " Typ " + hit.collider.GetType().Name + (hit.collider is BoxCollider bc ? " Mitte " + bc.center.ToString("F2") + " Groesse " + bc.size.ToString("F2") : ""));
            }
        }
        Log("Fussweg geprueft, Hindernisse " + blocked);
    }
}
