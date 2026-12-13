#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Displays the player's parked vehicles in the home garage. The BMW is the
/// existing active car, so it is never duplicated in a parking bay. Other
/// owned vehicles are display-only until a driving implementation exists.
/// </summary>
public sealed class GarageVehicleCollection : MonoBehaviour
{
    private const string SaveKey = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string ResourceFolder = "GarageVehicles/";
    private const string ActiveVehicleId = "bmw";
    private const string C63CoupeId = "c63_coupe";
    internal const string Gt3RsId = "porsche_911_gt3_rs_992";
    internal const string Gt3RsGrantKey = "NeonDistrict.Garage.GT3RS992.Granted.v1";
    internal const string NismoId = "nissan_gtr_r35_nismo";
    internal const string NismoGrantKey = "NeonDistrict.Garage.GTRR35Nismo.Granted.v1";
    internal const string SupraId = "toyota_supra_a80";
    internal const string E46Id = "bmw_m3_e46";
    internal const string SupraGrantKey = "NeonDistrict.Garage.SupraA80.Granted.v1";
    internal const string AmgGt63Id = MercedesAmgGt63Visuals.Id;
    internal const string AmgGt63GrantKey = "NeonDistrict.Garage.AmgGt63S.Granted.v1";
    internal static readonly IReadOnlyList<string> StandardFleetIds = Array.AsReadOnly(new[] { ActiveVehicleId, C63CoupeId, "bmw_m4_f82", "bmw_m4_g82", "lamborghini_svj", "bugatti_chiron", "porsche_911_turbo_s", "bmw_m8_f92", "porsche_911_gt2_rs", "bmw_m5_f90", "nissan_skyline_rb26", "audi_r8_v10_gt", "ferrari_laferrari", "porsche_911_gt3_rs_992", NismoId, SupraId, AmgGt63Id, E46Id });
    private static readonly Vector3[] ParkingPlaces = {
        new Vector3(-30f, 0.04f, -3f), new Vector3(-30f, 0.04f, 7f),
        new Vector3(-37f, 0.04f, -3f), new Vector3(-37f, 0.04f, 7f),
        new Vector3(-44f, 0.04f, -3f), new Vector3(-44f, 0.04f, 7f)
    };

    private NeonGarageInventory owned;
    private static string conditionSource;
    private static NeonGarageInventory conditionInventory;
    private readonly List<GameObject> displays = new List<GameObject>();
    public IReadOnlyList<string> OwnedVehicleIds => owned.vehicleIds;
    internal int Credits => owned.credits;
    internal int MissingCredits(int amount) => owned.MissingCredits(amount);
    internal int EarnedCredits => owned.earnedCredits;
    internal bool ClubCareer => owned.clubCareer;
    internal void AcceptPurchase(NeonGarageInventory replacement) { owned = replacement; }
    internal NeonCityHeatState NightHeat
    {
        get => owned.nightHeat;
        set => owned.nightHeat = value;
    }

    internal void Reward(int amount)
    {
        owned.Earn(amount);
        if (!NeonVillaGarageStorage.UsesStarterCaravan && owned.clubCareer && owned.earnedCredits >= NeonGarageInventory.VillaThreshold &&
            !NeonVillaGarageStorage.IsOwned(NeonMeditationVilla.PropertyId))
            NeonVillaGarageStorage.SetOwned(NeonMeditationVilla.PropertyId, true);
        NeonSaveSystem.RequestAutosave();
    }

    internal void RecordDrivenMetres(float distance)
    {
        owned.metresTowardsBonus += distance;
        int kilometres = (int)(owned.metresTowardsBonus / 1000);
        if (kilometres == 0) return;
        owned.metresTowardsBonus -= kilometres * 1000;
        Reward(kilometres * NeonGarageInventory.KilometreBonus);
    }
    internal string CaptureOwnershipJson()
    {
        foreach (var vehicle in owned.vehicles) vehicle.ReadInstalledProfile();
        return JsonUtility.ToJson(owned);
    }
    internal NeonOwnedVehicle GetOwnedVehicle(string model) => owned.ByModel(model);
    internal static int SavedUsedCondition(string model)
    {
        string json = PlayerPrefs.GetString(SaveKey, "");
        if (json != conditionSource)
        {
            conditionSource = json;
            try { conditionInventory = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<NeonGarageInventory>(json); }
            catch (ArgumentException) { conditionInventory = null; }
        }
        var worn = conditionInventory?.vehicles?.Find(vehicle => vehicle != null && vehicle.model == model);
        return worn != null && NeonUsedCarMarket.ValidPurchase(model, worn.usedPurchasePrice, worn.usedConditionPermille)
            ? worn.usedConditionPermille : 0;
    }
    public int VisibleVehicleCount => displays.Count;
    public int ParkingCapacity
    {
        get
        {
            var car = FindFirstObjectByType<PrototypeCarController>();
            var transition = car != null ? car.GetComponent<VillaGarageTransition>() : null;
            return transition != null && (transition.InMeditation || transition.InFontanelles) ? transition.ActiveParkingPlaces.Length : VillaInteriorEnvironment.ParkingPlaces.Length;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        if (FindFirstObjectByType<GarageVehicleCollection>() != null) return;
        new GameObject("Garage vehicle collection").AddComponent<GarageVehicleCollection>();
    }

    private void Awake()
    {
        LoadOwnership();
        // Displays are now created in the separate villa interior on entry.
    }

    // The shared driving chassis is swapped visually, while owned IDs and
    // display models remain in this collection. The villa transition calls
    // these methods when moving the player between world and interior.
    public void EnterInterior()
    {
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car == null) return;
        var selection = car.GetComponent<VillaVehicleSelection>();
        if (selection == null) selection = car.gameObject.AddComponent<VillaVehicleSelection>();
        selection.EnterInterior(this, VillaInteriorEnvironment.ParkingPlaces);
    }

    public void LeaveInterior()
    {
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        if (selection != null) selection.LeaveInterior();
    }

    private void LoadOwnership()
    {
        // Windows diagnostic runs must never migrate or write a real player's
        // registry while gathering screenshots and performance measurements.
        bool persist = Application.isEditor || !NeonSaveSystem.IsDiagnosticRun;
        string json = PlayerPrefs.GetString(SaveKey, "");
        try { owned = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<NeonGarageInventory>(json); }
        catch (ArgumentException) { owned = null; }
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
        if (NeonDeveloperMode.Active)
        {
            if (owned == null || owned.format != NeonGarageInventory.CurrentFormat || !owned.IsValid())
                owned = NeonGarageInventory.Starter();
            owned.RemoveModel("mercedes_s65_w222");
            if (PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw") == "mercedes_s65_w222")
                PlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw");
            foreach (string id in StandardFleetIds)
                if (!owned.vehicleIds.Contains(id) && Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(id)) != null)
                    owned.Add(NeonOwnedVehicle.Stock(id));
            SaveOwnership();
            return;
        }
#endif
        bool changed = false;
        if (owned == null || owned.vehicleIds == null)
        {
            // The original BMW is the initial collection.
            owned = new NeonGarageInventory { vehicleIds = new List<string> { ActiveVehicleId } };
            changed = true;
        }

        // Retire the S65 (removed 24.11.2026) while preserving all other garage records.
        if (owned.RemoveModel("mercedes_s65_w222")) changed = true;
        if (PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw") == "mercedes_s65_w222")
        { if (persist) PlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw"); changed = true; }
        // Remove the retired vehicle from existing collections and preferences.
        if (owned.RemoveModel("audi_rs6_avant_gt")) changed = true;
        if (PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw") == "audi_rs6_avant_gt")
        { if (persist) PlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw"); changed = true; }
        if (owned.RemoveModel("gtr")) changed = true;
        // Retire the M240 while preserving all other garage records.
        if (owned.RemoveModel("bmw_m240i_b58")) changed = true;
        if (PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw") == "bmw_m240i_b58")
        { if (persist) PlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw"); changed = true; }
        // Remove the retired F22 without touching the remaining collection.
        if (owned.RemoveModel("bmw_m240i_f22")) changed = true;
        if (PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw") == "bmw_m240i_f22")
        { if (persist) PlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw"); changed = true; }
        if (PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw") == "gtr")
        { if (persist) PlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw"); changed = true; }
        if (persist)
        {
            for (int i = 0; i < 25; i++) PlayerPrefs.DeleteKey("NeonDistrict.Workshop.Profile.v1.gtr." + i);
            foreach (string key in new[] { "Nitro.", "GearCount.", "PopAndBang.", "PopAndBangCount.", "PopAndBangStrength.", "PopAndBangFlames.", "TurboWhistle." })
                PlayerPrefs.DeleteKey("NeonDistrict.VehicleTuning." + key + "gtr");
        }

        if (owned.format != NeonGarageInventory.CurrentFormat || owned.vehicleIds.Count == 0 && !NeonPrologueData.Pending || !owned.IsValid())
        {
            // Import the previously included fleet once. An already migrated
            // record stays absent after a future confirmed sale.
            owned.vehicleIds.RemoveAll(string.IsNullOrWhiteSpace);
            var unique = new HashSet<string>();
            owned.vehicleIds.RemoveAll(id => !unique.Add(id));
            if (!owned.vehicleIds.Contains(ActiveVehicleId)) owned.vehicleIds.Insert(0, ActiveVehicleId);
            foreach (string id in StandardFleetIds)
                if (id != E46Id && !owned.vehicleIds.Contains(id) && Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(id)) != null)
                    owned.vehicleIds.Add(id);
            owned.Migrate();
            changed = true;
        }
        if (persist && !owned.clubCareer && PlayerPrefs.GetInt(Gt3RsGrantKey, 0) == 0 &&
            Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(Gt3RsId)) != null)
        {
            if (!owned.vehicleIds.Contains(Gt3RsId)) { owned.Add(NeonOwnedVehicle.Stock(Gt3RsId)); changed = true; }
            PlayerPrefs.SetInt(Gt3RsGrantKey, 1);
            changed = true;
        }
        if (persist && !owned.clubCareer && PlayerPrefs.GetInt(NismoGrantKey, 0) == 0 &&
            Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(NismoId)) != null)
        {
            if (!owned.vehicleIds.Contains(NismoId)) { owned.Add(NeonOwnedVehicle.Stock(NismoId)); changed = true; }
            PlayerPrefs.SetInt(NismoGrantKey, 1);
            changed = true;
        }
        if (persist && !owned.clubCareer && PlayerPrefs.GetInt(SupraGrantKey, 0) == 0 &&
            Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(SupraId)) != null)
        {
            if (!owned.vehicleIds.Contains(SupraId)) { owned.Add(NeonOwnedVehicle.Stock(SupraId)); changed = true; }
            PlayerPrefs.SetInt(SupraGrantKey, 1);
            changed = true;
        }
        if (persist && !owned.clubCareer && PlayerPrefs.GetInt(AmgGt63GrantKey, 0) == 0 &&
            Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(AmgGt63Id)) != null)
        {
            if (!owned.vehicleIds.Contains(AmgGt63Id)) { owned.Add(NeonOwnedVehicle.Stock(AmgGt63Id)); changed = true; }
            PlayerPrefs.SetInt(AmgGt63GrantKey, 1);
            changed = true;
        }
        if (persist)
        {
            if (changed) SaveOwnership();
            else PlayerPrefs.Save(); // Persist deletion of retired vehicle preferences.
        }
    }

    private void SaveOwnership()
    {
        PlayerPrefs.SetString(SaveKey, CaptureOwnershipJson());
        PlayerPrefs.Save();
        NeonSaveSystem.RequestAutosave();
    }

    /// <summary>
    /// Grant a model through the existing garage and validation entry point.
    /// A paid purchase uses the settlement proposal instead, so the balance
    /// and the new owned record can be committed together.
    /// </summary>
    public bool TryAddOwnedVehicle(string id)
    {
        if (NeonPrologueData.Pending || string.IsNullOrWhiteSpace(id) || id.IndexOfAny(new[] { '/', '\\' }) >= 0) return false;
        if (owned.vehicleIds.Contains(id)) return true;
        if (Resources.Load<GameObject>(ResourceFolder + id) == null) return false;
        owned.Add(NeonOwnedVehicle.Stock(id));
        if (Application.isEditor || !NeonSaveSystem.IsDiagnosticRun) SaveOwnership();
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        if (selection != null && selection.IsInside)
        {
            var transition = selection.GetComponent<VillaGarageTransition>();
            selection.EnterInterior(this, transition != null ? transition.ActiveParkingPlaces : VillaInteriorEnvironment.ParkingPlaces,
                transition != null ? transition.ActiveParkingRotations : null,
                transition != null && transition.InFontanelles ? new[] { "bmw_m4_f82", C63CoupeId } : transition != null && transition.InMeditation ? new[] { SupraId, NismoId, "porsche_911_gt3_rs_992", "ferrari_laferrari", "audi_r8_v10_gt", "bmw_m8_f92", "porsche_911_gt2_rs", "bmw_m5_f90", "nissan_skyline_rb26" } : null,
                transition != null && transition.InFontanelles ? NeonFontanellesHouse.PropertyId : transition != null && transition.InMeditation ? NeonMeditationVilla.PropertyId : NeonVillaGarageStorage.PrimaryHomeId);
        }
        return true;
    }

    private void RefreshDisplays()
    {
        foreach (GameObject display in displays) if (display != null) Destroy(display);
        displays.Clear();
        foreach (string id in owned.vehicleIds)
        {
            if (id == ActiveVehicleId || string.IsNullOrEmpty(id)) continue;
            if (displays.Count >= ParkingPlaces.Length)
            {
                Debug.LogWarning("Garage is full; owned vehicles remain saved. Add more parking spaces to display them.");
                break;
            }
            GameObject asset = Resources.Load<GameObject>(ResourceFolder + id);
            if (asset == null) { Debug.LogWarning("Garage vehicle model missing: " + id); continue; }
            GameObject display = CreateDisplay(asset, id, ParkingPlaces[displays.Count]);
            if (display != null) displays.Add(display);
        }
    }

    private GameObject CreateDisplay(GameObject asset, string id, Vector3 position)
    {
        GameObject holder = new GameObject("Parked vehicle - " + id);
        holder.transform.SetParent(transform, false);
        holder.transform.position = position;
        GameObject model = Instantiate(asset, holder.transform, false);
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) { Destroy(holder); return null; }
        foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
        Bounds bounds = CalculateBounds(renderers);
        float length = Mathf.Max(bounds.size.x, bounds.size.z);
        if (length < 0.01f || float.IsNaN(length) || float.IsInfinity(length)) { Destroy(holder); return null; }
        // Orient the longest horizontal axis along the bays and scale the car
        // to a real-world length. Bounds also accommodate unusual model pivots.
        if (bounds.size.x > bounds.size.z) model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        model.transform.localScale *= 4.58f / length;
        bounds = CalculateBounds(renderers);
        model.transform.position += new Vector3(position.x - bounds.center.x, position.y - bounds.min.y, position.z - bounds.center.z);
        bounds = CalculateBounds(renderers);
        BoxCollider collision = holder.AddComponent<BoxCollider>();
        collision.center = holder.transform.InverseTransformPoint(bounds.center);
        collision.size = bounds.size;
        return holder;
    }

    private static Bounds CalculateBounds(Renderer[] renderers)
    {
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }
}
