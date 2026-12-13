using System;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonCharacterRegistry
{
    internal const string Resource = "StoryData/characters";
    internal const string Sam = "GarageCharacter/sam-locomotion";

    [Serializable] internal sealed class Tint { public string part, color; }
    [Serializable] internal sealed class Entry
    {
        public string id, name, resource, fallback;
        public float height, importYaw;
        public Vector3 venueOffset;
        public Tint[] tints;
    }

    [Serializable] internal sealed class Catalog { public int version; public Entry[] characters; }

    internal readonly struct Model
    {
        internal readonly Entry Entry;
        internal readonly GameObject Asset;
        internal readonly bool Override;
        internal string Path => Override ? Entry.resource : Entry.fallback;
        internal Model(Entry entry, GameObject asset, bool replacement)
        { Entry = entry; Asset = asset; Override = replacement; }
    }

    internal sealed class Request
    {
        private readonly Entry entry;
        private ResourceRequest pending;
        private bool fallback;
        internal Model Model { get; private set; }

        internal Request(Entry entry)
        {
            this.entry = entry;
            if (entry != null) pending = Resources.LoadAsync<GameObject>(entry.resource);
        }

        internal bool Ready
        {
            get
            {
                if (pending == null) return true;
                if (!pending.isDone) return false;
                var asset = pending.asset as GameObject;
                if (!fallback && !IsRigged(asset))
                {
                    if (asset != null) Debug.LogWarning("Character override needs a skinned rig: " + entry.resource);
                    fallback = true;
                    pending = Resources.LoadAsync<GameObject>(entry.fallback);
                    return false;
                }
                if (IsRigged(asset)) Model = new Model(entry, asset, !fallback);
                pending = null;
                return true;
            }
        }
    }

    private static Dictionary<string, Entry> entries;

    internal static Entry Find(string id)
    {
        if (entries == null)
        {
            entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            var asset = Resources.Load<TextAsset>(Resource);
            if (asset != null && TryLoad(asset.text, out var catalog))
                foreach (var entry in catalog.characters) entries.Add(entry.id, entry);
            else Debug.LogError("Invalid character catalogue: " + Resource);
        }
        return id != null && entries.TryGetValue(id.Trim(), out var value) ? value : null;
    }

    internal static Request LoadAsync(string id) => new Request(Find(id));

    internal static Model Load(string id) => Load(Find(id));

    internal static Model Load(Entry entry)
    {
        if (entry == null) return default;
        var supplied = Resources.Load<GameObject>(entry.resource);
        if (IsRigged(supplied)) return new Model(entry, supplied, true);
        if (supplied != null) Debug.LogWarning("Character override needs a skinned rig: " + entry.resource);
        return LoadFallback(entry);
    }

    internal static Model LoadFallback(Entry entry)
    {
        var fallback = Resources.Load<GameObject>(entry.fallback);
        return IsRigged(fallback) ? new Model(entry, fallback, false) : default;
    }

    private static bool IsRigged(GameObject source)
    {
        if (source == null) return false;
        foreach (var skin in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (skin.sharedMesh != null && skin.sharedMesh.vertexCount > 0 && skin.bones.Length > 0) return true;
        return false;
    }

    internal static bool TryLoad(string json, out Catalog catalog)
    {
        catalog = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Catalog data;
        try { data = JsonUtility.FromJson<Catalog>(json); }
        catch (ArgumentException) { return false; }
        if (data?.version != 1 || data.characters == null || data.characters.Length == 0) return false;
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in data.characters)
        {
            if (entry == null || !NeonLateShiftData.Key(entry.id) || entry.id != entry.id.ToLowerInvariant() ||
                !ids.Add(entry.id) || !NeonLateShiftData.Text(entry.name, 64) || entry.resource != "Characters/" + entry.id ||
                string.IsNullOrEmpty(entry.fallback) || !(entry.fallback == Sam || entry.fallback.StartsWith("StoryCharacters/", StringComparison.Ordinal)) ||
                !float.IsFinite(entry.height) || entry.height is < 1.65f or > 1.90f ||
                !float.IsFinite(entry.importYaw) || Mathf.Abs(entry.importYaw) > 180f ||
                !float.IsFinite(entry.venueOffset.sqrMagnitude) || entry.venueOffset.sqrMagnitude > 400f) return false;
            if (entry.tints == null) continue;
            foreach (var tint in entry.tints)
                if (tint == null || !NeonLateShiftData.Text(tint.part, 80) || string.IsNullOrEmpty(tint.color) ||
                    !ColorUtility.TryParseHtmlString(tint.color, out _)) return false;
        }
        catalog = data;
        return true;
    }
}
