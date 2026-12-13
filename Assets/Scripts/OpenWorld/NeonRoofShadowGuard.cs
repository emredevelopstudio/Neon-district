using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Opt-in until native image and performance comparisons pass. Only shadows
// already fully hidden behind a closed opaque roof may be omitted.
public sealed class NeonRoofShadowGuard : MonoBehaviour
{
    // Native DX12/1080p: original/candidate/original controls plus eight
    // pixel-identical day/night camera pairs with filter padding (2026-11-09).
    const bool ApprovedForNormalPlay=true;
    static NeonRoofShadowGuard instance;
    static bool diagnostic;
    sealed class Roof {public BoxCollider box;public MeshRenderer renderer;public MeshFilter filter;public Mesh mesh;}
    sealed class Area {public Transform root;public float localRadius;}
    struct PreparedRoof {public Matrix4x4 inverse;public Vector3 center,size;public Bounds bounds;}
    struct Change {public Renderer renderer;public ShadowCastingMode mode;}
    readonly List<Roof> roofs=new List<Roof>();
    readonly List<PreparedRoof> activeRoofs=new List<PreparedRoof>();
    readonly List<PreparedRoof> nearbyRoofs=new List<PreparedRoof>();
    readonly List<Area> areas=new List<Area>();
    readonly List<GameObject> vehicles=new List<GameObject>();
    readonly List<Renderer> renderers=new List<Renderer>(512);
    readonly List<Material> materials=new List<Material>(16);
    readonly List<Change> changes=new List<Change>(2048);
    public static int LastHiddenModels {get;private set;}
    public static int LastHiddenRenderers {get;private set;}
    public static double LastCpuMs {get;private set;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){instance=null;diagnostic=ApprovedForNormalPlay&&Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-roof-shadow-reference")<0;LastHiddenModels=LastHiddenRenderers=0;LastCpuMs=0;}
    static NeonRoofShadowGuard Ensure()
    {if(instance==null)instance=new GameObject("Opaque roof shadow guard").AddComponent<NeonRoofShadowGuard>();return instance;}
    public static void RegisterRoof(GameObject root)
    {
        if(!Application.isPlaying||(!ApprovedForNormalPlay&&!NeonSaveSystem.IsDiagnosticRun))return;
        var box=root.GetComponent<BoxCollider>();var renderer=root.GetComponent<MeshRenderer>();var filter=root.GetComponent<MeshFilter>();
        if(box==null||renderer==null||filter==null||filter.sharedMesh==null)return;
        var mesh=filter.sharedMesh;
        if(mesh.vertexCount!=24||(mesh.bounds.center-box.center).sqrMagnitude>1e-6f||(mesh.bounds.size-box.size).sqrMagnitude>1e-6f)return;
        var owner=Ensure();owner.roofs.Add(new Roof{box=box,renderer=renderer,filter=filter,mesh=mesh});
        var parent=root.transform.parent;
        if(parent!=null)
        {
            var area=owner.areas.Find(a=>a.root==parent);
            if(area==null){area=new Area{root=parent};owner.areas.Add(area);}
            area.localRadius=Mathf.Max(area.localRadius,root.transform.localPosition.magnitude+root.transform.localScale.magnitude);
        }
    }
    public static void RegisterVehicle(GameObject root)
    {
        if(!Application.isPlaying||root==null||(!ApprovedForNormalPlay&&!NeonSaveSystem.IsDiagnosticRun))return;
        var owner=Ensure();for(int i=owner.vehicles.Count-1;i>=0;i--)if(owner.vehicles[i]==null)owner.vehicles.RemoveAt(i);
        if(!owner.vehicles.Contains(root))owner.vehicles.Add(root);
    }
    public static void SetForDiagnostic(bool value)
    {if(!NeonSaveSystem.IsDiagnosticRun)throw new InvalidOperationException("Roof comparison requires protected diagnostics");diagnostic=value;}
    void OnEnable(){RenderPipelineManager.beginCameraRendering+=Begin;RenderPipelineManager.endCameraRendering+=End;}
    void OnDisable(){RenderPipelineManager.beginCameraRendering-=Begin;RenderPipelineManager.endCameraRendering-=End;Restore();}
    void OnDestroy(){if(instance==this)instance=null;}
    static bool Solid(Roof roof)
    {
        if(roof.box==null||roof.renderer==null||roof.filter==null||roof.filter.sharedMesh!=roof.mesh||!roof.box.enabled||roof.box.isTrigger||
           !roof.renderer.enabled||roof.renderer.forceRenderingOff||!roof.renderer.gameObject.activeInHierarchy||
           roof.renderer.shadowCastingMode==ShadowCastingMode.Off||roof.box.transform.localToWorldMatrix.determinant<=0||
           (roof.mesh.bounds.center-roof.box.center).sqrMagnitude>1e-6f||(roof.mesh.bounds.size-roof.box.size).sqrMagnitude>1e-6f)return false;
        var m=roof.renderer.sharedMaterial;
        return m!=null&&m.shader!=null&&m.GetShaderPassEnabled("ShadowCaster")&&m.renderQueue<2450&&(m.shader.name=="Universal Render Pipeline/Lit"||m.shader.name=="Universal Render Pipeline/Simple Lit")&&
            !m.IsKeywordEnabled("_ALPHATEST_ON")&&!m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")&&
            (!m.HasProperty("_AlphaClip")||m.GetFloat("_AlphaClip")<.5f)&&(!m.HasProperty("_Surface")||m.GetFloat("_Surface")<.5f)&&
            (!m.HasProperty("_Cull")||Mathf.RoundToInt(m.GetFloat("_Cull"))!=1);
    }
    public static bool CoversDirectionalBounds(Matrix4x4 inverse,Vector3 centre,Vector3 size,Vector3 toLight,Bounds bounds)
    {
        Vector3 direction=inverse.MultiplyVector(toLight.normalized),half=size*.49f;
        if(!Finite(direction)||!Finite(half)||half.x<=0||half.y<=0||half.z<=0||direction.sqrMagnitude<1e-14f)return false;
        for(int corner=0;corner<8;corner++)
        {
            Vector3 p=inverse.MultiplyPoint3x4(bounds.center+Vector3.Scale(bounds.extents,new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1)))-centre;
            if(!Finite(p))return false;
            float enter=float.NegativeInfinity,exit=float.PositiveInfinity;
            for(int axis=0;axis<3;axis++)
            {
                if(Mathf.Abs(direction[axis])<1e-9f){if(Mathf.Abs(p[axis])>=half[axis])return false;continue;}
                float a=(-half[axis]-p[axis])/direction[axis],b=(half[axis]-p[axis])/direction[axis];
                enter=Mathf.Max(enter,Mathf.Min(a,b));exit=Mathf.Min(exit,Mathf.Max(a,b));
            }
            // t is in world metres; inset roof edges and reject bias/contact cases.
            if(!(enter>.25f&&exit>enter))return false;
        }
        return true;
    }
    static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
    void Begin(ScriptableRenderContext context,Camera camera)
    {
        Restore();LastHiddenModels=LastHiddenRenderers=0;LastCpuMs=0;
        if(!(NeonSaveSystem.IsDiagnosticRun?diagnostic:ApprovedForNormalPlay)||camera.cameraType!=CameraType.Game||camera.targetTexture!=null||camera.stereoEnabled)return;
        var pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        // Restrict the filter-padding proof to the validated shadow range and
        // atlas density. Other profiles retain every original caster.
        if(pipeline==null||pipeline.mainLightShadowmapResolution<2048||pipeline.shadowDistance>110||pipeline.shadowDistance<=2)return;
        bool near=false;
        foreach(var area in areas)if(area.root!=null)
        {
            var m=area.root.localToWorldMatrix;
            float scale=Mathf.Sqrt(m.m00*m.m00+m.m01*m.m01+m.m02*m.m02+m.m10*m.m10+m.m11*m.m11+m.m12*m.m12+m.m20*m.m20+m.m21*m.m21+m.m22*m.m22);
            float reach=area.localRadius*scale+pipeline.shadowDistance;
            if((camera.transform.position-area.root.position).sqrMagnitude<reach*reach){near=true;break;}
        }
        if(!near)return;
        long started=System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var lights=FindObjectsByType<Light>(FindObjectsSortMode.None);Light sun=null;
            foreach(var light in lights)if(light.enabled&&light.intensity>0&&light.type==LightType.Directional&&light.shadows!=LightShadows.None)
            {if(sun!=null)return;sun=light;}
            if(sun==null)return;
            var sunData=sun.GetComponent<UniversalAdditionalLightData>();
            if(sunData!=null&&sunData.customShadowLayers)return;
            Vector3 direction=-sun.transform.forward,eye=camera.transform.position;
            activeRoofs.Clear();
            foreach(var roof in roofs)if(roof.renderer!=null)
            {
                var boxBounds=roof.renderer.bounds;var delta=boxBounds.center-eye;
                var farthest=new Vector3(Mathf.Abs(delta.x),Mathf.Abs(delta.y),Mathf.Abs(delta.z))+boxBounds.extents;
                if(farthest.sqrMagnitude>(pipeline.shadowDistance-2)*(pipeline.shadowDistance-2))continue;
                if(Solid(roof)&&(camera.cullingMask&(1<<roof.renderer.gameObject.layer))!=0&&(sun.cullingMask&(1<<roof.renderer.gameObject.layer))!=0&&
                   (sun.renderingLayerMask&roof.renderer.renderingLayerMask)!=0)
                    activeRoofs.Add(new PreparedRoof{inverse=roof.box.transform.worldToLocalMatrix,center=roof.box.center,size=roof.box.size,bounds=boxBounds});
            }
            if(activeRoofs.Count==0)return;
            foreach(var vehicle in vehicles)
            {
                if(vehicle==null||!vehicle.activeInHierarchy)continue;
                vehicle.GetComponentsInChildren<Renderer>(false,renderers);Bounds bounds=default;bool found=false;
                foreach(var r in renderers)if(r.enabled&&!r.forceRenderingOff&&r.shadowCastingMode!=ShadowCastingMode.Off)
                {if(!found){bounds=r.bounds;found=true;}else bounds.Encapsulate(r.bounds);}
                if(!found)continue;
                bool local=false;
                foreach(var light in lights)if(light.enabled&&light.intensity>0&&light.type!=LightType.Directional&&light.shadows!=LightShadows.None&&
                    bounds.SqrDistance(light.transform.position)<=(light.range+.25f)*(light.range+.25f)){local=true;break;}
                if(local)continue;
                // Enclose the caster plus a world-space filter/bias margin.
                // This is conservative padding, never a smaller shadow mesh.
                var paddedBounds=bounds;paddedBounds.Expand(2f);
                // Walls can hide casters from a low sun as well. An expanded
                // world AABB ray test conservatively rejects distant boxes
                // before the exact parallel-ray tests on individual meshes.
                nearbyRoofs.Clear();
                var ray=new Ray(paddedBounds.center,direction);
                foreach(var roof in activeRoofs)
                {var expanded=roof.bounds;expanded.Expand(paddedBounds.size);if(expanded.IntersectRay(ray))nearbyRoofs.Add(roof);}
                if(nearbyRoofs.Count==0)continue;
                bool covered=false;
                foreach(var roof in nearbyRoofs)if(
                    CoversDirectionalBounds(roof.inverse,roof.center,roof.size,direction,paddedBounds)){covered=true;break;}
                bool omitted=false;
                foreach(var r in renderers)if(r.enabled&&!r.forceRenderingOff&&r.shadowCastingMode!=ShadowCastingMode.Off)
                {
                    if(!(r is MeshRenderer))continue;
                    bool canonical=true;r.GetSharedMaterials(materials);
                    foreach(var m in materials)if(m!=null&&m.shader!=null&&m.shader.name!="Universal Render Pipeline/Lit"&&m.shader.name!="Universal Render Pipeline/Simple Lit"&&
                        m.shader.name!="Shader Graphs/glTF-pbrMetallicRoughness"&&m.shader.name!="Shader Graphs/glTF-pbrMetallicRoughness-Clearcoat"){canonical=false;break;}
                    if(!canonical)continue;
                    bool hidden=covered;
                    if(!hidden)
                    {
                        var padded=r.bounds;padded.Expand(2f);
                        foreach(var roof in nearbyRoofs)if(CoversDirectionalBounds(roof.inverse,roof.center,roof.size,direction,padded)){hidden=true;break;}
                    }
                    if(!hidden)continue;
                    changes.Add(new Change{renderer=r,mode=r.shadowCastingMode});r.shadowCastingMode=ShadowCastingMode.Off;omitted=true;LastHiddenRenderers++;
                }
                if(omitted)LastHiddenModels++;
            }
        }
        finally{LastCpuMs=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;}
    }
    void End(ScriptableRenderContext context,Camera camera){Restore();}
    void Restore(){foreach(var change in changes)if(change.renderer!=null)change.renderer.shadowCastingMode=change.mode;changes.Clear();}
}
