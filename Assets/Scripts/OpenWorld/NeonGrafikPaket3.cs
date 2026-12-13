using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Grafik-Paket 3 (03.12.2026, whole-game review): patched copies of the game's own lit shaders.
// Concept and plan: Projektmaterial/Grafik20261203/Konzept-NFS-Forza.md.
//  - The asset bundle StreamingAssets/NeonStreet/neonpaket3 is built in the separate bundle project
//    (Buildkopien/Grafik-20261203/BundleProjekt, method Paket2Build.RunPaket3) with the game's own URP asset and
//    renderers, so its lit variants match the player. It is loaded asynchronously; until it is ready the old shaders stay.
//  - Lawn under lamps: lawn blades and their ground canopy ("NeonDistrict/Instanced Meadow Wind" with _Lawn 1) took
//    only the sun, so under street lamps and headlights the lit ground showed black blades. The patched shader adds
//    the per-pixel lamps to them. Their materials (the city lawn bank and the native lawn copies of NeonInstancedGrass)
//    get the patched shader; every other material keeps the game's shader.
//  - Lamp pools: the game lights only the nearest few street lamps with real spot lights (laptop 4, Ultra 12, up to
//    90 m), so every other lamp stood over a dark road. Each visible map street lamp without a real light now gets a
//    warm pool of light on the road (shader "NeonDistrict/Paket3 Lamp Pool", instanced, added in HDR), out to the
//    lamp draw distance (220 m), a little brighter on a wet road. Drawn from NeonMapStreetLighting.Draw.
//  - Night windows: the room panes of the map buildings ("NeonDistrict/MapFacade/PBR" with _NEON_FACADE_ROOM, the
//    facade treatment bank) glowed nearly all in one warm yellow at one brightness. The patched shader gives storeys
//    their own occupancy and mixes tungsten, warm white, cool LED, a shaded orange lamp and a dim TV blue.
// Always on together with Grafik-Paket 1 (no key switch). Off from the start, for diagnostics: -neon-paket3-aus.
// Tunables are internal static fields for the DayProbe photo harness (bools as 0/1).
internal static class NeonGrafikPaket3
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-paket3-aus") < 0;
    internal static bool LawnLampsOn = true, PoolsOn = true, WindowsOn = true;
    // Pools: intensity in HDR scene units (night exposure about 1.0 to 1.6), radius as a share of the lamp's light
    // range (25 m town, 32 m motorway), the centre from the pole foot towards the road centre.
    internal static float PoolIntensity = .35f, PoolCore = .6f, PoolRadiusShare = .42f, PoolCentre = .62f, PoolWet = .6f, PoolEvening = .8f;
    internal static Color PoolColor = new Color(1f, .79f, .57f);

    // Day rain (overcast, like the rain in Forza or GTA): instead of the blue photo sky with a hard sun only a
    // little darker, a grey sky without the sun glow, soft daylight with faint shadows, a grey diffuse sky light
    // and haze that hides the distance. All values are blended with the rain amount (cloud cover 0..1).
    internal static bool RainSkyOn = true;
    internal static float RainSkySaturation = .22f, RainCloudLight = .35f, RainSun = .42f, RainShadow = .2f, RainAmbient = 1.22f;
    internal static float RainFogEnd = .42f, RainFogStart = .15f;
    // Closed cloud cover from the bundle sky shader (share of the rain amount, brightness x sky tint x exposure).
    internal static float RainOvercast = 1f, RainOvercastLevel = 1f;
    internal static Color RainOvercastTint = new Color(.93f, .97f, 1.04f);

    // Water on the ground (Forza as reference): the road stays dark and glossy in the rain, but water stands only
    // in about one seventh of it instead of more than half (bundle copy of the road shader, own globals: puddle
    // threshold at full wetness .43 -> .645, wet gloss .72 -> .82, wet albedo .57 -> .52). The other ground
    // shaders (pavements, landscape, lawn, facades) get the game's wetness x GlobalWetShare (fewer puddles there too).
    internal static bool RoadRainOn = true;
    internal static float RoadPuddles = .645f, RoadWetGloss = .82f, RoadWetDark = .52f, GlobalWetShare = .8f;
    // Dry asphalt detail of the same shader copy (03.12.2026): dark glossy tar seams over cracks, darker repair
    // patches, and the day tyre tracks with their polish also at night under headlights and lamps.
    internal static float RoadTarSnakes = 1f, RoadPatches = 1f, RoadNightWear = 1f;
    static readonly int RoadWetId = Shader.PropertyToID("_NeonP3RoadWetness"), PuddlesId = Shader.PropertyToID("_NeonP3Puddles"),
        WetGlossId = Shader.PropertyToID("_NeonP3WetGloss"), WetDarkId = Shader.PropertyToID("_NeonP3WetDark"),
        TarSnakesId = Shader.PropertyToID("_NeonP3TarSnakes"), PatchesId = Shader.PropertyToID("_NeonP3Patches"),
        NightWearId = Shader.PropertyToID("_NeonP3NightWear");
    // The white and yellow road paint use the same game shader (_PaintMode 1): they get the copy too, so lines and
    // asphalt dry and puddle alike.
    static readonly string[] RoadPaints = { "NeonRoads/WhitePaint", "NeonRoads/YellowPaint" };
    static Shader roadShader, roadOriginal;
    static Material roadMaterial;
    static readonly List<Material> roadPaints = new List<Material>();
    static float roadWetness;
    internal static Color RainSunColor = new Color(.88f, .92f, .98f), RainSkyFill = new Color(.80f, .84f, .90f),
        RainEquator = new Color(.64f, .67f, .71f), RainGround = new Color(.30f, .31f, .32f), RainHorizon = new Color(.58f, .61f, .65f);
    static readonly int GradeId = Shader.PropertyToID("_DayGrade"), SolarId = Shader.PropertyToID("_SolarDirection"),
        HazeId = Shader.PropertyToID("_DaySolarHaze"), OvercastId = Shader.PropertyToID("_Overcast"),
        OvercastLevelId = Shader.PropertyToID("_OvercastLevel"), OvercastTintId = Shader.PropertyToID("_OvercastTint");
    static Material rainSky;
    static Shader clearSkyShader;
    static Vector4 clearSolar, rainGrade;
    static float clearHaze, rainCover, capturedCover;
    static bool rainSkyChanged;

    internal static bool On => Enabled && NeonGrafikPaket1.On;
    internal static bool Ready => loaded;
    internal static int PoolsDrawn { get; private set; }
    internal static string State => !Enabled ? "aus" : failed ? "fehlt" : !Ready ? "laedt" : !On ? "alt" : "paket3 rasen " + patched.Count + " pools " + PoolsDrawn;

    const string MeadowName = "NeonDistrict/Instanced Meadow Wind", PoolName = "NeonDistrict/Paket3 Lamp Pool", FacadeName = "NeonDistrict/MapFacade/PBR",
        OvercastName = "NeonDistrict/Paket3 Panoramic Overcast", RoadName = "NeonDistrict/Paket3 Road Asphalt World";
    static AssetBundleCreateRequest bundleRequest;
    static AssetBundleRequest assetsRequest;
    static AssetBundle bundle;
    static bool started, failed, loaded;
    static Shader meadow, poolShader, facade, overcastSky;
    static readonly Dictionary<Material, Shader> facadePatched = new Dictionary<Material, Shader>();
    static bool facadeScanned;
    static Material poolMaterial;
    static Mesh poolMesh;
    static readonly Dictionary<NeonMapStreetFurniturePlan.Fixture, Matrix4x4> poolPoses = new Dictionary<NeonMapStreetFurniturePlan.Fixture, Matrix4x4>();
    static readonly Matrix4x4[] poolBuffer = new Matrix4x4[NeonMapStreetLighting.MaximumVisibleInstances];
    static readonly int ColorId = Shader.PropertyToID("_Color"), IntensityId = Shader.PropertyToID("_Intensity"), CoreId = Shader.PropertyToID("_Core"),
        FadeId = Shader.PropertyToID("_Fade"), WetId = Shader.PropertyToID("_Wet");
    static float nextScan;
    static readonly Dictionary<Material, Shader> patched = new Dictionary<Material, Shader>();
    static readonly List<Material> found = new List<Material>();
    static FieldInfo[] grassFields;

    // Called by NeonCityLighting.ApplyRainLight in daylight after its own rain values (sky tint and exposure, sun
    // .57, shadow .45), whenever the cloud cover changes and after each time-of-day change. Cover 0 gives back
    // exactly the clear-day values.
    internal static void RainDay(float cover, Material sky, Light sun, Vector4 grade, float ambientScale)
    {
        float c = On && RainSkyOn ? Mathf.Clamp01(cover) : 0f;
        if (sky != null)
        {
            if (sky != rainSky)
            {
                rainSky = sky;
                clearSkyShader = sky.shader;
                clearSolar = sky.HasProperty(SolarId) ? sky.GetVector(SolarId) : Vector4.zero;
                clearHaze = sky.HasProperty(HazeId) ? sky.GetFloat(HazeId) : 0f;
            }
            rainCover = c;
            rainGrade = grade;
            RainSky();
        }
        if (sun != null)
        {
            sun.intensity *= Mathf.Lerp(1f, RainSun, c);
            sun.shadowStrength = Mathf.Lerp(sun.shadowStrength, RainShadow, c);
            sun.color = Color.Lerp(NeonCityLighting.DaySunColor, RainSunColor, c);
        }
        RenderSettings.ambientIntensity = ambientScale * Mathf.Lerp(1f, RainAmbient, c);
        RenderSettings.ambientSkyColor = Color.Lerp(NeonCityLighting.DaySkyFill, RainSkyFill, c);
        RenderSettings.ambientEquatorColor = Color.Lerp(NeonCityLighting.DayEquator, RainEquator, c);
        RenderSettings.ambientGroundColor = Color.Lerp(NeonCityLighting.DayGround, RainGround, c);
        RenderSettings.fogColor = Color.Lerp(NeonCityLighting.DayHorizon, RainHorizon, c);
    }

    // The day sky in the rain (absolute values, so it can be applied again once the bundle is loaded).
    static void RainSky()
    {
        var sky = rainSky;
        if (sky == null) return;
        float c = rainCover;
        var grade = rainGrade;
        grade.w = Mathf.Lerp(grade.w, RainSkySaturation, c);
        grade.x = Mathf.Lerp(grade.x, grade.x * RainCloudLight, c);
        sky.SetVector(GradeId, grade);
        if (sky.HasProperty(HazeId)) sky.SetFloat(HazeId, Mathf.Lerp(clearHaze, 0f, c));
        if (sky.HasProperty(SolarId) && clearSolar.sqrMagnitude > .01f)
        {
            // No sun glow behind the clouds: the panorama's sun direction sinks below the horizon.
            var clear = new Vector3(clearSolar.x, clearSolar.y, clearSolar.z).normalized;
            var below = new Vector3(clear.x, -1.4f, clear.z).normalized;
            var solar = Vector3.Slerp(clear, below, Mathf.SmoothStep(0f, 1f, c * 1.6f));
            sky.SetVector(SolarId, new Vector4(solar.x, solar.y, solar.z, clearSolar.w));
        }
        // Closed cloud cover: the bundle copy of the sky shader while it rains, the game's shader otherwise.
        bool overcast = c > 0f && overcastSky != null && clearSkyShader != null && clearSkyShader.name == "NeonDistrict/PanoramicSeamless";
        var shader = overcast ? overcastSky : clearSkyShader;
        if (shader != null && sky.shader != shader) { sky.shader = shader; rainSkyChanged = true; }
        if (overcast)
        {
            sky.SetFloat(OvercastId, c * RainOvercast);
            sky.SetFloat(OvercastLevelId, RainOvercastLevel);
            sky.SetColor(OvercastTintId, RainOvercastTint);
        }
        // The sky reflection (car paint, wet roads) is captured again in steps of the cloud cover.
        if (Mathf.Abs(c - capturedCover) >= .3f || c != capturedCover && (c <= 0f || c >= 1f)) rainSkyChanged = true;
        if (rainSkyChanged) capturedCover = c;
    }

    // NeonCityLighting.ApplyRainLight (every frame in daylight): capture the sky reflection again.
    internal static bool ConsumeRainSkyChanged()
    {
        bool changed = rainSkyChanged;
        rainSkyChanged = false;
        return changed;
    }

    // Day rain haze, from NeonWeatherSystem.ApplyFog (every frame, daylight without the fog setting).
    internal static void RainFog(ref float start, ref float end, float rain)
    {
        if (!On || !RainSkyOn || rain <= 0f) return;
        float c = Mathf.Clamp01(rain);
        end *= Mathf.Lerp(1f, RainFogEnd, c);
        start = Mathf.Min(start * Mathf.Lerp(1f, RainFogStart, c), end * .5f);
    }

    // Ticked by NeonGrafikPaket2.Tick (once per frame); the lawn scan runs every two seconds.
    internal static void Tick()
    {
        if (!Enabled) return;
        if (!Ready && !failed) Load();
        if (!Ready) return;
        float now = Time.unscaledTime;
        if (now < nextScan) return;
        nextScan = now + 2f;
        if (meadow != null)
        {
            if (On && LawnLampsOn) Scan(); else Restore();
        }
        if (facade != null)
        {
            if (On && WindowsOn) Windows(); else RestoreWindows();
        }
        if (roadShader != null)
        {
            if (On && RoadRainOn) Road(); else RestoreRoad();
        }
    }

    // The room-pane materials of the facade treatment bank (shared by every map building that shows them).
    static void Windows()
    {
        if (facadeScanned) return;
        facadeScanned = true;
        var bank = Resources.Load<NeonMapFacadeBank>(NeonMapFacadeBank.ResourcePath);
        if (bank == null || bank.bindings == null) return;
        foreach (var binding in bank.bindings)
        {
            var m = binding?.replacement;
            if (m == null || facadePatched.ContainsKey(m) || m.shader == null || m.shader.name != FacadeName || !m.IsKeywordEnabled("_NEON_FACADE_ROOM")) continue;
            facadePatched[m] = m.shader;
            Swap(m, facade);
        }
        Debug.Log("GRAFIK-PAKET3: night windows on " + facadePatched.Count + " room materials");
    }

    // NeonWeatherSystem.Update (every frame): the road copy gets the full surface wetness, the game's ground shaders
    // the returned share.
    internal static float GroundWetness(float wetness)
    {
        roadWetness = wetness;
        RoadGlobals();
        return On && RoadRainOn && roadMaterial != null ? wetness * GlobalWetShare : wetness;
    }

    static void RoadGlobals()
    {
        Shader.SetGlobalFloat(RoadWetId, roadWetness);
        Shader.SetGlobalFloat(PuddlesId, RoadPuddles);
        Shader.SetGlobalFloat(WetGlossId, RoadWetGloss);
        Shader.SetGlobalFloat(WetDarkId, RoadWetDark);
        Shader.SetGlobalFloat(TarSnakesId, RoadTarSnakes);
        Shader.SetGlobalFloat(PatchesId, RoadPatches);
        Shader.SetGlobalFloat(NightWearId, RoadNightWear);
    }

    // The one shared public-road asphalt (NeonRoadSurface.Shared) gets the bundle copy of its shader.
    static void Road()
    {
        if (roadMaterial != null) return;
        var m = Resources.Load<Material>(NeonRoadSurface.ResourcePath);
        if (m == null || m.shader == null || m.shader.name != NeonRoadSurface.ShaderName) return;
        RoadGlobals();
        roadOriginal = m.shader;
        Swap(m, roadShader);
        roadMaterial = m;
        foreach (var path in RoadPaints)
        {
            var paint = Resources.Load<Material>(path);
            if (paint == null || paint.shader != roadOriginal) continue;
            Swap(paint, roadShader);
            roadPaints.Add(paint);
        }
        Debug.Log("GRAFIK-PAKET3: road rain on (" + m.name + ", " + roadPaints.Count + " paints)");
    }

    static void RestoreRoad()
    {
        if (roadMaterial == null) return;
        if (roadMaterial.shader == roadShader && roadOriginal != null) Swap(roadMaterial, roadOriginal);
        foreach (var paint in roadPaints) if (paint != null && paint.shader == roadShader && roadOriginal != null) Swap(paint, roadOriginal);
        roadPaints.Clear();
        roadMaterial = null;
        Debug.Log("GRAFIK-PAKET3: road rain off (game shader)");
    }

    static void RestoreWindows()
    {
        if (!facadeScanned) return;
        facadeScanned = false;
        foreach (var pair in facadePatched) if (pair.Key != null && pair.Key.shader == facade) Swap(pair.Key, pair.Value);
        facadePatched.Clear();
        Debug.Log("GRAFIK-PAKET3: night windows off (game shader)");
    }

    // Called by NeonMapStreetLighting.Draw for every game camera (and the road mirror) with the visible lamps,
    // nearest first, and the lamps that have a real light this moment (those keep only their real light).
    internal static void DrawLampPools(Camera camera, List<NeonMapStreetFurniturePlan.Fixture> visible, int count, HashSet<NeonMapStreetFurniturePlan.Fixture> realLit)
    {
        PoolsDrawn = 0;
        if (!On || !PoolsOn || poolShader == null || !NeonCityLighting.NightActive || count <= 0) return;
        if (poolMaterial == null)
        {
            poolMaterial = new Material(poolShader) { name = "Paket 3 lamp pool", hideFlags = HideFlags.DontSave, enableInstancing = true };
            poolMesh = Disc();
        }
        poolMaterial.SetColor(ColorId, PoolColor);
        poolMaterial.SetFloat(IntensityId, PoolIntensity * (NeonCityLighting.EveningActive ? PoolEvening : 1f));
        poolMaterial.SetFloat(CoreId, PoolCore);
        poolMaterial.SetFloat(WetId, PoolWet);
        poolMaterial.SetVector(FadeId, new Vector4(NeonMapStreetLighting.VisibleDistance - 50f, NeonMapStreetLighting.VisibleDistance - 5f, 0f, 0f));
        int n = 0;
        for (int i = 0; i < count && i < visible.Count && n < poolBuffer.Length; i++)
        {
            var fixture = visible[i];
            if (realLit.Contains(fixture)) continue;
            poolBuffer[n++] = Pose(fixture);
        }
        if (n == 0) return;
        Graphics.DrawMeshInstanced(poolMesh, 0, poolMaterial, poolBuffer, n, null, ShadowCastingMode.Off, false, 0, camera, LightProbeUsage.Off);
        PoolsDrawn = n;
    }

    // A flat disc (square with a radial mask in the shader) lying on the road between the pole and the road centre.
    static Matrix4x4 Pose(NeonMapStreetFurniturePlan.Fixture fixture)
    {
        if (poolPoses.TryGetValue(fixture, out var pose)) return pose;
        var centre = Vector2.Lerp(new Vector2(fixture.Foot.x, fixture.Foot.z), new Vector2(fixture.RoadPoint.x, fixture.RoadPoint.z), PoolCentre);
        float y = NeonExactRoadWorld.Height(centre);
        if (float.IsNaN(y) || Mathf.Abs(y - fixture.RoadPoint.y) > .6f) y = fixture.RoadPoint.y;
        float size = 2f * fixture.Range * PoolRadiusShare;
        pose = Matrix4x4.TRS(new Vector3(centre.x, y + .06f, centre.y), Quaternion.Euler(0f, fixture.Yaw, 0f), new Vector3(size, 1f, size));
        poolPoses[fixture] = pose;
        return pose;
    }

    static Mesh Disc()
    {
        var mesh = new Mesh { name = "Paket 3 lamp pool disc", hideFlags = HideFlags.DontSave };
        mesh.SetVertices(new[] { new Vector3(-.5f, 0f, -.5f), new Vector3(.5f, 0f, -.5f), new Vector3(.5f, 0f, .5f), new Vector3(-.5f, 0f, .5f) });
        mesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) });
        mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
        mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(1f, .2f, 1f));
        return mesh;
    }

    static void Scan()
    {
        found.Clear();
        grassFields ??= Fields(typeof(NeonInstancedGrass));
        foreach (var grass in UnityEngine.Object.FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None))
            foreach (var field in grassFields)
            {
                object value = field.GetValue(grass);
                if (value is Material m) found.Add(m);
                else if (value is Material[] list) found.AddRange(list);
                else if (value is NeonCityGreenBank bank) { found.Add(bank.lawnNearMaterial); found.Add(bank.lawnFarMaterial); }
            }
        int before = patched.Count;
        foreach (var m in found)
        {
            if (m == null || m.shader == meadow || patched.ContainsKey(m)) continue;
            if (m.shader == null || m.shader.name != MeadowName || !m.HasProperty("_Lawn") || m.GetFloat("_Lawn") < .5f) continue;
            patched[m] = m.shader;
            Swap(m, meadow);
        }
        if (patched.Count != before) Debug.Log("GRAFIK-PAKET3: lawn lamps on " + patched.Count + " lawn materials");
    }

    static void Restore()
    {
        if (patched.Count == 0) return;
        foreach (var pair in patched) if (pair.Key != null && pair.Key.shader == meadow) Swap(pair.Key, pair.Value);
        patched.Clear();
        Debug.Log("GRAFIK-PAKET3: lawn lamps off (game shader)");
    }

    // A new shader keeps the material's properties; its keywords (NEON_CANOPY_FAST) and queue are carried over.
    static void Swap(Material m, Shader shader)
    {
        var keywords = m.shaderKeywords;
        int queue = m.renderQueue;
        m.shader = shader;
        m.shaderKeywords = keywords;
        m.renderQueue = queue;
    }

    static FieldInfo[] Fields(Type type)
    {
        var list = new List<FieldInfo>();
        foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            if (f.FieldType == typeof(Material) || f.FieldType == typeof(Material[]) || f.FieldType == typeof(NeonCityGreenBank)) list.Add(f);
        return list.ToArray();
    }

    static void Load()
    {
        if (!started)
        {
            started = true;
            string path = Path.Combine(Application.streamingAssetsPath, "NeonStreet", "neonpaket3");
            if (!File.Exists(path)) { failed = true; Debug.LogWarning("GRAFIK-PAKET3: bundle missing " + path); return; }
            bundleRequest = AssetBundle.LoadFromFileAsync(path);
            return;
        }
        if (bundleRequest != null)
        {
            if (!bundleRequest.isDone) return;
            bundle = bundleRequest.assetBundle;
            bundleRequest = null;
            if (bundle == null) { failed = true; Debug.LogWarning("GRAFIK-PAKET3: bundle could not be opened"); return; }
            assetsRequest = bundle.LoadAllAssetsAsync<Shader>();
            return;
        }
        if (assetsRequest == null || !assetsRequest.isDone) return;
        var names = new List<string>();
        foreach (var asset in assetsRequest.allAssets)
        {
            if (asset != null) names.Add(asset.name);
            if (asset is Shader s && s.name == MeadowName) meadow = s;
            else if (asset is Shader p && p.name == PoolName) poolShader = p;
            else if (asset is Shader f && f.name == FacadeName) facade = f;
            else if (asset is Shader o && o.name == OvercastName) overcastSky = o;
            else if (asset is Shader r && r.name == RoadName) roadShader = r;
        }
        assetsRequest = null;
        Debug.Log("GRAFIK-PAKET3: bundle shaders " + string.Join(" | ", names));
        if (meadow != null && !meadow.isSupported) { Debug.LogWarning("GRAFIK-PAKET3: meadow shader not supported"); meadow = null; }
        if (poolShader != null && !poolShader.isSupported) { Debug.LogWarning("GRAFIK-PAKET3: lamp pool shader not supported"); poolShader = null; }
        if (facade != null && !facade.isSupported) { Debug.LogWarning("GRAFIK-PAKET3: facade shader not supported"); facade = null; }
        if (overcastSky != null && !overcastSky.isSupported) { Debug.LogWarning("GRAFIK-PAKET3: overcast sky shader not supported"); overcastSky = null; }
        if (roadShader != null && !roadShader.isSupported) { Debug.LogWarning("GRAFIK-PAKET3: road shader not supported"); roadShader = null; }
        if (meadow == null && poolShader == null && facade == null && overcastSky == null && roadShader == null) { failed = true; Debug.LogWarning("GRAFIK-PAKET3: no usable shader in the bundle"); return; }
        loaded = true;
        Debug.Log("GRAFIK-PAKET3: ready, lawn lamps " + (meadow != null) + ", lamp pools " + (poolShader != null) + ", night windows " + (facade != null) +
            ", overcast sky " + (overcastSky != null) + ", road rain " + (roadShader != null));
        // It may already rain: the day sky gets its cloud cover now, not only at the next change of the rain.
        if (overcastSky != null && rainCover > 0f) RainSky();
    }
}
