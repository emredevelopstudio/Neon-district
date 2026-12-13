using System;
using System.IO;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// Sun shafts by day and at golden hour: where the sun stands in or near the picture, light
// streams from it through gaps between buildings and trees. The bright sky around the sun is
// taken from the depth buffer at quarter resolution, blurred radially towards the sun in two
// passes and added to the camera colour before post-processing. The shader comes from the
// asset bundle StreamingAssets/NeonStreet/neonshaders (no player build); the pass is enqueued
// for the main camera only. Off at night and in interiors. Off: -neon-no-sunshafts.
internal static class NeonSunShafts
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-sunshafts") < 0;
    internal static float Intensity = .55f, Decay = .93f, Length = .62f, Threshold = .55f;
    internal static Color Tint = new Color(1f, .86f, .66f);
    internal static bool FlipY = true;
    public static float Visibility { get; private set; }
    public static bool Ready => material != null;

    static Material material; static bool loaded, hooked;
    static ShaftsPass pass;
    static readonly int SunScreen = Shader.PropertyToID("_NeonSunScreen"), Params = Shader.PropertyToID("_NeonShaftParams"),
        TintId = Shader.PropertyToID("_NeonShaftTint"), ShaftTex = Shader.PropertyToID("_NeonShaftTex");

    internal static void Tick()
    {
        if (!Enabled) return;
        if (!loaded) { loaded = true; Load(); }
        if (material == null) return;
        if (!hooked) { hooked = true; RenderPipelineManager.beginCameraRendering += Begin; }
    }

    static void Load()
    {
        string path = Path.Combine(Application.streamingAssetsPath, "NeonStreet", "neonshaders");
        if (!File.Exists(path)) { Debug.LogWarning("NEON SUN SHAFTS: bundle missing " + path); return; }
        var bundle = AssetBundle.LoadFromFile(path);
        var shader = bundle != null ? bundle.LoadAsset<Shader>("Assets/NeonGraphicsBundle/NeonSunShafts.shader") : null;
        if (shader == null || !shader.isSupported) { Debug.LogWarning("NEON SUN SHAFTS: shader " + (shader == null ? "not found" : "not supported")); return; }
        material = new Material(shader) { name = "Neon sun shafts", hideFlags = HideFlags.DontUnloadUnusedAsset };
        pass = new ShaftsPass { material = material };
        Debug.Log("NEON SUN SHAFTS: ready, passes " + material.passCount);
    }

    static void Begin(ScriptableRenderContext context, Camera camera)
    {
        Visibility = 0f;
        if (!Enabled || material == null || camera == null || camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera")) return;
        if (NeonCityLighting.NightActive || NeonGraphicsQuality.InteriorShadowsActive || NeonWorldLoading.SuppressCameraRendering(camera)) return;
        var sun = RenderSettings.sun;
        if (sun == null || !sun.isActiveAndEnabled) return;
        Vector3 toSun = -sun.transform.forward;
        if (toSun.y < .02f) return;
        Vector3 viewport = camera.WorldToViewportPoint(camera.transform.position + toSun * 1000f);
        if (viewport.z <= 0f) return;
        // Fade as the sun leaves the picture (up to 40 % beyond its edges) and with cloud cover.
        float outside = Mathf.Max(Mathf.Max(-viewport.x, viewport.x - 1f), Mathf.Max(-viewport.y, viewport.y - 1f));
        float facing = Mathf.Clamp01(Vector3.Dot(camera.transform.forward, toSun) * 1.6f);
        float rain = NeonWeatherSystem.Instance != null ? NeonWeatherSystem.Instance.CurrentRain : 0f;
        Visibility = Mathf.Clamp01(1f - outside / .4f) * facing * (1f - Mathf.Clamp01(rain * 1.5f));
        if (Visibility <= .01f) return;
        float aspect = camera.pixelHeight > 0 ? camera.pixelWidth / (float)camera.pixelHeight : 1.7778f;
        material.SetVector(SunScreen, new Vector4(viewport.x, FlipY ? 1f - viewport.y : viewport.y, Visibility, aspect));
        material.SetVector(Params, new Vector4(Intensity, Decay, Length, Threshold));
        material.SetColor(TintId, Tint);
        var data = camera.GetUniversalAdditionalCameraData();
        if (data == null || data.scriptableRenderer == null) return;
        data.scriptableRenderer.EnqueuePass(pass);
    }

    sealed class ShaftsPass : ScriptableRenderPass
    {
        public Material material;
        sealed class PassData { public TextureHandle source, shafts; public Material material; public int pass; }
        public ShaftsPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid()) return;
            var colour = resources.cameraColor;
            var desc = renderGraph.GetTextureDesc(colour);
            var small = desc;
            small.width = Mathf.Max(1, desc.width / 4); small.height = Mathf.Max(1, desc.height / 4);
            small.depthBufferBits = DepthBits.None; small.msaaSamples = MSAASamples.None; small.clearBuffer = false;
            small.filterMode = FilterMode.Bilinear; small.wrapMode = TextureWrapMode.Clamp; small.colorFormat = GraphicsFormat.B10G11R11_UFloatPack32;
            small.name = "Neon sun shafts A"; var a = renderGraph.CreateTexture(small);
            small.name = "Neon sun shafts B"; var b = renderGraph.CreateTexture(small);
            Raster(renderGraph, "Neon sun shafts mask", colour, a, 0, resources.cameraDepthTexture, TextureHandle.nullHandle);
            Raster(renderGraph, "Neon sun shafts blur 1", a, b, 1, TextureHandle.nullHandle, TextureHandle.nullHandle);
            Raster(renderGraph, "Neon sun shafts blur 2", b, a, 1, TextureHandle.nullHandle, TextureHandle.nullHandle);
            // Added straight onto the camera colour (blend one one): no full-screen copy.
            Raster(renderGraph, "Neon sun shafts composite", a, colour, 2, TextureHandle.nullHandle, TextureHandle.nullHandle, true);
        }

        void Raster(RenderGraph renderGraph, string name, TextureHandle source, TextureHandle target, int pass, TextureHandle depth, TextureHandle shafts, bool keep = false)
        {
            using var builder = renderGraph.AddRasterRenderPass<PassData>(name, out var data);
            data.source = source; data.shafts = shafts; data.material = material; data.pass = pass;
            builder.UseTexture(source, AccessFlags.Read);
            if (depth.IsValid()) builder.UseTexture(depth, AccessFlags.Read);
            if (shafts.IsValid()) builder.UseTexture(shafts, AccessFlags.Read);
            builder.SetRenderAttachment(target, 0, keep ? AccessFlags.ReadWrite : AccessFlags.Write);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((PassData d, RasterGraphContext context) =>
            {
                if (d.shafts.IsValid()) context.cmd.SetGlobalTexture(ShaftTex, d.shafts);
                Blitter.BlitTexture(context.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, d.pass);
            });
        }
    }
}
