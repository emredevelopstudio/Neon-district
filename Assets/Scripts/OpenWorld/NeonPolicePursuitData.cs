using System;
using UnityEngine;
using NeonDistrict.LivingCity;

internal static class NeonPolicePursuitData
{
    internal const string Resource = "StoryData/police_pursuit";
#if UNITY_EDITOR
    internal const string QaKey = "NeonDistrict.PolicePursuit.Isolated";
#endif

    [Serializable] internal sealed class Tier
    {
        public int heat, units, fine, escapeBonus;
        public float sightMetres, speedKmh, ramClosingKmh;
        public string vehicle;
        internal CityTrafficVehicleSpec Model { get; set; }
    }

    [Serializable] internal sealed class Labels
    {
        public string warning, inRadius, outsideRadius, travelBlocked, arrest, busted, escaped, booking;
    }

    [Serializable] internal sealed class Warning
    {
        public float minimumImpulsePerKg, firstFill, decayDelay, decaySeconds, debounceSeconds, flashSeconds;
        public int segments;
    }

    [Serializable] internal sealed class Ram
    {
        public float rangeMetres, minimumKmh, cooldownSeconds, playerSpeedFactor;
    }

    [Serializable] internal sealed class Book
    {
        public int version;
        public float spawnMinMetres, spawnMaxMetres, spawnRetrySeconds, routeRefreshSeconds, searchSeconds;
        public float searchRadiusMetres, mapFlashSeconds;
        public float arrestMetres, arrestSeconds, arrestMaxKmh, retireMetres, retireKmh;
        public float cooldownRate, stadtblickMultiplier, saCalaMultiplier, acceleration, braking, cornerKmh, flashSeconds;
        public string sirenResource;
        public Vector3 qaPosition;
        public float qaYaw;
        public Tier[] tiers;
        public Ram ram;
        public Warning warning;
        public Labels ui;

        internal Tier ForHeat(int heat) => heat is 2 or 3 ? tiers[heat - 2] : null;
        internal float CoolingRate(float shelterRate, string ownedProperty)
        {
            float multiplier = ownedProperty == NeonVillaGarageStorage.PrimaryHomeId ? saCalaMultiplier :
                ownedProperty == NeonMeditationVilla.PropertyId ? stadtblickMultiplier : 1f;
            return Mathf.Max(cooldownRate, shelterRate) * multiplier;
        }
    }

    private static Book current;
    private static bool loaded;
    internal static Book Current
    {
        get
        {
            if (loaded) return current;
            loaded = true;
            var asset = Resources.Load<TextAsset>(Resource);
            if (asset == null || !TryLoad(asset.text, out current))
                Debug.LogWarning("Invalid or missing police pursuit settings at Resources/" + Resource);
            return current;
        }
    }

    internal static bool TryLoad(string json, out Book data)
    {
        data = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Book book;
        try { book = JsonUtility.FromJson<Book>(json); }
        catch (ArgumentException) { return false; }
        if (book?.version != 1 || book.ui == null || book.tiers?.Length != 2 || !ValidWarning(book.warning) ||
            book.ram == null || !Between(book.ram.rangeMetres, 8f, 22f) || !Between(book.ram.minimumKmh, 12f, 35f) ||
            !Between(book.ram.cooldownSeconds, 2f, 8f) || !Between(book.ram.playerSpeedFactor, .8f, .99f) ||
            book.ram.minimumKmh <= book.arrestMaxKmh ||
            !Between(book.spawnMinMetres, 80, 300) || !Between(book.spawnMaxMetres, book.spawnMinMetres + 10, 350) ||
            !Between(book.searchRadiusMetres, Mathf.Max(220f, book.spawnMaxMetres), 500f) || !Between(book.mapFlashSeconds, .35f, 1.5f) ||
            !Between(book.spawnRetrySeconds, .25f, 10) || !Between(book.routeRefreshSeconds, .25f, 4) ||
            !Between(book.searchSeconds, 2, 40) || !Between(book.arrestMetres, 5, 15) ||
            !Between(book.arrestSeconds, 1, 10) || !Between(book.arrestMaxKmh, 2, 25) ||
            !Between(book.retireMetres, book.spawnMaxMetres, 400) || !Between(book.retireKmh, 15, 100) ||
            !Between(book.cooldownRate, .5f, 4) || !Between(book.stadtblickMultiplier, 1, 3) ||
            !Between(book.saCalaMultiplier, book.stadtblickMultiplier, 4) || !Between(book.acceleration, 1, 15) ||
            !Between(book.braking, 2, 20) || !Between(book.cornerKmh, 15, 60) || !Between(book.flashSeconds, .1f, .6f) ||
            !NeonWorldBounds.Playable(book.qaPosition) || !Between(book.qaPosition.y, .2f, 3f) || !Between(book.qaYaw, -360, 360)) return false;
        for (int i = 0; i < book.tiers.Length; i++)
        {
            var tier = book.tiers[i];
            if (tier == null || tier.heat != i + 2 || tier.units < 1 || tier.units > tier.heat ||
                !Between(tier.sightMetres, book.spawnMinMetres, 220) || !Between(tier.speedKmh, 60, 200) ||
                !Between(tier.ramClosingKmh, 8f, 22f) ||
                tier.fine is < 1 or > 100000 || tier.escapeBonus is < 1 or > 100000 ||
                !NeonLateShiftData.Text(tier.vehicle, 120)) return false;
            tier.Model = Resources.Load<CityTrafficVehicleSpec>(tier.vehicle);
            if (tier.Model?.Prefab == null || tier.Model.Size.x <= 0 || tier.Model.Size.y <= 0 || tier.Model.Size.z <= 0 ||
                tier.Model.Prefab.GetComponent<NeonPoliceLightbar>()?.IsReady != true ||
                tier.Model.WheelPositions?.Length != 4 || tier.Model.WheelPaths?.Length != 4) return false;
            foreach (string path in tier.Model.WheelPaths)
                if (string.IsNullOrEmpty(path) || tier.Model.Prefab.transform.Find(path) == null) return false;
        }
        var labels = book.ui;
        foreach (var text in new[] { labels.warning, labels.inRadius, labels.outsideRadius, labels.travelBlocked, labels.booking })
            if (!NeonLateShiftData.Text(text, 120)) return false;
        foreach (var format in new[] { labels.arrest, labels.busted, labels.escaped })
        {
            if (!NeonLateShiftData.Text(format, 120) || !format.Contains("{0")) return false;
            try { string.Format(format, 2); }
            catch (FormatException) { return false; }
        }
        data = book;
        return true;
    }

    private static bool ValidWarning(Warning warning) => warning != null && warning.segments is >= 2 and <= 6 &&
        Between(warning.minimumImpulsePerKg, .5f, 5f) && Between(warning.firstFill, .3f, .9f) &&
        Between(warning.decayDelay, 1f, 15f) && Between(warning.decaySeconds, 3f, 40f) &&
        Between(warning.debounceSeconds, .1f, 2f) && Between(warning.flashSeconds, .1f, .8f);

    private static bool Between(float value, float min, float max) => float.IsFinite(value) && value >= min && value <= max;
}
