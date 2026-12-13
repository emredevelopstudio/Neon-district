using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;

// Meter scene-linear radiance before the display transform. Only the exterior base
// camera writes the small persistent target; reflection and UI cameras never meter it.
public sealed class NeonExposureMeter : ScriptableRendererFeature
{
    sealed class MeterPass : ScriptableRenderPass
    {
        internal RTHandle target;
        internal bool recorded;
        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer || !resources.activeColorTexture.IsValid()) return;
            graph.AddBlitPass(resources.activeColorTexture, graph.ImportTexture(target),
                new Vector2(.80f,.60f), new Vector2(.10f,.13f), passName: "Exterior light meter");
            recorded = true;
        }
    }

    MeterPass pass;
    Camera pending;
    AsyncGPUReadbackRequest request;
    bool reading, night, evening, initialized;
    // Blue hour: x = metered mean (log2 radiance), y/z = adaptation limits in stops.
    internal static Vector3 EveningMeter = new Vector3(-3.75f,-.40f,.60f);
    // Night target, lower and upper limit of the metered correction [before: -4.4, -.40, .55].
    internal static Vector3 NightMeter = new Vector3(-4.0f,-.40f,.65f);
    float nextRead;
    readonly float[] luminance = new float[96];
    internal static float TargetEV { get; private set; }
    internal static int Samples { get; private set; }
    internal static int Invalid { get; private set; }
    static float nextInvalidLog;

    public override void Create()
    {
        pass ??= new MeterPass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        RenderPipelineManager.endCameraRendering -= EndCamera;
        RenderPipelineManager.endCameraRendering += EndCamera;
    }
    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        var camera = renderingData.cameraData.camera;
        if (camera.cameraType != CameraType.Game || renderingData.cameraData.renderType != CameraRenderType.Base ||
            !NeonGraphicsPresentation.MeterExterior || camera != Camera.main || !SystemInfo.supportsAsyncGPUReadback) return;
        bool nowNight = NeonCityLighting.NightActive, nowEvening = NeonCityLighting.EveningActive;
        bool change = !initialized || night != nowNight || evening != nowEvening;
        night = nowNight; evening = nowEvening; initialized = true;
        if (change) { TargetEV = 0; nextRead = 0; }
        if (reading)
        {
            if (!request.done) return;
            reading = false;
            if (!request.hasError && !change && sampledNight == night && sampledEvening == evening)
            {
                var pixels = request.GetData<Color>();
                if (pixels.Length == luminance.Length)
                {
                    // Invalid samples (NaN/Inf from a broken pixel, 04.12.2026) are left out; with all 96 valid the
                    // result is the same as before (16 dropped at each end, mean of 64).
                    int valid=0;
                    for (int i=0;i<pixels.Length;i++)
                    {
                        float g=pixels[i].grayscale;
                        if (float.IsNaN(g) || float.IsInfinity(g)) continue;
                        luminance[valid++]=Mathf.Log(Mathf.Max(.001f,g),2);
                    }
                    if (valid < pixels.Length) { Invalid++; if (Time.unscaledTime >= nextInvalidLog) { nextInvalidLog=Time.unscaledTime+30f; Debug.LogWarning("LICHTMESSER: "+(pixels.Length-valid)+" von "+pixels.Length+" Messpunkten ungueltig (NaN/Inf), uebergangen (bisher "+Invalid+" Messungen)"); } }
                    if (valid >= 48)
                    {
                        Array.Sort(luminance,0,valid);
                        int cut=valid/6, count=valid-2*cut;
                        float sum=0;
                        // Discard black letterbox pixels and small emissive/sun peaks.
                        for (int i=cut;i<cut+count;i++) sum+=luminance[i];
                        float mean=sum/count;
                        if (evening) TargetEV=Mathf.Clamp((EveningMeter.x-mean)*.55f,EveningMeter.y,EveningMeter.z);
                        else TargetEV=Mathf.Clamp(((night ? NightMeter.x : -2.12f)-mean)*.55f,night ? NightMeter.y : -.70f,night ? NightMeter.z : .65f);
                        Samples++;
                    }
                }
            }
        }
        if (Time.unscaledTime < nextRead) return;
        if (pass.target == null)
            pass.target=RTHandles.Alloc(12,8,colorFormat:UnityEngine.Experimental.Rendering.GraphicsFormat.R32G32B32A32_SFloat,
                filterMode:FilterMode.Bilinear,name:"Exterior luminance samples");
        nextRead=Time.unscaledTime+.28f;
        pending=camera; pass.recorded=false; renderer.EnqueuePass(pass);
    }
    bool sampledNight, sampledEvening;
    void EndCamera(ScriptableRenderContext context, Camera camera)
    {
        if (pending != camera || !pending) return;
        pending=null;
        if (!pass.recorded) return;
        request=AsyncGPUReadback.Request(pass.target.rt,0);
        sampledNight=night; sampledEvening=evening; reading=true;
    }
    protected override void Dispose(bool disposing)
    {
        RenderPipelineManager.endCameraRendering -= EndCamera;
        if (reading && !request.done) request.WaitForCompletion();
        pass?.target?.Release();
        if(pass!=null)pass.target=null;
        reading=false; pending=null;
    }
}