using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Baked ambient occlusion for GLB donor cabins. The glTF shader graph multiplies
// base colour by vertex colour, so per-vertex occlusion darkens footwells,
// seams, seat creases and the area under the dash without any new shader.
// Rays run against a copy of the whole donor car (body shell included, glass
// excluded so the windows stay open) in an isolated physics scene: the bake
// never touches the game's physics. Runs once per donor at load time.
public static class NeonCabinAoBake
{
    public static string Status = "";
    const int Rays = 40;
    const float Bias = .004f;
    // Reach .25 m: only local occluders (footwell, under the dash, seams,
    // seat creases); the closed cabin as a whole must not go grey.
    // Overrides for tuning shots: -neon-ao-dist, -neon-ao-gain, -neon-ao-floor.
    static float MaxDistance = .25f, Gain = 1.3f, Floor = .32f;
    static float Arg(string name, float fallback)
    {
        var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : fallback;
    }

    static readonly string[] Skip = { "glass", "light", "lamp", "signal", "tyre", "tire", "wheel_0", "caliper", "brake", "engine",
                                      "suspension", "exaust", "exhaust", "emblem", "display", "gauges", "needle", "symbols", "bildschirm", "body" };

    static bool Skipped(Renderer r)
    {
        foreach (var m in r.sharedMaterials)
        {
            if (m == null || m.renderQueue >= 2500) return true;
            string n = m.name.ToLowerInvariant();
            foreach (var s in Skip) if (n.Contains(s)) return true;
        }
        return false;
    }

    // Cosine-weighted hemisphere directions (Hammersley), z = up.
    static Vector3[] Directions()
    {
        var d = new Vector3[Rays];
        for (int i = 0; i < Rays; i++)
        {
            uint bits = (uint)i; bits = (bits << 16) | (bits >> 16);
            bits = ((bits & 0x55555555u) << 1) | ((bits & 0xAAAAAAAAu) >> 1);
            bits = ((bits & 0x33333333u) << 2) | ((bits & 0xCCCCCCCCu) >> 2);
            bits = ((bits & 0x0F0F0F0Fu) << 4) | ((bits & 0xF0F0F0F0u) >> 4);
            bits = ((bits & 0x00FF00FFu) << 8) | ((bits & 0xFF00FF00u) >> 8);
            float u = (i + .5f) / Rays, v = bits * 2.3283064e-10f;
            float r = Mathf.Sqrt(u), phi = 2f * Mathf.PI * v;
            d[i] = new Vector3(r * Mathf.Cos(phi), r * Mathf.Sin(phi), Mathf.Sqrt(Mathf.Max(0f, 1f - u)));
        }
        return d;
    }

    // proto: space of the bake. Without lists every renderer below it occludes and the
    // cabin-looking ones are baked (GLB donors); with lists (driven cars) exactly those.
    static int bakes;
    // cacheKey (GLB donors only): identity of the source file. A finished bake is stored on disk and later
    // starts apply the identical vertex colours instead of cooking colliders and casting ~6 million rays.
    public static async Task Bake(Transform proto, IList<Renderer> occluderList = null, ICollection<Renderer> targetList = null, string cacheKey = null)
    {
        var started = Time.realtimeSinceStartup;
        // Unique scene per bake: the car can be rebuilt (selected again) while an earlier bake still unloads its scene.
        string label = proto.name; int serial = ++bakes;
        MaxDistance = Arg("-neon-ao-dist", .25f); Gain = Arg("-neon-ao-gain", 1.3f); Floor = Arg("-neon-ao-floor", .32f);
        var scene = SceneManager.CreateScene("Cabin AO bake " + label + " " + serial, new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        var physics = scene.GetPhysicsScene();
        var temp = new List<GameObject>();
        var targets = new List<KeyValuePair<MeshFilter, Matrix4x4>>();
        var occluders = new List<KeyValuePair<MeshFilter, Matrix4x4>>();
        var used = new Dictionary<Mesh, int>();
        Matrix4x4 toProto = proto.worldToLocalMatrix;
        try
        {
            IEnumerable<Renderer> source = occluderList != null ? (IEnumerable<Renderer>)occluderList : proto.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var r in source)
            {
                if (!(r is MeshRenderer)) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                bool transparent = false; foreach (var m in r.sharedMaterials) if (m == null || m.renderQueue >= 2500) transparent = true;
                Matrix4x4 local = toProto * r.localToWorldMatrix;
                if (!transparent) occluders.Add(new KeyValuePair<MeshFilter, Matrix4x4>(mf, local));
                if (targetList != null ? !targetList.Contains(r) : Skipped(r)) continue;
                used[mf.sharedMesh] = used.TryGetValue(mf.sharedMesh, out int c) ? c + 1 : 1;
                targets.Add(new KeyValuePair<MeshFilter, Matrix4x4>(mf, local));
            }
            string cacheFile = cacheKey != null ? CacheFile(cacheKey, label, targets) : null;
            if (cacheFile != null && ApplyCached(cacheFile, targets, used, label, started)) return;
            foreach (var o in occluders)
            {
                Matrix4x4 local = o.Value;
                var go = new GameObject("ao " + o.Key.name);
                SceneManager.MoveGameObjectToScene(go, scene);
                go.transform.SetPositionAndRotation(local.GetColumn(3), local.rotation);
                go.transform.localScale = local.lossyScale;
                go.AddComponent<MeshCollider>().sharedMesh = o.Key.sharedMesh;
                temp.Add(go);
            }
            await Task.Yield();
            var dirs = Directions();
            int baked = 0, verts = 0; double occlusionSum = 0;
            var seen = new HashSet<Mesh>();
            var results = new Color32[targets.Count][]; int index = -1; bool complete = true;
            foreach (var t in targets)
            {
                var mf = t.Key; Matrix4x4 m = t.Value; index++;
                if (proto == null) { complete = false; break; }  // car rebuilt meanwhile: its parts are gone
                if (mf == null || mf.sharedMesh == null) { complete = false; continue; }
                Mesh mesh = mf.sharedMesh;
                if (!used.ContainsKey(mesh)) used[mesh] = 2;     // replaced by another system meanwhile: own copy
                // A mesh drawn at several places gets its own copy per place.
                if (used[mesh] > 1 || seen.Contains(mesh)) { mesh = UnityEngine.Object.Instantiate(mesh); mesh.name = mf.sharedMesh.name + " AO"; mf.sharedMesh = mesh; }
                seen.Add(mesh);
                var v = mesh.vertices; var n = mesh.normals;
                if (n == null || n.Length != v.Length) continue;
                // Chunks of 1024 vertices (41k rays) with a frame break whenever
                // a frame's share is used up: no hitch while the game runs.
                const int Chunk = 1024;
                var colors = new Color32[v.Length];
                var commands = new NativeArray<RaycastCommand>(Chunk * Rays, Allocator.Persistent);
                var hits = new NativeArray<RaycastHit>(Chunk * Rays, Allocator.Persistent);
                try
                {
                    var query = new QueryParameters(Physics.AllLayers, false, QueryTriggerInteraction.Ignore, false);
                    for (int first = 0; first < v.Length; first += Chunk)
                    {
                        int count = Mathf.Min(Chunk, v.Length - first);
                        float frameStart = Time.realtimeSinceStartup;
                        for (int j = 0; j < count; j++)
                        {
                            int i = first + j;
                            Vector3 p = m.MultiplyPoint3x4(v[i]);
                            Vector3 z = m.MultiplyVector(n[i]).normalized;
                            if (z.sqrMagnitude < .5f) z = Vector3.up;
                            Vector3 x = Vector3.Cross(Mathf.Abs(z.y) < .9f ? Vector3.up : Vector3.right, z).normalized, y = Vector3.Cross(z, x);
                            Vector3 o = p + z * Bias;
                            for (int k = 0; k < Rays; k++)
                            {
                                Vector3 d = dirs[k]; Vector3 w = x * d.x + y * d.y + z * d.z;
                                commands[j * Rays + k] = new RaycastCommand(physics, o, w, query, MaxDistance);
                            }
                        }
                        RaycastCommand.ScheduleBatch(commands.GetSubArray(0, count * Rays), hits.GetSubArray(0, count * Rays), 256, 1).Complete();
                        for (int j = 0; j < count; j++)
                        {
                            float occ = 0f;
                            for (int k = 0; k < Rays; k++)
                            {
                                var h = hits[j * Rays + k];
                                if (!(h.distance > 0f) && h.normal == Vector3.zero) continue;
                                float f = 1f - h.distance / MaxDistance; occ += f * f;
                            }
                            float ao = 1f - Mathf.Clamp01(occ / Rays * Gain);
                            occlusionSum += ao;
                            // Keep a floor: the cabin light is ambient only, full black
                            // creases would read as holes.
                            byte b = (byte)Mathf.RoundToInt(255f * Mathf.Lerp(Floor, 1f, Mathf.Pow(ao, 1.25f)));
                            colors[first + j] = new Color32(b, b, b, 255);
                        }
                        if (Time.realtimeSinceStartup - frameStart > .008f) { await Task.Yield(); if (mesh == null || mf == null) break; }
                    }
                    if (mesh == null || mf == null) { complete = false; continue; }
                    mesh.colors32 = colors; results[index] = colors;
                    baked++; verts += v.Length;
                }
                finally { commands.Dispose(); hits.Dispose(); }
            }
            Status = label + ": " + baked + " Meshes, " + verts + " Vertices, mittlere Verdeckung " + (verts > 0 ? (1 - occlusionSum / verts).ToString("F2") : "-") + ", " + (Time.realtimeSinceStartup - started).ToString("F1") + " s";
            Debug.Log("Cabin AO bake " + Status);
            if (cacheFile != null && complete) SaveCached(cacheFile, results, baked, verts, occlusionSum);
        }
        catch (Exception e) { Status = label + ": " + e.Message; Debug.LogException(e); }
        finally
        {
            foreach (var go in temp) UnityEngine.Object.Destroy(go);
            await Task.Yield();
            if (scene.IsValid()) SceneManager.UnloadSceneAsync(scene);
        }
    }

    // ---- disk cache (start time 13.12.2026) ----
    // Key: source identity, bake parameters, cache version and every target's mesh name and vertex count
    // in bake order. File: per target a flag and its Color32 values, then the totals for the status line.
    const int CacheVersion = 1; // raise whenever the bake's output changes
    static string CacheFile(string cacheKey, string label, List<KeyValuePair<MeshFilter, Matrix4x4>> targets)
    {
        try
        {
            var key = new System.Text.StringBuilder();
            key.Append(CacheVersion).Append('|').Append(cacheKey).Append('|').Append(label).Append('|').Append(Rays).Append('|')
               .Append(Bias.ToString("R")).Append('|').Append(MaxDistance.ToString("R")).Append('|').Append(Gain.ToString("R")).Append('|').Append(Floor.ToString("R"));
            foreach (var t in targets)
            {
                var mesh = t.Key != null ? t.Key.sharedMesh : null; if (mesh == null) return null;
                key.Append('|').Append(mesh.name).Append(':').Append(mesh.vertexCount);
            }
            ulong h = 14695981039346656037UL; foreach (char ch in key.ToString()) { h ^= ch; h *= 1099511628211UL; }
            string id = label.Split(' ')[0];
            foreach (char bad in Path.GetInvalidFileNameChars()) id = id.Replace(bad, '_');
            return Path.Combine(Application.persistentDataPath, "Cache", "Cockpit-AO", id + "-" + h.ToString("x16") + ".bin");
        }
        catch { return null; }
    }
    static bool ApplyCached(string file, List<KeyValuePair<MeshFilter, Matrix4x4>> targets, Dictionary<Mesh, int> used, string label, float started)
    {
        if (!File.Exists(file)) return false;
        var colors = new Color32[targets.Count][]; int baked, verts; double occlusionSum;
        try
        {
            using (var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(file))))
            {
                if (r.ReadInt32() != targets.Count) return false;
                for (int k = 0; k < targets.Count; k++)
                {
                    if (!r.ReadBoolean()) continue;
                    int n = r.ReadInt32(); if (n != targets[k].Key.sharedMesh.vertexCount) return false;
                    byte[] raw = r.ReadBytes(n * 4); if (raw.Length != n * 4) return false;
                    var c = new Color32[n]; for (int i = 0; i < n; i++) c[i] = new Color32(raw[i * 4], raw[i * 4 + 1], raw[i * 4 + 2], raw[i * 4 + 3]);
                    colors[k] = c;
                }
                baked = r.ReadInt32(); verts = r.ReadInt32(); occlusionSum = r.ReadDouble();
            }
        }
        catch (Exception e) { Debug.LogWarning("Cabin AO cache unreadable, baking again: " + e.Message); return false; }
        // Same per-place mesh copies as the bake loop, then the stored colours.
        var seen = new HashSet<Mesh>();
        for (int k = 0; k < targets.Count; k++)
        {
            var mf = targets[k].Key; Mesh mesh = mf.sharedMesh;
            if (!used.ContainsKey(mesh)) used[mesh] = 2;
            if (used[mesh] > 1 || seen.Contains(mesh)) { mesh = UnityEngine.Object.Instantiate(mesh); mesh.name = mf.sharedMesh.name + " AO"; mf.sharedMesh = mesh; }
            seen.Add(mesh);
            if (colors[k] != null) mesh.colors32 = colors[k];
        }
        Status = label + ": " + baked + " Meshes, " + verts + " Vertices, mittlere Verdeckung " + (verts > 0 ? (1 - occlusionSum / verts).ToString("F2") : "-") + ", " + (Time.realtimeSinceStartup - started).ToString("F1") + " s (Cache)";
        Debug.Log("Cabin AO bake " + Status);
        return true;
    }
    static void SaveCached(string file, Color32[][] results, int baked, int verts, double occlusionSum)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + ".tmp";
            using (var w = new BinaryWriter(File.Create(temp)))
            {
                w.Write(results.Length);
                foreach (var c in results)
                {
                    w.Write(c != null); if (c == null) continue;
                    w.Write(c.Length); var raw = new byte[c.Length * 4];
                    for (int i = 0; i < c.Length; i++) { raw[i * 4] = c[i].r; raw[i * 4 + 1] = c[i].g; raw[i * 4 + 2] = c[i].b; raw[i * 4 + 3] = c[i].a; }
                    w.Write(raw);
                }
                w.Write(baked); w.Write(verts); w.Write(occlusionSum);
            }
            if (File.Exists(file)) File.Delete(file);
            File.Move(temp, file);
        }
        catch (Exception e) { Debug.LogWarning("Cabin AO cache not written: " + e.Message); }
    }
}
