#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using OwnedData = NeonGarageInventory;

public sealed partial class NeonSaveSystem
{
    public sealed class MenuSummary
    {
        public int CompletedCourses, TotalCourses, DiscoveredPlaces, TotalPlaces;
        public int Percent => Mathf.FloorToInt(100f * (CompletedCourses + DiscoveredPlaces) / Mathf.Max(1, TotalCourses + TotalPlaces));
        public string Vehicle, Location, SavedAt;
        public bool FromBackup;
    }

    // Read the checksummed snapshot without applying it or consulting live
    // progress. Opening the menu must never overwrite a save or change prefs.
    public bool TryGetMenuSummary(out MenuSummary summary)
    {
        summary = null;
        if (IsIsolatedTest() || IsDiagnosticRun) return false;
        bool backup = !TryRead(PrimaryPath, out Snapshot data);
        if (backup && !TryRead(BackupPath, out data)) return false;
        summary = DescribeSnapshot(data);
        summary.FromBackup = backup;
        try { summary.SavedAt = File.GetLastWriteTime(backup ? BackupPath : PrimaryPath).ToString("dd.MM.yyyy · HH:mm"); }
        catch { summary.SavedAt = "Zeitpunkt unbekannt"; }
        return true;
    }

    private static MenuSummary DescribeSnapshot(Snapshot data)
    {
        var complete = new HashSet<string>(StringComparer.Ordinal);
        if (data.leaderboard != null && data.leaderboard.results != null)
            foreach (var result in data.leaderboard.results)
                if (result != null && result.milliseconds > 0 && Array.IndexOf(NeonRaceLeaderboard.Courses, result.course) >= 0)
                    complete.Add(result.course);
        // Older snapshots predate the leaderboard. Preserve earned completion
        // using their confirmed personal records, once per course, not per car.
        foreach (var entry in data.integers)
        {
            if (!entry.exists || entry.value <= 0) continue;
            if (entry.key == TrialBestKey) complete.Add("trial");
            else if (entry.key.StartsWith(NeonRingSession.RecordPrefix, StringComparison.Ordinal) && entry.key.EndsWith(".lap", StringComparison.Ordinal)) complete.Add("ring.lap");
            else if (entry.key.StartsWith(RidgeRecordPrefix, StringComparison.Ordinal))
                foreach (string suffix in RidgeRecords)
                    if (entry.key.EndsWith("." + suffix, StringComparison.Ordinal)) complete.Add("ridge." + suffix);
        }
        var summary = new MenuSummary { CompletedCourses = complete.Count, TotalCourses = NeonRaceLeaderboard.Courses.Length,
            Vehicle = data.journal != null && data.journal.prologue != NeonPrologueData.Phase.None
                ? NeonPrologueData.Current?.title : VillaVehicleSelection.DisplayName(data.activeVehicle == "gtr" || data.activeVehicle == "bmw_m240i_f22" ? "bmw" : data.activeVehicle) };
        foreach (var point in NeonFastTravelPoints.All)
        {
            if (point.AlwaysUnlocked) continue; // starting locations are not earned progress
            summary.TotalPlaces++;
            if (data.integers.Exists(e => e.key == point.Key && e.exists && e.value == 1)) summary.DiscoveredPlaces++;
        }
        summary.Location = data.insideVilla || !data.hasVehiclePosition ?
            (data.interior != null && data.interior.homeId == NeonFontanellesHouse.PropertyId ?
                (data.garageStorage != null && data.garageStorage.starterCaravan ? "Wohnhof Fontanelles" : "Fontanelles House") :
                data.interior != null && data.interior.homeId == NeonMeditationVilla.PropertyId ? "Villa Stadtblick" : "Villa · Garage") : "Offene Spielwelt";
        if (!data.insideVilla && data.hasVehiclePosition)
        {
            float nearest = 250f * 250f;
            foreach (var point in NeonFastTravelPoints.All)
            {
                float distance = new Vector2(data.vehicleX - point.Position.x, data.vehicleZ - point.Position.z).sqrMagnitude;
                if (distance < nearest) { nearest = distance; summary.Location = point.Name; }
            }
        }
        return summary;
    }

    // Reset progression; keep lifetime mileage, settings and input bindings.
    // The verified previous file becomes the normal .bak before the new run.
    public bool TryStartNewGame(out string message)
    {
        bool legacy = NeonFirstDrive.StartAtCaravan;
#if UNITY_EDITOR
        legacy |= UnityEditor.SessionState.GetBool("NeonDistrict.FirstDrive.Preview", false);
#endif
        return TryStartNewGame(legacy, out message);
    }

#if UNITY_EDITOR
    internal bool TryStartLegacyQaGame(out string message)
    {
        if (!IsIsolatedUiTest) throw new InvalidOperationException("The legacy career fixture requires an isolated editor.");
        return TryStartNewGame(true, out message);
    }
#endif

    private bool TryStartNewGame(bool legacy, out string message)
    {
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
        if (NeonDeveloperMode.Active) { message = "Für eine neue Karriere zuerst ins Hauptmenü zurückkehren."; return false; }
#endif
        if (IsIsolatedTest() || IsDiagnosticRun) { message = "Neustart in Testsitzung deaktiviert"; return false; }
        CacheReferences();
        NeonVehicleOdometer.FlushAll();
        var ids = new HashSet<string>(StringComparer.Ordinal) { "bmw" };
        if (collection != null) foreach (string id in collection.OwnedVehicleIds) if (ValidId(id)) ids.Add(id);
        if (TryRead(PrimaryPath, out var oldSave) || TryRead(BackupPath, out oldSave))
        {
            MergeOdometerRecords(oldSave);
            foreach (string id in JsonUtility.FromJson<OwnedData>(oldSave.ownedVehiclesJson).vehicleIds) ids.Add(id);
        }
        if (TryRead(BackupPath, out var mileageHistory)) MergeOdometerRecords(mileageHistory);
        var previous = MenuPreferenceSnapshot(collection != null ? new HashSet<string>(collection.OwnedVehicleIds) : ids, false);
        var fresh = MenuPreferenceSnapshot(legacy ? new HashSet<string> { "bmw" } : new HashSet<string>(), true);
        if (!legacy)
        {
            var book = NeonPrologueData.Current;
            if (book == null || NeonUsedCarMarket.At(NeonUsedCarMarket.DealerId).Count == 0 || NeonUsedCarMarket.Lot == null ||
                Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(NeonPrologueData.LoanModel)) == null)
            {
                message = book?.arrivalFailed ?? "Invalid prologue catalogue.";
                return false;
            }
            fresh.activeVehicle = NeonPrologueData.LoanModel;
            // Story 2026-12-03: no customer car any more. A new career starts at Martin's used-car lot with savings
            // for the first own car; the city story begins after the drive home to Fontanelles.
            var savings = OwnedData.EmptyCareer();
            savings.Earn(NeonPrologueData.Fee);
            fresh.ownedVehiclesJson = JsonUtility.ToJson(savings);
            fresh.journal = NeonMissionJournal.NewCareer(0);
            fresh.journal.prologue = NeonPrologueData.Phase.Shopping;
            NeonPrologueData.Archive(fresh.journal, book.opening);
            var lot = NeonUsedCarMarket.Lot.Exit;
            SetOutsidePose(fresh, lot.position, lot.rotation.eulerAngles.y);
        }
        if (!Validate(previous) || !Validate(fresh)) { message = "Neustart konnte nicht vorbereitet werden."; return false; }
        if (!ApplySnapshot(fresh, false, out message)) return false;
        try
        {
            WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(fresh));
            EndSession();
            message = "Neues Spiel vorbereitet";
            NeonCityPreview.Requested = !legacy; // the career opens with the look ahead before the lot
            return true;
        }
        catch (Exception ex)
        {
            bool restored = ApplySnapshot(previous, false, out _);
            message = "Neustart fehlgeschlagen: " + ex.Message + (restored ? "" : " · Wiederherstellung fehlgeschlagen");
            Debug.LogWarning(message);
            return false;
        }
    }

    private Snapshot MenuPreferenceSnapshot(HashSet<string> ids, bool reset)
    {
        var owned = reset ? OwnedData.Starter() : new OwnedData { vehicleIds = new List<string>(ids) };
        var data = new Snapshot { version = Version, ownedVehiclesJson = !reset && collection != null ?
            collection.CaptureOwnershipJson() : JsonUtility.ToJson(owned),
            activeVehicle = reset ? "bmw" : PlayerPrefs.GetString(ActiveKey, "bmw"),
            journal = reset ? NeonMissionJournal.NewCareer(PlayerPrefs.GetInt(NeonVehicleOdometer.KeyPrefix + NeonMissionJournal.StarterVehicle, 0)) :
                NeonMissionJournal.Current,
            leaderboard = reset ? new NeonRaceLeaderboard.State() : NeonRaceLeaderboard.Capture(),
            porscheGt3Rs992GrantApplied = PlayerPrefs.GetInt(GarageVehicleCollection.Gt3RsGrantKey, 0) != 0,
            gtrR35NismoGrantApplied = PlayerPrefs.GetInt(GarageVehicleCollection.NismoGrantKey, 0) != 0,
            supraA80GrantApplied = PlayerPrefs.GetInt(GarageVehicleCollection.SupraGrantKey, 0) != 0,
            hasVehiclePosition = true, vehicleX = 0f, vehicleY = .8f, vehicleZ = 40f };
        if (reset)
        {
            Vector3 start = NeonFirstDrive.FreshArrival;
            data.poiLayoutRevision = NeonExactPoiLayout.ActiveRevision;
            data.vehicleX = start.x; data.vehicleY = start.y; data.vehicleZ = start.z; data.vehicleYaw = NeonFirstDrive.FreshYaw;
            data.garageStorage = NeonVillaGarageStorage.NewStarter();
        }
        else data.garageStorage = NeonVillaGarageStorage.Capture();
        if (!reset && data.journal.prologue != NeonPrologueData.Phase.None)
        {
            data.activeVehicle = NeonPrologueData.LoanModel;
            SetOutsidePose(data, NeonPrologueData.Start, NeonPrologueData.StartYaw);
        }
        else if (!ids.Contains(data.activeVehicle)) data.activeVehicle = "bmw";
        foreach (string id in ids)
        {
            for (int i = 0; i < WorkshopCategoryCount; i++) AddIntIfPresent(data, NeonTuningProfile.LevelKey(id, i));
            foreach (int category in NeonTuningProfile.OwnedPartCategories)
                AddIntIfPresent(data, NeonTuningProfile.PartOwnershipKey(id, category));
            AddIntIfPresent(data, WorkshopPrefix + id + BaselineSuffix);
            foreach (string prefix in PerVehicleUpgrades) AddIntIfPresent(data, UpgradePrefix + prefix + id);
            foreach (string suffix in RidgeRecords) AddIntIfPresent(data, RidgeRecordPrefix + id + "." + suffix);
            AddIntIfPresent(data, NeonRingSession.RecordPrefix + id + ".lap");
            AddIntIfPresent(data, NeonVehicleOdometer.KeyPrefix + id);
        }
        foreach (string category in new[] { "Engine", "Transmission", "Tires", "Nitro" }) AddIntIfPresent(data, UpgradePrefix + category);
        AddIntIfPresent(data, TrialBestKey);
        foreach (var point in NeonFastTravelPoints.All) if (!point.AlwaysUnlocked) AddIntIfPresent(data, point.Key);
        if (reset) foreach (var entry in data.integers)
        {
            if (entry.key.StartsWith(NeonVehicleOdometer.KeyPrefix, StringComparison.Ordinal)) continue;
            entry.exists = false; entry.value = 0;
        }
        return data;
    }
}
