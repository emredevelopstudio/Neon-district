#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static partial class NeonNightLookValidation
{
    static class CaptureOptions
    {
        internal static readonly bool Enabled = Environment.GetCommandLineArgs().Contains("-neon-part-three");
        internal static readonly bool Fourth = Environment.GetCommandLineArgs().Contains("-neon-part-four");
    }
    static bool PartFour => CaptureOptions.Fourth;
    static bool PartThree => CaptureOptions.Enabled || PartFour;
    static GameObject oncoming;
    static readonly string[] Sites = { "Boulevard-Tag", "Osttor-Nacht", "Gleis-7", "Driftkai-Suedhafen" };
    static readonly bool ForecourtRoute = Environment.GetCommandLineArgs().Contains("-neon-forecourt-route");
    static int siteIndex = ForecourtRoute ? 2 : 0;
    static NeonExhaustFx.FlameRig[] photoPipes;
    static readonly bool TestDecals = Environment.GetCommandLineArgs().Contains("-neon-decal-cost");
    static UniversalRendererData yardRenderer;
    static ScriptableRendererData[] rendererList;
    static ScriptableRendererData originalRenderer;
    static DecalRendererFeature decalFeature;
    static GameObject skidMarks;
    static Material decalMaterial;
    static Texture2D skidMask;
    static E92GtsVisuals wheels;

    static void TickPartThree()
    {
        string site = PartFour && siteIndex == 1 ? "Gegenverkehr-Nacht" : Sites[siteIndex];
        if (stage == 1)
        {
            if (oncoming) UnityEngine.Object.Destroy(oncoming);
            lights.SetNight(siteIndex != 0);
            if (siteIndex == 0 || (PartFour && siteIndex == 1))
            {
                var road = NeonExactRoadLayout.Shared.Nearest(new Vector2(-922,610));
                Vector3 position = road.Position3D;
                if (NeonExactRoadProfiles.TrySampleOwner(road.Line.Id,road.StationMetres,0,out var profile))
                    position.y = profile.Height;
                PrepareForecourt(position + Vector3.up*.78f, Mathf.Atan2(road.TangentXZ.x,road.TangentXZ.y)*Mathf.Rad2Deg);
            }
            else if (siteIndex == 1) PrepareForecourt(NeonDestinations.EastGate.At(0,30,.78f),192f);
            else if (siteIndex == 2) PrepareForecourt(NeonDestinations.Meeting.At(22,96,.78f),115f);
            else PrepareForecourt(NeonDestinations.Drift.At(105,169,.78f),32f);
            stage = 2;
            nextFrame = Time.frameCount+4;
            return;
        }
        if (stage == 2)
        {
            if (NeonWorldLoading.IsLoading || !lights.SkyReflectionReady ||
                (NeonRingRuntime.Instance && NeonRingRuntime.Instance.EnvironmentLoading)) return;
            Require(NeonWorldLoading.Succeeded && RenderSettings.customReflectionTexture,site+" world and sky probe");
            if (PartFour && siteIndex == 1)
            {
                oncoming = new GameObject("QA oncoming car");
                var origin = carPosition + heading * new Vector3(-3.35f,0f,10f);
                if (Physics.Raycast(origin+Vector3.up*2,Vector3.down,out var hit,5,~0,QueryTriggerInteraction.Ignore))
                    origin.y = hit.point.y+.05f;
                oncoming.transform.SetPositionAndRotation(origin,heading*Quaternion.Euler(0,180,0));
                var guest = NeonDistrict.LivingCity.CityVehiclePresentation.Create(oncoming.transform,"traffic_golf_2025",4.3f,1.8f);
                Require(guest.ModelAvailable, "oncoming Golf");
                guest.Apply(0,0,false,0,false);
            }
            Require(uploads.isValid && Screen.width == 1920 && Screen.height == 1080,site+" recorder/resolution");
            Require(pipeline.upscalingFilter == UnityEngine.Rendering.Universal.UpscalingFilterSelection.STP,site+" STP");
            Near(pipeline.renderScale,.77f,site+" scale");
            if (siteIndex != 0) Near(RenderSettings.fogDensity,.0015f,"night fog");
            if (siteIndex >= 2 && photoPipes == null)
            {
                var outlets = VehicleNitro.ExhaustOutletPositions("bmw");
                photoPipes = outlets.Select(p => NeonExhaustFx.BuildFlame(comparisonCar.transform,p,NeonExhaustFx.Rearward,"QA overrun",1,true)).ToArray();
            }
            stage = 3;
        }
        string arm = stage == 4 ? "-Decals" : stage == 5 ? "-Kontrolle" : stage == 6 ? "-Wiederholung" : "";
        if (!SampleApproach(site+arm))
        {
            if (siteIndex >= 2 && sample > 0 && sample % 90 == 20) FirePhotoPipes();
            if (siteIndex >= 2 && sample > 275 && sample <= 360 && sample != lastBrakeFrame)
            {
                if (!wheels) wheels = comparisonCar.GetComponentInChildren<E92GtsVisuals>();
                Require(wheels, "active E92 wheel rig");
                wheels.UpdateBrakeHeat(.95f, 112f, .035f);
                lastBrakeFrame = sample;
            }
            return;
        }
        if (stage == 4)
        {
            SaveCameraFrame(Camera.main, site+"-Decalprobe");
            SetSkidMarks(false);
            sample = -SettleFrames;
            stage = 5;
            return;
        }
        if (stage == 5) { NextSite(); return; }
        if (ForecourtRoute && stage == 3 && !TestDecals)
        {
            sample = -SettleFrames;
            stage = 6;
            return;
        }
        SetForecourtView();
        var camera = Camera.main;
        if (siteIndex == 0)
            camera.transform.SetPositionAndRotation(carPosition+heading*new Vector3(1,1.05f,2.7f),heading*Quaternion.Euler(13,0,0));
        if (PartFour)
        {
            if (siteIndex == 1)
                camera.transform.SetPositionAndRotation(carPosition+heading*new Vector3(.7f,.72f,2.1f),heading*Quaternion.Euler(3,-9,0));
            CheckQualityCapture(camera,site);
        }
        SaveCameraFrame(camera,site);
        if (siteIndex >= 2 && !PartFour)
        {
            FirePhotoPipes();
            foreach (var pipe in photoPipes)
                pipe.body.Simulate(.035f,true,false,false);
            var position = carPosition + heading*new Vector3(2.25f,.63f,-4.25f);
            camera.transform.SetPositionAndRotation(position,Quaternion.LookRotation(carPosition+heading*new Vector3(0,.23f,-1.35f)-position));
            camera.fieldOfView = 43;
            SaveCameraFrame(camera,site+"-Auspuff");
            CaptureServiceBrake(camera, site);
            var disc = wheels.GetComponentsInChildren<MeshRenderer>().First(r => r.enabled && r.sharedMaterial && r.sharedMaterial.name.EndsWith(" thermal"));
            var properties = new MaterialPropertyBlock();
            disc.GetPropertyBlock(properties,0);
            Require(properties.GetVector("emissiveFactor").x > .12f && disc.sharedMaterial.IsKeywordEnabled("_EMISSIVE"), "hot E92 disc");
            // The four split meshes retain the shared model's complete vertex
            // buffer. Use this wheel's rolling pivot to frame its actual disc.
            var aim = disc.transform.parent.position;
            var axle = comparisonCar.transform.right * Mathf.Sign(Vector3.Dot(aim-carPosition,comparisonCar.transform.right));
            var offset = axle*1.15f + Vector3.up*.16f - comparisonCar.transform.forward*.22f;
            camera.transform.SetPositionAndRotation(aim+offset,Quaternion.LookRotation(-offset));
            camera.fieldOfView = 47;
            SaveCameraFrame(camera,site+"-Bremsscheibe");
            wheels.UpdateBrakeHeat(0,0,30f);
            disc.GetPropertyBlock(properties,0);
            Require(properties.GetVector("emissiveFactor").x == 0,"E92 disc cooled");
            SaveCameraFrame(camera,site+"-Bremsscheibe-kalt");
            if (TestDecals)
            {
                SetForecourtView();
                SetSkidMarks(true);
                sample = -SettleFrames;
                stage = 4;
                return;
            }
        }
        NextSite();
    }

    static void CheckQualityCapture(Camera camera,string site)
    {
        Require(camera.GetUniversalAdditionalCameraData().scriptableRenderer == pipeline.GetRenderer(siteIndex == 0 ? 3 : 2), site+" quality AO renderer");
        Require(pipeline.hdrColorBufferPrecision == HDRColorBufferPrecision._64Bits, site+" HDR buffer precision");
        if (siteIndex != 0)
            Require(pipeline.colorGradingMode == ColorGradingMode.HighDynamicRange && camera.GetUniversalAdditionalCameraData().dithering,
                site+" HDR night grade and dithering");
        var split = presentation.GetComponents<UnityEngine.Rendering.Volume>().Select(v=>v.sharedProfile)
            .Where(v=>v).SelectMany(v=>v.components).OfType<SplitToning>().Single();
        Require(split.active == (siteIndex != 0),site+" split toning");
        var lamps = comparisonCar.GetComponentsInChildren<Light>().Where(l=>l.type == LightType.Spot && l.enabled &&
            l.shadows == LightShadows.Soft && l.GetUniversalAdditionalLightData().additionalLightsShadowResolutionTier ==
            UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh).ToArray();
        Require(lamps.Length >= 2 && pipeline.additionalLightsShadowResolutionTierHigh == 2048 &&
            pipeline.additionalLightsShadowmapResolution == 4096,site+" player beam shadows");
        if (siteIndex == 0) return;
        var mirror = weather.GetComponent<NeonRoadMirror>().Target;
        Require(mirror && mirror.IsCreated() && mirror.width == camera.pixelWidth/2 &&
            mirror.height == camera.pixelHeight/2 && Shader.GetGlobalFloat("_NeonRoadMirrorActive") > .5f,
            site+" live planar reflection at half resolution");
        Debug.Log("ROAD MIRROR "+site+" "+mirror.width+"x"+mirror.height);
        var probe = weather.GetComponentsInChildren<ReflectionProbe>().Single(p=>p.name == NeonWeatherSystem.WetProbeName);
        Require(probe.texture && probe.texture.width == 512 && probe.timeSlicingMode ==
            UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.IndividualFaces,site+" completed 512 px wet capture");
        Require(bloom.dirtTexture.value && bloom.dirtIntensity.value>0,site+" lens scatter");
        if (siteIndex >= 2)
        {
            string yardName = siteIndex == 2 ? NeonDestinations.Meeting.Name : NeonDestinations.Drift.Name;
            var yard = UnityEngine.Object.FindObjectsByType<NeonDestinationPresentation>(FindObjectsSortMode.None)
                .Single(y=>y.name == yardName);
            var keyLights = (System.Collections.Generic.List<Light>)typeof(NeonDestinationPresentation)
                .GetField("keyLights",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(yard);
            Require(keyLights.Count == 2 && keyLights.All(l=>l && (!l.enabled || l.shadows == LightShadows.Soft)),
                site+" distance-switched main fixtures");
        }
        Debug.Log("QUALITY CAPTURE "+site+" probe="+probe.texture.width+" headlamps="+lamps.Length);
    }

    static int lastBrakeFrame;
    static void CaptureServiceBrake(Camera camera,string site)
    {
        var controller = comparisonCar.GetComponent<PrototypeCarController>();
        var brake = typeof(PrototypeCarController).GetField("braking",BindingFlags.NonPublic|BindingFlags.Instance);
        bool original = (bool)brake.GetValue(controller);
        try
        {
            controller.enabled = true;
            brake.SetValue(controller,true);
            var lamps = controller.GetComponent<NeonVehicleLightingSystem>();
            lamps.RefreshLights();
            controller.GetComponentInChildren<E92GtsLightVisuals>().SendMessage("LateUpdate");
            Require(lamps.BrakeLightsOn,"E92 service brake");
            SaveCameraFrame(camera,site+"-Bremslicht");
        }
        finally { brake.SetValue(controller,original); controller.enabled=false; }
    }

    static void CheckSpeedGrade()
    {
        var car = comparisonCar.GetComponent<PrototypeCarController>();
        var volumes = presentation.GetComponents<UnityEngine.Rendering.Volume>().Select(v=>v.sharedProfile)
            .Where(p=>p).SelectMany(p=>p.components).ToArray();
        var blur = volumes.OfType<MotionBlur>().Single();
        var fringe = volumes.OfType<ChromaticAberration>().Single();
        bool wasEnabled = car.enabled, wasKinematic = comparisonCar.isKinematic;
        var previousVelocity = comparisonCar.linearVelocity;
        try
        {
            presentation.ConfigureSpeedEffects(car,1f,1);
            car.enabled = true;
            comparisonCar.isKinematic = false;
            comparisonCar.linearVelocity = car.transform.forward * 50f;
            presentation.SendMessage("UpdateSpeedGrade");
            Require(blur.active && blur.intensity.value > 0 && fringe.active && fringe.intensity.value > 0,
                "camera blur and chromatic aberration at 180 km/h");
            comparisonCar.linearVelocity = Vector3.zero;
            presentation.SendMessage("UpdateSpeedGrade");
            Require(!blur.active && !fringe.active, "camera effects at rest");
        }
        finally
        {
            comparisonCar.linearVelocity = previousVelocity;
            comparisonCar.isKinematic = wasKinematic;
            car.enabled = wasEnabled;
        }
    }

    static void NextSite()
    {
        if (++siteIndex == Sites.Length)
        {
            if (rendererList != null) rendererList[0] = originalRenderer;
            if (PartFour)
            {
                CheckSpeedGrade();
                int previousLevel=QualitySettings.GetQualityLevel();
                try
                {
                    QualitySettings.SetQualityLevel(3,true);
                    NeonGraphicsQuality.Apply(3);
                    Camera.main.Render();
                    Require(!weather.GetComponent<NeonRoadMirror>().Target && Shader.GetGlobalFloat("_NeonRoadMirrorActive")==0,
                        "High bypasses planar camera and releases its render target");
                    Debug.Log("HIGH ROAD REFLECTION PASS");
                }
                finally
                {
                    QualitySettings.SetQualityLevel(previousLevel,true);
                    NeonGraphicsQuality.Apply(previousLevel);
                }
            }
            Debug.Log((PartFour ? "TEIL4 PLAY PASS " : "TEIL3 PLAY PASS ") + SystemInfo.graphicsDeviceName);
            Finish(0);
        }
        else stage = 1;
    }

    // Player-build renderer assets are never saved during this isolated cost trial.
    static void SetSkidMarks(bool active)
    {
        if (!decalFeature)
        {
            rendererList = (ScriptableRendererData[])typeof(UniversalRenderPipelineAsset)
                .GetField("m_RendererDataList",System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pipeline);
            originalRenderer = rendererList[0];
            yardRenderer = UnityEngine.Object.Instantiate((UniversalRendererData)originalRenderer);
            rendererList[0] = yardRenderer;
            decalFeature = ScriptableObject.CreateInstance<DecalRendererFeature>();
            var settings = new SerializedObject(decalFeature);
            settings.FindProperty("m_Settings.technique").enumValueIndex = 2; // ScreenSpace
            settings.FindProperty("m_Settings.screenSpaceSettings.normalBlend").enumValueIndex = 0;
            settings.FindProperty("m_Settings.maxDrawDistance").floatValue = 45f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            yardRenderer.rendererFeatures.Add(decalFeature);
            yardRenderer.SetDirty();
            decalMaterial = new Material(AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/Decal.mat"));
            skidMask = new Texture2D(32,64,TextureFormat.RGBA32,true);
            for (int y=0; y<64; y++) for(int x=0; x<32; x++)
            {
                float edge = Mathf.SmoothStep(0,1,Mathf.Min(x,31-x)*.23f)*Mathf.SmoothStep(0,1,Mathf.Min(y,63-y)*.09f);
                skidMask.SetPixel(x,y,new Color(.055f,.05f,.047f,.25f*edge));
            }
            skidMask.Apply(true,true);
            decalMaterial.SetTexture("Base_Map",skidMask);
            skidMarks = new GameObject("QA screen-space tyre marks");
            for (int i=0;i<2;i++)
            {
                var go = new GameObject("Tyre");
                go.transform.SetParent(skidMarks.transform,false);
                go.transform.localPosition = new Vector3(i==0 ? -.8f : .8f,.6f,3);
                go.transform.localRotation = Quaternion.Euler(90,0,0);
                var projector = go.AddComponent<DecalProjector>();
                projector.material = decalMaterial;
                projector.size = new Vector3(.28f,6f,2.8f);
                projector.drawDistance = 45;
                Require(projector.IsValid(),"screen-space projector material");
            }
        }
        skidMarks.transform.SetPositionAndRotation(carPosition,heading);
        skidMarks.SetActive(active);
        decalFeature.SetActive(active);
    }

    static void FirePhotoPipes()
    {
        UnityEngine.Random.State state = UnityEngine.Random.state;
        UnityEngine.Random.InitState(731);
        foreach (var pipe in photoPipes) NeonExhaustFx.Pop(pipe,1f,1f);
        UnityEngine.Random.state = state;
    }
}
#endif
