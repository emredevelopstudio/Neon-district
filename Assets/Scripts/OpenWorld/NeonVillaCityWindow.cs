using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The established house is at y=1000. This local portal window shows the
// SAME live city as its accessible roof, with off-axis viewer parallax.
// It does not duplicate buildings, move streaming, or replace world lighting.
[DisallowMultipleComponent]
public sealed class NeonVillaCityWindow : MonoBehaviour
{
    private const float HousePlaneX = 11.79f;
    private const float WorldPlaneX = -13.15f;
    private const float FloorY = 7.28f;
    private Camera viewer, cityCamera;
    private Renderer pane;
    private RenderTexture output;
    private Material material;
    private Mesh mesh;
    private float nextFrame;
    public int RenderedFrames { get; private set; }
    public Vector3 WorldEye => cityCamera != null ? cityCamera.transform.position : Vector3.zero;

    private void Start()
    {
        // A serialized resource keeps the shader in Windows builds; a runtime
        // Shader.Find alone can work in Editor while being stripped in Player.
        Material template=Resources.Load<Material>("NeonVillaCityWindow");
        if(template==null || template.shader==null)
        { Debug.LogWarning("Villa live city window material is missing."); enabled=false; return; }
        output=new RenderTexture(768,1024,24,RenderTextureFormat.DefaultHDR){name="Villa live city window",antiAliasing=1};
        output.Create();
        material=new Material(template){name="Villa city-facing window (live world)",mainTexture=output,color=Color.white};
        material.SetFloat("_Cull",(float)CullMode.Off);
        mesh=new Mesh{name="Villa city window aperture"};
        mesh.vertices=new[]{new Vector3(HousePlaneX,.64f,26.44f),new Vector3(HousePlaneX,.64f,24.06f),
                            new Vector3(HousePlaneX,3.96f,24.06f),new Vector3(HousePlaneX,3.96f,26.44f)};
        mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
        mesh.triangles=new[]{0,2,1,0,3,2}; mesh.RecalculateNormals(); mesh.RecalculateBounds();
        var screen=new GameObject("City-facing terrace window"); screen.transform.SetParent(transform,false);
        screen.AddComponent<MeshFilter>().sharedMesh=mesh;
        pane=screen.AddComponent<MeshRenderer>(); pane.sharedMaterial=material;
        pane.shadowCastingMode=ShadowCastingMode.Off; pane.receiveShadows=false; pane.enabled=false;
        var cameraObject=new GameObject("Villa city window camera"); cameraObject.transform.SetParent(transform,false);
        cityCamera=cameraObject.AddComponent<Camera>(); cityCamera.enabled=false;
        cityCamera.targetTexture=output; cityCamera.allowHDR=true; cityCamera.allowMSAA=false;
        cityCamera.nearClipPlane=.08f; cityCamera.farClipPlane=1200f;
        var data=cityCamera.GetUniversalAdditionalCameraData();
        data.renderPostProcessing=false; data.renderShadows=false;
        data.requiresColorOption=CameraOverrideOption.Off; data.requiresDepthOption=CameraOverrideOption.Off;
    }
    private void LateUpdate()
    {
        if(pane==null || cityCamera==null) return;
        if(viewer==null || !viewer.isActiveAndEnabled) viewer=Camera.main;
        if(viewer==null) return;
        Vector3 eye=viewer.transform.position;
        bool inside=eye.y>VillaInteriorEnvironment.Level && eye.y<VillaInteriorEnvironment.Level+5f &&
                    eye.x<HousePlaneX-.12f && eye.x>HousePlaneX-15f && eye.z>16f && eye.z<32f;
        pane.enabled=inside;
        if(!inside || Time.unscaledTime<nextFrame || Vector3.Dot(viewer.transform.forward,Vector3.right)<.10f) return;
        if(!GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(viewer),pane.bounds)) return;
        nextFrame=Time.unscaledTime+1f/15f;
        // A translation maps the existing east window onto the northeast
        // corner of the roof. Its screen-right direction is world -Z.
        Vector3 worldEye=new Vector3(WorldPlaneX+eye.x-HousePlaneX,FloorY+eye.y-VillaInteriorEnvironment.Level,6.3f+eye.z-25.25f);
        cityCamera.transform.SetPositionAndRotation(worldEye,Quaternion.LookRotation(Vector3.right,Vector3.up));
        cityCamera.clearFlags=viewer.clearFlags; cityCamera.backgroundColor=viewer.backgroundColor;
        cityCamera.cullingMask=viewer.cullingMask;
        const float near=.08f;
        Vector3 lowerLeft=cityCamera.worldToCameraMatrix.MultiplyPoint(new Vector3(WorldPlaneX,FloorY+.64f,7.49f));
        Vector3 upperRight=cityCamera.worldToCameraMatrix.MultiplyPoint(new Vector3(WorldPlaneX,FloorY+3.96f,5.11f));
        float distance=-lowerLeft.z;
        if(distance<.12f) return;
        cityCamera.projectionMatrix=Matrix4x4.Frustum(lowerLeft.x*near/distance,upperRight.x*near/distance,
                                                     lowerLeft.y*near/distance,upperRight.y*near/distance,near,1200f);
        cityCamera.Render(); RenderedFrames++;
    }
    private void OnDestroy()
    {
        if(output!=null) { output.Release(); Destroy(output); }
        if(material!=null) Destroy(material);
        if(mesh!=null) Destroy(mesh);
    }
}
