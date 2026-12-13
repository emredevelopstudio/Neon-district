#if UNITY_EDITOR || NEON_CAREER_QA
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEngine;
using UnityEngine.SceneManagement;
using A = NeonInputBindings.Action;

internal static class NeonChapterThreeDriveProbe
{
    static readonly string[] Missions = { "scene-place", "scene-traces", "scene-respect" };
    static NeonSceneAwakens Story => UnityEngine.Object.FindFirstObjectByType<NeonSceneAwakens>();
    static double Now => Time.realtimeSinceStartupAsDouble;

    internal static IEnumerator Play(NeonPauseMenu menu)
    {
        if (!NeonCareerTestFiles.Isolated || NeonSaveSystem.IsDiagnosticRun || NeonSaveSystem.Instance.HasValidSave)
            throw new InvalidOperationException("Kapiteltest benötigt einen leeren isolierten Speicherpfad");
        string[] args = Environment.GetCommandLineArgs();
        int option = Array.IndexOf(args, "-chapter3-fixture");
        if (option < 0 || option + 1 >= args.Length || !Path.IsPathFullyQualified(args[option + 1]))
            throw new ArgumentException("-chapter3-fixture benötigt einen absoluten Pfad zu einem Kapitel-2-Anschlussstand am Midnight Yard");
        string path = NeonCareerTestFiles.SavePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.Copy(args[option + 1], path, false);
        Check(NeonSaveSystem.Instance.HasValidSave, "Alten Testspielstand über dieselbe Speicherprüfung wie im Hauptmenü verifiziert");
        var oldScene = SceneManager.GetActiveScene();
        menu.SendMessage("RefreshSavePreview");
        menu.SendMessage("LoadGarageSave");
        yield return Wait(() => SceneManager.GetActiveScene() != oldScene && Ready(), 410, "Spielstand am Midnight Yard laden");
        var prior = NeonMissionJournal.Find(NeonNightRun.MissionId);
        Check(prior != null && prior.step == 5 && (prior.choice == 1 || prior.choice == 2),
            "Kapitel 2 vollständig im geladenen Spielstand; Einladung " + (prior?.choice == 1 ? "Leyla" : "Martin"));
        int decision = prior.choice;
        var car = UnityEngine.Object.FindFirstObjectByType<PrototypeCarController>();
        var walker = car.GetComponent<GarageFirstPerson>();
        var body = car.GetComponent<Rigidbody>();
        var chapter = Story;
        var map = UnityEngine.Object.FindFirstObjectByType<NeonWorldMap>();
        var lighting = UnityEngine.Object.FindFirstObjectByType<NeonCityLighting>();
        if (Array.IndexOf(args, "-chapter3-reload-only") >= 0)
        {
            yield return ResumeMiddle(car, chapter, map);
            yield break;
        }
        Check(chapter.Mission == 1 && chapter.Step == 0 && !chapter.Tracking,
            "Drei neue Missionen sind freiwillig und der Kapitel-2-Stand enthält keinen Kapitel-3-Fortschritt");
        Check(FlatDistance(body.position, NeonSceneAwakens.MeetingBay) < 45,
            "Der geprüfte Anschlussstand liegt im echten Treff und wird regulär geladen");
        NeonInputBindings.BeginValidationInput();
        try
        {
            if (walker.IsOnFoot) yield return Press(A.Interact);
            Check(!walker.IsOnFoot && car.enabled && car.EngineRunning, "BMW über reguläre Fahrzeugsteuerung bereit");
            var motion = car.gameObject.AddComponent<NeonTerraceMotionProbe>();
            using (var driver = new NeonChapterThreeRoadDriver(car))
            {
                if (FlatDistance(body.position, NeonSceneAwakens.MeetingBay) > 19)
                    yield return driver.ApproachMeet(NeonSceneAwakens.MeetingBay);
                yield return driver.Stop();
                if (lighting.IsNight) lighting.SetNight(false);
                yield return Photo("Gleis7-Tag.png", lighting, false);
                lighting.SetNight(true);
                yield return Photo("Gleis7-Abendtreff.png", lighting, true);
                for (int mission = 1; mission <= 3; mission++)
                {
                    Check(chapter.Mission == mission && chapter.Step == 0, "Beginn von " + Missions[mission - 1]);
                    driver.BeginHandover(mission);
                    if (FlatDistance(body.position, chapter.StartBay) > 21)
                    {
                        yield return driver.ApproachMeet(chapter.StartBay, mission);
                        yield return driver.Stop();
                    }
                    if (mission == 3 && decision == 2)
                    {
                        var lamps = car.GetComponent<NeonVehicleLightingSystem>();
                        NeonInputBindings.SetValidationKeys();
                        yield return Wait(() => lamps != null && !lamps.BrakeLightsOn, 7, "Martins Bremslichtprobe · Bremse lösen");
                        yield return null; yield return null;
                        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(A.Handbrake));
                        yield return Wait(() => lamps.BrakeLightsOn && chapter.BrakeCheckPassed, 7, "Martins quittierte Bremslichtprobe");
                        Check(car.DriverBrakeLightInput, "Pedalsignal, tatsächliche Bremsleuchte und Martins Rückmeldung stimmen überein");
                    }
                    yield return Press(A.Story);
                    yield return Wait(() => chapter.Tracking && chapter.Step == 1 && chapter.Convoy != null,
                        20, "Einladung und Abfahrt " + mission);
                    var id = Missions[mission - 1];
                    float sectionLength = chapter.Convoy.Length;
                    yield return Wait(() => chapter.LeaderVisible && chapter.LeaderVehicle, 20, "NPC-Fahrzeug " + mission);
                    if (mission == 2)
                    {
                        // Stop normally in the middle of the second drive. Replacing the GPS
                        // destination uses the exact same production event as the map UI.
                        yield return driver.Follow(chapter, mission, Mathf.Min(sectionLength * .38f, 85));
                        yield return driver.Stop();
                        var personal = new Vector2(NeonSceneAwakens.MeetingBay.x, NeonSceneAwakens.MeetingBay.z);
                        map.SetWaypoint(personal);
                        yield return Wait(() => !chapter.Tracking && map.HasWaypoint && !map.MissionWaypoint, 8,
                            "Eigenes GPS-Ziel unterbricht die Mission");
                        var checkpoint = NeonMissionJournal.Find(id);
                        Check(checkpoint != null && checkpoint.step == 1 && checkpoint.metres > 0, "Konvoimeter beim Unterbrechen gespeichert");
                        Check(NeonSaveSystem.Instance.TrySave(out var message), "Im stehenden Fahrzeug speichern · " + message);
                        VerifyDisk(id, 1, checkpoint.metres);
                        File.Copy(path, Path.Combine(NeonCareerTestFiles.DirectoryPath, "Kapitel3-Zwischenstand.json"), false);
                        yield return Press(A.Story);
                        yield return Wait(() => chapter.Tracking && chapter.Convoy != null && chapter.Step == 1, 15, "Konvoi fortsetzen");
                        Check(chapter.Convoy.Distance >= checkpoint.metres - 1, "Fortsetzung am gespeicherten Konvoimeter");
                    }
                    yield return driver.Follow(chapter, mission, float.PositiveInfinity);
                    yield return driver.Stop();
                    yield return Wait(() => chapter.Step == 2, 18, "Begegnung am Ende von " + id);
                    VerifyParkingSurface(chapter.LeaderVehicle, mission);
                    if (mission > 1) Check(!driver.TouchedParkedCar, "Abfahrt am vorherigen Begleitwagen ohne Karosseriekontakt · M" + mission);
                    yield return Photo(id + ".png", lighting, lighting.IsNight);
                    yield return Press(A.Story);
                    if (mission == 2)
                    {
                        yield return Wait(() => chapter.EvidenceWalked > 3 && !chapter.EvidenceOpened, 22, "Niko geht vom R34 zum Meldekasten");
                        VerifyDisk(id, 2, 0);
                        map.SetWaypoint(new Vector2(NeonSceneAwakens.MeetingBay.x, NeonSceneAwakens.MeetingBay.z));
                        yield return Wait(() => !chapter.Tracking && map.HasWaypoint && !map.MissionWaypoint, 8, "Freiwillige Unterbrechung am Meldekasten");
                        Check(chapter.Step == 2 && !chapter.EvidenceOpened, "Hinweis bleibt bei unterbrochenem Fußweg offen");
                        yield return Press(A.Story);
                    }
                    yield return Wait(() => NeonMissionJournal.Find(id)?.step == 3, 35, "Abschluss " + id);
                    if (mission == 2)
                    {
                        Check(chapter.EvidenceWalked > 8 && chapter.EvidenceOpened,
                            $"Niko erreicht den Meldekasten nach {chapter.EvidenceWalked:F1} m zu Fuß und öffnet die Klappe");
                        yield return Photo("Meldeposten-geoeffnet.png", lighting, lighting.IsNight);
                    }
                    VerifyDisk(id, 3, 0);
                    Debug.Log($"CHAPTER3 LEG PASS {id} · GPS {sectionLength:F1} m · Echtfahrt Spieler {driver.PlayerMetres(mission):F1} m · sichtbarer Begleiter {driver.LeaderMetres(mission):F1} m · im Bild während der Fahrt {driver.InViewSeconds(mission):F1} s");
                    Check(driver.PlayerMetres(mission) >= sectionLength * .75f && driver.LeaderMetres(mission) >= sectionLength * .75f,
                        "Spieler und sichtbares NPC-Fahrzeug über die gesamte Etappe beobachtet");
                    Check(driver.InViewSeconds(mission) > 1, "Vorausfahrendes Modell im Sichtfeld der Spielkamera beobachtet");
                }
                Check(motion.LargestStep < 1.5f, $"Durchgehende Physik der drei Missionen · größter fester Schritt {motion.LargestStep:F3} m");
            }
            Check(chapter.Mission == 4 && !chapter.Tracking, "Alle drei Missionen abgeschlossen · freie Fahrt");
            Check(NeonSaveSystem.Instance.TrySave(out var saved), "Finalen Stand in der offenen Welt gespeichert · " + saved);
            Check(NeonSaveSystem.Instance.TryLoad(out var loaded), "Gespeicherten Abschluss über Prüfsumme geladen · " + loaded);
            NeonStartMenu.ContinueAfterReload = true;
            yield return SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
            yield return Wait(Ready, 410, "Abschluss nach Szenenneustart");
            Check(Story.Mission == 4 && !Story.Tracking && Missions.All(id => NeonMissionJournal.Find(id)?.step == 3)
                && NeonMissionJournal.Find(NeonNightRun.MissionId)?.choice == decision,
                "Alle drei Abschlüsse und der alte Vorentscheid nach erneutem Start vorhanden");
        }
        finally { NeonInputBindings.EndValidationInput(); }
    }

    static IEnumerator ResumeMiddle(PrototypeCarController car, NeonSceneAwakens chapter, NeonWorldMap map)
    {
        var record = NeonMissionJournal.Find(Missions[1]);
        Check(chapter.Mission == 2 && chapter.Step == 1 && !chapter.Tracking && record != null && record.metres > 0,
            "Neuer Spielprozess lädt die unterbrochene zweite Mission im freien Modus");
        int savedMetres = record.metres;
        VerifyDisk(Missions[1], 1, savedMetres);
        var expected = new Vector2(NeonSceneAwakens.MeetingBay.x, NeonSceneAwakens.MeetingBay.z);
        Check(map.HasWaypoint && !map.MissionWaypoint && Vector2.Distance(map.Waypoint, expected) < .1f,
            "Persönliches GPS-Ziel nach Neustart im regulären Menü erhalten");
        NeonInputBindings.BeginValidationInput();
        try
        {
            if (car.GetComponent<GarageFirstPerson>().IsOnFoot) yield return Press(A.Interact);
            var motion = car.gameObject.AddComponent<NeonTerraceMotionProbe>();
            yield return Press(A.Story);
            yield return Wait(() => chapter.Tracking && chapter.Convoy != null, 12, "Gespeicherten Konvoi wieder aufnehmen");
            Check(Mathf.Abs(chapter.Convoy.Distance - savedMetres) < 2,
                $"Echte Fortsetzung des gespeicherten Konvois bei {chapter.Convoy.Distance:F1} von zuvor {savedMetres} m");
            yield return Wait(() => chapter.LeaderVisible && chapter.LeaderVehicle, 20, "Wiederaufnahme des R34");
            using (var driver = new NeonChapterThreeRoadDriver(car))
            {
                float target = Mathf.Min(chapter.Convoy.Length - 5, savedMetres + 55);
                yield return driver.Follow(chapter, 2, target);
                yield return driver.Stop();
                Check(driver.PlayerMetres(2) > 15 && driver.LeaderMetres(2) > 15 && motion.LargestStep < 1.5f,
                    $"Fortgesetzte echte Fahrt · BMW {driver.PlayerMetres(2):F1} m · R34 {driver.LeaderMetres(2):F1} m · größter Physikschritt {motion.LargestStep:F3} m");
            }
        }
        finally { NeonInputBindings.EndValidationInput(); }
    }

    [Serializable] sealed class Envelope { public string payload; }
    static void VerifyParkingSurface(Transform vehicle, int mission)
    {
        Check(vehicle != null, "Begleitwagen steht bei der Übergabe · M" + mission);
        string modelId = mission == 1 ? "traffic_toyota_yaris" : mission == 2 ? CityTrafficVehicleCatalog.NikoSkyline : "traffic_bmw_e46";
        var model = CityTrafficVehicleCatalog.Get(modelId);
        Check(model != null && model.WheelPositions.Length == 4, "Vier Radpositionen am Begleitwagen · M" + mission);
        string asphalt = mission == 2 ? "Asphaltanschluss Werkhof" : "Motor club forecourt asphalt";
        float clearance = 0;
        foreach (var localWheel in model.WheelPositions)
        {
            var wheel = vehicle.TransformPoint(localWheel);
            var from = wheel + Vector3.up * .4f;
            var ground = Physics.RaycastAll(from, Vector3.down, 2, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).Where(hit => hit.normal.y > .8f && hit.collider.attachedRigidbody == null)
                .OrderBy(hit => hit.distance).FirstOrDefault();
            if (ground.collider == null || ground.collider.name != asphalt)
                throw new InvalidOperationException($"M{mission} · unter dem Rad bei {wheel:F2} liegt {ground.collider?.name ?? "kein Boden"} · erwartet {asphalt}");
            clearance = Mathf.Max(clearance, Mathf.Abs(wheel.y - model.WheelRadius - ground.point.y));
        }
        Check(clearance < .10f, $"M{mission} · vier Räder über {asphalt} · maximale Höhenabweichung {clearance:F3} m · Wagen {vehicle.position:F2}");
    }
    [Serializable] sealed class MissionPayload { public NeonMissionJournal.State journal; }
    static void VerifyDisk(string id, int step, int metres)
    {
        var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(NeonCareerTestFiles.SavePath));
        var stored = JsonUtility.FromJson<MissionPayload>(envelope.payload).journal.missions.Find(m => m.id == id);
        Check(NeonSaveSystem.Instance.HasValidSave && stored != null && stored.step == step && stored.metres == metres,
            $"Persistenter Spielstand {id} · Schritt {step} · {metres} m");
    }

    static bool Ready() => NeonSaveSystem.LocalGarage != null && NeonWorldLoading.Succeeded &&
        !NeonWorldLoading.IsLoading && !NeonSaveSystem.PositionRestoreActive && Story != null;

    static IEnumerator Press(A action)
    {
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(action), NeonInputBindings.Key(A.Handbrake));
        yield return null; yield return null;
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(A.Handbrake));
        yield return null; yield return null;
    }
    static IEnumerator Photo(string filename, NeonCityLighting lighting, bool night)
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-career-metrics-only") >= 0) yield break;
        yield return new WaitForSecondsRealtime(.65f);
        yield return new WaitForEndOfFrame();
        Check(lighting.IsNight == night && Camera.main != null, "Spielkamera und Licht für " + filename);
        NeonCareerTestFiles.Capture(filename);
        yield return null;
    }
    internal static float FlatDistance(Vector3 from, Vector3 to) => Vector2.Distance(new Vector2(from.x, from.z), new Vector2(to.x, to.z));
    static IEnumerator Wait(Func<bool> condition, double seconds, string label)
    {
        double until = Now + seconds;
        while (!condition())
        {
            if (Now > until || NeonWorldLoading.Error != null)
            {
                var chapter = Story;
                var map = UnityEngine.Object.FindFirstObjectByType<NeonWorldMap>();
                throw new TimeoutException($"{label} · M{chapter?.Mission} Schritt {chapter?.Step} · vorgemerkt {chapter?.Tracking} · Missions-GPS {map?.MissionWaypoint} · Konvoi {chapter?.Convoy?.Distance:F1} m · {NeonWorldLoading.Error}");
            }
            yield return null;
        }
    }
    static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
        Debug.Log("CHAPTER3 PASS · " + label);
    }
}
#endif
