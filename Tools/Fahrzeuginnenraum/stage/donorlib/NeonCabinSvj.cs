using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Lamborghini Aventador SVJ cabin (owner 27.11.2026: "Innenraum nicht schoen - hochwertig und realistisch").
// Photo + material-ID test of the model: the dash top and the upper door trims are part of the body paint meshes
// (SKIN_00/SKIN_01 on chassis_ok / door_*_ok, glossy black "SVJ finish"), the floor carpet is white, the console
// surround 90 % white, and the large Alcantara / trim meshes were not recognised as cabin (no cabin light, no
// surfaces). Real SVJ (reference photos): black Alcantara dash, doors, wheel and seats, matte carbon console and
// door trims, dark carpet with the grey Y mats, satin dark metal accents.
// This component prepares the parts before the cabin scan; NeonCabinNamed then gives them the real surfaces
// (rules "lamborghini_svj") and the baked occlusion.
//  1. Paint triangles inside the cabin (inside the cabin box, facing the driver's or passenger's eye, on the inner
//     side of the windscreen) move into own renderers with the model's Alcantara material.
//  2. Cabin materials of meshes inside the cabin get a cabin-named copy, so the cabin scan takes them.
// -neon-svj-off disables it.
public sealed class NeonCabinSvj : MonoBehaviour
{
    public const string Id = "lamborghini_svj";
    public static string Status = "";
    static readonly bool Off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-svj-off") >= 0;
    static readonly string[] CabinMats = { "clotch_int", "trim_int", "leather", "carbon_int", "carbon_inside_door_panels", "carbon_front", "carpet", "grey_env_int", "plastic_int", "metal_shifters", "grills_int" };
    static readonly Vector3 EyeDriver = new Vector3(-.40f, .25f, -.07f), EyePassenger = new Vector3(.40f, .25f, -.07f);
    public static float BoxX = .80f, BoxYMin = -.45f, BoxYMax = .40f, BoxZMin = -.85f, BoxZMax = 1.45f;
    PrototypeCarController car; VillaVehicleSelection sel; Transform done; float next;
    static Transform prepared; static float preparedAt; static readonly List<Renderer> added = new List<Renderer>();
    // NeonCabinNamed waits for this: preparation done and the cabin scan has taken the new parts (or 3 s passed).
    public static bool Ready(Transform holder)
    {
        if (Off) return true;
        if (prepared != holder) return false;
        if (Time.unscaledTime - preparedAt > 3f) return true;
        foreach (var r in added) if (r != null && r.lightProbeUsage != UnityEngine.Rendering.LightProbeUsage.CustomProvided) return false;
        return true;
    }

    void LateUpdate()
    {
        if (Off || Time.unscaledTime < next) return;
        next = Time.unscaledTime + .1f;
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; sel = car.GetComponent<VillaVehicleSelection>(); }
        if (sel == null || sel.ActiveVehicleId != Id) { done = null; return; }
        var h = car.transform.Find("Selected car - " + Id);
        if (h == null || h == done) return;
        done = h;
        try { Prepare(h); } catch (Exception e) { Status = "Fehler: " + e.Message; Debug.LogException(e); }
        try { BuildPods(h); } catch (Exception e) { PodStatus = "Fehler: " + e.Message; Debug.LogException(e); }
    }

    void Prepare(Transform h)
    {
        if (h.Find(Id + " cabin upgrade") != null) Debug.LogWarning("SVJ cabin: the cabin upgrade ran before the preparation");
        var w2c = car.transform.worldToLocalMatrix;
        // windscreen plane (inner side = side of the driver's eye)
        bool plane = false; Vector3 pc = Vector3.zero, pn = Vector3.up;
        Material alcantara = null;
        var all = h.GetComponentsInChildren<MeshRenderer>(true);
        foreach (var r in all)
        {
            foreach (var m in r.sharedMaterials) if (m != null && alcantara == null && m.name.StartsWith("clotch_int", StringComparison.Ordinal)) alcantara = m;
            if (plane || r.name != "windscreen_ok") continue;
            var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            var M = w2c * r.transform.localToWorldMatrix; Vector3 l = Vector3.one * 99f, rr = -l, t = -l;
            foreach (var v0 in mf.sharedMesh.vertices) { var v = M.MultiplyPoint3x4(v0); if (v.x < l.x) l = v; if (v.x > rr.x) rr = v; if (v.y > t.y) t = v; pc += v; }
            pc /= mf.sharedMesh.vertexCount; pn = Vector3.Cross(rr - l, t - l).normalized;
            if (Vector3.Dot(EyeDriver - pc, pn) < 0f) pn = -pn;
            plane = pn.sqrMagnitude > .5f;
        }
        int moved = 0, parts = 0, renamed = 0, hidden = 0; var sb = new System.Text.StringBuilder(); added.Clear();
        // Sight test (first photo test: an upward facing paint patch behind the door, outside, was taken): a paint
        // triangle is cabin only if one of the eyes sees it directly - not through glass and not through the body.
        // Occluders: glass + body paint, baked to world space on loose objects (the car's rigidbody must not adopt
        // non-convex mesh colliders), double sided.
        var occ = new List<MeshCollider>(); bool backfaces = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
        Vector3[] eyes = { car.transform.TransformPoint(EyeDriver), car.transform.TransformPoint(EyePassenger) };
        try
        {
        foreach (var r in all)
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            bool use = false;
            foreach (var m in r.sharedMaterials) if (m != null && (m.renderQueue >= 2500 || m.name.StartsWith("SKIN_0", StringComparison.Ordinal) || m.name.StartsWith("carbon (SVJ", StringComparison.Ordinal) || m.name.StartsWith("extcarbonao", StringComparison.Ordinal))) use = true;
            if (!use || r.bounds.size.magnitude < .12f) continue;
            var src = mf.sharedMesh; var M = r.transform.localToWorldMatrix; var v = src.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = M.MultiplyPoint3x4(v[i]);
            var t = new List<int>();
            for (int s2 = 0; s2 < src.subMeshCount; s2++) { var tr = src.GetTriangles(s2); for (int k = 0; k + 2 < tr.Length; k += 3) { t.Add(tr[k]); t.Add(tr[k + 1]); t.Add(tr[k + 2]); t.Add(tr[k]); t.Add(tr[k + 2]); t.Add(tr[k + 1]); } }
            var om = new Mesh { name = "SVJ Sichttest", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; om.vertices = v; om.SetTriangles(t, 0);
            var og = new GameObject("SVJ Sichttest " + r.name); og.hideFlags = HideFlags.HideAndDontSave;
            var mc = og.AddComponent<MeshCollider>(); mc.sharedMesh = om; occ.Add(mc);
        }
        Physics.SyncTransforms();
        bool Seen(Vector3 gc, Vector3 nc)
        {
            Vector3 target = car.transform.TransformPoint(gc + nc * .006f);
            foreach (var e in eyes)
            {
                Vector3 d = target - e; float dist = d.magnitude; if (dist < .05f) return true;
                var ray = new Ray(e, d / dist); bool hit = false;
                foreach (var c in occ) if (c.Raycast(ray, out _, dist - .004f)) { hit = true; break; }
                if (!hit) return true;
            }
            return false;
        }
        // 1. paint triangles inside the cabin
        if (alcantara != null)
        {
            var cabinPaint = new Material(alcantara) { name = "clotch_int SVJ dash alcantara interior" };
            foreach (var r in all)
            {
                string n = r.name;
                if (!n.StartsWith("chassis_ok", StringComparison.Ordinal) && !n.StartsWith("door_lf_ok", StringComparison.Ordinal) && !n.StartsWith("door_rf_ok", StringComparison.Ordinal)) continue;
                var mats = r.sharedMaterials; var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mesh = mf.sharedMesh;
                if (!mesh.isReadable) { sb.Append(" [nicht lesbar " + n + "]"); continue; }
                var M = w2c * r.transform.localToWorldMatrix; var verts = mesh.vertices; var norms = mesh.normals; bool hasN = norms != null && norms.Length == verts.Length;
                Mesh copy = null; var cabinTris = new List<int>();
                for (int s = 0; s < mats.Length && s < mesh.subMeshCount; s++)
                {
                    if (mats[s] == null || !mats[s].name.StartsWith("SKIN_0", StringComparison.Ordinal)) continue;
                    var tris = mesh.GetTriangles(s); var keep = new List<int>(tris.Length); int before = cabinTris.Count;
                    for (int k = 0; k + 2 < tris.Length; k += 3)
                    {
                        Vector3 a = M.MultiplyPoint3x4(verts[tris[k]]), b = M.MultiplyPoint3x4(verts[tris[k + 1]]), c = M.MultiplyPoint3x4(verts[tris[k + 2]]), g = (a + b + c) / 3f;
                        Vector3 nn = hasN ? M.MultiplyVector(norms[tris[k]] + norms[tris[k + 1]] + norms[tris[k + 2]]).normalized : Vector3.Cross(b - a, c - a).normalized;
                        bool inside = Mathf.Abs(g.x) < BoxX && g.y > BoxYMin && g.y < BoxYMax && g.z > BoxZMin && g.z < BoxZMax
                            && (!plane || Vector3.Dot(g - pc, pn) > -.01f)
                            && (Vector3.Dot(nn, EyeDriver - g) > 0f || Vector3.Dot(nn, EyePassenger - g) > 0f);
                        // centre and the three corners (pulled 20 % in): seen through a shut line or a glass gap
                        // only in one point -> outside (second photo test: a small patch behind the door)
                        if (inside)
                        {
                            int seen = Seen(g, nn) ? 1 : 0;
                            if (seen == 1) { if (Seen(Vector3.Lerp(a, g, .2f), nn)) seen++; if (Seen(Vector3.Lerp(b, g, .2f), nn)) seen++; if (Seen(Vector3.Lerp(c, g, .2f), nn)) seen++; }
                            if (seen < 3) { inside = false; hidden++; }
                        }
                        if (inside) { cabinTris.Add(tris[k]); cabinTris.Add(tris[k + 1]); cabinTris.Add(tris[k + 2]); }
                        else { keep.Add(tris[k]); keep.Add(tris[k + 1]); keep.Add(tris[k + 2]); }
                    }
                    if (cabinTris.Count == before) continue;
                    if (copy == null) { copy = Instantiate(mesh); copy.name = mesh.name + " ohne Kabine"; }
                    copy.SetTriangles(keep, s);
                }
                if (copy == null) continue;
                mf.sharedMesh = copy;
                var cm = new Mesh { name = n + " Kabine SVJ", indexFormat = verts.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                cm.vertices = verts; if (hasN) cm.normals = norms; var uv = mesh.uv; if (uv != null && uv.Length == verts.Length) cm.uv = uv;
                var tg = mesh.tangents; if (tg != null && tg.Length == verts.Length) cm.tangents = tg;
                cm.SetTriangles(cabinTris, 0); cm.RecalculateBounds();
                var go = new GameObject("interior SVJ cabin " + n); go.transform.SetParent(r.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = cm; var nr = go.AddComponent<MeshRenderer>(); nr.sharedMaterial = cabinPaint;
                nr.shadowCastingMode = r.shadowCastingMode; nr.receiveShadows = r.receiveShadows; added.Add(nr);
                moved += cabinTris.Count / 3; parts++;
                sb.AppendFormat(" [{0}: {1} Dreiecke]", n, cabinTris.Count / 3);
            }
        }
        else sb.Append(" [kein Alcantara-Material im Modell]");
        sb.Append(" [verdeckt oder aussen: " + hidden + "]");
        }
        finally
        {
            Physics.queriesHitBackfaces = backfaces;
            foreach (var c in occ) if (c != null) { Destroy(c.sharedMesh); Destroy(c.gameObject); }
        }
        // Floor mats: the model's Y pattern decal is pure white on the dark carpet; the real SVJ's Y quilting is
        // tone-in-tone (dark grey on black).
        foreach (var r in all)
        {
            Vector3 c = car.transform.InverseTransformPoint(r.bounds.center);
            if (Mathf.Abs(c.x) > BoxX || c.y > -.38f || c.z < BoxZMin || c.z > BoxZMax) continue;
            var mats = r.sharedMaterials; bool any = false;
            for (int s = 0; s < mats.Length; s++)
            {
                var m = mats[s]; if (m == null || !m.name.StartsWith("decal_trim", StringComparison.Ordinal)) continue;
                var d = new Material(m) { name = m.name + " SVJ Matten" };
                if (d.HasProperty("baseColorFactor")) { var bc = d.GetColor("baseColorFactor"); d.SetColor("baseColorFactor", new Color(.16f, .16f, .17f, bc.a)); }
                mats[s] = d; any = true;
            }
            if (any) { r.sharedMaterials = mats; sb.Append(" [Matten " + r.name + "]"); }
        }
        // 2. cabin-named copies for cabin meshes the scan missed (big meshes fail its box test)
        var copies = new Dictionary<Material, Material>();
        foreach (var r in all)
        {
            var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
            Vector3 c = car.transform.InverseTransformPoint(r.bounds.center);
            if (Mathf.Abs(c.x) > BoxX || c.y < BoxYMin || c.y > BoxYMax || c.z < BoxZMin || c.z > BoxZMax) continue;
            var mats = r.sharedMaterials; bool any = false;
            for (int s = 0; s < mats.Length; s++)
            {
                var m = mats[s]; if (m == null || m.name.EndsWith(" interior", StringComparison.Ordinal)) continue;
                bool cabin = false; foreach (var p in CabinMats) if (m.name.StartsWith(p, StringComparison.Ordinal)) cabin = true;
                if (!cabin) continue;
                if (!copies.TryGetValue(m, out var cpy)) { cpy = new Material(m) { name = m.name + " interior" }; copies[m] = cpy; }
                mats[s] = cpy; any = true;
            }
            if (any) { r.sharedMaterials = mats; renamed++; added.Add(r); }
        }
        RequestRescan(); prepared = h; preparedAt = Time.unscaledTime;
        Status = "Lack im Innenraum: " + moved + " Dreiecke in " + parts + " Teilen" + sb + "; Innenraum-Material: " + renamed + " Teile; Scheibenebene " + (plane ? "ja" : "nein");
        Debug.Log("SVJ cabin: " + Status);
    }

    // Owner 27.11.2026: "Lenkrad fehlt Tasten", then "such das originale SVJ Lenkrad". The model's spokes are plain; the
    // real SVJ has a gloss-black block on each side of the airbag: left up / thumbwheel / down + MODE, right volume + /
    // thumbwheel / - + voice. The blocks are taken from a donor model ("Lamborghini Aventador with Interior" by BlackCube,
    // sketchfab.com/blackcube4, CC-BY-4.0): cut out, scaled by the rim radius ratio and laid onto our wheel offline
    // (Tools/Fahrzeuginnenraum/svj_lenkradtasten_spender.py). The data file holds the mesh in the glTF frame of
    // movsteer_0 (= movsteer_0_SUB4, right-handed) - here x is negated and the winding flipped like glTFast's import.
    // Parented to the spoke part so the blocks turn with the wheel. -neon-svj-pods-off.
    public static string PodStatus = "";
    static readonly bool PodsOff = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-svj-pods-off") >= 0;
    public static float PodRough = .32f;
    void BuildPods(Transform h)
    {
        if (PodsOff || h.Find(Id + " Lenkradtasten") != null) return;
        MeshRenderer spoke = null; Material gltf = null;
        foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.name == "movsteer_0_SUB4") spoke = r;
            foreach (var m in r.sharedMaterials)
                if (gltf == null && m != null && m.shader != null && m.shader.name.StartsWith("Shader Graphs/glTF-pbrMetallicRoughness", StringComparison.Ordinal) && m.HasProperty("baseColorTexture") && m.renderQueue < 2500) gltf = m;
        }
        var smf = spoke != null ? spoke.GetComponent<MeshFilter>() : null;
        if (spoke == null || smf == null || smf.sharedMesh == null || gltf == null) { PodStatus = "Lenkrad oder Material nicht gefunden"; return; }
        string dir = System.IO.Path.Combine(Application.streamingAssetsPath, "Fahrzeuginnenraum", "Bildschirme");
        string data = System.IO.Path.Combine(dir, "lamborghini_svj-lenkradtasten.txt"), png = System.IO.Path.Combine(dir, "lamborghini_svj-lenkradtasten.png");
        if (!System.IO.File.Exists(data) || !System.IO.File.Exists(png)) { PodStatus = "Tastendaten fehlen"; return; }
        new GameObject(Id + " Lenkradtasten").transform.SetParent(h, false);
        // handedness check on the spoke mesh itself: glTF bounds x -0.154..0.162, after glTFast's x flip -0.162..0.154
        var sbn = smf.sharedMesh.bounds; float sx = sbn.min.x + sbn.max.x < 0f ? -1f : 1f;
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, false) { name = "SVJ Lenkradtasten", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, filterMode = FilterMode.Trilinear };
        tex.LoadImage(System.IO.File.ReadAllBytes(png), false);
        var mat = new Material(gltf) { name = "SVJ Lenkradtasten interior" };
        mat.SetTexture("baseColorTexture", tex); if (mat.HasProperty("baseColorFactor")) mat.SetColor("baseColorFactor", Color.white);
        foreach (var p in new[] { "baseColorTexture" }) { mat.SetTextureScale(p, Vector2.one); mat.SetTextureOffset(p, Vector2.zero); }
        if (mat.HasProperty("metallicRoughnessTexture")) mat.SetTexture("metallicRoughnessTexture", Texture2D.whiteTexture);
        if (mat.HasProperty("normalTexture")) mat.SetTexture("normalTexture", null);
        if (mat.HasProperty("occlusionTexture")) mat.SetTexture("occlusionTexture", Texture2D.whiteTexture);
        if (mat.HasProperty("emissiveTexture")) mat.SetTexture("emissiveTexture", Texture2D.blackTexture);
        if (mat.HasProperty("emissiveFactor")) mat.SetColor("emissiveFactor", Color.black);
        if (mat.HasProperty("metallicFactor")) mat.SetFloat("metallicFactor", 0f);
        if (mat.HasProperty("roughnessFactor")) mat.SetFloat("roughnessFactor", PodRough);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new System.Text.StringBuilder(); int made = 0, tris = 0;
        List<Vector3> vs = null, ns = null; List<Vector2> uv = null; List<int> tri = null; string part = null;
        void Flush()
        {
            if (part == null || vs.Count == 0) return;
            var mesh = new Mesh { name = "SVJ Lenkradtasten " + part };
            mesh.SetVertices(vs); mesh.SetNormals(ns); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds(); mesh.RecalculateTangents();
            var go = new GameObject("interior SVJ Lenkradtasten " + part); go.transform.SetParent(spoke.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var c = car.transform.InverseTransformPoint(mr.bounds.center);
            made++; tris += tri.Count / 3; sb.AppendFormat(inv, " [{0} {1} Dreiecke {2:F3}/{3:F3}/{4:F3}]", part, tri.Count / 3, c.x, c.y, c.z);
        }
        foreach (var line in System.IO.File.ReadAllLines(data))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var t = line.Split(' ');
            if (t[0] == "teil") { Flush(); part = t[1]; vs = new List<Vector3>(); ns = new List<Vector3>(); uv = new List<Vector2>(); tri = new List<int>(); }
            else if (t[0] == "v")
            {
                float F(int i) => float.Parse(t[i], inv);
                vs.Add(new Vector3(sx * F(1), F(2), F(3))); ns.Add(new Vector3(sx * F(4), F(5), F(6))); uv.Add(new Vector2(F(7), 1f - F(8)));
            }
            else if (t[0] == "f")
            {
                int i0 = int.Parse(t[1], inv), i1 = int.Parse(t[2], inv), i2 = int.Parse(t[3], inv);
                if (sx < 0f) { tri.Add(i0); tri.Add(i2); tri.Add(i1); } else { tri.Add(i0); tri.Add(i1); tri.Add(i2); }
            }
        }
        Flush();
        RequestRescan();
        PodStatus = made + " Tastenbloecke, " + tris + " Dreiecke (Spender BlackCube, x " + (sx < 0f ? "gespiegelt" : "direkt") + ")" + sb;
        Debug.Log("SVJ Lenkradtasten: " + PodStatus);
    }

    static void RequestRescan()
    {
        var type = Type.GetType("NeonCabinLighting, Assembly-CSharp");
        if (type == null) return;
        var field = type.GetField("signature", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var o in FindObjectsByType(type, FindObjectsSortMode.None)) if (field != null) field.SetValue(o, 0);
    }
}
