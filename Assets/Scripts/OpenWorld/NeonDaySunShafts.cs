using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// An additive screen-space disc. It samples the opaque depth already produced for
// daytime SSAO and never needs a copy of camera colour or a second camera.
public sealed class NeonDaySunShafts : ScriptableRendererFeature
{
    [SerializeField] Shader shaftShader;
    Material material;
    ShaftsPass pass;
    static readonly int Direction = Shader.PropertyToID("_NeonShaftDirection");

    sealed class ShaftsPass : ScriptableRenderPass
    {
        internal Material material;
        internal Vector4 direction;
        readonly MaterialPropertyBlock properties = new();
        sealed class Data
        {
            internal Material material;
            internal Vector4 direction;
            internal MaterialPropertyBlock properties;
        }
        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (!resources.cameraDepthTexture.IsValid() || !resources.activeColorTexture.IsValid()) return;
            using var builder = graph.AddRasterRenderPass<Data>("Sunlight through silhouettes", out var data);
            data.material=material;
            data.direction=direction;
            data.properties=properties;
            builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
            builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
            builder.SetRenderFunc(static (Data draw, RasterGraphContext context) =>
            {
                draw.properties.SetVector(Direction,draw.direction);
                context.cmd.DrawProcedural(Matrix4x4.identity,draw.material,0,MeshTopology.Triangles,6,1,draw.properties);
            });
        }
    }
    public override void Create()
    {
        CoreUtils.Destroy(material);
        if (shaftShader) material=CoreUtils.CreateEngineMaterial(shaftShader);
        pass=new ShaftsPass { material=material, renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing };
        pass.ConfigureInput(ScriptableRenderPassInput.Depth);
    }
    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
    {
        var camera=data.cameraData.camera;
        if (!material || NeonCityLighting.NightActive || !NeonGraphicsPresentation.MeterExterior ||
            data.cameraData.renderType!=CameraRenderType.Base || camera.cameraType!=CameraType.Game || camera!=Camera.main) return;
        var sun=RenderSettings.sun;
        if (!sun || !sun.isActiveAndEnabled) return;
        Vector3 towards=-sun.transform.forward;
        var screen=camera.WorldToViewportPoint(camera.transform.position+towards*100);
        if (screen.z<=0 || screen.x<-.20f || screen.x>1.20f || screen.y<-.32f || screen.y>1.32f) return;
        float rain=NeonWeatherSystem.Instance ? NeonWeatherSystem.Instance.CurrentRain : 0;
        pass.direction=new Vector4(towards.x,towards.y,towards.z,1-Mathf.Clamp01(rain));
        renderer.EnqueuePass(pass);
    }
    protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);
}
