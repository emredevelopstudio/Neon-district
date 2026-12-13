#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using OwnedData = NeonGarageInventory;

// Save a validated snapshot of confirmed data already owned by the game. Existing
// PlayerPrefs remain the live source of truth and are never deleted on startup.
public sealed partial class NeonSaveSystem : MonoBehaviour
{
    private const int Version = 14;
    private const int WorkshopRideHeightVersion = 5;
    private const int OldestVersion = 1;
    private const string OwnershipKey = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string ActiveKey = "NeonDistrict.Garage.ActiveVehicle.v1";
    private const string WorkshopPrefix = "NeonDistrict.Workshop.Profile.v1.";
    private const string UpgradePrefix = "NeonDistrict.VehicleTuning.";
    // Versioned keys exposed by the newer tuning/race profiles. The owning
    // modules remain responsible for interpreting the individual values.
    private const int WorkshopCategoryCount = NeonTuningProfile.CategoryCount, DrivetrainCategory = NeonTuningProfile.DrivetrainCategory;
    private const string BaselineSuffix = ".powertrainBaseline";
    private const int MaxBaselineUnits = 18900;
    private const string RidgeRecordPrefix = "NeonDistrict.NeonRidge.v1.";
    private static readonly string[] PerVehicleUpgrades = { "Nitro.", "GearCount.", "PopAndBang.", "PopAndBangCount.", "PopAndBangStrength.", "PopAndBangFlames.", "TurboWhistle." };
    private static readonly string[] RidgeRecords = { "lap", "race.1", "race.3", "race.5", "race.10" };
    public const string TrialBestKey = "NeonDistrict.TimeTrial.BestMilliseconds.v1";
    private static bool sessionActive, diagnosticRun;
    private static bool pendingWaypoint, pendingHasWaypoint;
    private static Vector2 pendingWaypointPosition;
    private static int pendingWaypointLevel;
    private static VillaGarageTransition.SavedInteriorState pendingInterior;
    private static bool pendingDoorState, pendingDoorOpen;
    private static bool pendingPosition;
    private static Vector3 pendingVehiclePosition;
    private static float pendingVehicleYaw;
    internal static bool PositionRestoreActive { get; set; }
    public static NeonSaveSystem Instance { get; private set; }
    public static bool SessionRunning => sessionActive;
    internal static GarageVehicleCollection SessionGarage => sessionActive && !IsDiagnosticRun &&
        NeonVillaPresence.Active == null && Instance != null ? Instance.collection : null;
    internal static GarageVehicleCollection LocalGarage => NeonPrologueData.Pending ? null : SessionGarage;
    [SerializeField, Min(15f)] private float autosaveInterval = 120f;
    private PrototypeCarController car;
    private VehicleTuning tuning;
    private GarageVehicleCollection collection;
    private VillaVehicleSelection selection;
    private VillaGarageTransition villa;
    private Rigidbody body;
    private bool dirty;
    private bool garageSavePending;
    private float nextAttempt;
    private float nextRoadCheckpoint;
    private Pose? lastRoadCheckpoint;
    public string LastMessage { get; private set; }
    public bool LastSaveSucceeded { get; private set; }
    public float LastMessageUntil { get; private set; }
    private string PrimaryPath
    {
        get
        {
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
            if (NeonDeveloperMode.Active) return DeveloperPath;
#endif
#if UNITY_EDITOR
            if (IsIsolatedUiTest) return UnityEditor.SessionState.GetString("NeonDistrict.MapUi.SavePath", "");
#elif NEON_FAST_TRAVEL_QA
            if (NeonFastTravelQaBootstrap.OutageMode != null)
                return Path.Combine(Application.persistentDataPath, "neon-district-outage-" + System.Diagnostics.Process.GetCurrentProcess().Id + ".json");
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg == "-fasttravel-menu-validation") return Path.Combine(Application.persistentDataPath, "neon-district-menu-validation.json");
#endif
#if NEON_CAREER_QA && !UNITY_EDITOR
            if (NeonCareerTestFiles.Isolated) return NeonCareerTestFiles.SavePath;
#endif
            return Path.Combine(Application.persistentDataPath, "neon-district-save-v1.json");
        }
    }
    internal static bool IsIsolatedUiTest
    {
        get
        {
#if UNITY_EDITOR
            return UnityEditor.SessionState.GetBool("NeonDistrict.MapUi.Isolated", false) &&
                UnityEditor.SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) &&
                (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-ui-isolated") >= 0 ||
                    UnityEditor.SessionState.GetBool("NeonDistrict.FirstDrive.Preview", false) ||
                    UnityEditor.SessionState.GetBool(NeonFinalEpilogue.QaSessionKey, false) ||
                    UnityEditor.SessionState.GetBool(NeonCustomerDeliveryData.QaSessionKey, false) ||
                    UnityEditor.SessionState.GetBool(NeonPrologueData.QaKey, false)) &&
                !string.IsNullOrEmpty(UnityEditor.SessionState.GetString("NeonDistrict.MapUi.SavePath", ""));
#else
            return false;
#endif
        }
    }
    private string BackupPath => PrimaryPath + ".bak";

    [Serializable] private sealed class Entry { public string key; public int value; public bool exists; }
    [Serializable] private sealed class Snapshot
    {
        public NeonMissionJournal.State journal;
        public int version;
        public int poiLayoutRevision;
        public NeonRaceLeaderboard.State leaderboard;
        public NeonVillaGarageStorage.State garageStorage;
        // Distinguishes saves made after the one-time GT3 grant from older
        // checkpoints. A later sale must remain a sale when that save loads.
        public bool porscheGt3Rs992GrantApplied;
        public bool gtrR35NismoGrantApplied;
        public bool supraA80GrantApplied;
        public bool amgGt63GrantApplied;
        public string ownedVehiclesJson;
        public string activeVehicle;
        public List<Entry> integers = new List<Entry>();
        public bool hasWaypoint;
        public float waypointX, waypointZ;
        public int waypointLevel;
        public bool insideVilla;
        public VillaGarageTransition.SavedInteriorState interior;
        public bool hasExteriorDoorState, exteriorDoorOpen;
        public bool hasVehiclePosition;
        public float vehicleX, vehicleY, vehicleZ, vehicleYaw;
    }
    [Serializable] private sealed class Envelope { public int version; public string payload; public string sha256; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        NeonMissionJournal.Restore(null);
        Instance = null; sessionActive = false; pendingWaypoint = pendingHasWaypoint = false;
        pendingPosition = false; pendingInterior = null; pendingDoorState = pendingDoorOpen = false; pendingWaypointLevel = 0; PositionRestoreActive = false;
        diagnosticRun = false;
        foreach (string arg in Environment.GetCommandLineArgs())
            if (arg.StartsWith("-neon-", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("-executeMethod", StringComparison.OrdinalIgnoreCase)) { diagnosticRun = true; break; }
        if (IsIsolatedUiTest) diagnosticRun = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SubscribeSceneLoads()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install() { InstallForScene(SceneManager.GetActiveScene()); }
    private static void SceneLoaded(Scene scene, LoadSceneMode mode) { InstallForScene(scene); }
    private static void InstallForScene(Scene scene)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<NeonSaveSystem>(true) != null) return;
        var owner = new GameObject("Neon save system");
        SceneManager.MoveGameObjectToScene(owner, scene);
        owner.AddComponent<NeonSaveSystem>();
    }

    private void Awake() { Instance = this; nextAttempt = Time.unscaledTime + Mathf.Max(15f, autosaveInterval); }
    private void Start()
    {
        CacheReferences();
        if (car != null && car.GetComponent<NeonNightRun>() == null) car.gameObject.AddComponent<NeonNightRun>();
        if (car != null && car.GetComponent<NeonSceneAwakens>() == null) car.gameObject.AddComponent<NeonSceneAwakens>();
        if (car != null && !car.TryGetComponent<NeonCityHeatSystem>(out _)) car.gameObject.AddComponent<NeonCityHeatSystem>();
        if (car != null && !car.TryGetComponent<NeonCitySprintController>(out _)) car.gameObject.AddComponent<NeonCitySprintController>();
        if (car != null && !car.TryGetComponent<NeonCityStory>(out _)) car.gameObject.AddComponent<NeonCityStory>();
    }
    private void CacheReferences()
    {
        if (car == null) car = FindFirstObjectByType<PrototypeCarController>();
        if (collection == null) collection = FindFirstObjectByType<GarageVehicleCollection>();
        if (car == null) return;
        if (body == null) body = car.GetComponent<Rigidbody>();
        if (tuning == null) tuning = car.GetComponent<VehicleTuning>();
        if (selection == null) selection = car.GetComponent<VillaVehicleSelection>();
        if (villa == null) villa = car.GetComponent<VillaGarageTransition>();
    }

    // Called after the player has selected New Game or Continue. This static
    // flag survives a scene reload, but does not turn the main menu into an
    // implicit overwrite of an existing save.
    public void BeginSession() { sessionActive = true; nextAttempt = Time.unscaledTime + Mathf.Max(15f, autosaveInterval); }
    // Returning to the main menu reloads the same scene. Its unscaled clock
    // continues while paused, so it must no longer autosave the fresh scene.
    public void EndSession()
    {
        NeonVehicleOdometer.FlushAll();
        sessionActive = false;
        dirty = false;
        garageSavePending = false;
        lastRoadCheckpoint = null;
        nextRoadCheckpoint = 0f;
    }
    public static void RequestAutosave() { if (sessionActive && Instance != null) { Instance.dirty = true; Instance.nextAttempt = Time.unscaledTime + (Instance.garageSavePending?0f:1f); } }
    public static void SaveGarageArrival()
    {
        if(!sessionActive || Instance==null)return;
        Instance.dirty=true;Instance.garageSavePending=true;Instance.nextAttempt=Time.unscaledTime;
        if(!IsDiagnosticRun && !IsIsolatedTest() && Instance.CanCapture(out _))Instance.TrySave(out _);
    }
    private void Update()
    {
        if (NeonDroneMode.IsActive || !sessionActive || IsIsolatedTest() || IsDiagnosticRun) return;
        if (!NeonPauseMenu.IsPaused && Time.unscaledTime >= nextRoadCheckpoint)
        {
            nextRoadCheckpoint = Time.unscaledTime + 1f;
            CacheReferences();
            if (!NeonWorldLoading.IsLoading && !NeonWorldMap.TransitionActive && !PositionRestoreActive &&
                selection != null && !selection.RaceSelectionActive && (villa == null || !villa.InVilla) &&
                (tuning == null || !tuning.ShopOpen) && TryGetRoadCheckpoint(out Pose checkpoint))
                lastRoadCheckpoint = checkpoint;
        }
        if (Time.unscaledTime < nextAttempt) return;
        if (!dirty) dirty = true; // periodic snapshot only when a safe checkpoint is available
        nextAttempt = Time.unscaledTime + (garageSavePending?.2f:5f);
        if (!CanCapture(out _)) return;
        bool ok = TrySave(out string message);
        if (ok) { dirty = false; nextAttempt = Time.unscaledTime + Mathf.Max(15f, autosaveInterval); }
        else ShowResult(false, message);
    }

    private static bool IsIsolatedTest()
    {
#if UNITY_EDITOR
        return UnityEditor.SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) && !IsIsolatedUiTest;
#else
        return false;
#endif
    }
    public static bool IsDiagnosticRun => diagnosticRun;

    private bool CanCapture(out string message)
    {
        if (!SaveReady(out message)) return false;
        if (selection.RaceSelectionActive)
        { message = "Rennsession zuerst verlassen"; return false; }
        if (tuning != null && tuning.ShopOpen)
        { message = "Zuerst Tuning bestätigen oder abbrechen"; return false; }
        if (villa != null && villa.InVilla && !villa.TryCaptureInteriorState(out _))
        { message = "Zum Speichern sicher im Haus oder Fahrzeug stehen"; return false; }
        if (body.linearVelocity.magnitude > 1.5f || body.angularVelocity.magnitude > .4f)
        { message = "Zum Speichern sicher anhalten"; return false; }
        var lift = car.GetComponent<GarageWorkshopInteractions>();
        if (lift != null && lift.LiftRaised)
        { message = "Zum Speichern Hebebühne absenken"; return false; }
        if ((villa == null || !villa.InVilla) && NeonPrologueData.Stage != NeonPrologueData.Phase.Shopping)
        {
            bool grounded = false;
            if (car.wheels != null) foreach (var wheel in car.wheels)
                if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) { grounded = true; break; }
            if (!grounded) { message = "Kein sicherer Standplatz"; return false; }
        }
        message = null; return true;
    }

    public bool TrySave(out string message)
    {
        if (IsIsolatedTest() || IsDiagnosticRun) { message = "Speichern in Testsitzung deaktiviert"; return false; }
        if (!SaveReady(out message)) { ShowResult(false, message); return false; }
        try
        {
            var online = NeonVillaPresence.Active;
            Snapshot data = online == null ? Capture() : new Snapshot { activeVehicle = selection.CheckpointVehicleId };
            bool fallback = SetCheckpointLocation(data);
            if (online == null)
                WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data));
            else
                WriteOnlineCheckpoint(online, data);
            dirty = false;
            garageSavePending = false;
            message = fallback ? "Spiel gespeichert · Sicherer Standort" : "Spiel gespeichert";
            ShowResult(true, message);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("Spielstand konnte nicht gespeichert werden: " + ex.Message);
            message = "Speichern fehlgeschlagen: " + ex.Message; ShowResult(false, message); return false;
        }
    }

    private void OnApplicationQuit()
    {
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
        if (NeonDeveloperMode.Active && sessionActive && SaveReady(out _))
        {
            TrySave(out _);
            return;
        }
#endif
        if (sessionActive && !IsDiagnosticRun && !IsIsolatedTest() &&
            (garageSavePending || NeonVillaPresence.Active != null) && CanCapture(out _))
            TrySave(out _);
    }

    private bool SaveReady(out string message)
    {
        if (NeonDroneMode.IsActive) { message = "Im Drohnenmodus wird nicht gespeichert"; return false; }
        CacheReferences();
        if (NeonWorldLoading.IsLoading || NeonWorldMap.TransitionActive || PositionRestoreActive ||
            (villa != null && (villa.IsEntrySequencePlaying || villa.IsDirectDrivePending)))
        {
            message = "Während eines Standortwechsels kann nicht gespeichert werden";
            return false;
        }
        if (car == null || body == null || collection == null || selection == null)
        {
            message = "Spielstand noch nicht bereit";
            return false;
        }
        message = null;
        return true;
    }

    private bool SetCheckpointLocation(Snapshot data)
    {
        if (NeonDealerTestDrive.Active is NeonDealerTestDrive testDrive)
        {
            var ownCarPose = testDrive.OwnCheckpoint;
            SetOutsidePose(data, ownCarPose.position, ownCarPose.rotation.eulerAngles.y);
            return true;
        }
        if (NeonCustomerDeliveryController.Active is NeonCustomerDeliveryController delivery)
        {
            var pose = delivery.OwnCheckpoint;
            SetOutsidePose(data, pose.position, pose.rotation.eulerAngles.y);
            return true;
        }
        var phase = NeonPrologueData.Stage;
        if (phase is NeonPrologueData.Phase.Meeting or NeonPrologueData.Phase.Race or NeonPrologueData.Phase.Handoff or NeonPrologueData.Phase.Shopping)
        {
            var pose = NeonPrologueData.RestartPose(phase);
            SetOutsidePose(data, pose.position, pose.rotation.eulerAngles.y);
            return false;
        }
        if (villa != null && villa.InVilla)
        {
            bool exact = villa.TryCaptureInteriorState(out var interior);
            if (exact || villa.TryCaptureHouseCheckpoint(out interior))
            {
                data.insideVilla = true;
                data.interior = interior;
                data.hasVehiclePosition = false;
                return !exact;
            }
        }
        Pose checkpoint = default;
        bool current = !selection.RaceSelectionActive && (villa == null || !villa.InVilla) &&
            TryGetRoadCheckpoint(out checkpoint);
        if (!current && NeonPrologueData.Pending)
            checkpoint = lastRoadCheckpoint ?? NeonPrologueData.RestartPose(phase);
        else if (!current)
        {
            var start = NeonFastTravelPoints.All[0];
            checkpoint = lastRoadCheckpoint ?? new Pose(start.Position, Quaternion.Euler(0f, start.Heading, 0f));
        }
        data.insideVilla = false;
        data.interior = null;
        data.hasVehiclePosition = true;
        data.vehicleX = checkpoint.position.x;
        data.vehicleY = checkpoint.position.y;
        data.vehicleZ = checkpoint.position.z;
        data.vehicleYaw = checkpoint.rotation.eulerAngles.y;
        return !current;
    }

    private bool TryGetRoadCheckpoint(out Pose checkpoint)
    {
        checkpoint = default;
        if (body == null || body.isKinematic || Vector3.Dot(body.rotation * Vector3.up, Vector3.up) < .85f ||
            (tuning != null && tuning.ShopOpen)) return false;
        Vector3 position = body.position;
        if (!SupportedOutsidePosition(position.x, position.z) || !NeonWorldBounds.Playable(position) || position.y < -100f || position.y > 2000f) return false;
        Quaternion rotation = Quaternion.Euler(0f, body.rotation.eulerAngles.y, 0f);
        if (!NeonSavedPositionRestore.SafeSurface(car, body, position, rotation)) return false;
        checkpoint = new Pose(position, rotation);
        return true;
    }

    private Snapshot Capture() => CaptureAtCheckpoint(false);

    private Snapshot CaptureAtCheckpoint(bool allowHouseCheckpoint)
    {
        if (car != null) car.GetComponent<NeonVehicleOdometer>()?.Flush();
        // The active vehicle and bay roster use the live collection. Capture
        // the same ownership list even when preferences have not been flushed.
        string owned = collection.CaptureOwnershipJson();
        var data = new Snapshot { version = Version, journal = NeonMissionJournal.Current, poiLayoutRevision=NeonExactPoiLayout.ActiveRevision, ownedVehiclesJson = owned,
            activeVehicle = NeonPrologueData.Pending ? NeonPrologueData.LoanModel : selection.CheckpointVehicleId,
            insideVilla = villa != null && villa.InVilla, leaderboard = NeonRaceLeaderboard.Capture(), garageStorage=NeonVillaGarageStorage.Capture(),
            porscheGt3Rs992GrantApplied = PlayerPrefs.GetInt(GarageVehicleCollection.Gt3RsGrantKey, 0) != 0,
            gtrR35NismoGrantApplied = PlayerPrefs.GetInt(GarageVehicleCollection.NismoGrantKey, 0) != 0,
            supraA80GrantApplied = PlayerPrefs.GetInt(GarageVehicleCollection.SupraGrantKey, 0) != 0,
            amgGt63GrantApplied = PlayerPrefs.GetInt(GarageVehicleCollection.AmgGt63GrantKey, 0) != 0 };
        if (data.insideVilla)
        {
            if (!villa.TryCaptureInteriorState(out data.interior) &&
                !(allowHouseCheckpoint && villa.TryCaptureHouseCheckpoint(out data.interior)))
            {
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
                // The checkpoint resolver can use the parked vehicle and house spawn.
                // Keep the complete profile if the player closes the game at the tablet.
                if (!NeonDeveloperMode.Active) return data;
#else
                return data;
#endif
            }
        }
        else
        {
            Vector3 position = body.position;
            data.hasVehiclePosition = true;
            data.vehicleX = position.x; data.vehicleY = position.y; data.vehicleZ = position.z;
            data.vehicleYaw = body.rotation.eulerAngles.y;
        }
        var door = FindFirstObjectByType<NeonExteriorGarageDoor>();
        if (door != null) { data.hasExteriorDoorState = true; data.exteriorDoorOpen = door.RequestedOpen; }
        foreach (string id in collection.OwnedVehicleIds)
        {
            if (!ValidId(id)) continue;
            for (int i = 0; i < WorkshopCategoryCount; i++) AddIntIfPresent(data, NeonTuningProfile.LevelKey(id, i));
            foreach (int category in NeonTuningProfile.OwnedPartCategories)
                AddIntIfPresent(data, NeonTuningProfile.PartOwnershipKey(id, category));
            AddIntIfPresent(data, WorkshopPrefix + id + BaselineSuffix);
            foreach (string key in PerVehicleUpgrades) AddIntIfPresent(data, UpgradePrefix + key + id);
            foreach (string suffix in RidgeRecords) AddIntIfPresent(data, RidgeRecordPrefix + id + "." + suffix);
            AddIntIfPresent(data, NeonRingSession.RecordPrefix + id + ".lap");
            AddIntIfPresent(data, NeonVehicleOdometer.KeyPrefix + id);
        }
        foreach (string key in new[] { "Engine", "Transmission", "Tires", "Nitro" }) AddIntIfPresent(data, UpgradePrefix + key);
        AddIntIfPresent(data, TrialBestKey);
        foreach (var point in NeonFastTravelPoints.All)
            if (!point.AlwaysUnlocked) AddIntIfPresent(data, point.Key);
        CaptureWaypoint(data);
        return data;
    }
    private static void CaptureWaypoint(Snapshot data)
    {
        if (NeonCustomerDeliveryController.Active is NeonCustomerDeliveryController delivery)
        {
            var waypoint = delivery.OwnWaypoint;
            data.hasWaypoint = waypoint.Present && !waypoint.FirstDrive && !waypoint.Mission;
            data.waypointX = waypoint.Point.x;
            data.waypointZ = waypoint.Point.y;
            data.waypointLevel = (int)waypoint.Level;
            return;
        }
        // A loaded waypoint stays pending until the map has initialized. If
        // its initialization is delayed or fails, don't erase that valid
        // destination in the next snapshot merely because no map is ready.
        if (pendingWaypoint)
        {
            data.hasWaypoint = pendingHasWaypoint;
            data.waypointX = pendingWaypointPosition.x;
            data.waypointZ = pendingWaypointPosition.y;
            data.waypointLevel = pendingWaypointLevel;
        }
        else
        {
            var map = FindFirstObjectByType<NeonWorldMap>();
            if (map != null && map.HasWaypoint && !map.FirstDriveWaypoint && !map.MissionWaypoint)
            { data.hasWaypoint = true; data.waypointX = map.Waypoint.x; data.waypointZ = map.Waypoint.y; data.waypointLevel = (int)map.WaypointLevel; }
        }
    }
    private static void AddIntIfPresent(Snapshot data, string key)
    {
        bool exists = PlayerPrefs.HasKey(key);
        data.integers.Add(new Entry { key = key, exists = exists, value = exists ? PlayerPrefs.GetInt(key) : 0 });
    }

    private static void SetSnapshotInt(Snapshot data, string key, int value)
    {
        var entry = data.integers.Find(e => e.key == key);
        if (entry == null) data.integers.Add(entry = new Entry { key = key });
        entry.exists = true;
        entry.value = value;
    }

    internal bool PurchaseWorkshopParts(NeonTuningProfile profile, int[] original, int[] preview, int price, out string reason)
    {
        if (LocalGarage == null || IsIsolatedTest())
        { reason = "Teilekauf im lokalen Fahrspiel verfügbar."; return false; }
        if (!SaveReady(out reason)) return false;
        if (profile == null || tuning == null || !tuning.ShopOpen || selection.RaceSelectionActive || profile.VehicleId != selection.ActiveVehicleId)
        { reason = "Teilekauf nur in der Werkstatt verfügbar."; return false; }
        int missingRank = profile.MissingPreviewClubRank(original[0], NeonLateShift.Rank);
        if (missingRank != 0) { reason = NeonClubUnlocks.Requirement(missingRank); return false; }
        int missingCredits = collection.MissingCredits(price);
        if (missingCredits > 0)
        { reason = $"Dir fehlen {missingCredits:N0} Cr."; return false; }
        try
        {
            var data = Capture();
            var replacement = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
            var vehicle = replacement.ByModel(profile.VehicleId);
            if (vehicle == null || !replacement.TrySpend(price))
            { reason = "Teilekauf für dieses Fahrzeug nicht verfügbar."; return false; }
            profile.WritePreview(vehicle, original[0], preview[0], (key, value) => SetSnapshotInt(data, key, value));
            // Nitro, gears and turbo whistle share the normal vehicle settings keys.
            for (int i = 0; i < preview.Length; i++)
            {
                if (original[i] == preview[i]) continue;
                int setting = i == 2 ? NeonOwnedVehicle.SettingNames.Length - 1 : i;
                vehicle.settings[setting] = preview[i];
                SetSnapshotInt(data, UpgradePrefix + NeonOwnedVehicle.SettingNames[setting] + "." + vehicle.model, preview[i]);
            }
            data.ownedVehiclesJson = JsonUtility.ToJson(replacement);
            SetCheckpointLocation(data);
            WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data));
            collection.AcceptPurchase(replacement);
            PlayerPrefs.SetString(OwnershipKey, data.ownedVehiclesJson);
            reason = null;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Teilekauf: " + error.Message);
            reason = "Teilekauf konnte nicht gespeichert werden.";
            return false;
        }
    }

    internal bool CommitMission(NeonMissionJournal.State next)
    {
        if (LocalGarage == null || IsIsolatedTest() || !SaveReady(out _)) return false;
        try
        {
            Snapshot data;
            if (selection.RaceSelectionActive)
            {
                // Race cars and track-local coordinates are temporary. A completed
                // story lap commits only the journal onto the verified world save.
                if (NeonMissionJournal.Find("night-ridge")?.step != 1 ||
                    next.missions.Find(m => m.id == "night-ridge")?.step != 2 ||
                    !TryRead(PrimaryPath, out data) || !NeonMissionJournal.SameProgress(data.journal, NeonMissionJournal.Current)) return false;
            }
            else
            {
                data = Capture();
                SetCheckpointLocation(data);
            }
            data.journal = next;
            WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data));
            NeonMissionJournal.Restore(next);
            return true;
        }
        catch (Exception error) { Debug.LogWarning("Fahrtenbuch konnte nicht gespeichert werden. " + error.Message); return false; }
    }

    internal bool AwardRidgeTimedRace(int laps, string vehicle, double raw, double penalty, string classKey,
        out int credits, out bool personalBest)
    {
        credits = 0; personalBest = false;
        if (LocalGarage == null || IsIsolatedTest() || !SaveReady(out _) || !selection.RaceSelectionActive ||
            selection.ActiveVehicleId != vehicle) return false;
        try
        {
            var data = Capture();
            var replacement = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
            if (replacement.ByModel(vehicle) == null) return false;
            string recordKey = RidgeRecordPrefix + vehicle + ".race." + laps;
            int previous = PlayerPrefs.GetInt(recordKey, 0);
            int reward = NeonRaceLeaderboard.PrepareTimedRace(data.leaderboard, laps, vehicle, raw, penalty, classKey,
                previous, out int milliseconds, out bool best);
            if (reward == 0) return false;
            if (previous == 0 || milliseconds < previous) SetSnapshotInt(data, recordKey, milliseconds);
            WriteEventSettlement(data, replacement, reward);
            if (previous == 0 || milliseconds < previous) PlayerPrefs.SetInt(recordKey, milliseconds);
            PlayerPrefs.Save();
            credits = reward;
            personalBest = best;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Zeitrennen: " + error.Message);
            return false;
        }
    }

    internal bool AwardHarborDrift(string runId, int score, bool clean, out NeonDriftPayout payout)
    {
        // The controller can finish the clock outside the yard with points already banked inside.
        payout = default;
        if (LocalGarage == null || IsIsolatedTest() || !SaveReady(out _) || selection.RaceSelectionActive ||
            (tuning != null && tuning.ShopOpen) ||
            (villa != null && villa.InVilla)) return false;
        try
        {
            var data = Capture();
            bool hadGold = data.leaderboard.harborDrift.HasMedal(NeonDriftMedal.Gold);
            if (!data.leaderboard.harborDrift.TryRecord(runId, score, clean, out var result)) return false;
            var replacement = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
            var reactions = result.Medal == NeonDriftMedal.Gold && !hadGold
                ? StageCrewReactions(data, NeonCrewReactionData.EventGold, NeonCrewReactionData.HarborDrift) : null;
            WriteEventSettlement(data, replacement, result.Credits);
            PublishCrewReactions(data, reactions);
            PlayerPrefs.Save();
            payout = result;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Driftkai: " + error.Message);
            return false;
        }
    }

    private void WriteEventSettlement(Snapshot data, OwnedData replacement, int reward, bool rosterChanged = false, Pose? outside = null)
    {
        replacement.Earn(reward);
        bool grantVilla = reward > 0 && !NeonVillaGarageStorage.UsesStarterCaravan && replacement.clubCareer &&
            replacement.earnedCredits >= OwnedData.VillaThreshold && !NeonVillaGarageStorage.IsOwned(NeonMeditationVilla.PropertyId);
        if (grantVilla) SetPropertyOwned(data.garageStorage, NeonMeditationVilla.PropertyId);
        data.ownedVehiclesJson = JsonUtility.ToJson(replacement);
        if (outside is Pose pose) SetOutsidePose(data, pose.position, pose.rotation.eulerAngles.y);
        else SetCheckpointLocation(data);
        WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data));
        collection.AcceptPurchase(replacement);
        if (grantVilla || rosterChanged) NeonVillaGarageStorage.Restore(data.garageStorage, replacement.vehicleIds);
        NeonRaceLeaderboard.Restore(data.leaderboard);
        PlayerPrefs.SetString(OwnershipKey, data.ownedVehiclesJson);
    }

    internal string Purchase(NeonVehicleTrade.Quote quote)
    {
        if (SessionGarage == null || IsIsolatedTest() || quote == null || quote.IsSale)
            return "Kauf im lokalen Fahrspiel verfügbar.";
        bool prologuePurchase = NeonPrologueData.Stage == NeonPrologueData.Phase.Shopping;
        if (NeonPrologueData.Pending && (!prologuePurchase || NeonUsedCarMarket.Find(quote.OfferId, quote.Model) == null))
            return NeonPrologueData.Current.wrongPurchase;
        if (!SaveReady(out string reason)) return reason;
        if (selection.RaceSelectionActive || villa == null || villa.InVilla) return "Kauf nur am Ausstellungsfahrzeug oder beim Händler.";
        var data = Capture();
        if (!NeonVehicleTrade.TryPrepare(quote, data.ownedVehiclesJson, selection.ActiveVehicleId, out var offer, out reason)) return reason;
        int price = offer.Price;
        var replacement = JsonUtility.FromJson<OwnedData>(offer.ReplacementInventory);
        if (price <= 0 || Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(quote.Model)) == null)
            return "Dieses Fahrzeug ist zurzeit nicht lieferbar.";
        if (!replacement.TrySpend(price)) return $"Dir fehlen {price - replacement.credits:N0} Credits.";
        data.ownedVehiclesJson = JsonUtility.ToJson(replacement);
        var home = data.garageStorage.homes.Find(h => h.homeId == NeonPlayerPropertyCatalog.StarterHomeId);
        if (home == null)
        {
            home = new NeonVillaGarageStorage.Home { homeId = NeonPlayerPropertyCatalog.StarterHomeId };
            data.garageStorage.homes.Add(home);
        }
        if (!prologuePurchase && !home.vehicles.Contains(data.activeVehicle)) home.vehicles.Add(data.activeVehicle);
        home.vehicles.Add(quote.Model);
        // Stock cars must not inherit tuning from a previous career on this PC.
        int before = data.integers.Count;
        string id = quote.Model;
        for (int i = 0; i < WorkshopCategoryCount; i++) data.integers.Add(new Entry { key = NeonTuningProfile.LevelKey(id, i) });
        foreach (int category in NeonTuningProfile.OwnedPartCategories)
            data.integers.Add(new Entry { key = NeonTuningProfile.PartOwnershipKey(id, category) });
        data.integers.Add(new Entry { key = WorkshopPrefix + id + BaselineSuffix });
        if (replacement.ByModel(id).usedConditionPermille > 0) SetSnapshotInt(data, WorkshopPrefix + id + BaselineSuffix, 0);
        foreach (string prefix in PerVehicleUpgrades) data.integers.Add(new Entry { key = UpgradePrefix + prefix + id });
        foreach (string suffix in RidgeRecords) data.integers.Add(new Entry { key = RidgeRecordPrefix + id + "." + suffix });
        data.integers.Add(new Entry { key = NeonRingSession.RecordPrefix + id + ".lap" });
        int end = data.integers.Count;
        AddIntIfPresent(data, NeonVehicleOdometer.KeyPrefix + id);
        if (prologuePurchase) FinishPrologueSnapshot(data, id);
        else SetCheckpointLocation(data);
        try { WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data)); }
        catch (Exception ex) { Debug.LogWarning("Fahrzeugkauf: " + ex.Message); return "Kauf konnte nicht gespeichert werden."; }
        collection.AcceptPurchase(replacement);
        NeonVillaGarageStorage.Restore(data.garageStorage, replacement.vehicleIds);
        for (int i = before; i < end; i++)
        {
            var entry = data.integers[i];
            if (entry.exists) PlayerPrefs.SetInt(entry.key, entry.value);
            else PlayerPrefs.DeleteKey(entry.key);
        }
        PlayerPrefs.SetString(OwnershipKey, data.ownedVehiclesJson);
        PlayerPrefs.Save();
        if (prologuePurchase)
        {
            PlayerPrefs.SetString(ActiveKey, id);
            PlayerPrefs.Save();
            NeonMissionJournal.Restore(data.journal);
            car.GetComponent<NeonPrologue>()?.DeliverPurchasedCar(id);
        }
        NeonWorldAmbience.PlayMoment();
        return "Schlüssel übernommen · In deiner Garage am Tablet verfügbar.";
    }

    internal bool Sell(NeonVehicleTrade.Quote quote, out string reason)
    {
        if (LocalGarage == null || IsIsolatedTest() || quote == null || !quote.IsSale)
        { reason = "Verkauf im lokalen Fahrspiel verfügbar."; return false; }
        if (!SaveReady(out reason)) return false;
        if (selection.RaceSelectionActive || villa == null || !villa.InVilla || !selection.IsVehicleReachable(quote.Model))
        { reason = "Der Verkauf ist nur am Fahrzeug in deiner Garage möglich."; return false; }

        return SettleVehicleSale(quote, out reason);
    }

    private bool SettleVehicleSale(NeonVehicleTrade.Quote quote, out string reason)
    {
        Snapshot data;
        OwnedData replacement;
        int proceeds;
        try
        {
            data = CaptureAtCheckpoint(true);
            if (!NeonVehicleTrade.TryPrepare(quote, data.ownedVehiclesJson, data.activeVehicle, out var offer, out reason)) return false;
            proceeds = offer.Price;
            replacement = JsonUtility.FromJson<OwnedData>(offer.ReplacementInventory);
            data.ownedVehiclesJson = offer.ReplacementInventory;
            foreach (var home in data.garageStorage.homes) home.vehicles.Remove(quote.Model);
            data.integers.RemoveAll(e => IsVehicleInt(e.key, quote.Model));
            if (quote.Model == GarageVehicleCollection.Gt3RsId) data.porscheGt3Rs992GrantApplied = true;
            if (quote.Model == GarageVehicleCollection.NismoId) data.gtrR35NismoGrantApplied = true;
            if (quote.Model == GarageVehicleCollection.SupraId) data.supraA80GrantApplied = true;
            if (quote.Model == GarageVehicleCollection.AmgGt63Id) data.amgGt63GrantApplied = true;
            SetCheckpointLocation(data);
            WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data));
        }
        catch (Exception error)
        {
            Debug.LogWarning("Fahrzeugverkauf: " + error.Message);
            reason = "Verkauf konnte nicht gespeichert werden.";
            return false;
        }
        collection.AcceptPurchase(replacement);
        NeonVillaGarageStorage.Restore(data.garageStorage, replacement.vehicleIds);
        RestoreVehicleGrantMarkers(data, replacement, PlayerPrefs.SetInt);
        PlayerPrefs.SetString(OwnershipKey, data.ownedVehiclesJson);
        PlayerPrefs.Save();
        selection.RemoveParkedVehicle(quote.Model);
        NeonWorldAmbience.PlayMoment();
        reason = $"Verkauft · +{proceeds:N0} Cr";
        return true;
    }

    private static bool IsVehicleInt(string key, string model) =>
        key.StartsWith(WorkshopPrefix + model + ".", StringComparison.Ordinal) ||
        key.StartsWith(RidgeRecordPrefix + model + ".", StringComparison.Ordinal) ||
        key.StartsWith(NeonRingSession.RecordPrefix + model + ".", StringComparison.Ordinal) ||
        key == NeonVehicleOdometer.KeyPrefix + model ||
        Array.Exists(PerVehicleUpgrades, prefix => key == UpgradePrefix + prefix + model);

    private static void RestoreVehicleGrantMarkers(Snapshot data, OwnedData inventory, Action<string, int> write)
    {
        if (data.porscheGt3Rs992GrantApplied || inventory.vehicleIds.Contains(GarageVehicleCollection.Gt3RsId))
            write(GarageVehicleCollection.Gt3RsGrantKey, 1);
        if (data.gtrR35NismoGrantApplied || inventory.vehicleIds.Contains(GarageVehicleCollection.NismoId))
            write(GarageVehicleCollection.NismoGrantKey, 1);
        if (data.supraA80GrantApplied || inventory.vehicleIds.Contains(GarageVehicleCollection.SupraId))
            write(GarageVehicleCollection.SupraGrantKey, 1);
        if (data.amgGt63GrantApplied || inventory.vehicleIds.Contains(GarageVehicleCollection.AmgGt63Id))
            write(GarageVehicleCollection.AmgGt63GrantKey, 1);
    }

    internal string PurchaseProperty(string id)
    {
        var property = NeonPlayerPropertyCatalog.Find(id);
        if (property == null || property.StarterHome || LocalGarage == null || NeonVillaPresence.Active != null || IsIsolatedTest())
            return "Immobilienkauf im lokalen Fahrspiel verfügbar.";
        if (!SaveReady(out string reason)) return reason;
        var broker = car.GetComponent<NeonDestinationDialog>();
        if (broker == null || !broker.CanSign(id) || selection.RaceSelectionActive || villa == null || villa.InVilla)
            return "Lea erwartet dich am Vorplatz der Villa Stadtblick.";
        if (NeonVillaGarageStorage.IsOwned(id)) return "Dieses Haus gehört dir bereits.";
        var data = Capture();
        var inventory = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
        int price = property.ReferencePrice;
        if (!inventory.TrySpend(price)) return $"Dir fehlen {price - inventory.credits:N0} Credits.";
        SetPropertyOwned(data.garageStorage, id);
        var reactions = StageCrewReactions(data, NeonCrewReactionData.PropertyPurchase, id);
        data.ownedVehiclesJson = JsonUtility.ToJson(inventory);
        SetCheckpointLocation(data);
        try { WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data)); }
        catch (Exception error)
        {
            Debug.LogWarning("Immobilienkauf: " + error.Message);
            return "Der Kaufvertrag konnte nicht gespeichert werden.";
        }
        collection.AcceptPurchase(inventory);
        NeonVillaGarageStorage.Restore(data.garageStorage, inventory.vehicleIds);
        PublishCrewReactions(data, reactions);
        PlayerPrefs.SetString(OwnershipKey, data.ownedVehiclesJson);
        PlayerPrefs.Save();
        NeonWorldAmbience.PlayMoment();
        return "Schlüssel übernommen · " + property.Name + " gehört dir.";
    }

    private static void SetPropertyOwned(NeonVillaGarageStorage.State storage, string id)
    {
        var home = storage.homes.Find(h => h.homeId == id);
        if (home == null) storage.homes.Add(home = new NeonVillaGarageStorage.Home { homeId = id });
        home.hasOwnership = home.owned = true;
    }

    public bool HasValidSave => !IsIsolatedTest() && !IsDiagnosticRun && (TryRead(PrimaryPath, out _) || TryRead(BackupPath, out _));
    public bool TryLoad(out string message)
    {
        if (IsIsolatedTest() || IsDiagnosticRun) { message = "Laden in Testsitzung deaktiviert"; return false; }
        if ((tuning != null && tuning.ShopOpen) || !TryRead(PrimaryPath, out Snapshot data) && !TryRead(BackupPath, out data))
        { message = "Kein gültiger Spielstand verfügbar"; return false; }
        if (NeonCustomerDeliveryController.Active is NeonCustomerDeliveryController delivery && !delivery.ReturnForLoad())
        { message = NeonCustomerDeliveryData.Current.ui.restoreFailed; return false; }
        if (NeonDealerTestDrive.Active is NeonDealerTestDrive testDrive && !testDrive.ReturnForLoad())
        { message = "Beende zuerst die laufende Probefahrt."; return false; }
        bool backup = !TryRead(PrimaryPath, out _);
        // A former checkpoint/backup may contain a mileage record written
        // before an older build reset the live preference. Recover that high.
        if (TryRead(BackupPath, out Snapshot history)) MergeOdometerRecords(history);
        return ApplySnapshot(data, backup, out message);
    }
    private static void MergeOdometerRecords(Snapshot data)
    {
        bool changed = false;
        foreach (Entry entry in data.integers)
        {
            if (!entry.exists || !entry.key.StartsWith(NeonVehicleOdometer.KeyPrefix, StringComparison.Ordinal) ||
                entry.value <= PlayerPrefs.GetInt(entry.key, 0)) continue;
            PlayerPrefs.SetInt(entry.key, entry.value);
            changed = true;
        }
        if (changed) PlayerPrefs.Save();
    }
    private static bool ApplySnapshot(Snapshot data, bool backup, out string message)
    {
        if (!Validate(data)) { message = "Ungültiger Spielstand"; return false; }
        // Migrations must not mutate a caller-owned snapshot that can be reloaded.
        data = JsonUtility.FromJson<Snapshot>(JsonUtility.ToJson(data));
        NeonVehicleOdometer.FlushAll();
        // Validate the original snapshot first, then migrate retired vehicle data.
        var owned = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson);
        MigratePrologueFee(data, owned);
        if (owned.RemoveModel("gtr"))
        {
            EnsureLegacyStarter(owned);
            data.ownedVehiclesJson = JsonUtility.ToJson(owned);
            data.integers.RemoveAll(e => e.key.StartsWith(WorkshopPrefix + "gtr.", StringComparison.Ordinal) ||
                e.key.StartsWith(RidgeRecordPrefix + "gtr.", StringComparison.Ordinal) ||
                e.key.StartsWith(NeonRingSession.RecordPrefix + "gtr.", StringComparison.Ordinal) ||
                Array.Exists(PerVehicleUpgrades, prefix => e.key == UpgradePrefix + prefix + "gtr"));
        }
        if (data.activeVehicle == "gtr") data.activeVehicle = "bmw";
        // Match the released vehicle catalogue when loading older snapshots.
        if (owned.RemoveModel("bmw_m240i_f22"))
        {
            EnsureLegacyStarter(owned);
            data.ownedVehiclesJson = JsonUtility.ToJson(owned);
            data.integers.RemoveAll(e => e.key.StartsWith(WorkshopPrefix + "bmw_m240i_f22.", StringComparison.Ordinal) ||
                e.key.StartsWith(RidgeRecordPrefix + "bmw_m240i_f22.", StringComparison.Ordinal) ||
                e.key.StartsWith(NeonRingSession.RecordPrefix + "bmw_m240i_f22.", StringComparison.Ordinal) ||
                Array.Exists(PerVehicleUpgrades, prefix => e.key == UpgradePrefix + prefix + "bmw_m240i_f22"));
        }
        if (data.activeVehicle == "bmw_m240i_f22") data.activeVehicle = "bmw";
        // Remove the retired M240 only after validating the original snapshot.
        if (owned.RemoveModel("bmw_m240i_b58"))
        {
            EnsureLegacyStarter(owned);
            data.ownedVehiclesJson = JsonUtility.ToJson(owned);
        }
        if (data.activeVehicle == "bmw_m240i_b58") data.activeVehicle = "bmw";
        if (data.leaderboard != null && data.leaderboard.results != null)
            data.leaderboard.results.RemoveAll(r => r != null && r.vehicle == "bmw_m240i_b58");
        data.integers.RemoveAll(e => e.key.IndexOf("bmw_m240i_b58", StringComparison.Ordinal) >= 0 ||
            e.key == "NeonDistrict.Garage.M240iB58Granted.v1");
        // Retire the S65 (removed 24.11.2026) while preserving all other owned vehicles.
        if (owned.RemoveModel("mercedes_s65_w222"))
        {
            EnsureLegacyStarter(owned);
            data.ownedVehiclesJson = JsonUtility.ToJson(owned);
        }
        if (data.activeVehicle == "mercedes_s65_w222") data.activeVehicle = "bmw";
        data.integers.RemoveAll(e => e.key.IndexOf("mercedes_s65_w222", StringComparison.Ordinal) >= 0);
        if (data.leaderboard != null && data.leaderboard.results != null)
            data.leaderboard.results.RemoveAll(r => r != null && r.vehicle == "mercedes_s65_w222");
        // Retire RS6 from snapshots while preserving all other owned vehicles.
        if (owned.RemoveModel("audi_rs6_avant_gt"))
        {
            EnsureLegacyStarter(owned);
            data.ownedVehiclesJson = JsonUtility.ToJson(owned);
        }
        if (data.activeVehicle == "audi_rs6_avant_gt") data.activeVehicle = "bmw";
        data.integers.RemoveAll(e => e.key.IndexOf("audi_rs6_avant_gt", StringComparison.Ordinal) >= 0);
        if (data.leaderboard != null && data.leaderboard.results != null)
            data.leaderboard.results.RemoveAll(r => r != null && r.vehicle == "audi_rs6_avant_gt");
        if (!owned.clubCareer && !data.porscheGt3Rs992GrantApplied && !owned.vehicleIds.Contains(GarageVehicleCollection.Gt3RsId) &&
            MigrateGt3RsInventory(owned, false,
            Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(GarageVehicleCollection.Gt3RsId)) != null))
        {
            data.ownedVehiclesJson = JsonUtility.ToJson(owned);
            string id = GarageVehicleCollection.Gt3RsId;
            // An older checkpoint contains no settings for the new car. Clear
            // any values left by a different session when that save loads.
            for (int i = 0; i < WorkshopCategoryCount; i++) AddMissingEntry(data, NeonTuningProfile.LevelKey(id, i));
            foreach (int category in NeonTuningProfile.OwnedPartCategories) AddMissingEntry(data, NeonTuningProfile.PartOwnershipKey(id, category));
            AddMissingEntry(data, WorkshopPrefix + id + BaselineSuffix);
            foreach (string key in PerVehicleUpgrades) AddMissingEntry(data, UpgradePrefix + key + id);
        }
        // The grant marker must travel with the save as well as with local
        // preferences. Otherwise loading a post-sale save on a fresh PC can
        // grant the car again the next time the collection is initialized.
        if (!owned.clubCareer && MigrateNismoInventory(owned, data.gtrR35NismoGrantApplied,
            Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(GarageVehicleCollection.NismoId)) != null))
        {
            data.ownedVehiclesJson = JsonUtility.ToJson(owned);
            string id = GarageVehicleCollection.NismoId;
            for (int i = 0; i < WorkshopCategoryCount; i++) AddMissingEntry(data, NeonTuningProfile.LevelKey(id, i));
            foreach (int category in NeonTuningProfile.OwnedPartCategories) AddMissingEntry(data, NeonTuningProfile.PartOwnershipKey(id, category));
            AddMissingEntry(data, WorkshopPrefix + id + BaselineSuffix);
            foreach (string key in PerVehicleUpgrades) AddMissingEntry(data, UpgradePrefix + key + id);
        }
        if (!owned.clubCareer && MigrateSupraInventory(owned, data.supraA80GrantApplied,
            Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(GarageVehicleCollection.SupraId)) != null))
        {
            data.ownedVehiclesJson = JsonUtility.ToJson(owned);
            string id = GarageVehicleCollection.SupraId;
            for (int i = 0; i < WorkshopCategoryCount; i++) AddMissingEntry(data, NeonTuningProfile.LevelKey(id, i));
            foreach (int category in NeonTuningProfile.OwnedPartCategories) AddMissingEntry(data, NeonTuningProfile.PartOwnershipKey(id, category));
            AddMissingEntry(data, WorkshopPrefix + id + BaselineSuffix);
            foreach (string key in PerVehicleUpgrades) AddMissingEntry(data, UpgradePrefix + key + id);
        }
        RestoreVehicleGrantMarkers(data, owned, (key, value) => SetSnapshotInt(data, key, value));
        // Earlier v1 saves predate these unlocks. Their absence means locked,
        // not whatever happens to be in the current PlayerPrefs session.
        foreach (var point in NeonFastTravelPoints.All)
            if (!point.AlwaysUnlocked && !data.integers.Exists(entry => entry.key == point.Key))
                data.integers.Add(new Entry { key = point.Key, exists = false, value = 0 });
        foreach (string id in owned.vehicleIds)
        {
            for (int i = DrivetrainCategory; i < WorkshopCategoryCount; i++)
                AddMissingEntry(data, WorkshopPrefix + id + "." + i);
            foreach (int category in NeonTuningProfile.OwnedPartCategories)
                AddMissingEntry(data, NeonTuningProfile.PartOwnershipKey(id, category));
            AddMissingEntry(data, WorkshopPrefix + id + BaselineSuffix);
            for (int i = 3; i < PerVehicleUpgrades.Length; i++)
                AddMissingEntry(data, UpgradePrefix + PerVehicleUpgrades[i] + id);
        }
        var oldValues = new List<Entry>();
        var missing = new List<string>();
        string oldOwnership = PlayerPrefs.GetString(OwnershipKey, "");
        string oldActive = PlayerPrefs.GetString(ActiveKey, "");
        bool hadOwnership = PlayerPrefs.HasKey(OwnershipKey), hadActive = PlayerPrefs.HasKey(ActiveKey);
        var oldLeaderboard = NeonRaceLeaderboard.Capture();
        var oldStorage=NeonVillaGarageStorage.Capture();
        try
        {
            foreach (Entry entry in data.integers)
            {
                if (data.version < WorkshopRideHeightVersion &&
                    entry.key.StartsWith(WorkshopPrefix, StringComparison.Ordinal) &&
                    entry.key.EndsWith("." + NeonTuningProfile.RideHeightCategory, StringComparison.Ordinal))
                    continue;
                if (PlayerPrefs.HasKey(entry.key)) oldValues.Add(new Entry { key = entry.key, value = PlayerPrefs.GetInt(entry.key), exists = true });
                else missing.Add(entry.key);
                if (entry.key.StartsWith(NeonVehicleOdometer.KeyPrefix, StringComparison.Ordinal))
                {
                    // An odometer belongs to the vehicle's lifetime, not to
                    // the selected checkpoint. Missing/older entries cannot
                    // erase mileage driven since that checkpoint was saved.
                    int highest = Math.Max(PlayerPrefs.GetInt(entry.key, 0), entry.exists ? entry.value : 0);
                    if (highest > 0) PlayerPrefs.SetInt(entry.key, highest);
                }
                else if (entry.exists) PlayerPrefs.SetInt(entry.key, entry.value);
                else PlayerPrefs.DeleteKey(entry.key);
            }
            PlayerPrefs.SetString(OwnershipKey, data.ownedVehiclesJson);
            PlayerPrefs.SetString(ActiveKey, data.activeVehicle);
            PlayerPrefs.Save();
            pendingWaypoint = true; pendingHasWaypoint = data.hasWaypoint;
            pendingWaypointPosition = new Vector2(data.waypointX, data.waypointZ);
            pendingWaypointLevel = data.version >= 3 ? data.waypointLevel : 0;
            pendingInterior = data.version >= 3 && data.insideVilla ? data.interior : null;
            pendingDoorState = data.version >= 3 && data.hasExteriorDoorState; pendingDoorOpen = data.exteriorDoorOpen;
            pendingPosition = data.version >= 2 && data.hasVehiclePosition && !data.insideVilla;
            if (pendingPosition)
            {
                pendingVehiclePosition = new Vector3(data.vehicleX, data.vehicleY, data.vehicleZ);
                pendingVehicleYaw = data.vehicleYaw;
            }
            NeonRaceLeaderboard.Restore(data.leaderboard);
            NeonVillaGarageStorage.Restore(data.garageStorage,owned.vehicleIds);
            foreach (var odometer in FindObjectsByType<NeonVehicleOdometer>(FindObjectsSortMode.None)) odometer.ReloadReadings();
            NeonMissionJournal.Restore(data.journal);
            message = backup ? "Sicherung geladen" : "Spielstand geladen";
            return true;
        }
        catch (Exception ex)
        {
            NeonRaceLeaderboard.Restore(oldLeaderboard);
            NeonVillaGarageStorage.Restore(oldStorage,null);
            foreach (Entry entry in oldValues) PlayerPrefs.SetInt(entry.key, entry.value);
            foreach (string key in missing) PlayerPrefs.DeleteKey(key);
            if (hadOwnership) PlayerPrefs.SetString(OwnershipKey, oldOwnership); else PlayerPrefs.DeleteKey(OwnershipKey);
            if (hadActive) PlayerPrefs.SetString(ActiveKey, oldActive); else PlayerPrefs.DeleteKey(ActiveKey);
            PlayerPrefs.Save();
            message = "Laden fehlgeschlagen: " + ex.Message; return false;
        }
    }
    private static void EnsureLegacyStarter(OwnedData owned)
    {
        if (owned.vehicleIds.Contains("bmw")) return;
        owned.vehicleIds.Insert(0, "bmw");
        if (owned.format == OwnedData.CurrentFormat) owned.vehicles.Insert(0, NeonOwnedVehicle.Legacy("bmw"));
    }

    internal static bool MigrateGt3RsInventory(OwnedData owned, bool grantApplied, bool assetAvailable)
    {
        if (grantApplied || !assetAvailable || owned == null || owned.vehicleIds == null ||
            owned.vehicleIds.Contains(GarageVehicleCollection.Gt3RsId)) return false;
        if (owned.format == NeonGarageInventory.CurrentFormat) owned.Add(NeonOwnedVehicle.Stock(GarageVehicleCollection.Gt3RsId));
        else owned.vehicleIds.Add(GarageVehicleCollection.Gt3RsId);
        return true;
    }
    internal static bool MigrateNismoInventory(OwnedData owned, bool grantApplied, bool assetAvailable)
    {
        if (grantApplied || !assetAvailable || owned == null || owned.vehicleIds == null ||
            owned.vehicleIds.Contains(GarageVehicleCollection.NismoId)) return false;
        if (owned.format == NeonGarageInventory.CurrentFormat) owned.Add(NeonOwnedVehicle.Stock(GarageVehicleCollection.NismoId));
        else owned.vehicleIds.Add(GarageVehicleCollection.NismoId);
        return true;
    }
    internal static bool MigrateSupraInventory(OwnedData owned, bool grantApplied, bool assetAvailable)
    {
        if (grantApplied || !assetAvailable || owned == null || owned.vehicleIds == null ||
            owned.vehicleIds.Contains(GarageVehicleCollection.SupraId)) return false;
        if (owned.format == NeonGarageInventory.CurrentFormat) owned.Add(NeonOwnedVehicle.Stock(GarageVehicleCollection.SupraId));
        else owned.vehicleIds.Add(GarageVehicleCollection.SupraId);
        return true;
    }

    private static void AddMissingEntry(Snapshot data, string key)
    {
        if (!data.integers.Exists(entry => entry.key == key))
            data.integers.Add(new Entry { key = key, exists = false, value = 0 });
    }
    public static bool TryConsumeWaypoint(out bool hasWaypoint, out Vector2 waypoint) => TryConsumeWaypoint(out hasWaypoint, out waypoint, out _);
    public static bool TryConsumeWaypoint(out bool hasWaypoint, out Vector2 waypoint, out int level)
    {
        hasWaypoint = pendingHasWaypoint; waypoint = pendingWaypointPosition; level = pendingWaypointLevel;
        if (!pendingWaypoint) return false;
        pendingWaypoint = false; return true;
    }
    internal static bool TryConsumeDoorState(out bool open)
    {
        open = pendingDoorOpen; bool exists = pendingDoorState; pendingDoorState = false; return exists;
    }
    internal static bool TryConsumeInteriorState(out VillaGarageTransition.SavedInteriorState state)
    {
        state = pendingInterior; pendingInterior = null; return state != null;
    }
    internal static bool TryConsumeVehiclePosition(out Vector3 position, out Quaternion rotation)
    {
        position = pendingVehiclePosition; rotation = Quaternion.Euler(0f, pendingVehicleYaw, 0f);
        if (!pendingPosition) return false;
        pendingPosition = false;
        // Saves from the former 10 x 10 km world may stand outside the 7 x 7 km
        // area. Keep the save and start at home instead of over missing ground.
        if (!NeonWorldBounds.Playable(position, -20f))
        { Debug.Log("Saved vehicle position outside the 7 x 7 km world; starting at home."); return false; }
        return true;
    }
    private void ShowResult(bool success, string message)
    { LastSaveSucceeded = success; LastMessage = message; LastMessageUntil = Time.unscaledTime + 4f; }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (Time.unscaledTime >= LastMessageUntil || string.IsNullOrEmpty(LastMessage)) return;
        GUI.Box(new Rect((Screen.width - 340f) * .5f, Screen.height - 54f, 340f, 32f), LastMessage);
    }
    private void OnDestroy() { if (Instance == this) Instance = null; }

    private static bool ValidId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 80) return false;
        foreach (char c in id) if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '_') return false;
        return true;
    }
    private static bool SupportedOutsidePosition(float x, float z)
    {
        return (Mathf.Abs(x) <= 4999f && Mathf.Abs(z) <= 4999f) || NeonSuzukaSite.Contains(new Vector3(x, 0f, z));
    }
    private static bool SupportedWaypoint(float x, float z)
    {
        Rect bounds = NeonSuzukaSite.MapBounds;
        return x >= bounds.xMin && x <= bounds.xMax && z >= bounds.yMin && z <= bounds.yMax;
    }
    private static bool Validate(Snapshot data)
    {
        if (data == null || data.version < OldestVersion || data.version > Version || !ValidId(data.activeVehicle) || data.integers == null || data.integers.Count > 10000) return RejectSnapshot("snapshot header");
        if (!NeonRaceLeaderboard.Validate(data.leaderboard)) return RejectSnapshot("leaderboard");
        if (!NeonMissionJournal.Valid(data.journal)) return RejectSnapshot("mission journal");
        if (data.version >= 3 && (data.waypointLevel < 0 || data.waypointLevel > 2 ||
            (data.insideVilla && !VillaGarageTransition.IsValidInteriorState(data.interior)))) return RejectSnapshot("waypoint level or villa pose");
        if (data.version >= 2 && !data.insideVilla)
        {
            if (!data.hasVehiclePosition || !Finite(data.vehicleX) || !Finite(data.vehicleY) || !Finite(data.vehicleZ) || !Finite(data.vehicleYaw) ||
                !SupportedOutsidePosition(data.vehicleX, data.vehicleZ) || data.vehicleY < -100f || data.vehicleY > 2000f ||
                Mathf.Abs(data.vehicleYaw) > 360f) return RejectSnapshot("exterior vehicle position");
        }
        OwnedData owned;
        try { owned = JsonUtility.FromJson<OwnedData>(data.ownedVehiclesJson); } catch { return RejectSnapshot("ownership format"); }
        if (owned == null || owned.vehicleIds == null || owned.vehicleIds.Count > 300 || !owned.IsValid())
            return RejectSnapshot("ownership and active vehicle");
        var prologue = data.journal?.prologue ?? NeonPrologueData.Phase.None;
        if (prologue == NeonPrologueData.Phase.None ? !owned.vehicleIds.Contains(data.activeVehicle) :
            owned.format != OwnedData.CurrentFormat || !owned.clubCareer || owned.vehicleIds.Count != 0 ||
            data.activeVehicle != NeonPrologueData.LoanModel || data.insideVilla ||
            !ValidPrologueCredits(prologue, owned.credits))
            return RejectSnapshot("ownership and active vehicle");
        foreach (string id in owned.vehicleIds) if (!ValidId(id)) return RejectSnapshot("invalid owned vehicle ID");
        if(!NeonVillaGarageStorage.Validate(data.garageStorage,owned.vehicleIds))return RejectSnapshot("garage roster and ownership mismatch");
        if (data.hasWaypoint && (float.IsNaN(data.waypointX) || float.IsInfinity(data.waypointX) || float.IsNaN(data.waypointZ) || float.IsInfinity(data.waypointZ) ||
            !SupportedWaypoint(data.waypointX, data.waypointZ))) return RejectSnapshot("waypoint coordinates");
        var allowed = new HashSet<string>();
        foreach (string id in owned.vehicleIds)
        {
            for (int i = 0; i < WorkshopCategoryCount; i++)
                allowed.Add(data.version < WorkshopRideHeightVersion ? WorkshopPrefix + id + "." + i : NeonTuningProfile.LevelKey(id, i));
            foreach (int category in NeonTuningProfile.OwnedPartCategories)
                allowed.Add(NeonTuningProfile.PartOwnershipKey(id, category));
            allowed.Add(WorkshopPrefix + id + BaselineSuffix);
            foreach (string key in PerVehicleUpgrades) allowed.Add(UpgradePrefix + key + id);
            foreach (string suffix in RidgeRecords) allowed.Add(RidgeRecordPrefix + id + "." + suffix);
            allowed.Add(NeonRingSession.RecordPrefix + id + ".lap");
            allowed.Add(NeonVehicleOdometer.KeyPrefix + id);
        }
        foreach (string key in new[] { "Engine", "Transmission", "Tires", "Nitro" }) allowed.Add(UpgradePrefix + key);
        allowed.Add(TrialBestKey);
        allowed.Add("NeonDistrict.Garage.M240iB58Granted.v1");
        foreach (var point in NeonFastTravelPoints.All) if (!point.AlwaysUnlocked) allowed.Add(point.Key);
        var seen = new HashSet<string>();
        foreach (Entry e in data.integers)
            if (e == null || e.key == null || !allowed.Contains(e.key) || !seen.Add(e.key) || e.value < 0 ||
                e.value > (e.key.StartsWith(NeonFastTravelPoints.KeyPrefix, StringComparison.Ordinal) ? 1 :
                    e.key.StartsWith(NeonVehicleOdometer.KeyPrefix, StringComparison.Ordinal) ? int.MaxValue :
                    e.key.StartsWith(WorkshopPrefix, StringComparison.Ordinal) && e.key.EndsWith(BaselineSuffix, StringComparison.Ordinal) ? MaxBaselineUnits :
                    CatalogIntegerLimit(e.key) is int catalogLimit ? catalogLimit :
                    IsPartOwnershipKey(e.key) ? 31 :
                    e.key.StartsWith(WorkshopPrefix, StringComparison.Ordinal) && e.key.EndsWith("." + NeonTuningProfile.HandlingStyleCategory, StringComparison.Ordinal) ? NeonTuningProfile.MaxHandlingStyle :
                    e.key.StartsWith(WorkshopPrefix, StringComparison.Ordinal) && e.key.EndsWith("." + DrivetrainCategory, StringComparison.Ordinal) ? 1 :
                    e.key.StartsWith(WorkshopPrefix, StringComparison.Ordinal) &&
                        (e.key.EndsWith("." + NeonTuningProfile.DamperCategory, StringComparison.Ordinal) ||
                         e.key.EndsWith("." + NeonTuningProfile.AntiRollCategory, StringComparison.Ordinal) ||
                         e.key.EndsWith("." + NeonTuningProfile.SuperchargerCategory, StringComparison.Ordinal)) ? 3 :
                    e.key.StartsWith(WorkshopPrefix, StringComparison.Ordinal) && e.key.EndsWith(".rideHeight", StringComparison.Ordinal) ? NeonTuningProfile.MaxRideHeightLevel :
                    e.key.StartsWith(UpgradePrefix + "GearCount.", StringComparison.Ordinal) ? VehicleTuning.MaxGearCount :
                    e.key == TrialBestKey || e.key.StartsWith(RidgeRecordPrefix, StringComparison.Ordinal) || e.key.StartsWith(NeonRingSession.RecordPrefix, StringComparison.Ordinal) ? 86400000 : 8)) return RejectSnapshot("saved integer range or key");
        // Earlier version-1 snapshots predate the optional time-trial best.
        // Missing it must not invalidate the save or erase an existing best
        // when the other confirmed data is restored.
        if (!seen.Contains(TrialBestKey)) allowed.Remove(TrialBestKey);
        if (!seen.Contains("NeonDistrict.Garage.M240iB58Granted.v1")) allowed.Remove("NeonDistrict.Garage.M240iB58Granted.v1");
        foreach (var point in NeonFastTravelPoints.All)
            if (!point.AlwaysUnlocked && !seen.Contains(point.Key)) allowed.Remove(point.Key);
        allowed.RemoveWhere(key => !seen.Contains(key) && (key.StartsWith(RidgeRecordPrefix, StringComparison.Ordinal) || key.StartsWith(NeonRingSession.RecordPrefix, StringComparison.Ordinal) ||
            key.StartsWith(NeonVehicleOdometer.KeyPrefix, StringComparison.Ordinal) ||
            key.EndsWith(BaselineSuffix, StringComparison.Ordinal) || IsPartOwnershipKey(key) ||
            IsOptionalWorkshopKey(key) || IsOptionalUpgradeKey(key)));
        return seen.SetEquals(allowed) || RejectSnapshot("required saved keys missing");
    }
    private static bool RejectSnapshot(string reason)
    {
        if (IsDiagnosticRun) Debug.LogWarning("Snapshot validation rejected: " + reason);
        return false;
    }
    private static bool IsOptionalWorkshopKey(string key)
    {
        if (!key.StartsWith(WorkshopPrefix, StringComparison.Ordinal)) return false;
        for (int i = DrivetrainCategory; i < WorkshopCategoryCount; i++)
            if (key.EndsWith("." + i, StringComparison.Ordinal)) return true;
        return false;
    }
    private static int? CatalogIntegerLimit(string key)
    {
        if (!key.StartsWith(WorkshopPrefix, StringComparison.Ordinal) ||
            !int.TryParse(key.AsSpan(key.LastIndexOf('.') + 1), out int item) || !NeonWorkshopCatalog.Contains(item))
            return null;
        int count = NeonWorkshopCatalog.Get(item).Variants.Length;
        return IsPartOwnershipKey(key) ? (1 << count) - 1 : count;
    }

    private static bool IsPartOwnershipKey(string key) =>
        key.StartsWith(WorkshopPrefix, StringComparison.Ordinal) && key.Contains(".owned.");
    private static bool IsOptionalUpgradeKey(string key)
    {
        for (int i = 3; i < PerVehicleUpgrades.Length; i++)
            if (key.StartsWith(UpgradePrefix + PerVehicleUpgrades[i], StringComparison.Ordinal)) return true;
        return false;
    }
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static string Hash(string payload)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-", "");
    }
    private static void NormalizePoiCoordinates(Snapshot data)
    {
        if(!NeonExactPoiLayout.Enabled||data==null||data.poiLayoutRevision>=NeonExactPoiLayout.Revision)return;
        data.interior=NeonExactPoiLayout.MigrateInterior(data.interior);
        if(data.hasVehiclePosition&&!data.insideVilla)
        {
            Vector3 p=NeonExactPoiLayout.MigrateLegacyOutsidePosition(new Vector3(data.vehicleX,data.vehicleY,data.vehicleZ),data.poiLayoutRevision);
            data.vehicleX=p.x;data.vehicleY=p.y;data.vehicleZ=p.z;
        }
        if(data.hasWaypoint)
        {
            Vector3 p=NeonExactPoiLayout.MigrateLegacyOutsidePosition(new Vector3(data.waypointX,1,data.waypointZ),data.poiLayoutRevision);
            data.waypointX=p.x;data.waypointZ=p.z;
        }
        data.poiLayoutRevision=NeonExactPoiLayout.Revision;
    }
    private static bool TryRead(string path, out Snapshot data)
    {
        data = null;
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 2 * 1024 * 1024) return false;
            var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(path, Encoding.UTF8));
            if (envelope == null || envelope.version < OldestVersion || envelope.version > Version || string.IsNullOrEmpty(envelope.payload) || envelope.sha256 != Hash(envelope.payload)) return false;
            Snapshot candidate = JsonUtility.FromJson<Snapshot>(envelope.payload);
            NormalizePoiCoordinates(candidate);
            if (!Validate(candidate) || candidate.version != envelope.version) return false;
            data = candidate; return true;
        }
        catch { return false; }
    }
    private static void WriteVerified(string primary, string backup, string payload)
    {
        var candidate = JsonUtility.FromJson<Snapshot>(payload);
        if (!Validate(candidate)) throw new IOException("Ungültiger Spielstand");
        var envelope = new Envelope { version = candidate.version, payload = payload, sha256 = Hash(payload) };
        WriteCheckedFile(primary, backup, JsonUtility.ToJson(envelope), path => TryRead(path, out _));
    }

    private static void WriteCheckedFile(string primary, string backup, string content, Func<string, bool> readable)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(primary));
        string temp = primary + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            if (!readable(temp)) throw new IOException("Prüfung der temporären Sicherung fehlgeschlagen");
            if (!File.Exists(primary)) File.Move(temp, primary);
            else if (readable(primary)) File.Replace(temp, primary, backup);
            else File.Replace(temp, primary, null); // never replace a valid backup with corrupt primary
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
