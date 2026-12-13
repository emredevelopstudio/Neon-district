using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class NeonExactRoadWorld
{
    public sealed class ReconciliationStatistics
    {
        public int MeshFilterSnapshotCount, ChangedMeshes, YieldCount;
        public long ProcessedTriangles, IndexedAsphaltTriangles;
        public double HierarchySnapshotMilliseconds, HierarchySortMilliseconds;
        public double MaximumSliceMilliseconds, MaximumMeshCommitMilliseconds, MaximumColliderCommitMilliseconds;
        public bool Completed;
    }
    // Total atomic replacement includes native mesh upload, the nested collider
    // commit and lifetime registration. These overlapping maxima must not sum.
    public static double MaximumReconciliationMeshCommitMilliseconds { get; private set; }
    public static double MaximumReconciliationColliderCommitMilliseconds { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetReconciliationTimings()
    { MaximumReconciliationMeshCommitMilliseconds = MaximumReconciliationColliderCommitMilliseconds = 0; }

    sealed class ReconciliationClock
    {
        public readonly ReconciliationStatistics Stats;
        readonly double budget;
        long started;
        public ReconciliationClock(double budget, ReconciliationStatistics stats)
        { this.budget=budget; Stats=stats; Restart(); }
        public void Restart()=>started=System.Diagnostics.Stopwatch.GetTimestamp();
        public static double Milliseconds(long at)=>(System.Diagnostics.Stopwatch.GetTimestamp()-at)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        public bool Expired
        {
            get
            {
                double elapsed=Milliseconds(started);
                if(elapsed<budget)return false;
                Stats.MaximumSliceMilliseconds=Math.Max(Stats.MaximumSliceMilliseconds,elapsed);Stats.YieldCount++;
                return true;
            }
        }
        public void Finish()
        { Stats.MaximumSliceMilliseconds=Math.Max(Stats.MaximumSliceMilliseconds,Milliseconds(started));Stats.Completed=true; }
    }

    /// <summary>Source-preserving cooperative equivalent of OpenLegacySurfaces.
    /// Mesh/Collider upload is indivisible and separately measured. The caller
    /// keeps its chunk unpublished until this iterator has completed.</summary>
    public static IEnumerator OpenLegacySurfacesIncremental(Transform root,double budgetMilliseconds=2.0,ReconciliationStatistics statistics=null)
    {
        if(root==null)yield break;
        if(!(budgetMilliseconds>0)||double.IsInfinity(budgetMilliseconds))throw new ArgumentOutOfRangeException(nameof(budgetMilliseconds));
        var clock=new ReconciliationClock(budgetMilliseconds,statistics??new ReconciliationStatistics());
        var source=Canonical;
        long at=System.Diagnostics.Stopwatch.GetTimestamp();
        // These passes neither add nor remove MeshFilters, so one snapshot
        // retains all three original hierarchy enumeration orders.
        var filters=root.GetComponentsInChildren<MeshFilter>(true);
        clock.Stats.MeshFilterSnapshotCount=filters.Length;
        clock.Stats.HierarchySnapshotMilliseconds=ReconciliationClock.Milliseconds(at);
        if(clock.Expired){yield return "chunk mesh-filter snapshot";clock.Restart();}
        var first=OpenSurfacesSliced(filters,root,source,null,clock);
        try{while(first.MoveNext())yield return first.Current;}
        finally{(first as IDisposable)?.Dispose();}
        if(root==null)yield break;

        // The legacy asphalt index must observe the completed first pass.
        // Original List.Sort/Ordinal comparisons are retained. Caching each
        // exact hierarchy string avoids repeated native parent/name traversal.
        var paths=new Dictionary<MeshFilter,string>();
        foreach(var filter in filters)
        {
            if(clock.Expired){yield return "hierarchy sort keys";clock.Restart();}
            if(root==null)yield break;
            paths.Add(filter,HierarchyPath(filter.transform));
        }
        var ordered=new List<MeshFilter>(filters);
        at=System.Diagnostics.Stopwatch.GetTimestamp();
        ordered.Sort((a,b)=>StringComparer.Ordinal.Compare(paths[a],paths[b]));
        clock.Stats.HierarchySortMilliseconds=ReconciliationClock.Milliseconds(at);
        if(clock.Expired){yield return "hierarchy order";clock.Restart();}
        var index=new FaceIndex();
        foreach(var filter in ordered)
        {
            if(clock.Expired){yield return "legacy asphalt filter scan";clock.Restart();}
            if(root==null)yield break;
            if(!filter.gameObject.activeInHierarchy||!LegacyAsphalt(filter.name)||filter.sharedMesh==null||!filter.sharedMesh.isReadable)continue;
            var renderer=filter.GetComponent<Renderer>();bool present=renderer!=null&&renderer.enabled;
            foreach(var collider in filter.GetComponents<Collider>())if(collider.enabled)present=true;
            if(!present)continue;
            var vertices=filter.sharedMesh.vertices;var triangles=filter.sharedMesh.triangles;
            for(int i=0;i+2<triangles.Length;i+=3)
            {
                if(clock.Expired){yield return "legacy asphalt triangle index";clock.Restart();}
                if(root==null)yield break;
                clock.Stats.IndexedAsphaltTriangles++;
                Vector3 a=filter.transform.TransformPoint(vertices[triangles[i]]),b=filter.transform.TransformPoint(vertices[triangles[i+1]]),c=filter.transform.TransformPoint(vertices[triangles[i+2]]);
                Vector2 middle=new Vector2((a.x+b.x+c.x)/3f,(a.z+b.z+c.z)/3f);
                if(Mathf.Abs((a.y+b.y+c.y)/3f-Height(middle))>.4f)continue;
                var polygon=Clean(new List<P>{new P(a.x,a.z),new P(b.x,b.z),new P(c.x,c.z)});
                if(polygon.Count<3)continue;if(Area(polygon)<0)polygon.Reverse();
                index.Add(new Face{Index=index.Count,Owner=0,Polygon=polygon,Bounds=Bounds(polygon)});
            }
        }
        if(index.Count!=0)
        {
            var second=OpenSurfacesSliced(filters,root,source,index,clock);
            try{while(second.MoveNext())yield return second.Current;}
            finally{(second as IDisposable)?.Dispose();}
        }
        clock.Finish();
    }

    static IEnumerator OpenSurfacesSliced(MeshFilter[] filters,Transform root,Source source,FaceIndex legacyAsphalt,ReconciliationClock clock)
    {
        if(root==null)yield break;
        bool newPaving=legacyAsphalt!=null;
        foreach(var filter in filters)
        {
            if(clock.Expired){yield return "filter scan";clock.Restart();}
            if(root==null)yield break;
            bool pavement=LegacyPavement(filter.name);
            if((newPaving?filter.name!=PavementName:(!pavement&&!LegacyAsphalt(filter.name)))||filter.sharedMesh==null||!filter.sharedMesh.isReadable||filter.sharedMesh.name.StartsWith("Exact opened:",StringComparison.Ordinal))continue;
            var mesh=filter.sharedMesh;var vertices=mesh.vertices;var normals=mesh.normals;var uv=mesh.uv;var colors=mesh.colors;var tangents=mesh.tangents;
            var output=new List<V>();var submeshes=new List<int[]>();bool cutAny=false;
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                var indices=mesh.GetTriangles(sub);var triangles=new List<int>();
                for(int i=0;i<indices.Length;i+=3)
                {
                    if(clock.Expired){yield return "triangle clipping";clock.Restart();}
                    if(root==null)yield break;
                    clock.Stats.ProcessedTriangles++;
                    var polygon=new List<V>();
                    for(int k=0;k<3;k++)
                    {
                        int at=indices[i+k];
                        polygon.Add(new V{Position=filter.transform.TransformPoint(vertices[at]),Normal=normals.Length==vertices.Length?normals[at]:Vector3.up,
                            UV=uv.Length==vertices.Length?uv[at]:Vector2.zero,Color=colors.Length==vertices.Length?colors[at]:Color.white,
                            Tangent=tangents.Length==vertices.Length?tangents[at]:new Vector4(1,0,0,1)});
                    }
                    var bounds=VertexBounds(polygon);var parts=new List<List<V>>{polygon};float h=Height(bounds.center);bool near=false;
                    foreach(var v in polygon)if(v.Position.y>=h-.75f&&v.Position.y<=h+1.5f)near=true;
                    if(near)foreach(var face in (newPaving?legacyAsphalt:source.Asphalt).Query(bounds))
                    {
                        var inside=polygon;
                        for(int e=0;e<face.Polygon.Count;e++)
                        {var a=face.Polygon[e];var b=face.Polygon[(e+1)%face.Polygon.Count];inside=ClipVertices(inside,v=>Cross(a,b,new P(v.Position.x,v.Position.z)));}
                        if(inside.Count>=3)cutAny=true;
                        parts=DifferenceVertices(parts,face.Polygon);
                        if(clock.Expired){yield return "asphalt difference";clock.Restart();}
                        if(parts.Count==0)break;
                    }
                    if(near&&!newPaving)foreach(var island in source.IslandHoles)
                    {
                        if(!Overlaps(bounds,Bounds(island)))continue;
                        var inside=polygon;
                        for(int e=0;e<island.Count;e++){var a=island[e];var b=island[(e+1)%island.Count];inside=ClipVertices(inside,v=>Cross(a,b,new P(v.Position.x,v.Position.z)));}
                        if(HasArea3D(inside))cutAny=true;
                        parts=DifferenceVertices(parts,island);
                        if(clock.Expired){yield return "island difference";clock.Restart();}
                        if(parts.Count==0)break;
                    }
                    if(near&&pavement&&!newPaving)foreach(var cut in source.QueryAccess(bounds))
                    {
                        var access=cut.Polygon;
                        if(!Overlaps(bounds,Bounds(access)))continue;
                        var inside=polygon;
                        for(int e=0;e<access.Count;e++){var a=access[e];var b=access[(e+1)%access.Count];inside=ClipVertices(inside,v=>Cross(a,b,new P(v.Position.x,v.Position.z)));}
                        if(HasArea3D(inside))cutAny=true;
                        parts=DifferenceVertices(parts,access);
                        if(clock.Expired){yield return "access difference";clock.Restart();}
                        if(parts.Count==0)break;
                    }
                    foreach(var p in parts)
                    {int first=output.Count;output.AddRange(p);for(int k=1;k+1<p.Count;k++){if(Vector3.Cross(p[k].Position-p[0].Position,p[k+1].Position-p[0].Position).sqrMagnitude==0)continue;triangles.Add(first);triangles.Add(first+k);triangles.Add(first+k+1);}}
                }
                submeshes.Add(triangles.ToArray());
            }
            if(!cutAny)continue;
            var vp=new Vector3[output.Count];var vn=new Vector3[output.Count];var vu=new Vector2[output.Count];var vc=new Color[output.Count];var vt=new Vector4[output.Count];
            for(int i=0;i<output.Count;i++)
            {
                if(clock.Expired){yield return "replacement vertex buffers";clock.Restart();}
                if(root==null)yield break;
                vp[i]=filter.transform.InverseTransformPoint(output[i].Position);vn[i]=output[i].Normal;vu[i]=output[i].UV;vc[i]=output[i].Color;vt[i]=output[i].Tangent;
            }
            // No native replacement exists until all buffers are complete.
            // Commit/upload/cooking below is deliberately indivisible.
            if(root==null||filter==null)yield break;
            long commitStarted=System.Diagnostics.Stopwatch.GetTimestamp();
            var result=new Mesh{name="Exact opened: "+mesh.name,indexFormat=output.Count>65000?IndexFormat.UInt32:IndexFormat.UInt16};
            result.vertices=vp;result.normals=vn;result.uv=vu;result.colors=vc;result.tangents=vt;result.subMeshCount=submeshes.Count;
            for(int i=0;i<submeshes.Count;i++)result.SetTriangles(submeshes[i],i);result.RecalculateBounds();filter.sharedMesh=result;
            long colliderStarted=System.Diagnostics.Stopwatch.GetTimestamp();
            var colliders=filter.GetComponents<Collider>();MeshCollider target=null;
            foreach(var collider in colliders){if(collider is MeshCollider mc&&target==null)target=mc;else collider.enabled=false;}
            bool hasTriangles=false;foreach(var sub in submeshes)if(sub.Length>0)hasTriangles=true;
            if(colliders.Length>0)
            {
                if(hasTriangles){if(target==null)target=filter.gameObject.AddComponent<MeshCollider>();target.sharedMesh=null;target.sharedMesh=result;target.enabled=true;}
                else if(target!=null){target.enabled=false;target.sharedMesh=null;}
            }
            clock.Stats.MaximumColliderCommitMilliseconds=Math.Max(clock.Stats.MaximumColliderCommitMilliseconds,ReconciliationClock.Milliseconds(colliderStarted));
            filter.gameObject.AddComponent<OpenWorldGeneratedMesh>().mesh=result;clock.Stats.ChangedMeshes++;
            clock.Stats.MaximumMeshCommitMilliseconds=Math.Max(clock.Stats.MaximumMeshCommitMilliseconds,ReconciliationClock.Milliseconds(commitStarted));
            MaximumReconciliationMeshCommitMilliseconds=Math.Max(MaximumReconciliationMeshCommitMilliseconds,clock.Stats.MaximumMeshCommitMilliseconds);
            MaximumReconciliationColliderCommitMilliseconds=Math.Max(MaximumReconciliationColliderCommitMilliseconds,clock.Stats.MaximumColliderCommitMilliseconds);
            if(clock.Expired){yield return "completed mesh/collider commit";clock.Restart();}
        }
        yield break;
    }
}
