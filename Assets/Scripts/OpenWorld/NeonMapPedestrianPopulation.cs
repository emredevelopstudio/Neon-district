using System;
using System.Collections;
using System.Collections.Generic;
using NeonDistrict.LivingCity;
using UnityEngine;
using UnityEngine.SceneManagement;

// One bounded population owner. Only offline-reviewed native sidewalk routes
// can acquire a pooled actor; no per-frame path search or new asphalt crossing.
public sealed class NeonMapPedestrianPopulation:MonoBehaviour
{
    public const int MaximumActors=10;
    public const float VisibleDistance=100,DespawnDistance=125;
    public static int ActiveCount {get;private set;}
    public static int CreatedCount {get;private set;}
    public static int ReuseCount {get;private set;}
    public static long EstimatedNearTriangles {get;private set;}
    public static float TotalWalkedMetres {get;private set;}
    public static string Status {get;private set;}="Not installed";
    public static NeonMapPedestrianPopulation Active {get;private set;}
    public readonly struct ActorBinding
    {
        public readonly CityPedestrian Actor;public readonly NeonMapPedestrianBank.Route Route;public readonly MeshCollider Collider;
        public ActorBinding(CityPedestrian actor,NeonMapPedestrianBank.Route route,MeshCollider collider){Actor=actor;Route=route;Collider=collider;}
    }
    public void GetActiveBindings(List<ActorBinding> target)
    {foreach(var slot in busy)target.Add(new ActorBinding(slot.Actor,slot.Route,slot.Walkway));}
    sealed class Slot
    {public CityPedestrian Actor;public NeonMapPedestrianBank.Route Route;public MeshCollider Walkway;public LODGroup Lods;public int Variant;}
    sealed class Binding {public MeshCollider Collider;public Mesh Mesh;public string Hash;}
    readonly List<Slot> pool=new List<Slot>(MaximumActors),busy=new List<Slot>(MaximumActors);
    readonly Dictionary<Vector2Int,List<NeonMapPedestrianBank.Route>> routeBins=new Dictionary<Vector2Int,List<NeonMapPedestrianBank.Route>>();
    readonly Dictionary<Vector2Int,Binding> bindings=new Dictionary<Vector2Int,Binding>();
    readonly List<NeonMapPedestrianBank.Route> candidates=new List<NeonMapPedestrianBank.Route>();
    readonly HashSet<string> assigned=new HashSet<string>(StringComparer.Ordinal),candidateIds=new HashSet<string>(StringComparer.Ordinal);
    readonly List<Vector2Int> staleBindings=new List<Vector2Int>();
    readonly Collider[] overlaps=new Collider[32];readonly Plane[] planes=new Plane[6];
    NeonMapPedestrianBank bank;NeonWorldStreamer streamer;Transform observer,poolRoot;Camera view;
    int observedRevision=-1,nextVariant;float nextTick,nextHorn;bool ready;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){Active=null;ActiveCount=CreatedCount=ReuseCount=0;EstimatedNearTriangles=0;TotalWalkedMetres=0;Status="Waiting for reviewed native routes";}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Subscribe(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void First()=>Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||!NeonMapRebuildMode.Enabled||Active!=null)return;
        var args=Environment.GetCommandLineArgs();
        if(Array.IndexOf(args,"-noLivingCity")>=0||(Application.isBatchMode&&Array.IndexOf(args,"-livingCityPilot")<0&&Array.IndexOf(args,"-neon-native-population-audit")<0))return;
        var source=Resources.Load<NeonMapPedestrianBank>(NeonMapPedestrianBank.ResourcePath);
        if(source==null){Status="Reviewed native sidewalk route bank missing";Debug.LogError(Status);return;}
        var go=new GameObject("Native map pooled sidewalk population");SceneManager.MoveGameObjectToScene(go,scene);var owner=go.AddComponent<NeonMapPedestrianPopulation>();owner.bank=source;Active=owner;
    }
    IEnumerator Start()
    {
        if(bank==null||!bank.MatchesPreparedWorld()){Status="Native sidewalk/NPC bank is stale; explicit offline rebake required";Debug.LogError(Status);enabled=false;yield break;}
        streamer=FindAnyObjectByType<NeonWorldStreamer>();if(streamer==null){Status="No world streamer";enabled=false;yield break;}
        var preload=CityPedestrian.PrepareVisualResources();try{while(preload.MoveNext())yield return preload.Current;}finally{(preload as IDisposable)?.Dispose();}
        if(!CityPedestrian.VisualResourcesReady){Status="Licensed animated pedestrian source missing";enabled=false;yield break;}
        foreach(var route in bank.routes)
        {
            if(route==null||!route.actualMeshColliderAudited||route.crossesAsphalt||route.points==null||route.points.Length<2)throw new InvalidOperationException("Unreviewed native pedestrian route in runtime bank");
            var bounds=Bounds(route.points);for(int z=Cell(bounds.min.z);z<=Cell(bounds.max.z);z++)for(int x=Cell(bounds.min.x);x<=Cell(bounds.max.x);x++)
            {var key=new Vector2Int(x,z);if(!routeBins.TryGetValue(key,out var list))routeBins.Add(key,list=new List<NeonMapPedestrianBank.Route>());list.Add(route);}
        }
        poolRoot=new GameObject("Inactive reusable sidewalk actors").transform;poolRoot.SetParent(transform,false);poolRoot.gameObject.SetActive(false);
        // Creation is outside the active simulation and bounded to one actor
        // per frame. Later travel reuses these same visual/animation hierarchies.
        for(int i=0;i<MaximumActors;i++)
        {
            var actor=CityPedestrian.CreatePooledNative(poolRoot,i);if(actor==null)throw new InvalidOperationException("Native NPC source did not create a pooled actor");
            foreach(var animation in actor.GetComponentsInChildren<Animation>(true))animation.cullingType=AnimationCullingType.BasedOnRenderers;
            var lods=bank.ApplyVisualLods(actor.transform);pool.Add(new Slot{Actor=actor,Lods=lods,Variant=i});CreatedCount++;yield return null;
        }
        ready=true;Status="Native reviewed sidewalk population active";
    }
    void Update()
    {
        if(!ready||!NeonMapRebuildMode.Enabled)return;
        observer=streamer!=null?streamer.ObservationTarget:null;if(observer==null)return;view=Camera.main;
        if(Time.unscaledTime>=nextHorn)
        {
            nextHorn=Time.unscaledTime+.15f;var car=streamer.player;var horn=car!=null?car.GetComponent<NeonVehicleHorn>():null;
            if(horn!=null&&horn.HornSource!=null&&horn.HornSource.isPlaying)CityPedestrian.ReactToHorn(car.position,20);
        }
        ActiveCount=busy.Count;TotalWalkedMetres=0;EstimatedNearTriangles=0;
        foreach(var slot in busy)
        {
            TotalWalkedMetres+=slot.Actor.Travelled;
            if((slot.Actor.transform.position-observer.position).sqrMagnitude<35*35)foreach(var part in bank.visuals)EstimatedNearTriangles+=part.nearTriangles;
        }
        if(Time.unscaledTime<nextTick)return;nextTick=Time.unscaledTime+.5f;
        if(streamer.ChunkRevision!=observedRevision)
        {
            staleBindings.Clear();foreach(var entry in bindings)if(entry.Value.Collider==null||!entry.Value.Collider.enabled||!entry.Value.Collider.gameObject.activeInHierarchy||entry.Value.Mesh!=entry.Value.Collider.sharedMesh)staleBindings.Add(entry.Key);
            foreach(var key in staleBindings)bindings.Remove(key);observedRevision=streamer.ChunkRevision;
        }
        for(int i=busy.Count-1;i>=0;i--)
        {
            var slot=busy[i];bool loaded=streamer.IsChunkLoaded(new Vector2Int(slot.Route.chunkX,slot.Route.chunkZ));
            if(!loaded||slot.Walkway==null||!slot.Walkway.enabled||!slot.Actor.NativeRouteBound||(slot.Actor.transform.position-observer.position).sqrMagnitude>DespawnDistance*DespawnDistance)
                Release(i);
        }
        int wanted=NeonCityLighting.NightActive?6:NeonMasterPlan.Load().AreaName(new Vector2(observer.position.x,observer.position.z))=="Innenstadt"?10:8;
        if(busy.Count>=wanted||pool.Count==0)return;
        Gather(observer.position);if(view!=null)GeometryUtility.CalculateFrustumPlanes(view,planes);
        foreach(var route in candidates)
        {
            if(assigned.Contains(route.id)||!streamer.IsChunkLoaded(new Vector2Int(route.chunkX,route.chunkZ)))continue;
            var binding=Bind(route);if(binding?.Collider==null||binding.Hash!=route.sidewalkMeshSha256)continue;
            Vector3 first=route.points[0],last=route.points[route.points.Length-1];bool reverse=(last-observer.position).sqrMagnitude<(first-observer.position).sqrMagnitude;
            Vector3 foot=reverse?last:first;float distance=(foot-observer.position).sqrMagnitude;if(distance<24*24||distance>VisibleDistance*VisibleDistance)continue;
            if(view!=null&&distance<60*60&&GeometryUtility.TestPlanesAABB(planes,new Bounds(foot+Vector3.up*.9f,new Vector3(.9f,1.8f,.9f))))continue;
            if(!Clear(foot,binding.Collider))continue;
            var slot=pool[pool.Count-1];pool.RemoveAt(pool.Count-1);
            if(!slot.Actor.ReuseVerifiedSidewalk(transform,route.points,binding.Collider,nextVariant++,reverse)){pool.Add(slot);continue;}
            slot.Route=route;slot.Walkway=binding.Collider;assigned.Add(route.id);busy.Add(slot);ReuseCount++;ActiveCount=busy.Count;break;
        }
    }
    Vector3 sortOrigin;
    Comparison<NeonMapPedestrianBank.Route> byDistance;
    int CompareRoutes(NeonMapPedestrianBank.Route a, NeonMapPedestrianBank.Route b)
    {
        int order=(a.points[0]-sortOrigin).sqrMagnitude.CompareTo((b.points[0]-sortOrigin).sqrMagnitude);
        return order!=0 ? order : StringComparer.Ordinal.Compare(a.id,b.id);
    }
    void Gather(Vector3 point)
    {
        candidates.Clear();candidateIds.Clear();
        for(int z=Cell(point.z-VisibleDistance);z<=Cell(point.z+VisibleDistance);z++)for(int x=Cell(point.x-VisibleDistance);x<=Cell(point.x+VisibleDistance);x++)
            if(routeBins.TryGetValue(new Vector2Int(x,z),out var list))foreach(var route in list)if(candidateIds.Add(route.id))candidates.Add(route);
        sortOrigin=point; candidates.Sort(byDistance ??= CompareRoutes);
    }
    Binding Bind(NeonMapPedestrianBank.Route route)
    {
        var key=new Vector2Int(route.chunkX,route.chunkZ);if(bindings.TryGetValue(key,out var found)&&found.Collider!=null&&found.Collider.enabled&&found.Collider.gameObject.activeInHierarchy&&found.Mesh==found.Collider.sharedMesh)return found;
        var root=streamer.transform.Find($"Chunk {route.chunkX:D2}-{route.chunkZ:D2}");if(root==null)return null;
        MeshCollider target=null;foreach(var collider in root.GetComponentsInChildren<MeshCollider>(true))if(collider.enabled&&collider.gameObject.activeInHierarchy&&collider.name==NeonExactRoadWorld.PavementName){if(target!=null)return null;target=collider;}
        if(target==null||target.sharedMesh==null||!target.sharedMesh.isReadable)return null;
        found=new Binding{Collider=target,Mesh=target.sharedMesh,Hash=NeonMapPedestrianBank.SurfaceSha256(target.sharedMesh)};bindings[key]=found;return found;
    }
    bool Clear(Vector3 foot,Collider walkway)
    {
        int count=Physics.OverlapCapsuleNonAlloc(foot+Vector3.up*.43f,foot+Vector3.up*1.42f,.33f,overlaps,~0,QueryTriggerInteraction.Ignore);
        if(count>=overlaps.Length)return false;for(int i=0;i<count;i++)if(overlaps[i]!=null&&overlaps[i]!=walkway)return false;return true;
    }
    void Release(int index,bool preserveParent=false)
    {
        var slot=busy[index];assigned.Remove(slot.Route.id);slot.Actor.SuspendForNativePool();if(!preserveParent)slot.Actor.transform.SetParent(poolRoot,false);slot.Route=null;slot.Walkway=null;pool.Add(slot);busy.RemoveAt(index);ActiveCount=busy.Count;
    }
    void OnDisable(){for(int i=busy.Count-1;i>=0;i--)Release(i,true);ready=false;}
    void OnDestroy(){if(Active==this)Active=null;ActiveCount=0;}
    static int Cell(float value)=>Mathf.FloorToInt(value/128);
    static Bounds Bounds(Vector3[] points){var bounds=new Bounds(points[0],Vector3.zero);foreach(var point in points)bounds.Encapsulate(point);return bounds;}
}
