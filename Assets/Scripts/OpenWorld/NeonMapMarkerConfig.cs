using System;
using UnityEngine;

public enum NeonMapCategory { Home, Garage, Dealer, Tuning, Race, Event, FastTravel, Harbor, Place, Waypoint, Player }

// One inspector-editable catalogue, shared by the prefab, map, filters and legend.
[CreateAssetMenu(menuName = "Neon District/Map marker catalogue")]
public sealed class NeonMapMarkerConfig : ScriptableObject
{
    [Serializable] public sealed class Category
    {
        public NeonMapCategory kind;
        public string title, icon;
    }
    [Min(24)] public float markerSize = 38;
    [Min(4)] public float spacing = 10;
    [Range(.05f, .4f)] public float zoomSeconds = .13f;
    public Category[] categories = {
        new Category { kind = NeonMapCategory.Home, title = "Villen / Spielerhaus", icon = "V" },
        new Category { kind = NeonMapCategory.Garage, title = "Garagen", icon = "H" },
        new Category { kind = NeonMapCategory.Dealer, title = "Fahrzeughändler", icon = "A" },
        new Category { kind = NeonMapCategory.Tuning, title = "Tuningwerkstatt", icon = "T" },
        new Category { kind = NeonMapCategory.Race, title = "Rennstrecken", icon = "R" },
        new Category { kind = NeonMapCategory.Event, title = "Freie Fahrt / Events", icon = "E" },
        new Category { kind = NeonMapCategory.FastTravel, title = "Schnellreise", icon = "F" },
        new Category { kind = NeonMapCategory.Harbor, title = "Hafen / Driftkai", icon = "D" },
        new Category { kind = NeonMapCategory.Place, title = "Besondere Orte", icon = "P" },
        new Category { kind = NeonMapCategory.Waypoint, title = "Wegpunkt", icon = "W" },
        new Category { kind = NeonMapCategory.Player, title = "Deine Position", icon = "PLAYER" }
    };
    public Category Get(NeonMapCategory kind)
    {
        foreach (var entry in categories) if (entry.kind == kind) return entry;
        return categories[8];
    }
}
