using System;
using UnityEngine;

// Editor-baked diagnostic resource. Original glTF imports are never changed.
public sealed class NeonVehicleMeshLodBank : ScriptableObject
{
    [Serializable] public sealed class Entry
    {
        public string sourceName, vertexHash;
        public int vertexCount, subMeshes;
        public long originalTriangles, shadowTriangles;
        public Mesh lod;
    }
    public string unityVersion, sourceSha, sourceResource;
    public Entry[] entries = Array.Empty<Entry>();
    public Entry Find(Mesh mesh)
    {
        long triangles = 0;
        for (int sub = 0; sub < mesh.subMeshCount; sub++) triangles += (long)mesh.GetIndexCount(sub) / 3;
        foreach (var entry in entries)
            if (entry.sourceName == mesh.name && entry.vertexCount == mesh.vertexCount &&
                entry.subMeshes == mesh.subMeshCount && entry.originalTriangles == triangles) return entry;
        return null;
    }
}
