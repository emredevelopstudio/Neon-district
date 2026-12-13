using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Native Windows check of the garage showroom, started only with
//   -neon-fahrzeug-ui-qa <output folder>
// Any "-neon-" argument makes the run a diagnostic session (no game saves).
// The check never installs parts, buys/sells or changes ownership; the active
// vehicle selection is not changed (interior is tested on the active car).
[DefaultExecutionOrder(-10000)]
internal sealed class NeonGarageShowroomQa : MonoBehaviour
{
    private string output;
    private PrototypeCarController car;
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private GarageVehicleUI legacy;
    private NeonGarageShowroom showroom;
    private VillaGarageTransition villa;
    private Camera view;
    private int failures, checks;
    private readonly List<string> log = new List<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        int flag = Array.IndexOf(args, "-neon-fahrzeug-ui-qa");
        if (flag < 0 || flag + 1 >= args.Length || SceneManager.GetActiveScene().name != "NeonDistrictOpenWorld") return;
        var owner = new GameObject("Garage showroom QA").AddComponent<NeonGarageShowroomQa>();
        owner.output = Path.GetFullPath(args[flag + 1]);
    }

    private IEnumerator Start()
    {
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        Application.logMessageReceived += OnLog;
        IEnumerator run = Run();
        while (true)
        {
            object next;
            try
            {
                if (!run.MoveNext()) break;
                next = run.Current;
            }
            catch (Exception error)
            {
                Report("FAIL abort " + error);
                failures++;
                break;
            }
            yield return next;
        }
        Report(failures == 0 ? "PASS " + checks + " checks" : "FAIL " + failures + " of " + checks + " checks");
        File.WriteAllLines(Path.Combine(output, "Pruefung.txt"), log);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#else
        Application.Quit(failures == 0 ? 0 : 1);
#endif
    }

    private void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error)
            if (stack != null && (stack.Contains("NeonGarageShowroom") || stack.Contains("NeonVehicleSpecSheet") || stack.Contains("NeonShowroomPad")))
            { failures++; Report("FAIL runtime " + type + ": " + message + " @ " + stack.Split('\n')[0]); }
    }

    private IEnumerator Run()
    {
        // Reproduce the start-menu path: the world scene is loaded again
        // after start-up (new game / continue), and every garage system has
        // to be present on the reloaded car.
        DontDestroyOnLoad(gameObject);
        for (int i = 0; i < 45; i++) yield return null;
        double reloadDeadline = Time.realtimeSinceStartupAsDouble + 240;
        while (NeonWorldLoading.IsLoading && Time.realtimeSinceStartupAsDouble < reloadDeadline) yield return null;
        var reload = SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
        while (reload != null && !reload.isDone) yield return null;
        for (int i = 0; i < 60; i++) yield return null;
        var reloadedCar = FindFirstObjectByType<PrototypeCarController>();
        Check(reloadedCar != null && reloadedCar.GetComponent<NeonGarageShowroom>() != null && reloadedCar.GetComponent<GarageVehicleUI>() != null,
            "Nach Neuladen der Welt (Startmenue-Weg) ist das Garagenmenue installiert");
        for (int i = 0; i < 45; i++) yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun, "diagnostic run (no saves)");
        if (!Application.isEditor) Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        int quality = QualitySettings.names.Length - 1;
        QualitySettings.SetQualityLevel(quality, true);
        NeonGraphicsQuality.Apply(quality);
        for (int i = 0; i < 10; i++) yield return null;
        double deadline = Time.realtimeSinceStartupAsDouble + 240;
        while (NeonWorldLoading.IsLoading && Time.realtimeSinceStartupAsDouble < deadline) yield return null;

        car = FindFirstObjectByType<PrototypeCarController>();
        Require(car != null, "car");
        walker = car.GetComponent<GarageFirstPerson>();
        selection = car.GetComponent<VillaVehicleSelection>();
        legacy = car.GetComponent<GarageVehicleUI>();
        showroom = car.GetComponent<NeonGarageShowroom>();
        villa = car.GetComponent<VillaGarageTransition>();
        view = Camera.main;
        Require(walker != null && selection != null && legacy != null && showroom != null && villa != null && view != null, "garage components installed");
        Report("Aufloesung " + Screen.width + "x" + Screen.height + ", Profil " + QualitySettings.names[quality]);

        // A) Data of every built-in vehicle from its real configuration.
        var table = new List<string> { "id;Hersteller;Modell;Klasse;PS;Nm;kg;0-100 s;Vmax km/h;Brems g;Antrieb;Gaenge;Hubraum;Reifen vorn;Reifen hinten;Getriebe" };
        foreach (string id in GarageVehicleCollection.StandardFleetIds)
        {
            var snap = NeonVehicleSpecSheet.Read(id);
            bool sane = snap.Valid && snap.PowerPS > 150 && snap.PowerPS < 2000 && snap.MassKg > 900 && snap.MassKg < 2600 &&
                        snap.ZeroTo100 > 1.5f && snap.ZeroTo100 < 8f && snap.TopSpeedKmh > 180 && snap.TopSpeedKmh < 500 &&
                        snap.Gears >= 3 && snap.Gears <= 9 && NeonVehicleSpecSheet.HasSeries(id);
            Check(sane, "Daten " + id + (snap.Valid ? "" : " (" + snap.Error + ")"));
#if UNITY_EDITOR
            if (UnityEditor.SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                Check(snap.Valid && !snap.Tuned && snap.PI == snap.StockPI, "Serienzustand korrekt erkannt " + id + " (PI " + snap.PI + "/" + snap.StockPI + ", Teile " + snap.InstalledParts + ")");
#endif
            var s = snap.Series;
            table.Add(string.Join(";", id, s.Maker, s.Model, snap.ClassLabel, F(snap.PowerPS, "0"), F(snap.TorqueNm, "0"), F(snap.MassKg, "0"),
                F(snap.ZeroTo100, "0.00"), F(snap.TopSpeedKmh, "0"), F(snap.BrakingG, "0.00"), snap.Awd ? "AWD" : "RWD", snap.Gears.ToString(),
                s.DisplacementCc.ToString(), s.TyresFront ?? "k.A.", s.TyresRear ?? "k.A.", s.Gearbox ?? "k.A."));
            // The data path must react to installed parts: evaluate a
            // brake/weight build in memory (nothing is saved).
            if (snap.Valid)
            {
                var build = NeonVehiclePerformance.StockBuild(id);
                var stock = NeonVehiclePerformance.Evaluate(build);
                build.Brakes = 3; build.WeightReduction = 2;
                var tuned = NeonVehiclePerformance.Evaluate(build);
                Check(tuned.MassKg < stock.MassKg && tuned.BrakingG >= stock.BrakingG && tuned.PI >= stock.PI, "Tuning wirkt auf Werte " + id);
            }
        }
        File.WriteAllLines(Path.Combine(output, "Fahrzeugdaten.csv"), table);

#if UNITY_EDITOR
        // Isolated in-memory preferences start with the initial collection;
        // own the whole built-in fleet for this run only (nothing persists).
        if (UnityEditor.SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
        {
            var fleet = FindFirstObjectByType<GarageVehicleCollection>();
            if (fleet != null) foreach (string id in GarageVehicleCollection.StandardFleetIds) fleet.TryAddOwnedVehicle(id);
            Report("Isolierte Einstellungen: " + (fleet != null ? fleet.OwnedVehicleIds.Count : 0) + " Fahrzeuge im Besitz");
        }
#endif
        // B) Into the private garage.
        if (!(walker.IsOnFoot && selection.IsInside))
        {
            Require(villa.EnterVilla(), "Villa betreten");
            deadline = Time.realtimeSinceStartupAsDouble + 60;
            while (!(walker.IsOnFoot && selection.IsInside) && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
        }
        Require(walker.IsOnFoot && selection.IsInside, "zu Fuss in der Garage");
        for (int i = 0; i < 60; i++) yield return null;
        string active = selection.ActiveVehicleId;

        // C) Open through the existing GarageVehicleUI route.
        Require(StandBeside(car.transform), "Standplatz neben dem aktiven Fahrzeug");
        // Walking up to the car: menu and data appear without any key press,
        // the camera stays the walking camera and walking is not locked.
        Vector3 look = car.transform.position + Vector3.up * .2f;
        Vector3 flat = look - walker.PlayerTransform.position; flat.y = 0f;
        walker.PlayerTransform.rotation = Quaternion.LookRotation(flat);
        float until = Time.unscaledTime + 3f;
        while (!showroom.Proximity && Time.unscaledTime < until) yield return null;
        yield return Wait(.6f);
        Check(showroom.Proximity && showroom.VehicleId == active && !walker.VehicleMenuOpen && !showroom.IsOpen,
            "Menue erscheint beim Hinlaufen (Laufen frei) [nah=" + showroom.Proximity + " id=" + showroom.VehicleId + " aktiv=" + active +
            " offen=" + showroom.IsOpen + " gesperrt=" + walker.VehicleMenuOpen + "]");
        Check(NeonGarageShowroom.HidesGarageHud, "Lauf-Hinweise ausgeblendet, solange das Menue steht");
        yield return Capture("00-Hinlaufen-Menue");
        showroom.Activate(NeonGarageShowroom.Item.Data);
        yield return Wait(1.4f);
        Check(showroom.IsOpen && showroom.DetailPage && walker.VehicleMenuOpen, "Fahrzeugdaten aus dem Hinlauf-Menue");
        yield return Capture("00b-Hinlaufen-Fahrzeugdaten");
        showroom.Close();
        yield return Wait(1.2f);
        Check(!showroom.IsOpen && !showroom.Proximity && !walker.VehicleMenuOpen, "Zurueck: Menue bleibt aus, bis man sich abwendet");
        Check(!NeonGarageShowroom.HidesGarageHud, "Lauf-Hinweise nach dem Schliessen wieder da");
        walker.PlayerTransform.rotation = Quaternion.LookRotation(-flat);
        yield return Wait(1.2f);
        Vector3 walkerEye = view.transform.localPosition;
        float walkerFov = view.fieldOfView;
        Transform walkerParent = view.transform.parent;
        Check(legacy.TryOpenTarget(active), "GarageVehicleUI.TryOpenTarget");
        yield return null; yield return null;
        Check(showroom.IsOpen && !legacy.IsOpen && walker.VehicleMenuOpen && showroom.VehicleId == active, "Showroom uebernimmt das Menue");
        yield return Wait(1.4f);
        yield return Capture("01-Menue-Uebersicht");
        Check(DistanceToCar() > 2f && DistanceToCar() < 12f, "Kamera umkreist das Fahrzeug (" + F(DistanceToCar(), "0.0") + " m)");

        // D) Camera presets.
        var views = new[] { NeonGarageShowroomCamera.View.Front, NeonGarageShowroomCamera.View.Side, NeonGarageShowroomCamera.View.Rear, NeonGarageShowroomCamera.View.ThreeQuarter };
        int n = 2;
        foreach (var v in views)
        {
            showroom.SetView(v);
            yield return Wait(1.6f);
            Check(showroom.Rig.CurrentView == v && DistanceToCar() > 1.1f, "Ansicht " + v);
            Check(!Physics.CheckSphere(view.transform.position, .08f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || InsideCarOnly(),
                "Kamera nicht in Wand/Fahrzeug (" + v + ")");
            yield return Capture((n++).ToString("00") + "-Ansicht-" + v);
        }
        // Orbit and zoom input path.
        float before = Yaw();
        showroom.Rig.Orbit(60f, 4f); showroom.Rig.Zoom(.85f);
        yield return Wait(1f);
        Check(Mathf.Abs(Mathf.DeltaAngle(before, Yaw())) > 20f, "Drehen per Eingabe");

        // E) Interior of the active car.
        if (showroom.IsAvailable(NeonGarageShowroom.Item.Interior, out string why))
        {
            showroom.Activate(NeonGarageShowroom.Item.Interior);
            yield return Wait(1.8f);
            Check(showroom.Rig.CurrentView == NeonGarageShowroomCamera.View.Interior && DistanceToCar() < 1.6f, "Innenraumkamera");
            yield return Capture((n++).ToString("00") + "-Innenraum");
            showroom.SetView(NeonGarageShowroomCamera.View.ThreeQuarter);
            yield return Wait(1.2f);
        }
        else Report("INFO Innenraum fuer " + active + ": " + why);

        // F) Data page and comparison.
        showroom.Activate(NeonGarageShowroom.Item.Data);
        yield return Wait(.9f);
        Check(showroom.DetailPage, "Fahrzeugdaten-Seite");
        yield return Capture((n++).ToString("00") + "-Fahrzeugdaten");
        showroom.Activate(NeonGarageShowroom.Item.Data);
        if (showroom.IsAvailable(NeonGarageShowroom.Item.Compare, out _))
        {
            showroom.Activate(NeonGarageShowroom.Item.Compare);
            yield return Wait(.9f);
            Check(showroom.Comparing && showroom.CompareId != null && showroom.CompareId != active, "Vergleich");
            yield return Capture((n++).ToString("00") + "-Vergleich");
            showroom.Activate(NeonGarageShowroom.Item.Compare);
            Check(showroom.Comparing && showroom.CompareId != null, "Vergleichsfahrzeug wechseln");
            showroom.Activate(NeonGarageShowroom.Item.Data); // leaves comparison
            showroom.Activate(NeonGarageShowroom.Item.Data);
        }
        showroom.Activate(NeonGarageShowroom.Item.BodyMenu);
        yield return Wait(.6f);
        Check(showroom.Submenu == 1, "Untermenue Karosserie");
        yield return Capture((n++).ToString("00") + "-Untermenue-Karosserie");
        showroom.Activate(NeonGarageShowroom.Item.Back);
        Check(showroom.Submenu == 0 && showroom.IsOpen, "Untermenue zurueck");
        Check(!showroom.IsAvailable(NeonGarageShowroom.Item.TuningShop, out string tuningReason) && !string.IsNullOrEmpty(tuningReason),
            "Tuning in der Garage ehrlich als nicht verfuegbar markiert");

        // G) Walk up to every car in this garage: the menu block appears for
        //    exactly that car, without any vehicle switching.
        if (showroom.IsOpen) { showroom.Close(); yield return Wait(1f); }
        var present = new List<string>(showroom.PresentVehicles);
        Report("Fahrzeuge in der Garage: " + string.Join(", ", present));
        int seen = 0;
        foreach (string id in present)
        {
            Transform target = id == selection.ActiveVehicleId ? car.transform : GameObject.Find("Villa parked - " + id)?.transform;
            if (target == null || !StandBesideVehicle(target, id)) { Check(false, "Standplatz an " + id); continue; }
            float limit = Time.unscaledTime + 3f;
            while (!(showroom.Proximity && showroom.VehicleId == id) && Time.unscaledTime < limit) yield return null;
            yield return Wait(.5f);
            bool ok = showroom.Proximity && showroom.VehicleId == id && !walker.VehicleMenuOpen;
            Check(ok, "Hinlaufen zu " + id + ": Menueblock erscheint");
            var snap = showroom.Data(id, true);
            Check(snap != null && snap.Valid, "Daten angezeigt fuer " + id);
            if (ok) seen++;
            yield return Capture((n++).ToString("00") + "-Hinlaufen-" + id);
        }
        Check(seen == present.Count, "alle " + present.Count + " Garagenfahrzeuge per Hinlaufen (" + seen + ")");
        Check(selection.ActiveVehicleId == active, "aktives Fahrzeug unveraendert");

        // H) Sale dialog (opened and closed, no transaction).
        if (showroom.IsAvailable(NeonGarageShowroom.Item.Sell, out _) && showroom.VehicleId != active)
        {
            var dialog = car.GetComponent<NeonDestinationDialog>();
            showroom.Activate(NeonGarageShowroom.Item.Sell);
            yield return null;
            Check(dialog != null && dialog.CurrentPage == NeonDestinationDialog.Page.Sale, "Verkaufsdialog ueber bestehende Aktion");
            yield return Capture((n++).ToString("00") + "-Verkaufsdialog");
            if (dialog != null) dialog.Close();
            for (int i = 0; i < 5; i++) yield return null;
            Check(!showroom.IsOpen, "Showroom bleibt waehrend Dialog geschlossen");
        }
        else if (showroom.IsOpen) showroom.Close();
        yield return Wait(1f);

        // I) Close: camera and walking state restored.
        if (showroom.IsOpen) { showroom.Close(); yield return Wait(1f); }
        Check(!showroom.IsOpen && !walker.VehicleMenuOpen, "Menue geschlossen, Gehen freigegeben");
        Check(view.transform.parent == walkerParent && (view.transform.localPosition - walkerEye).sqrMagnitude < 1e-6f &&
              Mathf.Abs(view.fieldOfView - walkerFov) < .01f, "Kamera exakt zurueckgegeben");

        // J) Enter the active car through the menu (existing action).
        Require(StandBeside(car.transform), "zurueck zum aktiven Fahrzeug");
        Check(legacy.TryOpenTarget(active), "Menue erneut oeffnen");
        yield return null; yield return null;
        yield return Wait(.8f);
        showroom.Activate(NeonGarageShowroom.Item.Enter);
        for (int i = 0; i < 10; i++) yield return null;
        Check(!walker.IsOnFoot && !showroom.IsOpen && !legacy.IsOpen, "Einsteigen ueber Menue");
        yield return Wait(1f);
        yield return Capture((n++).ToString("00") + "-Eingestiegen");
    }

    private bool StandBesideVehicle(Transform target, string id)
    {
        foreach (var offset in new[] { new Vector3(-2.3f, 0, 0), new Vector3(2.3f, 0, 0), new Vector3(0, 0, 3.0f), new Vector3(0, 0, -3.0f), new Vector3(-2.1f, 0, 1.2f), new Vector3(2.1f, 0, 1.2f) })
        {
            Vector3 p = target.position + target.rotation * offset;
            p.y = walker.PlayerTransform.position.y;
            Vector3 look = target.position - p; look.y = 0;
            if (walker.TryTransferFoot(p, Quaternion.LookRotation(look)) && selection.IsVehicleReachable(id)) return true;
        }
        return false;
    }

    private bool StandBeside(Transform target)
    {
        if (selection.IsVehicleReachable(selection.ActiveVehicleId) && target == car.transform) return true;
        foreach (var offset in new[] { new Vector3(-2f, 0, 0), new Vector3(2f, 0, 0), new Vector3(0, 0, 2.75f), new Vector3(0, 0, -2.75f) })
        {
            Vector3 p = target.position + target.rotation * offset;
            p.y = walker.PlayerTransform.position.y;
            Vector3 look = target.position - p; look.y = 0;
            if (walker.TryTransferFoot(p, Quaternion.LookRotation(look)) && selection.IsVehicleReachable(selection.ActiveVehicleId)) return true;
        }
        return false;
    }

    private float DistanceToCar()
    {
        string id = showroom.VehicleId;
        Transform t = id == selection.ActiveVehicleId ? car.transform : GameObject.Find("Villa parked - " + id)?.transform;
        return t == null ? -1f : Vector3.Distance(view.transform.position, t.position + Vector3.up * .3f);
    }

    private bool InsideCarOnly()
    {
        foreach (var c in Physics.OverlapSphere(view.transform.position, .08f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!c.transform.IsChildOf(car.transform) && !c.name.StartsWith("Villa parked", StringComparison.Ordinal)) return false;
        return true;
    }

    private float Yaw() => view.transform.eulerAngles.y;

    private static IEnumerator Wait(float seconds)
    {
        float end = Time.unscaledTime + seconds;
        while (Time.unscaledTime < end) yield return null;
    }

    private IEnumerator Capture(string name)
    {
        yield return new WaitForEndOfFrame();
        Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
        if (frame != null)
        {
            File.WriteAllBytes(Path.Combine(output, name + ".jpg"), frame.EncodeToJPG(94));
            Report("Bild " + name + " " + frame.width + "x" + frame.height);
            Destroy(frame);
        }
        else { failures++; Report("FAIL Bild " + name); }
    }

    private void Check(bool ok, string what)
    {
        checks++;
        if (!ok) failures++;
        Report((ok ? "OK   " : "FAIL ") + what);
    }

    private static void Require(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Voraussetzung fehlt: " + what);
    }

    private void Report(string line)
    {
        Debug.Log("NEON FAHRZEUG-UI QA " + line);
        log.Add(line);
    }

    private static string F(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
}
