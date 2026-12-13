#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

[Serializable]
internal sealed class NeonGarageInventory
{
    internal const int CurrentFormat = 1;
    public int format;
    public bool clubCareer;
    public int credits, earnedCredits;
    public double metresTowardsBonus;
    public NeonCityHeatState nightHeat;

    internal const int LegacyStartCredits = 6000, KilometreBonus = 1600, DiscoveryBonus = 7200, CourseBonus = 12800;
    internal const int VillaThreshold = NeonPlayerPropertyCatalog.StadtblickPrice;
    internal static NeonGarageInventory Starter()
    {
        var garage = new NeonGarageInventory { format = CurrentFormat, clubCareer = true, credits = LegacyStartCredits };
        garage.Add(NeonOwnedVehicle.Stock("bmw"));
        return garage;
    }

    internal static NeonGarageInventory EmptyCareer() => new NeonGarageInventory { format = CurrentFormat, clubCareer = true };

    internal void Earn(int amount)
    {
        AddCredits(amount);
        earnedCredits = (int)Math.Min(int.MaxValue, (long)earnedCredits + amount);
    }

    internal void AddCredits(int amount) => credits = (int)Math.Min(int.MaxValue, (long)credits + amount);

    private static bool UnlimitedCredits
    {
        get
        {
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
            return NeonDeveloperMode.Active;
#else
            return false;
#endif
        }
    }

    internal static string FormatCredits(int balance, string unit = "Cr") =>
        UnlimitedCredits ? $"∞ {unit}" : $"{balance:N0} {unit}";

    internal int MissingCredits(int amount) => UnlimitedCredits || amount <= credits ? 0 : amount - credits;

    internal bool TrySpend(int amount)
    {
        if (amount < 0 || MissingCredits(amount) > 0) return false;
        if (!UnlimitedCredits) credits -= amount;
        return true;
    }

    internal int PayFine(int requested)
    {
        int amount = Math.Max(0, requested);
        if (UnlimitedCredits) return amount;
        int paid = Math.Min(credits, amount);
        credits -= paid;
        return paid;
    }
    // This projection preserves the existing selectors and garage bay roster.
    public List<string> vehicleIds = new List<string>();
    public List<NeonOwnedVehicle> vehicles = new List<NeonOwnedVehicle>();

    internal void Migrate()
    {
        vehicles = new List<NeonOwnedVehicle>(vehicleIds.Count);
        foreach (string model in vehicleIds)
            vehicles.Add(NeonOwnedVehicle.Legacy(model));
        format = CurrentFormat;
    }

    internal bool RemoveModel(string model)
    {
        bool removed = vehicleIds.RemoveAll(item => item == model) != 0;
        vehicles?.RemoveAll(item => item != null && item.model == model);
        return removed;
    }

    internal void Add(NeonOwnedVehicle vehicle)
    {
        vehicleIds.Add(vehicle.model);
        vehicles.Add(vehicle);
    }

    internal NeonOwnedVehicle ByModel(string model) => vehicles.Find(vehicle => vehicle.model == model);
    internal NeonOwnedVehicle ByIdentity(string identity) => vehicles.Find(vehicle => vehicle.identity == identity);

    internal bool IsValid()
    {
        if (vehicleIds == null || credits < 0 || earnedCredits < 0 || !double.IsFinite(metresTowardsBonus) ||
            metresTowardsBonus < 0 || metresTowardsBonus >= 1000 || !nightHeat.Valid) return false;
        if (format == 0) return vehicles == null || vehicles.Count == 0;
        if (format != CurrentFormat || vehicles == null || vehicles.Count != vehicleIds.Count) return false;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var models = new HashSet<string>(StringComparer.Ordinal);
        foreach (NeonOwnedVehicle vehicle in vehicles)
            if (vehicle == null || !vehicle.IsValid() || !keys.Add(vehicle.identity) || !models.Add(vehicle.model))
                return false;
        return models.SetEquals(vehicleIds);
    }
}

[Serializable]
internal sealed class NeonOwnedVehicle
{
    private const int AppearanceCategories = 16;
    private const string TuningPrefix = "NeonDistrict.VehicleTuning.";
    internal static readonly string[] SettingNames = {
        "Nitro", "GearCount", "PopAndBang", "PopAndBangCount", "PopAndBangStrength", "PopAndBangFlames", "TurboWhistle"
    };
    public string identity, model;
    public int[] appearance, tuning, settings;
    public int purchasePrice, usedPurchasePrice, usedConditionPermille;

    internal static NeonOwnedVehicle Legacy(string model)
    {
        using var algorithm = SHA256.Create();
        byte[] hash = algorithm.ComputeHash(Encoding.UTF8.GetBytes("Neon District owned vehicle/" + model));
        Array.Resize(ref hash, 16);
        var vehicle = new NeonOwnedVehicle
        {
            identity = new Guid(hash).ToString("N"), model = model
        };
        vehicle.ReadInstalledProfile();
        return vehicle;
    }

    internal static NeonOwnedVehicle Stock(string model)
    {
        var vehicle = new NeonOwnedVehicle { identity = Guid.NewGuid().ToString("N"), model = model };
        var levels = new int[NeonTuningProfile.CategoryCount];
        for (int i = 0; i < levels.Length; i++) levels[i] = NeonTuningProfile.DefaultLevel(model, i);
        vehicle.SetLevels(levels);
        // -1 preserves the selected model's factory default for that setting.
        vehicle.settings = new int[SettingNames.Length];
        Array.Fill(vehicle.settings, -1);
        return vehicle;
    }

    internal void ReadInstalledProfile()
    {
        SetLevels(NeonTuningProfile.ReadSavedLevels(model));
        settings = new int[SettingNames.Length];
        for (int i = 0; i < settings.Length; i++)
        {
            string key = TuningPrefix + SettingNames[i] + "." + model;
            settings[i] = Mathf.Clamp(PlayerPrefs.GetInt(key, -1), -1, VehicleTuning.MaxGearCount);
        }
    }

    internal void SetLevels(int[] levels)
    {
        appearance = new int[AppearanceCategories];
        tuning = new int[levels.Length - AppearanceCategories];
        Array.Copy(levels, appearance, appearance.Length);
        Array.Copy(levels, appearance.Length, tuning, 0, tuning.Length);
    }

    internal bool IsValid() => Guid.TryParseExact(identity, "N", out Guid id) && id != Guid.Empty &&
        purchasePrice >= 0 && (usedPurchasePrice == 0 || purchasePrice == 0) &&
        (usedPurchasePrice == 0 && usedConditionPermille == 0 || NeonUsedCarMarket.ValidPurchase(model, usedPurchasePrice, usedConditionPermille)) &&
        !string.IsNullOrEmpty(model) && appearance != null && appearance.Length == AppearanceCategories &&
        tuning != null && tuning.Length <= 256 && settings != null && settings.Length == SettingNames.Length &&
        Array.TrueForAll(appearance, value => value >= 0 && value <= 32) &&
        Array.TrueForAll(tuning, value => value >= 0 && value <= 32) &&
        Array.TrueForAll(settings, value => value >= -1 && value <= VehicleTuning.MaxGearCount);
}
