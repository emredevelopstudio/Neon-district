using System;
using System.Reflection;
using UnityEngine;

// Interim (24.11.2026): the Mercedes S65 is deleted from the project sources, but a player built before that
// still contains it. Until the next player build it is hidden: its model resource reads as missing, which
// garage, tablet, race menu, purchase and multiplayer already check, and the two dealer lists drop it.
// Ownership and save data are not touched. -neon-s65-show disables it.
// Once the player is rebuilt this file can go (the resource and list entries no longer exist then).
public sealed class NeonHiddenVehicles : ResourcesAPI
{
    const string Id = "mercedes_s65_w222", Hidden = "GarageVehicles/" + Id;
    static bool show;
    static bool Match(string path) => !show && string.Equals(path, Hidden, StringComparison.OrdinalIgnoreCase);

    // Second job (stays after the S65 is gone): a vehicle model is about to be built -> NeonGt3Stance puts the wheel
    // mounts back to stock first; several models cut their wheel geometry at the live mount height.
    protected override UnityEngine.Object Load(string path, Type systemTypeInstance)
    {
        if (Match(path)) return null;
        var e46 = NeonE46.Asset(path); if (e46 != null) { NeonNoBadges.StripAsset(e46); return e46; }
        if (path == null || !path.StartsWith("GarageVehicles/", StringComparison.OrdinalIgnoreCase)) return base.Load(path, systemTypeInstance);
        NeonGt3Stance.BeforeModelBuild();
        // brand logos off in the prefab itself, so every copy of the car is without them (NeonNoBadges)
        var asset = base.Load(path, systemTypeInstance); NeonNoBadges.StripAsset(asset); return asset;
    }
    protected override ResourceRequest LoadAsync(string path, Type systemTypeInstance) =>
        base.LoadAsync(Match(path) ? Hidden + "/ausgeblendet" : path, systemTypeInstance);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    internal static void Install()
    {
        if (overrideAPI != null) return;
        show = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-s65-show") >= 0;
        overrideAPI = new NeonHiddenVehicles();
        if (show) return;
        string lists = "";
        foreach (string name in new[] { "WestStock", "StadtStock", "OstStock" })
        {
            try
            {
                var field = typeof(PrototypeCarController).Assembly.GetType("NeonDestinations").GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
                var list = field != null ? field.GetValue(null) as string[] : null;
                if (list == null || Array.IndexOf(list, Id) < 0) continue;
                field.SetValue(null, Array.FindAll(list, v => v != Id));
                var now = (string[])field.GetValue(null);
                lists += " " + name + " " + list.Length + "->" + now.Length;
            }
            catch (Exception e) { lists += " " + name + " Fehler " + e.GetType().Name; }
        }
        Debug.Log("Hidden vehicles: " + Id + " ladbar=" + (Resources.Load<GameObject>(Hidden) != null) +
            " vergleich m8=" + (Resources.Load<GameObject>("GarageVehicles/bmw_m8_f92") != null) + ";" + lists);
    }
}
