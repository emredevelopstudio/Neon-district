#if UNITY_EDITOR || NEON_CAREER_QA
using System;
using System.Collections;
using System.IO;
using NeonDistrict.LivingCity;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class NeonNightRunProbe
{

    static int Step => NeonMissionJournal.Find(NeonNightRun.MissionId)?.step ?? 0;
    static NeonNightRun Story => UnityEngine.Object.FindAnyObjectByType<NeonNightRun>();
    static NeonWorldMap Map => UnityEngine.Object.FindAnyObjectByType<NeonWorldMap>();
    static void CheckNikosSkyline()
    {
        var owner = GameObject.Find("Niko · story_niko_r34");
        var vehicle = owner != null ? owner.GetComponentInChildren<CityVehiclePresentation>() : null;
        Check(vehicle != null && vehicle.ModelId == "story_niko_r34" && vehicle.ModelAvailable &&
            vehicle.AnimatedWheelCount == 4 && vehicle.LampCount >= 4 && vehicle.EngineAudioAvailable &&
            Array.Exists(owner.GetComponentsInChildren<Transform>(), t => t.name == "Nissan Z Tune Nismo R34_0"),
            "Nikos eigener Skyline GT-R R34 mit Originalkarosserie, vier animierten Rädern, Licht und Motor am Midnight Yard");
        Check(NeonSaveSystem.LocalGarage.GetOwnedVehicle("nissan_skyline_rb26") == null &&
            Array.IndexOf(CityTrafficVehicleCatalog.Ids, "story_niko_r34") < 0,
            "Nikos R34 gehört ihm und ist vom Fuhrpark des Spielers und der zufälligen Verkehrsauswahl getrennt");
    }
    static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
        Debug.Log("NACHTFAHRT PASS · " + detail);
    }
    static IEnumerator Wait(Func<bool> condition, float limit, string description)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + limit;
        while (!condition())
        {
            if (Time.realtimeSinceStartupAsDouble >= deadline) throw new TimeoutException(description);
            yield return null;
        }
    }
    static IEnumerator Press(NeonInputBindings.Action action)
    {
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(action));
        yield return null; yield return null;
        NeonInputBindings.SetValidationKeys();
        yield return null; yield return null;
    }
    static IEnumerator Travel(Vector3 ground)
    {
        var car = UnityEngine.Object.FindAnyObjectByType<PrototypeCarController>();
        bool arrived = false;
        for (int attempt = 0; attempt < 2 && !arrived; attempt++)
        {
            var restore = car.gameObject.AddComponent<NeonSavedPositionRestore>();
            yield return restore.Restore(ground + Vector3.up * .8f, Quaternion.Euler(0, 180, 0));
            restore.RestoreInterpolation();
            arrived = restore.Succeeded;
            UnityEngine.Object.Destroy(restore);
            if (!arrived)
            {
                Debug.LogWarning("Nachtfahrt-Test · Standortwiederherstellung hat den Halteplatz abgelehnt: " + ground);
                yield return null;
            }
        }
        Check(arrived, "Gestreamte Standfläche " + ground);
        yield return new WaitForSeconds(.45f);
    }
    static IEnumerator Reload()
    {
        Check(NeonSaveSystem.Instance.TryLoad(out string reason), "Verifizierter Spielstand · " + reason);
        NeonStartMenu.ContinueAfterReload = true;
        yield return SceneManager.LoadSceneAsync("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        yield return Wait(() => Story != null && NeonWorldLoading.Succeeded && !NeonWorldLoading.IsLoading &&
            NeonSaveSystem.LocalGarage != null, 400, "Fortsetzen");
        yield return null;
        Check(NeonFirstDrive.Active == null && !Story.Tracking, "Laden lässt die freie Fahrt und die persönliche Zielwahl frei");
    }
    static IEnumerator CoverLeg(Vector3 stop)
    {
        // Traverse the entire real directed polyline through the production pace/distance
        // method. This accelerates the open-road kilometres, not the mission state machine.
        var leg = Story.Convoy;
        Check(leg != null && leg.Length > 500, "Erreichbare Etappe · " + leg?.Length.ToString("F0") + " m");
        float before = leg.Distance;
        leg.Advance(.2f, leg.Position + Vector3.right * 250, false);
        Check(Mathf.Approximately(before, leg.Distance), "Niko wartet bei verlorenem Kontakt");
        for (int i = 0; i < 50000 && !leg.Arrived; i++) leg.Advance(.2f, leg.Position + Vector3.right * 8, false);
        Check(leg.Arrived, "Vollständige GPS-Linie bis zum Halteplatz");
        yield return Travel(stop);
    }
    internal static IEnumerator Exercise(PrototypeCarController car)
    {
        Check(NeonCareerTestFiles.Isolated && Step == 0, "Separater, neuer Karrierespielstand");
        double intro = Time.realtimeSinceStartupAsDouble;
        yield return Wait(() => !NeonFirstDrive.ShowingOpening, 12, "Kameraübergabe");
        Check(Time.realtimeSinceStartupAsDouble - intro <= 120 && car.enabled, "Einführung beendet nach " +
            (Time.realtimeSinceStartupAsDouble - intro).ToString("F1") + " s Spielzeit, Wagen fahrbereit");
        NeonInputBindings.BeginValidationInput();
        try
        {
            yield return Press(NeonInputBindings.Action.Story);
            Check(Story.Tracking && Map.MissionWaypoint && Step == 0, "Freiwillige Einladung ohne Missionsannahme");
            yield return Travel(NeonNightRun.Gleis + Vector3.right * 5);
            CheckNikosSkyline();
            var tape = Resources.Load<AudioClip>("FirstDriveAudio/NikosKassette");
            Check(tape != null && tape.channels == 1 && tape.length > 5, "Hörbare Originalkassette mit Ruf und Antwort importiert");
            NeonCareerTestFiles.Capture("Nachtfahrt-Gleis7.png");
            yield return null;
            yield return Press(NeonInputBindings.Action.Story);
            yield return Wait(() => Step == 1 && Story.Convoy != null && Story.Convoy.Distance > 6, 35, "Abfahrt des NPC im regulären Player Loop");
            Check(Story.NikoVisible && Story.Convoy.Distance > 6, "Niko fährt mit sichtbarem R34 im regulären PlayMode voraus");
            Vector3 departure = car.transform.position;
            NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
            yield return Wait(() => Vector3.Distance(departure, car.transform.position) > 5 && car.SpeedKmh > 3,
                17, "Spieler fährt mit normaler Gaseingabe hinter Niko an");
            NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.Handbrake));
            yield return Wait(() => car.SpeedKmh < 2, 14, "Spieler hält nach gemeinsamer Abfahrt");
            NeonInputBindings.SetValidationKeys();
            Check(Story.Tracking && Story.Convoy.Distance > 6, "Spieler-BMW fährt und bremst im laufenden Konvoi über die normale Eingabe");
            var personal = new Vector2(12, 30);
            Map.SetWaypoint(personal); yield return null; yield return null;
            Check(!Story.Tracking && Map.HasWaypoint && Map.Waypoint == personal && !Map.MissionWaypoint,
                "Eigenes GPS-Ziel vertagt die Fahrt");
            int savedDistance = NeonMissionJournal.Find(NeonNightRun.MissionId).metres;
            Check(savedDistance > 0, "Zwischenstand beim Unterbrechen gespeichert");
            yield return Reload();
            Check(Map.HasWaypoint && Map.Waypoint == personal && Step == 1 &&
                NeonMissionJournal.Find(NeonNightRun.MissionId).metres == savedDistance, "Persönliches Ziel und Konvoistand überstehen Szenenreload");
            yield return Press(NeonInputBindings.Action.Story);
            yield return CoverLeg(NeonNightRun.RidgeBay + Vector3.left * 3.5f);
            yield return Wait(() => Step == 2 && Story.GuestVisible, 12, "Begegnung am Rennstreckentor");
            Check(Story.GuestName == "Leyla", "Leyla und ihr BMW warten an der Rennstrecke");
            string original = NeonCareerTestFiles.SavePath;
            string alternate = Path.Combine(Path.GetDirectoryName(original), "zweite-spur.json");
            File.Copy(original, alternate);
            var race = UnityEngine.Object.FindAnyObjectByType<NeonRidgeSession>();
            yield return Press(NeonInputBindings.Action.Interact);
            Check(race != null && race.SessionActive && !Story.Tracking && Step == 2, "Interaktion öffnet am Treff die Rennauswahl und vertagt die Mission");
            Check(race.Leave(), "Rückkehr aus der Rennauswahl zur offenen Entscheidung");
            yield return null;
            foreach (int choice in new[] { 1, 2 })
            {
                if (choice == 2)
                {
                    NeonCareerTestFiles.SavePath = alternate;
                    yield return Reload();
                    Check(Step == 2, "Abzweigende Testkopie beginnt am offenen Entscheidungspunkt");
                }
                Vector3 choiceBay = choice == 1 ? NeonNightRun.LeylaBay : NeonNightRun.RidgeBay;
                yield return Travel(choiceBay + Vector3.left * 3.5f);
                if (!Story.Tracking) yield return Press(NeonInputBindings.Action.Story);
                Check(Story.Tracking && Step == 2, "Wahl vor der Bestätigung am beabsichtigten Fahrzeug offen");
                yield return Press(NeonInputBindings.Action.Story);
                Check(Step == 3 && NeonMissionJournal.Find(NeonNightRun.MissionId).choice == choice, "Gespräch am gewählten Auto · Spur " + choice);
                Vector3 end = NeonNightRun.EndBay(choice);
                yield return CoverLeg(end + Vector3.left * 4);
                yield return Wait(() => Step == 4, 12, "Letzter Halt");
                yield return Press(NeonInputBindings.Action.Horn);
                Check(Step == 4, "Ein einzelnes Hupzeichen schließt den Abschnitt nicht ab");
                yield return Press(NeonInputBindings.Action.Horn);
                Check(Step == 5 && !Story.Tracking && !Map.MissionWaypoint, "Zweites Hupzeichen und freies Missionsende · Spur " + choice);
                yield return Reload();
                yield return Travel(NeonNightRun.Gleis + Vector3.right * 5);
                yield return Wait(() => Story.GuestVisible, 12, "Wiedersehen am Midnight Yard");
                CheckNikosSkyline();
                Check(Story.GuestName == (choice == 1 ? "Leyla" : "Martin") && Step == 5,
                    "Gespeicherte Einladung verändert das Wiedersehen · " + Story.GuestName);
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-chapter3-export-fixtures") >= 0)
                {
                    Check(NeonSaveSystem.Instance.TrySave(out string saved), "Anschlussstand am Midnight Yard · " + saved);
                    File.Copy(NeonCareerTestFiles.SavePath, Path.Combine(NeonCareerTestFiles.DirectoryPath,
                        choice == 1 ? "Kapitel2-Leyla.json" : "Kapitel2-Martin.json"), false);
                }
            }
        }
        finally { NeonInputBindings.EndValidationInput(); }
    }
}

#endif
