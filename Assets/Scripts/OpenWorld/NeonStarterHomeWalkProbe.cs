#if UNITY_EDITOR || NEON_CAREER_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using A = NeonInputBindings.Action;

internal static class NeonStarterHomeWalkProbe
{
    static readonly Vector3 Yard = new Vector3(-4, .07f, 3);
    static readonly Vector3 Door = new Vector3(-4, .07f, 7.85f);
    static readonly Vector3 Room = new Vector3(-4, .08f, 9.6f);
    static readonly Vector3 Garage = new Vector3(-2, .1f, -3);
    const string SecondCar = "bmw_m4_f82";
    static double Now => Time.realtimeSinceStartupAsDouble;
    static Vector3 At(Vector3 p) => NeonFontanellesHouse.Point(p);
    internal static void Check(bool valid, string label)
    {
        if (!valid) throw new InvalidOperationException(label);
        Debug.Log("WOHNWAGEN PASS · " + label);
    }
    internal static IEnumerator Wait(Func<bool> ready, double seconds, string label)
    {
        double end = Now + seconds;
        while (!ready())
        {
            if (Now >= end || NeonWorldLoading.Error != null)
                throw new TimeoutException(label + " · " + NeonWorldLoading.Error);
            yield return null;
        }
    }
    static bool Ready()
    {
        var walker = UnityEngine.Object.FindFirstObjectByType<GarageFirstPerson>();
        return walker && walker.IsOnFoot && walker.PlayerTransform && NeonSaveSystem.SessionRunning &&
            NeonWorldLoading.Succeeded && !NeonWorldLoading.IsLoading && !NeonSaveSystem.PositionRestoreActive &&
            !NeonPauseMenu.IsPaused && walker.GetComponent<VillaGarageTransition>().InFontanelles;
    }
    internal static IEnumerator Run()
    {
        Check(NeonCareerTestFiles.Isolated, "Eigener Testspielstand für den neuen Haushalt");
        yield return Wait(Ready, 410, "Neuen Haushalt regulär starten");
        var garage = NeonSaveSystem.LocalGarage;
        Check(garage && garage.Credits == 6000 && garage.OwnedVehicleIds.SequenceEqual(new[] {"bmw"}) &&
            NeonVillaGarageStorage.UsesStarterCaravan, "Neukarriere besitzt den Wohnwagen, den ersten BMW und 6.000 Credits");
        var walker = UnityEngine.Object.FindFirstObjectByType<GarageFirstPerson>();
        var villa = walker.GetComponent<VillaGarageTransition>();
        var house = UnityEngine.Object.FindFirstObjectByType<NeonFontanellesHouse>();
        Check(house && house.IsCaravan && house.ParkingPlaces.Length == 2 && NeonFirstDrive.Active == null &&
            Flat(walker.PlayerTransform.position, NeonFontanellesHouse.CaravanInside) < .5f,
            "Der Spieler startet zu Fuß im Wohnwagen, vor dem Hof mit zwei physischen Stellplätzen");
        var levels = house.GetComponent<LODGroup>().GetLODs();
        var materials = levels[0].renderers.SelectMany(r => r.sharedMaterials).Distinct().ToArray();
        var printed = materials.FirstOrDefault(m => m && m.name == "Reiseandenken");
        Check(levels.Length >= 2 && materials.All(m => m && m.shader && m.shader.isSupported &&
            m.shader.name != "Hidden/InternalErrorShader") && printed && printed.HasProperty("_BaseMap") &&
            printed.GetTexture("_BaseMap"), $"Zwei Detailstufen, Drucktextur und {materials.Length} unterstützte Materialien am realen Wohnhof");
        foreach (var bay in house.ParkingPlaces)
            Check(Physics.RaycastAll(bay + Vector3.up * 2.15f, Vector3.up, 2f).Any(h => h.collider.transform.IsChildOf(house.transform)),
                "Überdachung über Stellplatz bei " + bay.ToString("F2"));
        using (var trace = new StreamWriter(Path.Combine(NeonCareerTestFiles.DirectoryPath, "Wohnweg.csv"), false))
        {
            trace.WriteLine("Weg;Zeit;WeltX;WeltY;WeltZ;SchrittMeter;AmBoden;TimeScale");
            NeonInputBindings.BeginValidationInput();
            try
            {
                if (NeonFontanellesHouse.Local(walker.PlayerTransform.position).z > Door.z)
                {
                    yield return Walk(walker, At(Door), "Wohnwagen verlassen", trace);
                    yield return Walk(walker, At(Yard), "Hof zur Garage", trace);
                }
                yield return Walk(walker, At(Garage), "Ausgangspunkt in der Garage", trace);
                yield return Photo("Wohnwagen-Garage.png", new Vector3(-1.2f,1.64f,-1.9f), new Vector3(7.7f,1.14f,4.8f));
                yield return Walk(walker, At(Yard), "Aus der Garage über den Hof", trace);
                yield return Photo("Wohnwagen-Hof.png", new Vector3(-12,2.3f,-6.6f), new Vector3(-1.5f,1.25f,7.6f));
                yield return Walk(walker, At(Door), "Außen vor der offenen Wohnwagentür", trace);
                yield return Photo("Wohnwagen-Aussen.png", new Vector3(-10.1f,1.7f,1.4f), new Vector3(-5.4f,1.31f,8.8f));
                yield return Walk(walker, At(Room), "Durch die Tür in den Wohnraum", trace);
                yield return Photo("Wohnwagen-Innen.png", new Vector3(-4.1f,1.58f,8.46f), new Vector3(-7.3f,1.04f,10.65f));
            }
            finally { NeonInputBindings.EndValidationInput(); }
        }
        var position = walker.PlayerTransform.position;
        Check(villa.TryCaptureInteriorState(out var pose) && pose.onFoot && pose.homeId == NeonFontanellesHouse.PropertyId &&
            Vector3.Distance(pose.playerPosition, position) < .15f, "Spielerposition im Wohnwagen ist als genauer Fußstand speicherbar");
        Check(NeonSaveSystem.Instance.TrySave(out string saved), "Manuell im Wohnwagen gespeichert · " + saved);
        Check(NeonSaveSystem.Instance.TryLoad(out string loaded), "Prüfsummengesicherten Spielstand geladen · " + loaded);
        NeonStartMenu.ContinueAfterReload = true;
        yield return SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
        yield return Wait(Ready, 410, "Nach Szenenwechsel im Wohnwagen erscheinen");
        walker = UnityEngine.Object.FindFirstObjectByType<GarageFirstPerson>();
        villa = walker.GetComponent<VillaGarageTransition>();
        Check(villa.InFontanelles && Vector3.Distance(walker.PlayerTransform.position, position) < .4f,
            $"Gleicher Innenraum nach erneutem Start · Abweichung {Vector3.Distance(walker.PlayerTransform.position, position):F2} m");
        yield return TwoBays(walker);
        yield return NeonStarterPropertyProbe.Buy(walker);
        var args = Environment.GetCommandLineArgs();
        int legacy = Array.IndexOf(args, "-starter-home-legacy");
        if (legacy >= 0)
        {
            if (legacy + 1 >= args.Length || !Path.IsPathFullyQualified(args[legacy + 1]))
                throw new ArgumentException("Absoluter Kapitel-2-Bestandsspielstand für -starter-home-legacy erforderlich");
            string isolated = Path.Combine(Application.temporaryCachePath, "CareerQA", Guid.NewGuid().ToString("N"), "legacy.json");
            Directory.CreateDirectory(Path.GetDirectoryName(isolated));
            File.Copy(args[legacy + 1], isolated, false);
            NeonCareerTestFiles.SavePath = isolated;
            Check(NeonSaveSystem.Instance.TryLoad(out var old), "Unveränderten Bestandsspielstand aus eigener Kopie geladen · " + old);
            NeonStartMenu.ContinueAfterReload = true;
            yield return SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
            yield return Wait(() => NeonSaveSystem.SessionRunning && NeonSaveSystem.LocalGarage && NeonWorldLoading.Succeeded &&
                !NeonWorldLoading.IsLoading && !NeonSaveSystem.PositionRestoreActive, 410, "Früheren Kapitel-2-Stand wiederherstellen");
            Check(!NeonVillaGarageStorage.UsesStarterCaravan && NeonMissionJournal.Find(NeonNightRun.MissionId)?.step == 5 &&
                NeonPlayerPropertyCatalog.Starter.Name == "Fontanelles House", "Bestandskarriere behält ursprüngliches Haus und Kapitel-2-Abschluss");
        }
    }
    static IEnumerator TwoBays(GarageFirstPerson walker)
    {
        var garage = NeonSaveSystem.LocalGarage;
        var house = UnityEngine.Object.FindFirstObjectByType<NeonFontanellesHouse>();
        var selection = walker.GetComponent<VillaVehicleSelection>();
        Check(garage.TryAddOwnedVehicle(SecondCar), "Isolierter Zweiwagen-Testbestand um den BMW M4 F82 ergänzt");
        var list = garage.OwnedVehicleIds;
        // This second-car fixture uses the same garage roster saved on a dealer delivery.
        // The starting inventory was verified separately before adding it.
        NeonVillaGarageStorage.Commit(NeonFontanellesHouse.PropertyId, new[] {"bmw", SecondCar}, list);
        selection.EnterInterior(garage, house.ParkingPlaces, house.ParkingRotations, list, NeonFontanellesHouse.PropertyId);
        Check(selection.ParkedCount == 1, "Ein ausgestellter Wagen steht neben dem aktiven Fahrgestell");
        for (int i = 0; i < 2; i++)
        {
            string id = i == 0 ? "bmw" : SecondCar;
            Check(selection.TrySelectFromTablet(id) && selection.ActiveVehicleId == id && selection.ParkedCount == 1 &&
                selection.TryGetActiveParkingPose(out var bay, out var heading) &&
                Flat(bay, house.ParkingPlaces[i]) < .12f && Quaternion.Angle(heading, house.ParkingRotations[i]) < 1f &&
                Vector3.Distance(walker.Car.GetComponent<Rigidbody>().position, bay) < .2f,
                "Stellplatz " + (i + 1) + " hat ein auswählbares Serienfahrzeug bei richtigem Standort und Winkel · " + id);
            yield return null;
        }
        Check(selection.TrySelectFromTablet("bmw"), "Ersten BMW wieder auf seinem Stammplatz ausgewählt");
    }
    static IEnumerator Photo(string name, Vector3 eye, Vector3 target)
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-career-metrics-only") >= 0) yield break;
        var view = Camera.main;
        var frame = view.gameObject.AddComponent<NeonStarterHomePhoto>();
        var original = new Pose(view.transform.localPosition, view.transform.localRotation);
        float fov = view.fieldOfView;
        frame.Pose = new Pose(At(eye), Quaternion.LookRotation(At(target) - At(eye)));
        view.fieldOfView = 60;
        try
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            Check(Vector3.Distance(view.transform.position, frame.Pose.position) < .02f &&
                Quaternion.Angle(view.transform.rotation, frame.Pose.rotation) < .1f, "Echte Spielkamera am Fotostandort " + name);
            NeonCareerTestFiles.Capture(name);
            yield return null;
            yield return new WaitForEndOfFrame();
        }
        finally
        {
            frame.enabled = false;
            view.transform.SetLocalPositionAndRotation(original.position, original.rotation);
            view.fieldOfView = fov;
            UnityEngine.Object.Destroy(frame);
        }
    }
    internal static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x-b.x,a.z-b.z).magnitude;

    internal static IEnumerator Walk(GarageFirstPerson walker, Vector3 target, string leg, StreamWriter trace = null)
    {
        var foot = walker.PlayerTransform;
        var capsule = foot.GetComponent<CharacterController>();
        Check(walker.IsOnFoot && capsule && capsule.enabled, "Aktiver Fußgängercontroller · " + leg);
        Vector3 previous = foot.position;
        float distance = 0, largest = 0, best = Flat(previous, target);
        double until = Now + 12 + best, report = Now, lastMovement = Now;
        while (Flat(foot.position, target) > .21f)
        {
            if (!walker.IsOnFoot || !capsule.enabled || !Mathf.Approximately(Time.timeScale, 1) ||
                NeonWorldMap.TransitionActive || NeonSaveSystem.PositionRestoreActive)
                throw new InvalidOperationException("Fußweg unterbrochen · " + leg);
            Vector3 pos = foot.position;
            float step = Vector3.Distance(previous, pos);
            if (step > Mathf.Max(.23f, 3.8f * Time.deltaTime + .08f))
                throw new InvalidOperationException($"Positionssprung beim Gehen · {leg} · {step:F2} m");
            distance += step;
            largest = Mathf.Max(largest, step);
            previous = pos;
            float remaining = Flat(pos, target);
            if (remaining < best - .08f) { best = remaining; lastMovement = Now; }
            if (Now > until || Now - lastMovement > 4)
                throw new TimeoutException($"Fußweg blockiert · {leg} · Standort {pos:F2} · Ziel {target:F2} · Rest {remaining:F2} m");
            if (Now >= report)
            {
                trace?.WriteLine(FormattableString.Invariant($"{leg};{Now:F2};{pos.x:F3};{pos.y:F3};{pos.z:F3};{step:F3};{capsule.isGrounded};{Time.timeScale:F2}"));
                trace?.Flush();
                report = Now + .15;
            }
            Vector3 dir = foot.InverseTransformDirection(Vector3.ProjectOnPlane(target - pos, Vector3.up).normalized);
            var keys = new List<KeyCode>(2);
            if (Mathf.Abs(dir.x) > .38f) keys.Add(NeonInputBindings.Key(dir.x > 0 ? A.SteerRight : A.SteerLeft));
            if (Mathf.Abs(dir.z) > .38f) keys.Add(NeonInputBindings.Key(dir.z > 0 ? A.DriveForward : A.DriveReverse));
            NeonInputBindings.SetValidationKeys(keys.ToArray());
            yield return null;
        }
        NeonInputBindings.SetValidationKeys();
        yield return null; yield return null;
        Check(Flat(foot.position, target) < .5f && Mathf.Abs(foot.position.y - target.y) < .65f,
            $"{leg} erreicht · tatsächlich {distance:F2} m zu Fuß · größter Bildschritt {largest:F3} m");
    }
}

[DefaultExecutionOrder(32000)]
internal sealed class NeonStarterHomePhoto : MonoBehaviour
{
    internal Pose Pose { get; set; }
    void LateUpdate() => transform.SetPositionAndRotation(Pose.position, Pose.rotation);
}
#endif
