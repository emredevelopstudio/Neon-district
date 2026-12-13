using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class NeonMapUrbanGeometryCache
{
    public static bool DiagnosticLiveGeometry {get;private set;}
    public static bool DiagnosticSynchronousPrefabs {get;private set;}
    public static int AsyncStarted {get;private set;}
    public static int AsyncCompleted {get;private set;}
    public static int AsyncDiscarded {get;private set;}
    public static int AsyncCancelled {get;private set;}
    public static int AsyncEmergencyCompletions {get;private set;}
    public static int AsyncPending {get;private set;}
    public static double MaximumAsyncStartMilliseconds {get;private set;}
    public static double MaximumAsyncPublishMilliseconds {get;private set;}
    public static double MaximumAsyncLatencyMilliseconds {get;private set;}
    public static int InstantiatedBuildings {get;private set;}
    public static double MaximumInstantiateMilliseconds {get;private set;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        DiagnosticLiveGeometry=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-urban-live-geometry")>=0&&NeonSaveSystem.IsDiagnosticRun;
        DiagnosticSynchronousPrefabs=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-urban-sync-prefabs")>=0&&NeonSaveSystem.IsDiagnosticRun;
        InstantiatedBuildings=0;MaximumInstantiateMilliseconds=0;synchronousAssetLoadDepth=0;
        AsyncStarted=AsyncCompleted=AsyncDiscarded=AsyncCancelled=AsyncEmergencyCompletions=AsyncPending=0;
        MaximumAsyncStartMilliseconds=MaximumAsyncPublishMilliseconds=MaximumAsyncLatencyMilliseconds=0;
    }
    static int synchronousAssetLoadDepth;
    public static bool SynchronousAssetLoading=>synchronousAssetLoadDepth>0;
    // Only explicitly synchronous spawn/emergency callers enter this scope.
    // The iterator observes CURRENT depth, including an already-awaited IO.
    public static IDisposable BeginSynchronousAssetLoading()
    {synchronousAssetLoadDepth++;return new SynchronousAssetScope();}
    sealed class SynchronousAssetScope:IDisposable
    {
        bool disposed;
        public void Dispose()
        {
            if(disposed)return;disposed=true;
            if(synchronousAssetLoadDepth<=0)throw new InvalidOperationException("Unbalanced synchronous urban asset-load scope");
            synchronousAssetLoadDepth--;
        }
    }
    // Shared production operation, also exercised by the native IO fixture.
    // Ordinary streaming yields to Unity. A synchronous consumer must use
    // Resources.Load rather than busy-drain a ResourceRequest completion.
    public static IEnumerator LoadBank(string resource,Action<NeonMapUrbanGeometryBank> completed)
    {
        if(string.IsNullOrEmpty(resource))throw new ArgumentException("Explicit urban bank resource required",nameof(resource));
        if(completed==null)throw new ArgumentNullException(nameof(completed));
        if(SynchronousAssetLoading){completed(Resources.Load<NeonMapUrbanGeometryBank>(resource));yield break;}
        var request=Resources.LoadAsync<NeonMapUrbanGeometryBank>(resource);
        while(!request.isDone)
        {
            // Emergency support can take over an iterator that started async
            // in an earlier frame. Never wait for the next engine frame here.
            if(SynchronousAssetLoading){completed(Resources.Load<NeonMapUrbanGeometryBank>(resource));yield break;}
            yield return "Existing urban geometry asset IO";
        }
        completed(request.asset as NeonMapUrbanGeometryBank);
    }
    public static void RequireCurrent(NeonMapUrbanGeometryBank bank,int x,int z,NeonMapUrbanLayout layout,IReadOnlyList<NeonMapUrbanLayout.Building> sites)
    {
        NeonMapBuildingVariants.Prepare();
        if(bank==null||bank.format!=NeonMapUrbanGeometryBank.CurrentFormat||!bank.actualGeometryReviewed||bank.x!=x||bank.z!=z||
            bank.mapSha256!=layout.MapSha256||bank.parcelSha256!=layout.GeometrySha256||bank.buildingSha256!=layout.BuildingSha256||
            bank.producerSha256!=NeonMapParcelFrontageBank.CurrentProducerPins(out _)||bank.visualReplacementGeometrySha256!=NeonMapBuildingVariants.SelectedGeometryHash||bank.entries==null||string.IsNullOrEmpty(bank.geometrySha256))
            throw new InvalidOperationException("Existing urban geometry cache missing/stale for cell "+x+","+z+"; explicit offline exact-geometry bake required");
        int n=0;
        foreach(var b in sites)if(!b.ExternalModel)
        {
            if(n>=bank.entries.Length||bank.entries[n].id!=b.Id||bank.entries[n].prefab==null||string.IsNullOrEmpty(bank.entries[n].sourceRootName)||string.IsNullOrEmpty(bank.entries[n].geometrySha256))
                throw new InvalidOperationException("Urban geometry cache incomplete or out of source order: "+b.Id);
            n++;
        }
        if(n!=bank.entries.Length)throw new InvalidOperationException("Urban geometry cache has extra buildings");
    }
    static NeonMapUrbanGeometryBank.Entry Entry(NeonMapUrbanGeometryBank bank,NeonMapUrbanLayout.Building building)
    {
        if(bank==null||building==null)throw new ArgumentNullException(bank==null?nameof(bank):nameof(building));
        foreach(var candidate in bank.entries)
            if(candidate.id==building.Id&&candidate.prefab!=null&&!string.IsNullOrEmpty(candidate.sourceRootName))return candidate;
        throw new InvalidOperationException("No exact existing building prefab: "+building.Id);
    }
    public static Transform Instantiate(NeonMapUrbanGeometryBank bank,NeonMapUrbanLayout.Building building,Transform parent)
    {
        var entry=Entry(bank,building);
        long started=System.Diagnostics.Stopwatch.GetTimestamp();
        var instance=UnityEngine.Object.Instantiate(entry.prefab,parent,false);
        instance.name=entry.sourceRootName;
        MaximumInstantiateMilliseconds=Math.Max(MaximumInstantiateMilliseconds,Milliseconds(started));
        InstantiatedBuildings++;return instance.transform;
    }
    static double Milliseconds(long started)=>(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
    static void Release(GameObject owned)
    {if(owned==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(owned);else UnityEngine.Object.DestroyImmediate(owned);}

    // The cached prefab and its shared meshes/materials are immutable. Unity6
    // can serialize that source on a worker and integrate it over engine frames.
    // A hidden, inactive identity parent prevents a partially integrated clone
    // becoming visible or inserting colliders before this caller publishes it.
    // Original local pose, scale, source root name, LODs and Collider data are
    // unchanged. Ordinary streaming never blocks or drains a native operation.
    public static IEnumerator InstantiateIncremental(NeonMapUrbanGeometryBank bank,NeonMapUrbanLayout.Building building,Transform parent,Action<Transform> completed)
    {
        if(completed==null)throw new ArgumentNullException(nameof(completed));
        var entry=Entry(bank,building);
        return InstantiateImmutableIncremental(entry.prefab,entry.sourceRootName,building.Id,parent,null,completed);
    }
    // Direct source buildings share the same native worker/inactive-staging,
    // cancellation, emergency and cost telemetry as cached urban prefabs.
    // No fabricated geometry-cache entry or unreviewed source bank is created.
    public static IEnumerator InstantiateSourceIncremental(GameObject prefab,string sourceName,string buildingId,Transform parent,Vector3 position,Quaternion rotation,float scale,Action<Transform> completed)
    {
        if(!NeonReferenceWorldRevision.Enabled||prefab==null||string.IsNullOrEmpty(sourceName)||string.IsNullOrEmpty(buildingId)||completed==null||!float.IsFinite(scale)||scale<=0)
            throw new ArgumentException("Explicit current immutable reference source and complete target pose required");
        return InstantiateImmutableIncremental(prefab,sourceName,buildingId,parent,t=>{t.SetPositionAndRotation(position,rotation);t.localScale=Vector3.one*scale;},completed);
    }
    static IEnumerator InstantiateImmutableIncremental(GameObject prefab,string sourceName,string buildingId,Transform parent,Action<Transform> prepareBeforePublish,Action<Transform> completed)
    {
        if(parent==null)yield break;
        if(SynchronousAssetLoading||DiagnosticSynchronousPrefabs)
        {
            long started=System.Diagnostics.Stopwatch.GetTimestamp();
            GameObject clone=null,sourceStaging=null;
            try
            {
                if(prepareBeforePublish==null)clone=UnityEngine.Object.Instantiate(prefab,parent,false);
                else
                {
                    // Direct-source Awake/OnEnable must observe the intended
                    // world pose and real owner even during synchronous spawn.
                    sourceStaging=new GameObject("Pending immutable urban prefab / "+buildingId);sourceStaging.transform.SetParent(parent,false);sourceStaging.SetActive(false);
                    clone=UnityEngine.Object.Instantiate(prefab,sourceStaging.transform,false);prepareBeforePublish(clone.transform);
                    clone.transform.SetParent(parent,false);
                }
                clone.name=sourceName;completed(clone.transform);
            }
            catch{Release(clone);throw;}
            finally{Release(sourceStaging);}
            MaximumInstantiateMilliseconds=Math.Max(MaximumInstantiateMilliseconds,Milliseconds(started));InstantiatedBuildings++;yield break;
        }
        GameObject staging=null,instance=null;
        AsyncInstantiateOperation<GameObject> operation=null;
        bool delivered=false;long lifetime=System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            staging=new GameObject("Pending immutable urban prefab / "+buildingId);
            staging.transform.SetParent(parent,false);staging.SetActive(false);
            long started=System.Diagnostics.Stopwatch.GetTimestamp();
            operation=UnityEngine.Object.InstantiateAsync(prefab,new InstantiateParameters
                {parent=staging.transform,worldSpace=false,originalImmutable=true},default(System.Threading.CancellationToken));
            AsyncStarted++;AsyncPending++;
            MaximumAsyncStartMilliseconds=Math.Max(MaximumAsyncStartMilliseconds,Milliseconds(started));
            // Yield once even if a tiny prefab completed immediately. This is
            // an explicitly asynchronous production entry, not a busy drain.
            yield return "Existing urban prefab asynchronous start";
            while(!operation.isDone)
            {
                if(parent==null)yield break;
                if(SynchronousAssetLoading)
                {
                    // Startup/emergency callers already opted into a blocking
                    // scope. Unlike ResourceRequest, this native operation has
                    // a documented synchronous completion API; never spin it.
                    operation.WaitForCompletion();AsyncEmergencyCompletions++;
                }
                else yield return "Existing urban prefab asynchronous integration";
            }
            if(operation.Result==null||operation.Result.Length!=1||operation.Result[0]==null)
                throw new InvalidOperationException("Native async building operation returned no exact clone: "+buildingId);
            instance=operation.Result[0];
            if(parent==null)yield break;
            long publishing=System.Diagnostics.Stopwatch.GetTimestamp();
            // SetParent(false) between equal identity frames is the exact local
            // pose semantics used by the previous Instantiate(prefab,parent,false).
            // Apply the direct source's world pose while it is still inactive.
            // Staging is an identity child of parent, so both frames coincide.
            // Preserve the already computed LOCAL pose exactly; worldPositionStays
            // would unnecessarily decompose/recompute it under nonunit owners.
            prepareBeforePublish?.Invoke(instance.transform);
            instance.transform.SetParent(parent,false);instance.name=sourceName;
            completed(instance.transform);delivered=true;
            MaximumAsyncPublishMilliseconds=Math.Max(MaximumAsyncPublishMilliseconds,Milliseconds(publishing));
            MaximumAsyncLatencyMilliseconds=Math.Max(MaximumAsyncLatencyMilliseconds,Milliseconds(lifetime));
            AsyncCompleted++;InstantiatedBuildings++;
        }
        finally
        {
            if(operation!=null)
            {
                AsyncPending--;
                if(!delivered)
                {
                    AsyncDiscarded++;
                    if(!operation.isDone){operation.Cancel();AsyncCancelled++;}
                    else if(instance==null&&operation.Result!=null&&operation.Result.Length>0)instance=operation.Result[0];
                }
            }
            if(!delivered)Release(instance);
            Release(staging);
        }
    }
}

#if UNITY_EDITOR
// Only the explicit native clone fixture adds this component. It is absent
// from Windows builds and never attached by normal gameplay or asset bakes.
public sealed class NeonUrbanAsyncInstantiationProbe:MonoBehaviour
{
    public int SerializedValue=91;
    [NonSerialized] public int Awakes,Enables;
    [NonSerialized] public string AwakeParentName;
    [NonSerialized] public Vector3 AwakePosition;
    [NonSerialized] public Quaternion AwakeRotation;
    void Awake(){Awakes++;AwakeParentName=transform.parent!=null?transform.parent.name:"";AwakePosition=transform.position;AwakeRotation=transform.rotation;}
    void OnEnable(){Enables++;}
}
#endif
