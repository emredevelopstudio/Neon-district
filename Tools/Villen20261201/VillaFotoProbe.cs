// Villen-Fototour (Claude, 01.12.2026; Besitzer: "schau dir die zwei Villen und den Wohnwagen an").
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
public sealed class VillaFotoProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static string output, mode;
    static bool overrideOn; static Vector3 camPos; static Quaternion camRot = Quaternion.identity; static float camFov = 62f;
    Assembly game; Component car, walker, transition; Rigidbody body;

    public static void Install()
    {
        output = Environment.GetEnvironmentVariable("NEON_VILLA_FOTO");
        if (string.IsNullOrEmpty(output)) return;
        mode = Environment.GetEnvironmentVariable("NEON_VILLA_FOTO_MODE") ?? "dev";
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        var go = new GameObject("VillaFotoProbe"); DontDestroyOnLoad(go); go.AddComponent<VillaFotoProbe>();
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
    IEnumerator Shot(string name, Vector3 from, Vector3 to, float fov = 62f, float settle = 2.5f)
    {
        camPos = from; camRot = Quaternion.LookRotation(to - from, Vector3.up); camFov = fov; overrideOn = true;
        yield return new WaitForSecondsRealtime(settle); yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
        yield return new WaitForSecondsRealtime(.4f);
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
        yield return Wait(() => menu() != null && (bool)Get(menu(), "MainMenuOpen") && !Loading, 300f, "Hauptmenue");
        yield return new WaitForSecondsRealtime(3f);
        if (mode == "karriere") yield return Career(menu());
        else yield return Developer(menu());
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
        var house = (Component)FindAnyObjectByType(T("NeonFontanellesHouse"));
        if (house == null || !(bool)Get(house, "IsCaravan"))
        {
            // Wie der Neustart im Hauptmenue: Auto zum Wohnhof, Gebiet laden, Wohnwagen beziehen.
            if ((bool)Get(walker, "IsOnFoot")) { Call(walker, "EnterCar"); yield return new WaitForSecondsRealtime(1.5f); }
            Vector3 arrival = (Vector3)Get(T("NeonFirstDrive"), "FreshArrival");
            float yaw = (float)Get(T("NeonFirstDrive"), "FreshYaw");
            var restore = gameObject.AddComponent(T("NeonSavedPositionRestore"));
            yield return (IEnumerator)Call(restore, "Restore", arrival, Quaternion.Euler(0, yaw, 0), 60f);
            Log("Umsetzen zum Wohnhof " + Get(restore, "Succeeded"));
            Call(restore, "RestoreInterpolation"); Destroy(restore);
            yield return (IEnumerator)Call(T("NeonWorldLoading"), "Prepare", arrival, 400f);
            yield return Wait(() => { var h2 = (Component)FindAnyObjectByType(T("NeonFontanellesHouse")); return h2 != null && (bool)Get(h2, "IsCaravan"); }, 60f, "Wohnhof gestreamt");
        }
        bool inside = false; float deadline = Time.realtimeSinceStartup + 15f;
        while (!inside && Time.realtimeSinceStartup < deadline)
        {
            inside = (bool)Get(transition, "InFontanelles") || (bool)Call(transition, "EnterFontanelles", true);
            if (!inside) yield return new WaitForSecondsRealtime(.4f);
        }
        Log("Im Wohnhof " + inside);
        yield return new WaitForSecondsRealtime(6f);
        Lighting("tag"); yield return new WaitForSecondsRealtime(2f);
        yield return Shot("C01-Wohnhof-Ankunft-Strasse", W(-20, 1.7f, -27), W(-4, 1.4f, 6), 62);
        yield return Shot("C02-Wohnhof-Luftbild", W(-33, 17, -21), W(-2, 1, 5), 55);
        yield return Shot("C03-Wohnhof-Luftbild-hinten", W(10, 19, 30), W(-4, 0, 1), 55);
        yield return Shot("C04-Wohnwagen-aussen", W(-5.6f, 1.6f, .8f), W(-5.6f, 1.3f, 9.5f));
        yield return Shot("C05-Wohnwagen-innen-West", W(-3.2f, 1.62f, 9.7f), W(-8.5f, 1.1f, 9.9f), 70);
        yield return Shot("C06-Wohnwagen-innen-Ost", W(-6.4f, 1.62f, 9.7f), W(-1.9f, 1.1f, 10.3f), 70);
        yield return Shot("C07-Wohnhof-Pool-Sitzgruppe", W(-13, 1.7f, .8f), W(-2, .6f, 6));
        yield return Shot("C08-Remise-von-vorn", W(7.7f, 1.7f, -6.5f), W(7.7f, 1.2f, 3));
        yield return Shot("C09-Remise-innen", W(11.9f, 1.65f, 6.9f), W(4, .9f, 2), 70);
        Lighting("nacht"); yield return new WaitForSecondsRealtime(3f);
        yield return Shot("C10-Wohnhof-Luftbild-Nacht", W(-33, 17, -21), W(-2, 1, 5), 55, 3.5f);
        yield return Shot("C11-Wohnhof-Pool-Nacht", W(-13, 1.7f, .8f), W(-2, .6f, 6), 62, 3f);
        yield return Shot("C12-Wohnwagen-innen-Nacht", W(-3.2f, 1.62f, 9.7f), W(-8.5f, 1.1f, 9.9f), 70, 3f);
        Lighting("tag");
    }
}
