using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// Opt-in exact-data experiment. Compaction removes only vertices which no
// triangle references; all vertex streams are copied byte for byte. The second
// variant additionally tests Unity's hardware vertex/index cache ordering.
public sealed class NeonVehicleMeshCacheQa : MonoBehaviour
{
    sealed class Entry {public Mesh compact,ordered;}
    sealed class Binding {public MeshFilter filter;public Mesh original;public Entry entry;}
    readonly List<Binding> bindings=new List<Binding>();
    readonly Dictionary<(Mesh,bool),Entry> entries=new Dictionary<(Mesh,bool),Entry>();
    public int FilterCount=>bindings.Count;
    public static NeonVehicleMeshCacheQa Prepare(Transform car)
    {
        var model=car.Find("Selected car - bmw_m4_f82");if(model==null)return null;
        var go=new GameObject("F82 exact vertex cache experiment");go.transform.SetParent(model,false);
        var result=go.AddComponent<NeonVehicleMeshCacheQa>();result.Build(model);return result;
    }
    void Build(Transform model)
    {
        long before=0,after=0,triangles=0;
        foreach(var filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer=filter.GetComponent<MeshRenderer>();var source=filter.sharedMesh;
            if(renderer==null||!renderer.enabled||!renderer.gameObject.activeInHierarchy||source==null||!source.isReadable||source.blendShapeCount>0)continue;
            if(source.name.IndexOf("needle",StringComparison.OrdinalIgnoreCase)>=0)continue;
            bool opaque=true;
            foreach(var material in renderer.sharedMaterials)if(material!=null&&material.renderQueue>=2450)opaque=false;
            var key=(source,opaque);
            if(!entries.TryGetValue(key,out var entry))
            {
                Mesh compact=NeonF82GeometryCache.Compact(source);if(compact==null)continue;
                var ordered=opaque?Instantiate(compact):compact;
                if(opaque){ordered.name=source.name;ordered.OptimizeIndexBuffers();ordered.OptimizeReorderVertexBuffer();}
                entry=new Entry{compact=compact,ordered=ordered};entries.Add(key,entry);
                before+=source.vertexCount;after+=compact.vertexCount;
                for(int sub=0;sub<source.subMeshCount;sub++)triangles+=source.GetIndexCount(sub)/3;
            }
            bindings.Add(new Binding{filter=filter,original=source,entry=entry});
        }
        Debug.Log("F82 EXACT VERTEX CACHE PREPARED filters="+FilterCount+" meshes="+entries.Count+" verticesBefore="+before+" verticesReferenced="+after+" unchangedTriangles="+triangles+"; exact byte copies of all vertex streams, transparent triangle order retained, animated needles excluded");
    }
    public void SetVariant(int variant)
    {
        foreach(var binding in bindings)if(binding.filter!=null)
            binding.filter.sharedMesh=variant==1?binding.entry.compact:variant==2?binding.entry.ordered:binding.original;
    }
    void OnDestroy()
    {
        SetVariant(0);
        foreach(var entry in entries.Values){if(entry.ordered!=entry.compact)Destroy(entry.ordered);Destroy(entry.compact);}
    }
}
