using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// Explicit diagnostic only: change vertex stream layout, retaining every
// attribute byte, index, surface, material, transform and collider.
public sealed class NeonVehicleVertexLayoutQa : MonoBehaviour
{
    sealed class Binding { public MeshFilter filter; public Mesh original, packed; }
    readonly List<Binding> bindings = new List<Binding>();
    readonly Dictionary<Mesh, Mesh> packed = new Dictionary<Mesh, Mesh>();
    public int FilterCount => bindings.Count;
    public static NeonVehicleVertexLayoutQa Create(Transform root)
    {
        if (!NeonSaveSystem.IsDiagnosticRun) throw new InvalidOperationException("Vertex layout requires protected QA");
        var owner = new GameObject("Exact vertex stream layout diagnostic"); owner.transform.SetParent(root, false);
        return owner.AddComponent<NeonVehicleVertexLayoutQa>();
    }
    public IEnumerator Prepare(Transform model)
    {
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
        {
            var source = filter.sharedMesh; var renderer = filter.GetComponent<MeshRenderer>();
            if (source == null || renderer == null || !renderer.enabled || !source.isReadable || source.blendShapeCount > 0 || source.lodCount != 1 ||
                source.name.IndexOf("needle", StringComparison.OrdinalIgnoreCase) >= 0 || filter.name == "Mesh.295") continue;
            bool eligible = true;
            foreach (var material in renderer.sharedMaterials)
                eligible &= material != null && material.renderQueue < 2450 && !material.IsKeywordEnabled("_ALPHATEST_ON") && !material.IsKeywordEnabled("_ALPHATEST");
            for (int sub = 0; sub < source.subMeshCount; sub++) eligible &= source.GetTopology(sub) == MeshTopology.Triangles;
            if (!eligible) continue;
            if (!packed.TryGetValue(source, out var copy))
            {
                copy = Repack(source); packed.Add(source, copy);
            }
            bindings.Add(new Binding { filter = filter, original = source, packed = copy });
            if (bindings.Count % 12 == 0) yield return null;
        }
        Debug.Log("EXACT VERTEX LAYOUT QA: filters=" + FilterCount + "; meshes=" + packed.Count + "; attribute bytes and oriented index arrays verified equal; position/normal streams separated; normal game unchanged");
    }
    public void SetActive(bool active)
    {
        foreach (var binding in bindings) if (binding.filter != null) binding.filter.sharedMesh = active ? binding.packed : binding.original;
    }
    static int Bytes(VertexAttributeFormat format)
    {
        switch (format)
        {
            case VertexAttributeFormat.Float32: case VertexAttributeFormat.UInt32: case VertexAttributeFormat.SInt32: return 4;
            case VertexAttributeFormat.Float16: case VertexAttributeFormat.UNorm16: case VertexAttributeFormat.SNorm16:
            case VertexAttributeFormat.UInt16: case VertexAttributeFormat.SInt16: return 2;
            case VertexAttributeFormat.UNorm8: case VertexAttributeFormat.SNorm8: case VertexAttributeFormat.UInt8: case VertexAttributeFormat.SInt8: return 1;
            default: throw new InvalidOperationException("Unknown vertex format " + format);
        }
    }
    static Mesh Repack(Mesh source)
    {
        var attributes = source.GetVertexAttributes();
        bool normals = source.HasVertexAttribute(VertexAttribute.Normal);
        for (int i = 0; i < attributes.Length; i++)
        {
            var attribute = attributes[i];
            attribute.stream = attribute.attribute == VertexAttribute.Position ? 0 : attribute.attribute == VertexAttribute.Normal ? 1 : normals ? 2 : 1;
            attributes[i] = attribute;
        }
        var result = new Mesh { name = source.name, indexFormat = source.indexFormat };
        try
        {
            result.SetVertexBufferParams(source.vertexCount, attributes);
            using (var data = Mesh.AcquireReadOnlyMeshData(source))
            for (int stream = 0; stream < result.vertexBufferCount; stream++)
            {
                int targetStride = result.GetVertexBufferStride(stream);
                using (var target = new NativeArray<byte>(source.vertexCount * targetStride, Allocator.Temp))
                {
                    foreach (var attribute in attributes)
                    {
                        if (attribute.stream != stream) continue;
                        int oldStream = source.GetVertexAttributeStream(attribute.attribute), oldStride = source.GetVertexBufferStride(oldStream);
                        int oldOffset = source.GetVertexAttributeOffset(attribute.attribute), newOffset = result.GetVertexAttributeOffset(attribute.attribute);
                        int size = Bytes(attribute.format) * attribute.dimension;
                        var original = data[0].GetVertexData<byte>(oldStream);
                        for (int vertex = 0; vertex < source.vertexCount; vertex++)
                            NativeArray<byte>.Copy(original, vertex * oldStride + oldOffset, target, vertex * targetStride + newOffset, size);
                    }
                    result.SetVertexBufferData(target, 0, 0, target.Length, stream, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                }
            }
            result.subMeshCount = source.subMeshCount;
            for (int sub = 0; sub < source.subMeshCount; sub++) result.SetIndices(source.GetIndices(sub), source.GetTopology(sub), sub, false);
            result.bounds = source.bounds;
            // Independently reread both completed layouts to catch channel,
            // offset or format mistakes before any native performance sample.
            using (var originals = Mesh.AcquireReadOnlyMeshData(source))
            using (var copies = Mesh.AcquireReadOnlyMeshData(result))
            foreach (var attribute in source.GetVertexAttributes())
            {
                if (result.GetVertexAttributeFormat(attribute.attribute) != attribute.format || result.GetVertexAttributeDimension(attribute.attribute) != attribute.dimension)
                    throw new InvalidOperationException("Vertex attribute format changed");
                int os = source.GetVertexAttributeStream(attribute.attribute), ns = result.GetVertexAttributeStream(attribute.attribute);
                int ost = source.GetVertexBufferStride(os), nst = result.GetVertexBufferStride(ns);
                int oo = source.GetVertexAttributeOffset(attribute.attribute), no = result.GetVertexAttributeOffset(attribute.attribute), size = Bytes(attribute.format) * attribute.dimension;
                var a = originals[0].GetVertexData<byte>(os); var b = copies[0].GetVertexData<byte>(ns);
                for (int v = 0; v < source.vertexCount; v++) for (int k = 0; k < size; k++)
                    if (a[v * ost + oo + k] != b[v * nst + no + k]) throw new InvalidOperationException("Vertex byte mismatch: " + source.name + " / " + attribute.attribute);
            }
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                var a = source.GetIndices(sub); var b = result.GetIndices(sub);
                if (a.Length != b.Length) throw new InvalidOperationException("Index count changed");
                for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) throw new InvalidOperationException("Index order changed");
            }
            return result;
        }
        catch { Destroy(result); throw; }
    }
    void OnDestroy() { SetActive(false); foreach (var mesh in packed.Values) if (mesh != null) Destroy(mesh); }
}
