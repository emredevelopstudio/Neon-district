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
public sealed class NachtlichtProbe : MonoBehaviour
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
        var go = new GameObject("NachtlichtProbe"); DontDestroyOnLoad(go); go.AddComponent<NachtlichtProbe>();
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

    // Nachtlicht 13.12.2026: dieselben Ansichten mit dem alten Licht (aus) und Varianten des neuen Villen-Nachtlichts.
    struct Variant { public string name; public bool off; public float gain, blue, moon, work; }
    static readonly Variant[] Variants = {
        new Variant { name = "0alt", off = true },
        new Variant { name = "1werk", gain = 1.1f, blue = .22f, moon = .5f, work = 1.25f },
        new Variant { name = "2werkhell", gain = 1.1f, blue = .22f, moon = .5f, work = 1.6f },
    };
    void Use(Variant v)
    {
        var t = T("NeonVillaNachtlicht");
        t.GetField("Disabled", Any).SetValue(null, v.off);
        if (v.off) return;
        t.GetField("WarmGain", Any).SetValue(null, v.gain);
        t.GetField("WindowBlue", Any).SetValue(null, v.blue);
        t.GetField("MoonInside", Any).SetValue(null, v.moon);
        t.GetField("WorkGain", Any).SetValue(null, v.work);
    }
    IEnumerator Views(string villa, (string name, Vector3 from, Vector3 to, float fov)[] views)
    {
        Lighting("nacht"); yield return new WaitForSecondsRealtime(3f);
        foreach (var v in Variants)
        {
            Use(v);
            foreach (var view in views) yield return Shot("N-" + villa + "-" + view.name + "-" + v.name, view.from, view.to, view.fov, 2.2f);
        }
        Use(Variants[1]);
        Lighting("tag"); yield return new WaitForSecondsRealtime(3f);
        foreach (var view in views)
            if (view.name == "Wohnen" || view.name == "Garage") yield return Shot("N-" + villa + "-" + view.name + "-tag", view.from, view.to, view.fov, 2.2f);
    }
    IEnumerator SaCala()
    {
        float h = 7.28f;
        yield return Views("SaCala", new[] {
            ("Wohnen", S(-.8f, h + 1.7f, 21), S(-4, h + 1.2f, 28.3f), 62f),
            ("Essen", S(-4, h + 1.7f, 28.3f), S(6, h + 1.0f, 19f), 70f),
            ("Bad", S(8.5f, h + 1.7f, 38.5f), S(4.6f, h + .5f, 33.3f), 70f),
            ("Schlafzimmer", S(-4.5f, h + 1.7f, 36.5f), S(-8, h + .6f, 39.5f), 62f),
            ("Treppenhalle", S(-2.5f, 1.7f, 17.0f), S(6.0f, 2.2f, 23.5f), 70f),
            ("Garage", S(0, 2.2f, -12.8f), S(0, .8f, 8), 78f),
            ("Balkon-aussen", S(17.2f, h + 1.7f, 25.2f), S(17.2f, h + .5f, 30.6f), 70f) });
    }
    IEnumerator Stadtblick()
    {
        float h = 5.6f;
        yield return Views("Stadtblick", new[] {
            ("Wohnen", M(-9.8f, h + 1.7f, 25.1f), M(4, h + 1.8f, 30.8f), 62f),
            ("Panoramafenster", M(2, h + 1.7f, 23.5f), M(30, h + 1, 23.5f), 62f),
            ("Bibliothek", M(-3.6f, h + 1.7f, 22f), M(-7f, h + .9f, 16.5f), 72f),
            ("Bad", M(8.5f, h + 1.7f, 38f), M(4.3f, h + .5f, 33.8f), 70f),
            ("Schlafzimmer", M(-4.5f, h + 1.7f, 36.5f), M(-8, h + .6f, 39.5f), 62f),
            ("Garage", M(0, 2.2f, -12.8f), M(0, .8f, 8), 78f) });
    }
}
