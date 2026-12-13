using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class NeonPerformanceQa
{
    [Serializable] sealed class ParkedBatchEvidence
    {
        public string method="Protected native-player experiment on parked displays only. Full triangles, materials, UVs and vertex attributes retained. GPU cache reorders exact geometry; Unity static batching retains individual renderers and culling. Preparation and rebuilding the original displays occur outside probes. No normal-play optimization is enabled by this diagnostic.";
        public int displays,cacheFilters,cacheMeshes,batchInputs,batchRenderers;
        public long originalVertices,cachedVertices,originalIndices,cachedIndices;
        public double cachePreparationMs,batchPreparationMs;
    }
    sealed class ParkedMeshSwap {public MeshFilter filter;public Mesh original,candidate;}
    List<GameObject> ParkedRoots(VillaVehicleSelection selection)
    {
        var dictionary=(IDictionary)typeof(VillaVehicleSelection).GetField("parked",Hidden).GetValue(selection);
        var roots=new List<GameObject>();
        foreach(DictionaryEntry entry in dictionary)if(entry.Value is GameObject root)roots.Add(root);
        return roots;
    }
    static bool BatchOpaque(MeshRenderer renderer,bool gpuCache=false)
    {
        if(renderer==null||!renderer.enabled||renderer.forceRenderingOff||!renderer.gameObject.activeInHierarchy||renderer.isPartOfStaticBatch||(!gpuCache&&renderer.HasPropertyBlock()))return false;
        foreach(var material in renderer.sharedMaterials)
        {
            if(material==null||material.shader==null||material.renderQueue>=2450)return false;
            string shader=material.shader.name;
            // The two installed glTF graphs have no vertex input edges and no
            // VertexID nodes. Their original vertex attributes remain intact.
            if(shader!="Universal Render Pipeline/Lit"&&shader!="Universal Render Pipeline/Simple Lit"&&shader!="Universal Render Pipeline/Unlit"&&
                shader!="Shader Graphs/glTF-pbrMetallicRoughness"&&shader!="Shader Graphs/glTF-pbrMetallicRoughness-Clearcoat")return false;
            if(!string.Equals(material.GetTag("DisableBatching",false,"False"),"False",StringComparison.OrdinalIgnoreCase))return false;
        }
        return true;
    }
    IEnumerator SurveyGarageBatches(VillaVehicleSelection selection)
    {
        Require(NeonSaveSystem.IsDiagnosticRun,"Garage batching requires protected diagnostics");
        var evidence=new ParkedBatchEvidence();report.method=evidence.method;
        site=new Site{name="Villa-Sa-Cala-Garage-Batches",start=anchor.transform.position};
        var roots=ParkedRoots(selection);evidence.displays=roots.Count;
        var swaps=new List<ParkedMeshSwap>();var cache=new Dictionary<Mesh,Mesh>();
        float oldTime=Time.timeScale;Time.timeScale=0;
        NeonInteriorVehicleVisibility.SetForDiagnostic(false);NeonRoofShadowGuard.SetForDiagnostic(false);
        try
        {
            long started=System.Diagnostics.Stopwatch.GetTimestamp();
            foreach(var root in roots)
            {
                foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var source=filter.sharedMesh;var renderer=filter.GetComponent<MeshRenderer>();
                    if(source==null||!source.isReadable||source.blendShapeCount>0||!BatchOpaque(renderer,true))continue;
                    if(!cache.TryGetValue(source,out var candidate))
                    {
                        candidate=NeonF82GeometryCache.Compact(source);if(candidate==null)continue;
                        candidate.OptimizeIndexBuffers();candidate.OptimizeReorderVertexBuffer();
                        Require(candidate.subMeshCount==source.subMeshCount,"GPU cache changed submeshes");
                        evidence.originalVertices+=source.vertexCount;evidence.cachedVertices+=candidate.vertexCount;
                        for(int sub=0;sub<source.subMeshCount;sub++)
                        {
                            Require(source.GetIndexCount(sub)==candidate.GetIndexCount(sub),"GPU cache changed triangle count");
                            evidence.originalIndices+=source.GetIndexCount(sub);evidence.cachedIndices+=candidate.GetIndexCount(sub);
                        }
                        cache.Add(source,candidate);
                    }
                    swaps.Add(new ParkedMeshSwap{filter=filter,original=source,candidate=candidate});
                }
            }
            evidence.cachePreparationMs=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
            evidence.cacheFilters=swaps.Count;evidence.cacheMeshes=cache.Count;
            Require(swaps.Count>0,"No eligible parked meshes for comparison");
            double until=Time.realtimeSinceStartupAsDouble+30;
            while(Time.realtimeSinceStartupAsDouble<until)yield return EndFrame;
            report.isolation="none";yield return Measure("Isolation-00-none",10,false,false);
            foreach(var swap in swaps)swap.filter.sharedMesh=swap.candidate;
            report.isolation="parked-gpu-cache";yield return Measure("Isolation-01-parked-gpu-cache",10,false,false);
            foreach(var swap in swaps)swap.filter.sharedMesh=swap.original;
            report.isolation="none";yield return Measure("Isolation-02-none",10,false,false);
            started=System.Diagnostics.Stopwatch.GetTimestamp();
            foreach(var root in roots)
            {
                var inputs=new List<GameObject>();
                foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var source=filter.sharedMesh;
                    if(source!=null&&source.isReadable&&source.vertexCount>0&&source.blendShapeCount==0&&BatchOpaque(filter.GetComponent<MeshRenderer>()))inputs.Add(filter.gameObject);
                }
                if(inputs.Count<2)continue;
                StaticBatchingUtility.Combine(inputs.ToArray(),root);evidence.batchInputs+=inputs.Count;
                foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))if(renderer.isPartOfStaticBatch)evidence.batchRenderers++;
            }
            evidence.batchPreparationMs=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
            Require(evidence.batchRenderers>0,"Static batching did not accept any parked renderer");
            report.isolation="parked-static-batch";yield return Measure("Isolation-03-parked-static-batch",10,false,false);
            typeof(VillaVehicleSelection).GetMethod("RefreshParked",Hidden).Invoke(selection,null);
            yield return EndFrame;yield return EndFrame;
            report.isolation="none";yield return Measure("Isolation-04-none",10,false,false);
        }
        finally
        {
            foreach(var swap in swaps)if(swap.filter!=null)swap.filter.sharedMesh=swap.original;
            foreach(var mesh in cache.Values)if(mesh!=null)Destroy(mesh);
            Time.timeScale=oldTime;
            File.WriteAllText(Path.Combine(output,"Garage-batch-evidence.json"),JsonUtility.ToJson(evidence,true));
        }
    }
}
