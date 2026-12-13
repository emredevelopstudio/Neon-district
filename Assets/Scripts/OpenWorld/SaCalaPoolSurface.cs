using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Saved basin geometry and animated water at the actual rooftop pool. Roof
// collision and the existing pool guard stay authoritative for walking safety.
[DisallowMultipleComponent]
public sealed class SaCalaPoolSurface : MonoBehaviour
{
    private readonly List<Mesh> meshes=new List<Mesh>();
    public Transform Water { get; private set; }
    public const float SurfaceHeight=7.29f, BottomHeight=6.15f;
    private UniversalAdditionalCameraData samplingCamera;
    private bool oldDepth,oldColor;
    private IEnumerator Start()
    {
        yield return null; // the existing terrace dressing finishes first
        var old=transform.Find("Roof pool water");
        var source=Resources.Load<GameObject>("VillaPrivateSuite/RoofPool");
        if(old==null || source==null){Debug.LogWarning("Pool basin asset unavailable; retaining the original pool.");yield break;}
        var pool=Instantiate(source,transform,false);pool.name="Roof pool - water and tiled basin";
        pool.transform.position+=NeonExactPoiLayout.HomeOffset;
        Water=pool.transform.Find("Water surface");
        if(Water==null){Destroy(pool);yield break;}
        foreach(string label in new[]{"Roof pool water","Roof pool glint","Terrace water reflection"})
            foreach(Transform item in transform)if(item.name==label)foreach(var r in item.GetComponentsInChildren<Renderer>())r.enabled=false;
        // These stacked opaque roof slabs previously filled the water volume.
        // Cut their visual opening while retaining their original colliders.
        foreach(string label in new[]{"Roof terrace teak deck","Roof terrace limestone paving","Villa upper roof cap","Villa upper roof"})
        {
            var slab=transform.Find(label);if(slab==null)continue;
            var r=slab.GetComponent<Renderer>();if(r==null || !r.enabled)continue;
            Ring(label+" around pool",r.bounds,r.sharedMaterial);r.enabled=false;
        }
        yield return null;yield return null;
        var probe=pool.GetComponentInChildren<ReflectionProbe>();
        if(probe!=null && SystemInfo.supportsRenderTextures)probe.RenderProbe();
    }
    private void Update()
    {
        var camera=Camera.main;bool near=camera!=null && Water!=null && camera.transform.position.y>SurfaceHeight+.15f && camera.transform.position.y<SurfaceHeight+6f && Vector3.Distance(camera.transform.position,Water.position)<25f;
        if(samplingCamera!=null && (!near || samplingCamera.gameObject!=camera.gameObject))RestoreSampling();
        if(near && samplingCamera==null)
        {
            samplingCamera=camera.GetUniversalAdditionalCameraData();oldDepth=samplingCamera.requiresDepthTexture;oldColor=samplingCamera.requiresColorTexture;
            samplingCamera.requiresDepthTexture=true;samplingCamera.requiresColorTexture=true;
        }
    }
    private void RestoreSampling(){if(samplingCamera!=null){samplingCamera.requiresDepthTexture=oldDepth;samplingCamera.requiresColorTexture=oldColor;}samplingCamera=null;}
    private void Ring(string label,Bounds b,Material material)
    {
        var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();
        float poolWest=-21.7f+NeonExactPoiLayout.HomeOffset.x,poolEast=-16.3f+NeonExactPoiLayout.HomeOffset.x;
        float poolSouth=-2.9f+NeonExactPoiLayout.HomeOffset.z,poolNorth=4.1f+NeonExactPoiLayout.HomeOffset.z;
        Quad(b.min.x,poolWest,b.min.z,b.max.z,b.max.y,v,uv,t);
        Quad(poolEast,b.max.x,b.min.z,b.max.z,b.max.y,v,uv,t);
        Quad(poolWest,poolEast,b.min.z,poolSouth,b.max.y,v,uv,t);
        Quad(poolWest,poolEast,poolNorth,b.max.z,b.max.y,v,uv,t);
        var mesh=new Mesh{name=label};mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateBounds();meshes.Add(mesh);
        var go=new GameObject(label);go.transform.SetParent(transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;
    }
    private static void Quad(float x0,float x1,float z0,float z1,float y,List<Vector3> v,List<Vector2> uv,List<int> t)
    {
        if(x1<=x0 || z1<=z0)return;int start=v.Count;
        v.Add(new Vector3(x0,y,z0));v.Add(new Vector3(x0,y,z1));v.Add(new Vector3(x1,y,z1));v.Add(new Vector3(x1,y,z0));
        uv.Add(new Vector2(x0*.5f,z0*.5f));uv.Add(new Vector2(x0*.5f,z1*.5f));uv.Add(new Vector2(x1*.5f,z1*.5f));uv.Add(new Vector2(x1*.5f,z0*.5f));
        t.AddRange(new[]{start,start+1,start+2,start,start+2,start+3});
    }
    private void OnDisable(){RestoreSampling();}
    private void OnDestroy(){RestoreSampling();foreach(var mesh in meshes)if(mesh!=null)Destroy(mesh);}
}
