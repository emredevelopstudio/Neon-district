using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Same character geometry/materials in a shared idle pose for distant people.
// Nearby people keep their original animated skeletons.
internal static class NeonRemotePedestrianProxy
{
    static Mesh mesh;static Material[] materials;
    internal static bool Ready=>mesh!=null;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){if(mesh!=null)Object.Destroy(mesh);mesh=null;materials=null;}
    internal static void Capture(GameObject visual)
    {
        if(mesh!=null)return;
        var groups=new Dictionary<Material,List<CombineInstance>>();var temporary=new List<Mesh>();
        try
        {
            foreach(var renderer in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if(!renderer.enabled||renderer.sharedMesh==null)continue;
                var baked=new Mesh{indexFormat=IndexFormat.UInt32};renderer.BakeMesh(baked);temporary.Add(baked);
                var rootMatrix=visual.transform.parent!=null?visual.transform.parent.worldToLocalMatrix:visual.transform.worldToLocalMatrix;
                var matrix=rootMatrix*renderer.transform.localToWorldMatrix;var mats=renderer.sharedMaterials;
                for(int sub=0;sub<baked.subMeshCount&&sub<mats.Length;sub++)
                {
                    if(mats[sub]==null)continue;
                    if(!groups.TryGetValue(mats[sub],out var parts)){parts=new List<CombineInstance>();groups.Add(mats[sub],parts);}
                    parts.Add(new CombineInstance{mesh=baked,subMeshIndex=sub,transform=matrix});
                }
            }
            if(groups.Count==0)return;
            var combined=new List<CombineInstance>();var used=new List<Material>();
            foreach(var group in groups)
            {
                var part=new Mesh{indexFormat=IndexFormat.UInt32};part.CombineMeshes(group.Value.ToArray(),true,true);temporary.Add(part);
                combined.Add(new CombineInstance{mesh=part,transform=Matrix4x4.identity});used.Add(group.Key);
            }
            mesh=new Mesh{name="Shared remote idle character",indexFormat=IndexFormat.UInt32};mesh.CombineMeshes(combined.ToArray(),false,false);mesh.UploadMeshData(true);materials=used.ToArray();
        }
        finally{foreach(var item in temporary)Object.Destroy(item);}
    }
    internal static GameObject Create(Transform parent)
    {
        if(mesh==null)return null;
        var root=new GameObject("Online-Spieler · geteilte Ferndarstellung");root.transform.SetParent(parent,false);
        root.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=root.AddComponent<MeshRenderer>();renderer.sharedMaterials=materials;renderer.shadowCastingMode=ShadowCastingMode.Off;return root;
    }
}
