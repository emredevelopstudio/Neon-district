using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Mercedes-AMG C63 S Coupe: upgrade of the ORIGINAL cabin (the 2019 AMG look stays: AMG wheel with
// the red 12 o'clock mark, widescreen cluster, silver trims, red seats). A donor cabin was tried and
// rejected by the owner (older wheel and cluster, darker, and 10 ms per frame more); its source is kept
// in Tools/Fahrzeuginnenraum/spender/c63-spender-versuch.
//  - The shared details atlas is a colour palette: every triangle is classified by its swatch and
//    black/grey/red/silver areas get real-scale leather, plastic, chrome and alu surfaces
//    (NeonCabinOverhaul surfaces, box-projected UVs). Small coloured swatches keep the atlas.
//  - Cluster and centre display triangles (interior atlas, live needles by C63DashboardVisuals)
//    are drawn unlit: they glow like real displays.
//  - Ambient occlusion baked per vertex against the whole car (NeonCabinAoBake).
// Meshes are copied per car, nothing shared is changed. -neon-c63-off disables it (comparison shots).
public sealed class NeonCabinC63 : MonoBehaviour
{
    public const string Id = "c63_coupe";
    public static string Status = "";
    static bool off;
    PrototypeCarController car; float nextCheck; Transform holder; bool busy;

    void Awake() { off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-c63-off") >= 0; }

    void LateUpdate()
    {
        if (off || busy || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .5f;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        if (car == null) return;
        var sel = car.GetComponent<VillaVehicleSelection>();
        if (sel == null || sel.ActiveVehicleId != Id) return;
        var h = car.transform.Find("Selected car - " + Id);
        if (h == null || h.Find(Id + " cabin upgrade") != null) return;
        if (!NeonCabinOverhaul.SurfacesReady) return;
        holder = h; Upgrade();
    }

    // Swatch -> surface (sRGB palette values of c63MAT_Details_MAT1).
    static string Kind(Color32 c)
    {
        int r = c.r, g = c.g, b = c.b, mx = Mathf.Max(r, Mathf.Max(g, b)), mn = Mathf.Min(r, Mathf.Min(g, b));
        bool grey = mx - mn < 14;
        if (grey && mx < 48) return "Nappa";                    // 212121
        if (grey && mx < 80) return "Kunststoff matt";          // 424342, 363536
        if (grey && mx >= 190) return "Chrom satiniert";        // c8c8c8 silver trims, wheel spokes, vent rings
        if (grey && mx >= 110) return "Alu gebuerstet";          // a5a6a5, a2a3a2, 8c8b8c, 7b7d7b
        if (r > 150 && g < 110 && b < 100) return "Nappa rot";  // b50000, f95947
        return null;                                             // blue / yellow / peach: lamps and symbols
    }

    async void Upgrade()
    {
        busy = true;
        try
        {
            Transform pivot = null; Component dash = null;
            foreach (var t in holder.GetComponentsInChildren<Transform>(true)) if (t.name == "C63 steering wheel pivot") { pivot = t; break; }
            var dashType = Type.GetType("C63DashboardVisuals, Assembly-CSharp");
            if (dashType != null) dash = holder.GetComponentInChildren(dashType, true);
            if (pivot == null || dash == null) { Status = "C63-Skripte noch nicht bereit"; return; }

            var marker = new GameObject(Id + " cabin upgrade").transform; marker.SetParent(holder, false);
            var targets = new List<Renderer>(); var occluders = new List<Renderer>();
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer) || !r.enabled) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                bool opaque = true; foreach (var m in r.sharedMaterials) if (m == null || m.renderQueue >= 2500) opaque = false;
                if (opaque) occluders.Add(r);
                if (r.transform.IsChildOf(pivot) || OriginalCabin(r)) targets.Add(r);
            }
            Material palette = null, screenSrc = null;
            foreach (var r in targets) foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                if (palette == null && m.name.IndexOf("Details_MAT1", StringComparison.Ordinal) >= 0) palette = m;
                if (screenSrc == null && m.name == "C63 dynamic dashboard") screenSrc = m;
            }
            var pal = Pixels(palette, out int pw, out int ph);
            Material screen = null;
            if (screenSrc != null)
            {
                var unlit = Shader.Find("Universal Render Pipeline/Unlit");
                Texture atlas = screenSrc.HasProperty("baseColorTexture") ? screenSrc.GetTexture("baseColorTexture") : null;
                if (atlas == null) atlas = screenSrc.mainTexture;
                if (unlit != null && atlas != null)
                {
                    screen = new Material(unlit) { name = "C63 Anzeigen beleuchtet" };
                    screen.SetTexture("_BaseMap", atlas); screen.mainTexture = atlas; screen.SetColor("_BaseColor", new Color(.86f, .86f, .86f, 1f));
                }
            }
            int changed = 0, tris = 0, lit = 0; var counts = new Dictionary<string, int>();
            foreach (var r in targets)
                if (Rebuild(r, pal, pw, ph, screen, counts, out int t, out int litHere)) { changed++; tris += t; lit += litHere; }
            AddProbe(targets);
            string list = ""; foreach (var kv in counts) list += kv.Key + " " + kv.Value + ", ";
            Status = changed + "/" + targets.Count + " Teile, " + tris + " Dreiecke (" + list.TrimEnd(',', ' ') + "), Anzeigen " + lit + " Dreiecke, Palette " + pw + "x" + ph;
            Debug.Log("C63 cabin upgrade " + Status);
            await NeonCabinAoBake.Bake(holder, occluders, targets);
            Status += "; AO " + NeonCabinAoBake.Status;
            Debug.Log("C63 cabin upgrade AO " + NeonCabinAoBake.Status);
        }
        catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); }
        finally { busy = false; }
    }

    // The original cabin: interior atlas, palette atlas inside the cabin box, carbon console, vent grid.
    bool OriginalCabin(Renderer r)
    {
        string n = r.name;
        if (n.IndexOf("FrontKit", StringComparison.Ordinal) >= 0 || n.IndexOf("RearKit", StringComparison.Ordinal) >= 0 || n.IndexOf("Hood", StringComparison.Ordinal) >= 0) return false;
        bool cabinMat = false;
        foreach (var m in r.sharedMaterials)
        {
            if (m == null) continue;
            string mn = m.name;
            if (mn.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0 || mn.IndexOf("light", StringComparison.OrdinalIgnoreCase) >= 0 || mn.IndexOf("Base_004", StringComparison.Ordinal) >= 0) return false;
            if (mn.IndexOf("C63 dynamic dashboard", StringComparison.Ordinal) >= 0 || mn.IndexOf("Details_INT", StringComparison.Ordinal) >= 0 ||
                mn.IndexOf("Details_MAT1", StringComparison.Ordinal) >= 0 || mn.IndexOf("Carbon1", StringComparison.Ordinal) >= 0 || mn.IndexOf("Grid04", StringComparison.Ordinal) >= 0) cabinMat = true;
        }
        if (!cabinMat) return false;
        var b = Box(r, holder);
        return Mathf.Abs(b.center.x) + b.extents.x < .80f && b.size.z < 2.8f && b.center.z > -1.4f && b.center.z < 1.05f && b.center.y < .7f;
    }

    // Unwelded rebuild: re-skinned triangles get their own vertices with box UVs; the rest keeps its atlas UVs.
    bool Rebuild(Renderer r, Color32[] pal, int pw, int ph, Material screen, Dictionary<string, int> counts, out int triCount, out int litTris)
    {
        triCount = 0; litTris = 0;
        var mf = r.GetComponent<MeshFilter>(); var src = mf.sharedMesh; var mats = r.sharedMaterials;
        var v = src.vertices; var nrm = src.normals; var uv = src.uv;
        if (uv == null || uv.Length != v.Length) return false;
        bool hasN = nrm != null && nrm.Length == v.Length;
        var groups = new List<KeyValuePair<string, List<int>>>(); var slotOf = new Dictionary<string, int>(); var slotMat = new List<Material>();
        int Slot(string key, Material m)
        {
            if (!slotOf.TryGetValue(key, out int i)) { i = groups.Count; slotOf[key] = i; groups.Add(new KeyValuePair<string, List<int>>(key, new List<int>())); slotMat.Add(m); }
            return i;
        }
        bool any = false;
        for (int s = 0; s < src.subMeshCount && s < mats.Length; s++)
        {
            var m = mats[s]; var tri = src.GetTriangles(s);
            bool isPalette = m != null && m.name.IndexOf("Details_MAT1", StringComparison.Ordinal) >= 0 && pal != null;
            bool isInterior = m != null && m.name == "C63 dynamic dashboard" && screen != null;
            bool isCarbon = m != null && m.name.IndexOf("Carbon1", StringComparison.Ordinal) >= 0;
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                string kind = null;
                Vector2 c = (uv[tri[k]] + uv[tri[k + 1]] + uv[tri[k + 2]]) / 3f;
                if (isPalette)
                {
                    int x = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(c.x, 1f) * pw), 0, pw - 1), y = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(c.y, 1f) * ph), 0, ph - 1);
                    kind = Kind(pal[y * pw + x]);
                }
                else if (isCarbon) kind = "Carbon";
                else if (isInterior && Display(c)) kind = "#Anzeige";
                int slot;
                if (kind == null) slot = Slot("orig" + s, m);
                else if (kind == "#Anzeige") { slot = Slot(kind, screen); litTris++; any = true; }
                else
                {
                    var sm = NeonCabinOverhaul.SurfaceMaterial(kind, m);
                    if (sm == null) slot = Slot("orig" + s, m); else { slot = Slot(kind, sm); any = true; counts[kind] = counts.TryGetValue(kind, out int n0) ? n0 + 1 : 1; }
                }
                groups[slot].Value.Add(tri[k]); groups[slot].Value.Add(tri[k + 1]); groups[slot].Value.Add(tri[k + 2]);
            }
        }
        if (!any) return false;
        // New mesh with one vertex per triangle corner.
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>();
        var subs = new List<List<int>>();
        Transform t = r.transform;
        foreach (var g in groups)
        {
            bool skin = !g.Key.StartsWith("orig", StringComparison.Ordinal) && g.Key != "#Anzeige";
            float tiles = skin ? NeonCabinOverhaul.Tiles(g.Key) : 0f;
            var idx = new List<int>(g.Value.Count);
            foreach (int i in g.Value)
            {
                idx.Add(nv.Count); nv.Add(v[i]); nn.Add(hasN ? nrm[i] : Vector3.up);
                if (skin)
                {
                    Vector3 p = holder.InverseTransformPoint(t.TransformPoint(v[i]));
                    Vector3 d = hasN ? holder.InverseTransformDirection(t.TransformDirection(nrm[i])) : Vector3.up;
                    nu.Add(NeonCabinOverhaul.BoxProject(p, d, tiles));
                }
                else nu.Add(uv[i]);
            }
            subs.Add(idx); triCount += idx.Count / 3;
        }
        var mesh = new Mesh { name = src.name + " aufgewertet" };
        if (nv.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(nv); mesh.SetNormals(nn); mesh.SetUVs(0, nu);
        mesh.subMeshCount = subs.Count;
        for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        mf.sharedMesh = mesh; r.sharedMaterials = slotMat.ToArray();
        r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
        return true;
    }

    // Interior atlas (512 px, image rows top-down): cluster x 0-372 / y 362-512, centre display x 92-306 / y 262-366.
    static bool Display(Vector2 uv)
    {
        float x = Mathf.Repeat(uv.x, 1f) * 512f, y = (1f - Mathf.Repeat(uv.y, 1f)) * 512f;
        return (x < 372f && y > 362f) || (x > 92f && x < 306f && y > 262f && y < 366f);
    }

    // Palette pixels via the GPU (the imported texture is not CPU-readable).
    static Color32[] Pixels(Material m, out int w, out int h)
    {
        w = h = 0; if (m == null) return null;
        Texture tex = m.HasProperty("baseColorTexture") ? m.GetTexture("baseColorTexture") : m.mainTexture;
        if (tex == null) return null;
        w = tex.width; h = tex.height;
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var prev = RenderTexture.active; Graphics.Blit(tex, rt); RenderTexture.active = rt;
        var t2 = new Texture2D(w, h, TextureFormat.RGBA32, false, false); t2.ReadPixels(new Rect(0, 0, w, h), 0, 0); t2.Apply(false);
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        var px = t2.GetPixels32(); Destroy(t2); return px;
    }

    void AddProbe(List<Renderer> parts)
    {
        if (holder.Find("Cabin reflection probe") != null) return;
        Bounds cabin = new Bounds(); bool any = false;
        foreach (var r in parts) { var b = Box(r, holder); if (b.size.magnitude > 3f) continue; if (!any) { cabin = b; any = true; } else cabin.Encapsulate(b); }
        var go = new GameObject("Cabin reflection probe"); go.transform.SetParent(holder, false);
        go.transform.localPosition = any ? cabin.center : new Vector3(0f, .1f, -.2f);
        var probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution = 64; probe.hdr = true; probe.boxProjection = true; probe.importance = 10;
        probe.size = any ? Vector3.Min(cabin.size, new Vector3(1.6f, 1.2f, 2.6f)) : new Vector3(1.5f, 1.1f, 2.4f);
        probe.center = Vector3.zero; probe.nearClipPlane = .02f; probe.farClipPlane = 60f; probe.shadowDistance = 0f;
        probe.RenderProbe();
    }

    static Bounds Box(Renderer r, Transform space)
    {
        Bounds lb = r.localBounds; var t = r.transform; Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int k = 0; k < 8; k++)
        {
            Vector3 q = lb.center + Vector3.Scale(lb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
            q = space.InverseTransformPoint(t.TransformPoint(q)); min = Vector3.Min(min, q); max = Vector3.Max(max, q);
        }
        var b = new Bounds(); b.SetMinMax(min, max); return b;
    }
}
