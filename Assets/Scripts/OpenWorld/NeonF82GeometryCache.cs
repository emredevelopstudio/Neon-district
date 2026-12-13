using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// Exact F82 geometry, reordered once per source mesh for the GPU vertex cache.
// No triangle, material, UV, normal or tangent is removed. Transparent meshes
// and the mutable instrument needles retain their original buffers and order.
public static class NeonF82GeometryCache
{
    static readonly Dictionary<Mesh,Mesh> optimized=new Dictionary<Mesh,Mesh>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){optimized.Clear();}
    internal static void Apply(GameObject model)
    {
        if(!NeonWorldQualityPackage.Enabled)return;
        int count=0;
        foreach(var filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var source=filter.sharedMesh;var renderer=filter.GetComponent<MeshRenderer>();
            if(source==null||renderer==null||!source.isReadable||source.blendShapeCount>0||filter.name=="Mesh.295")continue;
            bool opaque=true;foreach(var material in renderer.sharedMaterials)if(material!=null&&material.renderQueue>=2450)opaque=false;
            if(!opaque)continue;
            if(!optimized.TryGetValue(source,out var cached) || cached==null)
            {
                cached=Compact(source);if(cached==null)continue;
                cached.OptimizeIndexBuffers();cached.OptimizeReorderVertexBuffer();
                optimized[source]=cached;
            }
            filter.sharedMesh=cached;count++;
        }
        Debug.Log("F82 exact GPU cache ready meshes="+count+"; unchanged triangles and vertex attributes; shared across repeated models; transparent meshes and animated needles unchanged");
    }
    internal static Mesh Compact(Mesh source)
    {
        int submeshes=source.subMeshCount;var indices=new int[submeshes][];
        var mapping=new int[source.vertexCount];Array.Fill(mapping,-1);
        var referenced=new List<int>(source.vertexCount);
        for(int sub=0;sub<submeshes;sub++)
        {
            if(source.GetTopology(sub)!=MeshTopology.Triangles)return null;
            indices[sub]=source.GetIndices(sub);
            foreach(int old in indices[sub])if(mapping[old]<0){mapping[old]=referenced.Count;referenced.Add(old);}
        }
        if(referenced.Count==0)return null;
        var result=new Mesh{name=source.name,indexFormat=referenced.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
        try
        {
            result.SetVertexBufferParams(referenced.Count,source.GetVertexAttributes());
            using(var data=Mesh.AcquireReadOnlyMeshData(source))
            for(int stream=0;stream<source.vertexBufferCount;stream++)
            {
                int stride=source.GetVertexBufferStride(stream);
                if(result.GetVertexBufferStride(stream)!=stride)throw new InvalidOperationException("Vertex layout mismatch: "+source.name);
                var original=data[0].GetVertexData<byte>(stream);
                using(var copy=new NativeArray<byte>(referenced.Count*stride,Allocator.Temp,NativeArrayOptions.UninitializedMemory))
                {
                    for(int i=0;i<referenced.Count;i++)NativeArray<byte>.Copy(original,referenced[i]*stride,copy,i*stride,stride);
                    result.SetVertexBufferData(copy,0,0,copy.Length,stream,MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontValidateIndices);
                }
            }
            result.subMeshCount=submeshes;
            for(int sub=0;sub<submeshes;sub++)
            {
                for(int i=0;i<indices[sub].Length;i++)indices[sub][i]=mapping[indices[sub][i]];
                result.SetIndices(indices[sub],MeshTopology.Triangles,sub,false);
            }
            result.RecalculateBounds();return result;
        }
        catch{UnityEngine.Object.Destroy(result);throw;}
    }
}
