// Villen-Einrichtung (Claude, 04.12.2026): Bestandsaufnahme und Fotos von Sa Cala und Villa Stadtblick.
// Laeuft nur in einer isolierten Spielerkopie (villa_probe.sh: eigener Produktname = eigener Spielstand-Ordner
// und Registry-Schluessel), wenn NEON_VILLA_FOTO einen Ausgabeordner nennt. Keine -neon- Schalter, damit der
// Entwicklermodus verfuegbar bleibt; die Bildrate begrenzt die Sonde selbst auf 60.
// Hauptmenue -> Entwicklermodus (Villen mit Flotte) -> Sa Cala + Villa Stadtblick:
//   - <Villa>-inventur.tsv: jeder Renderer, Kollider und jedes Licht im Wohnteil, Grenzen im Villa-Koordinatensystem
//   - Grundriss-Foto von oben (Decken und Dach kurz ausgeblendet), Raumfotos tags und nachts
// Die Kamera wird nur fuer das Bild versetzt (LateUpdate + beginCameraRendering); Spielfigur und Auto bleiben stehen.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

[DefaultExecutionOrder(32000)]
public sealed class VillaEinrichtungProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static string output;
    static bool overrideOn; static Vector3 camPos; static Quaternion camRot = Quaternion.identity; static float camFov = 62f;
    static float camNear = -1f, savedNear = -1f;
    Assembly game; Component car, walker, transition;

    public static void Install()
    {
        output = Environment.GetEnvironmentVariable("NEON_VILLA_FOTO");
        if (string.IsNullOrEmpty(output)) return;
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
        var go = new GameObject("VillaEinrichtungProbe"); DontDestroyOnLoad(go); go.AddComponent<VillaEinrichtungProbe>();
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
        camNear = near; camPos = from;
        Vector3 dir = to - from;
        camRot = Mathf.Abs(dir.normalized.y) > .99f ? Quaternion.LookRotation(dir, Vector3.forward) : Quaternion.LookRotation(dir, Vector3.up);
        camFov = fov; overrideOn = true;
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
        if (phase == "tag") Call(lighting, "SetNight", false); else Call(lighting, "SetNight", true);
        Log("Licht " + phase);
    }
    void FindCar()
    {
        car = (Component)FindAnyObjectByType(T("PrototypeCarController"));
        if (car == null) return;
        walker = car.GetComponent(T("GarageFirstPerson")); transition = car.GetComponent(T("VillaGarageTransition"));
    }
    bool Loading => (bool)Get(T("NeonWorldLoading"), "IsLoading");

    IEnumerator Start()
    {
        game = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
        Log("start");
        var menuType = T("NeonPauseMenu");
        Func<Component> menu = () => (Component)FindAnyObjectByType(menuType);
        // Startfilm und Titelbild ("ENTER druecken") ueberspringen, wie die Fotoprobe des Intros.
        var intro = T("NeonStartIntro");
        try { intro.GetField("Disabled", Any).SetValue(null, true); } catch (Exception) { }
        yield return Wait(() =>
        {
            if (intro != null && (bool)Get(intro, "OnTitle")) Call(intro, "Complete");
            return menu() != null && (bool)Get(menu(), "MainMenuOpen") && !Loading;
        }, 300f, "Hauptmenue");
        yield return new WaitForSecondsRealtime(3f);
        var items = (string[])Get(menuType, "MainItems");
        Log("Hauptmenue: " + string.Join(" | ", items));
        int dev = Array.IndexOf(items, "Entwicklermodus");
        if (dev < 0) { Log("FAIL Entwicklermodus fehlt"); Application.Quit(2); yield break; }
        Call(menu(), "Activate", dev);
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
        overrideOn = false;
        Log("COMPLETE"); yield return new WaitForSecondsRealtime(1f); Application.Quit(0);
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

    // ---------------------------------------------------------------- Bestandsaufnahme
    static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    static string Path3(Transform t)
    {
        var parts = new List<string>();
        for (var p = t; p != null && parts.Count < 7; p = p.parent) parts.Add(p.name.Replace('\t', ' ').Replace('/', '|'));
        parts.Reverse(); return string.Join("/", parts);
    }
    static void LocalBounds(Bounds world, Func<Vector3, Vector3> toLocal, out Vector3 lo, out Vector3 hi)
    {
        lo = Vector3.positiveInfinity; hi = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) == 0 ? world.min.x : world.max.x, (i & 2) == 0 ? world.min.y : world.max.y, (i & 4) == 0 ? world.min.z : world.max.z);
            var l = toLocal(c); lo = Vector3.Min(lo, l); hi = Vector3.Max(hi, l);
        }
    }
    // Alles, dessen Grenzen den Wohnteil beruehren (Villa-Koordinaten): x/z-Rechteck und ab floorY - .4 aufwaerts.
    void Inventory(string villa, Func<Vector3, Vector3> toLocal, float floorY, Rect area, List<Renderer> upper, float top = 12f)
    {
        var sb = new StringBuilder("kind\tpath\tactive\tminx\tminy\tminz\tmaxx\tmaxy\tmaxz\ttris\tinfo\n");
        bool Inside(Vector3 lo, Vector3 hi) => hi.y > floorY - .4f && lo.y < floorY + top && hi.x > area.xMin && lo.x < area.xMax && hi.z > area.yMin && lo.z < area.yMax;
        int nr = 0, nc = 0, nl = 0;
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            LocalBounds(r.bounds, toLocal, out var lo, out var hi);
            if (!Inside(lo, hi)) continue;
            int tris = 0; var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) { var m = mf.sharedMesh; for (int s = 0; s < m.subMeshCount; s++) tris += (int)m.GetIndexCount(s) / 3; }
            else if (r is SkinnedMeshRenderer sk && sk.sharedMesh != null) tris = sk.sharedMesh.triangles.Length / 3;
            string mats = string.Join(",", r.sharedMaterials.Where(m => m != null).Select(m => m.name.Replace('\t', ' ')));
            sb.Append("R\t").Append(Path3(r.transform)).Append('\t').Append(r.enabled && r.gameObject.activeInHierarchy ? 1 : 0)
              .Append('\t').Append(F(lo.x)).Append('\t').Append(F(lo.y)).Append('\t').Append(F(lo.z))
              .Append('\t').Append(F(hi.x)).Append('\t').Append(F(hi.y)).Append('\t').Append(F(hi.z))
              .Append('\t').Append(tris).Append('\t').Append(mats).Append('\n');
            nr++;
            if (upper != null && r.enabled && r.gameObject.activeInHierarchy && lo.y > floorY + 3.0f) upper.Add(r);
        }
        foreach (var c in FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            LocalBounds(c.bounds, toLocal, out var lo, out var hi);
            if (!Inside(lo, hi)) continue;
            sb.Append(c.isTrigger ? "T\t" : "C\t").Append(Path3(c.transform)).Append('\t').Append(c.enabled && c.gameObject.activeInHierarchy ? 1 : 0)
              .Append('\t').Append(F(lo.x)).Append('\t').Append(F(lo.y)).Append('\t').Append(F(lo.z))
              .Append('\t').Append(F(hi.x)).Append('\t').Append(F(hi.y)).Append('\t').Append(F(hi.z))
              .Append("\t0\t").Append(c.GetType().Name).Append('\n');
            nc++;
        }
        foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var p = toLocal(l.transform.position);
            if (!(p.y > floorY - .4f && p.y < floorY + top && p.x > area.xMin && p.x < area.xMax && p.z > area.yMin && p.z < area.yMax)) continue;
            sb.Append("L\t").Append(Path3(l.transform)).Append('\t').Append(l.enabled && l.gameObject.activeInHierarchy ? 1 : 0)
              .Append('\t').Append(F(p.x)).Append('\t').Append(F(p.y)).Append('\t').Append(F(p.z))
              .Append('\t').Append(F(p.x)).Append('\t').Append(F(p.y)).Append('\t').Append(F(p.z))
              .Append("\t0\t").Append(l.type).Append(" range ").Append(F(l.range)).Append(" int ").Append(F(l.intensity))
              .Append(" col ").Append(ColorUtility.ToHtmlStringRGB(l.color)).Append(" shadows ").Append(l.shadows).Append('\n');
            nl++;
        }
        File.WriteAllText(Path.Combine(output, villa + "-inventur.tsv"), sb.ToString(), new UTF8Encoding(false));
        Log(villa + " Inventur: Renderer " + nr + " Kollider " + nc + " Lichter " + nl);
    }
    IEnumerator FloorPlan(string name, Func<float, float, float, Vector3> P, float floorY, Rect area, List<Renderer> upper)
    {
        foreach (var r in upper) r.enabled = false;
        var c = area.center; float span = Mathf.Max(area.width, area.height);
        float height = span * .5f / Mathf.Tan(16f * Mathf.Deg2Rad) + 4f;
        yield return Shot(name, P(c.x, floorY + height, c.y), P(c.x, floorY, c.y + .001f), 32f, 3f);
        foreach (var r in upper) if (r != null) r.enabled = true;
    }

    IEnumerator GaragePlan(string name, Func<float, float, float, Vector3> P, Rect area, float cut)
    {
        var c = area.center; float span = Mathf.Max(area.width, area.height);
        float height = span * .5f / Mathf.Tan(16f * Mathf.Deg2Rad) + 4f;
        yield return Shot(name, P(c.x, height, c.y), P(c.x, 0f, c.y + .001f), 32f, 3f, height - cut);
    }
    IEnumerator Garage(string tag, string villa, Func<float, float, float, Vector3> P, Func<Vector3, Vector3> toLocal)
    {
        var area = Rect.MinMaxRect(-16.5f, -14.5f, 16.5f, 14.5f);
        Inventory(villa + "-garage", toLocal, 0f, area, null, 5.4f);
        yield return GaragePlan(tag + "20-" + villa + "-Garage-Plan", P, area, 4.9f);
        yield return Shot(tag + "21-" + villa + "-Garage-Tor", P(0, 2.2f, -12.8f), P(0, .8f, 8), 78);
        yield return Shot(tag + "22-" + villa + "-Garage-hinten-links", P(-14.8f, 3.3f, 12.8f), P(4, .3f, -6), 78);
        yield return Shot(tag + "23-" + villa + "-Garage-hinten-rechts", P(14.8f, 3.3f, 12.8f), P(-4, .3f, -6), 78);
        yield return Shot(tag + "24-" + villa + "-Garage-vorne-rechts", P(14.8f, 3.3f, -12.8f), P(-4, .3f, 6), 78);
        yield return Shot(tag + "25-" + villa + "-Garage-vorne-links", P(-14.8f, 3.3f, -12.8f), P(4, .3f, 6), 78);
    }

    Vector3 S(float x, float y, float z) => (Vector3)Call(T("VillaInteriorEnvironment"), "LocalToWorld", new Vector3(x, y, z));
    Vector3 M(float x, float y, float z) => (Vector3)Call(T("NeonMeditationVilla"), "Point", new Vector3(x, y, z));
    IEnumerator SaCala()
    {
        float h = 7.28f;
        Lighting("tag"); yield return new WaitForSecondsRealtime(2f);
        var upper = new List<Renderer>();
        var area = Rect.MinMaxRect(-24f, 12f, 26f, 52f);
        Inventory("SaCala", w => (Vector3)Call(T("VillaInteriorEnvironment"), "WorldToLocal", w), h, area, upper);
        yield return FloorPlan("A00-SaCala-Grundriss", S, h, area, upper);
        yield return Shot("A03-SaCala-Wohnen", S(-.8f, h + 1.7f, 21), S(-4, h + 1.2f, 28.3f));
        yield return Shot("A04-SaCala-Essbereich", S(0, h + 1.7f, 29), S(6.5f, h + 1.1f, 26.5f));
        yield return Shot("A05-SaCala-Kueche", S(10.6f, h + 1.7f, 25.3f), S(11.3f, h + 1.35f, 20.4f));
        yield return Shot("A06-SaCala-Bad", S(4.5f, h + 1.7f, 37), S(8.2f, h + 1.4f, 40.5f));
        yield return Shot("A07-SaCala-Schlafzimmer", S(-4.5f, h + 1.7f, 36.5f), S(-8, h + .6f, 39.5f));
        yield return Shot("A08-SaCala-Balkon-Ausblick", S(19.2f, h + 1.68f, 27.2f), S(55, h + 7, 12), 62);
        yield return Shot("A13-SaCala-Wohnen-Gegenblick", S(-4, h + 1.7f, 28.3f), S(6, h + 1.0f, 19f), 70);
        yield return Shot("A14-SaCala-Fensterlounge", S(-4.5f, h + 1.7f, 20.5f), S(-9.3f, h + .6f, 15.2f), 70);
        yield return Shot("A15-SaCala-Sideboard", S(5.2f, h + 1.7f, 27.6f), S(8, h + 1.0f, 31.5f), 66);
        yield return Shot("A16-SaCala-Balkonlounge", S(17.2f, h + 1.7f, 25.2f), S(17.2f, h + .5f, 30.6f), 70);
        // 13.12.2026: neue Einrichtung
        yield return Shot("C01-SaCala-Bad-Spa", S(8.5f, h + 1.7f, 38.5f), S(4.6f, h + .5f, 33.3f), 70);
        yield return Shot("C02-SaCala-Bad-Korb", S(5.5f, h + 1.7f, 35.5f), S(10.6f, h + 1.0f, 40.8f), 70);
        yield return Shot("C03-SaCala-Bad-Westwand", S(8f, h + 1.7f, 37f), S(2.1f, h + 1.4f, 39.7f), 66);
        yield return Shot("C04-SaCala-Schreibplatz", S(-5.5f, h + 1.7f, 37.5f), S(-2.3f, h + 1.1f, 39.9f), 66);
        yield return Shot("C05-SaCala-Bild-Westwand", S(-6f, h + 1.7f, 36f), S(-11.8f, h + 1.7f, 37.3f), 66);
        yield return Shot("C06-SaCala-Sofakonsole", S(-7.7f, h + 1.7f, 31.2f), S(-7.7f, h + .8f, 27.6f), 70);
        yield return Garage("A", "SaCala", (x, y, z) => S(x, y, z), w => (Vector3)Call(T("VillaInteriorEnvironment"), "WorldToLocal", w));
        yield return Shot("C10-SaCala-Werkstatt", S(-11.2f, 2.0f, 5.8f), S(-15.3f, .9f, 10.6f), 72);
        yield return Shot("C11-SaCala-Garage-Suedost", S(10.3f, 2.0f, -9.2f), S(15.2f, .5f, -12.8f), 72);
        Lighting("nacht"); yield return new WaitForSecondsRealtime(3f);
        yield return Shot("A12-SaCala-Wohnen-Nacht", S(-.8f, h + 1.7f, 21), S(-4, h + 1.2f, 28.3f), 62, 3f);
        yield return Shot("C08-SaCala-Bad-Nacht", S(8.5f, h + 1.7f, 38.5f), S(4.6f, h + .5f, 33.3f), 70, 3f);
        Lighting("tag");
    }
    IEnumerator Stadtblick()
    {
        float h = 5.6f;
        Lighting("tag"); yield return new WaitForSecondsRealtime(2f);
        var upper = new List<Renderer>();
        var area = Rect.MinMaxRect(-24f, 10f, 26f, 50f);
        Inventory("Stadtblick", w => (Vector3)Call(T("NeonMeditationVilla"), "Local", w), h, area, upper);
        yield return FloorPlan("B00-Stadtblick-Grundriss", M, h, area, upper);
        yield return Shot("B03-Stadtblick-Wohnen", M(-9.8f, h + 1.7f, 25.1f), M(4, h + 1.8f, 30.8f));
        yield return Shot("B04-Stadtblick-Aquarium", M(-5.6f, h + 1.68f, 25.2f), M(0, h + 2.15f, 15.25f));
        yield return Shot("B05-Stadtblick-Kueche", M(5.1f, h + 1.7f, 25.6f), M(8.8f, h + 1.4f, 30.7f));
        yield return Shot("B06-Stadtblick-Panoramafenster", M(2, h + 1.7f, 23.5f), M(30, h + 1, 23.5f));
        yield return Shot("B07-Stadtblick-Bad", M(4.5f, h + 1.7f, 37), M(8.2f, h + 1.4f, 40.5f));
        yield return Shot("B08-Stadtblick-Schlafzimmer", M(-4.5f, h + 1.7f, 36.5f), M(-8, h + .6f, 39.5f));
        yield return Shot("B14-Stadtblick-Wohnen-Gegenblick", M(4, h + 1.7f, 30.8f), M(-9.8f, h + 1.0f, 22f), 70);
        yield return Shot("B15-Stadtblick-Ecksofa", M(7.6f, h + 1.7f, 22.3f), M(7.6f, h + .5f, 16f), 70);
        yield return Shot("B16-Stadtblick-Bibliothek", M(-3.8f, h + 1.7f, 20.5f), M(-6.6f, h + 1.0f, 14.5f), 70);
        yield return Shot("D01-Stadtblick-Bibliothek", M(-3.6f, h + 1.7f, 22f), M(-7f, h + .9f, 16.5f), 72);
        yield return Shot("D02-Stadtblick-Schreibtisch", M(-6.9f, h + 1.6f, 22.4f), M(-6.9f, h + .8f, 18.5f), 66);
        yield return Shot("D03-Stadtblick-Bad-Spa", M(8.5f, h + 1.7f, 38f), M(4.3f, h + .5f, 33.8f), 70);
        yield return Shot("D04-Stadtblick-Bad-Korb", M(4.5f, h + 1.7f, 36f), M(9f, h + 1f, 40.3f), 70);
        yield return Shot("D05-Stadtblick-Schreibplatz", M(-5f, h + 1.7f, 37f), M(-1.8f, h + 1.1f, 39.75f), 66);
        yield return Shot("D06-Stadtblick-Bild-Westwand", M(-6f, h + 1.7f, 36f), M(-11.85f, h + 1.7f, 36.95f), 66);
        yield return Garage("B", "Stadtblick", (x, y, z) => M(x, y, z), w => (Vector3)Call(T("NeonMeditationVilla"), "Local", w));
        yield return Shot("D10-Stadtblick-Werkstatt", M(9.3f, 2.0f, -8.3f), M(14f, .7f, -12.8f), 72);
        Lighting("nacht"); yield return new WaitForSecondsRealtime(3f);
        yield return Shot("B13-Stadtblick-Wohnen-Nacht", M(-9.8f, h + 1.7f, 25.1f), M(4, h + 1.8f, 30.8f), 62, 3f);
        yield return Shot("D08-Stadtblick-Bibliothek-Nacht", M(-3.6f, h + 1.7f, 22f), M(-7f, h + .9f, 16.5f), 72, 3f);
        Lighting("tag");
    }
}
