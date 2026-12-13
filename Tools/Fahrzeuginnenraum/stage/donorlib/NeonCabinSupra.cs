using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Toyota Supra A80: the original cabin already has 1K PBR textures (dash, wheel, seats, headliner),
// so its materials stay. Added: per-vertex ambient occlusion baked against the whole car (footwells,
// seams, under the dash), back-lit gauge faces (the "Speed_kilometer" dial texture drawn unlit) and
// a cabin reflection probe. Cabin = the renderers NeonCabinLighting lights as cabin; only meshes
// that are not shared with other renderers are baked in place, others are copied per car.
// -neon-supra-off disables it (comparison shots).
public sealed class NeonCabinSupra : MonoBehaviour
{
    public const string Id = "toyota_supra_a80";
    public static string Status = "";
    static bool off;
    PrototypeCarController car; float nextCheck; bool busy;

    static bool trimOff;
    void Awake() { off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-supra-off") >= 0; trimOff = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-supra-trim-off") >= 0; }
    public static string TrimStatus = "";

    void LateUpdate()
    {
        if (off || busy || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .5f;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        if (car == null) return;
        var sel = car.GetComponent<VillaVehicleSelection>();
        if (sel == null || sel.ActiveVehicleId != Id) return;
        var holder = car.transform.Find("Selected car - " + Id);
        if (holder == null || holder.Find(Id + " cabin upgrade") != null) return;
        // Wait until the cabin light has classified the cabin (custom light probes set).
        int lit = 0; foreach (var r in holder.GetComponentsInChildren<Renderer>(false)) if (r.lightProbeUsage == LightProbeUsage.CustomProvided) lit++;
        if (lit < 10) return;
        Upgrade(holder);
    }

    async void Upgrade(Transform holder)
    {
        busy = true;
        try
        {
            new GameObject(Id + " cabin upgrade").transform.SetParent(holder, false);
            var targets = new List<Renderer>(); var occluders = new List<Renderer>();
            var meshUse = new Dictionary<Mesh, int>();
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer) || !r.enabled) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                bool opaque = true; foreach (var m in r.sharedMaterials) if (m == null || m.renderQueue >= 2500) opaque = false;
                if (opaque) occluders.Add(r);
                if (r.lightProbeUsage != LightProbeUsage.CustomProvided || !opaque) continue;
                // Only glTF shader graph materials multiply the vertex colour; the paint shader does not need it.
                // All slots glTF: renderers that also carry the body paint (door shells) stay untouched.
                bool gltf = true; foreach (var m in r.sharedMaterials) if (m == null || m.shader == null || !m.shader.name.StartsWith("Shader Graphs/glTF", StringComparison.Ordinal)) gltf = false;
                if (!gltf) continue;
                targets.Add(r);
            }
            // Per-car copies: the Resources meshes are shared with the garage display cars.
            foreach (var r in targets)
            {
                var mf = r.GetComponent<MeshFilter>(); var src = mf.sharedMesh;
                var copy = Instantiate(src); copy.name = src.name + " Kabine"; mf.sharedMesh = copy;
            }
            if (!trimOff) Trim(targets);
            int gauges = LightGauges(targets);
            AddProbe(holder, targets);
            Status = targets.Count + " Kabinenteile, Instrumente " + gauges;
            Debug.Log("Supra cabin upgrade " + Status);
            await NeonCabinAoBake.Bake(holder, occluders, targets);
            Status += "; AO " + NeonCabinAoBake.Status;
            Debug.Log("Supra cabin upgrade AO " + NeonCabinAoBake.Status);
        }
        catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); }
        finally { busy = false; }
    }

    // Fleet check 27.11.2026 (owner: "Supra zuerst"). Real A80 (factory photos, Toyota's re-made dashboard): matt black /
    // dark grey grained dashboard, black leather wheel; black leather or tan leather seats. The model: the dashboard
    // texture is the right fine grain but its roughness map reads 0.41 (lacquer streaks in the sun), the wheel pad wears
    // the beige door-cloth weave (brown), the seat centres a brown leather that reads orange, the door inserts cream
    // cloth, the hatch trim plain brown. Here: factory "black leather" - dashboard matt, wheel pad and seat centres the
    // black grained leather of the bolsters, door inserts dark grey cloth, hatch trim dark grey. -neon-supra-trim-off.
    static void Trim(List<Renderer> parts)
    {
        Material grain = null;
        foreach (var r in parts) foreach (var m in r.sharedMaterials) if (grain == null && m != null && m.name.StartsWith("Plastik_dashboard", StringComparison.Ordinal)) grain = m;
        Texture gBase = grain != null && grain.HasProperty("baseColorTexture") ? grain.GetTexture("baseColorTexture") : null;
        Texture gNormal = grain != null && grain.HasProperty("normalTexture") ? grain.GetTexture("normalTexture") : null;
        var made = new Dictionary<Material, Material>(); var count = new Dictionary<string, int>();
        Material Make(Material m)
        {
            if (made.TryGetValue(m, out var c)) return c;
            string n = m.name; c = null;
            void Rough(Material t, float rough) { if (t.HasProperty("metallicRoughnessTexture")) t.SetTexture("metallicRoughnessTexture", Texture2D.whiteTexture); if (t.HasProperty("roughnessFactor")) t.SetFloat("roughnessFactor", rough); if (t.HasProperty("metallicFactor")) t.SetFloat("metallicFactor", 0f); }
            void Leather(Material t, float gain, float rough)
            {
                if (gBase != null && t.HasProperty("baseColorTexture")) t.SetTexture("baseColorTexture", gBase);
                if (gNormal != null && t.HasProperty("normalTexture")) t.SetTexture("normalTexture", gNormal);
                if (t.HasProperty("baseColorFactor")) t.SetColor("baseColorFactor", new Color(gain, gain, gain * 1.02f, 1f));
                Rough(t, rough);
            }
            if (n.StartsWith("Plastik_dashboard", StringComparison.Ordinal) || n.StartsWith("Plastik_Dashboard_2", StringComparison.Ordinal))
            { c = new Material(m) { name = n + " matt" }; Rough(c, .74f); }
            else if (n.StartsWith("Dar_1", StringComparison.Ordinal))
            { c = new Material(m) { name = n + " matt" }; Rough(c, .68f); }
            else if (n.StartsWith("Farman", StringComparison.Ordinal))
            { c = new Material(m) { name = n + " Leder schwarz" }; Leather(c, 1.05f, .52f); }
            else if (n.StartsWith("Interior_2", StringComparison.Ordinal))
            { c = new Material(m) { name = n + " Leder schwarz" }; Leather(c, .85f, .55f); }   // 1.18 read mid grey cloth
            else if (n == "Black" || n.StartsWith("Black (", StringComparison.Ordinal))
            {   // photo test: the top of the dashboard is this plain lacquer (rough .5), not the grained dash texture
                c = new Material(m) { name = n + " Armaturenbrett matt" }; Leather(c, 1f, .78f);
            }
            else if (n.StartsWith("Dar_2", StringComparison.Ordinal))
            {   // cream weave -> neutral dark grey cloth (per channel against the beige: linear .46/.30/.20)
                c = new Material(m) { name = n + " Stoff dunkelgrau" };
                if (c.HasProperty("baseColorFactor")) c.SetColor("baseColorFactor", new Color(.11f, .165f, .25f, 1f));
                Rough(c, .92f);
            }
            else if (n == "Interior" || n.StartsWith("Interior (", StringComparison.Ordinal) || n.StartsWith("Interior ", StringComparison.Ordinal) && !n.StartsWith("Interior_", StringComparison.Ordinal))
            { c = new Material(m) { name = n + " dunkelgrau" }; if (c.HasProperty("baseColorFactor")) c.SetColor("baseColorFactor", new Color(.035f, .035f, .038f, 1f)); Rough(c, .8f); }
            made[m] = c;
            if (c != null) count[n] = count.TryGetValue(n, out int k) ? k + 1 : 1;
            return c;
        }
        int slots = 0;
        foreach (var r in parts)
        {
            var mats = r.sharedMaterials; bool any = false;
            for (int k = 0; k < mats.Length; k++) { if (mats[k] == null) continue; var c = Make(mats[k]); if (c != null) { mats[k] = c; any = true; slots++; } }
            if (any) r.sharedMaterials = mats;
        }
        TrimStatus = slots + " Materialplaetze (" + string.Join(", ", count.Keys) + ")" + (gBase == null ? ", keine Leder-Narbung gefunden" : "");
        Debug.Log("Supra Serienfarben: " + TrimStatus);
    }

    // Gauge faces (dial artwork) drawn unlit: back-lit like the real instruments, readable at night.
    static int LightGauges(List<Renderer> parts)
    {
        var unlit = Shader.Find("Universal Render Pipeline/Unlit"); if (unlit == null) return 0;
        int n = 0;
        foreach (var r in parts)
        {
            var mats = r.sharedMaterials; bool changed = false;
            for (int k = 0; k < mats.Length; k++)
            {
                var m = mats[k]; if (m == null || m.name.IndexOf("Speed_kilometer", StringComparison.OrdinalIgnoreCase) < 0) continue;
                Texture tex = m.HasProperty("baseColorTexture") ? m.GetTexture("baseColorTexture") : m.mainTexture;
                if (tex == null) continue;
                var u = new Material(unlit) { name = m.name + " beleuchtet" };
                u.SetTexture("_BaseMap", tex); u.mainTexture = tex; u.SetColor("_BaseColor", new Color(.72f, .72f, .72f, 1f));
                mats[k] = u; changed = true; n++;
            }
            if (changed) { r.sharedMaterials = mats; r.shadowCastingMode = ShadowCastingMode.Off; }
        }
        return n;
    }

    static void AddProbe(Transform holder, List<Renderer> parts)
    {
        if (holder.Find("Cabin reflection probe") != null) return;
        Bounds cabin = new Bounds(); bool any = false;
        foreach (var r in parts) { var b = r.bounds; b = new Bounds(holder.InverseTransformPoint(b.center), b.size); if (b.size.magnitude > 3f) continue; if (!any) { cabin = b; any = true; } else cabin.Encapsulate(b); }
        var go = new GameObject("Cabin reflection probe"); go.transform.SetParent(holder, false);
        go.transform.localPosition = any ? cabin.center : new Vector3(0f, .1f, -.2f);
        var probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution = 64; probe.hdr = true; probe.boxProjection = true; probe.importance = 10;
        probe.size = any ? Vector3.Min(cabin.size, new Vector3(1.6f, 1.2f, 2.6f)) : new Vector3(1.5f, 1.1f, 2.4f);
        probe.center = Vector3.zero; probe.nearClipPlane = .02f; probe.farClipPlane = 60f; probe.shadowDistance = 0f;
        probe.RenderProbe();
        foreach (var r in parts) r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
    }
}
