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
        var gameplayCamera = Camera.main;
        var gameplayData = gameplayCamera == null ? null : gameplayCamera.GetComponent<UniversalAdditionalCameraData>();
        var postAA = gameplayData != null ? gameplayData.antialiasing : AntialiasingMode.None;
        var postKey = $"bloom-gaussian-lq:{(int)postAA}:{pipeline.msaaSampleCount}:{pipeline.supportsHDR}";
        bool prepareBloom = !completed.Contains(postKey);
        VolumeProfile postProfile = null;
        RenderTexture target = null, maskSource = null, maskResult = null;
        Texture2D readback = null;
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
            void Collect(GameObject root, bool activeOnly = false)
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
                    for (int slot = 0; slot < materials.Length && slot < mesh.subMeshCount; slot++) Add(materials[slot], mesh, slot);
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
            if (!completed.Contains("weather")) Add(Transient("NeonPhase4LightPool"), sampleMesh);
            if (streamer != null)
            {
                Add(NeonFacadeWindows.Get(streamer.windowMaterial), sampleMesh);
                Add(streamer.buildingMaterial, sampleMesh);
                Add(streamer.cityConcreteMaterial, sampleMesh);
                Add(streamer.groundMaterial, sampleMesh);
            }
            if (car != null) Collect(car.gameObject, true);
            Collect(CityPedestrian.PreparedVisual);
            if (Object.FindAnyObjectByType<CitySimulation>() != null && !completed.Contains("traffic"))
            {
                // Two representative civilian rigs supply painted, glass and
                // emissive variants before the first visible vehicle spawns.
                foreach (string id in CityTrafficVehicleCatalog.Ids)
                {
                    var request = Resources.LoadAsync<CityTrafficVehicleSpec>("TrafficVehicles/" + id);
                    var wait = WaitForResource(request, "TrafficVehicles/" + id);
                    while (wait.MoveNext()) yield return wait.Current;
                    var spec = request.asset as CityTrafficVehicleSpec;
                    if (spec == null) continue;
                    Collect(spec.Prefab);
                    if (spec.Lamps != null)
                        foreach (var binding in spec.Lamps) { Add(binding.OffMaterial, sampleMesh); Add(binding.OnMaterial, sampleMesh); }
                }
                Collect(Resources.Load<GameObject>("Phase4StreetLamp/street_lamp_01_1k"));
            }
            if (!completed.Contains("weather"))
                foreach (string path in WeatherShaders) Add(Transient(path), sampleMesh);
            var native = CollectNativeMap(streamer,Collect,AddMode);
            try { while (native.MoveNext()) yield return native.Current; }
            finally { (native as IDisposable)?.Dispose(); }
            LastQueuedLayouts=draws.Count;
            Progress = .15f;
            foreach(var draw in draws)if(draw.instanced)LastInstancedLayouts++;
            if (draws.Count == 0 && completed.Contains("weather") && !prepareBloom) yield break;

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
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            target = new RenderTexture(256, 144, 24, pipeline.supportsHDR ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default)
                { name = "Shader preparation target", antiAliasing = pipeline.msaaSampleCount };
            if (!target.Create()) throw new InvalidOperationException("Shader preparation target failed.");
            NeonLoadingBudget.SetWarmupTarget(camera, target);
            var instances = new Matrix4x4[2];
            var instanceProperties = new MaterialPropertyBlock();
            instanceProperties.SetVector("_Fade",new Vector4(0,0,20000,21000));
            instanceProperties.SetFloat("_RootFade",1);
            instanceProperties.SetFloatArray("_NeonSignLabel",new[]{0f,1f});
            Exception drawFailure = null;
            render = (context, view) =>
            {
                if (view != camera) return;
                rendered++;
                try
                {
                for (int index = first; index < last; index++)
                {
                    var item = draws[index];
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
                    camera.Render();
                    RenderSettings.fogMode = FogMode.ExponentialSquared;
                    camera.Render();
                }
                finally
                {
                    RenderSettings.fog = fog;
                    RenderSettings.fogMode = mode;
                    RenderTexture.active = previousTarget;
                }
                if (drawFailure != null) throw new InvalidOperationException("Shader preparation draw failed.",drawFailure);
                if (rendered != before + 3) throw new InvalidOperationException("URP shader preparation camera did not render.");
                Progress = .15f + .8f * last / Mathf.Max(1, draws.Count);
                yield return null;
            }

            // Graphics.Blit binds its destination. Capture the gameplay target
            // before the blit so the temporary weather texture can be released.
            var old = RenderTexture.active;
            try
            {
                if (prepareBloom)
                {
                    // Render the same URP post stack as the follow camera. Keep the
                    // temporary volume on the preparation layer for this draw only.
                    owner.layer = Layer;
                    postProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                    var look = NeonGraphicsPresentation.ActiveLook;
                    var bloom = postProfile.Add<Bloom>();
                    look.ConfigureBloom(bloom);
                    bloom.intensity.Override(Mathf.Max(.045f, look.nightBloom));
                    var tonemapping = postProfile.Add<Tonemapping>();
                    var volume = owner.AddComponent<Volume>();
                    volume.isGlobal = true;
                    volume.sharedProfile = postProfile;
                    data.volumeLayerMask = 1 << Layer;
                    camera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.EveryFrame);
                    data.renderPostProcessing = true;
                    data.antialiasing = postAA;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(4f, 3f, 2f);
                    bool effectActive = false;
                    void CheckBloom(ScriptableRenderContext context, Camera finished)
                    {
                        if (finished != camera) return;
                        var active = VolumeManager.instance.stack.GetComponent<Bloom>();
                        var activeTone = VolumeManager.instance.stack.GetComponent<Tonemapping>();
                        effectActive = active != null && active.IsActive() && activeTone != null &&
                            activeTone.mode.value == tonemapping.mode.value &&
                            active.downscale.value == bloom.downscale.value &&
                            active.maxIterations.value == bloom.maxIterations.value;
                    }
                    void RenderPost(int mode)
                    {
                        tonemapping.mode.Override(mode == 2 ? TonemappingMode.ACES :
                            mode == 1 ? TonemappingMode.Neutral : TonemappingMode.None);
                        effectActive = false;
                        int before = rendered;
                        camera.Render();
                        if (!effectActive || rendered != before + 1)
                            throw new InvalidOperationException("URP did not render the requested bloom stack during preparation.");
                    }
                    RenderPipelineManager.endCameraRendering += CheckBloom;
                    try
                    {
                        RenderPost(look.tonemap);
                        if (look.interiorTonemap != 0 && look.interiorTonemap != look.tonemap)
                            RenderPost(look.interiorTonemap);
                    }
                    finally
                    {
                        RenderPipelineManager.endCameraRendering -= CheckBloom;
                        volume.enabled = false;
                    }
                }
                if (!completed.Contains("weather"))
                {
                    maskSource = RenderTexture.GetTemporary(256, 128, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                    maskResult = RenderTexture.GetTemporary(256, 128, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                    Graphics.Blit(maskSource, maskResult, Transient("Weather/GlassMask"));
                }
                RenderTexture.active = prepareBloom ? target : maskResult != null ? maskResult : target;
                readback = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                readback.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
            }
            finally { RenderTexture.active = old; }
            foreach (var draw in draws) completed.Add(draw.key);
            if (prepareBloom)
            {
                completed.Add(postKey);
                Debug.Log($"WORLD BLOOM WARMUP PASS: {postKey}; GPU readback complete");
            }
            if (maskResult != null) completed.Add("weather");
            if (Object.FindAnyObjectByType<CitySimulation>() != null) completed.Add("traffic");
            Debug.Log($"WORLD SHADER WARMUP PASS: materialLayouts={draws.Count}; instancedLayouts={LastInstancedLayouts}; nativeBanks={LastNativeBanks}; nativePairs={LastNativePairs}; missingNativeBanks={LastNativeMissingBanks}; passes={rendered}; weatherMask={maskResult != null}; GPU readback complete; ms={(Time.realtimeSinceStartupAsDouble-start)*1000:F1}");
        }
        finally
        {
            if (render != null) RenderPipelineManager.beginCameraRendering -= render;
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.Destroy(target); }
            if (maskSource != null) RenderTexture.ReleaseTemporary(maskSource);
            if (maskResult != null) RenderTexture.ReleaseTemporary(maskResult);
            if (readback != null) Object.Destroy(readback);
            if (postProfile != null)
            {
                foreach (var component in postProfile.components) Object.Destroy(component);
                Object.Destroy(postProfile);
            }
            foreach (var material in temporary) Object.Destroy(material);
            Object.Destroy(owner);
        }
    }
}
