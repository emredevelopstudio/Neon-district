using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DefaultExecutionOrder(500)]
public sealed class NeonSuiteMirror : MonoBehaviour
{
    private Camera reflection;
    private RenderTexture target;
    private Material material, surfaceMaterial;
    private Renderer surface;
    private GarageFirstPerson walker;
    private float nextCapture;
    private static bool capturing;
    private void LateUpdate()
    {
        if(capturing || Time.unscaledTime<nextCapture)return;
        var source=Camera.main;if(source==null)return;
        Vector3 normal=-transform.forward,point=transform.position;
        if(Vector3.Distance(source.transform.position,point)>7f || Vector3.Dot(source.transform.forward,normal)>-.1f)return;
        nextCapture = Time.unscaledTime + (Vector3.Distance(source.transform.position, point) < 3f ? 1f / 24f : .12f);
        if (material == null)
        {
            surface = GetComponent<Renderer>();
            if (surface == null || surface.sharedMaterial == null) return;
            surfaceMaterial = surface.sharedMaterial;
            material = new Material(surfaceMaterial);
            surface.sharedMaterial = material;
        }
        int width=QualitySettings.GetQualityLevel()>=4?1024:512,height=Mathf.Max(256,Mathf.RoundToInt(width/source.aspect));
        if(target==null || target.width!=width || target.height!=height)
        {if(target!=null){target.Release();Destroy(target);}target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32){name="Bathroom bounded mirror"};target.Create();material.SetTexture("_Reflection",target);}
        if(reflection==null){var go=new GameObject("Bathroom reflection camera"){hideFlags=HideFlags.HideAndDontSave};reflection=go.AddComponent<Camera>();reflection.enabled=false;}
        reflection.CopyFrom(source);reflection.enabled=false;reflection.cameraType=CameraType.Reflection;
        reflection.cullingMask=source.cullingMask & ~(1<<4);reflection.targetTexture=target;
        var extra=reflection.GetUniversalAdditionalCameraData();extra.renderPostProcessing=false;extra.renderShadows=QualitySettings.GetQualityLevel()>=4;
        float d=-Vector3.Dot(normal,point)-.025f;Vector4 plane=new Vector4(normal.x,normal.y,normal.z,d);
        Matrix4x4 matrix=Matrix4x4.identity;
        for(int row=0;row<3;row++)for(int col=0;col<4;col++)matrix[row,col]-=2f*plane[row]*plane[col];
        reflection.transform.position=matrix.MultiplyPoint(source.transform.position);
        reflection.worldToCameraMatrix=source.worldToCameraMatrix*matrix;
        Vector3 cameraPoint=reflection.worldToCameraMatrix.MultiplyPoint(point+normal*.025f),cameraNormal=reflection.worldToCameraMatrix.MultiplyVector(normal).normalized;
        reflection.projectionMatrix=source.CalculateObliqueMatrix(new Vector4(cameraNormal.x,cameraNormal.y,cameraNormal.z,-Vector3.Dot(cameraPoint,cameraNormal)));
        bool before = GL.invertCulling;
        if (walker == null) walker = FindFirstObjectByType<GarageFirstPerson>();
        try
        {
            capturing = true;
            walker?.RenderBodyInMirror(true);
            GL.invertCulling = !before;
            RenderPipeline.SubmitRenderRequest(reflection, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
        }
        finally
        {
            walker?.RenderBodyInMirror(false);
            GL.invertCulling = before;
            capturing = false;
        }
    }
    private void OnDisable()
    {
        if (reflection != null) Destroy(reflection.gameObject);
        if (target != null) { target.Release(); Destroy(target); }
        if (surface != null && material != null && surface.sharedMaterial == material) surface.sharedMaterial = surfaceMaterial;
        if (material != null) Destroy(material);
        reflection = null; target = null; material = null;
    }
}
