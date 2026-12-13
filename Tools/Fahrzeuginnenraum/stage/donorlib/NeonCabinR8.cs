using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Audi R8 V10 GT: the whole cabin is one mesh painted from a 512 px atlas - plain dark grey with
// switch symbols. Reference (real R8 GT): black Alcantara on seats, wheel, door cards and lower
// dash, black leather on the dash top, satin aluminium on spokes/vents/handles, carpet on the floor.
// Triangles whose atlas area is plain (no symbol, logo or stitching print) are re-skinned by where
// they sit in the car; everything printed keeps the atlas. Then baked vertex occlusion and a cabin
// reflection probe. -neon-r8-off disables it.
public sealed class NeonCabinR8 : MonoBehaviour
{
    public const string Id = "audi_r8_v10_gt";
    // Same CSR2-origin build (one cabin mesh on a 512 px atlas): Porsche 911 GT2 RS (991.2), whose real
    // cabin is black leather/Race-Tex with carbon trim (24.11.2026). -neon-gt2-off disables it there.
    public const string Gt2 = "porsche_911_gt2_rs";
    public static bool Handles(string id) => (id == Id && !off) || (id == Gt2 && !offGt2);
    public static string Status = "";
    static bool off, offGt2;
    PrototypeCarController car; float nextCheck; bool busy;

    void Awake() { var a = Environment.GetCommandLineArgs(); off = Array.IndexOf(a, "-neon-r8-off") >= 0; offGt2 = Array.IndexOf(a, "-neon-gt2-off") >= 0; }

    void LateUpdate()
    {
        if (busy || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .5f;
        if (!NeonCabinOverhaul.SurfacesReady) return;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        if (car == null) return;
        var sel = car.GetComponent<VillaVehicleSelection>();
        string id = sel != null ? sel.ActiveVehicleId : null;
        if (!Handles(id)) return;
        var holder = car.transform.Find("Selected car - " + id);
        if (holder == null || holder.Find(id + " cabin upgrade") != null) return;
        int lit = 0; foreach (var r in holder.GetComponentsInChildren<Renderer>(false)) if (r.lightProbeUsage == LightProbeUsage.CustomProvided) lit++;
        if (lit < 3) return;
        Upgrade(holder, id);
    }

    async void Upgrade(Transform holder, string id)
    {
        busy = true;
        try
        {
            new GameObject(id + " cabin upgrade").transform.SetParent(holder, false);
            bool gt2 = id == Gt2;
            var follow = FindAnyObjectByType<PrototypeFollowCamera>();
            Vector3 eye = follow != null ? follow.DriverEyeLocal : new Vector3(-.36f, .24f, -.18f);
            var targets = new List<Renderer>(); var occluders = new List<Renderer>(); var counts = new Dictionary<string, int>();
            Color32[] atlas = null; int aw = 0, ah = 0; int changed = 0;
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer) || !r.enabled) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var mats = r.sharedMaterials;
                bool opaque = true; foreach (var m in mats) if (m == null || m.renderQueue >= 2500) opaque = false;
                if (opaque) occluders.Add(r);
                if (!opaque || mats.Length != 1) continue;
                var src = mats[0]; string mn = src.name;
                if (src.shader == null || !src.shader.name.StartsWith("Shader Graphs/glTF-pbrMetallicRoughness", StringComparison.Ordinal)) continue;
                bool interior = gt2 ? mn == "interior" : mn.IndexOf("InteriorC_Material", StringComparison.Ordinal) >= 0;
                bool tiling = !gt2 && mn.IndexOf("InteriorTilling", StringComparison.Ordinal) >= 0;
                // GT2 RS cabin carbon (dash trim, wheel): 128 px weave scaled far too large -> real weave size.
                bool carbon = gt2 && mn == "carbon" && r.lightProbeUsage == LightProbeUsage.CustomProvided;
                if (!interior && !tiling && !carbon) continue;
                if (interior && atlas == null) atlas = Pixels(src, out aw, out ah);
                bool wheel = r.name.IndexOf("steering wheel", StringComparison.OrdinalIgnoreCase) >= 0;
                if (Rebuild(r, mf, holder, src, interior ? atlas : null, aw, ah, eye, wheel, counts, carbon ? "Carbon" : "Glattleder")) changed++;
                else { var copy = Instantiate(mf.sharedMesh); copy.name = mf.sharedMesh.name + " Kabine"; mf.sharedMesh = copy; }
                targets.Add(r);
            }
            AddProbe(holder, targets);
            string list = ""; foreach (var kv in counts) list += kv.Key + " " + kv.Value + ", ";
            Status = changed + " Teile, Dreiecke: " + list.TrimEnd(',', ' ') + "; Atlas " + aw + "x" + ah;
            Debug.Log(id + " cabin upgrade " + Status);
            await NeonCabinAoBake.Bake(holder, occluders, targets);
            Status += "; AO " + NeonCabinAoBake.Status;
            Debug.Log(id + " cabin upgrade AO " + NeonCabinAoBake.Status);
        }
        catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); }
        finally { busy = false; }
    }

    // Plain atlas area under a triangle: 7 samples all close to one grey value. Returns its level (0-255) or -1.
    static int Plain(Color32[] px, int w, int h, Vector2 a, Vector2 b, Vector2 c)
    {
        int lo = 255, hi = 0, sum = 0;
        for (int k = 0; k < 7; k++)
        {
            Vector2 p = k == 0 ? (a + b + c) / 3f : k == 1 ? a : k == 2 ? b : k == 3 ? c : k == 4 ? (a + b) / 2f : k == 5 ? (b + c) / 2f : (a + c) / 2f;
            int x = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(p.x, 1f) * w), 0, w - 1), y = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(p.y, 1f) * h), 0, h - 1);
            Color32 q = px[y * w + x];
            int mx = Mathf.Max(q.r, Mathf.Max(q.g, q.b)), mn = Mathf.Min(q.r, Mathf.Min(q.g, q.b));
            if (mx - mn > 16) return -1;                       // coloured (red details)
            lo = Mathf.Min(lo, mx); hi = Mathf.Max(hi, mx); sum += mx;
        }
        if (hi < 75) return sum / 7;                            // dark throughout (also dark-on-dark prints)
        return hi - lo > 14 ? -1 : sum / 7;
    }

    // One covering for all dark surfaces: splitting them by position cut jagged borders through
    // continuous panels (first test). The R8 GT cabin is largely Alcantara anyway.
    static string Place(Vector3 p, Vector3 n, Vector3 eye, bool wheel) => "Alcantara";

    bool Rebuild(Renderer r, MeshFilter mf, Transform holder, Material srcMat, Color32[] atlas, int aw, int ah, Vector3 eye, bool wheel, Dictionary<string, int> counts, string wholeKind)
    {
        var src = mf.sharedMesh; var v = src.vertices; var nrm = src.normals; var uv = src.uv; var tri = src.triangles;
        if (uv == null || uv.Length != v.Length) return false;
        bool hasN = nrm != null && nrm.Length == v.Length; Transform t = r.transform;
        var groups = new Dictionary<string, List<int>>(); var order = new List<string>();
        List<int> G(string key) { if (!groups.TryGetValue(key, out var l)) { l = new List<int>(); groups[key] = l; order.Add(key); } return l; }
        bool any = false;
        for (int k = 0; k + 2 < tri.Length; k += 3)
        {
            string kind = null;
            Vector3 p = holder.InverseTransformPoint(t.TransformPoint((v[tri[k]] + v[tri[k + 1]] + v[tri[k + 2]]) / 3f));
            Vector3 n = hasN ? holder.InverseTransformDirection(t.TransformDirection(nrm[tri[k]])) : Vector3.up;
            if (atlas == null) kind = wholeKind;                       // tiled leather mesh / cabin carbon
            else
            {
                int level = Plain(atlas, aw, ah, uv[tri[k]], uv[tri[k + 1]], uv[tri[k + 2]]);
                if (level >= 0 && level < 70) kind = Place(p, n, eye, wheel);
                else if (level >= 95) kind = level > 170 ? "Chrom satiniert" : "Alu gebuerstet";
            }
            if (kind != null && NeonCabinOverhaul.SurfaceMaterial(kind, srcMat) == null) kind = null;
            if (kind != null) { any = true; counts[kind] = counts.TryGetValue(kind, out int c0) ? c0 + 1 : 1; }
            var g = G(kind ?? "orig"); g.Add(tri[k]); g.Add(tri[k + 1]); g.Add(tri[k + 2]);
        }
        if (!any) return false;
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>(); var subs = new List<List<int>>(); var mats = new List<Material>();
        foreach (string key in order)
        {
            bool skin = key != "orig"; float tiles = skin ? NeonCabinOverhaul.Tiles(key) : 0f;
            var idx = new List<int>(groups[key].Count);
            foreach (int i in groups[key])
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
            subs.Add(idx); mats.Add(skin ? NeonCabinOverhaul.SurfaceMaterial(key, srcMat) : srcMat);
        }
        var mesh = new Mesh { name = src.name + " Kabine" };
        if (nv.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(nv); mesh.SetNormals(nn); mesh.SetUVs(0, nu);
        mesh.subMeshCount = subs.Count;
        for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        mf.sharedMesh = mesh; r.sharedMaterials = mats.ToArray();
        return true;
    }

    // Atlas pixels via the GPU (the imported texture is not CPU-readable).
    static Color32[] Pixels(Material m, out int w, out int h)
    {
        w = h = 0;
        Texture tex = m.HasProperty("baseColorTexture") ? m.GetTexture("baseColorTexture") : m.mainTexture;
        if (tex == null) return null;
        w = tex.width; h = tex.height;
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var prev = RenderTexture.active; Graphics.Blit(tex, rt); RenderTexture.active = rt;
        var t2 = new Texture2D(w, h, TextureFormat.RGBA32, false, false); t2.ReadPixels(new Rect(0, 0, w, h), 0, 0); t2.Apply(false);
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        var px = t2.GetPixels32(); Destroy(t2); return px;
    }

    static void AddProbe(Transform holder, List<Renderer> parts)
    {
        if (holder.Find("Cabin reflection probe") != null) return;
        var go = new GameObject("Cabin reflection probe"); go.transform.SetParent(holder, false);
        go.transform.localPosition = new Vector3(0f, .15f, -.2f);
        var probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution = 64; probe.hdr = true; probe.boxProjection = true; probe.importance = 10;
        probe.size = new Vector3(1.5f, 1.1f, 2.4f); probe.center = Vector3.zero;
        probe.nearClipPlane = .02f; probe.farClipPlane = 60f; probe.shadowDistance = 0f;
        probe.RenderProbe();
        foreach (var r in parts) r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
    }
}
