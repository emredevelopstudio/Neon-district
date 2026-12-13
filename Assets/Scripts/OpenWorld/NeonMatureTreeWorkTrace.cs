using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// This records only calls completed by the actual renderer/collider owner.
// QA resets per view, waits for a real frame, then captures; assignment alone
// never becomes a draw witness and an absent/fallback bank stays explicit.
public static class NeonMatureTreeWorkTrace
{
    [Serializable] public sealed class Submission
    {
        public string sourceId,originalSourceSha256,meshSha256,pbrSha256,meshName,materialName,shader,camera;
        public string[] placementIds;
        public int frame,lod,instances,submesh,vertices;public long submittedTriangles;
    }
    [Serializable] public sealed class ColliderWitness
    {public string sourceId,placementId,meshSha256,meshName;public int frame,vertices,triangles;public Vector3 position;public float yaw,scale;}
    [Serializable] public sealed class Family
    {public string sourceId,originalSourceSha256;public int assigned,uniqueDrawn,drawCalls,colliderApplications;}
    [Serializable] public sealed class Snapshot
    {
        public bool selectedMatureBank;public string view,bankGeometrySha256,sourceInputsSha256,basePoseSha256;
        public int viewStartFrame,captureFrame;public Family[] families;public Submission[] submissions;public ColliderWitness[] colliders;
    }
    static NeonMatureTreeBank selected;
    public static bool Enabled{get;private set;}
    static string view="unscoped";static int startFrame;
    static readonly Dictionary<Matrix4x4,string> ids=new Dictionary<Matrix4x4,string>();
    static readonly List<Submission> submissions=new List<Submission>();
    static readonly List<ColliderWitness> colliders=new List<ColliderWitness>();
    public static void Bind(NeonMatureTreeBank bank,NeonMapNaturalAssetBank original)
    {selected=bank;ids.Clear();var placements=original.placements.ToDictionary(p=>p.id,StringComparer.Ordinal);foreach(var item in bank.overrides)ids.Add(placements[item.placementId].Matrix,item.placementId);view="bank attached";startFrame=Time.frameCount;submissions.Clear();colliders.Clear();Enabled=false;}
    public static void ResetView(string label)
    {view=label;startFrame=Time.frameCount;submissions.Clear();colliders.Clear();Enabled=true;}
    public static void StopWitness()=>Enabled=false;
    public static void RecordDraw(NeonMapNaturalAssetBank.Species species,Mesh mesh,Material material,int submesh,int lod,Matrix4x4[] matrices,int count,Camera camera)
    {
        if(!Enabled||selected==null)return;var proof=selected.proofs.FirstOrDefault(p=>p.sourceId==species.id);if(proof==null)return;
        var binding=proof.meshes.FirstOrDefault(p=>p.mesh==mesh&&p.material==material&&p.submesh==submesh);if(binding==null)throw new InvalidOperationException("Actual mature submission is outside reviewed mesh/PBR binding");
        var placements=new string[count];for(int i=0;i<count;i++){if(!ids.TryGetValue(matrices[i],out placements[i]))throw new InvalidOperationException("Actual mature draw matrix is not an unchanged reviewed park root");}
        if(submissions.Count>=128)submissions.RemoveAt(0);
        submissions.Add(new Submission{sourceId=species.id,originalSourceSha256=binding.originalSourceSha256??proof.originalSourceSha256,meshSha256=binding.meshSha256,pbrSha256=binding.pbrSha256,meshName=mesh.name,materialName=material.name,shader=material.shader.name,camera=camera.name,placementIds=placements,frame=Time.frameCount,lod=lod,instances=count,submesh=submesh,vertices=mesh.vertexCount,submittedTriangles=(long)mesh.GetIndexCount(submesh)/3*count});
    }
    public static void RecordCollider(NeonMapNaturalAssetBank.Species species,string placementId,MeshCollider collider)
    {
        if(!Enabled||selected==null||!collider.gameObject.activeInHierarchy||collider.sharedMesh!=species.trunk)return;var proof=selected.proofs.FirstOrDefault(p=>p.sourceId==species.id);if(proof==null)return;
        if(colliders.Count>=128)colliders.RemoveAt(0);colliders.Add(new ColliderWitness{sourceId=species.id,placementId=placementId,meshSha256=proof.colliderSha256,meshName=collider.sharedMesh.name,frame=Time.frameCount,vertices=collider.sharedMesh.vertexCount,triangles=(int)collider.sharedMesh.GetIndexCount(0)/3,position=collider.transform.position,yaw=collider.transform.eulerAngles.y,scale=collider.transform.localScale.x});
    }
    public static Snapshot Capture()
    {
        var families=selected==null?Array.Empty<Family>():selected.proofs.Select(p=>new Family{sourceId=p.sourceId,originalSourceSha256=p.originalSourceSha256,assigned=selected.overrides.Count(v=>selected.species[v.species].id==p.sourceId),uniqueDrawn=submissions.Where(s=>s.sourceId==p.sourceId).SelectMany(s=>s.placementIds).Distinct().Count(),drawCalls=submissions.Count(s=>s.sourceId==p.sourceId),colliderApplications=colliders.Count(c=>c.sourceId==p.sourceId)}).ToArray();
        return new Snapshot{selectedMatureBank=selected!=null,view=view,viewStartFrame=startFrame,captureFrame=Time.frameCount,bankGeometrySha256=selected==null?null:selected.geometrySha256,sourceInputsSha256=selected==null?null:selected.sourceInputsSha256,basePoseSha256=selected==null?null:selected.basePoseSha256,families=families,submissions=submissions.ToArray(),colliders=colliders.ToArray()};
    }
}
