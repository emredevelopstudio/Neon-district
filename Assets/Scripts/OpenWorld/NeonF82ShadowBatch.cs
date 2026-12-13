using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Exact-topology experiment, initially opt-in QA only. Visible meshes, materials,
// glass, wheels and animated controls are untouched. No simplified shadow proxy.
public sealed class NeonF82ShadowBatch : MonoBehaviour
{
    sealed class Source {public MeshRenderer renderer;public ShadowCastingMode mode;}
    sealed class Group {public Material material;public readonly List<CombineInstance> parts=new List<CombineInstance>();public readonly List<Source> sources=new List<Source>();}
    readonly List<Source> sources=new List<Source>();
    readonly List<Mesh> meshes=new List<Mesh>();
    Transform outputs;
    bool active;
    public int SourceCount=>sources.Count;
    public int BatchCount=>meshes.Count;
    public static NeonF82ShadowBatch Prepare(Transform car)
    {
        var model=car.Find("Selected car - bmw_m4_f82");
        if(model==null || model.childCount==0)return null;
        var go=new GameObject("F82 exact-topology shadow batching experiment");
        go.transform.SetParent(model,false);
        var result=go.AddComponent<NeonF82ShadowBatch>();result.Build(model.GetChild(0));return result;
    }
    void Build(Transform body)
    {
        outputs=new GameObject("Exact opaque shadow batches").transform;outputs.SetParent(transform,false);
        var groups=new Dictionary<string,Group>();
        foreach(var renderer in body.GetComponentsInChildren<MeshRenderer>(true))
        {
            if(!renderer.enabled||!renderer.gameObject.activeInHierarchy||renderer.forceRenderingOff||renderer.HasPropertyBlock())continue;
            if(renderer.shadowCastingMode!=ShadowCastingMode.On)continue;
            bool animated=false;
            for(var p=renderer.transform;p!=null&&p!=body;p=p.parent)
                if(p.name.IndexOf("steer",StringComparison.OrdinalIgnoreCase)>=0||p.name.IndexOf("rolling",StringComparison.OrdinalIgnoreCase)>=0||p.name.IndexOf("needle",StringComparison.OrdinalIgnoreCase)>=0)
                {animated=true;break;}
            var filter=renderer.GetComponent<MeshFilter>();var mesh=filter!=null?filter.sharedMesh:null;
            if(animated||mesh==null||!mesh.isReadable||mesh.subMeshCount!=1||mesh.name.IndexOf("needle",StringComparison.OrdinalIgnoreCase)>=0)continue;
            var materials=renderer.sharedMaterials;if(materials.Length!=1||materials[0]==null)continue;
            var material=materials[0];
            if(material.shader.name.IndexOf("glTF",StringComparison.OrdinalIgnoreCase)<0||material.renderQueue>=2450)continue;
            if(material.IsKeywordEnabled("_ALPHATEST_ON")||material.IsKeywordEnabled("_ALPHATEST")||material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"))continue;
            if(material.HasProperty("baseColorFactor")&&material.GetColor("baseColorFactor").a<.999f)continue;
            Matrix4x4 matrix=outputs.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            // A reflected transform needs a winding conversion; retain its
            // original renderer rather than risk a different shadow silhouette.
            if(matrix.determinant<=0)continue;
            int cull=material.HasProperty("_CullMode")?Mathf.RoundToInt(material.GetFloat("_CullMode")):
                material.HasProperty("_Cull")?Mathf.RoundToInt(material.GetFloat("_Cull")):2;
            string key=material.shader.name+"/"+cull+"/"+string.Join(";",material.shaderKeywords);
            if(!groups.TryGetValue(key,out var group)){group=new Group{material=material};groups.Add(key,group);}
            group.parts.Add(new CombineInstance{mesh=mesh,subMeshIndex=0,transform=matrix});
            group.sources.Add(new Source{renderer=renderer,mode=renderer.shadowCastingMode});
        }
        long triangles=0;
        foreach(var group in groups.Values)
        {
            if(group.parts.Count<2)continue;
            var mesh=new Mesh{name="F82 unchanged opaque shadow triangles",indexFormat=IndexFormat.UInt32};
            mesh.CombineMeshes(group.parts.ToArray(),true,true,false);mesh.RecalculateBounds();
            triangles+=mesh.GetIndexCount(0)/3;meshes.Add(mesh);
            var go=new GameObject("F82 exact shadow batch "+meshes.Count);go.transform.SetParent(outputs,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=group.material;
            renderer.shadowCastingMode=ShadowCastingMode.ShadowsOnly;renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            sources.AddRange(group.sources);
        }
        outputs.gameObject.SetActive(false);
        Debug.Log("F82 EXACT SHADOW BATCH PREPARED sources="+SourceCount+" batches="+BatchCount+" unchangedTriangles="+triangles+"; glass, wheels, animated controls and mirrored transforms excluded");
    }
    public void SetBatching(bool value)
    {
        if(active==value)return;active=value;
        foreach(var source in sources)if(source.renderer!=null)source.renderer.shadowCastingMode=value?ShadowCastingMode.Off:source.mode;
        if(outputs!=null)outputs.gameObject.SetActive(value);
    }
    void OnDestroy(){SetBatching(false);foreach(var mesh in meshes)if(mesh!=null)Destroy(mesh);}
}
