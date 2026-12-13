using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

// Street furniture at the town shop fronts from Poly Haven models (CC0, converted by
// Tools/Strassenbild20261201/gltf_props.py into StreamingAssets/NeonStreet/props): roller
// shutters on shops and hall doors, cafe tables with a chalkboard where a shop has a
// forecourt, wall lamps beside entrances (glowing from dusk, with a soft wash), security
// cameras at building corners and utility boxes at the facade base. Placed per 128 m cell
// on walls found by rays, merged per cell and material; URP Lit copies (with a normal map
// only when the game already uses that variant), no colliders.
internal static class NeonStreetProps
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-streetprops") < 0;
    internal static float Reach = 110f, LampLevel = 2.2f, LampWash = .16f;
    public static int Placed { get; private set; }
    public static bool Busy { get; private set; }

    const float CellSize = 128f;
    const int Door = 0, Window = 1, Cafe = 2, Chalkboard = 3, Lamp = 4, Camera = 5, Box = 6;
    static readonly string[] Files = { "rollershutter_door", "rollershutter_window_01", "outdoor_table_chair_set_01", "standing_chalkboard_01", "industrial_wall_lamp", "security_camera_01", "utility_box_01" };
    sealed class Part { public Vector3[] v, n; public Vector4[] t; public Vector2[] uv; public int[] i; public int material; }
    sealed class Model { public Part[] parts; public Material[] materials; public Bounds bounds; }
    static Model[] models;
    struct Batch { public Mesh mesh; public Material material; }
    sealed class Cell { public readonly List<Batch> batches = new List<Batch>(); public Mesh glow; public Bounds bounds; public bool any; public readonly List<(int kind, Vector3 p, Vector3 n)> anchors = new List<(int, Vector3, Vector3)>(); }
    static readonly Dictionary<Vector2Int, Cell> cells = new Dictionary<Vector2Int, Cell>();
    static readonly Dictionary<Vector2Int, float> retryAt = new Dictionary<Vector2Int, float>();
    static readonly Dictionary<Vector2Int, int> retries = new Dictionary<Vector2Int, int>();
    static Dictionary<Vector2Int, List<NeonMapUrbanLayout.Building>> bins;
    static NeonMasterPlan plan;
    static NeonWorldStreamer streamer; static float nextStreamerSearch, nextScan;
    static bool installed, failed;
    static Material glowMaterial, lampGlass;
    static readonly Plane[] planes = new Plane[6];
    // Per cell while building: one list of transforms per model.
    static readonly List<Matrix4x4>[] instances = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
    static readonly List<Vector3> gv = new List<Vector3>(); static readonly List<Color> gc = new List<Color>(); static readonly List<Vector2> gu = new List<Vector2>(); static readonly List<int> gi = new List<int>();
    static readonly List<(int kind, Vector3 p, Vector3 n)> anchors = new List<(int, Vector3, Vector3)>();

    internal static void Tick()
    {
        if (!Enabled) return;
        if (!installed) { installed = true; RenderPipelineManager.beginCameraRendering -= Draw; RenderPipelineManager.beginCameraRendering += Draw; }
        if (failed || !NeonMapRebuildMode.Enabled || !NeonMapUrbanLayout.Ready) return;
        if (streamer == null && Time.unscaledTime >= nextStreamerSearch)
        {
            nextStreamerSearch = Time.unscaledTime + 2f;
            streamer = UnityEngine.Object.FindAnyObjectByType<NeonWorldStreamer>();
        }
        var view = UnityEngine.Camera.main;
        if (streamer == null || view == null) return;
        if (models == null)
        {
            bool ok = false;
            try { ok = Load(); } catch (Exception e) { Debug.LogWarning("NEON STREET PROPS: off, " + e.GetType().Name + ": " + e.Message); }
            if (!ok) { failed = true; models = null; return; }
        }
        if (bins == null) Index();
        float lamp = NeonCityLighting.NightActive ? LampLevel : 0f;
        lampGlass.SetColor("_EmissionColor", new Color(1f, .78f, .5f) * lamp);
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + .25f;
        Vector3 eye = view.transform.position;
        var drop = new List<Vector2Int>();
        foreach (var pair in cells) if (Distance(pair.Key, eye) > Reach + 2f * CellSize) drop.Add(pair.Key);
        foreach (var key in drop) { Release(cells[key]); cells.Remove(key); }
        var centre = new Vector2Int(Mathf.FloorToInt(eye.x / CellSize), Mathf.FloorToInt(eye.z / CellSize));
        Vector2Int best = default; float bestDistance = float.MaxValue; bool found = false;
        for (int z = centre.y - 2; z <= centre.y + 2; z++)
            for (int x = centre.x - 2; x <= centre.x + 2; x++)
            {
                var key = new Vector2Int(x, z);
                if (cells.ContainsKey(key) || !bins.ContainsKey(key)) continue;
                if (retryAt.TryGetValue(key, out float at) && Time.unscaledTime < at) continue;
                float d = Distance(key, eye);
                if (d > Reach + .6f * CellSize || d >= bestDistance) continue;
                best = key; bestDistance = d; found = true;
            }
        Busy = found;
        if (!found) return;
        var cell = Build(best, out bool complete);
        if (cell != null && (complete || (retries.TryGetValue(best, out int tried) && tried >= 6))) { cells[best] = cell; retryAt.Remove(best); retries.Remove(best); }
        else
        {
            if (cell != null) Release(cell);
            retries[best] = (retries.TryGetValue(best, out int n) ? n : 0) + 1;
            retryAt[best] = Time.unscaledTime + 1.5f;
        }
    }

    static float Distance(Vector2Int key, Vector3 eye)
    {
        float dx = Mathf.Max(0f, Mathf.Abs((key.x + .5f) * CellSize - eye.x) - CellSize * .5f);
        float dz = Mathf.Max(0f, Mathf.Abs((key.y + .5f) * CellSize - eye.z) - CellSize * .5f);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
    static void Release(Cell cell)
    {
        foreach (var b in cell.batches) if (b.mesh != null) UnityEngine.Object.Destroy(b.mesh);
        if (cell.glow != null) UnityEngine.Object.Destroy(cell.glow);
    }
    static void Index()
    {
        plan = NeonMasterPlan.Load();
        bins = new Dictionary<Vector2Int, List<NeonMapUrbanLayout.Building>>();
        foreach (var b in NeonMapUrbanLayout.Shared.Buildings)
        {
            if (b == null || !b.Placed) continue;
            var key = new Vector2Int(Mathf.FloorToInt(b.Center.x / CellSize), Mathf.FloorToInt(b.Center.y / CellSize));
            if (!bins.TryGetValue(key, out var list)) bins.Add(key, list = new List<NeonMapUrbanLayout.Building>());
            list.Add(b);
        }
    }

    // ---------- loading ----------
    static bool Load()
    {
        string folder = Path.Combine(Application.streamingAssetsPath, "NeonStreet", "props");
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var glow = Resources.Load<Material>("NeonPhase2Glow");
        if (!Directory.Exists(folder) || lit == null || glow == null || NeonLampGlare.SharedSoftMaterial == null) { Debug.LogWarning("NEON STREET PROPS: assets missing in " + folder); return false; }
        // A loaded Lit material that uses exactly the normal-map keyword proves that variant is in the player.
        Material normalTemplate = null;
        foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            if (m != null && m.shader == lit && m.shaderKeywords.Length == 1 && m.shaderKeywords[0] == "_NORMALMAP" && !m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")) { normalTemplate = m; break; }
        glowMaterial = new Material(NeonLampGlare.SharedSoftMaterial) { name = "Street prop lamp wash", hideFlags = HideFlags.DontUnloadUnusedAsset };
        glowMaterial.SetFloat("_Cull", 0f);
        lampGlass = new Material(glow) { name = "Wall lamp glass", hideFlags = HideFlags.DontUnloadUnusedAsset };
        lampGlass.SetColor("_BaseColor", new Color(.9f, .85f, .75f)); lampGlass.SetFloat("_Smoothness", .85f); lampGlass.EnableKeyword("_EMISSION");
        var textures = new Dictionary<string, Texture2D>();
        Texture2D Texture(string file, bool linear)
        {
            if (string.IsNullOrEmpty(file)) return null;
            if (textures.TryGetValue(file, out var known)) return known;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = file, anisoLevel = 4, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontUnloadUnusedAsset };
            if (!t.LoadImage(File.ReadAllBytes(Path.Combine(folder, file)), false)) return null;
            t.Compress(true); t.Apply(true, true);
            return textures[file] = t;
        }
        models = new Model[Files.Length];
        for (int k = 0; k < Files.Length; k++)
        {
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(folder, Files[k] + ".nsp")));
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "NSP1") throw new InvalidDataException(Files[k]);
            string Str() => Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
            int count = reader.ReadInt32(); var materials = new Material[count];
            for (int m = 0; m < count; m++)
            {
                string name = Str(), diffuse = Str(), normal = Str(); float metallic = reader.ReadSingle(), smoothness = reader.ReadSingle(); bool glass = reader.ReadInt32() != 0;
                if (glass && k == Lamp) { materials[m] = lampGlass; continue; }
                var normalMap = normalTemplate != null ? Texture(normal, true) : null;
                var material = normalMap != null ? new Material(normalTemplate) : new Material(lit);
                material.name = "Street prop " + name; material.hideFlags = HideFlags.DontUnloadUnusedAsset;
                material.SetColor("_BaseColor", glass ? new Color(.05f, .06f, .07f) : Color.white);
                material.SetTexture("_BaseMap", glass ? null : Texture(diffuse, false));
                if (normalMap != null) { material.SetTexture("_BumpMap", normalMap); material.SetFloat("_BumpScale", 1f); }
                material.SetFloat("_Metallic", glass ? 0f : metallic); material.SetFloat("_Smoothness", glass ? .9f : smoothness);
                material.SetFloat("_Cull", 0f);
                materials[m] = material;
            }
            int parts = reader.ReadInt32(); var list = new Part[parts]; bool any = false; var bounds = new Bounds();
            for (int p = 0; p < parts; p++)
            {
                var part = new Part { material = reader.ReadInt32() };
                int vc = reader.ReadInt32(), ic = reader.ReadInt32();
                part.v = new Vector3[vc]; part.n = new Vector3[vc]; part.t = new Vector4[vc]; part.uv = new Vector2[vc]; part.i = new int[ic];
                for (int j = 0; j < vc; j++) part.v[j] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                for (int j = 0; j < vc; j++) part.n[j] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                for (int j = 0; j < vc; j++) part.t[j] = new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                for (int j = 0; j < vc; j++) part.uv[j] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                for (int j = 0; j < ic; j++) part.i[j] = reader.ReadInt32();
                foreach (var v in part.v) { if (!any) { bounds = new Bounds(v, Vector3.zero); any = true; } else bounds.Encapsulate(v); }
                list[p] = part;
            }
            models[k] = new Model { parts = list, materials = materials, bounds = bounds };
        }
        Debug.Log("NEON STREET PROPS: " + Files.Length + " models, normal maps " + (normalTemplate != null ? "on (" + normalTemplate.name + ")" : "off"));
        return true;
    }

    // ---------- placement ----------
    enum Kind { Neon, City, Industry, Homes, None }
    static Kind KindOf(string name) =>
        name.StartsWith("Neon-", StringComparison.Ordinal) ? Kind.Neon :
        name.Contains("Innenstadt") || name.Contains("Westend") || name.StartsWith("Neon ", StringComparison.Ordinal) ? Kind.City :
        name.Contains("Gewerbe") || name.Contains("Industrie") || name.Contains("Logistik") || name.Contains("Hafen") || name.Contains("Rennsport") ? Kind.Industry :
        name.Contains("Südstadt") || name.Contains("Sonnenhöhe") || name.Contains("Seelandschaft") ? Kind.Homes : Kind.None;
    static uint Hash(string id) { uint h = 2166136261u; foreach (char ch in id) { h ^= ch; h *= 16777619u; } return h; }
    static float Unit(uint h, int salt)
    {
        uint x = h ^ (uint)(salt * 0x9E3779B9u); x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16;
        return (x & 0xFFFFFF) / 16777216f;
    }

    static Cell Build(Vector2Int key, out bool complete)
    {
        complete = true;
        foreach (var b in bins[key]) if (!streamer.IsChunkLoaded(new Vector2Int(b.ChunkX, b.ChunkZ))) { complete = false; return null; }
        foreach (var l in instances) l.Clear();
        gv.Clear(); gc.Clear(); gu.Clear(); gi.Clear(); anchors.Clear();
        foreach (var b in bins[key]) if (!Place(b)) complete = false;
        var cell = new Cell();
        bool first = true;
        for (int k = 0; k < models.Length; k++)
        {
            if (instances[k].Count == 0) continue;
            var model = models[k];
            for (int m = 0; m < model.materials.Length; m++)
            {
                var mesh = Merge(model, m, instances[k]);
                if (mesh == null) continue;
                cell.batches.Add(new Batch { mesh = mesh, material = model.materials[m] });
                if (first) { cell.bounds = mesh.bounds; first = false; } else cell.bounds.Encapsulate(mesh.bounds);
            }
            Placed += instances[k].Count;
        }
        if (gi.Count > 0)
        {
            cell.glow = new Mesh { name = "Street prop lamp wash", hideFlags = HideFlags.DontUnloadUnusedAsset };
            cell.glow.SetVertices(gv); cell.glow.SetColors(gc); cell.glow.SetUVs(0, gu); cell.glow.SetTriangles(gi, 0, true); cell.glow.UploadMeshData(true);
            if (first) { cell.bounds = cell.glow.bounds; first = false; } else cell.bounds.Encapsulate(cell.glow.bounds);
        }
        cell.any = !first; cell.anchors.AddRange(anchors);
        return cell;
    }

    static Mesh Merge(Model model, int material, List<Matrix4x4> where)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector4>(); var uv = new List<Vector2>(); var i = new List<int>();
        foreach (var m in where)
            foreach (var part in model.parts)
            {
                if (part.material != material) continue;
                int start = v.Count;
                for (int j = 0; j < part.v.Length; j++)
                {
                    v.Add(m.MultiplyPoint3x4(part.v[j])); n.Add(m.MultiplyVector(part.n[j]).normalized);
                    var tv = m.MultiplyVector(new Vector3(part.t[j].x, part.t[j].y, part.t[j].z)).normalized; t.Add(new Vector4(tv.x, tv.y, tv.z, part.t[j].w));
                    uv.Add(part.uv[j]);
                }
                foreach (int idx in part.i) i.Add(start + idx);
            }
        if (i.Count == 0) return null;
        var mesh = new Mesh { name = "Street props", indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, hideFlags = HideFlags.DontUnloadUnusedAsset };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTangents(t); mesh.SetUVs(0, uv); mesh.SetTriangles(i, 0, true); mesh.UploadMeshData(true);
        return mesh;
    }

    static bool Wall(NeonMapBuildingPhysicalEnvelope.Shape shape, Vector3 at, Vector3 normal, out Vector3 point, out bool missing)
    {
        point = default; missing = false;
        if (!Physics.Raycast(at + normal * 4f, -normal, out var hit, 9f, ~((1 << 2) | (1 << 5)), QueryTriggerInteraction.Ignore)) { missing = true; return false; }
        if (Vector3.Dot(hit.normal, normal) < .85f || !shape.Contains(new Vector2(hit.point.x, hit.point.z), .9f)) return false;
        point = hit.point;
        return true;
    }
    static bool Floor(Vector3 at, out Vector3 point)
    {
        point = default;
        if (!Physics.Raycast(at + Vector3.up * 2.5f, Vector3.down, out var hit, 5f, ~((1 << 2) | (1 << 5)), QueryTriggerInteraction.Ignore) || hit.normal.y < .85f) return false;
        point = hit.point;
        return true;
    }
    // Model origin on the wall, model +z out of the wall, model +x along it.
    static void Mount(int kind, Vector3 at, Vector3 normal, float centreX = 0f)
    {
        var rotation = Quaternion.LookRotation(normal, Vector3.up);
        instances[kind].Add(Matrix4x4.TRS(at - rotation * new Vector3(centreX, 0f, 0f), rotation, Vector3.one));
        anchors.Add((kind, at, normal));
    }

    static bool Place(NeonMapUrbanLayout.Building b)
    {
        var kind = KindOf(plan.AreaName(b.Center));
        if (kind == Kind.None) return true;
        uint h = Hash(b.Id ?? "");
        var shape = NeonMapBuildingPhysicalEnvelope.For(b);
        float ground = NeonMapBuildingPhysicalEnvelope.Ground(b, shape, out _);
        Vector2 n2 = shape.Front.normalized;
        Vector2 face = shape.Center + n2 * (shape.Size.y * .5f);
        var foot = NeonExactRoadLayout.Shared.Nearest(face + n2 * 3f);
        Vector2 toRoad = foot.PositionXZ - face;
        if (toRoad.magnitude > 32f || Vector2.Dot(toRoad, n2) < 1f) return true;
        // Free depth in front of the wall before the pavement edge of the street.
        float forecourt = toRoad.magnitude - (foot.Segment != null ? foot.Segment.HalfCorridorWidth : 6f);
        var normal = new Vector3(n2.x, 0f, n2.y); var right = Vector3.Cross(Vector3.up, -normal).normalized;
        float width = shape.Size.x;
        var baseCentre = new Vector3(face.x, ground, face.y);
        bool town = kind == Kind.Neon || kind == Kind.City, hall = b.DistrictProfile == "industry-hall";
        bool ok = true;
        bool WallAt(float along, float y, out Vector3 p)
        {
            bool hit = Wall(shape, baseCentre + right * along + Vector3.up * y, normal, out p, out bool missing);
            if (!hit && missing) ok = false;
            return hit;
        }
        // Roller doors on halls, closed shop windows in town.
        if (hall && width > 8f)
        {
            int doors = Mathf.Clamp((int)(width / 9f), 1, 3);
            for (int k = 0; k < doors; k++)
            {
                float along = (k + .5f) / doors * width - width * .5f;
                if (Unit(h, 60 + k) < .7f && WallAt(along, 1.2f, out var p)) Mount(Door, new Vector3(p.x, ground, p.z) + normal * .01f, normal, -1f);
            }
        }
        // (Window shutters in town stood in front of recessed ground floors: the wall rays only
        // see the building's box, so they are kept to the flat walls of halls.)
        else if (kind == Kind.Industry && width > 7f && Unit(h, 61) < .3f && WallAt((Unit(h, 62) - .5f) * width * .4f, 1.1f, out var w))
            Mount(Window, new Vector3(w.x, ground + .05f, w.z) + normal * .01f, normal, -1.5f);
        // Entrance: a wall lamp on each side.
        if (town && width > 6f && Unit(h, 63) < .55f)
        {
            float door = (Unit(h, 64) - .5f) * width * .5f;
            foreach (float side in new[] { -1.1f, 1.1f })
                if (WallAt(door + side, 2.75f, out var p))
                {
                    Mount(Lamp, p + normal * .005f, normal);
                    Wash(p + normal * .02f, right, normal, ground);
                }
        }
        // Security camera at a front corner.
        if ((town || kind == Kind.Industry) && Unit(h, 65) < .3f)
        {
            float along = (Unit(h, 66) < .5f ? -1f : 1f) * (width * .5f - .5f);
            if (WallAt(along, 3.6f, out var p)) Mount(Camera, p + normal * .3f, normal);
        }
        // Utility box at the facade base.
        if (kind != Kind.None && Unit(h, 67) < .32f && WallAt((Unit(h, 68) - .5f) * width * .7f, .6f, out var bp) && Floor(bp + normal * .3f, out var floor))
            instances[Box].Add(Matrix4x4.TRS(new Vector3(bp.x, floor.y, bp.z) + normal * .24f, Quaternion.LookRotation(normal, Vector3.up), Vector3.one));
        // Cafe tables and a chalkboard where the shop has a forecourt.
        if (town && forecourt > 4.2f && Unit(h, 69) < .32f)
        {
            float along = (Unit(h, 70) - .5f) * width * .4f;
            int sets = forecourt > 6f && width > 10f ? 2 : 1;
            for (int k = 0; k < sets; k++)
            {
                var spot = baseCentre + right * (along + (k - (sets - 1) * .5f) * 2.4f) + normal * 2.1f;
                if (Floor(spot, out var f))
                {
                    instances[Cafe].Add(Matrix4x4.TRS(f, Quaternion.LookRotation(right, Vector3.up) * Quaternion.Euler(0f, (Unit(h, 71 + k) - .5f) * 30f, 0f), Vector3.one));
                    anchors.Add((Cafe, f, normal));
                }
            }
            var board = baseCentre + right * (along + sets * 1.6f) + normal * 1.1f;
            if (Floor(board, out var bf)) instances[Chalkboard].Add(Matrix4x4.TRS(bf, Quaternion.LookRotation(normal, Vector3.up), Vector3.one));
        }
        return ok;
    }

    // Warm light on the wall around a lamp and a faint pool below.
    static void Wash(Vector3 lamp, Vector3 right, Vector3 normal, float ground)
    {
        var warm = new Color(1f, .7f, .42f) * LampWash; warm.a = 1f;
        Quad(lamp + Vector3.down * .2f, right * 1.3f, Vector3.up * 1.4f, warm);
        var pool = new Vector3(lamp.x, ground + .04f, lamp.z) + normal * 1.1f;
        Quad(pool, right * 1.4f, normal * 1.2f, warm * .7f);
    }
    static void Quad(Vector3 c, Vector3 rx, Vector3 ry, Color colour)
    {
        int k = gv.Count;
        gv.Add(c - rx - ry); gv.Add(c - rx + ry); gv.Add(c + rx + ry); gv.Add(c + rx - ry);
        gu.Add(new Vector2(0, 0)); gu.Add(new Vector2(0, 1)); gu.Add(new Vector2(1, 1)); gu.Add(new Vector2(1, 0));
        gc.Add(colour); gc.Add(colour); gc.Add(colour); gc.Add(colour);
        gi.Add(k); gi.Add(k + 1); gi.Add(k + 2); gi.Add(k); gi.Add(k + 2); gi.Add(k + 3);
    }

    // ---------- drawing ----------
    static void Draw(ScriptableRenderContext context, UnityEngine.Camera camera)
    {
        if (!Enabled || camera == null || models == null || cells.Count == 0 || streamer == null) return;
        bool main = camera.cameraType == CameraType.Game && camera.CompareTag("MainCamera");
        bool mirror = camera == NeonRoadMirror.Current;
        bool probe = NeonCarReflection.IsOwnCamera(camera);
        if (!main && !mirror && !probe) return;
        if (main && NeonWorldLoading.SuppressCameraRendering(camera)) return;
        GeometryUtility.CalculateFrustumPlanes(camera, planes);
        Vector3 eye = camera.transform.position;
        float reach = probe ? 60f : Reach;
        bool night = NeonCityLighting.NightActive;
        foreach (var cell in cells.Values)
        {
            if (!cell.any || cell.bounds.SqrDistance(eye) > reach * reach || !GeometryUtility.TestPlanesAABB(planes, cell.bounds)) continue;
            foreach (var batch in cell.batches)
            {
                var rp = new RenderParams(batch.material) { camera = camera, shadowCastingMode = main ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true,
                    worldBounds = cell.bounds, layer = 0, lightProbeUsage = LightProbeUsage.BlendProbes, reflectionProbeUsage = ReflectionProbeUsage.BlendProbes };
                Graphics.RenderMesh(rp, batch.mesh, 0, Matrix4x4.identity);
            }
            if (night && cell.glow != null)
            {
                var rp = new RenderParams(glowMaterial) { camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = cell.bounds, layer = 0,
                    lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off };
                Graphics.RenderMesh(rp, cell.glow, 0, Matrix4x4.identity);
            }
        }
    }

    internal static bool Nearest(int kind, Vector3 point, out Vector3 at, out Vector3 normal)
    {
        at = normal = default; float best = float.MaxValue;
        foreach (var cell in cells.Values)
            foreach (var a in cell.anchors)
            {
                if (a.kind != kind) continue;
                float d = (a.p - point).sqrMagnitude;
                if (d < best) { best = d; at = a.p; normal = a.n; }
            }
        return best < float.MaxValue;
    }
    internal static string Census()
    {
        var counts = new int[Files.Length];
        foreach (var cell in cells.Values) foreach (var a in cell.anchors) counts[a.kind]++;
        return "placed=" + Placed + " cells=" + cells.Count + " anchors=" + string.Join(",", counts);
    }
}
