using System;
using UnityEngine;

internal static class NeonVehicleTrade
{
    internal static int Price(string model) => model switch
    {
        GarageVehicleCollection.E46Id => 42000, "bmw" => 45000, "toyota_supra_a80" => 52000, "nissan_skyline_rb26" => 55000,
        "bmw_m4_f82" => 68000, "c63_coupe" => 78000, "bmw_m4_g82" => 95000,
        "bmw_m5_f90" => 120000, "nissan_gtr_r35_nismo" => 145000, "bmw_m8_f92" => 150000,
        GarageVehicleCollection.AmgGt63Id => 160000, "porsche_911_turbo_s" => 215000,
        "audi_r8_v10_gt" => 225000, "porsche_911_gt3_rs_992" => 265000,
        "porsche_911_gt2_rs" => 310000, "lamborghini_svj" => 480000,
        "ferrari_laferrari" => 1400000, "bugatti_chiron" => 2400000, _ => 0
    };

    internal static int SalePrice(NeonOwnedVehicle vehicle)
    {
        if (vehicle == null) return 0;
        int basis = vehicle.usedPurchasePrice > 0 ? vehicle.usedPurchasePrice :
            vehicle.purchasePrice > 0 ? vehicle.purchasePrice : Price(vehicle.model);
        return (int)(basis * 70L / 100);
    }

    internal sealed class Quote
    {
        internal readonly bool IsSale;
        internal readonly string Model, Identity, OfferId;
        // The economy resolves the price against its own catalogue at confirmation.
        internal string PriceKey => (IsSale ? "vehicle.sell." : "vehicle.buy.") + Model;

        internal Quote(bool sale, string model, string identity, string offerId)
        {
            IsSale = sale; Model = model; Identity = identity; OfferId = offerId;
        }
    }

    // Preparing a trade changes only the replacement inventory.
    internal sealed class Proposal
    {
        internal readonly Quote Quote;
        internal readonly string ExpectedInventory, ReplacementInventory, AffectedIdentity;
        internal readonly int Price;

        internal Proposal(Quote quote, string before, string after, string identity, int price)
        {
            Quote = quote; ExpectedInventory = before; ReplacementInventory = after; AffectedIdentity = identity; Price = price;
        }
    }

    internal static Quote Offer(NeonDestinations.Site dealer, string model) =>
        dealer != null && dealer.Use == NeonDestinations.Purpose.Dealer && Array.IndexOf(dealer.Models, model) >= 0
            ? new Quote(false, model, null, dealer.Id + "/" + model) : null;

    internal static Quote Sale(NeonOwnedVehicle vehicle) =>
        vehicle == null ? null : new Quote(true, vehicle.model, vehicle.identity, null);

    internal static Quote UsedOffer(NeonDestinations.Site dealer, NeonUsedCarMarket.Offer offer) =>
        dealer?.Id == NeonUsedCarMarket.DealerId && offer != null && NeonUsedCarMarket.Find(offer.Id, offer.model) == offer
            ? new Quote(false, offer.model, null, offer.Id) : null;

    internal static bool TryPrepare(Quote quote, string garageJson, string activeModel, out Proposal proposal, out string reason)
    {
        proposal = null;
        reason = "Fahrzeugangebot nicht mehr verfügbar.";
        if (quote == null || string.IsNullOrEmpty(garageJson)) return false;
        NeonGarageInventory inventory;
        try { inventory = JsonUtility.FromJson<NeonGarageInventory>(garageJson); }
        catch (ArgumentException) { return false; }
        if (inventory == null || inventory.format != NeonGarageInventory.CurrentFormat || !inventory.IsValid()) return false;
        string identity;
        int price;
        if (quote.IsSale)
        {
            NeonOwnedVehicle selected = inventory.ByIdentity(quote.Identity);
            if (selected == null || selected.model != quote.Model) return false;
            if (inventory.vehicles.Count <= 1)
            {
                reason = "Dein letztes Fahrzeug kannst du nicht verkaufen.";
                return false;
            }
            if (selected.model == activeModel)
            {
                reason = "Wähle zuerst ein anderes eigenes Fahrzeug zum Fahren aus.";
                return false;
            }
            price = SalePrice(selected);
            if (price <= 0)
            {
                reason = "Für dieses Fahrzeug liegt kein Ankaufspreis vor.";
                return false;
            }
            identity = selected.identity;
            inventory.RemoveModel(selected.model);
            inventory.AddCredits(price);
        }
        else
        {
            var used = NeonUsedCarMarket.Find(quote.OfferId, quote.Model);
            if (used == null)
            {
                bool validOffer = false;
                foreach (var dealer in NeonDestinations.All)
                {
                    var current = Offer(dealer, quote.Model);
                    if (current != null && current.OfferId == quote.OfferId) { validOffer = true; break; }
                }
                if (!validOffer) return false;
            }
            if (inventory.ByModel(quote.Model) != null)
            {
                reason = "Dieses Modell steht bereits in deiner Garage.";
                return false;
            }
            int missingRank = used == null ? NeonClubUnlocks.MissingRank(NeonClubUnlocks.VehicleRank(quote.Model), NeonLateShift.Rank, false) : 0;
            if (missingRank != 0)
            {
                reason = NeonClubUnlocks.Requirement(missingRank);
                return false;
            }
            var vehicle = NeonOwnedVehicle.Stock(quote.Model);
            price = used?.price ?? Price(quote.Model);
            if (used != null)
            {
                vehicle.usedPurchasePrice = price;
                vehicle.usedConditionPermille = used.conditionPermille;
            }
            else vehicle.purchasePrice = price;
            identity = vehicle.identity;
            inventory.Add(vehicle);
        }
        reason = quote.IsSale ? $"Verkaufserlös {price:N0} Cr" : "Kauf im lokalen Fahrspiel verfügbar.";
        proposal = new Proposal(quote, garageJson, JsonUtility.ToJson(inventory), identity, price);
        return true;
    }

    internal static string Preview(Quote quote, GarageVehicleCollection garage, string activeModel)
    {
        TryPrepare(quote, garage != null ? garage.CaptureOwnershipJson() : null, activeModel, out _, out string reason);
        return reason;
    }
}
