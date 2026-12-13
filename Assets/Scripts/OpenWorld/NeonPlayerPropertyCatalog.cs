using System;
using System.Collections.Generic;
using UnityEngine;

// Stable IDs keep saved bay assignments and original ownership on older careers.
public static class NeonPlayerPropertyCatalog
{
    internal const int StadtblickPrice = 180000;
    public sealed class Property
    {
        public readonly string Id;
        readonly string originalName;
        public string Name => StarterHome && NeonVillaGarageStorage.UsesStarterCaravan ? "Wohnwagen Fontanelles" : originalName;
        public readonly int Capacity, ReferencePrice;
        public readonly int WorkshopDiscount, EventBonus;
        public readonly bool InitiallyOwned, StarterHome;
        readonly Rect? sourceDrivewayMouth;
        public Rect? DrivewayMouth => Id==NeonFontanellesHouse.PropertyId?NeonFontanellesHouse.DrivewayMouth:sourceDrivewayMouth;
        internal Property(string id, string name, int capacity, int referencePrice = 0, Rect? drivewayMouth = null,
            bool starterHome = false, int workshopDiscount = 0, int eventBonus = 0)
        {
            Id = id; originalName = name; Capacity = capacity; ReferencePrice = referencePrice; InitiallyOwned = true;
            sourceDrivewayMouth = drivewayMouth; StarterHome = starterHome;
            WorkshopDiscount = workshopDiscount; EventBonus = eventBonus;
        }

        internal string Benefits => EventBonus > 0 ? $"{WorkshopDiscount} % Teilerabatt · +{EventBonus} % Cr bei Zeitrennen und Drift" :
            $"{WorkshopDiscount} % Rabatt auf Tuning-Teile · {Capacity} zusätzliche Stellplätze";
    }
    // A new game begins in this home. The reference price stays recorded for
    // the planned property market; the starter home itself is never sold.
    public const string StarterHomeId = NeonFontanellesHouse.PropertyId;
    static readonly Property[] entries = {
        new Property(NeonVillaGarageStorage.PrimaryHomeId, "Sa Cala", VillaInteriorEnvironment.ParkingPlaces.Length, 450000,
            workshopDiscount: 25, eventBonus: 20),
        new Property(NeonMeditationVilla.PropertyId, "Villa Stadtblick", NeonMeditationVilla.GarageBayCount, StadtblickPrice,
            workshopDiscount: 15),
        new Property(NeonFontanellesHouse.PropertyId, "Fontanelles House", NeonFontanellesHouse.Capacity, 95000, NeonFontanellesHouse.DrivewayMouth, starterHome: true)
    };
    public static IReadOnlyList<Property> All => entries;
    public static Property Starter => Find(StarterHomeId);
    internal static Property WorkshopBenefit => NeonVillaGarageStorage.IsOwned(entries[0].Id) ? entries[0] :
        NeonVillaGarageStorage.IsOwned(entries[1].Id) ? entries[1] : null;

    internal static int DiscountedPartPrice(int price) => price - price * (WorkshopBenefit?.WorkshopDiscount ?? 0) / 100;
    internal static int AddEventBonus(int credits) => EventCredits(credits, WorkshopBenefit?.EventBonus ?? 0, NeonLateShift.Rank);

    internal static int EventCredits(int credits, int propertyBonus, int rank) => credits +
        credits * (propertyBonus + (rank >= NeonClubUnlocks.Legend ? NeonClubUnlocks.LegendBonus : 0)) / 100;
    public static Property Find(string id)
    {
        foreach (var entry in entries) if (entry.Id == id) return entry;
        return null;
    }
}
