#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Runs the actual open world with isolated preferences and a disposable save.
[InitializeOnLoad]
public static partial class NeonNightLookValidation
{
    const string Running = "NeonDistrict.NightLook.Validation";
    static int stage, nextFrame;
    static bool careerRequested;
    static double deadline;
    static NeonCityLighting lights;
    static NeonGraphicsPresentation presentation;
    static NeonWeatherSystem weather;
    static ColorAdjustments grade;
    static Bloom bloom;
    static UniversalRenderPipelineAsset pipeline;
    static EditorWindow gameView;

    [InitializeOnLoadMethod]
    static void RefreshIsolatedGameView()
    {
        var args = Environment.GetCommandLineArgs();
        if (!args.Contains("-neon-qa-game-view") || !args.Contains("-neon-ui-isolated")) return;
        EditorApplication.update += () =>
        {
            if (!Application.isPlaying) return;
            if (!gameView) gameView = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
            gameView.Repaint();
            EditorApplication.QueuePlayerLoopUpdate();
        };
    }

    static NeonNightLookValidation() => EditorApplication.playModeStateChanged += state =>
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
        // Keep both legs on the assemblies and assets loaded for this isolated run.
        if (ComparisonFolder != null)
        {
            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();
        }
        if (ComparisonFolder != null)
        {
            SessionState.SetBool(Running+".ShaderLog",GraphicsSettings.logWhenShaderIsCompiled);
            GraphicsSettings.logWhenShaderIsCompiled=true;
        }
        deadline = EditorApplication.timeSinceStartup + 300;
        EditorApplication.update += Tick;
    };

    static void CheckWorldRenderer(UniversalRendererData data, RenderingMode mode, float strength, bool halfResolution)
    {
        Require(data && data.renderingMode == mode, "world rendering path");
        var features = data.rendererFeatures;
        Require(features.Any(f => f && f.isActive && f.GetType().Name == "DecalRendererFeature") &&
            features.Any(f => f && f.isActive && f.name == "Exterior light meter"), "weathering and exterior metering");
        var feature = features.SingleOrDefault(f => f && f.GetType().Name == "ScreenSpaceAmbientOcclusion");
        if (strength == 0) { Require(!feature, "budget renderer omits SSAO"); return; }
        Require(feature && feature.isActive, "active contact shadows");
        var settings = new SerializedObject(feature);
        Require(settings.FindProperty("m_Settings.Downsample").boolValue == halfResolution &&
            Mathf.Approximately(settings.FindProperty("m_Settings.Intensity").floatValue,strength), "contact shadow resolution and strength");
    }

    public static void CheckGraphicsAssets()
    {
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/NeonDistrictPrototype/Rendering/PrototypeRenderer.asset");
        var asset = (UniversalRenderPipelineAsset)GraphicsSettings.defaultRenderPipeline;
        Require(asset.colorGradingMode == ColorGradingMode.HighDynamicRange, "player build includes HDR grading variant");
        Require(asset.rendererDataList.Length == 5 && asset.rendererDataList[0] == renderer, "world renderer bindings");
        CheckWorldRenderer(renderer, RenderingMode.ForwardPlus, .55f, true);
        CheckWorldRenderer(asset.rendererDataList[1] as UniversalRendererData, RenderingMode.Forward, 0, false);
        CheckWorldRenderer(asset.rendererDataList[2] as UniversalRendererData, RenderingMode.ForwardPlus, .85f, false);
        CheckWorldRenderer(asset.rendererDataList[3] as UniversalRendererData, RenderingMode.Forward, 1.05f, false);
        CheckWorldRenderer(asset.rendererDataList[4] as UniversalRendererData, RenderingMode.Forward, .65f, true);
        var sky = Resources.Load<Material>("ExteriorPack/Sky/LateAfternoon");
        Require(sky && sky.GetTexture("_DayCloudLight") && sky.GetTexture("_HorizonProfiles"), "daylight panorama layers");
        Require(NeonGraphicsQuality.WetResolution(3,32) == 32 && NeonGraphicsQuality.WetResolution(4,32) == 256 &&
            NeonGraphicsQuality.WetResolution(5,32) == 512, "wet reflection tiers");
        for (int level = 0; level < 6; level++)
        {
            Require(NeonGraphicsQuality.WorldRenderer(level, true) == (level >= 4 ? 2 : level == 3 ? 0 : -1), "night preset " + level);
            Require(NeonGraphicsQuality.WorldRenderer(level, false) == (level >= 4 ? 3 : level == 3 ? 4 : -1), "day preset " + level);
            Require(NeonGraphicsQuality.WorldRenderer(level, false, true) == -1, "interior preset " + level);
        }
        try
        {
            NeonGraphicsQuality.PerformanceMode = true;
            Require(NeonGraphicsQuality.WorldRenderer(5,true) == 0 && NeonGraphicsQuality.WetResolution(4,32) == 32,
                "performance override on both quality tiers");
        }
        finally { NeonGraphicsQuality.PerformanceMode = false; }
        Require(Resources.Load<Texture2D>("NeonGraphics/LensScatter"), "bloom lens scatter texture");
        var nav = Resources.Load<TextAsset>("NeonMap/ExactNavigationInputs");
        var saved = JsonUtility.FromJson<NeonEuropeanRoadNetwork.ExactInputManifest>(nav.text);
        Require(NeonExactNavigationBakeTool.CreateInputManifest().sourceRevision == NeonEuropeanRoadNetwork.ExactProducerInputsDigest(saved), "navigation producer and runtime geometry inputs");
        if (CheckEmitters) Debug.Log("NIGHT NAVIGATION REVISION " + NeonEuropeanRoadNetwork.ExactProducerInputsDigest(saved));
        var parks = Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);
        Require(parks && NeonMapNaturalAssetValidation.GeometryHash(parks) == parks.geometrySha256, "published park mesh/material/placement geometry");
        foreach (string name in new[]{"Assets/Resources/Weather/YardMist.shader", "Assets/Resources/NeonRoads/RoadAsphaltWorld.shader", "Assets/Resources/NeonLandscape/GroundWorld.shader",
            "Assets/Resources/NeonMapFacade/MapFacadePbr.shader", "Assets/Resources/NeonMapFacade/MapFacadeDistantWindows.shader"})
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(name);
            Require(shader && ShaderUtil.GetShaderMessages(shader).All(m => m.severity != UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error), name);
        }
        if (CheckEmitters)
        {
            var lightMaterial=Resources.Load<Material>("Weather/NightEmitters");
            Require(lightMaterial && lightMaterial.shader.isSupported && lightMaterial.passCount == 1 &&
                ShaderUtil.GetShaderMessages(lightMaterial.shader).All(m => m.severity != UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error), "night emitter shader");
        }
        Require(NeonWeatherSystem.AdvanceWetness(0,1,24) == 1 && NeonWeatherSystem.AdvanceWetness(1,0,180) == 0 && NeonWeatherSystem.GripMultiplier(0) == 1, "wet/dry physics");
        var baked = Resources.Load<NeonExactNavigationBake>("NeonMap/ExactNavigationBake");
        const string kit = "Assets/Art/NeonModernCity20261116/Candidate02/Materials/";
        foreach (var path in new[]{kit+"neo_clean_white_stucco.mat",kit+"neo_graphite_concrete.mat",
            kit+"neo_ribbed_steel.mat","Assets/Resources/NeonMapFacade/FrontBrick.mat",
            kit+"neo_reflective_blue_glass.mat",kit+"neo_reflective_silver_glass.mat"})
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Require(material && material.shader.isSupported, path);
            if (material.shader.name == "NeonDistrict/MapFacade/PBR")
            {
                Require(material.IsKeywordEnabled("_NEON_FACADE_SCAN"), path + " scan variant");
                foreach (var slot in new[]{"_DetailAlbedoMap","_WallDetailNormal","_WallDetailArm"})
                {
                    var map = material.GetTexture(slot);
                    Require(map && map.width == 2048 && map.height == 2048, path + " " + slot);
                    var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(map));
                    Require(importer.sRGBTexture == (slot == "_DetailAlbedoMap") &&
                        (importer.textureType == TextureImporterType.NormalMap) == (slot == "_WallDetailNormal"), path + " texture encoding");
                }
            }
            else Require(material.shader.name == "NeonDistrict/MapFacade/Rooms" && material.GetTexture("_RoomAtlas"), path + " room atlas");
            for (int pass = 0; pass < material.passCount; pass++) ShaderUtil.CompilePass(material, pass, true);
            Require(!ShaderUtil.ShaderHasError(material.shader), path + " shader compilation");
        }
        foreach (var time in new[]{"Day","Night"})
        {
            var probes = Resources.Load<Texture2D>("NeonMapFacade/Irradiance/" + time);
            Require(probes && probes.width == 396 && probes.height == 1188 && probes.mipmapCount == 1, time + " diffuse probe atlas");
        }
        Require(baked, "published navigation bake");
        NeonEuropeanRoadNetwork.ValidateExactBakeInputs(baked, nav.text, false, baked.candidateTest);
        NeonEuropeanRoadNetwork.RestoreExactBake(baked); // also verifies the point-bit geometry digest
        Debug.Log("Graphics navigation PASS " + NeonEuropeanRoadNetwork.ExactProducerInputsDigest(saved));
    }

    public static void Run()
    {
        Require(Environment.GetCommandLineArgs().Contains("-neon-ui-isolated"), "isolated editor required");
        CheckGraphicsAssets();
        SessionState.SetString("NeonDistrict.MapUi.SavePath", Path.GetFullPath("Library/Nachtlook-20261124/Isolation/" + Guid.NewGuid().ToString("N") + "/save.json"));
        if (PartThree)
        {
            var save = SessionState.GetString("NeonDistrict.MapUi.SavePath", "");
            Directory.CreateDirectory(Path.GetDirectoryName(save));
            File.Copy("Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json", save);
        }
        SessionState.SetBool("NeonDistrict.MapUi.Isolated", true);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(Running, true);
        PlayModeWindow.SetViewType(PlayModeWindow.PlayModeViewTypes.GameView);
        PlayModeWindow.SetCustomRenderingResolution(1920,1080,"Neon District Ultra 1080p");
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        EditorApplication.isPlaying = true;
    }
    static void Require(bool value, string name)
    {
        if (!value) throw new InvalidOperationException(name);
    }
    static void Near(float value, float expected, string name) =>
        Require(Mathf.Abs(value - expected) < .0002f, $"{name}: {value} / {expected}");
    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException($"Night look stage {stage}, loading={NeonWorldLoading.Stage}, timeScale={Time.timeScale}, sheltered={weather?.CameraSheltered}, captures={weather?.ReflectionCaptures}");
            if (!Application.isPlaying || Time.frameCount < nextFrame) return;
            if (stage == 0)
            {
                if (!careerRequested)
                {
                    var menu = UnityEngine.Object.FindFirstObjectByType<NeonPauseMenu>();
                    if (!menu || !menu.MainMenuOpen || !NeonSaveSystem.Instance) return;
                    careerRequested = true;
                    deadline = EditorApplication.timeSinceStartup + 600;
                    Debug.Log("NACHTLOOK: starting isolated career from main menu");
                    menu.SendMessage("LoadGarageSave");
                    return;
                }
                if ((!PartThree && NeonFirstDrive.Active == null) || !NeonSaveSystem.SessionRunning || NeonPauseMenu.IsPaused || NeonWorldLoading.IsLoading || NeonSaveSystem.PositionRestoreActive) return;
                lights = UnityEngine.Object.FindFirstObjectByType<NeonCityLighting>();
                weather = NeonWeatherSystem.Instance;
                presentation = UnityEngine.Object.FindFirstObjectByType<NeonGraphicsPresentation>();
                if (!lights || !weather || !presentation || !Camera.main) return;
                var walker = UnityEngine.Object.FindFirstObjectByType<GarageFirstPerson>();
                if (!walker || (walker.IsOnFoot && !walker.TryEnterNearbyVehicle(false))) return;
                Require(NeonExactRoadActivation.Enabled && NeonEuropeanRoadNetwork.Shared.Lanes.Count > 0, "open-world navigation");
                QualitySettings.SetQualityLevel(5, true);
                NeonGraphicsQuality.Apply(5);
                if (PartThree) presentation.ConfigureFrameBudget(false);
                pipeline = (UniversalRenderPipelineAsset)QualitySettings.renderPipeline;
                pipeline.msaaSampleCount = 1; pipeline.renderScale = .77f; pipeline.upscalingFilter = UpscalingFilterSelection.STP;
                presentation.Configure(100,100,true,6,2,false);
                NeonWeatherSettings.SetRain(false); NeonWeatherSettings.SetFog(false);
                lights.SetNight(false);
                var profiles = presentation.GetComponents<Volume>().Select(v => v.sharedProfile).Where(v => v != null).ToArray();
                grade = profiles.SelectMany(v => v.components).OfType<ColorAdjustments>().First();
                bloom = profiles.SelectMany(v => v.components).OfType<Bloom>().First();
            }
            else if (PartThree) { TickPartThree(); return; }
            else if (stage == 1)
            {
                Near(grade.postExposure.value,.5f,"day exposure"); Near(grade.contrast.value,4f,"day contrast");
                Near(grade.saturation.value,10f,"day saturation"); Near(bloom.intensity.value,.13f,"day bloom");
                Near(Shader.GetGlobalFloat("_NeonNightPavementWetness"),0,"dry day");
                Require(!RenderSettings.fog,"clear day fog");
                lights.SetNight(true);
            }
            else if (stage == 2)
            {
                Near(grade.postExposure.value,.30f,"outdoor night EV"); Near(grade.contrast.value,12,"night contrast");
                Near(grade.saturation.value,11,"night saturation"); Near(bloom.intensity.value,.58f,"night bloom");
                Near(bloom.threshold.value,1.08f,"threshold"); Near(bloom.scatter.value,.75f,"scatter");
                Require(Camera.main.GetUniversalAdditionalCameraData().scriptableRenderer == pipeline.GetRenderer(2),"active clustered game camera");
                Require(RenderSettings.fog && RenderSettings.fogMode == FogMode.ExponentialSquared,"night Exp2");
                Near(RenderSettings.fogDensity,.0015f,"clear night density"); Near(Shader.GetGlobalFloat("_NeonNightPavementWetness"),NeonGraphicsQuality.PremiumSurfacesActive ? .64f : .50f,"residual road moisture");
                Near(weather.CurrentRain,0f,"dry night precipitation");
                NeonWeatherSettings.SetFogPercent(100); NeonWeatherSettings.SetFog(true);
                presentation.Configure(100,100,false,6,2,false);
            }
            else if (stage == 3)
            {
                Near(bloom.intensity.value,.12f,"Ultra minimum"); Near(RenderSettings.fogDensity,.008f,"explicit weather");
                NeonWeatherSettings.SetFog(false); lights.SetNight(false);
            }
            else if (stage == 4)
            {
                Near(grade.postExposure.value,.5f,"return to day"); Near(bloom.threshold.value,1.2f,"day threshold");
                Near(bloom.intensity.value,0f,"day menu bloom off"); Near(bloom.scatter.value,.55f,"day scatter");
                Require(Camera.main.GetUniversalAdditionalCameraData().scriptableRenderer == pipeline.GetRenderer(3),"full resolution daylight AO");
                presentation.Configure(100,100,true,6,2,false);
                lights.SetNight(true);
                if (ComparisonFolder == null) PrepareForecourt(NeonDestinations.Meeting.At(11,94,.78f),112f);
                else PrepareForecourt(NeonDestinations.Meeting.At(22,96,.78f),115f);
            }
            else if (stage == 5 || stage == 7)
            {
                if (NeonWorldLoading.IsLoading) return;
                Require(NeonWorldLoading.Succeeded, "forecourt streaming: " + NeonWorldLoading.Error);
                if (CheckEmitters) Debug.Log("NIGHT STREAM READY stage=" + stage);
                deadline = EditorApplication.timeSinceStartup + 90;
                stage++; nextFrame = Time.frameCount + 32; return;
            }
            else if (stage == 6)
            {
                if (Shader.GetGlobalFloat("_NeonWeatherReflectionStrength") < .9f) return;
                if (!SampleApproach("Gleis-7")) return;
                CaptureForecourt("Gleis-7");
                if (ComparisonFolder != null) CaptureForecourt("Gleis-7-Lack",true);
                PrepareForecourt(NeonDestinations.Drift.At(105,169,.78f),32f);
            }
            else if (stage == 8)
            {
                if (Shader.GetGlobalFloat("_NeonWeatherReflectionStrength") < .9f) return;
                if (!SampleApproach("Driftkai-Suedhafen")) return;
                CaptureForecourt("Driftkai-Suedhafen");
                if (CheckEmitters)
                {
                    var sign = Resources.Load<NeonMapFacadeBank>(NeonMapFacadeBank.ResourcePath).signs.OrderBy(s => s.center.sqrMagnitude).First();
                    PrepareForecourt(sign.center + Vector3.right*7, 90);
                    stage++; nextFrame = Time.frameCount+12; return;
                }
                Debug.Log("NACHTLOOK PLAY PASS: Open world, both forecourts, actual URP renderer, six preset bindings, day/night/day grade, rain-free moisture and Exp2 weather");
                Finish(0); return;
            }
            else
            {
                if (NeonWorldLoading.IsLoading) return;
                Require(NeonWorldLoading.Succeeded,"main road streaming");
                if (!CheckProbe("Hauptstrasse",true)) return;
                CheckCoats();
                Debug.Log("NACHTLOOK PLAY PASS: day/night, E92 and R34, local probe at both yards and on a signed city street");
                Finish(0); return;
            }
            stage++; nextFrame = Time.frameCount + 8;
        }
        catch (Exception error) { Debug.LogException(error); Finish(1); }
    }
    static Vector3 carPosition;
    static Quaternion heading;
    static void PrepareForecourt(Vector3 position, float yaw)
    {
        carPosition = position;
        heading = Quaternion.Euler(0,yaw,0);
        var car = UnityEngine.Object.FindFirstObjectByType<PrototypeCarController>(FindObjectsInactive.Include);
        var body = car.GetComponent<Rigidbody>();
        car.enabled = false; body.isKinematic = true;
        body.position = position; body.rotation = heading;
        car.transform.SetPositionAndRotation(position,heading);
        PrepareComparison(car);
        var lamps = car.GetComponent<NeonVehicleLightingSystem>();
        if (lamps)
        {
            lamps.ResetForVehicleSelection();
            lamps.SetControls(false,false,false,true,false);
            lamps.RefreshLights();
        }
        Physics.SyncTransforms();
        var follow = Camera.main.GetComponent<PrototypeFollowCamera>();
        if (follow) follow.enabled = false;
        SetForecourtView();
        presentation.StartCoroutine(NeonWorldLoading.Prepare(position));
        // The first Forward+ shader compilation in the editor is synchronous.
        // Give the streaming system its normal warm-up before timing the capture.
        deadline = EditorApplication.timeSinceStartup + 900;
        Debug.Log("NACHTLOOK: streaming forecourt at " + position);
    }
    static void SetForecourtView()
    {
        var camera = Camera.main;
        camera.transform.SetPositionAndRotation(carPosition - heading * Vector3.forward * 5.6f + Vector3.up * 1.65f,
            heading * Quaternion.Euler(4,0,0));
        camera.fieldOfView = 57;
    }
    static void CaptureForecourt(string name, bool detail = false)
    {
        SetForecourtView();
        var camera = Camera.main;
        if (detail)
        {
            var position=carPosition + heading*new Vector3(-5.1f,1.32f,-4.15f);
            var aim=carPosition + heading*new Vector3(-.85f,.28f,2.4f);
            camera.transform.SetPositionAndRotation(position,Quaternion.LookRotation(aim-position));
            camera.fieldOfView=48;
        }
        Near(Shader.GetGlobalFloat("_NeonNightPavementWetness"),NeonGraphicsQuality.PremiumSurfacesActive ? .64f : .50f,name + " night paving");
        Near(weather.CurrentRain,0f,name + " no rain");
        Require(camera.GetUniversalAdditionalCameraData().scriptableRenderer == pipeline.GetRenderer(2), name + " Forward+ and AO");
        Require(Shader.GetGlobalTexture("_NeonWeatherReflection") != null, name + " local pavement reflection");
        SaveCameraFrame(camera,name);
    }
    static void SaveCameraFrame(Camera camera,string name)
    {
        var target = RenderTexture.GetTemporary(1920,1080,24,RenderTextureFormat.ARGB32);
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        var image = new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
            var folder = ComparisonFolder ?? Path.GetFullPath("Library/Nachtlook-20261124");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder,name + ".png"),image.EncodeToPNG());
            Debug.Log("NACHTLOOK: captured " + name);
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.DestroyImmediate(image);
        }
    }
    static void Finish(int result)
    {
        EditorApplication.update -= Tick;
        if (trianglesRecorder.Valid) trianglesRecorder.Dispose();
        if (drawsRecorder.Valid) drawsRecorder.Dispose();
        if (ComparisonFolder != null)
        {
            AssetDatabase.AllowAutoRefresh();
            EditorApplication.UnlockReloadAssemblies();
        }
        if (ComparisonFolder != null)
        {
            GraphicsSettings.logWhenShaderIsCompiled=SessionState.GetBool(Running+".ShaderLog",false);
            SessionState.EraseBool(Running+".ShaderLog");
        }
        SessionState.EraseBool(Running);
        EditorApplication.Exit(result);
    }
}
#endif
