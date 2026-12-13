using System;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonUsedCarMarket
{
    internal const string Resource = "StoryData/used_cars";
    internal const string DealerId = "westbogen";
    internal const string StartingClass = NeonVehicleClassRecommendation.FirstCareerClass;
    internal const string Title = "Gebrauchtwagen · Klasse " + StartingClass;
    internal const int MinimumCondition = 200, MaximumCondition = 950;
    internal const int RotatingSlots = 3;

    [Serializable] internal sealed class Offer
    {
        public string model, condition;
        public int price, conditionPermille, kilometres;
        public int availableFromChapter;
        internal string Id => DealerId + "/used/" + model;
        internal NeonVehiclePerformance.Rating Rating { get; private set; }
        internal int NewPrice => NeonVehicleTrade.Price(model);

        internal void CalculateRating()
        {
            var build = NeonVehiclePerformance.StockBuild(model);
            build.Motor.UsedConditionPermille = conditionPermille;
            build.RideHeight = NeonTuningProfile.DefaultRideHeightLevel;
            Rating = NeonVehiclePerformance.Evaluate(build);
        }
    }

    [Serializable] internal sealed class Location
    {
        public string id, name, description;
        public Vector3 origin, road, passenger, departure;
        public float yaw, exitYaw, width, depth, drivewayWidth;
        internal bool ReservesGround(Vector2 point, float margin)
        {
            var delta = point - new Vector2(origin.x, origin.z);
            if (delta.sqrMagnitude > (depth + width + margin) * (depth + width + margin)) return false;
            var local = Quaternion.Inverse(Rotation) * new Vector3(delta.x, 0, delta.y);
            return Mathf.Abs(local.x) <= width * .5f + margin && local.z >= -margin && local.z <= depth + margin ||
                Mathf.Abs(local.x) <= drivewayWidth * .5f + margin && local.z < 0 &&
                local.z >= -Vector3.Distance(origin, road) - margin;
        }
        internal Quaternion Rotation => Quaternion.Euler(0f, yaw, 0f);
        internal Vector3 At(float x, float z, float height = 0f) => origin + Rotation * new Vector3(x, height, z);
        internal Pose Exit => new(origin + Rotation * departure, Rotation * Quaternion.Euler(0, exitYaw, 0));
        internal Pose Foot => new(origin + Rotation * passenger, Rotation);
        internal bool Contains(Vector3 position)
        {
            var local = Quaternion.Inverse(Rotation) * (position - origin);
            return Mathf.Abs(local.x) <= 16f && local.z >= -7f && local.z <= 40f && local.y is > -1f and < 5f;
        }
    }
    internal static Location Lot => Data?.location;

    [Serializable] internal sealed class Catalog
    {
        public int version, refreshAfterMetres;
        public string dealer;
        public Location location;
        public Offer[] offers, rotating;
        public int[] stockUnlockChapters;
    }

    static Catalog cached;
    static bool loaded;
    static Offer[] visible;
    static int visibleCycle = -1, visibleChapter = -1;

    static Catalog Data
    {
        get
        {
            if (loaded) return cached;
            loaded = true;
            var asset = Resources.Load<TextAsset>(Resource);
            if (asset != null && TryLoadCatalog(asset.text, out cached)) return cached;
            if (asset != null && TryLoadCatalog(asset.text, out cached, true))
            {
                Debug.LogWarning("Westbogen: Zusatzangebote sind ungültig. Die drei Starter bleiben verfügbar.");
                return cached;
            }
            Debug.LogWarning("Gebrauchtwagen-Katalog fehlt oder enthält ungültige Angebote.");
            return null;
        }
    }

    internal static IReadOnlyList<Offer> At(string dealer) =>
        dealer == DealerId ? Data?.offers ?? Array.Empty<Offer>() : Array.Empty<Offer>();
    private static int CurrentChapter => NeonCareerOverview.ChapterOf(NeonMissionJournal.Current);
    internal static bool HasRotation => !NeonPrologueData.Pending && Data?.rotating != null &&
        CurrentChapter >= Data.stockUnlockChapters[0];

    // The story chapter the player reads ("Kapitel N"), not the internal 1..9 unlock scale; 0 hides the hint.
    internal static int NextExpansionChapter
    {
        get
        {
            if (NeonPrologueData.Pending || Data?.rotating == null) return 0;
            int chapter = CurrentChapter;
            foreach (int unlock in Data.stockUnlockChapters)
                if (unlock > chapter) return NeonCityStoryData.ChapterNumber(unlock);
            return 0;
        }
    }

    internal static IReadOnlyList<Offer> VisibleAt(string dealer)
    {
        var starters = At(dealer);
        if (starters.Count == 0 || !HasRotation) return starters;
        int chapter = CurrentChapter;
        int cycle = NeonMissionJournal.Current.usedCarRotation;
        if (visible == null || visibleCycle != cycle || visibleChapter != chapter)
        {
            visible = Select(Data, cycle, chapter);
            visibleCycle = cycle;
            visibleChapter = chapter;
        }
        return visible;
    }

    internal static Offer[] Select(Catalog catalog, int cycle, int chapter)
    {
        int additionalSlots = 0;
        if (catalog.rotating != null)
            foreach (int unlock in catalog.stockUnlockChapters)
                if (chapter >= unlock) additionalSlots++;
        if (additionalSlots == 0) return catalog.offers;

        var result = new Offer[catalog.offers.Length + additionalSlots];
        Array.Copy(catalog.offers, result, catalog.offers.Length);
        var eligible = new List<Offer>(catalog.rotating.Length);
        for (int i = 0; i < additionalSlots; i++)
        {
            eligible.Clear();
            int unlockChapter = catalog.stockUnlockChapters[i];
            foreach (var offer in catalog.rotating)
                if (offer.availableFromChapter == unlockChapter) eligible.Add(offer);
            result[catalog.offers.Length + i] = eligible[cycle % eligible.Count];
        }
        return result;
    }

    internal static int RefreshDistanceLeft
    {
        get
        {
            long remaining = NeonMissionJournal.Current.usedCarRefreshAt - Distance;
            return remaining > 0 ? (int)Math.Min(int.MaxValue, remaining) : 0;
        }
    }

    static long Distance
    {
        get
        {
            long result = 0;
            var odometer = UnityEngine.Object.FindAnyObjectByType<NeonVehicleOdometer>();
            if (odometer == null) return 0;
            foreach (var id in GarageVehicleCollection.StandardFleetIds)
                result += (long)(odometer.KilometresFor(id) * 1000d);
            return result;
        }
    }

    internal static bool TryRefresh()
    {
        if (!HasRotation || RefreshDistanceLeft > 0)
            return false;
        var journal = NeonMissionJournal.Current;
        if (journal.usedCarRotation == int.MaxValue) return false;
        journal.usedCarRotation++;
        journal.usedCarRefreshAt = Distance + Data.refreshAfterMetres;
        NeonSaveSystem.RequestAutosave();
        return true;
    }

    internal static Offer Find(string offerId, string model)
    {
        foreach (var offer in VisibleAt(DealerId))
            if (offer.Id == offerId && offer.model == model) return offer;
        return null;
    }

    internal static bool TryLoad(string json, out Offer[] result)
    {
        bool valid = TryLoadCatalog(json, out var catalog);
        result = catalog?.offers;
        return valid;
    }

    internal static bool TryLoadCatalog(string json, out Catalog result, bool startersOnly = false)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Catalog catalog;
        try { catalog = JsonUtility.FromJson<Catalog>(json); }
        catch (ArgumentException) { return false; }
        if (catalog == null || catalog.version is < 1 or > 2 || catalog.dealer != DealerId ||
            catalog.offers == null || catalog.offers.Length is < 1 or > 3) return false;

        if (catalog.version == 2 && (catalog.location == null || !NeonLateShiftData.Key(catalog.location.id) ||
            string.IsNullOrWhiteSpace(catalog.location.name) || string.IsNullOrWhiteSpace(catalog.location.description) ||
            catalog.location.width is < 26 or > 45 || catalog.location.depth is < 36 or > 60 ||
            catalog.location.drivewayWidth is < 6 or > 12 || !NeonWorldBounds.Playable(catalog.location.origin) || !catalog.location.Contains(catalog.location.Exit.position) ||
            !catalog.location.Contains(catalog.location.Foot.position) ||
            Vector3.Distance(catalog.location.origin, catalog.location.road) > 32f)) return false;
        var models = new HashSet<string>(StringComparer.Ordinal);
        foreach (var offer in catalog.offers)
        {
            if (!ValidOffer(offer, models, catalog.version == 2) ||
                offer.price > NeonPrologueData.Fee || offer.price >= offer.NewPrice ||
                offer.Rating.Class != StartingClass) return false;
        }
        if (startersOnly)
        {
            if (catalog.offers.Length != 3) return false;
            catalog.rotating = null;
        }
        else if (catalog.version == 2)
        {
            if (catalog.offers.Length != 3 || catalog.rotating == null ||
                catalog.rotating.Length <= RotatingSlots || catalog.refreshAfterMetres < 100 ||
                catalog.stockUnlockChapters?.Length != RotatingSlots) return false;
            int previous = 2;
            foreach (int unlock in catalog.stockUnlockChapters)
            {
                if (unlock <= previous || unlock > 9) return false;
                previous = unlock;
            }
            foreach (var offer in catalog.rotating)
                if (!ValidOffer(offer, models, true) || offer.Rating.Class is not ("B" or "A" or "S1") ||
                    Array.IndexOf(catalog.stockUnlockChapters, offer.availableFromChapter) < 0 ||
                    100L * offer.price < 65L * offer.NewPrice || 100L * offer.price > 80L * offer.NewPrice)
                    return false;
            for (int i = 0; i < catalog.stockUnlockChapters.Length; i++)
            {
                int eligible = 0;
                foreach (var offer in catalog.rotating)
                    if (offer.availableFromChapter == catalog.stockUnlockChapters[i]) eligible++;
                if (eligible < (i == 0 ? 2 : 1)) return false;
            }
        }
        else if (catalog.rotating != null) return false;
        result = catalog;
        return true;
    }

    static bool ValidOffer(Offer offer, HashSet<string> models, bool conditionRequired)
    {
        if (offer == null || !ValidPurchase(offer.model, offer.price, offer.conditionPermille) ||
            !models.Add(offer.model) || (conditionRequired &&
            (offer.kilometres <= 0 || string.IsNullOrWhiteSpace(offer.condition)))) return false;
        offer.CalculateRating();
        return true;
    }

    internal static bool ValidPurchase(string model, int paid, int condition) =>
        paid > 0 && condition >= MinimumCondition && condition <= MaximumCondition &&
        NeonVehicleCalibration.TryForVehicle(model, out _);
}
