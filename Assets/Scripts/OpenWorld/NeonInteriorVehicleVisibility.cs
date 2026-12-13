using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Conservative interior visibility: only a complete vehicle AABB covered by
// one known solid, opaque cube face can be omitted from the colour pass.
// Its shadows, lights, colliders and interaction objects remain available.
public sealed class NeonInteriorVehicleVisibility : MonoBehaviour
{
    const bool ApprovedForNormalPlay=false;
    static NeonInteriorVehicleVisibility instance;
    static bool diagnosticEnabled;
    sealed class Occluder { public BoxCollider box; public MeshRenderer renderer; public MeshFilter filter; public Mesh original; }
    sealed class Display { public GameObject root; public readonly List<Renderer> renderers=new List<Renderer>(384); }
    struct Box { public Matrix4x4 inverse; public Vector3 center,size; }
    struct Change { public Renderer renderer; public ShadowCastingMode shadows; public bool forceOff; }
    readonly List<Occluder> occluders=new List<Occluder>(256);
    readonly List<Display> displays=new List<Display>(8);
    readonly List<Box> boxes=new List<Box>(256);
    readonly List<Change> changes=new List<Change>(4096);
    public static int LastFrame { get; private set; }=-1;
    public static int LastHiddenModels { get; private set; }
    public static double LastCpuMs { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){instance=null;diagnosticEnabled=false;LastFrame=-1;LastHiddenModels=0;LastCpuMs=0;}
    static NeonInteriorVehicleVisibility Ensure()
    {
        if(instance==null)instance=new GameObject("Conservative villa vehicle visibility").AddComponent<NeonInteriorVehicleVisibility>();
        return instance;
    }
    public static void RegisterOpaqueBox(GameObject root)
    {
        if(!ApprovedForNormalPlay&&!NeonSaveSystem.IsDiagnosticRun)return;
        if(!Application.isPlaying||root==null)return;
        var box=root.GetComponent<BoxCollider>();var renderer=root.GetComponent<MeshRenderer>();var filter=root.GetComponent<MeshFilter>();
        if(box==null||renderer==null||filter==null||filter.sharedMesh==null)return;
        // This registration is called only by the existing solid-cube builder.
        var mesh=filter.sharedMesh;
        if(mesh.vertexCount!=24||(mesh.bounds.center-box.center).sqrMagnitude>1e-6f||(mesh.bounds.size-box.size).sqrMagnitude>1e-6f)return;
        Ensure().occluders.Add(new Occluder{box=box,renderer=renderer,filter=filter,original=mesh});
    }
    public static void RegisterParkedVehicle(GameObject root)
    {
        if(!ApprovedForNormalPlay&&!NeonSaveSystem.IsDiagnosticRun)return;
        if(!Application.isPlaying||root==null)return;
        Ensure().displays.Add(new Display{root=root});
    }
    public static void SetForDiagnostic(bool enabled)
    {
        if(!NeonSaveSystem.IsDiagnosticRun)throw new InvalidOperationException("Interior visibility reference requires a protected diagnostic");
        diagnosticEnabled=enabled;
    }
    void OnEnable(){RenderPipelineManager.beginCameraRendering+=BeginCamera;RenderPipelineManager.endCameraRendering+=EndCamera;}
    void OnDisable(){RenderPipelineManager.beginCameraRendering-=BeginCamera;RenderPipelineManager.endCameraRendering-=EndCamera;Restore();}
    void OnDestroy(){if(instance==this)instance=null;}
    static bool Solid(Occluder item,Camera camera)
    {
        if(item.box==null||item.renderer==null||item.filter==null||item.filter.sharedMesh!=item.original||
           !item.box.enabled||item.box.isTrigger||!item.renderer.enabled||item.renderer.forceRenderingOff||
           !item.renderer.gameObject.activeInHierarchy||item.renderer.shadowCastingMode==ShadowCastingMode.ShadowsOnly||
           (camera.cullingMask&(1<<item.renderer.gameObject.layer))==0||item.box.transform.localToWorldMatrix.determinant<=0)return false;
        var material=item.renderer.sharedMaterial;
        if(material==null||material.shader==null||material.renderQueue>=2450)return false;
        string shader=material.shader.name;
        if(shader!="Universal Render Pipeline/Lit"&&shader!="Universal Render Pipeline/Simple Lit")return false;
        if(material.IsKeywordEnabled("_ALPHATEST_ON")||material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"))return false;
        if(material.HasProperty("_AlphaClip")&&material.GetFloat("_AlphaClip")>.5f)return false;
        if(material.HasProperty("_Surface")&&material.GetFloat("_Surface")>.5f)return false;
        if(material.HasProperty("_Cull")&&Mathf.RoundToInt(material.GetFloat("_Cull"))==1)return false;
        return true;
    }
    void BeginCamera(ScriptableRenderContext context,Camera camera)
    {
        Restore();
        bool enabled=NeonSaveSystem.IsDiagnosticRun?diagnosticEnabled:ApprovedForNormalPlay;
        if(!enabled||camera.cameraType!=CameraType.Game||camera.orthographic||camera.stereoEnabled)return;
        long started=System.Diagnostics.Stopwatch.GetTimestamp();
        LastFrame=Time.frameCount;LastHiddenModels=0;
        boxes.Clear();
        for(int i=occluders.Count-1;i>=0;i--)
        {
            var o=occluders[i];if(o.box==null){occluders.RemoveAt(i);continue;}
            if(Solid(o,camera))boxes.Add(new Box{inverse=o.box.transform.worldToLocalMatrix,center=o.box.center,size=o.box.size});
        }
        Vector3 eye=camera.transform.position;
        for(int i=displays.Count-1;i>=0;i--)
        {
            var display=displays[i];
            if(display.root==null){displays.RemoveAt(i);continue;}
            if(!display.root.activeInHierarchy)continue;
            display.root.GetComponentsInChildren<Renderer>(false,display.renderers);
            Bounds bounds=default;bool found=false;
            foreach(var r in display.renderers)
            {
                if(r==null||!r.enabled||r.forceRenderingOff||r.shadowCastingMode==ShadowCastingMode.ShadowsOnly)continue;
                if(!found){bounds=r.bounds;found=true;}else bounds.Encapsulate(r.bounds);
            }
            if(!found)continue;
            bool hidden=false;
            foreach(var box in boxes)if(CoversBounds(box.inverse,box.center,box.size,eye,bounds)){hidden=true;break;}
            if(!hidden)continue;
            LastHiddenModels++;
            foreach(var r in display.renderers)
            {
                if(r==null||!r.enabled||r.forceRenderingOff)continue;
                var mode=r.shadowCastingMode;
                // Preserve two-sided casters rather than alter their silhouette.
                if(mode!=ShadowCastingMode.On&&mode!=ShadowCastingMode.Off)continue;
                changes.Add(new Change{renderer=r,shadows=mode,forceOff=r.forceRenderingOff});
                if(mode==ShadowCastingMode.On)r.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
                else r.forceRenderingOff=true;
            }
        }
        LastCpuMs=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
    }
    void EndCamera(ScriptableRenderContext context,Camera camera)=>Restore();
    void Restore()
    {
        foreach(var change in changes)if(change.renderer!=null)
        {change.renderer.shadowCastingMode=change.shadows;change.renderer.forceRenderingOff=change.forceOff;}
        changes.Clear();
    }
    public static bool CoversBounds(Matrix4x4 inverse,Vector3 center,Vector3 size,Vector3 worldEye,Bounds target)
    {
        Vector3 eye=inverse.MultiplyPoint3x4(worldEye),half=size*.5f;
        if(!Finite(eye)||!Finite(center)||!Finite(size)||!Finite(target.center)||!Finite(target.extents)||
           size.x<=0||size.y<=0||size.z<=0||target.extents.x<0||target.extents.y<0||target.extents.z<0)return false;
        const float margin=.001f;
        for(int axis=0;axis<3;axis++)
        {
            float lo=center[axis]-half[axis],hi=center[axis]+half[axis];
            bool fromLow=eye[axis]<lo-margin,fromHigh=eye[axis]>hi+margin;
            if(!fromLow&&!fromHigh)continue;
            float face=fromLow?lo:hi;bool covers=true;
            int a=(axis+1)%3,b=(axis+2)%3;
            for(int corner=0;corner<8;corner++)
            {
                Vector3 p=target.center+Vector3.Scale(target.extents,new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1));
                p=inverse.MultiplyPoint3x4(p);
                if(!Finite(p))return false;
                // Every corner must lie beyond the whole box, not inside it.
                if(fromLow?p[axis]<=hi+margin:p[axis]>=lo-margin){covers=false;break;}
                float t=(face-eye[axis])/(p[axis]-eye[axis]);
                if(t<=0||t>=1){covers=false;break;}
                Vector3 hit=eye+(p-eye)*t;
                if(hit[a]<=center[a]-half[a]+margin||hit[a]>=center[a]+half[a]-margin||
                   hit[b]<=center[b]-half[b]+margin||hit[b]>=center[b]+half[b]-margin){covers=false;break;}
            }
            if(covers)return true;
        }
        return false;
    }
    static bool Finite(Vector3 value)=>float.IsFinite(value.x)&&float.IsFinite(value.y)&&float.IsFinite(value.z);
}
