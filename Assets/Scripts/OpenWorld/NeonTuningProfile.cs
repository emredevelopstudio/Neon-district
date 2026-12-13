#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Workshop-owned installation facts only. This does not calculate or apply
// physics; a future chassis API can consume the same per-car selection.
public readonly struct WorkshopChassisSelection
{
    public readonly string VehicleId;
    public readonly int RideHeight, Brakes, Suspension, Tires, WeightReduction;
    public WorkshopChassisSelection(string vehicleId, int rideHeight, int brakes, int suspension, int tires, int weightReduction)
    {
        VehicleId = vehicleId; RideHeight = rideHeight; Brakes = brakes;
        Suspension = suspension; Tires = tires; WeightReduction = weightReduction;
    }
}

// Separate, per-vehicle workshop profiles. No existing tuning preferences are modified.
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed class NeonTuningProfile : MonoBehaviour
{
    public const int DrivetrainCategory = 25;
    // Indices are part of the v1 save format. Extend only at the end.
    public const int IntakeCategory = 26, FuelCategory = 27, IntercoolerCategory = 28,
        InternalsCategory = 29, CoolingCategory = 30;
    public const int DamperCategory = 31, AntiRollCategory = 32, SuperchargerCategory = 33;
    public const int CylinderHeadCategory = 34, CamshaftCategory = 35, IgnitionCategory = 36;
    public const int HandlingStyleCategory = 37;
    internal const int NeutralHandlingStyle = 2, MaxHandlingStyle = 4;
    internal const int DifferentialAdjustment = NeonWorkshopCatalog.End, HandbrakeAdjustment = DifferentialAdjustment + 1;
    public const int CategoryCount = NeonVisualParts.End;
    internal const int NitroOwnershipCategory = 100;
    public const int RideHeightCategory = 9;
    public const int DefaultRideHeightLevel = 4;
    public const int MaxRideHeightLevel = 5;
    internal const float RideHeightStepMetres = .02f;
    private const float ExtraBumpTravelMetres = .065f;
    public const string PowertrainBaselineSuffix = ".powertrainBaseline";
    public const int PowertrainBaselineUnitsPerStage = 6300, MaxPowertrainBaselineUnits = 18900;
    public string VehicleId { get; private set; }
    public string[] Categories { get; } = WithCatalogNames(new[] {
        "Frontstoßstange / Frontlippe", "Heckstoßstange / Diffusor", "Seitenschweller",
        "Spoiler / Heckflügel", "Motorhaube", "Felgen", "Felgengröße", "Felgenfarbe",
        "Bremssättel", "Tieferlegung", "Lackfarbe", "Lackoberfläche", "Scheibentönung",
        "Auspuffendrohre", "Kennzeichen", "Unterbodenbeleuchtung",
        "Motorleistung", "Aufladung / Umbau", "ECU-Abstimmung", "Getriebe", "Bremsen",
        "Fahrwerk", "Reifen", "Gewichtsreduzierung", "Auspuffanlage", "Antriebsumbau",
        "Ansaugung", "Kraftstoffsystem", "Ladeluftkühlung", "Motorinnereien", "Motorkühlung",
        "Dämpfer", "Stabilisatoren", "Kompressor", "Zylinderkopf", "Nockenwelle", "Zündung",
        "Handling-Stil"
    });
    private static string[] WithCatalogNames(string[] names)
    {
        Array.Resize(ref names, CategoryCount);
        for (int item = NeonWorkshopCatalog.First; item < NeonWorkshopCatalog.End; item++)
            names[item] = NeonWorkshopCatalog.Get(item).Name;
        names[DifferentialAdjustment] = "Differenzialsperre";
        names[HandbrakeAdjustment] = "Handbremskraft";
        for(int i=0;i<NeonVisualParts.Count;i++) names[NeonVisualParts.First+i]=NeonVisualParts.Names[i];
        return names;
    }
    private static readonly string[] HandlingStyles = { "Drift", "Drift-betont", "Ausgewogen", "Grip-betont", "Grip" };
    private const string Prefix = "NeonDistrict.Workshop.Profile.v1.";
    private const int RimColor = 7, Caliper = 8, RideHeight = RideHeightCategory, Paint = 10, Finish = 11, Glass = 12, Glow = 15;
    private const int Engine = 16, Turbo = 17, Ecu = 18, Transmission = 19, Brakes = 20, Suspension = 21, Tires = 22, Weight = 23, Exhaust = 24;
    internal static readonly int[] OwnedPartCategories = WithCatalogOwnership(new[] {
        Paint, Finish, RimColor, Caliper, Glass, Glow,
        Engine, Turbo, Ecu, Transmission, Exhaust, IntakeCategory, FuelCategory,
        IntercoolerCategory, InternalsCategory, CoolingCategory, SuperchargerCategory,
        CylinderHeadCategory, CamshaftCategory, IgnitionCategory, Brakes, Suspension, Tires, Weight, NitroOwnershipCategory
    });
    private static int[] WithCatalogOwnership(int[] categories)
    {
        int first = categories.Length;
        Array.Resize(ref categories, first + NeonWorkshopCatalog.End - NeonWorkshopCatalog.First + NeonVisualParts.Count);
        for (int item = NeonWorkshopCatalog.First; item < NeonWorkshopCatalog.End; item++)
            categories[first + item - NeonWorkshopCatalog.First] = item;
        for(int i=0;i<NeonVisualParts.Count;i++)categories[first+NeonWorkshopCatalog.End-NeonWorkshopCatalog.First+i]=NeonVisualParts.First+i;
        return categories;
    }
    private static readonly Color[] PaintColors = { Color.white, new Color(.06f,.38f,.8f), new Color(.72f,.035f,.045f), new Color(.04f,.045f,.055f), new Color(.73f,.72f,.68f) };
    private static readonly Color[] RimColors = { Color.white, new Color(.14f,.15f,.17f), new Color(.74f,.58f,.27f), new Color(.7f,.71f,.73f) };
    private static readonly Color[] CaliperColors = { Color.white, new Color(.8f,.035f,.025f), new Color(.96f,.68f,.03f), new Color(.025f,.35f,.85f) };
    private static readonly Color[] GlowColors = { Color.clear, new Color(.05f,.75f,1f), new Color(.85f,.02f,.5f), new Color(.18f,1f,.32f) };
    private int[] saved, current;
    private bool savedPowertrainMigrated, currentPowertrainMigrated;
    private int savedBaselineUnits, currentBaselineUnits;
    private PrototypeCarController car;
    private Rigidbody body;
    private VillaVehicleSelection selection;
    private float baseBrake, baseMass;
    private readonly Dictionary<WheelCollider, (JointSpring spring, Vector3 center, float travel)> baseSuspension =
        new Dictionary<WheelCollider, (JointSpring, Vector3, float)>();
    private readonly List<MaterialBinding> bindings = new List<MaterialBinding>();
    private Light underglow;
    private bool preview;
    private int highlightedIndex = -1;
    private int refreshFrame;
    private sealed class MaterialBinding
    {
        public Renderer renderer;
        public Material[] original;
        public Material[] working;
        public int[] kind; // 1 paint, 2 rim, 3 caliper, 4 window
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SubscribeSceneLoads()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }

    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var controller in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (controller.gameObject.scene == scene && controller.GetComponent<NeonTuningProfile>() == null)
                controller.gameObject.AddComponent<NeonTuningProfile>();
    }
    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        body = GetComponent<Rigidbody>();
        selection = GetComponent<VillaVehicleSelection>();
        baseBrake = car.brakeTorque; baseMass = body.mass;
        if (car.wheels != null) foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && !baseSuspension.ContainsKey(wheel.collider))
                baseSuspension.Add(wheel.collider, (wheel.collider.suspensionSpring, wheel.collider.center, wheel.collider.suspensionDistance));
        saved = new int[Categories.Length]; current = new int[Categories.Length];
        LoadVehicle();
    }
    private void Start() { CreateAttachmentPoints(); Apply(); refreshFrame = Time.frameCount + 2; if(GetComponent<NeonVisualTuning>()==null)gameObject.AddComponent<NeonVisualTuning>(); }

    // Named placeholders only. No aftermarket mesh is implied or installed.
    // Coordinates are approximate for the shared 4.58 m chassis; a future
    // vehicle-specific part must supply its own offset and compatibility data.
    private void CreateAttachmentPoints()
    {
        if (transform.Find("Tuning Attachment Points") != null) return;
        var root = new GameObject("Tuning Attachment Points").transform;
        root.SetParent(transform, false);
        AddAttachmentPoint(root, "Front_Bumper", new Vector3(0f, -.05f, 2.15f));
        AddAttachmentPoint(root, "Front_Lip", new Vector3(0f, -.45f, 2.15f));
        AddAttachmentPoint(root, "Rear_Bumper", new Vector3(0f, -.05f, -2.15f));
        AddAttachmentPoint(root, "Rear_Diffuser", new Vector3(0f, -.45f, -2.15f));
        AddAttachmentPoint(root, "Side_Skirt_Left", new Vector3(-.9f, -.45f, 0f));
        AddAttachmentPoint(root, "Side_Skirt_Right", new Vector3(.9f, -.45f, 0f));
        AddAttachmentPoint(root, "Rear_Spoiler", new Vector3(0f, .55f, -1.9f));
        AddAttachmentPoint(root, "Rear_Wing", new Vector3(0f, .55f, -1.9f));
        AddAttachmentPoint(root, "Hood", new Vector3(0f, .42f, 1.15f));
        AddAttachmentPoint(root, "Exhaust_Tips", new Vector3(0f, -.35f, -2.15f));
        AddAttachmentPoint(root, "License_Plate_Front", new Vector3(0f, -.05f, 2.2f));
        AddAttachmentPoint(root, "License_Plate_Rear", new Vector3(0f, -.05f, -2.2f));
        if (car.wheels == null) return;
        for (int i = 0; i < car.wheels.Length; i++)
        {
            var wheel = car.wheels[i];
            if (wheel == null || wheel.collider == null) continue;
            Vector3 p = transform.InverseTransformPoint(wheel.collider.transform.position);
            string axle = wheel.steering ? "Front" : "Rear";
            string side = p.x < 0f ? "Left" : "Right";
            AddAttachmentPoint(root, "Wheel_" + axle + "_" + side + "_" + (i + 1), p);
        }
    }
    private static void AddAttachmentPoint(Transform root, string name, Vector3 localPosition)
    {
        var point = new GameObject(name).transform;
        point.SetParent(root, false);
        point.localPosition = localPosition;
    }
    private bool customerLoan;

    private void Update()
    {
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        string id = selection != null ? selection.ActiveVehicleId : "bmw";
        if (id != VehicleId || customerLoan != (selection?.CustomerLoanActive == true))
        { RestoreMaterials(); LoadVehicle(); refreshFrame = Time.frameCount + 1; }
        if (refreshFrame != 0 && Time.frameCount >= refreshFrame) { refreshFrame = 0; RebindMaterials(); Apply(); }
    }
    private void LoadVehicle()
    {
        VehicleId = selection != null ? selection.ActiveVehicleId : "bmw";
        customerLoan = selection?.CustomerLoanActive == true;
        UsedCondition = customerLoan ? NeonDealerTestDrive.Active?.Offer?.conditionPermille ?? 0 :
            GarageVehicleCollection.SavedUsedCondition(VehicleId);
        bool loan = customerLoan || NeonPrologueData.IsLoan(VehicleId);
        saved = loan ? new int[CategoryCount] : ReadSavedLevels(VehicleId);
        if (loan)
            for (int i = 0; i < saved.Length; i++) saved[i] = DefaultLevel(VehicleId, i);
        string baselineKey = Prefix + VehicleId + PowertrainBaselineSuffix;
        int baseline = PlayerPrefs.GetInt(baselineKey, 0);
        savedPowertrainMigrated = loan ||
            PlayerPrefs.HasKey(baselineKey) && baseline >= 0 && baseline <= MaxPowertrainBaselineUnits;
        if (PlayerPrefs.HasKey(baselineKey) && !savedPowertrainMigrated)
            Debug.LogWarning("Invalid saved powertrain baseline for " + VehicleId + "; legacy mode retained.");
        savedBaselineUnits = savedPowertrainMigrated && !loan ? baseline : 0;
        currentPowertrainMigrated = savedPowertrainMigrated; currentBaselineUnits = savedBaselineUnits;
        Array.Copy(saved, current, saved.Length); preview = false; Apply();
    }
    public int GetLevel(int index) { return current != null && index >= 0 && index < current.Length ? current[index] : 0; }
    public int GetSavedLevel(int index) { return saved != null && index >= 0 && index < saved.Length ? saved[index] : 0; }
    // Fixed-size catalogue of saved visual presets. Preview highlighting and
    // arbitrary materials never travel over the network.
    internal int OnlineAppearance =>
        GetSavedLevel(Paint) + 5 * (GetSavedLevel(Finish) + 3 * (GetSavedLevel(RimColor) +
        4 * (GetSavedLevel(Caliper) + 4 * GetSavedLevel(Glass))));

    internal static Color OnlinePaintColor(int paintIndex) => PaintColors[paintIndex];

    internal static void ApplyOnlineAppearance(GameObject model, string vehicle, int style)
    {
        if (style < 0 || style >= 720) return;
        int paint = style % 5; style /= 5;
        int finish = style % 3; style /= 3;
        int rim = style % 4; style /= 4;
        int caliper = style % 4, glass = style / 4;
        var block = new MaterialPropertyBlock();
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            if (vehicle == "c63_coupe" && renderer.name.ToLowerInvariant().Contains("interior")) continue;
            var materials = renderer.sharedMaterials;
            for (int slot = 0; slot < materials.Length; slot++)
            {
                var material = materials[slot];
                if (material == null) continue;
                int kind = MaterialKind(vehicle, material.name);
                if (kind == 0) continue;
                int level = kind == 1 ? paint : kind == 2 ? rim : kind == 3 ? caliper : glass;
                if (level == 0 && (kind != 1 || finish == 0)) { renderer.SetPropertyBlock(null, slot); continue; }
                block.Clear();
                if (level > 0)
                {
                    Color color = kind == 1 ? PaintColors[level] : kind == 2 ? RimColors[level] :
                        kind == 3 ? CaliperColors[level] : new Color(.20f, .23f, .28f, level == 1 ? .7f : .4f);
                    if (material.HasProperty("baseColorFactor")) block.SetColor("baseColorFactor", color);
                    if (material.HasProperty("_BaseColor")) block.SetColor("_BaseColor", color);
                    if (material.HasProperty("_Color")) block.SetColor("_Color", color);
                }
                if (kind == 1 && finish > 0)
                {
                    if (finish == 2 && material.HasProperty("clearcoatFactor"))
                        block.SetFloat("clearcoatFactor", 0f);
                    float metallic = finish == 1 ? .8f : 0f;
                    float smooth = finish == 1 ? .85f : .1f;
                    if (material.HasProperty("metallicFactor")) block.SetFloat("metallicFactor", metallic);
                    if (material.HasProperty("roughnessFactor")) block.SetFloat("roughnessFactor", 1f - smooth);
                    if (material.HasProperty("_Metallic")) block.SetFloat("_Metallic", metallic);
                    if (material.HasProperty("_Smoothness")) block.SetFloat("_Smoothness", smooth);
                    if (material.HasProperty("_Glossiness")) block.SetFloat("_Glossiness", smooth);
                }
                renderer.SetPropertyBlock(block, slot);
            }
        }
    }
    // Serializable levels remain owned by this profile and the central save;
    // these views are the adapter input, not a second configuration store.
    private WorkshopChassisSelection ChassisSelection(int[] levels) => new WorkshopChassisSelection(
        VehicleId, levels[RideHeight], levels[Brakes], levels[Suspension], levels[Tires], levels[Weight]);
    public WorkshopChassisSelection CurrentChassisSelection => ChassisSelection(current);
    public WorkshopChassisSelection SavedChassisSelection => ChassisSelection(saved);
    public bool SavedPowertrainMigrated => savedPowertrainMigrated;
    public bool CurrentPowertrainMigrated => currentPowertrainMigrated;
    internal int UsedCondition { get; private set; }
    public static bool IsEngineCategory(int index) => index == Engine || index == Turbo || index == SuperchargerCategory || index == Ecu || index == Exhaust ||
        (index >= IntakeCategory && index <= CoolingCategory) || (index >= CylinderHeadCategory && index <= IgnitionCategory) ||
        (index >= NeonWorkshopCatalog.Air && index <= NeonWorkshopCatalog.Exhaust);
    private static bool IsPowertrainCategory(int index) => IsEngineCategory(index) || index == Transmission || index == NeonWorkshopCatalog.Clutch;
    public PowertrainSetup BuildPowertrainSetup(bool useSaved)
    {
        if (NeonPrologueData.IsLoan(VehicleId)) return NeonPrologueData.LoanBuild().Motor;
        if (customerLoan) return new PowertrainSetup(VehicleId, 0);
        int[] values = useSaved ? saved : current;
        bool migrated = useSaved ? savedPowertrainMigrated : currentPowertrainMigrated;
        int units = useSaved ? savedBaselineUnits : currentBaselineUnits;
        if (values == null) throw new InvalidOperationException("Powertrain profile is not initialized.");
        return PowertrainFromLevels(VehicleId, values, migrated, units, UsedCondition);
    }
    public static int[] ReadSavedLevels(string id)
    {
        var values = new int[CategoryCount];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = Mathf.Clamp(PlayerPrefs.GetInt(LevelKey(id, i), DefaultLevel(id, i)), 0, MaximumLevel(i));
        }
        if (values[SuperchargerCategory] > 0) values[Turbo] = 0;
        return values;
    }

    internal static int DefaultLevel(string model, int category) => category == RideHeight ? DefaultRideHeightLevel :
        category == HandlingStyleCategory || category == DifferentialAdjustment || category == HandbrakeAdjustment ? NeutralHandlingStyle :
        category == DrivetrainCategory ? (int)PrototypeCarController.StockDrivetrainForVehicle(model) : 0;

    // Older workshop visits wrote all levels, including the old ride-height
    // default. A separate key makes the new baseline apply to every existing car.
    internal static string LevelKey(string id, int category) =>
        category == RideHeight ? Prefix + id + ".rideHeight" : Prefix + id + "." + category;
    internal static string PartOwnershipKey(string id, int category) => Prefix + id + ".owned." + category;

    private int OwnedLevels(int category, int installed)
    {
        if (NeonWorkshopCatalog.Contains(category))
            return PlayerPrefs.GetInt(PartOwnershipKey(VehicleId, category), 0) | 1 |
                (installed > 0 ? 1 << (installed - 1) : 0);
        bool tiered = IsPerformancePart(category);
        int inherited = tiered ? (1 << (installed + 1)) - 1 : 1 | (1 << installed);
        return PlayerPrefs.GetInt(PartOwnershipKey(VehicleId, category), 0) | inherited;
    }

    internal bool OwnsPart(int category, int level, int installed) => (OwnedLevels(category, installed) & (1 << level)) != 0;

    internal int LegacyCatalogLevel(int item, int installedNitro)
    {
        if (item == NeonWorkshopCatalog.Nitro) return Mathf.Min(3, installedNitro + 1);
        if (item == NeonWorkshopCatalog.Induction && saved[SuperchargerCategory] > 0)
            return saved[SuperchargerCategory] == 3 ? 4 : saved[SuperchargerCategory];
        return GetSavedLevel(NeonWorkshopCatalog.Get(item).LegacyCategory);
    }

    internal int LegacyCatalogVariant(int item, int installedNitro) => NeonWorkshopCatalog.LegacyVariant(
        item, LegacyCatalogLevel(item, installedNitro), item == NeonWorkshopCatalog.Induction && saved[SuperchargerCategory] > 0);

    internal bool OwnsCatalogPart(int item, int variant, int installedNitro) =>
        (saved[item] == 0 && LegacyCatalogVariant(item, installedNitro) == variant) || OwnsPart(item, variant, saved[item]);

    internal int MissingClubRank(int item, int variant, int installedNitro, int rank) =>
        NeonClubUnlocks.MissingRank(NeonWorkshopCatalog.ClubRank(item, variant), rank,
            NeonWorkshopCatalog.Contains(item) && OwnsCatalogPart(item, variant, installedNitro));

    internal int MissingPreviewClubRank(int installedNitro, int rank)
    {
        foreach (int item in NeonWorkshopCatalog.Power)
        {
            if (saved[item] == current[item]) continue;
            int missing = MissingClubRank(item, Math.Max(0, current[item] - 1), installedNitro, rank);
            if (missing != 0) return missing;
        }
        return 0;
    }

    private static bool IsPerformancePart(int category) => IsPowertrainCategory(category) || category == NitroOwnershipCategory ||
        category == Brakes || category == Suspension || category == Tires || category == Weight;

    internal int PartPrice(int category, int level, int installedNitro)
    {
        if (NeonWorkshopCatalog.Contains(category))
            return OwnsCatalogPart(category, level, installedNitro) ? 0 : NeonWorkshopCatalog.Price(category, level);
        if (!IsPerformancePart(category)) return 0;
        int installed = category == NitroOwnershipCategory ? installedNitro : saved[category];
        return OwnsPart(category, level, installed) ? 0 : NeonWorkshopCatalog.StagePrice(level);
    }

    internal int PreviewPrice(int installedNitro, int nextNitro)
    {
        int price = NeonPlayerPropertyCatalog.DiscountedPartPrice(PartPrice(NitroOwnershipCategory, nextNitro, installedNitro));
        foreach (int category in OwnedPartCategories)
        {
            if (category >= CategoryCount || saved[category] == current[category]) continue;
            int level = NeonWorkshopCatalog.Contains(category) ? Mathf.Max(0, current[category] - 1) : current[category];
            price += NeonPlayerPropertyCatalog.DiscountedPartPrice(PartPrice(category, level, installedNitro));
        }
        return price;
    }

    private int AcquisitionMask(int category, int installed, int next, int installedNitro)
    {
        int owned = OwnedLevels(category, installed);
        if (!NeonWorkshopCatalog.Contains(category)) return owned | (1 << next);
        if (installed == 0) owned |= 1 << LegacyCatalogVariant(category, installedNitro);
        return owned | (1 << Mathf.Max(0, next - 1));
    }

    internal void WritePreview(NeonOwnedVehicle vehicle, int installedNitro, int nextNitro, Action<string, int> write)
    {
        vehicle?.SetLevels(current);
        foreach (int category in OwnedPartCategories)
        {
            int installed = category == NitroOwnershipCategory ? installedNitro : saved[category];
            int next = category == NitroOwnershipCategory ? nextNitro : current[category];
            if (installed != next)
                write(PartOwnershipKey(VehicleId, category), AcquisitionMask(category, installed, next, installedNitro));
        }
        for (int i = 0; i < current.Length; i++) write(LevelKey(VehicleId, i), current[i]);
        if (currentPowertrainMigrated) write(Prefix + VehicleId + PowertrainBaselineSuffix, currentBaselineUnits);
    }
    internal static PowertrainSetup PowertrainFromLevels(string id, int[] values, bool migrated, int units, int usedCondition = 0)
    {
        var setup = new PowertrainSetup(id, 0) {
            Engine = values[Engine], ForcedInduction = values[Turbo], Supercharger = values[SuperchargerCategory],
            Ecu = values[Ecu], Exhaust = values[Exhaust],
            Intake = values[IntakeCategory], FuelSystem = values[FuelCategory], Intercooler = values[IntercoolerCategory],
            Internals = values[InternalsCategory], Cooling = values[CoolingCategory], Transmission = values[Transmission],
            CylinderHead = values[CylinderHeadCategory], Camshaft = values[CamshaftCategory], Ignition = values[IgnitionCategory],
            PreserveLegacyBudget = migrated, LegacyBaselineStage = migrated ? units / (float)PowertrainBaselineUnitsPerStage : 0f
        };
        // Resolve the untouched legacy slots before catalogue overrides. This
        // is a derived baseline, never a bonus accumulated by installation.
        if (NeonPowertrainModel.TryResolve(setup, out var inherited))
        {
            setup.InheritedTorqueNm = inherited.PeakTorqueNm;
            setup.InheritedPowerKw = inherited.PeakPowerKw;
        }
        setup.Intake = NeonWorkshopCatalog.Stage(values, NeonWorkshopCatalog.Air, setup.Intake);
        setup.Intercooler = NeonWorkshopCatalog.Stage(values, NeonWorkshopCatalog.Cooling, setup.Intercooler);
        setup.FuelSystem = NeonWorkshopCatalog.Stage(values, NeonWorkshopCatalog.Fuel, setup.FuelSystem);
        setup.Ecu = NeonWorkshopCatalog.Stage(values, NeonWorkshopCatalog.Ecu, setup.Ecu);
        setup.Exhaust = NeonWorkshopCatalog.Stage(values, NeonWorkshopCatalog.Exhaust, setup.Exhaust);
        setup.CylinderHead = NeonWorkshopCatalog.Stage(values, NeonWorkshopCatalog.Head, setup.CylinderHead);
        setup.Ignition = NeonWorkshopCatalog.Stage(values, NeonWorkshopCatalog.Ignition, setup.Ignition);
        setup.IntakeManifold = NeonWorkshopCatalog.Stage(values, NeonWorkshopCatalog.Intake);
        setup.Electrical = NeonWorkshopCatalog.Stage(values, NeonWorkshopCatalog.Electric);
        setup.Headers = NeonWorkshopCatalog.Stage(values, NeonWorkshopCatalog.Headers);
        setup.CatalogBlock = values[NeonWorkshopCatalog.Block];
        setup.CatalogCam = values[NeonWorkshopCatalog.Cam];
        setup.CatalogInduction = values[NeonWorkshopCatalog.Induction];
        setup.Clutch = values[NeonWorkshopCatalog.Clutch];
        for (int item = NeonWorkshopCatalog.Air; item <= NeonWorkshopCatalog.Exhaust; item++)
            if (values[item] > 0) setup.CatalogEngineMask |= 1 << (item - NeonWorkshopCatalog.First);
        if (setup.CatalogInduction > 0)
        {
            var part = NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Induction, setup.CatalogInduction);
            setup.ForcedInduction = part.Calibration >= 0f ? part.Stage : 0;
            setup.Supercharger = part.Calibration < 0f ? Mathf.Min(3, part.Stage) : 0;
        }
        setup.UsedConditionPermille = usedCondition;
        return setup;
    }

    internal bool HasPreviewChanges
    {
        get
        {
            for (int i = 0; i < current.Length; i++) if (saved[i] != current[i]) return true;
            return savedPowertrainMigrated != currentPowertrainMigrated || savedBaselineUnits != currentBaselineUnits;
        }
    }

    internal int CatalogStage(int item, bool installed = false) => NeonWorkshopCatalog.Stage(installed ? saved : current, item);
    internal NeonWorkshopCatalog.Variant CatalogPart(int item, bool installed = false) =>
        NeonWorkshopCatalog.Selection(item, installed ? GetSavedLevel(item) : GetLevel(item));
    internal static float TireGripBonus(int[] levels)
    {
        if (levels[NeonWorkshopCatalog.Tires] == 0) return .08f * levels[Tires];
        var tire = NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Tires, levels[NeonWorkshopCatalog.Tires]);
        return tire.Stage * (tire.Calibration > 0f ? .035f : .012f);
    }
    internal float CurrentTireGripBonus => TireGripBonus(current);
    internal static float TireLongitudinalGrip(int[] levels,string vehicleId)
    {
        var tire=NeonWorkshopCatalog.Selection(NeonWorkshopCatalog.Tires,levels[NeonWorkshopCatalog.Tires]);
        if(tire.Calibration<=0f || tire.Stage<=0)return 1f;
        // High-grade grip compounds have a separate longitudinal budget.
        // Do not make lateral grip equally sticky to reach a launch target.
        // This is an explicit game calibration of the existing tyre kit;
        // stock and drift tyres retain their own slip/cornering behaviour.
        float quality=UnityEngine.Mathf.Clamp01(tire.Stage/5f);
        return UnityEngine.Mathf.Lerp(1f,NeonVehicleCalibration.ForVehicle(vehicleId).eliteGripTyreLongitudinalScale,quality*quality);
    }
    internal float CatalogTireLongitudinalGrip(bool installed=false) => TireLongitudinalGrip(installed?saved:current,VehicleId);
    internal float CatalogTireSideGrip(bool installed = false)
    {
        var tire = CatalogPart(NeonWorkshopCatalog.Tires, installed);
        return 1f + tire.Stage * (tire.Calibration > 0f ? .045f : -.055f);
    }

    internal float DifferentialKitLock(bool installed = false)
    {
        int kit = CatalogStage(NeonWorkshopCatalog.Differential, installed);
        int adjustment = (installed ? saved : current)[DifferentialAdjustment] - NeutralHandlingStyle;
        return kit * (.035f + .014f * adjustment - .012f * InstalledHandlingBias);
    }

    internal float HandbrakeTorque(bool installed = false)
    {
        int kit = CatalogStage(NeonWorkshopCatalog.Handbrake, installed);
        int adjustment = (installed ? saved : current)[HandbrakeAdjustment] - NeutralHandlingStyle;
        return 3000f * (1f + kit * (.12f + .07f * adjustment - .07f * InstalledHandlingBias));
    }

    internal float ServiceBrakeTorque(bool installed = false)
    {
        var vehicle = NeonVehicleCalibration.ForVehicle(VehicleId);
        // Four-wheel sum of the controller's 0.59-referenced axle mapping is
        // 2/0.59 times this value. Native tyre grip and ABS still set the result.
        float stockTorque = vehicle.massKg * Physics.gravity.magnitude * vehicle.geometry.wheelRadius *
            NeonVehicleCalibration.BrakeReferenceG(VehicleId) * (.59f / 2f);
        return stockTorque * 1.3f * (baseBrake / 2200f) * (1f + .15f * (installed ? saved : current)[Brakes]) *
            (1f + .10f * CatalogStage(NeonWorkshopCatalog.Brakes, installed));
    }

    internal float SpringKitMultiplier(bool installed = false) => (1f + .15f * (installed ? saved : current)[Suspension]) *
        (1f + (.05f + .012f * InstalledHandlingBias) * CatalogStage(NeonWorkshopCatalog.Suspension, installed));
    public NeonVehiclePerformance.Build PerformanceBuild(bool useSaved)
    {
        var result = NeonVehiclePerformance.SavedBuild(VehicleId);
        result.Motor = BuildPowertrainSetup(useSaved);
        result.ComponentMotor = useSaved ? savedPowertrainMigrated : currentPowertrainMigrated;
        NeonVehiclePerformance.SetChassis(result, useSaved ? saved : current);
        var tuning = GetComponent<VehicleTuning>();
        if (tuning != null) {
            result.LegacyEngine = tuning.EngineLevel; result.LegacyTransmission = tuning.TransmissionLevel;
            result.LegacyTires = UsedCondition > 0 ? 0 : tuning.TireLevel; result.GearCount = tuning.GearCount;
        }
        return result;
    }
    public NeonVehiclePerformance.Rating InstalledPerformance => NeonVehiclePerformance.Evaluate(PerformanceBuild(true));
    public NeonVehiclePerformance.Rating PreviewPerformance => NeonVehiclePerformance.Evaluate(PerformanceBuild(false));
    private bool TryBeginPowertrainMigration(out int units)
    {
        units = 0;
        try
        {
            // Only the old four engine categories and legacy engine upgrade were
            // effective on the old path. Intermediate unmarked new values stay
            // in the real setup, but cannot be part of its historical baseline.
            PowertrainSetup old = BuildPowertrainSetup(true);
            old.Engine = Mathf.Clamp(old.Engine, 0, 3); old.ForcedInduction = Mathf.Clamp(old.ForcedInduction, 0, 3);
            old.Ecu = Mathf.Clamp(old.Ecu, 0, 3); old.Exhaust = Mathf.Clamp(old.Exhaust, 0, 3);
            old.Transmission = Mathf.Clamp(old.Transmission, 0, 3);
            old.Intake = old.FuelSystem = old.Intercooler = old.Internals = old.Cooling = old.Supercharger = 0;
            old.CylinderHead = old.Camshaft = old.Ignition = 0;
            old.CatalogBlock = old.CatalogCam = old.CatalogInduction = old.Clutch = old.IntakeManifold = old.Electrical = old.Headers = 0;
            old.CatalogEngineMask = 0;
            old.PreserveLegacyBudget = false; old.LegacyBaselineStage = 0f;
            var tuning = GetComponent<VehicleTuning>();
            PowertrainSetup migrated = car.MigrateLegacyPowertrain(old, tuning != null ? tuning.EngineLevel : 0);
            units = Mathf.Clamp((int)Math.Ceiling((double)migrated.LegacyBaselineStage * PowertrainBaselineUnitsPerStage), 0, MaxPowertrainBaselineUnits);
            // Correct for float rounding when converting the persisted integer back.
            while (units < MaxPowertrainBaselineUnits && units / (float)PowertrainBaselineUnitsPerStage < migrated.LegacyBaselineStage) units++;
            return true;
        }
        catch (ArgumentException ex)
        {
            Debug.LogWarning("Motorumbau für " + VehicleId + " nicht möglich: " + ex.Message);
            return false;
        }
    }
    private bool MatchesSavedPowertrain()
    {
        for (int i = 0; i < current.Length; i++)
            if (IsPowertrainCategory(i) && current[i] != saved[i]) return false;
        return true;
    }
    private bool AllEnginePartsAreStock()
    {
        for (int i = 0; i < current.Length; i++)
            if (IsEngineCategory(i) && current[i] != 0) return false;
        return true;
    }

    // Restores the in-progress metadata after temporarily showing the saved
    // build. This includes an explicit stock reset with unchanged part levels.
    public bool RestorePowertrainPreviewState(PowertrainSetup state)
    {
        if (!preview || state.VehicleId != VehicleId || float.IsNaN(state.LegacyBaselineStage) ||
            float.IsInfinity(state.LegacyBaselineStage) || state.LegacyBaselineStage < 0f || state.LegacyBaselineStage > 3f ||
            (!state.PreserveLegacyBudget && state.LegacyBaselineStage != 0f)) return false;
        PowertrainSetup expected = BuildPowertrainSetup(false);
        expected.PreserveLegacyBudget = state.PreserveLegacyBudget; expected.LegacyBaselineStage = state.LegacyBaselineStage;
        if (!expected.Equals(state)) return false;
        int units = Mathf.RoundToInt(state.LegacyBaselineStage * PowertrainBaselineUnitsPerStage);
        if (units < 0 || units > MaxPowertrainBaselineUnits ||
            Mathf.Abs(units / (float)PowertrainBaselineUnitsPerStage - state.LegacyBaselineStage) > .000001f) return false;
        bool previousMode = currentPowertrainMigrated; int previousUnits = currentBaselineUnits;
        currentPowertrainMigrated = state.PreserveLegacyBudget; currentBaselineUnits = units;
        if (currentPowertrainMigrated && !car.RequestPowertrainSetup(BuildPowertrainSetup(false)))
        { currentPowertrainMigrated = previousMode; currentBaselineUnits = previousUnits; return false; }
        Apply(); return true;
    }

    // Also covers a legacy upgrade whose visible engine categories already say
    // "Serie": that old global budget cannot be removed by setting 0 to 0.
    public bool ResetEnginePreviewToStock()
    {
        if (!preview || current == null) return false;
        PowertrainSetup target = BuildPowertrainSetup(false);
        target.Engine = target.ForcedInduction = target.Supercharger = target.Ecu = target.Exhaust = target.Intake = 0;
        target.FuelSystem = target.Intercooler = target.Internals = target.Cooling = 0;
        target.CylinderHead = target.Camshaft = target.Ignition = 0;
        target.CatalogBlock = target.CatalogCam = target.CatalogInduction = target.IntakeManifold = target.Electrical = target.Headers = 0;
        target.CatalogEngineMask = 0;
        target.PreserveLegacyBudget = true; target.LegacyBaselineStage = 0f;
        if (!car.RequestPowertrainSetup(target)) return false;
        for (int i = 0; i < current.Length; i++) if (IsEngineCategory(i)) current[i] = 0;
        currentPowertrainMigrated = true; currentBaselineUnits = 0;
        Apply(); return true;
    }
    public PrototypeCarController.DrivetrainMode SavedDrivetrain => saved != null && saved.Length > DrivetrainCategory
        ? (PrototypeCarController.DrivetrainMode)saved[DrivetrainCategory] : PrototypeCarController.StockDrivetrainForVehicle(VehicleId);
    public PrototypeCarController.DrivetrainMode PreviewDrivetrain => (PrototypeCarController.DrivetrainMode)GetLevel(DrivetrainCategory);
    internal float InstalledHandlingBias => saved == null ? 0f :
        (saved[HandlingStyleCategory] - NeutralHandlingStyle) / (float)NeutralHandlingStyle;
    public static string DrivetrainName(PrototypeCarController.DrivetrainMode mode) =>
        mode == PrototypeCarController.DrivetrainMode.Awd ? "Allradantrieb (AWD)" : "Heckantrieb (RWD)";
    internal Vector3 AuthoredWheelCentre(WheelCollider wheel) =>
        baseSuspension.TryGetValue(wheel, out var baseline) ? baseline.center : wheel.center;

    public float BaseSuspensionTarget(WheelCollider wheel)
    {
        if (wheel == null) return 0f;
        return baseSuspension.TryGetValue(wheel, out var baseline) && wheel.suspensionDistance > .001f
            ? baseline.spring.targetPosition * baseline.travel / wheel.suspensionDistance
            : wheel.suspensionSpring.targetPosition;
    }

    internal Vector3 BaseSuspensionWheelCentre(WheelCollider wheel)
    {
        var baseline = baseSuspension.TryGetValue(wheel, out var captured) ? captured :
            (spring: wheel.suspensionSpring, center: wheel.center, travel: wheel.suspensionDistance);
        return wheel.transform.TransformPoint(baseline.center - Vector3.up * (baseline.travel * (1f - baseline.spring.targetPosition)));
    }
    // Compatibility-only legacy diagnostic; the physics controller and
    // workshop displays use PowertrainMetrics, never this historical factor.
    public float PowerMultiplier => current == null ? 1f :
        (1f + .12f * current[Engine]) * (1f + .08f * current[Turbo]) *
        (1f + .05f * current[Ecu]) * (1f + .03f * current[Exhaust]);
    public int MaxLevel(int index) => MaximumLevel(index);
    public static int MaximumLevel(int index)
    {
        if(index>=NeonVisualParts.First && index<NeonVisualParts.End)return NeonVisualParts.MaxSavedVariant;
        if (NeonWorkshopCatalog.Contains(index)) return NeonWorkshopCatalog.Get(index).Variants.Length;
        switch (index) {
            case DrivetrainCategory: return 1;
            case HandlingStyleCategory: case DifferentialAdjustment: case HandbrakeAdjustment: return MaxHandlingStyle;
            case Paint: return 4;
            case RideHeight: return MaxRideHeightLevel;
            case RimColor: case Caliper: case Glow: return 3;
            case Finish: case Glass: return 2;
            case Engine: case Turbo: case Ecu: case Exhaust: case Transmission:
            case CylinderHeadCategory: case CamshaftCategory: case IgnitionCategory:
            case IntakeCategory: case FuelCategory: case IntercoolerCategory: case InternalsCategory: case CoolingCategory: return 4;
            case Brakes: case Suspension: case Tires: case Weight: case SuperchargerCategory:
            case DamperCategory: case AntiRollCategory: return 3;
            default: return 0;
        }
    }
    private bool HasMaterial(int kind)
    {
        foreach (var b in bindings) foreach (int k in b.kind) if (k == kind) return true;
        return false;
    }
    public bool Available(int index)
    {
        if(index>=NeonVisualParts.First && index<NeonVisualParts.End)return GetComponent<NeonVisualTuning>()?.Available(index-NeonVisualParts.First)==true;
        if (NeonWorkshopCatalog.Contains(index)) return true;
        switch (index) {
            case Paint: case Finish: return HasMaterial(1);
            case RimColor: return HasMaterial(2);
            case Caliper: return HasMaterial(3);
            case Glass: return HasMaterial(4);
            case Glow: case RideHeight: case DrivetrainCategory:
            case DamperCategory: case AntiRollCategory: case HandlingStyleCategory: return true;
            case DifferentialAdjustment: return CatalogStage(NeonWorkshopCatalog.Differential) > 0;
            case HandbrakeAdjustment: return CatalogStage(NeonWorkshopCatalog.Handbrake) > 0;
            case Engine: case Turbo: case Ecu: case Transmission: case Brakes: case Suspension: case Tires: case Weight: case Exhaust:
            case IntakeCategory: case FuelCategory: case IntercoolerCategory: case InternalsCategory: case CoolingCategory:
            case CylinderHeadCategory: case CamshaftCategory: case IgnitionCategory:
            case SuperchargerCategory: return true;
            default: return false;
        }
    }
    public void BeginPreview()
    {
        Array.Copy(saved, current, saved.Length);
        currentPowertrainMigrated = savedPowertrainMigrated; currentBaselineUnits = savedBaselineUnits;
        preview = true; Apply();
    }
    public void SetPreviewLevel(int index, int level)
    {
        if (!preview || index < 0 || index >= current.Length || !Available(index)) return;
        int next = Mathf.Clamp(level, 0, MaxLevel(index));
        if (current[index] == next) return;
        int previous = current[index], oldUnits = currentBaselineUnits;
        int alternative = index == Turbo ? SuperchargerCategory : index == SuperchargerCategory ? Turbo : -1;
        int alternativeLevel = alternative >= 0 ? current[alternative] : 0;
        bool oldMigrated = currentPowertrainMigrated;
        if (IsPowertrainCategory(index) && !currentPowertrainMigrated)
        {
            if (!TryBeginPowertrainMigration(out int baseline)) return;
            currentPowertrainMigrated = true; currentBaselineUnits = baseline;
        }
        current[index] = next;
        if (alternative >= 0 && next > 0) current[alternative] = 0;
        if (IsPowertrainCategory(index))
        {
            if (MatchesSavedPowertrain())
            {
                currentPowertrainMigrated = savedPowertrainMigrated;
                currentBaselineUnits = savedBaselineUnits;
            }
            else if (IsEngineCategory(index) && AllEnginePartsAreStock()) currentBaselineUnits = 0;
        }
        if (IsPowertrainCategory(index) && currentPowertrainMigrated && !car.RequestPowertrainSetup(BuildPowertrainSetup(false)))
        {
            current[index] = previous; currentPowertrainMigrated = oldMigrated; currentBaselineUnits = oldUnits;
            if (alternative >= 0) current[alternative] = alternativeLevel;
            Debug.LogWarning("Motorumbau für " + VehicleId + " konnte nicht angefordert werden.");
            return;
        }
        Apply();
    }
    public void Cancel()
    {
        Array.Copy(saved, current, saved.Length);
        currentPowertrainMigrated = savedPowertrainMigrated; currentBaselineUnits = savedBaselineUnits;
        preview = false; highlightedIndex = -1; Apply();
    }
    public void Commit() => Commit(0, 0);

    internal void Commit(int installedNitro, int nextNitro)
    {
        if (!preview) return;
        WritePreview(null, installedNitro, nextNitro, PlayerPrefs.SetInt);
        Array.Copy(current, saved, saved.Length);
        savedPowertrainMigrated = currentPowertrainMigrated; savedBaselineUnits = currentBaselineUnits;
        PlayerPrefs.Save(); preview = false; highlightedIndex = -1; Apply();
        NeonSaveSystem.RequestAutosave();
    }
    // A selection glow is temporary and never becomes part of the saved profile.
    public void SetHighlight(int index)
    {
        if (highlightedIndex == index) return;
        highlightedIndex = index;
        Apply();
    }
    public string OptionName(int index)
    {
        int level = GetLevel(index);
        if (NeonWorkshopCatalog.Contains(index)) return NeonWorkshopCatalog.Selection(index, level).Name;
        if (index == DrivetrainCategory) return DrivetrainName(PreviewDrivetrain);
        if (index == HandlingStyleCategory) return HandlingStyles[level];
        if (index == Paint) return new[] { "Original", "Blau", "Rot", "Schwarz", "Silber" }[level];
        if (index == RimColor) return new[] { "Original", "Graphit", "Gold", "Silber" }[level];
        if (index == Caliper) return new[] { "Original", "Rot", "Gelb", "Blau" }[level];
        if (index == Finish) return new[] { "Original", "Metallic", "Matt" }[level];
        if (index == Glass) return new[] { "Original", "Leicht getönt", "Dunkel getönt" }[level];
        if (index == RideHeight) return level == 0 ? "Serie" : "−" + (level * 2) + " cm";
        if (index == Glow) return new[] { "Aus", "Cyan", "Magenta", "Grün" }[level];
        if (!Available(index)) return "Kein kompatibles Teil";
        if (IsEngineCategory(index) || index == Transmission) return new[] { "Serie", "Sport", "Racing", "Pro", "Elite" }[level];
        return level == 0 ? "Serie" : "Stufe " + level;
    }
    public string Describe(int index)
    {
        if (!Available(index)) return "Kein kompatibles Teil oder keine unterstützte Funktion vorhanden";
        if (NeonWorkshopCatalog.Contains(index)) return NeonWorkshopCatalog.Get(index).Description;
        switch (index) {
            case DrivetrainCategory:
                if (PreviewDrivetrain == PrototypeCarController.DrivetrainMode.Rwd) return "100 % hinten · frei rollende Vorderachse";
                float front = car.ActivePhysicsProfile.awdFrontFraction;
                return $"{front:P0} vorne / {1f - front:P0} hinten · gleiche Motorleistung";
            case Engine: return "Motorabstimmung als Teil des Gesamt-Builds";
            case Turbo: return "Aufladung; bei Saugmotoren einschließlich Umbau";
            case SuperchargerCategory: return "Riemengetriebene Aufladung mit mehr Drehmoment bei niedriger Drehzahl";
            case Ecu: return "Motorsteuerung und Abstimmung";
            case Transmission: return "Längere Übersetzung der höheren Gänge für mehr Vmax";
            case Tires: return "Reifenhaftung +8 % je Stufe";
            case Brakes: return "Bremsmoment +15 % je Stufe";
            case Suspension: return "Federhärte +15 % je Stufe";
            case DamperCategory: return "Mehr Zug- und Druckstufendämpfung bremst das Ein- und Ausfedern. Je Stufe steigt die Dämpfung um 15 %.";
            case AntiRollCategory: return "Steifere Stabilisatoren mindern die Seitenneigung in Kurven. Je Stufe steigt die Stabilisatorrate um 15 %.";
            case RideHeight: return "Standard −8 cm · einstellbar von Serienhöhe bis −10 cm";
            case Weight: return "Fahrzeugmasse −5 % je Stufe";
            case Exhaust: return "Auspuffanlage für den gewählten Motor-Build";
            case IntakeCategory: return "Ansaugung für höheren Luftdurchsatz";
            case FuelCategory: return "Kraftstoffversorgung für höhere Leistung";
            case IntercoolerCategory: return "Kühlung der verdichteten Ansaugluft";
            case InternalsCategory: return "Verstärkte Motorinnereien für hohe Leistung";
            case CoolingCategory: return "Motorkühlung für den Gesamt-Build";
            case Glow: return "Beleuchtung unter dem Fahrzeug";
            default: return "Live-Vorschau · erst beim Bestätigen gespeichert";
        }
    }
    internal static int MaterialKind(string vehicle, string name)
    {
        string n = name.ToLowerInvariant();
        if (vehicle == "bmw") {
            if (n.StartsWith("e92_paint") || n.StartsWith("carpaint")) return 1;
            if (n.Contains("m3e92gts_2012_meshrims")) return 2;
            if (n.Contains("m3e92gts_2012_meshcaliper")) return 3;
            if (n == "glass" || n.StartsWith("glass (")) return 4;
        }
        if (vehicle == GarageVehicleCollection.E46Id) {
            if (n == "body" || n == "body_2") return 1;
            if (n == "material" || n == "outer_rim" || n == "inner_rim") return 2;
            if (n == "front") return 3;
            if (n == "window") return 4;
        }
        if (vehicle == "c63_coupe" && n.StartsWith("c63mat_amg_c63_base_004")) return 1;
        if (vehicle == "porsche_911_turbo_s") {
            if (n.StartsWith("carpaint")) return 1;
            if (n.StartsWith("rims")) return 2;
            if (n.StartsWith("brakes")) return 3;
            if (n == "glass" || n.StartsWith("glass (")) return 4;
        }
        if (vehicle == "bmw_m4_f82") {
            if (n.StartsWith("carpaint")) return 1;
            if (n.StartsWith("rims")) return 2;
            if (n.StartsWith("brakes")) return 3;
            if (n == "glass" || n.StartsWith("glass (")) return 4;
        }
        if (vehicle == "bmw_m4_g82") {
            if (n.StartsWith("csr2_carpaint")) return 1;
            if (n.StartsWith("csr2_wheel1a_rim") || n.StartsWith("csr2_wheel2b_rim")) return 2;
            if (n.StartsWith("csr2_calliper_color")) return 3;
            if (n.StartsWith("window")) return 4;
        }
        if (vehicle == "ferrari_laferrari") {
            if (n == "body") return 1;
            if (n.StartsWith("rim.")) return 2;
            if (n == "glasses") return 4;
        }
        // ToyotaSupraA80Visuals names its replacement materials; lamp lenses
        // use a separate glazing so a window tint never darkens the lamps.
        if (vehicle == "toyota_supra_a80") {
            if (n.StartsWith("supra a80 paint")) return 1;
            if (n.StartsWith("supra a80 alloy wheel")) return 2;
            if (n.StartsWith("supra a80 caliper paint")) return 3;
            if (n.StartsWith("supra a80 window glazing")) return 4;
        }
        if (vehicle == MercedesAmgGt63Visuals.Id) {
            if (n.StartsWith("carpaint")) return 1;
            if (n == "rims" || n.StartsWith("rims (")) return 2;
            if (n.StartsWith("brakes")) return 3;
            if (n == "glass" || n.StartsWith("glass (")) return 4;
        }
        if (vehicle == "bmw_m8_f92") {
            if (n.StartsWith("black carpaint")) return 1;
            if (n.StartsWith("rims")) return 2;
            if (n.StartsWith("red clipper")) return 3;
            if (n == "glass" || n.StartsWith("glass (")) return 4;
        }
        return 0;
    }
    private void RebindMaterials()
    {
        RestoreMaterials();
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true)) {
            if (!renderer.gameObject.activeInHierarchy) continue;
            // The C63 uses its body material on an interior mesh as well.
            if (VehicleId == "c63_coupe" && renderer.name.ToLowerInvariant().Contains("interior")) continue;
            // Only use the currently selected body; prevent recolouring garage props.
            if (VehicleId != "bmw" && !IsUnderSelectedModel(renderer.transform)) continue;
            Material[] originals = renderer.sharedMaterials; Material[] working = (Material[])originals.Clone();
            int[] kinds = new int[originals.Length]; bool relevant = false;
            for (int i = 0; i < originals.Length; i++) {
                if (originals[i] == null) continue;
                kinds[i] = MaterialKind(VehicleId, originals[i].name);
                if (kinds[i] == 0) continue;
                working[i] = new Material(originals[i]); relevant = true;
                // This F82 paint has no texture maps. Keep the same pigment and
                // finish properties while controlling its excessive sunlight
                // lobe independently. Other materials retain their source shader.
                // The revised F82 supplies an authored clearcoat shader already.
                if (VehicleId == "bmw_m4_f82" && kinds[i] == 1 &&
                    originals[i].HasProperty("baseColorFactor") &&
                    (!originals[i].HasProperty("clearcoatFactor") || originals[i].GetFloat("clearcoatFactor") <= 0f) &&
                    originals[i].GetTexture("baseColorTexture") == null &&
                    originals[i].GetTexture("metallicRoughnessTexture") == null &&
                    originals[i].GetTexture("normalTexture") == null)
                {
                    var paintShader = Resources.Load<Shader>("NeonM4ControlledPaint");
                    if (paintShader != null) { working[i].shader = paintShader; working[i].SetFloat("_HighlightStrength", .55f); }
                }
            }
            if (!relevant) continue;
            bindings.Add(new MaterialBinding { renderer = renderer, original = originals, working = working, kind = kinds });
            renderer.sharedMaterials = working;
        }
    }
    private bool IsUnderSelectedModel(Transform value)
    {
        for (Transform p = value; p != null && p != transform; p = p.parent)
            if (p.name == "Selected car - " + VehicleId) return true;
        return false;
    }
    private void Apply()
    {
        if (car == null || current == null) return;
        // The controller queues the change for its next safe physics boundary.
        // Preview, cancel, commit and vehicle reload all use this same path.
        car.RequestDrivetrain(PreviewDrivetrain);
        if (currentPowertrainMigrated)
        {
            if (!car.RequestPowertrainSetup(BuildPowertrainSetup(false)))
                Debug.LogWarning("Gespeicherter Motorumbau für " + VehicleId + " konnte nicht angefordert werden.");
        }
        else car.ClearPowertrainSetup();
        // Legacy bridge until the shared transactional chassis API exists.
        WorkshopChassisSelection chassis = CurrentChassisSelection;
        car.brakeTorque = ServiceBrakeTorque();
        body.mass = baseMass * car.VehicleMassScale * (1f - .05f * chassis.WeightReduction);
        foreach (var item in baseSuspension)
        {
            if (item.Key == null) continue;
            item.Key.ResetSprungMasses();
            break;
        }
        var geometry = car.CurrentVehicleProfile;
        if (car.wheels != null) foreach (var wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null || !baseSuspension.TryGetValue(wheel.collider, out var baseline)) continue;
            WheelCollider collider = wheel.collider;
            JointSpring spring = baseline.spring;
            int kit = CatalogStage(NeonWorkshopCatalog.Suspension);
            float springScale = (wheel.steering ? geometry.frontSpring : geometry.rearSpring) * SpringKitMultiplier();
            if (baseline.travel > .001f)
            {
                // Extend the bump end only. Keep the original droop limit and
                // absolute ride-height settings, including existing saves.
                collider.center = baseline.center + Vector3.up * ExtraBumpTravelMetres;
                collider.suspensionDistance = baseline.travel + ExtraBumpTravelMetres;
                float restCompression = baseline.travel * spring.targetPosition + RideHeightStepMetres * chassis.RideHeight;
                spring.targetPosition = Mathf.Clamp01(restCompression / collider.suspensionDistance);
            }
            spring.spring *= springScale;
            // Scale damping with the mass supported by this corner, including
            // the stock weight distribution and the weight reduction upgrade.
            float cornerMassScale = collider.sprungMass / Mathf.Max(1f, baseMass / baseSuspension.Count);
            spring.damper *= Mathf.Sqrt(springScale * cornerMassScale) * (1f + .15f * current[DamperCategory]) * (1f + .05f * kit);
            collider.suspensionSpring = spring;
        }
        foreach (var binding in bindings) {
            if (binding.renderer == null) continue;
            for (int i = 0; i < binding.kind.Length; i++) {
                int kind = binding.kind[i]; if (kind == 0) continue;
                Material m = binding.working[i], original = binding.original[i];
                if (m == null || original == null) continue;
                m.CopyPropertiesFromMaterial(original);
                // CopyPropertiesFromMaterial replaces the saved property set,
                // so reapply this shader-specific value after each preview or
                // restored profile, not only when the working material is made.
                if (m.shader.name == "NeonDistrict/Controlled Vehicle Paint") m.SetFloat("_HighlightStrength", .55f);
                if (VehicleId == "bmw_m4_f82" && kind == 4 && m.HasProperty("roughnessFactor"))
                    m.SetFloat("roughnessFactor", .12f);
                int level = kind == 1 ? current[Paint] : kind == 2 ? current[RimColor] : kind == 3 ? current[Caliper] : current[Glass];
                if (level != 0) {
                    Color c = kind == 1 ? PaintColors[level] : kind == 2 ? RimColors[level] : kind == 3 ? CaliperColors[level] : new Color(.20f,.23f,.28f, level == 1 ? .7f : .4f);
                    if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", c);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                }
                bool highlight = (kind == 1 && (highlightedIndex == Paint || highlightedIndex == Finish)) ||
                    (kind == 2 && highlightedIndex == RimColor) || (kind == 3 && highlightedIndex == Caliper) ||
                    (kind == 4 && highlightedIndex == Glass);
                if (highlight) {
                    if (m.HasProperty("baseColorFactor")) { Color c = m.GetColor("baseColorFactor"); Color h = Color.Lerp(c, new Color(.35f,.85f,1f,c.a), .12f); m.SetColor("baseColorFactor", h); }
                    if (m.HasProperty("_BaseColor")) { Color c = m.GetColor("_BaseColor"); Color h = Color.Lerp(c, new Color(.35f,.85f,1f,c.a), .12f); m.SetColor("_BaseColor", h); }
                    if (m.HasProperty("_Color")) { Color c = m.GetColor("_Color"); Color h = Color.Lerp(c, new Color(.35f,.85f,1f,c.a), .12f); m.SetColor("_Color", h); }
                }
                if (kind == 1 && current[Finish] != 0) {
                    // The copy above restores the authored coat and roughness after a matte preview.
                    if (current[Finish] == 2 && m.HasProperty("clearcoatFactor"))
                        m.SetFloat("clearcoatFactor", 0f);
                    if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", current[Finish] == 1 ? .8f : 0f);
                    if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", current[Finish] == 1 ? .15f : .9f);
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", current[Finish] == 1 ? .8f : 0f);
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", current[Finish] == 1 ? .85f : .1f);
                    if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", current[Finish] == 1 ? .85f : .1f);
                }
            }
        }
        if (underglow == null) {
            GameObject fixture = new GameObject("Tuning underbody light"); fixture.transform.SetParent(transform, false);
            fixture.transform.localPosition = new Vector3(0f, -.55f, 0f); underglow = fixture.AddComponent<Light>();
            underglow.type = LightType.Point; underglow.range = 5f; underglow.shadows = LightShadows.None;
        }
        underglow.enabled = current[Glow] != 0; underglow.color = GlowColors[current[Glow]]; underglow.intensity = 2f;
        GetComponent<NeonVisualTuning>()?.Refresh();
    }
    internal float AntiRollMultiplier => AntiRollScale();
    internal float AntiRollScale(bool installed = false) => (1f + .15f * (installed ? saved : current)[AntiRollCategory]) *
        (1f + (.08f + .015f * InstalledHandlingBias) * CatalogStage(NeonWorkshopCatalog.Sway, installed));
    private void RestoreMaterials()
    {
        foreach (var b in bindings) {
            if (b.renderer != null) b.renderer.sharedMaterials = b.original;
            for (int i = 0; i < b.working.Length; i++) if (b.kind[i] != 0 && b.working[i] != null) Destroy(b.working[i]);
        }
        bindings.Clear();
    }
    private void OnDestroy() { RestoreMaterials(); }
}
