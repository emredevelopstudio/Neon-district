using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Daylight chase view beyond four metres: the wheels of the player car draw the level
// that Unity's mesh LOD generator derived from the original meshes (see
// NeonWheelLodBuild; original vertices, about a fifth of the triangles). Closer than
// 3.5 m, in the cockpit, indoors and at night the authored meshes are in place.
internal static class NeonWheelMeshLod
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-full-wheel-meshes") < 0;
    internal static float NearRange = 3.5f, FarRange = 4.2f;
    public static bool Applied { get; private set; }
    public static int Wheels => slots.Count;

    sealed class Slot { public MeshFilter filter; public Mesh authored, coarse; }
    static Dictionary<string, Mesh> library;
    static bool loaded;
    static readonly List<Slot> slots = new List<Slot>(48);
    static readonly List<MeshFilter> scan = new List<MeshFilter>(256);
    static readonly HashSet<Mesh> coarseMeshes = new HashSet<Mesh>();
    static Transform owner;
    static float nextScan;

    static string Key(Mesh mesh)
    {
        long indices = 0;
        for (int sub = 0; sub < mesh.subMeshCount; sub++) indices += (long)mesh.GetIndexCount(sub);
        string name = mesh.name;
        int cut = name.IndexOf(" Instance", StringComparison.Ordinal); if (cut > 0) name = name.Substring(0, cut);
        cut = name.IndexOf("(Clone)", StringComparison.Ordinal); if (cut > 0) name = name.Substring(0, cut);
        var b = mesh.bounds;
        // The generator stores each level under this key with file-safe characters.
        return (name.Trim() + "_" + mesh.vertexCount + "_" + indices + "_" +
            Mathf.RoundToInt(b.center.x * 1000) + "_" + Mathf.RoundToInt(b.center.y * 1000) + "_" + Mathf.RoundToInt(b.center.z * 1000)).Replace('.', '-').Replace(' ', '-');
    }

    static void Load()
    {
        loaded = true;
        string path = Path.Combine(Application.streamingAssetsPath, "NeonVehicleLods/f82-wheel-lods");
        if (!File.Exists(path)) return;
        var bundle = AssetBundle.LoadFromFile(path);
        if (bundle == null) { Debug.LogWarning("Wheel mesh levels could not be opened; wheels keep their authored meshes."); return; }
        library = new Dictionary<string, Mesh>();
        foreach (var mesh in bundle.LoadAllAssets<Mesh>()) { library[mesh.name] = mesh; coarseMeshes.Add(mesh); }
        bundle.Unload(false);
        Debug.Log("WHEEL MESH LEVELS: " + library.Count + " meshes ready");
    }

    internal static void Update(PrototypeCarController car, Transform view, bool wanted)
    {
        if (!Enabled) return;
        if (!wanted || car == null || view == null) { if (Applied) Apply(false); return; }
        if (!loaded) Load();
        if (library == null || library.Count == 0) return;
        if (owner != car.transform) { Apply(false); slots.Clear(); wheelOwned.Clear(); owner = car.transform; nextScan = 0; }
        if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 1f; Scan(); }
        float distance = (view.position - owner.position).magnitude;
        bool far = slots.Count > 0 && (Applied ? distance > NearRange : distance > FarRange);
        if (far != Applied) Apply(far);
    }

    // Wheel meshes sit below the steering pivots. A changed wheel (tuning, car swap)
    // is picked up within a second; an unknown mesh simply stays as authored.
    static void Scan()
    {
        for (int i = slots.Count - 1; i >= 0; i--)
        {
            var slot = slots[i];
            if (slot.filter == null) { slots.RemoveAt(i); continue; }
            var current = slot.filter.sharedMesh;
            if (current != slot.authored && current != slot.coarse) slots.RemoveAt(i);
        }
        owner.GetComponentsInChildren(false, scan);
        foreach (var filter in scan)
        {
            var mesh = filter.sharedMesh;
            if (mesh == null || coarseMeshes.Contains(mesh) || HasSlot(filter)) continue;
            bool wheel = UnderPivot(filter.transform);
            if (!wheel || !library.TryGetValue(Key(mesh), out var coarse)) continue;
            slots.Add(new Slot { filter = filter, authored = mesh, coarse = coarse });
            if (Applied) filter.sharedMesh = coarse;
        }
        scan.Clear();
    }

    // Ruckler 13.12.2026: the scan read every part's and ancestor's name each second (garbage for the GC);
    // the answer per transform is kept until the car changes.
    static readonly Dictionary<Transform, bool> wheelOwned = new Dictionary<Transform, bool>();
    static bool UnderPivot(Transform start)
    {
        if (wheelOwned.TryGetValue(start, out bool known)) return known;
        bool wheel = false;
        for (var t = start; t != null && t != owner; t = t.parent)
            if (t.name.IndexOf("steering pivot", StringComparison.OrdinalIgnoreCase) >= 0) { wheel = true; break; }
        wheelOwned[start] = wheel;
        return wheel;
    }
    static bool HasSlot(MeshFilter filter)
    {
        foreach (var slot in slots) if (slot.filter == filter) return true;
        return false;
    }

    static void Apply(bool coarse)
    {
        Applied = coarse;
        foreach (var slot in slots)
        {
            if (slot.filter == null) continue;
            var current = slot.filter.sharedMesh;
            if (current != slot.authored && current != slot.coarse) continue;   // replaced by another owner
            slot.filter.sharedMesh = coarse ? slot.coarse : slot.authored;
        }
    }
}
