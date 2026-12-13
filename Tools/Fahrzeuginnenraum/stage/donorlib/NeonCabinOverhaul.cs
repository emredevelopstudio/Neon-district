using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// Interior overhaul for donor cabins (pilot: E92). Replaces the donor's tiny
// 128 px tiling textures with 2K CC0 PBR materials (ambientCG, loaded from
// StreamingAssets/Fahrzeuginnenraum/Texturen), gives the re-skinned parts
// real-scale UVs (box projection), adds detail normals for the close-up view
// and a cabin reflection probe. Arg -neon-overhaul-off disables it (QA).
public sealed class NeonCabinOverhaul : MonoBehaviour
{
    sealed class Surface
    {
        public string name, source; public float targetLum, desaturate, tiles, metallic, smoothScale, smoothBias, bump = 1f, smooth, contrast = 1f, roughMin = .5f, roughMax = .8f;
        public Color tint = Color.white;
        public Texture2D color, gloss, normal, metalRough; public Material material;
    }

    public static string Status = "";
    static readonly Dictionary<string, Surface> surfaces = new Dictionary<string, Surface>();
    static bool ready, disabled;
    PrototypeCarController car; float nextCheck, nextProbe;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { surfaces.Clear(); gltf.Clear(); ready = false; Status = ""; baseDayGain = -1f; }

    static bool legacy;
    void Awake() { var a = Environment.GetCommandLineArgs(); disabled = Array.IndexOf(a, "-neon-overhaul-off") >= 0; legacy = Array.IndexOf(a, "-neon-overhaul-v1") >= 0;
        int k = Array.IndexOf(a, "-neon-e92-day"); if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out E92DayLight);
        k = Array.IndexOf(a, "-neon-c63-day"); if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out C63DayLight);
        k = Array.IndexOf(a, "-neon-gt3-day"); if (k >= 0 && k + 1 < a.Length) float.TryParse(a[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out Gt3DayLight); }

    IEnumerator Start()
    {
        if (disabled) { Status = "aus (-neon-overhaul-off)"; yield break; }
        string dir = Path.Combine(Application.streamingAssetsPath, "Fahrzeuginnenraum", "Texturen");
        // Albedo targets are sRGB means (dark leather/plastic never below 32).
        // v2: calmer grain (contrast around the mean), per-pixel roughness in a
        // physical range per material (glTF metallic-roughness map).
        Add(new Surface { name = "Glattleder", source = "Leather026", targetLum = 48f, tiles = 4f, smoothScale = .75f, contrast = .7f, roughMin = .38f, roughMax = .62f });
        Add(new Surface { name = "Alcantara", source = "Leather039", targetLum = 40f, desaturate = 1f, tiles = 9f, contrast = .45f, bump = .55f, roughMin = .86f, roughMax = 1f });
        Add(new Surface { name = "Softtouch", source = "Leather026", targetLum = 46f, tiles = 14f, smoothScale = .5f, contrast = .45f, bump = .3f, roughMin = .52f, roughMax = .72f });
        Add(new Surface { name = "Carbon", source = "Fabric004", targetLum = 40f, tiles = 14f, smoothScale = .3f, smoothBias = .62f, contrast = 1.15f, bump = .45f, roughMin = .12f, roughMax = .24f });
        Add(new Surface { name = "AluAnthrazit", source = "Metal009", targetLum = 92f, desaturate = 1f, tiles = 2.5f, metallic = 1f, smoothScale = .55f, smoothBias = .05f, contrast = .8f, bump = .35f, roughMin = .28f, roughMax = .46f });
        // Fire Orange roll bar: solid paint (sRGB 212/80/14, a shade under the
        // body colour: it sits in the cabin shadow), satin-gloss.
        Add(new Surface { name = "Fire Orange", source = null, tint = new Color(212f / 255f, 80f / 255f, 14f / 255f), roughMin = .3f, roughMax = .3f });
        // Recaro buckets (Black Snow's seat shells, untextured): alcantara
        // centre look, a touch lighter than the dash so the shape reads.
        Add(new Surface { name = "Sitzbezug", source = "Leather039", targetLum = 50f, desaturate = 1f, tiles = 11f, contrast = .5f, bump = .6f, roughMin = .82f, roughMax = .98f });
        // Mercedes-AMG C63 S (donor without textures): black nappa, red accent
        // nappa, fine-grain matt plastics, piano black, satin chrome, brushed alu.
        Add(new Surface { name = "Nappa", source = "Leather026", targetLum = 46f, tiles = 5f, smoothScale = .75f, contrast = .6f, bump = .8f, roughMin = .4f, roughMax = .6f });
        Add(new Surface { name = "Nappa rot", source = "Leather026", targetLum = 190f, tiles = 5f, contrast = .45f, bump = .8f, roughMin = .4f, roughMax = .58f, tint = new Color(205f / 255f, 28f / 255f, 32f / 255f) });
        Add(new Surface { name = "Kunststoff matt", source = "Leather026", targetLum = 40f, tiles = 16f, contrast = .4f, bump = .25f, roughMin = .68f, roughMax = .84f });
        Add(new Surface { name = "Klavierlack", source = null, tint = new Color(14f / 255f, 14f / 255f, 16f / 255f), roughMin = .08f, roughMax = .08f });
        // Silver trims only partly metallic: full metal mirrors the dark cabin and the
        // bright AMG trims turned black (C63 owner check, 23.11.2026).
        Add(new Surface { name = "Chrom satiniert", source = null, tint = new Color(206f / 255f, 208f / 255f, 213f / 255f), metallic = .3f, roughMin = .3f, roughMax = .3f });
        Add(new Surface { name = "Alu gebuerstet", source = "Metal009", targetLum = 165f, desaturate = 1f, tiles = 3f, metallic = .3f, contrast = .8f, bump = .3f, roughMin = .26f, roughMax = .4f });
        Add(new Surface { name = "Teppich", source = "Carpet001", targetLum = 36f, desaturate = 1f, tiles = 5f, contrast = .8f, roughMin = .9f, roughMax = 1f });
        var cache = new Dictionary<string, Texture2D[]>(); var roughness = new Dictionary<string, float>();
        // Normal map and mean roughness depend only on the source file: prepare each once, not per surface.
        var normals = new Dictionary<string, Texture2D>(); var means = new Dictionary<string, float>();
        foreach (var s in surfaces.Values)
        {
            string key = s.source + "|" + s.targetLum + "|" + s.desaturate + "|" + s.contrast + "|" + s.metallic + "|" + s.smoothScale + "|" + s.smoothBias + "|" + s.roughMin + "|" + s.roughMax;
            if (s.source == null)
            {
                // Solid paint: flat normal, constant roughness, tint as colour.
                var flat = new Texture2D(4, 4, TextureFormat.RGBA32, true, true) { name = s.name + " flach" };
                var fp = new Color32[16]; for (int i = 0; i < 16; i++) fp[i] = new Color32(255, 128, 0, 128); flat.SetPixels32(fp); flat.Apply(true, true);
                var mr = new Texture2D(4, 4, TextureFormat.RGBA32, true, true) { name = s.name + " MR" };
                byte rg = (byte)Mathf.RoundToInt(255f * s.roughMin), mt = (byte)(s.metallic * 255f);
                var mp = new Color32[16]; for (int i = 0; i < 16; i++) mp[i] = new Color32(255, rg, mt, 255); mr.SetPixels32(mp); mr.Apply(true, true);
                s.color = Texture2D.whiteTexture; s.normal = flat; s.metalRough = mr; s.bump = 0f;
                s.smooth = 1f - s.roughMin; s.material = MakeMaterial(s);
                continue;
            }
            if (!cache.TryGetValue(key, out var set))
            {
                string b = Path.Combine(dir, s.source, s.source);
                if (!File.Exists(b + "_Color.jpg")) { Status += s.name + ": Texturen fehlen; "; continue; }
                // Start time (13.12.2026): the finished GPU textures are kept in a disk cache. Only the first start
                // decodes the 2K JPGs, converts every pixel and compresses on the CPU (several seconds); later starts
                // load the identical compressed bytes.
                var c = Cached("color|" + s.targetLum + "|" + s.desaturate + "|" + s.contrast, b + "_Color.jpg", false, 8,
                    cf => LoadColor(b + "_Color.jpg", s.targetLum, s.desaturate, s.contrast, cf)); yield return null;
                // The metallic/smoothness map variant is stripped from this build
                // (surfaces turned into chrome): smoothness as a value from the
                // mean roughness instead.
                var g = Cached("mr|" + s.metallic + "|" + s.roughMin + "|" + s.roughMax, b + "_Roughness.jpg", true, 4,
                    cf => LoadMetalRough(b + "_Roughness.jpg", s.metallic, s.roughMin, s.roughMax, cf));
                if (!means.TryGetValue(b, out float rough)) means[b] = rough = CachedMean(b + "_Roughness.jpg"); yield return null;
                if (!normals.TryGetValue(b, out var n)) { normals[b] = n = Cached("normal", b + "_NormalGL.jpg", true, 8, cf => LoadNormal(b + "_NormalGL.jpg", cf)); yield return null; }
                set = new[] { c, g, n }; cache[key] = set; roughness[key] = rough;
            }
            s.smooth = Mathf.Clamp01(s.smoothBias + s.smoothScale * (1f - roughness[key]));
            s.color = set[0]; s.metalRough = set[1]; s.normal = set[2];
            s.material = MakeMaterial(s);
        }
        ready = true; Status += "bereit (" + surfaces.Count + " Materialien)";
        foreach (var s in surfaces.Values) Status += "; " + s.name + " glatt " + s.smooth.ToString("F2");
        Debug.Log("Cabin overhaul materials ready: " + Status);
    }

    static void Add(Surface s) { surfaces[s.name] = s; }

    // ---- texture preparation (CPU once at start, then GPU-compressed) ----
    static Texture2D Read(string path, bool linear)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
        t.LoadImage(File.ReadAllBytes(path), false);
        return t;
    }
    static Texture2D Finish(Texture2D t, Color32[] px, int aniso, string cacheFile = null)
    {
        t.SetPixels32(px); t.Apply(true, false); t.Compress(true);
        if (cacheFile != null) SaveCached(cacheFile, t);
        t.Apply(false, true);
        t.anisoLevel = aniso; t.filterMode = FilterMode.Trilinear; t.wrapMode = TextureWrapMode.Repeat; return t;
    }

    // ---- disk cache of the finished textures (start time 13.12.2026) ----
    // File = header (format, size, mips, linear, name) + GetRawTextureData() after Compress, i.e. exactly the bytes
    // the CPU path uploads. Key: kind, parameters, source file size and time, cache version. Any problem -> CPU path.
    const int CacheVersion = 1; // raise whenever LoadColor/LoadMetalRough/LoadNormal/MeanRoughness change their output
    static string cacheDir;
    static string CacheFile(string kind, string source)
    {
        try
        {
            var info = new FileInfo(source); if (!info.Exists) return null;
            if (cacheDir == null) cacheDir = Path.Combine(Application.persistentDataPath, "Cache", "Cockpit-Texturen");
            string key = CacheVersion + "|" + kind + "|" + info.Name + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks;
            ulong h = 14695981039346656037UL; foreach (char ch in key) { h ^= ch; h *= 1099511628211UL; }
            return Path.Combine(cacheDir, Path.GetFileNameWithoutExtension(source) + "-" + h.ToString("x16") + ".bin");
        }
        catch { return null; }
    }
    static Texture2D Cached(string kind, string source, bool linear, int aniso, Func<string, Texture2D> make)
    {
        string file = CacheFile(kind, source);
        if (file != null && File.Exists(file))
        {
            Texture2D t = null;
            try
            {
                byte[] data = File.ReadAllBytes(file);
                using (var r = new BinaryReader(new MemoryStream(data)))
                {
                    var format = (TextureFormat)r.ReadInt32(); int w = r.ReadInt32(), hgt = r.ReadInt32(), mips = r.ReadInt32();
                    bool lin = r.ReadBoolean(); string name = r.ReadString(); int length = r.ReadInt32();
                    if (lin == linear && length == data.Length - (int)r.BaseStream.Position)
                    {
                        t = new Texture2D(w, hgt, format, mips, linear) { name = name };
                        var raw = new byte[length]; Buffer.BlockCopy(data, (int)r.BaseStream.Position, raw, 0, length);
                        t.LoadRawTextureData(raw); t.Apply(false, true);
                        t.anisoLevel = aniso; t.filterMode = FilterMode.Trilinear; t.wrapMode = TextureWrapMode.Repeat;
                        return t;
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("Cabin overhaul cache unreadable, rebuilding " + file + ": " + e.Message); if (t != null) Destroy(t); }
        }
        return make(file);
    }
    static void SaveCached(string file, Texture2D t)
    {
        try
        {
            byte[] raw = t.GetRawTextureData();
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + ".tmp";
            using (var w = new BinaryWriter(File.Create(temp)))
            {
                w.Write((int)t.format); w.Write(t.width); w.Write(t.height); w.Write(t.mipmapCount);
                w.Write(!t.isDataSRGB); w.Write(t.name ?? ""); w.Write(raw.Length); w.Write(raw);
            }
            if (File.Exists(file)) File.Delete(file);
            File.Move(temp, file);
        }
        catch (Exception e) { Debug.LogWarning("Cabin overhaul cache not written: " + e.Message); }
    }
    static float CachedMean(string path)
    {
        string file = CacheFile("mean", path);
        try { if (file != null && File.Exists(file)) return float.Parse(File.ReadAllText(file), System.Globalization.CultureInfo.InvariantCulture); }
        catch { }
        float mean = MeanRoughness(path);
        try { if (file != null) { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, mean.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); } }
        catch { }
        return mean;
    }
    static Texture2D LoadColor(string path, float targetLum, float desaturate, float contrast, string cacheFile = null)
    {
        var t = Read(path, false); var px = t.GetPixels32(); double sum = 0;
        for (int i = 0; i < px.Length; i += 7) sum += .2126 * px[i].r + .7152 * px[i].g + .0722 * px[i].b;
        float mean = (float)(sum / ((px.Length + 6) / 7)); float k = mean > 1f ? targetLum / mean : 1f;
        for (int i = 0; i < px.Length; i++)
        {
            var c = px[i]; float g = .2126f * c.r + .7152f * c.g + .0722f * c.b;
            float r = Mathf.Lerp(c.r, g, desaturate) * k, gg = Mathf.Lerp(c.g, g, desaturate) * k, b = Mathf.Lerp(c.b, g, desaturate) * k;
            // Contrast about the target mean: the scanned grain read as concrete
            // at cabin distance.
            r = targetLum + (r - targetLum) * contrast; gg = targetLum + (gg - targetLum) * contrast; b = targetLum + (b - targetLum) * contrast;
            px[i] = new Color32((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(gg, 0, 255), (byte)Mathf.Clamp(b, 0, 255), 255);
        }
        t.name = Path.GetFileNameWithoutExtension(path) + " angepasst"; return Finish(t, px, 8, cacheFile);
    }
    static float MeanRoughness(string path)
    {
        var t = Read(path, true); var px = t.GetPixels32(); double sum = 0; int n = 0;
        for (int i = 0; i < px.Length; i += 13) { sum += px[i].r; n++; }
        Destroy(t); return (float)(sum / Math.Max(1, n) / 255.0);
    }
    // glTF metallic-roughness map: G = roughness, B = metallic (linear).
    static Texture2D LoadMetalRough(string path, float metallic, float roughMin, float roughMax, string cacheFile = null)
    {
        var t = Read(path, true); var px = t.GetPixels32(); byte m = (byte)(metallic * 255f);
        for (int i = 0; i < px.Length; i++)
        {
            byte g = (byte)Mathf.RoundToInt(255f * Mathf.Lerp(roughMin, roughMax, px[i].r / 255f));
            px[i] = new Color32(255, g, m, 255);
        }
        t.name = Path.GetFileNameWithoutExtension(path) + " MetallicRoughness"; return Finish(t, px, 4, cacheFile);
    }
    // URP metallic/smoothness map: R = metallic, A = smoothness (roughness inverted).
    static Texture2D LoadGloss(string path, float metallic, float scale, float bias)
    {
        var t = Read(path, true); var px = t.GetPixels32(); byte m = (byte)(metallic * 255f);
        for (int i = 0; i < px.Length; i++)
        {
            float s = Mathf.Clamp01(bias + scale * (1f - px[i].r / 255f));
            px[i] = new Color32(m, m, m, (byte)(s * 255f));
        }
        t.name = Path.GetFileNameWithoutExtension(path) + " Smoothness"; return Finish(t, px, 4);
    }
    // OpenGL normal map in DXT5nm layout (R = 1, G = y, A = x): Unity unpacks
    // x as A*R, so R must be 1 (A = R would give x squared).
    static Texture2D LoadNormal(string path, string cacheFile = null)
    {
        var t = Read(path, true); var px = t.GetPixels32();
        for (int i = 0; i < px.Length; i++) { px[i].a = px[i].r; px[i].r = 255; px[i].b = 0; }
        t.name = Path.GetFileNameWithoutExtension(path); return Finish(t, px, 8, cacheFile);
    }

    // v2: the same glTF shader graph as the donor (multiplies the baked
    // occlusion in the vertex colours, samples a roughness map); URP/Lit
    // only when no glTF material is at hand (or -neon-overhaul-v1).
    static Material GltfMaterial(Surface s, Material source)
    {
        var m = new Material(source) { name = "Overhaul satin " + s.name };
        m.SetTexture("baseColorTexture", s.color); m.SetColor("baseColorFactor", s.tint);
        if (m.HasProperty("baseColorTexture_ST")) m.SetVector("baseColorTexture_ST", new Vector4(1, 1, 0, 0));
        m.SetTexture("normalTexture", s.normal); m.SetFloat("normalTexture_scale", s.bump);
        m.SetTexture("metallicRoughnessTexture", s.metalRough);
        m.SetFloat("metallicFactor", 1f); m.SetFloat("roughnessFactor", 1f);
        if (m.HasProperty("occlusionTexture")) m.SetTexture("occlusionTexture", null);
        m.DisableKeyword("_TEXTURE_TRANSFORM"); m.DisableKeyword("_OCCLUSION"); m.DisableKeyword("_EMISSIVE");
        return m;
    }
    static readonly Dictionary<string, Material> gltf = new Dictionary<string, Material>();

    // ---- shared with NeonCabinC63 (original cabin upgrade) ----
    internal static bool SurfacesReady => ready && !disabled;
    internal static float Tiles(string kind) => surfaces.TryGetValue(kind, out var s) ? s.tiles : 4f;
    internal static Material SurfaceMaterial(string kind, Material source)
    {
        if (!surfaces.TryGetValue(kind, out var s) || s.material == null) return null;
        if (legacy || source == null || source.shader == null || !source.shader.name.StartsWith("Shader Graphs/glTF-pbrMetallicRoughness", StringComparison.Ordinal) || s.metalRough == null) return s.material;
        string key = kind + "|" + source.shader.name;
        if (!gltf.TryGetValue(key, out var use) || use == null) { use = GltfMaterial(s, source); gltf[key] = use; }
        return use;
    }
    // Box projection of one vertex (holder space), 1 UV unit = 1 m / tiles.
    internal static Vector2 BoxProject(Vector3 p, Vector3 d, float tiles)
    {
        float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y), az = Mathf.Abs(d.z);
        var uv = ax >= ay && ax >= az ? new Vector2(p.z, p.y) : ay >= az ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
        return uv * tiles;
    }

    static Material MakeMaterial(Surface s)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        // "satin" keeps NeonCabinMaterials from re-tuning these values.
        var m = new Material(shader) { name = "Overhaul satin " + s.name };
        m.SetTexture("_BaseMap", s.color); m.SetColor("_BaseColor", s.tint);
        m.SetFloat("_Metallic", s.metallic); m.SetFloat("_Smoothness", s.smooth);
        m.SetTexture("_BumpMap", s.normal); m.SetFloat("_BumpScale", s.bump); m.EnableKeyword("_NORMALMAP");
        // Fine detail normals (same grain, 7x finer) for the view 30 cm in front of the camera.
        m.SetTexture("_DetailNormalMap", s.normal); m.SetFloat("_DetailNormalMapScale", .35f); m.EnableKeyword("_DETAIL_MULX2");
        m.SetTextureScale("_DetailAlbedoMap", new Vector2(7f, 7f));
        m.SetFloat("_EnvironmentReflections", 1f); m.SetFloat("_SpecularHighlights", 1f);
        return m;
    }

    // ---- per car ----
    static float baseDayGain = -1f;
    public static float M5DayLight = 1.7f;   // M5 F90: cockpit read almost black by day (24.11.2026)
    public static float E92DayLight = 1.85f, C63DayLight = 1.3f, Gt3DayLight = 1.85f;
    void LateUpdate()
    {
        if (disabled || !ready || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .5f;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        if (car == null) return;
        var sel = car.GetComponent<VillaVehicleSelection>();
        string id = sel != null ? sel.ActiveVehicleId : "";
        // The night instrument-glow spot sits right at the E92 donor wheel rim
        // (white hot spot on the alcantara); its dials light themselves.
        bool donorCar = id == "bmw" || id == NeonCabinC63.Id;
        NeonCabinLighting.GlowLight = donorCar ? 0f : .05f;
        // Daylight level of the E92 cabin (all-black GTS trim): the baked
        // occlusion now carries the depth, so the ambient may rise. Other cars
        // keep the shared value (taken once, so -neon-cabin-day still works).
        if (baseDayGain < 0f) baseDayGain = NeonCabinLighting.DayGain;
        if (!legacy) NeonCabinLighting.DayGain = id == "bmw" ? baseDayGain * E92DayLight : id == NeonCabinC63.Id ? baseDayGain * C63DayLight : (id == NeonCabinGt3.Id && !NeonCabinGt3.Off) || NeonCabinR8.Handles(id) ? baseDayGain * Gt3DayLight : id == "bmw_m5_f90" || id == NeonE46.Id ? baseDayGain * M5DayLight : baseDayGain;
        if (!donorCar) return;
        var holder = car.transform.Find("Selected car - " + id);
        var root = holder != null ? holder.Find(id + " donor interior") : null;
        if (root == null)
        {
            // C63: original cabin upgraded by NeonCabinC63 (no donor); keep its cabin probe fresh.
            var cp = holder != null ? holder.Find("Cabin reflection probe") : null;
            if (cp != null && Time.unscaledTime >= nextProbe) { nextProbe = Time.unscaledTime + 3f; var rp = cp.GetComponent<ReflectionProbe>(); if (rp != null) rp.RenderProbe(); }
            return;
        }
        var probe = holder.Find("Cabin reflection probe");
        if (probe == null) Apply(holder, root, id);
        else if (Time.unscaledTime >= nextProbe) { nextProbe = Time.unscaledTime + 3f; var p = probe.GetComponent<ReflectionProbe>(); if (p != null) p.RenderProbe(); }
    }

    // Lit iDrive screen: the donor's screen quad shows a CIC-style navigation
    // page (StreamingAssets/Fahrzeuginnenraum/Bildschirme/<id>-idrive.png).
    // UVs are rebuilt from the quad's extent in car space, so the image reads
    // left-to-right for the driver whatever the source UVs were.
    static Texture2D screenTexture; static Material screenMaterial;
    static string Screen(Transform holder, List<Renderer> parts, string id)
    {
        Renderer quad = null;
        foreach (var r in parts) { var m = r.sharedMaterial; if (r.enabled && m != null && m.name.StartsWith("e92_screen", StringComparison.OrdinalIgnoreCase)) { quad = r; break; } }
        if (quad == null) return "kein Bildschirm";
        var mf = quad.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return "Bildschirm nicht lesbar";
        if (screenMaterial == null)
        {
            string file = Path.Combine(Application.streamingAssetsPath, "Fahrzeuginnenraum", "Bildschirme", id + "-idrive.png");
            if (!File.Exists(file)) return "Bildschirmbild fehlt";
            screenTexture = new Texture2D(2, 2, TextureFormat.RGBA32, true, false) { name = id + " iDrive" };
            screenTexture.LoadImage(File.ReadAllBytes(file), false);
            screenTexture.anisoLevel = 8; screenTexture.filterMode = FilterMode.Trilinear; screenTexture.wrapMode = TextureWrapMode.Clamp;
            screenTexture.Apply(true, true);
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) return "Unlit fehlt";
            // Display brightness like the back-lit dials (0.82).
            screenMaterial = new Material(unlit) { name = id + " iDrive Bildschirm" };
            screenMaterial.SetTexture("_BaseMap", screenTexture); screenMaterial.mainTexture = screenTexture;
            screenMaterial.SetColor("_BaseColor", new Color(.78f, .78f, .78f, 1f));
        }
        var mesh = Instantiate(mf.sharedMesh); mesh.name = mf.sharedMesh.name + " iDrive";
        var v = mesh.vertices; var p = new Vector3[v.Length];
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int i = 0; i < v.Length; i++) { p[i] = holder.InverseTransformPoint(quad.transform.TransformPoint(v[i])); min = Vector3.Min(min, p[i]); max = Vector3.Max(max, p[i]); }
        var uv = new Vector2[v.Length];
        for (int i = 0; i < v.Length; i++) uv[i] = new Vector2(Mathf.InverseLerp(min.x, max.x, p[i].x), Mathf.InverseLerp(min.y, max.y, p[i].y));
        mesh.uv = uv; mf.sharedMesh = mesh;
        quad.sharedMaterial = screenMaterial;
        quad.shadowCastingMode = ShadowCastingMode.Off;
        return "iDrive " + (max - min).ToString("F2");
    }

    static string Kind(Renderer r, Material m, string id)
    {
        if (m == null) return null;
        string n = r.name.ToLowerInvariant(), mn = m.name.ToLowerInvariant();
        if (id == NeonCabinC63.Id)
        {
            if (mn.StartsWith("interior_w") || mn.StartsWith("d_red")) return "Nappa rot";
            if (mn.StartsWith("interior_tex") || (mn.StartsWith("black") && !mn.StartsWith("black_m"))) return "Klavierlack";
            if (mn.StartsWith("interior")) return "Nappa";
            if (mn.StartsWith("material") || mn.StartsWith("black_m")) return "Kunststoff matt";
            if (mn.StartsWith("chrome")) return "Chrom satiniert";
            if (mn.StartsWith("silver_d")) return "AluAnthrazit";
            if (mn.StartsWith("silver")) return "Alu gebuerstet";
            if (mn.StartsWith("carbon")) return "Carbon";
            return null;
        }
        if (mn.Contains("paintable")) return null;
        // M3 GTS: bolted roll bar behind the B-pillars in Fire Orange (painted
        // like the car); the donor models it in black interior plastic.
        if (n.Contains("rollcage")) return "Fire Orange";
        if (mn.StartsWith("e92_leather")) return n.Contains("steer") || n.Contains("seat") ? "Alcantara" : "Glattleder";
        // Harness pass-throughs on the bucket cushions are black trim, not alu.
        if (n.Contains("seat") && mn.StartsWith("e92_chrome_interior")) return "Softtouch";
        if (mn.StartsWith("e92_plastic_interior")) return "Softtouch";
        if (mn.StartsWith("e92_carpet")) return "Teppich";
        // e92_cf_glossy / e92_cf_b are the exterior carbon roof and bumper.
        if (mn == "e92_cf" || mn.StartsWith("e92_cf ") || mn.StartsWith("e92_trim")) return "Carbon";
        if (mn.StartsWith("e92_chrome_interior")) return "AluAnthrazit";
        return null;
    }

    // The factory GTS has a bolted bar behind the B-pillars only; the donor
    // cage also runs up the A-pillars (orange loops in the driver's view).
    // Keep triangles behind the front seat backs, drop the rest.
    static int cagesCut;
    static int RearBarOnly(Renderer r, MeshFilter mf, Transform holder, List<Renderer> parts)
    {
        float seatZ = float.NaN;
        foreach (var p in parts)
            if (p != null && p.name.IndexOf("e92_seat_F", StringComparison.Ordinal) >= 0)
            { float z = WorldToHolderBounds(p, holder).center.z; seatZ = float.IsNaN(seatZ) ? z : Mathf.Min(seatZ, z); }
        if (float.IsNaN(seatZ)) return 0;
        var mesh = mf.sharedMesh; var v = mesh.vertices; var tri = mesh.triangles;
        var keep = new List<int>(tri.Length); int dropped = 0;
        for (int i = 0; i < tri.Length; i += 3)
        {
            Vector3 c = (v[tri[i]] + v[tri[i + 1]] + v[tri[i + 2]]) / 3f;
            float z = holder.InverseTransformPoint(r.transform.TransformPoint(c)).z;
            if (z > seatZ + .1f) { dropped++; continue; }
            keep.Add(tri[i]); keep.Add(tri[i + 1]); keep.Add(tri[i + 2]);
        }
        if (dropped == 0) return 0;
        mesh.subMeshCount = 1; mesh.SetTriangles(keep, 0); mesh.RecalculateBounds();
        return dropped;
    }

    // Exterior and chassis parts of the E92 donor that slip through the cabin filter of
    // ApplyDonor (door skins, mirror and window frames, wipers, carbon roof, third brake
    // lamp, wheels, axle parts). They sit a few millimetres off the driven body and made
    // the car look broken from outside (owner report 23.11.2026). Window inner trims stay.
    static readonly string[] E92Outside = { "e92_body_", "e92_door_", "e92_mirror", "e92_roof", "e92_wipers", "e92_chmsl", "e92_diff", "e92_driveshaft",
        "e92_halfshaft", "e92_hub", "e92_lowerarm", "e92_upperarm", "e92_subframe", "e92_tierod", "e92_transmission", "e92_wheel_" };
    static int HideDonorOutside(Transform root)
    {
        int n = 0;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.enabled) continue;
            bool hide = false;
            foreach (var p in E92Outside) if (r.name.StartsWith(p, StringComparison.Ordinal)) { hide = true; break; }
            // "Object_4.* / Scene_-_Root.002": the donor's rear tyres (at the rear axle, not seats).
            foreach (var m in r.sharedMaterials) if (m != null && m.name.StartsWith("Scene_-_Root", StringComparison.OrdinalIgnoreCase)) hide = true;
            if (hide) { r.enabled = false; n++; }
        }
        return n;
    }

    static void Apply(Transform holder, Transform root, string id)
    {
        cagesCut = 0;
        int outsideHidden = id == "bmw" ? HideDonorOutside(root) : 0;
        var column = holder.Find(id + " donor steering column");
        var parts = new List<Renderer>(root.GetComponentsInChildren<Renderer>(false));
        if (column != null) parts.AddRange(column.GetComponentsInChildren<Renderer>(false));
        int skinned = 0; var counts = new Dictionary<string, int>();
        Bounds cabin = new Bounds(); bool any = false;
        foreach (var r in parts)
        {
            if (!r.enabled) continue;
            var lb = WorldToHolderBounds(r, holder);
            if (lb.size.magnitude < 3f) { if (!any) { cabin = lb; any = true; } else cabin.Encapsulate(lb); }
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            var mats = r.sharedMaterials; var kinds = new string[mats.Length]; Surface first = null;
            for (int k = 0; k < mats.Length; k++)
            {
                kinds[k] = Kind(r, mats[k], id);
                if (kinds[k] == null || !surfaces.TryGetValue(kinds[k], out var sk) || sk.material == null) { kinds[k] = null; continue; }
                if (first == null) first = sk;
            }
            if (first == null || (id == "bmw" && mats.Length != 1)) continue;
            // One UV set per mesh: multi-material meshes (C63 wheel) share the first surface's grain size.
            mf.sharedMesh = BoxUv(mf.sharedMesh, r.transform, holder, first.tiles);
            for (int k = 0; k < mats.Length; k++)
            {
                if (kinds[k] == null) continue;
                var s = surfaces[kinds[k]]; var src = mats[k];
                Material use = s.material;
                if (!legacy && src != null && src.shader != null && src.shader.name.StartsWith("Shader Graphs/glTF-pbrMetallicRoughness", StringComparison.Ordinal) && s.metalRough != null)
                {
                    string key = kinds[k] + "|" + src.shader.name;
                    if (!gltf.TryGetValue(key, out use) || use == null) { use = GltfMaterial(s, src); gltf[key] = use; }
                }
                mats[k] = use; counts[kinds[k]] = counts.TryGetValue(kinds[k], out int c) ? c + 1 : 1;
            }
            r.sharedMaterials = mats;
            r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            if (kinds[0] == "Fire Orange") cagesCut += RearBarOnly(r, mf, holder, parts);
            skinned++;
        }
        string screen = id == "bmw" ? Screen(holder, parts, id) : NeonCabinC63.Status;
        // Cabin reflection probe; the exterior keeps the sky reflection (its probe
        // anchor sits above the roof, outside the cabin box).
        var go = new GameObject("Cabin reflection probe"); go.transform.SetParent(holder, false);
        Vector3 size = any ? Vector3.Min(cabin.size, new Vector3(1.6f, 1.2f, 2.6f)) : new Vector3(1.5f, 1.1f, 2.4f);
        go.transform.localPosition = any ? cabin.center : new Vector3(0f, .1f, -.2f);
        var probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution = 64; probe.hdr = true; probe.boxProjection = true; probe.importance = 10;
        probe.size = size; probe.center = Vector3.zero; probe.nearClipPlane = .02f; probe.farClipPlane = 60f; probe.shadowDistance = 0f;
        probe.RenderProbe();
        var anchor = new GameObject("Exterior probe anchor").transform; anchor.SetParent(holder, false); anchor.localPosition = new Vector3(0f, 2.2f, 0f);
        int exterior = 0;
        foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
        {
            if (r.transform.IsChildOf(root) || (column != null && r.transform.IsChildOf(column))) continue;
            if (r.lightProbeUsage == LightProbeUsage.CustomProvided) continue;   // cabin parts of the driven model
            r.probeAnchor = anchor; exterior++;
        }
        string list = ""; foreach (var kv in counts) list += kv.Key + " " + kv.Value + ", ";
        Status = id + ": " + skinned + " Teile neu bezogen (" + list.TrimEnd(',', ' ') + "), " + screen + ", Kaefig vorne entfernt " + cagesCut + " Dreiecke, Aussenteile ausgeblendet " + outsideHidden + ", Probe " + size.ToString("F2") + ", Aussen-Anker " + exterior;
        Debug.Log("Cabin overhaul " + Status);
    }

    static Bounds WorldToHolderBounds(Renderer r, Transform holder)
    {
        Bounds lb = r.localBounds; Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        for (int k = 0; k < 8; k++)
        {
            Vector3 p = lb.center + Vector3.Scale(lb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
            p = holder.InverseTransformPoint(r.transform.TransformPoint(p)); min = Vector3.Min(min, p); max = Vector3.Max(max, p);
        }
        var b = new Bounds(); b.SetMinMax(min, max); return b;
    }

    // Real-scale UVs: each vertex is projected onto the car-space plane facing
    // its normal (box projection), 1 UV unit = 1 m; tiling sets the grain size.
    static Mesh BoxUv(Mesh source, Transform t, Transform holder, float tiles)
    {
        var mesh = Instantiate(source); mesh.name = source.name + " Echtmass-UV";
        var v = mesh.vertices; var n = mesh.normals; var uv = new Vector2[v.Length];
        bool hasN = n != null && n.Length == v.Length;
        for (int i = 0; i < v.Length; i++)
        {
            Vector3 p = holder.InverseTransformPoint(t.TransformPoint(v[i]));
            Vector3 d = hasN ? holder.InverseTransformDirection(t.TransformDirection(n[i])) : Vector3.up;
            float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y), az = Mathf.Abs(d.z);
            uv[i] = ax >= ay && ax >= az ? new Vector2(p.z, p.y) : ay >= az ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
            uv[i] *= tiles;
        }
        mesh.uv = uv; mesh.RecalculateTangents(); return mesh;
    }
}
