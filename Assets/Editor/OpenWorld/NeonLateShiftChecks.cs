#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonLateShiftChecks
{
    public static void Run()
    {
        if (!Application.isBatchMode || !NeonSaveSystem.IsIsolatedUiTest)
            throw new InvalidOperationException("Run in a separate batch editor with -neon-ui-isolated.");
        var book = CheckBook();
        const string pathKey = NeonMapUiIsolation.SavePathKey;
        string previousPath = SessionState.GetString(pathKey, "");
        string path = Path.GetFullPath(Path.Combine("Temp", "LateShift", Guid.NewGuid().ToString("N"), "save.json"));
        var journal = NeonMissionJournal.Current;
        var board = NeonRaceLeaderboard.Capture();
        var homes = NeonVillaGarageStorage.Capture();
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetString(pathKey, path);
        GameObject owner = null;
        NeonSaveSystem save = null;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            owner = new GameObject("Isolated late shift checks");
            var car = owner.AddComponent<PrototypeCarController>();
            owner.AddComponent<VillaVehicleSelection>();
            owner.GetComponent<Rigidbody>().isKinematic = true;
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            save = owner.AddComponent<NeonSaveSystem>();
            typeof(NeonSaveSystem).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(save, null);
            Check(save.TryStartLegacyQaGame(out string reason), "fresh verified save " + reason);
            garage.SendMessage("LoadOwnership");
            save.BeginSession();
            Check(!NeonLateShift.Available && NeonLateShift.Rank == 0, "fresh career starts locked at rank zero");
            Check(NeonLateShift.CalculateRank(0, 4) == 0 && NeonLateShift.CalculateRank(0, 5) == 1 && NeonLateShift.CalculateRank(0, 7) == 2 &&
                NeonLateShift.CalculateRank(0, 9) == 3 && NeonLateShift.CalculateRank(3, 1) == 3, "story chapters earn the ranks and saved rank never demotes");
            CheckRequirements(book, car);
            NeonLateShift.LogStory("Mira", "Testnachricht aus der Hauptstory");
            NeonLateShift.LogStory("Mira", "Testnachricht aus der Hauptstory");
            Check(NeonLateShift.Saved.messages.Count == 1, "main story messages have a speaker and are recorded once");
            NeonLateShift.QaUnlocked = true;
            NeonLateShift.Tick(car);
            Check(NeonLateShift.Saved.introduced && NeonLateShift.Saved.messages.Exists(m => m.speaker == book.auftakt.sprecher &&
                m.text == book.auftakt.text), "QA unlock delivers Niko's JSON message");
            CheckSettlement(book, save, garage, car, path);

            NeonLateShift.QaUnlocked = false;
            File.Copy("Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json", path, true);
            Check(save.TryLoad(out reason) && !NeonLateShift.Available && NeonLateShift.Rank == 0 &&
                (NeonLateShift.Saved == null || NeonLateShift.Saved.messages.Count == 0) &&
                NeonMissionJournal.ActiveObjective(null, null).Title.StartsWith("Kapitel 3"), "Martin migration and chapter 3 " + reason);
            Debug.Log("NEON LATE SHIFT PASS");
        }
        finally
        {
            save?.EndSession();
            NeonLateShift.QaUnlocked = false;
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            NeonMissionJournal.Restore(journal);
            NeonRaceLeaderboard.Restore(board);
            NeonVillaGarageStorage.Restore(homes, null);
            SessionState.SetString(pathKey, previousPath);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
    }

    private static NeonLateShiftData.Book CheckBook()
    {
        var asset = Resources.Load<TextAsset>(NeonLateShiftData.ResourcePath);
        Check(asset != null, "Resources story asset");
        Check(NeonLateShiftData.TryLoad(asset.text, out var book, out string reason) && book.rivalen.Length == 5,
            "validated JSON with five rivals " + reason);
        Check(book.rivalen[0].belohnung.credits == 22000 && book.rivalen[1].belohnung.credits == 38000 &&
            book.rivalen[2].belohnung.credits == 32000 && book.rivalen[3].belohnung.credits == 55000 &&
            book.rivalen[4].belohnung.credits == 120000, "rebased rival prizes");
        Check(!NeonLateShiftData.TryLoad(asset.text.Replace("\"driftScore\"", "\"unknown\""), out _, out _) &&
            !NeonLateShiftData.TryLoad("{\"version\":2}", out _, out _), "reject unknown requirements and unsupported data");
        Check(!NeonLateShiftData.TryLoad(asset.text.Replace("\"citySprintMedal\", \"zielwert\": 1", "\"citySprintMedal\", \"zielwert\": 4"), out _, out _),
            "reject sprint medal thresholds above Gold");
        foreach (var rival in book.rivalen)
        {
            var goal = rival.gpsZiel.Position;
            Check(float.IsFinite(goal.x) && float.IsFinite(goal.z) && rival.aufgaben.Length == 3, "GPS and three requirements for " + rival.id);
            int threshold = rival.showdown.zielwert;
            bool drift = rival.showdown.typ == "drift";
            Check(rival.showdown.MeetsTarget(drift ? threshold : threshold - 1) &&
                !rival.showdown.MeetsTarget(drift ? threshold - 1 : threshold), "exact showdown comparator for " + rival.id);
        }
        Check(NeonDriftZoneController.Contains(book.rivalen[0].gpsZiel.Position) && book.rivalen[0].showdown.dauerSekunden == 90,
            "drift venue and duration");
        var ada = book.rivalen[2];
        var sprint = ada.gpsZiel.SprintRoute;
        Check(sprint != null && sprint.Length >= 1200f && ada.showdown.zielwert == 68000 &&
            sprint.gold.seconds * 1000 < ada.showdown.zielwert && ada.showdown.zielwert < sprint.silver.seconds * 1000,
            "Ada uses the long route with a 1:08 target between Gold and Silver");
        Debug.Log($"NEON LATE SHIFT LENGTHS · Ridge {NeonRidgeCircuit.TargetLength:F0} m · Ring {NeonRingCircuit.Length:F0} m · Suzuka {NeonSuzukaCircuit.Length:F0} m · Sprint {sprint.Length:F0} m");
        return book;
    }

    private static void CheckRequirements(NeonLateShiftData.Book book, PrototypeCarController car)
    {
        var drift = book.rivalen[0];
        Check(!NeonLateShift.Meets(drift.aufgaben[0], car), "unearned drift task remains open");
        var leader = NeonRaceLeaderboard.Capture();
        Check(leader.harborDrift.TryRecord(Guid.NewGuid().ToString("N"), 8500, true, out _) &&
              leader.harborDrift.TryRecord(Guid.NewGuid().ToString("N"), 6000, true, out _), "two scored clean runs");
        Check(NeonRaceLeaderboard.AddResult(leader, "ridge.race.1", "bmw", 176) &&
              NeonRaceLeaderboard.AddResult(leader, "ridge.race.3", "bmw", 540) &&
              NeonRaceLeaderboard.AddResult(leader, "ridge.lap", "bmw", 178) &&
              NeonRaceLeaderboard.AddResult(leader, "ring.lap", "bmw", 236), "local leaderboard fixture");
        NeonRaceLeaderboard.Restore(leader);
        Check(Array.TrueForAll(drift.aufgaben, requirement => NeonLateShift.Meets(requirement, car)) &&
              Array.TrueForAll(book.rivalen[1].aufgaben, requirement => NeonLateShift.Meets(requirement, car)),
              "live drift and Ridge prerequisites");
        NeonEditorTestPlayerPrefs.SetInt(NeonSaveSystem.TrialBestKey, 4800);
        NeonEditorTestPlayerPrefs.SetInt(NeonVehicleOdometer.KeyPrefix + "bmw", 10000);
        NeonEditorTestPlayerPrefs.SetInt(NeonTuningProfile.LevelKey("bmw", NeonWorkshopCatalog.Induction), 4);
        var ada = book.rivalen[2];
        var medalTask = Array.Find(ada.aufgaben, requirement => requirement.typ == "citySprintMedal");
        Check(medalTask != null && medalTask.zielwert == 1 &&
            Array.TrueForAll(ada.aufgaben, requirement => requirement == medalTask || NeonLateShift.Meets(requirement, car)) &&
            !NeonLateShift.Meets(medalTask, car), "a valid short trial and installed upgrade do not replace Ada's sprint medal");
        var otherSprint = NeonCitySprintData.Find("ostachsenlauf");
        leader.citySprints = new NeonCitySprintProgress();
        int bronze = Mathf.RoundToInt(otherSprint.bronze.seconds * 1000f);
        Check(leader.citySprints.Record(Guid.NewGuid().ToString("N"), otherSprint, bronze + 1, out int medal) && medal == 0,
            "a city sprint can finish without a medal");
        NeonRaceLeaderboard.Restore(leader);
        Check(!NeonLateShift.Meets(medalTask, car), "a medal-free finish leaves Ada's requirement open");
        Check(leader.citySprints.Record(Guid.NewGuid().ToString("N"), otherSprint, bronze, out medal) && medal == 1,
            "Bronze threshold awards a saved medal on a different route");
        NeonRaceLeaderboard.Restore(leader);
        Check(Array.TrueForAll(ada.aufgaben, requirement => NeonLateShift.Meets(requirement, car)) &&
              Array.TrueForAll(book.rivalen[3].aufgaben, requirement => NeonLateShift.Meets(requirement, car)),
              "Ada accepts Bronze on any city route and the other requirements remain intact");
    }

    private static void CheckSettlement(NeonLateShiftData.Book book, NeonSaveSystem save, GarageVehicleCollection garage,
        PrototypeCarController car, string path)
    {
        var final = book.rivalen[4];
        Check(!NeonLateShift.Ready(final, car), "final remains locked even with QA bypass");
        const string pathKey = NeonMapUiIsolation.SavePathKey;
        int credits = garage.Credits;
        SessionState.SetString(pathKey, Path.Combine(path, "blocked.json"));
        try
        {
            Check(!save.AwardLateShift(book.rivalen[0]) && garage.Credits == credits && !NeonLateShift.Defeated(book.rivalen[0]),
                "failed write does not award money or a win");
        }
        finally { SessionState.SetString(pathKey, path); }
        for (int i = 0; i < 4; i++)
        {
            var rival = book.rivalen[i];
            Check(save.AwardLateShift(rival) && NeonLateShift.Defeated(rival), "settled rival " + rival.id);
            credits += rival.belohnung.credits;
            Check(NeonLateShift.Rank == (i < 2 ? 1 : 2), "rank after " + (i + 1) + " wins");
            Check(NeonLateShift.Ready(final, car) == (i == 3), "final gate after " + (i + 1) + " wins");
        }
        var legacyBoard = NeonRaceLeaderboard.Capture();
        legacyBoard.citySprints = null;
        NeonRaceLeaderboard.Restore(legacyBoard);
        NeonVillaGarageStorage.SetOwned(NeonVillaGarageStorage.PrimaryHomeId, true);
        Check(save.AwardLateShift(final) && NeonLateShift.Rank == 3 && garage.Credits == credits + 144000 &&
            garage.GetOwnedVehicle(final.belohnung.fahrzeugId) != null, "final pays Sa Cala bonus and grants stock car and top rank");
        Check(save.AwardLateShift(final) && garage.Credits == credits + 144000, "repeat settlement cannot duplicate reward");
        Check(save.TryLoad(out string reason), "reload final " + reason);
        garage.SendMessage("LoadOwnership");
        Check(NeonLateShift.Saved.defeated.Count == 5 && NeonLateShift.Rank == 3 && garage.Credits == credits + 144000 &&
            garage.GetOwnedVehicle(final.belohnung.fahrzeugId) != null &&
            NeonLateShift.Saved.messages.Exists(m => m.speaker == "Mira") &&
            NeonLateShift.Saved.messages.Exists(m => m.speaker == final.name && m.text == final.dialog.sieg) &&
            NeonRaceLeaderboard.HarborDrift.HighScore == 8500, "wins, rank, log, car, money and drift survive reload");
        var ada = book.rivalen[2];
        Check(NeonLateShift.Defeated(ada) && !NeonLateShift.Meets(Array.Find(ada.aufgaben, task => task.typ == "citySprintMedal"), car),
            "an existing Ada win stays recorded without a city sprint medal");
    }

    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
        Debug.Log("NEON LATE SHIFT PASS · " + detail);
    }
}
#endif
