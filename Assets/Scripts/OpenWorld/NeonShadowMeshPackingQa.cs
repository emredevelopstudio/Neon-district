using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// Diagnostic only. Extract the same LOD indices into a single-LOD buffer.
// Every referenced vertex attribute is copied byte-for-byte; no surface,
// material, normal, UV, tangent, winding or duplicate triangle is altered.
public static class NeonShadowMeshPackingQa
{
    public static Mesh Extract(Mesh source, int lod)
    {
        if (!NeonSaveSystem.IsDiagnosticRun)
            throw new InvalidOperationException("Protected shadow diagnostic required");
        return ExtractGeometry(source, lod);
    }

    public static Mesh ExtractGeometry(Mesh source, int lod)
    {
        if (!source.isReadable || lod < 0 || lod >= source.lodCount)
            throw new InvalidOperationException("Packed shadow diagnostic requires readable native LOD data");
        var referenced = new List<int>();
        var mapping = new int[source.vertexCount]; Array.Fill(mapping, -1);
        var indices = new int[source.subMeshCount][];
        for (int sub = 0; sub < indices.Length; sub++)
        {
            if (source.GetTopology(sub) != MeshTopology.Triangles) throw new InvalidOperationException("Non-triangle shadow data");
            indices[sub] = source.GetIndices(sub, lod, true);
            foreach (int old in indices[sub])
            {
                if (old < 0 || old >= mapping.Length) throw new InvalidOperationException("Invalid shadow vertex index");
                if (mapping[old] < 0) { mapping[old] = referenced.Count; referenced.Add(old); }
            }
        }
        if (referenced.Count == 0) throw new InvalidOperationException("Empty packed shadow mesh");
        var result = new Mesh { name = source.name + " exact packed shadow LOD", indexFormat = referenced.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        try
        {
            result.SetVertexBufferParams(referenced.Count, source.GetVertexAttributes());
            using (var data = Mesh.AcquireReadOnlyMeshData(source))
            for (int stream = 0; stream < source.vertexBufferCount; stream++)
            {
                int stride = source.GetVertexBufferStride(stream);
                if (result.GetVertexBufferStride(stream) != stride) throw new InvalidOperationException("Shadow vertex layout changed");
                var original = data[0].GetVertexData<byte>(stream);
                using (var copy = new NativeArray<byte>(referenced.Count * stride, Allocator.Temp, NativeArrayOptions.UninitializedMemory))
                {
                    for (int i = 0; i < referenced.Count; i++) NativeArray<byte>.Copy(original, referenced[i] * stride, copy, i * stride, stride);
                    result.SetVertexBufferData(copy, 0, 0, copy.Length, stream, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                }
            }
            result.subMeshCount = indices.Length;
            for (int sub = 0; sub < indices.Length; sub++)
            {
                for (int i = 0; i < indices[sub].Length; i++) indices[sub][i] = mapping[indices[sub][i]];
                result.SetIndices(indices[sub], MeshTopology.Triangles, sub, false);
            }
            // Retain the source culling bounds so this comparison isolates
            // buffer packing rather than different visibility thresholds.
            result.bounds = source.bounds;
            result.OptimizeIndexBuffers(); result.OptimizeReorderVertexBuffer();
            return result;
        }
        catch { UnityEngine.Object.Destroy(result); throw; }
    }
}
