#if UNITY_EDITOR || NEON_CAREER_QA
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using A = NeonInputBindings.Action;

internal static partial class NeonEastGateProbe
{
    static NeonMissionJournal.Entry SideC => NeonMissionJournal.Find(NeonSceneAwakens.SideCMissionId);

    internal static IEnumerator RunSideC(NeonPauseMenu menu = null)
    {
        if (menu == null)
            yield return NeonStarterHomeWalkProbe.Wait(() => (menu = UnityEngine.Object.FindFirstObjectByType<NeonPauseMenu>()) != null &&
                menu.MainMenuOpen && NeonStartupFlow.MenuCanStart, 410, "Isoliertes Hauptmenü für Seite C");
        string[] args = Environment.GetCommandLineArgs();
        int option = Array.IndexOf(args, "-side-c-fixture");
        if (!NeonCareerTestFiles.Isolated || option < 0 || option + 1 >= args.Length ||
            !Path.IsPathFullyQualified(args[option + 1]) || NeonSaveSystem.Instance.HasValidSave)
            throw new InvalidOperationException("Seite C benötigt einen isolierten Seite-B-Spielstand.");
        bool keepPrivate = Array.IndexOf(args, "-east-gate-keep-private") >= 0;
        string savePath = NeonCareerTestFiles.SavePath;
        Directory.CreateDirectory(Path.GetDirectoryName(savePath));
        File.Copy(args[option + 1], savePath, false);
        Check(NeonSaveSystem.Instance.HasValidSave, "Seite-C-Vorbereitung lädt gültigen Seite-B-Stand");
        menu.SendMessage("RefreshSavePreview");
        menu.SendMessage("LoadGarageSave");
        yield return NeonStarterHomeWalkProbe.Wait(Ready, 410, "Anschlussstand am Midnight Yard laden");
        Check(Entry?.step == 2 && SideC == null && !Story.Tracking, "Entscheidung aus Seite B steht regulär offen");

        NeonInputBindings.BeginValidationInput();
        try
        {
            yield return Press(A.Story);
            var walker = Story.GetComponent<GarageFirstPerson>();
            yield return LeaveCar(walker);
            if (keepPrivate) yield return WalkToTape(walker);
            else
            {
                yield return NeonStarterHomeWalkProbe.Walk(walker, new Vector3(1625f, .03f, -1963.7f), "Seite B · Zum anderen Stellplatz");
                yield return NeonStarterHomeWalkProbe.Walk(walker, NeonSceneAwakens.MiraAtGleis + Vector3.forward * 1.05f, "Seite B · Mit Mira sprechen");
            }
            yield return Press(A.Story);
            Check(Entry?.step == 3 && Entry.choice == (keepPrivate ? 2 : 1) && SideC == null,
                "Seite B über reguläre Interaktion entschieden");
        }
        finally { NeonInputBindings.EndValidationInput(); }
        yield return Reload("Abschluss von Seite B vor der Probefahrt regulär laden");
        string companion = keepPrivate ? "Niko" : "Mira";
        Check(NeonSceneAwakens.SideCCompanion == companion, "Seite B legt den Begleiter fest · " + companion);

        if (!keepPrivate) yield return PhotoPair("Gleis7-Sued", new Vector3(1629, 2.65f, -1976.5f), new Vector3(1616, 1.42f, -1967.8f));
        var car = Story.GetComponent<PrototypeCarController>();
        NeonInputBindings.BeginValidationInput();
        try
        {
            yield return Press(A.Story);
            Check(Story.Tracking && SideC?.step == 1 && Story.Convoy != null && Story.Convoy.Length > 1100,
                "Route über den vorhandenen, gerichteten Straßenweg zum Osttor · " + Story.Convoy?.Length.ToString("F1") + " m");
            string model = keepPrivate ? NeonDistrict.LivingCity.CityTrafficVehicleCatalog.NikoSkyline : "traffic_vw_polo";
            yield return NeonStarterHomeWalkProbe.Wait(() => Story.LeaderVisible && Story.LeaderVehicle.name.Contains(model),
                35, "Fahrzeugmodell des Begleiters · " + model);
            using (var driver = new NeonChapterThreeRoadDriver(car))
            {
                yield return driver.Follow(Story, 0, float.PositiveInfinity);
                yield return driver.Stop();
                Check(SideC.step == 2 && driver.PlayerMetres(0) > 1100 && driver.LeaderMetres(0) > 1100 && driver.InViewSeconds(0) > 35 && !driver.TouchedParkedCar,
                    $"Seite C vollständig gefahren · BMW {driver.PlayerMetres(0):F1} m · {companion} {driver.LeaderMetres(0):F1} m · {driver.InViewSeconds(0):F1} s im Bild");
            }
            Check(NeonStarterHomeWalkProbe.Flat(car.transform.position, NeonSceneAwakens.SideCParking) < 23,
                "Spieler am echten Händler-Vorplatz angekommen");
            var walker = car.GetComponent<GarageFirstPerson>();
            yield return LeaveCar(walker);
            yield return NeonStarterHomeWalkProbe.Walk(walker, NeonDestinations.EastGate.At(16.5f, 49, .03f), "Zu Fuß zur Schichtablage");
            yield return NeonStarterHomeWalkProbe.Walk(walker, NeonSceneAwakens.SideCLog + Vector3.back * 1.2f, "Osttor · Schichtbuch");
            yield return Press(A.Story);
            if (keepPrivate)
            {
                yield return NeonStarterHomeWalkProbe.Walk(walker, NeonDestinations.EastGate.At(14.7f, 49.7f, .03f), "Osttor · Um die Sitzbank herum");
                yield return NeonStarterHomeWalkProbe.Walk(walker, new Vector3(2748.75f,.03f,-2951f), "Südlich um den Polo");
                yield return NeonStarterHomeWalkProbe.Walk(walker, new Vector3(2748.7f,.03f,-2947.7f), "Osttor · Mira bei der Ablage");
            }
            yield return Press(A.Story);
            Check(SideC.step == 3 && SideC.choice == (keepPrivate ? 2 : 1) && !Map.MissionWaypoint,
                "Seite C mit Wahl für den weiteren Osttor-Kontakt abgeschlossen");
        }
        finally { NeonInputBindings.EndValidationInput(); }
        if (!keepPrivate) yield return PhotoPair("Osttor", NeonDestinations.EastGate.At(11, 42, 3.1f), NeonDestinations.EastGate.At(24, 52.5f, 2f));
        Check(NeonSaveSystem.Instance.TryLoad(out var message), "Osttor-Spielstand regulär geladen · " + message);
        Check(SideC?.step == 3 && SideC.choice == (keepPrivate ? 2 : 1) && Entry.choice == (keepPrivate ? 2 : 1),
            "Seite B und beide Entscheidungen nach dem Laden im Fahrtenbuch erhalten");
        File.Copy(savePath, Path.Combine(NeonCareerTestFiles.DirectoryPath, "Osttor-Abschluss.json"), true);
        Debug.Log("SEITE C GESAMT PASS " + companion);
    }

    static IEnumerator PhotoPair(string name, Vector3 from, Vector3 to)
    {
        var city = UnityEngine.Object.FindFirstObjectByType<NeonCityLighting>();
        var view = Camera.main;
        Check(city && view, "Spielkamera und Tag/Nacht-Beleuchtung · " + name);
        var initial = new Pose(view.transform.position, view.transform.rotation);
        var frame = view.gameObject.AddComponent<NeonStarterHomePhoto>();
        frame.Pose = new Pose(from, Quaternion.LookRotation(to - from));
        bool night = city.IsNight;
        try
        {
            foreach (bool dark in new[] { false, true })
            {
                city.SetNight(dark);
                yield return new WaitForSecondsRealtime(1.0f);
                yield return new WaitForEndOfFrame();
                NeonCareerTestFiles.Capture(name + (dark ? "-Nacht.png" : "-Tag.png"));
                yield return new WaitForSecondsRealtime(.3f);
            }
        }
        finally
        {
            city.SetNight(night);
            frame.enabled = false;
            view.transform.SetPositionAndRotation(initial.position, initial.rotation);
            UnityEngine.Object.Destroy(frame);
        }
    }
}
#endif
