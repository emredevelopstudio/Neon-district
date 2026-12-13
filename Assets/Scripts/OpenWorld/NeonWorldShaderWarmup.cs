using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using NeonDistrict.LivingCity;
using Object = UnityEngine.Object;

// Prepare production materials with small, real URP draws behind the cover.
// Cache only completed draws, per active pipeline and vertex layout.
public static partial class NeonWorldShaderWarmup
{
    const int Layer = 31;
    const int BatchSize = 32;
    static readonly Dictionary<RenderPipelineAsset, HashSet<string>> Prepared = new();
    static readonly string[] WeatherShaders = { "Weather/WeatherParticle", "Weather/WetGlass", "Weather/VehicleBeads" };
    public static bool Ready { get; private set; }
    public static string Error { get; private set; }
    public static float Progress { get; private set; }

    struct Draw
    {
        public string key;
        public Mesh mesh;
        public Material material;
        public int submesh;
        public bool instanced;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { Prepared.Clear(); Ready = false; Error = null; Progress = 0; LastNativeBanks=LastNativePairs=LastNativeMissingBanks=LastQueuedLayouts=LastInstancedLayouts=0; }

    public static IEnumerator Prepare(PrototypeCarController car, NeonWorldStreamer streamer)
    {
        Ready = false;
        Error = null;
        Progress = 0;
        var work = PrepareCore(car, streamer);
        try
        {
            while (true)
            {
                bool next;
                try { next = work.MoveNext(); }
                catch (Exception error)
                {
                    Error = error.Message;
                    Debug.LogException(error);
                    break;
                }
                if (!next) { Ready = true; Progress = 1; break; }
                yield return work.Current;
            }
        }
        finally { (work as IDisposable)?.Dispose(); }
    }

    // Each load gets its own inactivity window. Earlier banks and GPU work
    // cannot spend a later request's timeout before that request starts.
    static IEnumerator WaitForResource(ResourceRequest request, string path)
    {
        float lastProgress = request.progress;
        double lastChange = Time.realtimeSinceStartupAsDouble;
        while (!request.isDone)
        {
            if (request.progress > lastProgress)
            {
                lastProgress = request.progress;
                lastChange = Time.realtimeSinceStartupAsDouble;
            }
            // A Windows player can report full progress while isDone still waits
            // for main-thread integration. Every caller reads request.asset next.
            // That getter resolves the same typed resource synchronously in Unity 6.
            else if (lastProgress >= .995f && Time.realtimeSinceStartupAsDouble - lastChange >= 2)
                yield break;
            else if (Time.realtimeSinceStartupAsDouble - lastChange > 40)
                throw new TimeoutException($"Resource stalled for 40 s: {path} ({lastProgress:P0})");
            yield return null;
        }
    }

    static IEnumerator PrepareCore(PrototypeCarController car, NeonWorldStreamer streamer)
    {
        double start = Time.realtimeSinceStartupAsDouble;
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline == null) throw new InvalidOperationException("URP is unavailable for shader preparation.");
        if (!Prepared.TryGetValue(pipeline, out var completed)) Prepared.Add(pipeline, completed = new HashSet<string>());
        var draws = new List<Draw>();
        var queued = new HashSet<string>();
        var layouts = new Dictionary<Mesh,string>();
        LastQueuedLayouts=LastInstancedLayouts=0;
        var temporary = new List<Material>();
        var owner = new GameObject("World shader GPU preparation") { hideFlags = HideFlags.HideAndDontSave };
        RenderTexture target = null, maskSource = null, maskResult = null;
        Texture2D readback = null;
        Mesh emitterSample = null, trafficLensSample = null;
        Camera camera = null;
        Action<ScriptableRenderContext, Camera> render = null;
        int first = 0, last = 0, rendered = 0;
        try
        {
            var sample = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sample.transform.SetParent(owner.transform, false);
            sample.SetActive(false);
            var sampleMesh = sample.GetComponent<MeshFilter>().sharedMesh;
            var seenLayouts = new HashSet<(Material, string, MeshTopology, bool)>();
            void AddMode(Material material, Mesh mesh, int submesh, bool instanced)
            {
                if (material == null || material.shader == null || !material.shader.isSupported || mesh == null || submesh < 0 || mesh.subMeshCount <= submesh) return;
                if (instanced && (!material.enableInstancing || !SystemInfo.supportsInstancing)) return;
                if (!layouts.TryGetValue(mesh, out string layout)) { layout=VertexLayoutKey(mesh); layouts.Add(mesh,layout); }
                if (!seenLayouts.Add((material, layout, mesh.GetTopology(submesh), instanced))) return;
                string[] keywords = material.shaderKeywords;
                Array.Sort(keywords, StringComparer.Ordinal);
                string key = material.shader.name + ":" + layout + ":" + (int)mesh.GetTopology(submesh) + ":" + material.renderQueue + ":" + string.Join(" ", keywords) + ":instanced=" + instanced;
                if (!completed.Contains(key) && queued.Add(key)) draws.Add(new Draw { key = key, mesh = mesh, material = material, submesh = submesh, instanced=instanced });
            }
            void Add(Material material, Mesh mesh, int submesh = 0) => AddMode(material,mesh,submesh,false);
            var trafficShaders = new HashSet<Shader>();
            void AddTraffic(Material material, Mesh mesh, int submesh)
            {
                if (material) trafficShaders.Add(material.shader);
                Add(material, mesh, submesh);
            }
            bool NightDraw(Material material) => trafficShaders.Contains(material.shader) || NeedsClusteredDraw(material);
            void Collect(GameObject root, bool activeOnly = false)
                => CollectMaterials(root,activeOnly,false);
            void CollectMaterials(GameObject root, bool activeOnly, bool paintOnly)
            {
                if (root == null) return;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (activeOnly && (!renderer.gameObject.activeInHierarchy || !renderer.enabled)) continue;
                    Mesh mesh;
                    if (renderer is SkinnedMeshRenderer skin) mesh = skin.sharedMesh;
                    else { var filter = renderer.GetComponent<MeshFilter>(); mesh = filter != null ? filter.sharedMesh : null; }
                    if (mesh == null) continue;
                    Material[] materials = renderer.sharedMaterials;
                    for (int slot = 0; slot < materials.Length && slot < mesh.subMeshCount; slot++)
                        if (!paintOnly || (materials[slot] && IsGlazed(materials[slot]))) Add(materials[slot], mesh, slot);
                }
            }
            Material Transient(string path)
            {
                var shader = Resources.Load<Shader>(path);
                if (shader == null || !shader.isSupported) throw new InvalidOperationException("Required weather shader missing: " + path);
                var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                temporary.Add(material);
                return material;
            }

            Add(NeonRoadSurface.Shared, sampleMesh);
            Add(NeonRoadSurface.WhitePaint, sampleMesh);
            Add(Resources.Load<Material>("NeonCity50/Paving"), sampleMesh);
            Add(NeonCityStreetAssets.Brick, sampleMesh);
            foreach (var model in NeonCityStreetAssets.WarmupModels()) Collect(model);
            if (NeonDowntownPlan.Enabled)
            {
                // Prepare the real imported mesh/material layouts under the
                // loading cover, before an outer district can stream into view.
                foreach (string path in new[] {
                    "NeonDowntown/Props/Hydrant", "NeonDowntown/Props/UtilityBox", "NeonDowntown/Props/Manhole", "NeonDowntown/Props/StreetSeating",
                    "NeonWorldLife/Prefabs/painted_wooden_bench", "NeonWorldLife/Prefabs/outdoor_table_chair_set_01" })
                {
                    var request = Resources.LoadAsync<GameObject>(path);
                    var wait = WaitForResource(request, path);
                    while (wait.MoveNext()) yield return wait.Current;
                    var prefab = request.asset as GameObject;
                    if (prefab == null) throw new InvalidOperationException("Required downtown prop missing: " + path);
                    Collect(prefab);
                }
            }
            Add(Resources.Load<Material>("NeonPhase2Glow"), sampleMesh);
            if (NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel()))
            {
                // Headlamp cookies and the adaptive single-shadow-cascade budget select
                // variants absent from a still, sunlit loading camera.
                var daylight = Resources.Load<ShaderVariantCollection>("NeonGraphics/DayTrafficAndTrees");
                if (!daylight || daylight.variantCount == 0) throw new InvalidOperationException("Daylight variants missing");
                while (!daylight.isWarmedUp && !daylight.WarmUpProgressively(8)) yield return null;
                var forecourts = Resources.Load<ShaderVariantCollection>("Weather/NightForecourts");
                if (!forecourts || forecourts.variantCount == 0) throw new InvalidOperationException("Night forecourt variants missing");
                while (!forecourts.isWarmedUp && !forecourts.WarmUpProgressively(4)) yield return null;
            }
            // The story Skyline shares the glTF clearcoat graph with the E92.
            // Prepare its real body layout even when the player's current car is different.
            if (!completed.Contains("night bodywork"))
            {
                // Keep the driver programs used by the two opaque body paints in the player build.
                // The mesh draws below also exercise the imported vertex layouts on the active GPU.
                var variants = Resources.Load<ShaderVariantCollection>("Weather/NightBodywork");
                if (!variants || variants.variantCount == 0) throw new InvalidOperationException("Body paint variants missing");
                while (!variants.WarmUpProgressively(3)) yield return null;
                var emitter=Resources.Load<Material>("Weather/NightEmitters");
                if (!emitter || !emitter.shader.isSupported) throw new InvalidOperationException("Wet emitter shader missing");
                // Match the actual POSITION / NORMAL / float COLOR streams of both procedural meshes.
                emitterSample = new Mesh { name="Wet light warmup" };
                emitterSample.vertices = new[]{Vector3.zero,Vector3.up,Vector3.right};
                emitterSample.normals = new[]{Vector3.back,Vector3.back,Vector3.back};
                emitterSample.colors = new[]{Color.white,Color.white,Color.white};
                emitterSample.triangles = new[]{0,1,2};
                Add(emitter,emitterSample);
                var request=Resources.LoadAsync<CityTrafficVehicleSpec>("TrafficVehicles/" + CityTrafficVehicleCatalog.NikoSkyline);
                var wait=WaitForResource(request,"Niko R34 bodywork");
                while (wait.MoveNext()) yield return wait.Current;
                var spec=request.asset as CityTrafficVehicleSpec;
                if (spec == null || !spec.Prefab) throw new InvalidOperationException("Niko R34 prefab missing");
                CollectMaterials(spec.Prefab,false,true);
                var bmw = Resources.LoadAsync<GameObject>(VillaVehicleSelection.ResourcePath("bmw"));
                wait = WaitForResource(bmw,"E92 bodywork");
                while (wait.MoveNext()) yield return wait.Current;
                CollectMaterials(bmw.asset as GameObject,false,true);
            }
            if (!completed.Contains("weather"))
            {
                Add(Transient("NeonPhase4LightPool"), sampleMesh);
                Add(Transient("NeonGraphics/NightSky"), sampleMesh);
            }
            if (streamer != null)
            {
                Add(NeonFacadeWindows.Get(streamer.windowMaterial), sampleMesh);
                Add(streamer.buildingMaterial, sampleMesh);
                Add(streamer.cityConcreteMaterial, sampleMesh);
                Add(streamer.groundMaterial, sampleMesh);
            }
            if (NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel()))
            {
                // Use the actual imported vertex layouts and the kitbashed materials while streaming.
                foreach (var front in Object.FindObjectsByType<NeonStreetSet>(FindObjectsSortMode.None))
                    Collect(front.gameObject);
                var mist=Resources.Load<Material>("Weather/YardMist");
                foreach (var yard in Object.FindObjectsByType<NeonDestinationPresentation>(FindObjectsSortMode.None))
                {
                    var halo=yard.transform.Find("Lamp halos and low drifting haze");
                    if (halo) Add(mist,halo.GetComponent<MeshFilter>().sharedMesh);
                }
            }
            if (car != null) Collect(car.gameObject, true);
            Collect(CityPedestrian.PreparedVisual);
            CityPedestrian.PrepareContact(Add);
            if (!completed.Contains("traffic"))
            {
                // Traffic can start streaming after this loading cover.
                trafficLensSample=new Mesh { name="Civilian lens vertex layout" };
                trafficLensSample.vertices=new[]{Vector3.zero,Vector3.up,Vector3.right};
                trafficLensSample.normals=new[]{Vector3.back,Vector3.back,Vector3.back};
                trafficLensSample.uv=new[]{Vector2.zero,Vector2.up,Vector2.right};
                trafficLensSample.triangles=new[]{0,1,2};
                CityVehiclePresentation.PrepareLensMaterials(trafficLensSample,temporary,AddTraffic);
                foreach (string id in CityTrafficVehicleCatalog.Ids)
                {
                    var request = Resources.LoadAsync<CityTrafficVehicleSpec>("TrafficVehicles/" + id);
                    var wait = WaitForResource(request, "TrafficVehicles/" + id);
                    while (wait.MoveNext()) yield return wait.Current;
                    var spec = request.asset as CityTrafficVehicleSpec;
                    if (spec == null || !spec.Prefab) throw new InvalidOperationException("Missing civilian vehicle: "+id);
                    var reduced=Resources.Load<NeonVehicleMeshLodBank>("TrafficVehicles/"+id+"_distance");
                    CityVehiclePresentation.CollectFinishes(spec,reduced,AddTraffic);
                }
                Collect(Resources.Load<GameObject>("Phase4StreetLamp/street_lamp_01_1k"));
            }
            if (!completed.Contains("weather"))
                foreach (string path in WeatherShaders) Add(Transient(path), sampleMesh);
            var native = CollectNativeMap(streamer,Collect,AddMode);
            try { while (native.MoveNext()) yield return native.Current; }
            finally { (native as IDisposable)?.Dispose(); }
            // The procedural lookout combines its own vertex layouts. Submit the
            // actual stone, planting and road materials before the first visit.
            var lookout=Object.FindAnyObjectByType<NeonFontanellesLookout>();
            if(lookout)Collect(lookout.gameObject);
            LastQueuedLayouts=draws.Count;
            Progress = .15f;
            foreach(var draw in draws)if(draw.instanced)LastInstancedLayouts++;
            if (draws.Count == 0 && completed.Contains("weather")) yield break;

            camera = owner.AddComponent<Camera>();
            camera.enabled = false;
            camera.cullingMask = 1 << Layer;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.allowHDR = pipeline.supportsHDR;
            camera.allowMSAA = true;
            camera.useOcclusionCulling = false;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 20;
            camera.transform.position = new Vector3(0, 10000, 0);
            var headlamp = owner.AddComponent<Light>();
            headlamp.enabled = false;
            headlamp.type = LightType.Spot;
            headlamp.cullingMask = 1 << Layer;
            headlamp.spotAngle = 100f;
            headlamp.range = 10f;
            headlamp.cookie = Texture2D.whiteTexture;
            headlamp.shadows = LightShadows.Soft;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            target = new RenderTexture(256, 144, 24, pipeline.supportsHDR ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default)
                { name = "Shader preparation target", antiAliasing = pipeline.msaaSampleCount };
            if (!target.Create()) throw new InvalidOperationException("Shader preparation target failed.");
            NeonLoadingBudget.SetWarmupTarget(camera, target);
            if (!completed.Contains("exhaust billboards"))
                PrepareExhaust(camera, data);
            // Submit actual projector and post passes on the same renderer types as
            // the open world. The temporary projector is confined to the loading layer.
            if (NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel()) && !completed.Contains("district weathering"))
            {
                var fixture = new GameObject("Projector preparation");
                fixture.layer = Layer;
                fixture.SetActive(false);
                fixture.transform.SetParent(owner.transform,false);
                fixture.transform.localPosition=Vector3.forward*3;
                var mark=fixture.AddComponent<DecalProjector>();
                mark.material=Resources.Load<Material>("NeonDistrictAtmosphere/StreetWeathering");
                mark.pivot=Vector3.zero;mark.size=Vector3.one*2;
                NeonExteriorPlaces.PrepareLodFixtures(fixture.transform,camera,Layer);
                fixture.SetActive(true);
                var oldTarget=RenderTexture.active;
                try
                {
                    data.renderPostProcessing=true;
                    int profileAA = NeonGraphicsQuality.ProfileAntialiasing(QualitySettings.GetQualityLevel());
                    if (profileAA == 6 && pipeline.msaaSampleCount == 1)
                    {
                        data.antialiasing = AntialiasingMode.TemporalAntiAliasing;
                        data.taaSettings.quality = TemporalAAQuality.High;
                        data.taaSettings.contrastAdaptiveSharpening = .16f;
                    }
                    foreach(int rendererIndex in new[]{1,0,3,2,4})
                    {
                        data.SetRenderer(rendererIndex);
                        camera.Render();
                        if (data.antialiasing == AntialiasingMode.TemporalAntiAliasing)
                        {
                            // A second frame exercises temporal history and the CAS resolve.
                            yield return null;
                            camera.Render();
                        }
                        if (rendererIndex == 3 || rendererIndex == 4)
                        {
                            var priorFog = RenderSettings.fogMode;
                            try { RenderSettings.fogMode = FogMode.Linear; camera.Render(); }
                            finally { RenderSettings.fogMode = priorFog; }
                        }
                    }
                    completed.Add("district weathering");
                }
                finally
                {
                    data.antialiasing=AntialiasingMode.None;
                    data.renderPostProcessing=false;data.SetRenderer(-1);
                    fixture.SetActive(false);Object.Destroy(fixture);
                    RenderTexture.active=oldTarget;
                }
            }
            var instances = new Matrix4x4[2];
            var instanceProperties = new MaterialPropertyBlock();
            instanceProperties.SetVector("_Fade",new Vector4(0,0,20000,21000));
            instanceProperties.SetFloat("_RootFade",1);
            instanceProperties.SetFloatArray("_NeonSignLabel",new[]{0f,1f});
            Exception drawFailure = null;
            bool coatOnly = false;
            render = (context, view) =>
            {
                if (view != camera) return;
                rendered++;
                try
                {
                for (int index = first; index < last; index++)
                {
                    var item = draws[index];
                    if (coatOnly && !NightDraw(item.material)) continue;
                    var bounds = item.mesh.bounds;
                    float scale = .55f / Mathf.Max(.001f, bounds.size.magnitude);
                    int tile = index - first;
                    Vector3 center = camera.transform.position + new Vector3((tile % 8 - 3.5f) * .7f, (tile / 8 - 1.5f) * .65f, 4f);
                    var pose = Matrix4x4.TRS(center - bounds.center * scale, Quaternion.identity, Vector3.one * scale);
                    if(item.instanced)
                    {
                        instances[0]=pose;instances[1]=Matrix4x4.Translate(Vector3.right*.08f)*pose;
                        instanceProperties.SetVector("_FadeOrigin",new Vector4(camera.transform.position.x,camera.transform.position.y,camera.transform.position.z,1));
                        Graphics.DrawMeshInstanced(item.mesh,item.submesh,item.material,instances,2,instanceProperties,ShadowCastingMode.On,true,Layer,camera,LightProbeUsage.Off);
                    }
                    else Graphics.DrawMesh(item.mesh, pose, item.material, Layer, camera, item.submesh, null,
                        ShadowCastingMode.On, true, null, LightProbeUsage.Off);
                }
                }
                catch(Exception failure) { drawFailure=failure; }
            };
            RenderPipelineManager.beginCameraRendering += render;
            for (first = 0; first < draws.Count; first = last)
            {
                last = Mathf.Min(first + BatchSize, draws.Count);
                int before = rendered;
                bool prepareClustered = false;
                if (NeonGraphicsQuality.ClusteredNight(QualitySettings.GetQualityLevel()))
                    for (int i=first; i<last; i++)
                    {
                        prepareClustered |= NightDraw(draws[i].material);
                    }
                bool fog = RenderSettings.fog;
                FogMode mode = RenderSettings.fogMode;
                var previousTarget = RenderTexture.active;
                try
                {
                    // In-game clear, atmospheric haze, and the weather slider
                    // choose separate URP fog variants.
                    RenderSettings.fog = false;
                    camera.Render();
                    RenderSettings.fog = true;
                    RenderSettings.fogMode = FogMode.Linear;
                    int dayRenderer = NeonGraphicsQuality.WorldRenderer(QualitySettings.GetQualityLevel(), false);
                    data.SetRenderer(dayRenderer);
                    camera.Render();
                    data.SetRenderer(-1);
                    RenderSettings.fogMode = FogMode.ExponentialSquared;
                    camera.Render();
                    if (prepareClustered)
                    {
                        coatOnly = true;
                        data.SetRenderer(0);
                        camera.Render();
                        RenderSettings.fog = false;
                        camera.Render();
                        // Headlamp cookies select different programs from the
                        // unlit loading camera on both outdoor renderers.
                        headlamp.enabled = true;
                        RenderSettings.fog = true;
                        camera.Render();
                        data.SetRenderer(-1);
                        camera.Render();
                    }
                }
                finally
                {
                    headlamp.enabled = false;
                    RenderSettings.fog = fog;
                    if (coatOnly) { data.SetRenderer(-1); coatOnly=false; }
                    RenderSettings.fogMode = mode;
                    RenderTexture.active = previousTarget;
                }
                if (drawFailure != null) throw new InvalidOperationException("Shader preparation draw failed.",drawFailure);
                int passCount=3+(prepareClustered?4:0);
                if (rendered != before + passCount) throw new InvalidOperationException("URP shader preparation camera did not render.");
                Progress = .15f + .8f * last / Mathf.Max(1, draws.Count);
                yield return null;
            }

            // Graphics.Blit binds its destination. Capture the gameplay target
            // before the blit so the temporary weather texture can be released.
            var old = RenderTexture.active;
            try
            {
                if (!completed.Contains("weather"))
                {
                    maskSource = RenderTexture.GetTemporary(256, 128, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                    maskResult = RenderTexture.GetTemporary(256, 128, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                    Graphics.Blit(maskSource, maskResult, Transient("Weather/GlassMask"));
                }
                RenderTexture.active = maskResult != null ? maskResult : target;
                readback = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                readback.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
            }
            finally { RenderTexture.active = old; }
            foreach (var draw in draws) completed.Add(draw.key);
            completed.Add("night bodywork");
            completed.Add("exhaust billboards");
            if (maskResult != null) completed.Add("weather");
            completed.Add("traffic");
            Debug.Log($"WORLD SHADER WARMUP PASS: materialLayouts={draws.Count}; instancedLayouts={LastInstancedLayouts}; nativeBanks={LastNativeBanks}; nativePairs={LastNativePairs}; missingNativeBanks={LastNativeMissingBanks}; passes={rendered}; weatherMask={maskResult != null}; GPU readback complete; ms={(Time.realtimeSinceStartupAsDouble-start)*1000:F1}");
        }
        finally
        {
            if (render != null) RenderPipelineManager.beginCameraRendering -= render;
            if (trafficLensSample != null) Object.Destroy(trafficLensSample);
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.Destroy(target); }
            if (maskSource != null) RenderTexture.ReleaseTemporary(maskSource);
            if (maskResult != null) RenderTexture.ReleaseTemporary(maskResult);
            if (readback != null) Object.Destroy(readback);
            if (emitterSample != null) Object.Destroy(emitterSample);
            foreach (var material in temporary) Object.Destroy(material);
            Object.Destroy(owner);
        }
    }

    // A MeshRenderer cannot exercise the flipbook and stretched-billboard vertex
    // streams of the first backfire. Draw the real emitters under the loading cover.
    static void PrepareExhaust(Camera camera, UniversalAdditionalCameraData data)
    {
        var previousRandom = UnityEngine.Random.state;
        var previousTarget = RenderTexture.active;
        bool fog = RenderSettings.fog;
        var mode = RenderSettings.fogMode;
        var rig = NeonExhaustFx.BuildFlame(camera.transform, Vector3.forward * 3,
            Quaternion.identity, "Prepare exhaust particles", 1, true);
        try
        {
            NeonExhaustFx.Pop(rig, 1, 1);
            foreach (var emitter in rig.root.GetComponentsInChildren<ParticleSystem>())
            {
                emitter.gameObject.layer = Layer;
                emitter.Simulate(.02f, false, false, false);
                emitter.Pause(false);
            }
            RenderSettings.fog = false;
            camera.Render();
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            data.SetRenderer(NeonGraphicsQuality.WorldRenderer(QualitySettings.GetQualityLevel(), false));
            camera.Render();
            data.SetRenderer(-1);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            camera.Render();
            if (NeonGraphicsQuality.ClusteredNight(QualitySettings.GetQualityLevel()))
            {
                data.SetRenderer(0);
                camera.Render();
            }
        }
        finally
        {
            rig.root.SetActive(false);
            Object.Destroy(rig.root);
            data.SetRenderer(-1);
            RenderSettings.fog = fog;
            RenderSettings.fogMode = mode;
            RenderTexture.active = previousTarget;
            UnityEngine.Random.state = previousRandom;
        }
    }

    static bool IsGlazed(Material material) => material.HasProperty("clearcoatFactor") && material.GetFloat("clearcoatFactor") > 0;
    static bool IsWindFoliage(Material material) => material.shader.name == "NeonDistrict/Instanced Meadow Wind";
    static bool NeedsClusteredDraw(Material material) => IsWindFoliage(material) || material.shader.name == "NeonDistrict/Civilian Surface" || material.shader.name == "NeonDistrict/MapFacade/Rooms" ||
        material.shader.name == "NeonDistrict/MapFacade/PBR" || IsGlazed(material) ||
        (material.HasProperty("emissiveFactor") && material.IsKeywordEnabled("_EMISSIVE")) || material.IsKeywordEnabled("_EMISSION");
}
