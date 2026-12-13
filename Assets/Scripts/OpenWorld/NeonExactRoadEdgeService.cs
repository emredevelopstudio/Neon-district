using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Debug=UnityEngine.Debug;

// One late builder for this streamer. Registration and ChunkRevision changes
// drive a small queue. No per-frame scene, renderer or collider inventory.
public sealed class NeonExactRoadEdgeService : MonoBehaviour
{
    readonly Dictionary<Vector2Int,NeonExactRoadEdgeOwner> owners=new Dictionary<Vector2Int,NeonExactRoadEdgeOwner>();
    readonly Queue<NeonExactRoadEdgeOwner> queue=new Queue<NeonExactRoadEdgeOwner>();
    readonly HashSet<NeonExactRoadEdgeOwner> queued=new HashSet<NeonExactRoadEdgeOwner>();
    readonly List<Collider> globalPrivate=new List<Collider>();
    NeonWorldStreamer streamer;int revision=-1;bool globalsReady;
    public double MaximumStageMilliseconds {get;private set;}
    public int CompletedBuilds {get;private set;}
    public int StagesAboveFourMilliseconds {get;private set;}
    public double MaximumFrameWorkMilliseconds {get;private set;}
    public void Register(NeonExactRoadEdgeOwner owner)
    {owners[owner.Cell]=owner;Enqueue(owner);}
    public void Remove(NeonExactRoadEdgeOwner owner)
    {
        if(owners.TryGetValue(owner.Cell,out var present)&&ReferenceEquals(present,owner))
        {
            owners.Remove(owner.Cell);
            if(owner.PrivateSurfaces.Count>0)EnqueueAround(owner.Cell,false);
        }
        queued.Remove(owner);
    }
    void Enqueue(NeonExactRoadEdgeOwner owner){if(owner!=null&&queued.Add(owner))queue.Enqueue(owner);}
    void EnqueueAround(Vector2Int cell,bool includeCenter=true)
    {for(int z=cell.y-1;z<=cell.y+1;z++)for(int x=cell.x-1;x<=cell.x+1;x++)if((includeCenter||x!=cell.x||z!=cell.y)&&owners.TryGetValue(new Vector2Int(x,z),out var owner))Enqueue(owner);}
    bool Ready(NeonExactRoadEdgeOwner owner)=>owner!=null&&owner.ChunkRoot!=null&&!NeonWorldStreamer.IsPreparingTransform(owner.ChunkRoot)&&streamer.IsChunkLoaded(owner.Cell);
    void CaptureGlobals()
    {
        globalPrivate.Clear();int poi=0;
        foreach(var root in gameObject.scene.GetRootGameObjects())if(root.name=="Exact POI private access")
            foreach(var collider in root.GetComponentsInChildren<Collider>(true))if(NeonExactRoadWorld.IsEdgeSupportPrivateSurface(collider)){globalPrivate.Add(collider);poi++;}
        // A single explicit type lookup after all Start methods, not a world
        // inventory in the frame loop. The original gate is a BoxCollider.
        var gate=FindAnyObjectByType<NeonRidgeEntrance>();if(gate!=null)foreach(var collider in gate.GetComponentsInChildren<Collider>(true))if(NeonExactRoadWorld.IsEdgeSupportPrivateSurface(collider))globalPrivate.Add(collider);
        globalsReady=poi>=4;
        if(!globalsReady)Debug.LogError("Exact road edge supports await the four actual POI driveway meshes; no guessed mouth closures will be built.");
    }
    IEnumerator Start()
    {
        streamer=GetComponent<NeonWorldStreamer>();
        // AfterSceneLoad builds the four POI ribbons; existing entrance gates
        // are constructed in Start. Capture only after that lifecycle point.
        yield return null;CaptureGlobals();
        while(streamer!=null&&NeonMapRebuildMode.Enabled)
        {
            if(revision!=streamer.ChunkRevision)
            {
                revision=streamer.ChunkRevision;if(!globalsReady)CaptureGlobals();
                foreach(var owner in owners.Values)if(Ready(owner)&&!owner.Captured)Enqueue(owner);
            }
            if(!globalsReady||queue.Count==0){yield return null;continue;}
            var next=queue.Dequeue();queued.Remove(next);
            if(next==null){yield return null;continue;}
            if(!Ready(next)){Enqueue(next);yield return null;continue;}
            if(!next.Captured)
            {
                // One inventory of this newly published root, after the
                // destination stage. Neighbour lookups reuse these references.
                foreach(var collider in next.ChunkRoot.GetComponentsInChildren<Collider>(true))
                    if(NeonExactRoadWorld.IsEdgeSupportPrivateSurface(collider))next.PrivateSurfaces.Add(collider);
                // Public edges always read the same immutable neighbouring map
                // polygons. Only a newly observed private surface changes the
                // inputs of an already built neighbour.
                next.Captured=true;
                if(next.PrivateSurfaces.Count>0)EnqueueAround(next.Cell,false);
                yield return null;
            }
            var neighbours=new List<Collider>();
            foreach(var collider in globalPrivate)AddNearby(collider,next.Cell,neighbours);
            for(int z=next.Cell.y-1;z<=next.Cell.y+1;z++)for(int x=next.Cell.x-1;x<=next.Cell.x+1;x++)
                if(owners.TryGetValue(new Vector2Int(x,z),out var near)&&near!=null&&near.Captured)
                    foreach(var collider in near.PrivateSurfaces)AddNearby(collider,next.Cell,neighbours);
            var candidate=new GameObject("Road edge support candidate");candidate.transform.SetParent(next.transform,false);candidate.SetActive(false);
            var steps=NeonExactRoadWorld.BuildEdgeSupports(candidate.transform,next.Cell.x,next.Cell.y,neighbours);Exception failure=null;
            try
            {
                while(next!=null&&Ready(next))
                {
                    bool more=false;long frameStart=Stopwatch.GetTimestamp();double budget=streamer.CoveredBurst?12:2.5;
                    do
                    {
                        long start=Stopwatch.GetTimestamp();try{more=steps.MoveNext();}catch(Exception e){failure=e;}
                        double milliseconds=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;MaximumStageMilliseconds=Math.Max(MaximumStageMilliseconds,milliseconds);if(milliseconds>4)StagesAboveFourMilliseconds++;
                        if(failure!=null||!more)break;
                    }
                    while((Stopwatch.GetTimestamp()-frameStart)*1000.0/Stopwatch.Frequency<budget);
                    MaximumFrameWorkMilliseconds=Math.Max(MaximumFrameWorkMilliseconds,(Stopwatch.GetTimestamp()-frameStart)*1000.0/Stopwatch.Frequency);
                    if(failure!=null||!more)break;
                    yield return null;
                }
            }
            finally{(steps as IDisposable)?.Dispose();}
            if(failure!=null){Debug.LogException(failure);Destroy(candidate);yield return null;continue;}
            if(next==null||!Ready(next)){Destroy(candidate);yield return null;continue;}
            if(next.Published!=null){next.Published.SetActive(false);Destroy(next.Published);}
            long publishStart=Stopwatch.GetTimestamp();candidate.SetActive(true);next.Published=candidate;next.BuiltAtChunkRevision=streamer.ChunkRevision;CompletedBuilds++;
            double publishMs=(Stopwatch.GetTimestamp()-publishStart)*1000.0/Stopwatch.Frequency;MaximumStageMilliseconds=Math.Max(MaximumStageMilliseconds,publishMs);if(publishMs>4)StagesAboveFourMilliseconds++;
            yield return null;
        }
    }

    static void AddNearby(Collider surface,Vector2Int cell,List<Collider> result)
    {
        if(surface==null || !surface.enabled || !surface.gameObject.activeInHierarchy)return;
        // The support producer accepts projected triangles within 1 m of the
        // chunk. A wider broad phase discards entirely remote private meshes
        // before Unity copies their vertex and index arrays.
        var bounds=surface.bounds;
        float x=cell.x*1000f-5000f,z=cell.y*1000f-5000f;
        if(bounds.max.x>=x-2f && bounds.min.x<=x+1002f &&
           bounds.max.z>=z-2f && bounds.min.z<=z+1002f)result.Add(surface);
    }
}
