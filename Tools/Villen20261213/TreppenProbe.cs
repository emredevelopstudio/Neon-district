// Treppen-Laufprobe Sa Cala (Claude, 13.12.2026): Der Nutzer faellt beim Hochgehen von der Garage aus irgendwo durch.
// Laeuft nur in einer isolierten Spielerkopie (treppen_probe.sh), wenn NEON_VILLA_FOTO einen Ausgabeordner nennt.
// Entwicklermodus -> Sa Cala -> zu Fuss: die Spielfigur (CharacterController des Spiels, gleiche Schwerkraft wie
// GarageFirstPerson.MoveOnFoot) laeuft zwei Wege von der Garage nach oben und danach jede Kante von Podest,
// Laeufen, oberem Absatz, Steg und Bruecke nach aussen. Ergebnis: treppe.tsv (FALL = laenger als .45 s in der Luft
// und mehr als 1 m tiefer), dazu Fotos des Podests.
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
public sealed class TreppenProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    const float Walk = 3.2f;   // GarageFirstPerson.WalkSpeed
    static string output;
    static bool overrideOn; static Vector3 camPos; static Quaternion camRot = Quaternion.identity; static float camFov = 62f;
    Assembly game; Component car, gfp, transition;
    CharacterController cc; Transform body; float vv;
    readonly StringBuilder tsv = new StringBuilder("test\tstart\tende\tstartY\tminY\tluftzeit\tergebnis\n");
    int falls;

    public static void Install()
    {
        output = Environment.GetEnvironmentVariable("NEON_VILLA_FOTO");
        if (string.IsNullOrEmpty(output)) return;
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
        var go = new GameObject("TreppenProbe"); DontDestroyOnLoad(go); go.AddComponent<TreppenProbe>();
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
    static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Any).SetValue(owner, value);
    static object Call(object owner, string name, params object[] args)
    {
        var type = owner as Type ?? owner.GetType(); var target = owner is Type ? null : owner;
        var m = type.GetMethods(Any).First(x => x.Name == name && x.GetParameters().Length == args.Length);
        return m.Invoke(target, args);
    }
    void OnEnable() { RenderPipelineManager.beginCameraRendering += Before; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Before; }
    static void Apply(Camera cam) { cam.transform.SetPositionAndRotation(camPos, camRot); cam.fieldOfView = camFov; }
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
    IEnumerator Shot(string name, Vector3 from, Vector3 to, float fov = 70f)
    {
        camPos = from; camRot = Quaternion.LookRotation(to - from, Vector3.up); camFov = fov; overrideOn = true;
        yield return new WaitForSecondsRealtime(2.5f); yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
        yield return new WaitForSecondsRealtime(.4f);
        overrideOn = false;
        Log("Foto " + name);
    }
    Vector3 W(float x, float y, float z) => (Vector3)Call(T("VillaInteriorEnvironment"), "LocalToWorld", new Vector3(x, y, z));
    Vector3 L(Vector3 w) => (Vector3)Call(T("VillaInteriorEnvironment"), "WorldToLocal", w);
    static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    static string P(Vector3 l) => F(l.x) + " " + F(l.y) + " " + F(l.z);

    IEnumerator Start()
    {
        game = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
        Log("start");
        var menuType = T("NeonPauseMenu");
        Func<Component> menu = () => (Component)FindAnyObjectByType(menuType);
        var intro = T("NeonStartIntro");
        try { intro.GetField("Disabled", Any).SetValue(null, true); } catch (Exception) { }
        yield return Wait(() =>
        {
            if (intro != null && (bool)Get(intro, "OnTitle")) Call(intro, "Complete");
            return menu() != null && (bool)Get(menu(), "MainMenuOpen") && !(bool)Get(T("NeonWorldLoading"), "IsLoading");
        }, 300f, "Hauptmenue");
        yield return new WaitForSecondsRealtime(3f);
        var items = (string[])Get(menuType, "MainItems");
        int dev = Array.IndexOf(items, "Entwicklermodus");
        if (dev < 0) { Log("FAIL Entwicklermodus fehlt"); Application.Quit(2); yield break; }
        Call(menu(), "Activate", dev);
        yield return Wait(() =>
        {
            car = (Component)FindAnyObjectByType(T("PrototypeCarController"));
            gfp = car.GetComponent(T("GarageFirstPerson")); transition = car.GetComponent(T("VillaGarageTransition"));
            return (bool)Get(T("NeonDeveloperMode"), "Active") && (bool)Get(T("NeonSaveSystem"), "SessionRunning") &&
                   !(bool)Get(T("NeonWorldLoading"), "IsLoading") && transition != null && (bool)Get(transition, "InVilla");
        }, 400f, "Entwicklersitzung in einer Villa");
        yield return new WaitForSecondsRealtime(8f);
        if ((bool)Get(transition, "InMeditation"))
        {
            if ((bool)Get(gfp, "IsOnFoot")) Call(gfp, "EnterCar");
            yield return new WaitForSecondsRealtime(1.5f);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!(bool)Call(transition, "LeaveVilla") && Time.realtimeSinceStartup < deadline) yield return new WaitForSecondsRealtime(.2f);
            yield return new WaitForSecondsRealtime(1.5f);
            car.GetType().GetProperty("EngineRunning", Any).SetValue(car, true);
            bool ok = false; deadline = Time.realtimeSinceStartup + 10f;
            while (!ok && Time.realtimeSinceStartup < deadline) { ok = (bool)Call(transition, "EnterVilla"); if (!ok) yield return new WaitForSecondsRealtime(.3f); }
            Log("EnterVilla " + ok);
            yield return Wait(() => !(bool)Get(T("NeonWorldLoading"), "IsLoading"), 120f, "Weltteil geladen");
            yield return new WaitForSecondsRealtime(10f);
        }
        var lighting = (Component)FindAnyObjectByType(T("NeonCityLighting"));
        if (lighting != null) Call(lighting, "SetNight", false);
        if (!(bool)Get(gfp, "IsOnFoot")) Log("zu Fuss: " + Call(gfp, "TryStartInGarage"));
        yield return new WaitForSecondsRealtime(1f);
        var walkerGo = (GameObject)Get(gfp, "walker");
        if (walkerGo == null) { Log("FAIL keine Spielfigur"); Application.Quit(2); yield break; }
        body = walkerGo.transform; cc = walkerGo.GetComponent<CharacterController>();
        Set(gfp, "looking", false);   // GarageFirstPerson.Update bewegt die Figur dann nicht selbst
        Log("Figur radius " + cc.radius + " hoehe " + cc.height + " stepOffset " + cc.stepOffset + " slope " + cc.slopeLimit);

        // Fotos vom Podest auf halber Hoehe (3.64 m)
        yield return Shot("T01-Podest-Treppenauge", W(6.3f, 5.3f, 24.7f), W(6.3f, 1.0f, 21.8f));
        yield return Shot("T02-Podest-von-Westen", W(1.0f, 2.6f, 23.2f), W(6.3f, 3.4f, 24.3f));
        yield return Shot("T03-Podest-von-Osten", W(11.3f, 2.6f, 23.2f), W(6.3f, 3.4f, 24.3f));
        yield return Shot("T04-Treppe-von-der-Halle", W(-2.5f, 1.7f, 17.0f), W(6.0f, 2.2f, 23.5f));

        // Wege von der Garage nach oben
        yield return Route("Weg Garage-oben Kurve geschnitten", new Vector3(-8f, .1f, 12f), new[] {
            new Vector2(-8f, 15.5f), new Vector2(3.8f, 16.6f), new Vector2(4.8f, 17.3f), new Vector2(4.8f, 23.45f),
            new Vector2(7.95f, 23.75f), new Vector2(7.95f, 17.3f), new Vector2(5f, 16.9f), new Vector2(2f, 18.5f) });
        yield return Route("Weg Garage-oben sauber + Steg + Bruecke", new Vector3(-8f, .1f, 12f), new[] {
            new Vector2(-8f, 15.5f), new Vector2(3.8f, 16.6f), new Vector2(4.8f, 17.3f), new Vector2(4.8f, 24.3f),
            new Vector2(7.95f, 24.3f), new Vector2(7.95f, 17.3f), new Vector2(7.95f, 15f), new Vector2(7.95f, 12.6f),
            new Vector2(5.5f, 12f), new Vector2(3.15f, 11f), new Vector2(3.15f, -1f) });

        // Kanten nach aussen
        const float pod = 3.7f, top = 7.35f;
        yield return Edge("Garagentuer", new Vector3(-8f, .1f, 12.5f), new Vector2(0, 1), 1.2f);
        yield return Edge("Garagentuer rechts", new Vector3(-7.65f, .1f, 12.5f), new Vector2(0, 1), 1.2f);
        yield return Edge("Podest West z24.4", new Vector3(4.4f, pod, 24.4f), new Vector2(-1, 0));
        yield return Edge("Podest West z24.0", new Vector3(4.4f, pod, 24.0f), new Vector2(-1, 0));
        yield return Edge("Podest Ost z24.5", new Vector3(8.4f, pod, 24.5f), new Vector2(1, 0));
        yield return Edge("Podest Ost z24.1", new Vector3(8.4f, pod, 24.1f), new Vector2(1, 0));
        yield return Edge("Podest hinten", new Vector3(6.3f, pod, 24.5f), new Vector2(0, 1));
        for (float x = 5.4f; x < 7.35f; x += .2f)
            yield return Edge("Podest Treppenauge x" + F(x), new Vector3(x, pod, 24.4f), new Vector2(0, -1));
        yield return Edge("Unterer Lauf West", new Vector3(4.8f, 1.95f, 20.8f), new Vector2(-1, 0));
        yield return Edge("Unterer Lauf Ost", new Vector3(4.8f, 1.95f, 20.8f), new Vector2(1, 0));
        yield return Edge("Oberer Lauf West", new Vector3(7.95f, 5.75f, 20.8f), new Vector2(-1, 0));
        yield return Edge("Oberer Lauf Ost", new Vector3(7.95f, 5.75f, 20.8f), new Vector2(1, 0));
        yield return Edge("Oberer Absatz Ost", new Vector3(5.5f, top, 17.2f), new Vector2(1, 0), 1.2f);
        yield return Edge("Oberer Absatz Sued", new Vector3(5.5f, top, 16.9f), new Vector2(0, -1));
        yield return Edge("Steg West", new Vector3(7.95f, top, 15f), new Vector2(-1, 0));
        yield return Edge("Steg Ost", new Vector3(7.95f, top, 15f), new Vector2(1, 0));
        yield return Edge("Ausgang Ost", new Vector3(7.95f, top, 12.75f), new Vector2(1, 0));
        yield return Edge("Ausgang Sued", new Vector3(7.95f, top, 12.75f), new Vector2(0, -1));
        yield return Edge("Querdeck Nord", new Vector3(5.5f, top, 12f), new Vector2(0, 1));
        yield return Edge("Querdeck Sued", new Vector3(5.5f, top, 12f), new Vector2(0, -1));
        yield return Edge("Bruecke West", new Vector3(3.15f, top, 5f), new Vector2(-1, 0));
        yield return Edge("Bruecke Ost", new Vector3(3.15f, top, 5f), new Vector2(1, 0));
        yield return Edge("Bruecke Ende", new Vector3(3.15f, top, -1.4f), new Vector2(0, -1), 1.2f);

        File.WriteAllText(Path.Combine(output, "treppe.tsv"), tsv.ToString(), new UTF8Encoding(false));
        Log("FAELLE " + falls);
        Log("COMPLETE"); yield return new WaitForSecondsRealtime(1f); Application.Quit(0);
    }

    void Place(Vector3 local, Vector2 heading)
    {
        cc.enabled = false;
        body.SetPositionAndRotation(W(local.x, local.y, local.z), Quaternion.LookRotation(Flat(local, heading)));
        cc.enabled = true; vv = 0f;
    }
    Vector3 Flat(Vector3 local, Vector2 d)
    {
        var a = W(local.x, local.y, local.z); var b = W(local.x + d.x, local.y, local.z + d.y);
        return Vector3.ProjectOnPlane(b - a, Vector3.up).normalized;
    }
    // GarageFirstPerson.MoveOnFoot ohne Eingabe-Glaettung: gleiche Schwerkraft, gleicher Kollider
    void Step(Vector3 planar)
    {
        float dt = Time.deltaTime;
        if (cc.isGrounded && vv < 0f) vv = -2f;
        vv += Physics.gravity.y * dt;
        cc.Move((planar + Vector3.up * vv) * dt);
    }
    sealed class Track { public float startY, minY = float.MaxValue, air, maxAir; public bool fell; public Vector3 fallAt; }
    void Observe(Track t)
    {
        var l = L(body.position);
        t.minY = Mathf.Min(t.minY, l.y);
        t.air = cc.isGrounded ? 0f : t.air + Time.deltaTime;
        t.maxAir = Mathf.Max(t.maxAir, t.air);
        if (!t.fell && t.air > .45f && l.y < t.startY - 1f) { t.fell = true; t.fallAt = l; }
    }
    void Report(string name, Vector3 start, Track t)
    {
        var end = L(body.position);
        string result = t.fell ? "FALL bei " + P(t.fallAt) : "ok";
        if (t.fell) falls++;
        tsv.Append(name).Append('\t').Append(P(start)).Append('\t').Append(P(end)).Append('\t').Append(F(t.startY))
           .Append('\t').Append(F(t.minY)).Append('\t').Append(F(t.maxAir)).Append('\t').Append(result).Append('\n');
        Log(name + ": " + result + " (Ende " + P(end) + ")");
    }
    IEnumerator Settle(Track t)
    {
        for (int i = 0; i < 20; i++) { Step(Vector3.zero); yield return null; }
        t.startY = L(body.position).y;
        if (!cc.isGrounded) Log("  kein Boden unter dem Start");
    }
    IEnumerator Edge(string name, Vector3 start, Vector2 dir, float seconds = .9f)
    {
        Place(start, dir);
        var t = new Track(); yield return Settle(t);
        var planar = Flat(start, dir) * Walk;
        for (float s = 0; s < seconds; s += Time.deltaTime) { Step(planar); Observe(t); yield return null; }
        for (float s = 0; s < .8f; s += Time.deltaTime) { Step(Vector3.zero); Observe(t); yield return null; }
        Report(name, start, t);
    }
    IEnumerator Route(string name, Vector3 start, Vector2[] points)
    {
        Place(start, points[0] - new Vector2(start.x, start.z));
        var t = new Track(); yield return Settle(t);
        float high = t.startY;
        foreach (var p in points)
        {
            float deadline = Time.time + 9f;
            while (Time.time < deadline)
            {
                var l = L(body.position);
                var d = new Vector2(p.x - l.x, p.y - l.z);
                if (d.magnitude < .25f) break;
                var planar = Flat(l, d.normalized);
                body.rotation = Quaternion.LookRotation(planar);
                Step(planar * Walk);
                high = Mathf.Max(high, l.y);
                t.startY = high;   // Sturz = mehr als 1 m unter dem hoechsten Punkt bisher
                Observe(t);
                if (t.fell) break;
                yield return null;
            }
            Log("  " + name + " Punkt " + F(p.x) + " " + F(p.y) + " -> " + P(L(body.position)));
            if (t.fell) break;
        }
        for (float s = 0; s < .8f; s += Time.deltaTime) { Step(Vector3.zero); Observe(t); yield return null; }
        Report(name, start, t);
    }
}
