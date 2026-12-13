using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Called once after the chunk's complete city and northern frontage build.
// Only our permanent envelopes are combined. Fine-detail LOD renderers and
// every original source/collider outside that exact prefix remain untouched.
public static class NeonCity40BuildingMesh
{
    private const string Marker="City40 Envelope spatial batches";
    private const float CellSize=125f;
    private struct Key : IEquatable<Key>
    {
        public Material material;
        public int x,z;
        public bool court;
        public ShadowCastingMode shadows;
        public bool Equals(Key other)=>material==other.material&&x==other.x&&z==other.z&&court==other.court&&shadows==other.shadows;
        public override bool Equals(object obj)=>obj is Key other&&Equals(other);
        public override int GetHashCode()=>unchecked(((material.GetEntityId().GetHashCode()*397)^x)*397^z^(int)shadows*31^(court?7919:0));
    }
    public static void Combine(Transform root)
    {
        if(!NeonCity40.Enabled||root==null||root.Find(Marker)!=null)return;
        var groups=new Dictionary<Key,List<MeshRenderer>>();
        foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(false))
        {
            bool court=NeonWorldQualityPackage.Enabled && renderer.name.StartsWith("Neighbourhood ",StringComparison.Ordinal);
            if(!renderer.enabled||(!court&&!renderer.name.StartsWith("City40 Envelope ",StringComparison.Ordinal))||
               renderer.transform.parent.GetComponent<LODGroup>()!=null||
               renderer.sharedMaterials.Length!=1||renderer.sharedMaterial==null||renderer.GetComponent<Collider>()!=null)continue;
            var filter=renderer.GetComponent<MeshFilter>();
            if(filter==null||filter.sharedMesh==null||!filter.sharedMesh.isReadable||filter.sharedMesh.subMeshCount!=1||
               renderer.GetComponent<OpenWorldGeneratedMesh>()==null)continue;
            Vector3 center=renderer.bounds.center;
            // Small private-court details share 50m spatial batches. Do not
            // combine their physical asphalt or any foliage/building LODs.
            float cell=court?50f:CellSize;
            var key=new Key{material=renderer.sharedMaterial,x=Mathf.FloorToInt(center.x/cell),
                z=Mathf.FloorToInt(center.z/cell),court=court,shadows=renderer.shadowCastingMode};
            if(!groups.TryGetValue(key,out var list)){list=new List<MeshRenderer>();groups.Add(key,list);}
            list.Add(renderer);
        }
        var holder=new GameObject(Marker);holder.transform.SetParent(root,false);
        int sources=0,outputs=0,triangles=0;
        foreach(var pair in groups)
        {
            var sourcesForGroup=pair.Value;
            if(sourcesForGroup.Count<2)continue;
            var combine=new CombineInstance[sourcesForGroup.Count];
            for(int i=0;i<combine.Length;i++)
            {
                var source=sourcesForGroup[i];var mesh=source.GetComponent<MeshFilter>().sharedMesh;
                combine[i]=new CombineInstance{mesh=mesh,subMeshIndex=0,
                    transform=holder.transform.worldToLocalMatrix*source.transform.localToWorldMatrix};
            }
            var combined=new Mesh{name=$"City40 Envelope cell {pair.Key.x},{pair.Key.z} {pair.Key.material.name}",
                                  indexFormat=IndexFormat.UInt32};
            combined.CombineMeshes(combine,true,true,false);combined.RecalculateBounds();
            // Publish a complete replacement before disabling any old renderer.
            var go=new GameObject(combined.name);go.transform.SetParent(holder.transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=combined;
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=pair.Key.material;
            renderer.shadowCastingMode=pair.Key.shadows;
            renderer.receiveShadows=sourcesForGroup[0].receiveShadows;
            renderer.lightProbeUsage=sourcesForGroup[0].lightProbeUsage;
            renderer.reflectionProbeUsage=sourcesForGroup[0].reflectionProbeUsage;
            go.AddComponent<OpenWorldGeneratedMesh>().mesh=combined;
            triangles+=combined.triangles.Length/3;outputs++;sources+=sourcesForGroup.Count;
            foreach(var source in sourcesForGroup)
            {
                source.enabled=false;
                // Batch-generated objects have no colliders and own their mesh.
                // Their existing lifetime component disposes it after replacement.
                if(Application.isPlaying)UnityEngine.Object.Destroy(source.gameObject);
                else UnityEngine.Object.DestroyImmediate(source.gameObject);
            }
        }
        Debug.Log($"CITY40 ARCHITECTURE BATCH: {sources} permanent renderers -> {outputs} spatial batches; cell={CellSize}m; mergedTriangles={triangles}; fine LOD and colliders unchanged");
    }
}
