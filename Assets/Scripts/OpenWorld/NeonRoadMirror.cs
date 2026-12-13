using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// One HDR mirror for the current road deck. The cubemap covers other elevations and screen edges.
internal sealed class NeonRoadMirror : MonoBehaviour
{
    static readonly int Active = Shader.PropertyToID("_NeonRoadMirrorActive");
    static readonly int Image = Shader.PropertyToID("_NeonRoadMirror");
    int visibilityMask;
    Camera mirror;
    RenderTexture target;
    Vector2 previous = Vector2.positiveInfinity;
    float height;
    internal static Camera Current { get; private set; }
    internal RenderTexture Target => target;

    void OnEnable()
    {
        visibilityMask=~LayerMask.GetMask("UI","Ignore Raycast","Water");
        RenderPipelineManager.beginCameraRendering+=Draw;
    }

    float DeckHeight(Vector3 eye)
    {
        var xz = new Vector2(eye.x,eye.z);
        if ((xz-previous).sqrMagnitude < 4) return height;
        previous = xz;
        height = NeonDestinations.RoadY;
        if (!NeonExactRoadWorld.Enabled || NeonDestinations.Meeting.Contains(eye.x,eye.z) ||
            NeonDestinations.Drift.Contains(eye.x,eye.z)) return height;
        var foot = NeonExactRoadLayout.Shared.Nearest(xz);
        if (foot.Line != null && NeonExactRoadProfiles.TrySampleOwner(foot.Line.Id,foot.StationMetres,0,out var profile))
            height = profile.Height;
        return height;
    }

    void Draw(ScriptableRenderContext context, Camera view)
    {
        if (!view || view.cameraType != CameraType.Game || !view.CompareTag("MainCamera")) return;
        Shader.SetGlobalFloat(Active,0);
        if (!NeonGraphicsQuality.Premium(QualitySettings.GetQualityLevel()) || !NeonGraphicsQuality.RoadMirror)
        {
            if (target) { Shader.SetGlobalTexture(Image,null); FreeTexture(); }
            return;
        }
        if (!NeonWeatherSystem.Instance || !NeonWeatherSystem.Instance.MirrorWet ||
            NeonWorldLoading.SuppressCameraRendering(view)) return;
        float deck = DeckHeight(view.transform.position);
        if (view.transform.position.y < deck + .12f) return;
        if (!mirror)
        {
            var go = new GameObject("Wet asphalt planar camera",typeof(Camera));
            go.transform.SetParent(transform,false);
            mirror = go.GetComponent<Camera>();
            mirror.enabled = false;
            var data = mirror.GetUniversalAdditionalCameraData();
            data.SetRenderer(1);
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.requiresDepthTexture = data.requiresColorTexture = false;
        }
        int width = Mathf.Max(1,view.pixelWidth / 2), h = Mathf.Max(1,view.pixelHeight / 2);
        if (!target || target.width != width || target.height != h)
        {
            FreeTexture();
            target = new RenderTexture(width,h,24,RenderTextureFormat.DefaultHDR)
                {name="Half-resolution wet asphalt",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            target.Create();
        }
        mirror.CopyFrom(view);
        mirror.enabled = false;
        // URP only consumes the selected auxiliary renderer for game cameras on this package path.
        // This camera is disabled, untagged and submitted explicitly.
        mirror.cameraType = CameraType.Game;
        mirror.rect = new Rect(0,0,1,1);
        mirror.targetTexture = target;
        mirror.allowMSAA = mirror.allowDynamicResolution = false;
        mirror.useOcclusionCulling = false;
        mirror.cullingMask = view.cullingMask & visibilityMask;
        var reflect = Matrix4x4.identity;
        reflect.m11 = -1; reflect.m13 = 2*deck;
        var pose = view.transform;
        mirror.transform.SetPositionAndRotation(reflect.MultiplyPoint3x4(pose.position),
            Quaternion.LookRotation(reflect.MultiplyVector(pose.forward),-reflect.MultiplyVector(pose.up)));
        var worldToMirror = view.worldToCameraMatrix * reflect;
        mirror.worldToCameraMatrix = worldToMirror;
        var normal = worldToMirror.MultiplyVector(Vector3.up).normalized;
        var point = worldToMirror.MultiplyPoint(new Vector3(0,deck+.035f,0));
        mirror.projectionMatrix = view.CalculateObliqueMatrix(new Vector4(normal.x,normal.y,normal.z,-Vector3.Dot(point,normal)));
        // Keep the main lens shift/aspect. Oblique clipping tilts the far plane, so give
        // SRP a separate finite culling frustum for nearby reflections.
        var range = view.projectionMatrix.decomposeProjection;
        float far = Mathf.Min(view.farClipPlane,185f);
        var culling = view.orthographic
            ? Matrix4x4.Ortho(range.left,range.right,range.bottom,range.top,view.nearClipPlane,far)
            : Matrix4x4.Frustum(range.left,range.right,range.bottom,range.top,view.nearClipPlane,far);
        mirror.cullingMatrix = culling * worldToMirror;
        bool inverted = GL.invertCulling;
        try
        {
            Current = mirror;
            GL.invertCulling = !inverted;
            NeonMapStreetLighting.SubmitMirror(context,mirror);
            NeonMapFacadeSigns.SubmitMirror(context,mirror);
#pragma warning disable CS0618
            UniversalRenderPipeline.RenderSingleCamera(context,mirror);
#pragma warning restore CS0618
        }
        finally { GL.invertCulling = inverted; Current = null; }
        Shader.SetGlobalMatrix("_NeonRoadMirrorVP",GL.GetGPUProjectionMatrix(mirror.projectionMatrix,true)*worldToMirror);
        Shader.SetGlobalFloat("_NeonRoadMirrorHeight",deck);
        Shader.SetGlobalVector("_NeonRoadMirrorEye",pose.position);
        Shader.SetGlobalTexture(Image,target);
        Shader.SetGlobalFloat(Active,1);
    }

    void FreeTexture()
    {
        if (!target) return;
        if (mirror) mirror.targetTexture = null;
        target.Release();
        Destroy(target);
        target = null;
    }
    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Draw;
        Shader.SetGlobalFloat(Active,0);
        Shader.SetGlobalTexture(Image,null);
        FreeTexture();
        if (mirror) Destroy(mirror.gameObject);
    }
}
