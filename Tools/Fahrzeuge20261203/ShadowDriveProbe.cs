using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

// Read-only observer for a hard-link copy of the Windows player (Tools/Tagesbild20261130/run_probe.py --observer).
// Fahrzeuge 2026-12-03: the player reported "the car is seen faintly a second time, as a shadow, while driving".
// Drives one fleet car (NEON_SHADOW_CAR, default porsche_911_gt2_rs) by day with the game's own chase camera and
// photographs it standing, at 60 and 120 km/h, then at 120 km/h without the daylight shadow hull
// (NeonCarShadowProxy), without the contact footprint and without any car shadow, to tell the sources apart.
public sealed class ShadowDriveProbe : MonoBehaviour
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    YieldInstruction end;
    string output;
    PrototypeCarController car;
    Rigidbody body;
    float driveKmh = -1f;

    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("Shadow drive probe");
        DontDestroyOnLoad(owner);
        owner.AddComponent<ShadowDriveProbe>();
    }

    void FixedUpdate()
    {
        if (driveKmh < 0f || body == null) return;
        var v = car.transform.forward * (driveKmh / 3.6f); v.y = body.linearVelocity.y;
        body.linearVelocity = v;
        body.angularVelocity = new Vector3(body.angularVelocity.x, 0f, body.angularVelocity.z);
    }

    IEnumerator Settle(int frames) { for (int i = 0; i < frames; i++) yield return end; }

    void Shot(string label)
    {
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, label + ".png"), image.EncodeToPNG());
        Destroy(image);
    }

    IEnumerator Photo(string label) { yield return Settle(6); Shot(label); }

    void Status(string label)
    {
        var proxy = Type.GetType("NeonCarShadowProxy, Assembly-CSharp");
        object casting = proxy?.GetProperty("Casting", Any)?.GetValue(null), tris = proxy?.GetProperty("HullTriangles", Any)?.GetValue(null);
        var sun = RenderSettings.sun;
        int footprints = 0, footprintsOn = 0;
        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true))
            if (r.name == "Contact shadow footprint") { footprints++; if (r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy) footprintsOn++; }
        var cam = Camera.main;
        Debug.Log("SHADOWDRIVE " + label + " kmh=" + car.SpeedKmh.ToString("F0", Inv) + " proxyCasting=" + casting + " hullTris=" + tris +
            " footprints=" + footprints + "/" + footprintsOn + " sunFwd=" + (sun ? sun.transform.forward.ToString("F2") : "-") +
            " sunShadows=" + (sun ? sun.shadows.ToString() : "-") + " camDist=" + (cam ? (cam.transform.position - car.transform.position).magnitude.ToString("F2", Inv) : "-") +
            " quality=" + QualitySettings.GetQualityLevel());
    }

    IEnumerator Drive(float kmh, Vector3 start, Quaternion heading, string label, int extraShots)
    {
        driveKmh = -1f;
        body.position = start; body.rotation = heading; car.transform.SetPositionAndRotation(start, heading);
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
        yield return Settle(20);
        driveKmh = kmh;
        float until = Time.time + 1.6f;
        while (Time.time < until) yield return end;
        Status(label);
        Shot(label);
        for (int i = 0; i < extraShots; i++) { yield return end; Shot(label + "-" + (char)('b' + i)); }
        driveKmh = -1f;
        body.linearVelocity = Vector3.zero;
    }

    IEnumerator Start()
    {
        end = new WaitForEndOfFrame();
        Application.runInBackground = true;
        output = Environment.GetEnvironmentVariable("NEON_CAPTURE_OUTPUT");
        for (int i = 0; i < 55; i++) yield return null;
        car = FindFirstObjectByType<PrototypeCarController>();
        if (!car || !NeonSaveSystem.IsDiagnosticRun) throw new Exception("Protected production scene required");
        int quality = int.TryParse(Environment.GetEnvironmentVariable("NEON_SHADOW_QUALITY"), out int q) ? q : 5;
        QualitySettings.SetQualityLevel(quality, true); NeonGraphicsQuality.Apply(quality);
        NeonWeatherSettings.SetRain(false);
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Any).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) villa.LeaveVilla();
        Time.timeScale = 1;
        body = car.GetComponent<Rigidbody>();
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        var traffic = FindAnyObjectByType<NeonDistrict.LivingCity.CityWorldTraffic>(); if (traffic != null) traffic.AutomaticPopulation = false;
        var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-929.147f, 664.172f));
        var dir = new Vector3(road.TangentXZ.x, 0, road.TangentXZ.y).normalized;
        Vector3 origin = road.Position3D + Vector3.up * .75f;
        Quaternion heading = Quaternion.LookRotation(dir);
        body.position = origin; body.rotation = heading; car.transform.SetPositionAndRotation(origin, heading); Physics.SyncTransforms();
        FindFirstObjectByType<NeonWorldStreamer>().player = car.transform;
        yield return NeonWorldLoading.Prepare(origin);
        if (!NeonWorldLoading.Succeeded) throw new Exception(NeonWorldLoading.Error);
        NeonWorldLoading.DismissCover(); NeonWorldLoading.ClearGarageLaunchCover(); NeonLaunchCover.Hide();
        var city = FindAnyObjectByType<NeonCityLighting>();
        city.SetNight(false);
        double until = Time.realtimeSinceStartupAsDouble + 35;
        do { yield return null; } while (!city.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < until);

        string id = Environment.GetEnvironmentVariable("NEON_SHADOW_CAR"); if (string.IsNullOrEmpty(id)) id = "porsche_911_gt2_rs";
        var selection = car.GetComponent<VillaVehicleSelection>();
        bool ok = (bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Any).Invoke(selection, new object[] { id, false });
        body.position = origin; body.rotation = heading; car.transform.SetPositionAndRotation(origin, heading); Physics.SyncTransforms();
        body.isKinematic = false;
        car.enabled = true; car.EngineRunning = true; car.ClearDriverInput();
        var follow = Camera.main.GetComponent<PrototypeFollowCamera>(); if (follow) follow.enabled = true;
        Debug.Log("SHADOWDRIVE car " + id + " ok=" + ok + " road=" + origin.ToString("F1") + " dir=" + dir.ToString("F2"));
        yield return Settle(30); yield return new WaitForSecondsRealtime(4f);   // donor parts, shadow hull (2 s stable)

        yield return Settle(90);
        if (Environment.GetEnvironmentVariable("NEON_SHADOW_MODE") == "taa2")
        {
            // TAA history share: .86 since 2026-12-01 (tremor fix), .12 before. The road behind the car is uncovered
            // every frame while driving; a long history keeps the car's dark lower edge on it as a faint copy.
            var presentation = FindAnyObjectByType<NeonGraphicsPresentation>();
            var history = typeof(NeonGraphicsPresentation).GetField("TaaHistory", Any);
            var aaField = typeof(NeonGraphicsPresentation).GetField("aa", Any);
            var apply = typeof(NeonGraphicsPresentation).GetMethod("ApplyCamera", Any);
            var data = Camera.main.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            float was = (float)history.GetValue(null); int wasAa = (int)aaField.GetValue(presentation);
            Debug.Log("SHADOWDRIVE taa2 history=" + was.ToString("F2", Inv) + " aa=" + wasAa + " mode=" + data.antialiasing + " blend=" + data.taaSettings.baseBlendFactor.ToString("F2", Inv));
            foreach (float share in new[] { was, .6f, .3f, .12f })
            {
                history.SetValue(null, share); apply.Invoke(presentation, null); yield return Settle(3);
                Debug.Log("SHADOWDRIVE taa2 set " + share.ToString("F2", Inv) + " -> blend=" + data.taaSettings.baseBlendFactor.ToString("F2", Inv) + " mode=" + data.antialiasing);
                yield return Drive(120f, origin, heading, "5" + (share == was ? "1" : share > .5f ? "2" : share > .2f ? "3" : "4") + "-Fahrt-120-TAA-Verlauf-" + Mathf.RoundToInt(share * 100) + "pct", 0);
            }
            history.SetValue(null, was);
            aaField.SetValue(presentation, 3); apply.Invoke(presentation, null); yield return Settle(3);
            Debug.Log("SHADOWDRIVE taa2 smaa mode=" + data.antialiasing);
            yield return Drive(120f, origin, heading, "55-Fahrt-120-SMAA-statt-TAA", 0);
            aaField.SetValue(presentation, wasAa); apply.Invoke(presentation, null);
            Debug.Log("ShadowDriveProbe COMPLETE");
            Application.Quit();
            yield break;
        }
        if (Environment.GetEnvironmentVariable("NEON_SHADOW_MODE") == "upscale")
        {
            // Temporal upscaler (STP) or a screen-space renderer feature (SSAO) keeping the car's old lower outline?
            var pipeline = UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
            var data = Camera.main.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var renderer = data.scriptableRenderer;
            var list = typeof(UnityEngine.Rendering.Universal.ScriptableRenderer).GetProperty("rendererFeatures", Any)?.GetValue(renderer) as System.Collections.IList;
            var names = new System.Text.StringBuilder();
            if (list != null) foreach (UnityEngine.Rendering.Universal.ScriptableRendererFeature feature in list) names.Append(feature.name).Append('=').Append(feature.isActive).Append(' ');
            Debug.Log("SHADOWDRIVE upscale renderScale=" + pipeline.renderScale.ToString("F2", Inv) + " filter=" + pipeline.upscalingFilter + " aa=" + data.antialiasing +
                " features: " + names);
            yield return Drive(120f, origin, heading, "41-Fahrt-120-wie-im-Spiel", 0);
            float scale = pipeline.renderScale; var filter = pipeline.upscalingFilter;
            pipeline.renderScale = 1f; pipeline.upscalingFilter = UnityEngine.Rendering.Universal.UpscalingFilterSelection.Linear; yield return Settle(5);
            yield return Drive(120f, origin, heading, "42-Fahrt-120-volle-Aufloesung-ohne-STP", 0);
            pipeline.renderScale = scale; pipeline.upscalingFilter = filter; yield return Settle(5);
            if (list != null)
                foreach (UnityEngine.Rendering.Universal.ScriptableRendererFeature feature in list)
                    if (feature.name.IndexOf("Occlusion", StringComparison.OrdinalIgnoreCase) >= 0 || feature.GetType().Name.IndexOf("Occlusion", StringComparison.OrdinalIgnoreCase) >= 0)
                    { feature.SetActive(false); Debug.Log("SHADOWDRIVE aus: " + feature.name); }
            yield return Settle(5);
            yield return Drive(120f, origin, heading, "43-Fahrt-120-ohne-SSAO", 0);
            if (list != null)
                foreach (string part in new[] { "Sunlight through silhouettes", "Street weathering", "Exterior light meter" })
                {
                    foreach (UnityEngine.Rendering.Universal.ScriptableRendererFeature feature in list) if (feature.name == part) feature.SetActive(false);
                    yield return Settle(5);
                    yield return Drive(120f, origin, heading, "44-Fahrt-120-ohne-SSAO-und-" + part.Replace(' ', '-'), 0);
                    foreach (UnityEngine.Rendering.Universal.ScriptableRendererFeature feature in list) if (feature.name == part) feature.SetActive(true);
                }
            driveKmh = -1f; body.position = origin; body.rotation = heading; car.transform.SetPositionAndRotation(origin, heading);
            body.linearVelocity = body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
            yield return Settle(90); Status("Stand-ohne-SSAO"); yield return Photo("45-Stand-ohne-SSAO");
            Debug.Log("ShadowDriveProbe COMPLETE");
            Application.Quit();
            yield break;
        }
        if (Environment.GetEnvironmentVariable("NEON_SHADOW_MODE") == "blur")
        {
            // Motion blur "Niedrig" (default from quality 3) runs CameraOnly: the chase camera moves with the car,
            // so the car itself is blurred as if it were scenery and its dark lower edge smears out onto the road.
            var gs = NeonGameSettings.Instance;
            var field = typeof(NeonGameSettings).GetField("motionBlur", Any);
            int was = Convert.ToInt32(field.GetValue(gs));
            void Set(int level)
            {
                field.SetValue(gs, level);
                typeof(NeonGameSettings).GetMethod("ApplyMotionBlur", Any)?.Invoke(gs, null);
                typeof(NeonGameSettings).GetMethod("ApplyGraphicsOptions", Any)?.Invoke(gs, null);
            }
            Debug.Log("SHADOWDRIVE blur setting=" + was);
            Set(1); yield return Settle(5);
            yield return Drive(120f, origin, heading, "31-Fahrt-120-Bewegungsunschaerfe-Niedrig", 1);
            Set(0); yield return Settle(5);
            yield return Drive(120f, origin, heading, "32-Fahrt-120-Bewegungsunschaerfe-Aus", 0);
            Set(3); yield return Settle(5);
            yield return Drive(120f, origin, heading, "33-Fahrt-120-Bewegungsunschaerfe-Hoch", 0);
            Set(was);
            Debug.Log("ShadowDriveProbe COMPLETE");
            Application.Quit();
            yield break;
        }
        if (Environment.GetEnvironmentVariable("NEON_SHADOW_MODE") == "taa")
        {
            // Ghost outline around the car's lower rear while driving: temporal AA history or motion blur?
            var data = Camera.main.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var aa = data.antialiasing; var taaQuality = data.taaSettings.quality;
            int blur = 0; var gs = NeonGameSettings.Instance;
            var blurField = typeof(NeonGameSettings).GetField("motionBlur", Any); if (gs != null && blurField != null) blur = Convert.ToInt32(blurField.GetValue(gs));
            Debug.Log("SHADOWDRIVE taa aa=" + aa + " taaQuality=" + taaQuality + " motionBlurSetting=" + blur + " depthTexture=" + data.requiresDepthTexture);
            yield return Drive(120f, origin, heading, "21-Fahrt-120-wie-im-Spiel", 1);
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None; yield return Settle(5);
            yield return Drive(120f, origin, heading, "22-Fahrt-120-ohne-Kantenglaettung", 0);
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing; yield return Settle(5);
            yield return Drive(120f, origin, heading, "23-Fahrt-120-SMAA", 0);
            data.antialiasing = aa; yield return Settle(5);
            Debug.Log("ShadowDriveProbe COMPLETE");
            Application.Quit();
            yield break;
        }
        if (Environment.GetEnvironmentVariable("NEON_SHADOW_MODE") == "nass")
        {
            // "Nach dem Regen": the road looks almost dry but is still wet enough for the planar road mirror.
            float level = float.TryParse(Environment.GetEnvironmentVariable("NEON_SHADOW_WETLEVEL"), System.Globalization.NumberStyles.Float, Inv, out float wl) ? wl : .2f;
            NeonWeatherSettings.AfterRainLevel = level; NeonWeatherSettings.TestAfterRain = true;
            double wetUntil = Time.realtimeSinceStartupAsDouble + 40;
            while (NeonWeatherSystem.Instance.SurfaceWetness < level * .95f && Time.realtimeSinceStartupAsDouble < wetUntil) yield return null;
            var mirrorSwitch = typeof(NeonGraphicsQuality).GetField("RoadMirror", Any);
            Debug.Log("SHADOWDRIVE nass wetness=" + NeonWeatherSystem.Instance.SurfaceWetness.ToString("F2", Inv) + " mirrorWet=" + typeof(NeonWeatherSystem).GetProperty("MirrorWet", Any)?.GetValue(NeonWeatherSystem.Instance));
            Status("Nass-Stand"); yield return Photo("11-Nass-Stand");
            yield return Drive(120f, origin, heading, "12-Nass-Fahrt-120", 1);
            mirrorSwitch.SetValue(null, false); yield return Settle(5);
            Status("Nass-ohne-Spiegel"); yield return Photo("13-Nass-Stand-ohne-Spiegelung");
            yield return Drive(120f, origin, heading, "14-Nass-Fahrt-120-ohne-Spiegelung", 0);
            mirrorSwitch.SetValue(null, true);
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == "Contact shadow footprint") r.forceRenderingOff = true;
            yield return Drive(120f, origin, heading, "15-Nass-Fahrt-120-ohne-Bodenschatten", 0);
            Debug.Log("ShadowDriveProbe COMPLETE");
            Application.Quit();
            yield break;
        }
        Status("Stand"); yield return Photo("01-Stand");
        yield return Drive(60f, origin, heading, "02-Fahrt-60", 0);
        yield return Drive(120f, origin, heading, "03-Fahrt-120", 2);

        var proxy = Type.GetType("NeonCarShadowProxy, Assembly-CSharp")?.GetField("Enabled", Any);
        proxy?.SetValue(null, false);
        yield return Settle(10);
        yield return Drive(120f, origin, heading, "04-Fahrt-120-ohne-Ersatzschatten", 0);

        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == "Contact shadow footprint") r.forceRenderingOff = true;
        yield return Drive(120f, origin, heading, "05-Fahrt-120-ohne-Ersatzschatten-und-Bodenschatten", 0);
        foreach (var r in car.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == "Contact shadow footprint") r.forceRenderingOff = false;

        proxy?.SetValue(null, true);
        var all = car.GetComponentsInChildren<Renderer>(true);
        var before = new UnityEngine.Rendering.ShadowCastingMode[all.Length];
        for (int i = 0; i < all.Length; i++) { before[i] = all[i].shadowCastingMode; all[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
        proxy?.SetValue(null, false);
        yield return Settle(10);
        yield return Drive(120f, origin, heading, "06-Fahrt-120-ohne-jeden-Autoschatten", 0);
        for (int i = 0; i < all.Length; i++) if (all[i]) all[i].shadowCastingMode = before[i];
        proxy?.SetValue(null, true);

        Debug.Log("ShadowDriveProbe COMPLETE");
        Application.Quit();
    }
}
