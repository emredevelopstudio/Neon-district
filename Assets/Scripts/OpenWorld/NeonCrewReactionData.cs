using System;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonCrewReactionData
{
    internal const string ResourcePath = "StoryData/crew_reactions";
    internal const string RivalWin = "rival_win", PropertyPurchase = "property_purchase";
    internal const string HeatCooldown = "heat_cooldown", EventGold = "event_gold";
    internal const string HarborDrift = "harbor_drift", CitySprint = "city_sprint";

    [Serializable] internal sealed class Reaction
    {
        public string id, trigger, subject, speaker, text;
        public int minimumHeat;
    }

    [Serializable] internal sealed class Book
    {
        public int version;
        public Reaction[] reactions;
    }

    private static bool loaded;
    private static Book book;
    internal static Book Current
    {
        get
        {
            if (loaded) return book;
            loaded = true;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null || !TryLoad(asset.text, out book)) Debug.LogWarning("Ungültige Crew-Reaktionen.");
            return book;
        }
    }

    internal static bool TryLoad(string json, out Book result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Book candidate;
        try { candidate = JsonUtility.FromJson<Book>(json); }
        catch (ArgumentException) { return false; }
        if (candidate == null || candidate.version != 1 || candidate.reactions == null ||
            candidate.reactions.Length == 0 || candidate.reactions.Length > 128) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reaction in candidate.reactions)
        {
            if (reaction == null || !NeonLateShiftData.Key(reaction.id) || !ids.Add(reaction.id) ||
                !NeonLateShiftData.Text(reaction.speaker, 60) || !NeonLateShiftData.Text(reaction.text, 260) ||
                !ValidTrigger(reaction)) return false;
        }
        result = candidate;
        return true;
    }

    private static bool ValidTrigger(Reaction reaction)
    {
        if (reaction.trigger == HeatCooldown)
            return string.IsNullOrEmpty(reaction.subject) && reaction.minimumHeat is 2 or 3;
        if (reaction.minimumHeat != 0) return false;
        return reaction.trigger switch
        {
            RivalWin => NeonLateShiftData.Find(reaction.subject) != null,
            PropertyPurchase => reaction.subject is NeonMeditationVilla.PropertyId or NeonVillaGarageStorage.PrimaryHomeId,
            EventGold => reaction.subject is HarborDrift or CitySprint,
            _ => false
        };
    }
}
