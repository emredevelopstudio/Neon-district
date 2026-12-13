using System;
using UnityEngine;

// A streamed cell references only its own immutable mesh/prefab assets. The
// index contains no references to other cells, so loading it cannot pull the
// entire city into memory. Generated-mesh lifetime components never own these
// assets; ordinary prefab destruction leaves the shared source meshes intact.
public sealed class NeonMapUrbanGeometryBank:ScriptableObject
{
    public const int CurrentFormat=3;
    public int format=CurrentFormat,x,z;
    public bool actualGeometryReviewed;
    public string mapSha256,parcelSha256,buildingSha256,urbanPayloadSha256,producerSha256,geometrySha256;
    public string visualReplacementGeometrySha256;
    public Entry[] entries=Array.Empty<Entry>();
    [Serializable] public sealed class Entry
    {
        // Prefab import owns the asset root name. Restore this exact original
        // source root label on scene instances; it is included in the cell hash.
        public string id,sourceRootName,geometrySha256;
        public GameObject prefab;
        public int renderers,meshFilters,colliders,lodGroups;
        public long triangles;
    }
    public static string Resource(int x,int z)=>"NeonMapUrbanGeometry/Cell"+x+"_"+z;
}
