#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Per-car workshop installation, preview and station transitions.
[DefaultExecutionOrder(32000)]
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed partial class VehicleTuning : MonoBehaviour
{
    public enum Upgrade { Engine, Transmission, Tires, Nitro }
    private const string KeyPrefix = "NeonDistrict.VehicleTuning.";
    private readonly int[] levels = new int[4];
    private PrototypeCarController car;
    private VillaVehicleSelection vehicleSelection;
    private string popAndBangVehicleId;
    private bool popAndBangEnabled;
    private string turboWhistleVehicleId;
    private bool turboWhistleEnabled;
    private int popAndBangCount = 3, popAndBangStrength = 3, popAndBangFlames = 3;
    private string gearCountVehicleId;
    private int gearCount = 6;
    private string nitroVehicleId;
    private int vehicleNitroLevel;
    public const int MinGearCount = 3;
    public const int MaxGearCount = 9;
    private NeonTuningProfile profile;
    private Rigidbody body;
    private Camera shopCamera;
    private PrototypeFollowCamera follow;
    private bool followEnabled, bodyKinematic;
    private CursorLockMode savedCursorLock;
    private bool savedCursorVisible;
    private Vector3 cameraPosition;
    private Quaternion cameraRotation;
    private float cameraFov, cameraNear;
    private float yaw = 145f, pitch = 14f, distance = 7.5f;
    private float targetYaw = 145f, targetPitch = 14f, targetDistance = 7.5f;
    private bool orbitDrag;
    private Vector3 focusLocal = new Vector3(0f, .3f, 0f), targetFocusLocal = new Vector3(0f, .3f, 0f);
    private int selected;
    private Vector3 workshopEntryPosition;
    private Quaternion workshopEntryRotation;
    private int workshopEntryRideLevel;
    private bool stationPresentation;
    private float stationRevealUntil;
    private enum WorkshopPhase { Ready, Prepare, FadeOut, Position, FadeIn }
    private WorkshopPhase workshopPhase;
    private int requestedCategory;
    private int workshopStation, requestedStation;
    private int queuedCategory = -1, queuedStation = -1;
    private bool queuedDynoStart, startDynoAfterArrival, dynoReturnRequested, showDynoResults, workshopPositioned;
    private bool confirmedDynoStartPending;
    private float confirmedDynoStartDeadline;
    private bool exitHandoff;
    private Vector3 exitPosition;
    private Quaternion exitRotation;
    private readonly Collider[] workshopExitHits = new Collider[64];
    private bool closingWorkshop, confirmWorkshopClose;
    private float transitionFade;
    private string workshopVehicleId;
    private readonly NeonWorkshopDyno workshopDyno = new NeonWorkshopDyno();
    private PowertrainMetrics runMetrics;
    private float runRatio;
    private string transitionMessage;
    public bool WorkshopTransitioning => ShopOpen && (workshopPhase != WorkshopPhase.Ready || dynoReturnRequested);
    public NeonWorkshopDyno Dyno => workshopDyno;
    public int WorkshopStationIndex => workshopStation;
    public void RequestWorkshopClose(bool confirm) => CloseShop(confirm);
    private bool HasUnconfirmedDynoSetup()
    {
        if (profile == null) return true;
        PowertrainSetup shown = comparing && hasPreviewPowertrainState
            ? previewPowertrainState : profile.BuildPowertrainSetup(false);
        int drive = comparing && previewLevels != null && previewLevels.Length > NeonTuningProfile.DrivetrainCategory
            ? previewLevels[NeonTuningProfile.DrivetrainCategory] : profile.GetLevel(NeonTuningProfile.DrivetrainCategory);
        return !shown.Equals(profile.BuildPowertrainSetup(true)) ||
            drive != profile.GetSavedLevel(NeonTuningProfile.DrivetrainCategory) || settingPreview[1] != settingOriginal[1];
    }
    public void StartDynoRun()
    {
        if (!ShopOpen || mainCategory!=1 || WorkshopTransitioning || workshopDyno.IsActive) return;
        if (!ridePreviewReady)
        {
            notice = "Prüfstand: Fahrzeugräder nicht verfügbar"; noticeUntil = Time.time + 4f;
            return;
        }
        if (HasUnconfirmedDynoSetup())
        {
            notice = "Motor und Antrieb zuerst übernehmen oder abbrechen"; noticeUntil = Time.time + 4f;
            return;
        }
        if (car.PowertrainChangePending || car.DrivetrainChangePending)
        {
            notice = "Antrieb wird übernommen · bitte kurz warten"; noticeUntil = Time.time + 3f;
            return;
        }
        noticeUntil=0f;
        showDynoResults=false;
        if(workshopStation!=1) { RequestWorkshopStation(1,1,true); return; }
        BeginDynoRun();
    }
    private void BeginDynoRun()
    {
        if(!ShopOpen || workshopStation!=1 || WorkshopTransitioning || workshopDyno.IsActive) return;
        dynoReturnRequested=false;
        // Measure the configuration actually installed by the physics controller,
        // never a candidate that is still waiting for a safe physics boundary.
        if (!ridePreviewReady || HasUnconfirmedDynoSetup() || car.PowertrainChangePending || car.DrivetrainChangePending)
        {
            notice = !ridePreviewReady ? "Prüfstand: Fahrzeugräder nicht verfügbar" : "Motor und Antrieb zuerst übernehmen oder abbrechen";
            noticeUntil = Time.time + 4f;
            RequestWorkshopStation(1,0,false);
            return;
        }
        runMetrics=car.AppliedPowertrain;
        if (runMetrics==null) { RequestWorkshopStation(1,0,false); return; }
        float gear=Mathf.Abs(car.ActiveGearRatio);
        if(gear<.1f) gear=car.ActivePhysicsProfile.forwardRatios[Mathf.Min(2,car.ActivePhysicsProfile.forwardRatios.Length-1)];
        runRatio=Mathf.Clamp(gear*Mathf.Abs(car.ActiveFinalDriveRatio),.1f,50f);
        workshopDyno.DrivenWheelCount=car.CurrentDrivetrain==PrototypeCarController.DrivetrainMode.Awd ? 4 : 2;
        workshopDyno.StartRun();
    }
    // The button explicitly confirms the current preview. Wait for the shared
    // physics controller to apply it before moving to the dynamometer.
    private void ConfirmAndStartDyno()
    {
        if (!ShopOpen || WorkshopTransitioning || workshopDyno.IsActive || !ridePreviewReady) return;
        if (!FinishWorkshopPreview(true)) return;
        confirmedDynoStartPending = true;
        confirmedDynoStartDeadline = Time.unscaledTime + 5f;
        notice = "Tuning wird übernommen · Prüfstand startet"; noticeUntil = Time.time + 4f;
    }
    public void StopDynoRun(bool abort)
    {
        workshopDyno.StopRun(abort);
        if(ShopOpen && workshopStation==1) {
            dynoReturnRequested=true;
            transitionMessage="Prüfstand läuft aus · zurück zum Showroom";
        }
    }
    public void ReturnToWorkshopCenter()
    {
        if(!ShopOpen || WorkshopTransitioning || closingWorkshop) return;
        if(workshopStation==1) showDynoResults=workshopDyno.Samples.Count>0;
        RequestWorkshopStation(mainCategory==3 ? 0 : mainCategory,0,false);
    }

    public void ApplyWorkshopPreview() => FinishWorkshopPreview(true);
    public void CancelWorkshopPreview() => FinishWorkshopPreview(false);
    private bool TryPayForWorkshopPreview(out string reason)
    {
        reason = null;
        if (comparing) SetComparison(false);
        if (profile == null || NeonSaveSystem.LocalGarage == null) return true;
        int missingRank = profile.MissingPreviewClubRank(settingOriginal[0], NeonLateShift.Rank);
        if (missingRank != 0) { reason = NeonClubUnlocks.Requirement(missingRank); return false; }
        int price = WorkshopPreviewPrice;
        return price == 0 || NeonSaveSystem.Instance.PurchaseWorkshopParts(profile, settingOriginal, settingPreview, price, out reason);
    }

    private bool FinishWorkshopPreview(bool confirm, bool keepStation = false)
    {
        if(!ShopOpen || WorkshopTransitioning || workshopDyno.IsActive || profile==null) return false;
        if (confirm && !TryPayForWorkshopPreview(out string reason))
        {
            notice = reason; noticeUntil = Time.time + 4f;
            return false;
        }
        if (comparing) SetComparison(false);
        RestoreRidePreview();
        if(confirm) {
            profile.Commit(settingOriginal[0], settingPreview[0]);
            SetUpgradeLevel(Upgrade.Nitro,settingPreview[0]); SetGearCount(settingPreview[1]);
            SetTurboWhistleEnabled(settingPreview[2]!=0);
            for(int i=0;i<settingOriginal.Length;i++) settingOriginal[i]=settingPreview[i];
        } else {
            profile.Cancel();
            for(int i=0;i<settingOriginal.Length;i++) settingPreview[i]=settingOriginal[i];
        }
        profile.BeginPreview();
        installedPowertrainAtOpen=car.AppliedPowertrain;
        savedPartsMetrics=profile.SavedPowertrainMigrated ? car.PreviewPowertrain(WorkshopPowertrain(true)) : car.PowertrainChangePending ? SavedLegacyPowertrain() : installedPowertrainAtOpen;
        previewMetricsReady=false;
        BeginRidePreview();
        UpdateRidePreview();
        if(workshopStation!=0 && !keepStation) ReturnToWorkshopCenter();
        return true;
    }

    private int mainCategory;
    private bool showDetails;
    private const int NitroItem = NeonTuningProfile.CategoryCount;
    private const int GearsItem = NitroItem + 1, WhistleItem = NitroItem + 2;
    private const int SuperchargerItem = NeonTuningProfile.SuperchargerCategory;
    // Values >= CategoryCount are the existing non-profile settings.
    private static readonly int[][] MenuGroups = {
        new[] { 0, 1, 2, 3, 4, 5, 6, 8, 12, 13, 14, 15 },
        new[] { 30, 29, WhistleItem },
        new[] { NeonTuningProfile.HandlingStyleCategory, 9, 21, NeonTuningProfile.DamperCategory, NeonTuningProfile.AntiRollCategory, 23 },
        new[] { 10, 11, 7, 8, 12, 15 },
        new[] { 20, NeonTuningProfile.HandbrakeAdjustment },
        new[] { NeonTuningProfile.DrivetrainCategory, GearsItem, 19, NeonTuningProfile.DifferentialAdjustment }
    };
    private bool performanceTab;
    private bool settingsTab;
    private readonly string[] settingNames = { "Nitro", "Anzahl Gänge", "Turbo-Zischen" };
    private readonly int[] settingOriginal = new int[3];
    private readonly int[] settingPreview = new int[3];
    private Vector2 scroll;
    private bool comparing;
    private float shopAudioThrottle;
#if UNITY_EDITOR
    private float? validationDynoThrottle;
    public void SetWorkshopValidationThrottle(float? value)
    {
        if(!UnityEditor.SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)) throw new System.InvalidOperationException("Validation input requires isolated preferences");
        validationDynoThrottle=value;
    }
#endif
    private float shopAudioRpm = 850f;
    private bool interiorView;
    private int[] previewLevels;
    private PowertrainSetup previewPowertrainState;
    private bool hasPreviewPowertrainState;
    private GUIStyle titleStyle, bodyStyle, smallStyle, valueStyle, buttonStyle, selectedStyle;
    private PowertrainMetrics installedPowertrainAtOpen, savedPartsMetrics, previewPartsMetrics;
    private PowertrainSetup livePowertrainSetup;
    private PowertrainMetrics livePowertrainMetrics;
    private PowertrainSetup cachedPreviewSetup;
    private bool previewMetricsReady;
    private bool cachedEstimateComparing;
    private float cachedEstimateMass;
    private int cachedEstimateGears, cachedEstimateNitro;
    private IdealPerformance previewEstimate, installedEstimate;
    private PowertrainMetrics cachedInstalledEstimateMotor;
    private int cachedInstalledEstimateGears, cachedInstalledEstimateNitro;
    private float cachedInstalledEstimateMass, cachedInstalledEstimateGrip, cachedEstimateGrip;
    private struct IdealPerformance { public float zeroTo100, zeroTo160, quarterTime, quarterSpeed, topSpeed; public bool gearingLimited; }
    private readonly Transform[] ridePreviewWheels = new Transform[4];
    private readonly Vector3[] ridePreviewWheelWorld = new Vector3[4];
    private Vector3 ridePreviewBodyPosition;
    private Quaternion ridePreviewBodyRotation;
    private int ridePreviewBaseLevel, ridePreviewAppliedLevel;
    private bool ridePreviewReady;
    private NeonWorkshopStations workshopStations;
    private readonly Transform[] dynoWheelRoll = new Transform[4];
    private readonly Quaternion[] dynoWheelBaseRotation = new Quaternion[4];
    private readonly Vector3[] dynoWheelAxis = new Vector3[4];
    private readonly float[] presentationWheelRadius = new float[4];
    private readonly float[] dynoWheelAngles = new float[4];
    private float dynoSurfaceSpeed;
    public float WorkshopDynoSpeed => dynoSurfaceSpeed;
    public float WorkshopWheelRadius(int index) => presentationWheelRadius[index];
    public Vector3 WorkshopWheelCenter(int index) => ridePreviewWheels[index] != null ? ridePreviewWheels[index].position : ridePreviewWheelWorld[index];
    private bool workshopVisitUsed;
    private Vector3 previousWorkshopPosition;
    private bool previousWorkshopPositionValid;
    private float previousWorkshopSpeed;
    private Volume workshopExposure;
    private VolumeProfile workshopExposureProfile;
    private UniversalAdditionalCameraData workshopCameraData;
    private bool workshopPreviousPostProcessing;
    private string notice;
    private float noticeUntil;

    public int EngineLevel => NeonCustomerDeliveryController.LoanRunning ? 0 : levels[0];
    public int TransmissionLevel => NeonCustomerDeliveryController.LoanRunning ? 0 : levels[1];
    public int TireLevel => NeonCustomerDeliveryController.LoanRunning ? 0 : levels[2];
    public int NitroLevel
    {
        get
        {
            if (NeonCustomerDeliveryController.LoanRunning) return 0;
            string id = CurrentVehicleId;
            if (nitroVehicleId != id)
            {
                nitroVehicleId = id;
                vehicleNitroLevel = Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix + "Nitro." + id, levels[3]), 0, 3);
            }
            return vehicleNitroLevel;
        }
    }
    public int GearCount
    {
        get
        {
            if (NeonPrologueData.IsLoan(CurrentVehicleId) || NeonCustomerDeliveryController.LoanRunning)
                return NeonVehicleCalibration.ForVehicle(CurrentVehicleId).forwardRatios.Length;
            RefreshGearCount();
            return gearCount;
        }
    }
    public float EngineMultiplier => 1f + 0.35f * EngineLevel;
    // Display the same installed ECU ceiling used by driving and nitro.
    public float MaxSpeedKmh => car != null && car.AppliedPowertrainSetup.HasValue
        ? car.AppliedPowertrain.ElectronicLimitKmh : LegacyMaxSpeedKmh;
    internal float LegacyMaxSpeedKmh => NeonVehicleCalibration.ForVehicle(CurrentVehicleId)
        .LegacySpeedLimit(TransmissionLevel, GetComponent<NeonTuningProfile>()?.GetLevel(19) ?? 0);
    public float TireGripMultiplier
    {
        get
        {
            var installed = GetComponent<NeonTuningProfile>();
            float legacy = installed?.UsedCondition > 0 ? 0f : .10f * TireLevel;
            return 1f + legacy + (installed?.CurrentTireGripBonus ?? 0f);
        }
    }
    public bool ShopOpen { get; private set; }
    public int ShopCategoryIndex => mainCategory;
    public void PreviewWorkshopCategory(int category) { if (ShopOpen) SelectMainCategory(category); }
    public bool ShopInteriorView => ShopOpen && interiorView;
    // A sound-only preview: the parked car and its real engine state stay untouched.
    public bool AudioRunning => ShopOpen || (car != null && car.EngineRunning);
    public float AudioThrottle => ShopOpen ? (workshopStation==1 ? workshopDyno.EffectiveThrottle : shopAudioThrottle) : car != null ? car.ThrottleInput : 0f;
    public float AudioRpm => ShopOpen ? (workshopStation==1 ? workshopDyno.EngineRpm : shopAudioRpm) : car != null ? car.EngineRpm : 0f;
    public bool AudioPopAndBangEnabled => false;
    public int AudioPopAndBangCount => PopAndBangCount;
    public int AudioPopAndBangStrength => PopAndBangStrength;
    public int AudioPopAndBangFlames => PopAndBangFlames;
    public bool TurboWhistleAvailable { get; private set; }
    public bool AudioTurboWhistleEnabled =>
        (profile == null || profile.GetLevel(SuperchargerItem) == 0) &&
        (ShopOpen ? (comparing ? settingOriginal[2] : settingPreview[2]) != 0 : TurboWhistleEnabled);
    public bool TurboWhistleEnabled
    {
        get
        {
            string id = CurrentVehicleId;
            if (turboWhistleVehicleId != id)
            {
                turboWhistleVehicleId = id;
                turboWhistleEnabled = PlayerPrefs.GetInt(KeyPrefix + "TurboWhistle." + id, 0) != 0;
            }
            return turboWhistleEnabled;
        }
    }

    public void SetTurboWhistleEnabled(bool enabled)
    {
        bool current = TurboWhistleEnabled;
        if (current == enabled) return;
        turboWhistleEnabled = enabled;
        PlayerPrefs.SetInt(KeyPrefix + "TurboWhistle." + turboWhistleVehicleId, enabled ? 1 : 0);
        PlayerPrefs.Save();
        NeonSaveSystem.RequestAutosave();
    }
    public bool PopAndBangAvailable => false;
    public bool PopAndBangEnabled
    {
        get
        {
            RefreshPopAndBangSetting();
            return PopAndBangAvailable && popAndBangEnabled;
        }
    }

    public int PopAndBangCount { get { RefreshPopAndBangSetting(); return popAndBangCount; } }
    public int PopAndBangStrength { get { RefreshPopAndBangSetting(); return popAndBangStrength; } }
    public int PopAndBangFlames { get { RefreshPopAndBangSetting(); return popAndBangFlames; } }

    private string CurrentVehicleId
    {
        get
        {
            if (vehicleSelection == null) vehicleSelection = GetComponent<VillaVehicleSelection>();
            return vehicleSelection == null ? "bmw" : vehicleSelection.ActiveVehicleId;
        }
    }

    private void RefreshGearCount()
    {
        string id = CurrentVehicleId;
        if (gearCountVehicleId == id) return;
        gearCountVehicleId = id;
        // New/unconfigured vehicles use their assumed stock transmission.
        // A previously saved custom count always wins and is never overwritten.
        int stockCount = id == "c63_coupe" || id == MercedesAmgGt63Visuals.Id ? 9 : (id == "bmw_m4_g82" || id == "bmw_m8_f92" || id == "bmw_m5_f90" || id == "porsche_911_turbo_s") ? 8 : (id == "lamborghini_svj" || id == "bugatti_chiron" || id == "porsche_911_gt2_rs" || id == "audi_r8_v10_gt" || id == "ferrari_laferrari") ? 7 : 6;
        gearCount = Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix + "GearCount." + id, stockCount), MinGearCount, MaxGearCount);
    }

    public void SetGearCount(int count)
    {
        if (NeonCustomerDeliveryController.LoanRunning) return;
        RefreshGearCount();
        int next = Mathf.Clamp(count, MinGearCount, MaxGearCount);
        if (gearCount == next) return;
        gearCount = next;
        PlayerPrefs.SetInt(KeyPrefix + "GearCount." + gearCountVehicleId, next);
        PlayerPrefs.Save();
        NeonSaveSystem.RequestAutosave();
    }

    private static bool IsPopAndBangVehicle(string id) => id == "bmw" || id == "bmw_m4_f82" || id == "bmw_m4_g82" || id == "c63_coupe";

    private void RefreshPopAndBangSetting()
    {
        string id = CurrentVehicleId;
        if (popAndBangVehicleId == id) return;
        popAndBangVehicleId = id;
        popAndBangEnabled = PlayerPrefs.GetInt(KeyPrefix + "PopAndBang." + id, 0) != 0;
        popAndBangCount = Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix + "PopAndBangCount." + id, 3), 1, 5);
        popAndBangStrength = Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix + "PopAndBangStrength." + id, 3), 1, 5);
        popAndBangFlames = Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix + "PopAndBangFlames." + id, 3), 0, 5);
    }

    public void SetPopAndBangEnabled(bool enabled)
    {
        RefreshPopAndBangSetting();
        if (!PopAndBangAvailable || popAndBangEnabled == enabled) return;
        popAndBangEnabled = enabled;
        PlayerPrefs.SetInt(KeyPrefix + "PopAndBang." + popAndBangVehicleId, enabled ? 1 : 0);
        PlayerPrefs.Save();
        NeonSaveSystem.RequestAutosave();
    }

    public void SetPopAndBangCount(int value)
    {
        RefreshPopAndBangSetting();
        int next = Mathf.Clamp(value, 1, 5);
        if (!PopAndBangAvailable || popAndBangCount == next) return;
        popAndBangCount = next;
        PlayerPrefs.SetInt(KeyPrefix + "PopAndBangCount." + popAndBangVehicleId, next);
        PlayerPrefs.Save();
        NeonSaveSystem.RequestAutosave();
    }

    public void SetPopAndBangStrength(int value)
    {
        RefreshPopAndBangSetting();
        int next = Mathf.Clamp(value, 1, 5);
        if (!PopAndBangAvailable || popAndBangStrength == next) return;
        popAndBangStrength = next;
        PlayerPrefs.SetInt(KeyPrefix + "PopAndBangStrength." + popAndBangVehicleId, next);
        PlayerPrefs.Save();
        NeonSaveSystem.RequestAutosave();
    }

    public void SetPopAndBangFlames(int value)
    {
        RefreshPopAndBangSetting();
        int next = Mathf.Clamp(value, 0, 5);
        if (!PopAndBangAvailable || popAndBangFlames == next) return;
        popAndBangFlames = next;
        PlayerPrefs.SetInt(KeyPrefix + "PopAndBangFlames." + popAndBangVehicleId, next);
        PlayerPrefs.Save();
        NeonSaveSystem.RequestAutosave();
    }

    private void Awake()
    {
        TurboWhistleAvailable = Resources.Load<AudioClip>("VehicleAudio/TurboBlowOff") != null;
        car = GetComponent<PrototypeCarController>();
        for (int i = 0; i < levels.Length; i++)
            levels[i] = Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix + (Upgrade)i, 0), 0, 3);
        body = GetComponent<Rigidbody>();
        if(GetComponent<NeonWorkshopMachineAudio>()==null) gameObject.AddComponent<NeonWorkshopMachineAudio>();
    }

    public void SetUpgradeLevel(Upgrade upgrade, int level)
    {
        if (NeonCustomerDeliveryController.LoanRunning) return;
        int index = (int)upgrade;
        if (index < 0 || index >= levels.Length) return;
        int next = Mathf.Clamp(level, 0, 3);
        if (upgrade == Upgrade.Nitro)
        {
            if (NitroLevel == next) return;
            vehicleNitroLevel = next;
            PlayerPrefs.SetInt(KeyPrefix + "Nitro." + nitroVehicleId, next);
            PlayerPrefs.Save();
            NeonSaveSystem.RequestAutosave();
            return;
        }
        if (levels[index] == next) return;
        levels[index] = next;
        PlayerPrefs.SetInt(KeyPrefix + upgrade, next);
        PlayerPrefs.Save();
        NeonSaveSystem.RequestAutosave();
    }

    private bool CanOpen() => CanOpenAt(false);

    private bool CanOpenAt(bool crossedEntrance)
    {
        if (NeonPrologueData.Pending || NeonCustomerDeliveryController.LoanRunning) return false;
        var villa = GetComponent<VillaGarageTransition>();
        var walker = GetComponent<GarageFirstPerson>();
        var lift = GetComponent<GarageWorkshopInteractions>();
        bool atBench = walker != null && walker.IsOnFoot && walker.PlayerTransform != null &&
            !walker.VehicleMenuOpen && NeonTuningWorkshop.IsAtWorkBench(walker.PlayerTransform.position);
        return car != null && body != null &&
            (walker == null || !walker.IsOnFoot || car.SpeedKmh < 3f) &&
            (villa == null || !villa.InVilla) && (walker == null || !walker.IsOnFoot || atBench) &&
            (lift == null || !lift.LiftRaised) && (crossedEntrance || NeonTuningWorkshop.IsAtEntrance(transform.position));
    }

    private bool ShouldShowWorkshopPrompt()
    {
        var villa = GetComponent<VillaGarageTransition>();
        var walker = GetComponent<GarageFirstPerson>();
        return !ShopOpen && !NeonCustomerDeliveryController.LoanRunning && (villa == null || !villa.InVilla) && NeonTuningWorkshop.IsAtEntrance(transform.position) &&
            (walker == null || !walker.IsOnFoot || (walker.PlayerTransform != null &&
             NeonTuningWorkshop.IsAtWorkBench(walker.PlayerTransform.position)));
    }

    private void Update()
    {
        if (!ShopOpen)
        {
            var walker = GetComponent<GarageFirstPerson>();
            Vector3 p = transform.position;
            bool nearBay = Vector3.Distance(p, NeonTuningWorkshop.BayCenter) < 18f;
            if (!nearBay) workshopVisitUsed = false;
            bool seated = walker == null || !walker.IsOnFoot;
            // Guard against unrelated teleports, while allowing any genuine
            // speed including crossing the full bay between two frames.
            float currentSpeed = body.linearVelocity.magnitude;
            float maxTravel = Mathf.Max(currentSpeed, previousWorkshopSpeed) * Mathf.Max(Time.unscaledDeltaTime, Time.fixedDeltaTime) * 1.5f + 3f;
            bool crossed = previousWorkshopPositionValid &&
                Vector3.Distance(previousWorkshopPosition, p) <= maxTravel &&
                NeonTuningWorkshop.CrossedEntrance(previousWorkshopPosition, p);
            previousWorkshopPosition = p; previousWorkshopSpeed = currentSpeed; previousWorkshopPositionValid = true;
            if (seated && !workshopVisitUsed && !NeonPauseMenu.IsPaused && Time.timeScale > 0f &&
                (NeonTuningWorkshop.IsAtEntrance(p) || crossed) && TryOpenShopAt(crossed)) return;
            if (!seated && Input.GetKeyDown(NeonInputBindings.Key(NeonInputBindings.Action.Interact))) TryOpenShop();
            return;
        }
        if (profile == null || CurrentVehicleId != workshopVehicleId) { FinishCloseShop(false); return; }
        if (confirmedDynoStartPending && !WorkshopTransitioning && !closingWorkshop)
        {
            if (!car.PowertrainChangePending && !car.DrivetrainChangePending)
            {
                confirmedDynoStartPending = false;
                StartDynoRun();
            }
            else if (Time.unscaledTime >= confirmedDynoStartDeadline)
            {
                confirmedDynoStartPending = false;
                notice = "Antrieb noch nicht bereit · bitte erneut starten"; noticeUntil = Time.time + 4f;
            }
        }
        shopAudioThrottle = !NeonPauseMenu.IsPaused && Time.timeScale > 0f &&
            Input.GetKey(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward)) ? 1f : 0f;
#if UNITY_EDITOR
        if(validationDynoThrottle.HasValue) shopAudioThrottle=Mathf.Clamp01(validationDynoThrottle.Value);
#endif
        float previewTargetRpm = Mathf.Lerp(850f, Mathf.Max(850f, car.MaxEngineRpm), shopAudioThrottle);
        float previewRpmRate = shopAudioThrottle > 0f ? 3600f : 3000f;
        shopAudioRpm = Mathf.MoveTowards(shopAudioRpm, previewTargetRpm, previewRpmRate * Time.deltaTime);
        if (WorkshopTransitioning) return;
        if (HandleWorkshopNavigation()) return;
        if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShopPreset1)) SetViewPreset(0);
        if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShopPreset2)) SetViewPreset(1);
        if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShopPreset3)) SetViewPreset(2);
        if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShopPreset4)) SetViewPreset(3);
        if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShopPreset5)) SetViewPreset(4);
    }

    private Vector2 orbitPointer;
    private bool PointerOverWorkshopMenu(Vector2 screenPoint)
    {
        if(VisualWorkshopOpen)return VisualPointerOverMenu(screenPoint);
        float fit = WorkshopUiScale;
        Vector2 point = (screenPoint - WorkshopUiOffset(fit)) / fit;
        if (workshopPage == WorkshopPage.Sliders)
            return point.x >= 1210f || mainCategory != 1 && WorkshopPartsButton.Contains(point);
        if (workshopPage == WorkshopPage.Root) return point.x >= 1210f;
        if (IsWorkshopCarousel) return point.y >= 245f;
        if (workshopPage == WorkshopPage.Detail && mainCategory != 3) return true;
        return point.x < 700f || point.y > 946f;
    }

    // IMGUI retains queued mouse gestures even when down/up arrive in one frame.
    private void HandleWorkshopCameraGesture()
    {
        if(VisualWorkshopOpen){HandleVisualCameraGesture();return;}
        Event e = Event.current;
        if (e == null || WorkshopTransitioning) { orbitDrag = false; return; }
        bool mouse = e.button == 0 || e.button == 1;
        if (e.type == EventType.MouseDown && mouse) {
            orbitDrag = !PointerOverWorkshopMenu(e.mousePosition);
            if (orbitDrag) { orbitPointer = e.mousePosition; e.Use(); }
        } else if ((e.type == EventType.MouseDrag || e.type == EventType.MouseUp) && mouse && orbitDrag) {
            Vector2 delta = e.mousePosition - orbitPointer; orbitPointer = e.mousePosition;
            targetYaw += delta.x * .18f;
            targetPitch = Mathf.Clamp(targetPitch + delta.y * .12f, -8f, 55f);
            interiorView = false;
            if (e.type == EventType.MouseUp) orbitDrag = false;
            e.Use();
        } else if (e.type == EventType.ScrollWheel && !PointerOverWorkshopMenu(e.mousePosition)) {
            targetDistance = Mathf.Clamp(targetDistance + e.delta.y * .23f, 2.2f, 12f);
            interiorView = false; e.Use();
        }
    }

    public bool TryOpenShop() => TryOpenShopAt(false);

    private bool TryOpenShopAt(bool crossedEntrance)
    {
        if (ShopOpen || !CanOpenAt(crossedEntrance)) return false;
        shopCamera = Camera.main;
        if (shopCamera == null) { notice = "Keine Fahrzeugkamera verfügbar"; noticeUntil = Time.time + 3f; return false; }
        if (profile == null) profile = GetComponent<NeonTuningProfile>();
        if (profile == null) profile = gameObject.AddComponent<NeonTuningProfile>();
        profile.BeginPreview();
        workshopEntryRideLevel=profile.GetSavedLevel(NeonTuningProfile.RideHeightCategory);
        if (profile.Categories == null || profile.Categories.Length == 0) { profile.Cancel(); return false; }
        var walker = GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) walker.SetVehicleMenuOpen(true);
        selected = 0;
        mainCategory = 0;
        workshopPage = WorkshopPage.Root;
        rootSelection = 0;
        showDetails = false;
        performanceTab = false;
        settingsTab = false;
        settingOriginal[0] = settingPreview[0] = NitroLevel;
        settingOriginal[1] = settingPreview[1] = GearCount;
        settingOriginal[2] = settingPreview[2] = TurboWhistleEnabled ? 1 : 0;
        comparing = false;
        // Immutable copy of the actual installed curve, before any preview.
        try
        {
            installedPowertrainAtOpen = car.AppliedPowertrain;
            PowertrainSetup savedSetup = WorkshopPowertrain(true);
            bool pendingSaved = car.PowertrainChangePending &&
                (profile.SavedPowertrainMigrated
                    ? car.RequestedPowertrainSetup.HasValue && car.RequestedPowertrainSetup.Value.Equals(savedSetup)
                    : !car.RequestedPowertrainSetup.HasValue);
            savedPartsMetrics = profile.SavedPowertrainMigrated ? car.PreviewPowertrain(savedSetup)
                : pendingSaved ? SavedLegacyPowertrain() : installedPowertrainAtOpen;
        }
        catch (System.ArgumentException)
        {
            // Unknown vehicles retain the shop rather than losing all controls.
            installedPowertrainAtOpen = savedPartsMetrics = null;
        }
        previewMetricsReady = false;
        interiorView = false;
        scroll = Vector2.zero;
        cameraPosition = shopCamera.transform.position;
        cameraRotation = shopCamera.transform.rotation;
        cameraFov = shopCamera.fieldOfView;
        cameraNear = shopCamera.nearClipPlane;
        follow = shopCamera.GetComponent<PrototypeFollowCamera>();
        followEnabled = follow != null && follow.enabled;
        if (followEnabled) follow.enabled = false;
        // Disabling the driving camera releases its temporary mouse capture.
        savedCursorLock = Cursor.lockState;
        savedCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        workshopEntryPosition = body.position;
        workshopEntryRotation = body.rotation;
        stationPresentation = crossedEntrance || NeonTuningWorkshop.IsAtEntrance(body.position);
        bodyKinematic = body.isKinematic;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        shopCamera.fieldOfView = 40f;
        shopCamera.nearClipPlane = .05f;
        yaw = targetYaw = 145f;
        pitch = targetPitch = 14f;
        distance = targetDistance = 7.5f;
        focusLocal = targetFocusLocal = new Vector3(0f, .3f, 0f);
        shopAudioThrottle = 0f;
        shopAudioRpm = 850f;
        ShopOpen = true;
        SetWorkshopExposure(true);
        previousWorkshopPositionValid = false;
        workshopStation=requestedStation=0; workshopPositioned=false;
        queuedCategory=queuedStation=-1; startDynoAfterArrival=dynoReturnRequested=showDynoResults=exitHandoff=false;
        workshopVehicleId=CurrentVehicleId;
        workshopPhase=WorkshopPhase.Ready;
        closingWorkshop=false; transitionFade=0f;
        workshopDyno.Reset(true);
        workshopVisitUsed = true;
        BeginRidePreview();
        SelectMainCategory(0);
        return true;
    }

    // A camera-local workshop exposure keeps dark paint readable without
    // changing the world's lighting or the player's stored graphics settings.
    private void SetWorkshopExposure(bool enabled)
    {
        if (enabled && shopCamera != null)
        {
            workshopCameraData = shopCamera.GetUniversalAdditionalCameraData();
            workshopPreviousPostProcessing = workshopCameraData.renderPostProcessing;
            if (workshopExposure == null)
            {
                var owner = new GameObject("Workshop camera exposure");
                owner.transform.SetParent(transform, false);
                workshopExposure = owner.AddComponent<Volume>();
                workshopExposure.isGlobal = true;
                workshopExposure.priority = 1100f;
                workshopExposureProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                var colors = workshopExposureProfile.Add<ColorAdjustments>(false);
                colors.postExposure.Override(.65f);
                workshopExposure.sharedProfile = workshopExposureProfile;
            }
            workshopExposure.weight = 1f;
            workshopCameraData.renderPostProcessing = true;
        }
        else
        {
            if (workshopExposure != null) workshopExposure.weight = 0f;
            if (workshopCameraData != null)
            {
                var motionBlur = GameObject.Find("Optional camera motion blur");
                var blurVolume = motionBlur != null ? motionBlur.GetComponent<Volume>() : null;
                workshopCameraData.renderPostProcessing = workshopPreviousPostProcessing ||
                    (blurVolume != null && blurVolume.isActiveAndEnabled && blurVolume.weight > 0f);
            }
            workshopCameraData = null;
        }
    }

    private void CloseShop(bool confirm)
    {
        if (!ShopOpen || closingWorkshop) return;
        confirmedDynoStartPending=false;
        confirmWorkshopClose=confirm; closingWorkshop=true; requestedCategory=-1;
        workshopDyno.StopRun(true);
        dynoReturnRequested=startDynoAfterArrival=false; queuedCategory=queuedStation=-1;
        if (workshopStations!=null && workshopStation==3) workshopStations.SetPaintDoor(true);
        workshopPhase=WorkshopPhase.Prepare;
        transitionMessage="Fahrzeug wird bereitgestellt";
    }

    private void FinishCloseShop(bool confirm)
    {
        if (!ShopOpen) return;
        GetComponent<NeonVehicleOpenings>()?.CloseImmediate();
        GetComponent<NeonVisualTuning>()?.Refresh();
        orbitDrag = false;
        RestoreRidePreview();
        if(workshopStations!=null) workshopStations.ResetMechanismsImmediate(workshopStation==3 || workshopStations.PaintDoorFraction>.5f);
        if (stationPresentation && body != null)
        {
            body.position = exitHandoff ? exitPosition : workshopEntryPosition;
            body.rotation = exitHandoff ? exitRotation : workshopEntryRotation;
            transform.SetPositionAndRotation(body.position,body.rotation);
            Physics.SyncTransforms();
        }
        stationPresentation = false;
        if (profile != null)
        {
            if (comparing) SetComparison(false);
            profile.SetHighlight(-1);
            if (confirm)
            {
                profile.Commit(settingOriginal[0], settingPreview[0]);
            }
            else profile.Cancel();
        }
        if (confirm)
        {
            SetUpgradeLevel(Upgrade.Nitro, settingPreview[0]);
            SetGearCount(settingPreview[1]);
            SetTurboWhistleEnabled(settingPreview[2] != 0);
        }
        if(exitHandoff && body!=null && profile!=null) {
            exitPosition.y=workshopEntryPosition.y-.01f-
                (profile.GetSavedLevel(NeonTuningProfile.RideHeightCategory)-workshopEntryRideLevel)*NeonTuningProfile.RideHeightStepMetres;
            body.position=exitPosition; transform.position=exitPosition; Physics.SyncTransforms();
        }
        SetWorkshopExposure(false);
        ShopOpen = false;
        previousWorkshopPositionValid = false;
        workshopDyno.Reset(true); runMetrics=null;
#if UNITY_EDITOR
        validationDynoThrottle=null;
#endif
        workshopPhase=WorkshopPhase.Ready; closingWorkshop=false; transitionFade=0f;
        workshopStation=requestedStation=0; workshopPositioned=false;
        confirmedDynoStartPending=false;
        dynoReturnRequested=startDynoAfterArrival=false; queuedCategory=queuedStation=-1;
        if (body != null)
        {
            body.isKinematic = bodyKinematic;
            if (!bodyKinematic) body.WakeUp();
        }
        if (shopCamera != null)
        {
            shopCamera.fieldOfView = cameraFov;
            shopCamera.nearClipPlane = cameraNear;
            Quaternion turn=exitHandoff ? exitRotation*Quaternion.Inverse(workshopEntryRotation) : Quaternion.identity;
            Vector3 restoredCamera=exitHandoff ? exitPosition+turn*(cameraPosition-workshopEntryPosition) : cameraPosition;
            shopCamera.transform.SetPositionAndRotation(restoredCamera,turn*cameraRotation);
        }
        if (follow != null) follow.enabled = followEnabled;
        Cursor.lockState = savedCursorLock;
        Cursor.visible = savedCursorVisible;
        var walker = GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot && walker.VehicleMenuOpen) walker.SetVehicleMenuOpen(false);
        notice = confirm ? "Tuning übernommen" : "Vorschau verworfen";
        noticeUntil = Time.time + 3f;
    }

    private void OnApplicationFocus(bool focused) { if (!focused) orbitDrag = false; }
    private void OnDisable() { if (ShopOpen) FinishCloseShop(false); }
    private void OnDestroy()
    {
        if (ShopOpen) FinishCloseShop(false);
        if (workshopExposureProfile != null) Destroy(workshopExposureProfile);
        if (workshopVignette != null) Destroy(workshopVignette);
        if (workshopSliderVignette != null) Destroy(workshopSliderVignette);
    }

    private void SetComparison(bool showOriginal)
    {
        if (profile == null || comparing == showOriginal || workshopDyno.IsActive) return;
        if (showOriginal)
        {
            previewLevels = new int[profile.Categories.Length];
            for (int i = 0; i < previewLevels.Length; i++) previewLevels[i] = profile.GetLevel(i);
            previewPowertrainState = profile.BuildPowertrainSetup(false);
            hasPreviewPowertrainState = true;
            profile.Cancel();
            comparing = true;
        }
        else
        {
            profile.BeginPreview();
            if (previewLevels != null)
                for (int i = 0; i < previewLevels.Length; i++) profile.SetPreviewLevel(i, previewLevels[i]);
            if (hasPreviewPowertrainState && !profile.RestorePowertrainPreviewState(previewPowertrainState))
                Debug.LogWarning("Motorvorschau konnte nach dem Vergleich nicht wiederhergestellt werden.");
            comparing = false;
            profile.SetHighlight(-1);
        }
    }

    private bool MenuItemAvailable(int item)
    {
        if (item >= NeonTuningProfile.CategoryCount)
            return item != NeonTuningProfile.CategoryCount + 2 || TurboWhistleAvailable;
        return profile.Available(item);
    }

    private int CurrentMenuItem => settingsTab ? NeonTuningProfile.CategoryCount + selected : selected;

    private void SelectMenuItem(int item)
    {
        if (comparing) SetComparison(false);
        settingsTab = item >= NeonTuningProfile.CategoryCount;
        performanceTab = !settingsTab && item >= 16;
        SelectCategory(settingsTab ? item - NeonTuningProfile.CategoryCount : item);
    }

    private void SelectMainCategory(int category)
    {
        if(!ShopOpen || closingWorkshop || WorkshopTransitioning) return;
        category=Mathf.Clamp(category,0,MenuGroups.Length-1);
        showDynoResults=false;
        RequestWorkshopStation(category,category==3 && !VisualWorkshopOpen ? 3 : 0,false);
    }

    private void RequestWorkshopStation(int category,int station,bool startDyno)
    {
        if(!ShopOpen || closingWorkshop || WorkshopTransitioning) return;
        requestedCategory=category; requestedStation=station;
        startDynoAfterArrival=startDyno; dynoReturnRequested=false;
        if(workshopStations==null) workshopStations=FindAnyObjectByType<NeonWorkshopStations>();
        if(workshopStation==station && workshopPositioned) {
            ActivateCategoryMenu(category);
            if(startDyno) { startDynoAfterArrival=false; BeginDynoRun(); }
            return;
        }
        // Every departure from a special station passes through the showroom.
        // A subsequent paint request is queued, never performed as a visible jump.
        if(workshopStation!=0 && station!=0 && workshopStation!=station) {
            queuedCategory=category; queuedStation=station; queuedDynoStart=startDyno;
            requestedStation=0; requestedCategory=mainCategory==3 ? 0 : mainCategory;
            startDynoAfterArrival=false;
        } else queuedCategory=queuedStation=-1;
        workshopDyno.StopRun(true);
        if(workshopStations!=null && (workshopStation==3 || requestedStation==3)) workshopStations.SetPaintDoor(true);
        workshopPhase=WorkshopPhase.Prepare;
        transitionMessage=requestedStation==1 ? "Fahrzeug wird zum Prüfstand gebracht" :
            requestedStation==3 ? "Lackierkabine wird vorbereitet" : "Zurück zum Showroom";
    }

    private void ActivateCategoryMenu(int category)
    {
        mainCategory=category; showDetails=false; scroll=Vector2.zero;
        foreach(int item in MenuGroups[mainCategory])
            if(MenuItemAvailable(item)) { SelectMenuItem(item); break; }
        SetStationCamera();
    }

    private void ActivateWorkshopCategory()
    {
        workshopStation=requestedStation;
        ActivateCategoryMenu(requestedCategory);
        PresentWorkshopStation();
        if(workshopStations!=null && workshopStation==3) workshopStations.SetPaintDoor(false);
    }

    private bool TryWorkshopExit(out Vector3 position,out Quaternion rotation)
    {
        position=NeonTuningWorkshop.ExitCenter; rotation=Quaternion.Euler(0f,90f,0f);
        // Preserve the settled chassis height relative to the intake surface.
        position.y=workshopEntryPosition.y-.01f;
        int count=Physics.OverlapBoxNonAlloc(new Vector3(position.x,.94f,position.z),
            new Vector3(2.7f,.75f,1.15f),workshopExitHits,Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==workshopExitHits.Length) return false;
        for(int i=0;i<count;i++) {
            Collider hit=workshopExitHits[i];
            if(hit!=null && hit.attachedRigidbody!=body && !hit.transform.IsChildOf(transform)) return false;
        }
        return true;
    }

    private void RejectWorkshopExit(string reason = "Ausfahrt belegt · bitte freihalten")
    {
        closingWorkshop=false; exitHandoff=false;
        notice=reason; noticeUntil=Time.time+4f;
        transitionMessage=notice;
        if(workshopStation==3) workshopStations.SetPaintDoor(false);
        workshopPhase=WorkshopPhase.FadeIn;
    }

    private void TickWorkshopTransition(float dt)
    {
        if(workshopStations==null) return;
        workshopStations.TickMechanisms(dt);
        if(workshopPhase==WorkshopPhase.Ready && dynoReturnRequested && !workshopDyno.IsActive) {
            dynoReturnRequested=false; showDynoResults=workshopDyno.Samples.Count>0;
            RequestWorkshopStation(1,0,false);
        }
        switch(workshopPhase) {
            case WorkshopPhase.Prepare:
                if(workshopDyno.IsActive || ((workshopStation==3 || requestedStation==3) && workshopStations.PaintDoorFraction<.995f)) return;
                if(closingWorkshop && !TryWorkshopExit(out _,out _)) { RejectWorkshopExit(); return; }
                workshopPhase=WorkshopPhase.FadeOut; break;
            case WorkshopPhase.FadeOut:
                transitionFade=Mathf.MoveTowards(transitionFade,1f,dt*4f);
                if(transitionFade<.999f) return;
                if(closingWorkshop) {
                    if(!TryWorkshopExit(out exitPosition,out exitRotation)) { RejectWorkshopExit(); return; }
                    if (confirmWorkshopClose && !TryPayForWorkshopPreview(out string reason)) { RejectWorkshopExit(reason); return; }
                    exitHandoff=true; FinishCloseShop(confirmWorkshopClose); return;
                }
                ActivateWorkshopCategory(); workshopPhase=WorkshopPhase.Position; break;
            case WorkshopPhase.Position:
                if(workshopStation==3 && workshopStations.PaintDoorFraction>.005f) return;
                workshopPhase=WorkshopPhase.FadeIn; break;
            case WorkshopPhase.FadeIn:
                transitionFade=Mathf.MoveTowards(transitionFade,0f,dt*4f);
                if(transitionFade>.001f) return;
                workshopPhase=WorkshopPhase.Ready;
                if(queuedStation>=0) {
                    int nextStation=queuedStation, nextCategory=queuedCategory; bool nextStart=queuedDynoStart;
                    queuedStation=queuedCategory=-1;
                    RequestWorkshopStation(nextCategory,nextStation,nextStart);
                } else if(startDynoAfterArrival) {
                    startDynoAfterArrival=false; BeginDynoRun();
                }
                break;
        }
    }

    private void SetStationCamera()
    {
        if(VisualWorkshopOpen){SetVisualCamera();return;}
        interiorView=false;
        bool closeOptics = workshopPage == WorkshopPage.Detail && mainCategory == 3;
        bool sideMenu = workshopPage == WorkshopPage.Root || workshopPage == WorkshopPage.Sliders;
        targetFocusLocal = new Vector3(0f, -.12f, closeOptics ? .35f : 0f);
        targetYaw = 228f;
        targetPitch = closeOptics ? 20f : sideMenu ? 5f : 8f;
        targetDistance = closeOptics ? 4f : workshopPage == WorkshopPage.Dyno ? 6.5f :
            IsWorkshopCarousel || sideMenu ? 4.9f : 5.75f;
    }

    private void PresentWorkshopStation()
    {
        if(!ShopOpen || !stationPresentation || body==null) return;
        RestoreRidePreview();
        Vector3 previous=body.position;
        Quaternion oldRotation=body.rotation;
        Vector3 destination=NeonWorkshopStations.CenterForStation(workshopStation);
        destination.y=workshopEntryPosition.y;
        Quaternion rotation=Quaternion.Euler(0f,90f,0f);
        body.position=destination; body.rotation=rotation;
        transform.SetPositionAndRotation(destination,rotation);
        Physics.SyncTransforms();
        if(shopCamera!=null) {
            Quaternion delta=rotation*Quaternion.Inverse(oldRotation);
            shopCamera.transform.SetPositionAndRotation(destination+delta*(shopCamera.transform.position-previous),delta*shopCamera.transform.rotation);
        }
        workshopPositioned=true;
        BeginRidePreview(); stationRevealUntil=0f;
    }

    private void SelectCategory(int index)
    {
        interiorView = false;
        if (profile == null || profile.Categories == null || profile.Categories.Length == 0) return;
        if (settingsTab)
        {
            profile.SetHighlight(-1);
            selected = Mathf.Clamp(index, 0, settingNames.Length - 1);
            targetFocusLocal = new Vector3(0f, .3f, 0f);
            targetYaw = 145f; targetPitch = 15f; targetDistance = 7.5f;
            return;
        }
        int first = performanceTab ? Mathf.Min(16, profile.Categories.Length - 1) : 0;
        int last = performanceTab ? profile.Categories.Length - 1 : Mathf.Min(15, profile.Categories.Length - 1);
        int requested = Mathf.Clamp(index, first, last);
        int direction = index < selected ? -1 : 1;
        int candidate = requested;
        while (candidate >= first && candidate <= last && !profile.Available(candidate)) candidate += direction;
        if (candidate < first || candidate > last)
        {
            candidate = requested;
            while (candidate >= first && candidate <= last && !profile.Available(candidate)) candidate -= direction;
        }
        if (candidate < first || candidate > last) return;
        selected = candidate;
        if (!comparing) profile.SetHighlight(-1);
        // Local positions follow the shared chassis' forward axis. Unsupported
        // categories remain selectable so their missing assets are explicit.
        string name = profile.Categories[selected].ToLowerInvariant();
        targetFocusLocal = new Vector3(0f, .3f, 0f);
        targetDistance = 6.4f; targetPitch = 15f;
        if (name.Contains("front") || name.Contains("haube") || name.Contains("motor") || name.Contains("aufladung") || name.Contains("ansaugung")) { targetFocusLocal.z = 1.45f; targetYaw = 145f; targetDistance = 4.2f; }
        else if (name.Contains("heck") || name.Contains("spoiler") || name.Contains("auspuff") || name.Contains("kennzeichen")) { targetFocusLocal.z = -1.45f; targetYaw = 35f; targetDistance = 4.2f; }
        else if (name.Contains("felge") || name.Contains("rad") || name.Contains("reifen") || name.Contains("bremse") || name.Contains("bremssattel") || name.Contains("bremssättel")) { targetFocusLocal = new Vector3(-.8f, -.25f, 1.15f); targetYaw = 95f; targetDistance = 3.2f; targetPitch = 8f; }
        else if (name.Contains("innen")) { targetFocusLocal = new Vector3(-.3f, .35f, .1f); targetYaw = 90f; targetDistance = 2.2f; }
        else if (name.Contains("tieferlegung") || name.Contains("fahrwerk")) { targetFocusLocal = new Vector3(0f, -.2f, 0f); targetYaw = 90f; targetDistance = 5.8f; targetPitch = 6f; }
        else if (name.Contains("seite") || name.Contains("schweller")) { targetYaw = 90f; targetDistance = 5.2f; }
        else { targetYaw = mainCategory == 3 ? -55f : 145f; targetDistance = 6.6f; }
        int row = 0;
        foreach (int item in MenuGroups[mainCategory])
        {
            if (!MenuItemAvailable(item)) continue;
            if (item == CurrentMenuItem) break;
            row++;
        }
        float top = row * 30f;
        if (top < scroll.y) scroll.y = top;
        if (top + 30f > scroll.y + 260f) scroll.y = top + 30f - 260f;
    }

    private void SetViewPreset(int preset)
    {
        interiorView = preset == 4;
        if (interiorView) return;
        targetPitch = 12f;
        if (preset == 0) { targetFocusLocal = new Vector3(0f, .3f, 1.45f); targetYaw = 145f; targetDistance = 4.2f; }
        else if (preset == 1) { targetFocusLocal = new Vector3(0f, .3f, -1.45f); targetYaw = 35f; targetDistance = 4.2f; }
        else if (preset == 2) { targetFocusLocal = new Vector3(-.8f, -.25f, 1.15f); targetYaw = 95f; targetDistance = 3.2f; targetPitch = 8f; }
        else { targetFocusLocal = new Vector3(0f, -.15f, -1.65f); targetYaw = 15f; targetDistance = 3.2f; targetPitch = 5f; }
    }

    private void ChangeLevel(int delta)
    {
        if (comparing || WorkshopTransitioning || workshopDyno.IsActive || profile == null || !MenuItemAvailable(CurrentMenuItem)) return;
        if (settingsTab)
        {
            if (selected == 2 && !TurboWhistleAvailable) return;
            int min = selected == 1 ? MinGearCount : 0;
            int max = selected == 0 ? 3 : selected == 1 ? MaxGearCount : 1;
            settingPreview[selected] = Mathf.Clamp(settingPreview[selected] + delta, min, max);
            return;
        }
        if (!profile.Available(selected)) return;
        int oldLevel = profile.GetLevel(selected);
        int value = Mathf.Clamp(oldLevel + delta, 0, profile.MaxLevel(selected));
        float previousPower = selected == 16 && value > oldLevel ? LiveWorkshopPowertrain().PeakPowerPS : 0f;
        profile.SetPreviewLevel(selected, value);
        if (selected == 16 && value > oldLevel && profile.GetLevel(selected) == value)
            SupportMotorStage(previousPower);
    }

    // Motor stages are a coordinated upgrade: if a dependency would make a
    // higher stage produce no extra power, preview the smallest supporting
    // changes through the existing physics model before selecting those parts.
    private void SupportMotorStage(float previousPower, bool supportRequestedStage = false)
    {
        PowertrainSetup initial = WorkshopPowertrain(false), candidate = initial;
        PowertrainMetrics metrics = car.PreviewPowertrain(candidate);
        for (int attempt = 0; attempt < 20 && (metrics.PeakPowerPS <= previousPower + .05f ||
            (supportRequestedStage && metrics.EffectiveEngineStage + .01f < metrics.RequestedEngineStage)); attempt++)
        {
            float cap = metrics.EffectiveEngineStage;
            bool changed = false;
            int induction = NeonPowertrainModel.InductionStage(candidate);
            if (!metrics.UsesForcedInduction && cap <= .451f && candidate.ForcedInduction < 4)
            { candidate.ForcedInduction++; changed = true; }
            else
            {
                bool noLimiter = cap + .01f >= metrics.RequestedEngineStage;
                if ((noLimiter || Mathf.Abs(cap - (induction + .5f)) < .01f) && induction < 4)
                {
                    if (candidate.Supercharger > 0) candidate.Supercharger++;
                    else candidate.ForcedInduction++;
                    changed = true;
                }
                if ((noLimiter || Mathf.Abs(cap - (candidate.FuelSystem + .5f)) < .01f) && candidate.FuelSystem < 4)
                { candidate.FuelSystem++; changed = true; }
                if ((noLimiter || Mathf.Abs(cap - (candidate.Internals + .5f)) < .01f) && candidate.Internals < 4)
                { candidate.Internals++; changed = true; }
                if ((noLimiter || Mathf.Abs(cap - (candidate.Cooling + .75f)) < .01f) && candidate.Cooling < 4)
                { candidate.Cooling++; changed = true; }
            }
            if (!changed) return;
            metrics = car.PreviewPowertrain(candidate);
        }
        // Do not alter supporting parts if even the coordinated build cannot
        // exceed the preceding stage (for example, an already-maxed engine).
        if (metrics.PeakPowerPS <= previousPower + .05f) return;
        string parts = "";
        void SelectSupport(int index, int level, string name)
        {
            if (profile.GetLevel(index) == level) return;
            profile.SetPreviewLevel(index, level);
            if (profile.GetLevel(index) == level) parts += parts.Length == 0 ? name : ", " + name;
        }
        SelectSupport(17, candidate.ForcedInduction, "Turbo");
        SelectSupport(SuperchargerItem, candidate.Supercharger, "Kompressor");
        SelectSupport(27, candidate.FuelSystem, "Kraftstoff");
        SelectSupport(29, candidate.Internals, "Innereien");
        SelectSupport(30, candidate.Cooling, "Kühlung");
        if (parts.Length > 0) { notice = "Automatisch abgestimmt: " + parts; noticeUntil = Time.time + 6f; }
    }

    // Temporarily move the frozen body while keeping the four visual wheels
    // on the floor. Physics settings remain in the profile and the body's
    // original pose is restored before it is released back to the simulation.
    private void BeginRidePreview()
    {
        ridePreviewReady = false;
        string prefix = CurrentVehicleId == "bmw" ? (transform.Find("Selected car - bmw") != null ? "GTS" : "BMW") : CurrentVehicleId == "c63_coupe" ? "C63" :
            CurrentVehicleId == "bmw_m4_f82" ? "F82" : CurrentVehicleId == "bmw_m4_g82" ? "G82" :
            CurrentVehicleId == "lamborghini_svj" ? "SVJ" : CurrentVehicleId == "bugatti_chiron" ? "Chiron" :
            CurrentVehicleId == "porsche_911_turbo_s" ? "Porsche" :
            (CurrentVehicleId == "bmw_m8_f92" || CurrentVehicleId == "porsche_911_gt2_rs" || CurrentVehicleId == "audi_r8_v10_gt") ? "New car" :
            CurrentVehicleId == "bmw_m5_f90" ? "M5" :
            CurrentVehicleId == "nissan_skyline_rb26" ? "Skyline" : null;
        if (prefix == null || body == null || profile == null) return;
        Transform[] all = GetComponentsInChildren<Transform>(true);
        // The replacement G82 uses its own wheel-pivot names.
        if (prefix == "M5") foreach (Transform part in all)
            if (part.gameObject.activeInHierarchy && part.name == "M5 original wheel steer 0")
            { prefix = "M5 original"; break; }
        if (prefix == "G82") foreach (Transform part in all)
            if (part.gameObject.activeInHierarchy && part.name == "G82 replacement steering pivot 1")
            { prefix = "G82 replacement"; break; }
        for (int i = 0; i < 4; i++)
        {
            string expected = prefix == "M5 original" ? "M5 original wheel steer " + i : prefix + " steering pivot " + (i + 1);
            Transform found = null;
            if (prefix == "SVJ" || prefix == "Chiron" || prefix == "Porsche" || prefix == "M5" || prefix == "Skyline")
            {
                // These imported cars use corner names rather than
                // numeric pivots. Match their existing visual wheels to the
                // physics wheels without modifying the vehicle visual scripts.
                if (car.wheels == null || i >= car.wheels.Length || car.wheels[i]?.collider == null) return;
                var collider = car.wheels[i].collider;
                Vector3 centre = collider.transform.TransformPoint(collider.center);
                float best = prefix == "Porsche" || prefix == "M5" || prefix == "Skyline" ? 1.44f : prefix == "Chiron" ? 1.2f : 1.0f;
                string steeringPrefix = prefix == "SVJ" ? "SVJ steering pivot " :
                    prefix == "M5" ? "M5 F90 wheel steering " : prefix == "Skyline" ? "Skyline wheel steering " : prefix + " suspension ";
                foreach (Transform part in all)
                {
                    if (!part.gameObject.activeInHierarchy || !part.name.StartsWith(steeringPrefix)) continue;
                    bool used = false;
                    for (int j = 0; j < i; j++) if (ridePreviewWheels[j] == part) used = true;
                    float distance = (part.position - centre).sqrMagnitude;
                    if (!used && distance < best) { best = distance; found = part; }
                }
            }
            else foreach (Transform part in all)
                if (part.name == expected && part.gameObject.activeInHierarchy)
                { if (found != null) return; found = part; }
            if (found == null) return;
            ridePreviewWheels[i] = found;
            ridePreviewWheelWorld[i] = found.position;
        }
        if (workshopStations == null) workshopStations = FindAnyObjectByType<NeonWorkshopStations>();
        if (stationPresentation)
        {
            float bodyAdjustment = 0f;
            for (int i=0;i<4;i++)
            {
                var steer=ridePreviewWheels[i];
                string corner = prefix == "SVJ" ? steer.name.Substring("SVJ steering pivot ".Length) :
                    (prefix == "Chiron" || prefix == "Porsche") ? steer.name.Substring((prefix + " suspension ").Length) :
                    prefix == "M5" ? steer.name.Substring("M5 F90 wheel steering ".Length) :
                    prefix == "Skyline" ? steer.name.Substring("Skyline wheel steering ".Length) : prefix == "M5 original" ? i.ToString() : (i+1).ToString();
                string rollingPrefix = prefix == "M5 original" ? "M5 original wheel roll " : prefix == "M5" ? "M5 F90 wheel rolling " : prefix == "Skyline" ? "Skyline wheel rolling " :
                    (prefix == "Chiron" || prefix == "Porsche") ? prefix + " rolling " : prefix + " rolling pivot ";
                dynoWheelRoll[i]=steer.Find(rollingPrefix + corner);
                presentationWheelRadius[i]=MeasureVisualWheelRadius(steer,dynoWheelRoll[i],car.wheels[i].collider.radius);
                float height=workshopStation==1 ? NeonWorkshopStations.DynoWheelHeight(presentationWheelRadius[i]) :
                    NeonWorkshopStations.FloorSurfaceForCategory(workshopStation)+presentationWheelRadius[i];
                bodyAdjustment+=height-steer.position.y;
                dynoWheelAxis[i]=Vector3.right;
                if(prefix=="BMW") foreach(var part in steer.GetComponentsInChildren<Transform>())
                    if(part.name.StartsWith("e92_wheel_05a_19x9")) {
                        Vector3 axle=steer.InverseTransformDirection(part.right).normalized;
                        dynoWheelAxis[i]=Vector3.Dot(axle,Vector3.right)<0f ? -axle : axle; break;
                    }
                if(dynoWheelRoll[i]!=null) dynoWheelBaseRotation[i]=dynoWheelRoll[i].localRotation;
                dynoWheelAngles[i]=0f;
            }
            body.position+=Vector3.up*(bodyAdjustment/4f); transform.position=body.position;
            for(int i=0;i<4;i++) {
                var wheel=ridePreviewWheels[i]; Vector3 position=wheel.position;
                position.y=workshopStation==1 ? NeonWorkshopStations.DynoWheelHeight(presentationWheelRadius[i]) :
                    NeonWorkshopStations.FloorSurfaceForCategory(workshopStation)+presentationWheelRadius[i];
                wheel.position=position; ridePreviewWheelWorld[i]=position;
                if(workshopStation==1 && workshopStations!=null) workshopStations.SetDynoWheel(i,position,0f,0f);
            }
            if(workshopStation==1 && workshopStations!=null) workshopStations.ConfigureDynoRestraints(ridePreviewWheelWorld);
            Physics.SyncTransforms();
        }
        dynoSurfaceSpeed=0f;
        ridePreviewBodyPosition = body.position;
        ridePreviewBodyRotation = body.rotation;
        ridePreviewBaseLevel = stationPresentation ? workshopEntryRideLevel : profile.GetSavedLevel(NeonTuningProfile.RideHeightCategory);
        ridePreviewAppliedLevel = profile.GetLevel(NeonTuningProfile.RideHeightCategory);
        ridePreviewReady = true;
    }
    private static float MeasureVisualWheelRadius(Transform steer, Transform rolling, float fallback)
    {
        // The renderer AABB expands when a wheel is rotated; measure in its
        // neutral spin pose and immediately restore the visible rotation.
        Transform geometry = rolling != null ? rolling : steer;
        Quaternion original = geometry.localRotation;
        if (rolling != null) geometry.localRotation = Quaternion.identity;
        float lower = steer.position.y; bool found = false;
        foreach (var renderer in geometry.GetComponentsInChildren<Renderer>())
            if (renderer.enabled && renderer.gameObject.activeInHierarchy)
            { lower = found ? Mathf.Min(lower, renderer.bounds.min.y) : renderer.bounds.min.y; found = true; }
        if (rolling != null) geometry.localRotation = original;
        return Mathf.Clamp(found ? steer.position.y-lower : fallback, .2f, .6f);
    }

    private void UpdateRidePreview()
    {
        if (!ridePreviewReady || body == null || profile == null) return;
        int level=profile.GetLevel(9);
        float delta=(level-ridePreviewBaseLevel)*NeonTuningProfile.RideHeightStepMetres;
        body.position=ridePreviewBodyPosition-Vector3.up*delta;
        transform.position=body.position;
        Physics.SyncTransforms();
        ridePreviewAppliedLevel=level;
        for(int i=0;i<4;i++) if(ridePreviewWheels[i]!=null) ridePreviewWheels[i].position=ridePreviewWheelWorld[i];
    }

    private void RestoreRidePreview()
    {
        if (!ridePreviewReady) return;
        if (body != null)
        {
            body.position = ridePreviewBodyPosition;
            transform.position = ridePreviewBodyPosition;
            Physics.SyncTransforms();
        }
        for (int i = 0; i < 4; i++)
        {
            if (ridePreviewWheels[i] != null) ridePreviewWheels[i].position = ridePreviewWheelWorld[i];
            if(dynoWheelRoll[i]!=null) dynoWheelRoll[i].localRotation=dynoWheelBaseRotation[i];
            dynoWheelRoll[i]=null; dynoWheelAngles[i]=0f;
            ridePreviewWheels[i] = null;
        }
        ridePreviewReady = false;
        dynoSurfaceSpeed=0f;
    }

    // A stationary, input-driven dyno presentation. The actual road powertrain
    // and WheelCollider motor torques are never driven by this animation.
    private void StepDynoPresentation(float throttle, float rpm, float dt)
    {
        if(!ShopOpen || !stationPresentation || workshopStation!=1 || !ridePreviewReady) { dynoSurfaceSpeed=0f; return; }
        if(runMetrics!=null) {
            float radius=0f; int count=0;
            bool awd=car.CurrentDrivetrain==PrototypeCarController.DrivetrainMode.Awd;
            for(int i=0;i<4;i++) if(awd || !car.wheels[i].steering) { radius+=presentationWheelRadius[i]; count++; }
            workshopDyno.Step(Mathf.Max(0f,dt),WorkshopTransitioning ? 0f : throttle,runMetrics,runRatio,radius/Mathf.Max(1,count),runMetrics.RedlineRpm);
            dynoSurfaceSpeed=workshopDyno.SurfaceSpeedMps;
            for(int i=0;i<4;i++) {
                float speed=awd || !car.wheels[i].steering ? dynoSurfaceSpeed : 0f;
                dynoWheelAngles[i]=Mathf.Repeat(dynoWheelAngles[i]+speed/presentationWheelRadius[i]*Mathf.Rad2Deg*dt,360f);
                if(dynoWheelRoll[i]!=null) dynoWheelRoll[i].localRotation=dynoWheelBaseRotation[i]*Quaternion.AngleAxis(dynoWheelAngles[i],dynoWheelAxis[i]);
                workshopStations.SetDynoWheel(i,ridePreviewWheelWorld[i],speed,dt);
            }
        }
        workshopStations.SetDynoRunning(workshopDyno.IsActive,dt);
        workshopStations.UpdateDynoCurve(workshopDyno.Samples,workshopDyno.PreviousSamples,runMetrics!=null ? runMetrics.RedlineRpm : car.MaxEngineRpm,Mathf.Max(100f,Mathf.Max(runMetrics!=null ? runMetrics.PeakPowerPS : 0f,workshopDyno.PreviousPeakPowerPS)*1.1f));
        workshopStations.UpdateDynoMonitor("LEISTUNGSPRÜFSTAND\n"+Mathf.RoundToInt(workshopDyno.EngineRpm)+" U/min\n"+workshopDyno.EnginePowerPS.ToString("0.0")+" PS    "+workshopDyno.EngineTorqueNm.ToString("0")+" Nm\nMAX "+workshopDyno.PeakPowerPS.ToString("0.0")+" PS");
    }

    private void LateUpdate()
    {
        if (!ShopOpen || shopCamera == null) return;
        TickWorkshopTransition(Time.deltaTime);
        if(!ShopOpen) return;
        UpdateRidePreview();
        StepDynoPresentation(shopAudioThrottle, shopAudioRpm, Time.deltaTime);
        if(VisualWorkshopOpen){UpdateVisualCamera();return;}
        float blend = 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime);
        if (interiorView)
        {
            shopCamera.fieldOfView = PrototypeFollowCamera.CockpitFieldOfView;
            Vector3 eye = follow != null ? follow.DriverEyeLocal : new Vector3(-.36f, .38f, -.05f);
            shopCamera.transform.position = Vector3.Lerp(shopCamera.transform.position, transform.TransformPoint(eye), blend);
            shopCamera.transform.rotation = Quaternion.Slerp(shopCamera.transform.rotation, transform.rotation, blend);
            return;
        }
        shopCamera.fieldOfView = 40f;
        yaw = Mathf.LerpAngle(yaw, targetYaw, blend);
        pitch = Mathf.Lerp(pitch, targetPitch, blend);
        distance = Mathf.Lerp(distance, targetDistance, blend);
        focusLocal = Vector3.Lerp(focusLocal, targetFocusLocal, blend);
        Vector3 focus = transform.TransformPoint(focusLocal);
        Quaternion orbit = transform.rotation * Quaternion.Euler(pitch, yaw, 0f);
        Vector3 position = focus + orbit * new Vector3(0f, 0f, -distance);
        Quaternion rotation = Quaternion.LookRotation(focus - position, Vector3.up);
        // Offset the composition without changing the camera's view of the body.
        float horizontal = workshopPage == WorkshopPage.Sliders || workshopPage == WorkshopPage.Root ? .24f :
            IsWorkshopCarousel ? .025f :
            workshopPage == WorkshopPage.Detail && mainCategory == 3 ? -.13f : -.17f;
        float vertical = IsWorkshopCarousel || workshopPage == WorkshopPage.Detail && mainCategory == 3 ? -.055f :
            workshopPage == WorkshopPage.Sliders || workshopPage == WorkshopPage.Root ? -.035f : .052f;
        position += rotation * (Vector3.right * (distance * horizontal) + Vector3.up * (distance * vertical));
        Vector3 sight = position - focus;
        float clearDistance = sight.magnitude;
        foreach (RaycastHit hit in Physics.SphereCastAll(focus, .12f, sight.normalized, clearDistance, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider != null && !hit.collider.transform.IsChildOf(transform)) clearDistance = Mathf.Min(clearDistance, Mathf.Max(.9f, hit.distance - .1f));
        position = focus + sight.normalized * clearDistance;
        shopCamera.transform.position = Vector3.Lerp(shopCamera.transform.position, position, blend);
        shopCamera.transform.rotation = Quaternion.Slerp(shopCamera.transform.rotation, rotation, blend);
    }

    private void EnsureStyles()
    {
        if (titleStyle != null) return;
        titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        bodyStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        smallStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, wordWrap = true };
        valueStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        buttonStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow, padding = new RectOffset(2, 2, 0, 0) };
        selectedStyle = new GUIStyle(buttonStyle);
        titleStyle.normal.textColor = bodyStyle.normal.textColor = valueStyle.normal.textColor = Color.white;
        smallStyle.normal.textColor = new Color(.71f, .81f, .85f);
        selectedStyle.normal.textColor = Color.white;
    }

    private static void Panel(Rect bounds, Color color, float radius = 0f)
    {
        GUI.DrawTexture(bounds, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);
    }

    // The model is queried without applying a setup to the parked car. The
    // saved baseline and candidate can therefore be compared without touching
    // the controller, the preview transaction or persistent preferences.
    private PowertrainSetup WorkshopPowertrain(bool saved)
    {
        return profile.BuildPowertrainSetup(saved);
    }

    // ClearPowertrainSetup may also be pending (e.g. after cancelling a
    // preview on foot). Reconstruct the exact old saved curve rather than
    // labelling the still-applied, cancelled component curve as saved.
    private PowertrainMetrics SavedLegacyPowertrain()
    {
        float stage = .35f * EngineLevel;
        stage += .12f * profile.GetSavedLevel(16) + .08f * profile.GetSavedLevel(17) +
            .05f * profile.GetSavedLevel(18) + .03f * profile.GetSavedLevel(24);
        return NeonPowertrainModel.Legacy(profile.VehicleId, Mathf.Clamp(stage / .63f, 0f, 3f), LegacyMaxSpeedKmh);
    }

    // Show the same physics model immediately, even while its fixed-step
    // installation request is pending. Saved values remain a separate baseline.
    private PowertrainMetrics LiveWorkshopPowertrain()
    {
        if (comparing || !profile.CurrentPowertrainMigrated)
            return savedPartsMetrics ?? car.AppliedPowertrain;
        PowertrainSetup setup = WorkshopPowertrain(false);
        if (livePowertrainMetrics == null || !livePowertrainSetup.Equals(setup))
        {
            livePowertrainMetrics = car.PreviewPowertrain(setup);
            livePowertrainSetup = setup;
        }
        return livePowertrainMetrics;
    }
    private void RefreshPowertrainPreview()
    {
        PowertrainSetup setup = WorkshopPowertrain(false);
        float mass = Mathf.Max(1f, body.mass);
        float tyreGrip = car.RegularTyreGripMultiplier;
        float tireLongitudinalGrip=profile.CatalogTireLongitudinalGrip(comparing);
        bool awd = profile.PreviewDrivetrain == PrototypeCarController.DrivetrainMode.Awd;
        float grip = tyreGrip * tireLongitudinalGrip * (awd ? .98f : .78f);
        int gears = comparing ? settingOriginal[1] : settingPreview[1];
        int nitro = CurrentMenuItem == NeonWorkshopCatalog.Nitro
            ? CatalogNitroEstimate(profile.GetLevel(NeonWorkshopCatalog.Nitro)) : -1;
        if (previewMetricsReady && cachedEstimateComparing == comparing && cachedPreviewSetup.Equals(setup) && cachedEstimateGears == gears &&
            cachedEstimateNitro == nitro && Mathf.Approximately(cachedEstimateMass, mass) && Mathf.Approximately(cachedEstimateGrip, grip)) return;
        // The comparison estimate must use the very same immutable metrics
        // displayed in that mode, even when a legacy migration changes setup mapping.
        previewPartsMetrics = comparing ? savedPartsMetrics : !profile.CurrentPowertrainMigrated
            ? savedPartsMetrics : car.PreviewPowertrain(setup);
        previewEstimate = EstimateIdealPerformance(previewPartsMetrics ?? car.AppliedPowertrain, mass, gears, grip,
            EstimateWheelLosses(awd, tyreGrip,tireLongitudinalGrip), EstimateBoost(nitro));
        cachedPreviewSetup = setup; cachedEstimateMass = mass; cachedEstimateGears = gears; cachedEstimateComparing = comparing;
        cachedEstimateGrip = grip;
        cachedEstimateNitro = nitro;
        previewMetricsReady = true;
    }

    private void RefreshInstalledEstimate(PowertrainMetrics motor, bool includeNitro = true)
    {
        var build = profile.PerformanceBuild(true);
        float baseMass = body.mass / (1f - .05f * profile.GetLevel(23));
        float mass = baseMass * (1f - .05f * build.WeightReduction);
        float tyreGrip = Mathf.Min(1f + .10f * build.LegacyTires + (build.CatalogTireGripBonus ?? .08f * build.Tires),
            car.ActivePhysicsProfile.maxRegularTyreGripMultiplier);
        bool awd = build.Drivetrain == PrototypeCarController.DrivetrainMode.Awd;
        float grip = tyreGrip * build.CatalogTireLongitudinalGrip * (awd ? .98f : .78f);
        int nitro = includeNitro && CurrentMenuItem == NeonWorkshopCatalog.Nitro
            ? CatalogNitroEstimate(profile.GetSavedLevel(NeonWorkshopCatalog.Nitro)) : -1;
        if (cachedInstalledEstimateMotor == motor && cachedInstalledEstimateGears == build.GearCount &&
            cachedInstalledEstimateNitro == nitro && Mathf.Approximately(cachedInstalledEstimateMass, mass) &&
            Mathf.Approximately(cachedInstalledEstimateGrip, grip)) return;
        installedEstimate = EstimateIdealPerformance(motor, mass, build.GearCount, grip,
            EstimateWheelLosses(awd, tyreGrip,build.CatalogTireLongitudinalGrip), EstimateBoost(nitro));
        cachedInstalledEstimateMotor = motor;
        cachedInstalledEstimateGears = build.GearCount;
        cachedInstalledEstimateMass = mass;
        cachedInstalledEstimateGrip = grip;
        cachedInstalledEstimateNitro = nitro;
    }

    private int CatalogNitroEstimate(int selected) => selected == 0 ? settingOriginal[0] :
        selected == 1 ? -1 : NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Nitro, selected).Stage;

    private (float duration, float thrust) EstimateBoost(int level) => level < 0 ? default :
        (GetComponent<VehicleNitro>().DurationForLevel(level), VehicleNitro.ThrustForLevel(level));

    private (float dragPerMps, float grip, float peakSlip) EstimateWheelLosses(bool awd, float tyreGrip,float tireLongitudinalGrip)
    {
        var assists = GetComponent<VehicleAssistSystem>();
        float drag = 0f, sprungMass = 0f, gripMass = 0f;
        foreach (var wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            var collider = wheel.collider;
            float radius = Mathf.Max(.05f, collider.radius);
            drag += car.OriginalWheelDamping(collider) / (radius * radius);
            sprungMass += collider.sprungMass;
            if (awd || !wheel.steering)
                gripMass += collider.sprungMass * (assists != null ? assists.DryForwardPeakCoefficient(wheel) : 1f);
        }
        float grip = sprungMass > .01f ? gripMass / sprungMass : awd ? 1f : .5f;
        return (drag, Mathf.Max(.10f, grip * tyreGrip*tireLongitudinalGrip), car.ActivePhysicsProfile.longitudinalPeakSlip);
    }

    // Straight-line approximation, never a measured result: no tyre dynamics,
    // aerodynamic wind or grade; constant friction over the full vehicle load,
    // ideal gear selection and the installed transmission's shift duration.
    private static IdealPerformance EstimateIdealPerformance(PowertrainMetrics metrics, float mass, int gears, float gripScale,
        (float dragPerMps, float grip, float peakSlip) wheels, (float duration, float thrust) boost)
    {
        gears = Mathf.Clamp(gears, MinGearCount, MaxGearCount);
        mass = Mathf.Max(1f, mass);
        var ratios = new float[gears];
        for (int i = 0; i < gears; i++) ratios[i] = metrics.ForwardRatioFor(i + 1, gears);
        float limit = metrics.ElectronicLimitKmh;
        float grip = gripScale * mass * 9.81f;
        float drivenGrip = wheels.grip * mass * 9.81f;
        float wheelDrag = wheels.dragPerMps * metrics.WheelDampingRateMultiplier;
        float top = -1f;
        float RoadLoad(float speed) => IdealResistance(metrics, speed) + speed * wheelDrag;
        // On the rising part of the tyre curve, the drive force also produces
        // wheel overspeed. This can bring the actual redline below the speed
        // calculated from unloaded tyre circumference.
        float LoadedWheelSpeed(float speed, float load) => speed *
            (1f + wheels.peakSlip * Mathf.Clamp01(load / drivenGrip));
        bool CanHold(float kmh)
        {
            float speed = kmh / 3.6f;
            float load = RoadLoad(speed), wheelSpeed = LoadedWheelSpeed(speed, load);
            for (int gear = 0; gear < gears; gear++)
                if (IdealWheelForce(metrics, ratios[gear], wheelSpeed, drivenGrip) >= load) return true;
            return false;
        }
        for (float kmh = 1f; kmh <= limit; kmh += .5f)
            if (CanHold(kmh)) top = kmh;
        if (limit > 0f && CanHold(limit)) top = limit;
        float topMps = top / 3.6f;
        bool gearingLimited = top > 0f && top < limit - 1f &&
            IdealRpm(metrics, ratios[gears - 1], LoadedWheelSpeed(topMps, RoadLoad(topMps))) >= metrics.RedlineRpm * .995f;
        float elapsed = 0f, speedMps = 0f, travelled = 0f;
        float t100 = -1f, t160 = -1f, quarterTime = -1f, quarterSpeed = -1f;
        int currentGear = 0;
        const float step = .04f;
        const float quarterMile = 402.336f;
        while (elapsed < 90f && (quarterTime < 0f || (t160 < 0f && top >= 160f)))
        {
            float currentForce = IdealWheelForce(metrics, ratios[currentGear], speedMps, grip);
            if (currentGear + 1 < gears)
            {
                float rpm = IdealRpm(metrics, ratios[currentGear], speedMps);
                float nextRpm = IdealRpm(metrics, ratios[currentGear + 1], speedMps);
                float nextForce = IdealWheelForce(metrics, ratios[currentGear + 1], speedMps, grip);
                if (nextRpm >= 1500f && (rpm >= metrics.RedlineRpm * .98f || nextForce > currentForce * 1.02f))
                { currentGear++; elapsed += metrics.ShiftDurationSeconds; currentForce = nextForce; }
            }
            float acceleration = (currentForce - RoadLoad(speedMps)) / mass;
            if (elapsed < boost.duration)
                acceleration += boost.thrust * (1f - Mathf.InverseLerp(limit - 10f, limit, speedMps * 3.6f));
            if (acceleration <= .001f && (speedMps < .01f || quarterTime >= 0f)) break;
            float oldSpeed = speedMps, oldTime = elapsed;
            speedMps = Mathf.Min(limit / 3.6f, speedMps + Mathf.Max(0f, acceleration) * step);
            float nextDistance = travelled + (oldSpeed + speedMps) * .5f * step;
            elapsed += step;
            if (t100 < 0f && speedMps >= 100f / 3.6f)
                t100 = Mathf.Lerp(oldTime, elapsed, Mathf.InverseLerp(oldSpeed, speedMps, 100f / 3.6f));
            if (t160 < 0f && speedMps >= 160f / 3.6f)
                t160 = Mathf.Lerp(oldTime, elapsed, Mathf.InverseLerp(oldSpeed, speedMps, 160f / 3.6f));
            if (quarterTime < 0f && nextDistance >= quarterMile)
            {
                float fraction = Mathf.InverseLerp(travelled, nextDistance, quarterMile);
                quarterTime = Mathf.Lerp(oldTime, elapsed, fraction);
                quarterSpeed = Mathf.Lerp(oldSpeed, speedMps, fraction) * 3.6f;
            }
            travelled = nextDistance;
        }
        return new IdealPerformance { zeroTo100 = t100, zeroTo160 = t160, quarterTime = quarterTime, quarterSpeed = quarterSpeed,
            topSpeed = top, gearingLimited = gearingLimited };
    }
    private static float IdealRpm(PowertrainMetrics metrics, float ratio, float speedMps) =>
        speedMps * 60f * ratio * metrics.FinalDriveRatio / (2f * Mathf.PI * Mathf.Max(.05f, metrics.WheelRadiusM));
    private static float IdealWheelForce(PowertrainMetrics metrics, float ratio, float speedMps, float grip)
    {
        float rpm = IdealRpm(metrics, ratio, speedMps);
        if (rpm > metrics.RedlineRpm) return 0f;
        rpm = Mathf.Max(1500f, rpm); // simple slipping-clutch assumption at launch
        return Mathf.Min(grip, metrics.TorqueNmAtRpm(rpm) * ratio * metrics.FinalDriveRatio *
            metrics.DrivetrainEfficiency / Mathf.Max(.05f, metrics.WheelRadiusM));
    }
    private static float IdealResistance(PowertrainMetrics metrics, float speedMps) =>
        metrics.RollingResistanceN + .5f * metrics.AirDensityKgPerM3 * metrics.DragAreaM2 * speedMps * speedMps;
    private static string PowertrainLimit(PowertrainSetup setup, PowertrainMetrics metric)
    {
        if (metric.EffectiveEngineStage + .01f >= metric.RequestedEngineStage)
            return metric.HasLegacyBaseline ? "Bisherige Motorbasis bleibt erhalten." : "Bauteile wirken gemeinsam auf den Build.";
        string parts = "";
        float cap = metric.EffectiveEngineStage;
        void Add(string label) { parts += parts.Length == 0 ? label : ", " + label; }
        if (!metric.UsesForcedInduction && cap <= .451f) Add("Aufladungsumbau");
        else if (Mathf.Abs(cap - (NeonPowertrainModel.InductionStage(setup) + .5f)) < .01f) Add("Aufladung");
        if (Mathf.Abs(cap - (setup.FuelSystem + .5f)) < .01f) Add("Kraftstoff");
        if (Mathf.Abs(cap - (setup.Internals + .5f)) < .01f) Add("Innereien");
        if (Mathf.Abs(cap - (setup.Cooling + .75f)) < .01f) Add("Kühlung");
        return "Engpass: " + (parts.Length == 0 ? "Motor-Build" : parts);
    }

    private static void GraphLine(Vector2 from, Vector2 to, Color color, float thickness)
    {
        Vector2 delta = to - from;
        if (delta.sqrMagnitude < .0001f) return;
        Matrix4x4 old=GUI.matrix;
        GUI.matrix=old*Matrix4x4.TRS(new Vector3(from.x,from.y,0f),Quaternion.Euler(0f,0f,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg),Vector3.one);
        Panel(new Rect(0f,-thickness*.5f,delta.magnitude,thickness),color);
        GUI.matrix=old;
    }

    private bool UiButton(Rect rect,string label,bool active=false)
    {
        Panel(rect,active ? new Color(.62f,.065f,.075f,.98f) : new Color(.095f,.105f,.12f,.95f),2f);
        var style=new GUIStyle(valueStyle) { fontSize=12, clipping=TextClipping.Overflow };
        style.normal.textColor=GUI.enabled ? Color.white : new Color(.45f,.48f,.5f);
        return GUI.Button(rect,label,style);
    }

    private void DrawDynoInterface(Color dark,Color accent)
    {
        if(workshopStation==0 && !showDynoResults) {
            Panel(new Rect(920,325,340,217),dark,3);
            PowertrainMetrics installed = savedPartsMetrics ?? car.AppliedPowertrain;
            PowertrainMetrics candidate = LiveWorkshopPowertrain();
            GUI.Label(new Rect(934,334,310,24),"MOTORLEISTUNG",bodyStyle);
            GUI.Label(new Rect(934,361,310,22),"EINGEBAUT  " + Mathf.RoundToInt(installed.PeakPowerPS) + " PS  ·  " +
                Mathf.RoundToInt(installed.PeakTorqueNm) + " Nm",smallStyle);
            GUI.Label(new Rect(934,388,310,24),(comparing ? "VORHER  " : "VORSCHAU  ") + Mathf.RoundToInt(candidate.PeakPowerPS) + " PS  ·  " +
                Mathf.RoundToInt(candidate.PeakTorqueNm) + " Nm",valueStyle);
            string limit = !comparing && profile.CurrentPowertrainMigrated ? PowertrainLimit(WorkshopPowertrain(false), candidate) : "";
            GUI.Label(new Rect(934,416,310,22), limit.StartsWith("Engpass:") ? limit :
                HasUnconfirmedDynoSetup() ? "Vorschau · erst übernehmen oder abbrechen" :
                car.PowertrainChangePending || car.DrivetrainChangePending ? "Übernahme läuft …" : "Übernommene Motorleistung", smallStyle);
            GUI.Label(new Rect(934,450,310,20),"MOTORSTUFE STIMMT TEILE AUTOMATISCH AB",smallStyle);
            bool enabled=GUI.enabled;
            GUI.enabled=!WorkshopTransitioning && !workshopDyno.IsActive;
            bool unconfirmed = HasUnconfirmedDynoSetup();
            if(UiButton(new Rect(934,473,310,32),unconfirmed ? "ÜBERNEHMEN & PRÜFEN" : "LEISTUNGSPRÜFUNG STARTEN")) {
                if(unconfirmed) ConfirmAndStartDyno(); else StartDynoRun();
            }
            if(workshopDyno.Samples.Count>0 && UiButton(new Rect(934,508,310,25),"LETZTES ERGEBNIS")) showDynoResults=true;
            GUI.enabled=enabled;
            return;
        }
        Panel(new Rect(920,280,340,showDetails ? 298 : 278),dark,3);
        GUI.Label(new Rect(934,287,310,25),"LEISTUNGSPRÜFSTAND",bodyStyle);
        bool old=GUI.enabled;
        GUI.enabled=!WorkshopTransitioning && !workshopDyno.IsActive;
        bool unconfirmedResult = HasUnconfirmedDynoSetup();
        if(UiButton(new Rect(934,318,98,30),unconfirmedResult ? "ÜBERNEHMEN" : "STARTEN")) {
            if(unconfirmedResult) ConfirmAndStartDyno(); else StartDynoRun();
        }
        GUI.enabled=!WorkshopTransitioning && workshopStation==1 && workshopDyno.IsActive;
        if(UiButton(new Rect(1038,318,98,30),"BEENDEN")) StopDynoRun(false);
        if(UiButton(new Rect(1142,318,102,30),"ABBRUCH")) StopDynoRun(true);
        GUI.enabled=old;
        GUI.Label(new Rect(934,355,310,23),Mathf.RoundToInt(workshopDyno.EngineRpm)+" U/min   "+workshopDyno.EnginePowerPS.ToString("0.0")+" PS   "+workshopDyno.EngineTorqueNm.ToString("0")+" Nm",smallStyle);
        Rect graph=new Rect(940,391,292,103);
        Panel(graph,new Color(.045f,.05f,.06f,.8f));
        float redline=runMetrics!=null ? runMetrics.RedlineRpm : car.MaxEngineRpm;
        float maxPower=Mathf.Max(100f,Mathf.Max(runMetrics!=null ? runMetrics.PeakPowerPS : workshopDyno.PeakPowerPS,workshopDyno.PreviousPeakPowerPS)*1.1f);
        DrawDynoCurve(workshopDyno.PreviousSamples,graph,redline,maxPower,new Color(.45f,.48f,.51f));
        DrawDynoCurve(workshopDyno.Samples,graph,redline,maxPower,accent);
        GUI.Label(new Rect(934,500,310,22),"MAX "+workshopDyno.PeakPowerPS.ToString("0.0")+" PS / "+workshopDyno.PeakTorqueNm.ToString("0")+" Nm",smallStyle);
        string line=showDetails ? "Motor "+workshopDyno.EnginePowerKw.ToString("0.0")+" kW · Rad "+workshopDyno.WheelPowerKw.ToString("0.0")+" kW" : "GAS: "+NeonInputBindings.Label(NeonInputBindings.Action.DriveForward)+" · "+DynoStateLabel();
        GUI.Label(new Rect(934,526,310,22),line,smallStyle);
        if(showDetails) GUI.Label(new Rect(934,548,310,22),"PS bei "+Mathf.RoundToInt(workshopDyno.PeakPowerRpm)+" · Nm bei "+Mathf.RoundToInt(workshopDyno.PeakTorqueRpm)+" U/min",smallStyle);
    }

    private string DynoStateLabel()
    {
        switch(workshopDyno.State) {
            case NeonWorkshopDyno.RunState.Running: return "Messlauf";
            case NeonWorkshopDyno.RunState.Coasting: return "Auslauf";
            case NeonWorkshopDyno.RunState.Complete: return "Abgeschlossen";
            case NeonWorkshopDyno.RunState.Aborted: return "Abgebrochen";
            default: return "Bereit";
        }
    }

    private void DrawDynoCurve(System.Collections.Generic.IReadOnlyList<NeonWorkshopDyno.Sample> points,Rect graph,float redline,float maximum,Color color)
    {
        int stride=Mathf.Max(1,points.Count/180);
        for(int i=stride;i<points.Count;i+=stride) {
            var a=points[i-stride]; var b=points[i];
            GraphLine(new Vector2(graph.x+graph.width*Mathf.Clamp01(a.Rpm/redline),graph.yMax-graph.height*Mathf.Clamp01(a.PowerPS/maximum)),
                new Vector2(graph.x+graph.width*Mathf.Clamp01(b.Rpm/redline),graph.yMax-graph.height*Mathf.Clamp01(b.PowerPS/maximum)),color,1.4f);
        }
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (car == null) return;
        EnsureStyles();
        float scale = Mathf.Clamp(Mathf.Min(Screen.height / 720f, Screen.width / 1100f), .55f, 1.4f);
        smallStyle.fontSize = Mathf.RoundToInt(13f * scale);
        if (!ShopOpen)
        {
            if (Time.time < noticeUntil)
            {
                Rect msg = new Rect((Screen.width - 330f * scale) * .5f, 70f * scale, 330f * scale, 34f * scale);
                Panel(msg, new Color(.02f, .04f, .06f, .92f), 6f * scale);
                GUI.Label(msg, notice, valueStyle);
            }
            if (!ShouldShowWorkshopPrompt()) return;
            Rect prompt = new Rect((Screen.width - 380f * scale) * .5f, 22f * scale, 380f * scale, 38f * scale);
            Panel(prompt, new Color(.02f, .04f, .06f, .94f), 6f * scale);
            var walker = GetComponent<GarageFirstPerson>();
            string interact = NeonInputBindings.Label(NeonInputBindings.Action.Interact);
            if (walker != null && !walker.IsOnFoot)
            {
                if (CanOpen()) { if (GUI.Button(prompt, "TUNING ÖFFNEN", buttonStyle)) TryOpenShop(); }
                else GUI.Label(prompt, "ZUM TUNEN IM MARKIERTEN BEREICH ANHALTEN", valueStyle);
            }
            else if (CanOpen()) { if (GUI.Button(prompt, "TUNING-SHOP ÖFFNEN  ·  " + interact, buttonStyle)) TryOpenShop(); }
            else GUI.Label(prompt, "Zum Tunen zuerst anhalten", valueStyle);
            return;
        }
        if (profile == null || profile.Categories == null) return;
        HandleWorkshopCameraGesture();
        DrawWorkshopMenu();
        if (transitionFade > 0f)
            Panel(new Rect(0, 0, Screen.width, Screen.height), new Color(.012f, .014f, .018f, transitionFade));
    }
}
