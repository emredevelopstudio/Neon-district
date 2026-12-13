using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Prebaked vegetation and static trunk physics share exactly the same placements.</summary>
public sealed class NeonForestChunk : MonoBehaviour
{
    [Serializable] public sealed class Cell
    {
        public Bounds bounds;
        public NeonForestLayout.Tree[] trees;
        public Matrix4x4[] shrubs, ferns;
        public Matrix4x4[] nettles, wildflowers;
        [NonSerialized] public Matrix4x4[] firCrowns, broadleafCrowns;
    }
    public NeonForestBank bank;
    public Cell[] cells;
    public string expansionReservationKey;
    bool reservationsChecked;
    public int TreeCount { get { int count=0;foreach(var cell in cells)count+=cell.trees.Length;return count; } }
    void OnEnable() => NeonForestRenderer.Register(this);
    void OnDisable() => NeonForestRenderer.Unregister(this);
    public static string ResourcePath(int x,int z)=>"NeonForest/Chunk"+x+"_"+z;
    public static bool Generate(Transform parent,int x,int z)
    {
        var prefab=Resources.Load<GameObject>(ResourcePath(x,z));
        if(prefab==null){Debug.LogError("Dense forest cache missing for "+x+","+z+". Run NeonForestAssets.Prepare.");return false;}
        Adopt(Instantiate(prefab,parent,false));
        return true;
    }
    /// <summary>Finish a forest instance created synchronously or with InstantiateAsync.</summary>
    public static void Adopt(GameObject instance,bool refreshReservations=true)
    {
        instance.name="Mixed forest with solid trunks and trails";
        instance.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
        if(refreshReservations)instance.GetComponent<NeonForestChunk>().RefreshExpansionReservations();
    }
    public void RefreshExpansionReservations()
    {
        var steps=RefreshExpansionReservationsIncremental(null);
        while(steps.MoveNext()){}
    }

    // Time budget for streamed refresh steps; immediate()==true (or null) never pauses.
    sealed class Budget
    {
        readonly Func<bool> immediate;long start=System.Diagnostics.Stopwatch.GetTimestamp();
        public Budget(Func<bool> immediate){this.immediate=immediate;}
        public bool Now=>immediate==null||immediate();
        public bool Pause()=>!Now&&(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency>4.0;
        public void Restart()=>start=System.Diagnostics.Stopwatch.GetTimestamp();
    }

    // Session cache of the filtered forest per chunk and reservation key. A chunk
    // that unloads and streams in again reuses exactly the same filtered plants,
    // stem colliders and trails instead of repeating the expansion-plan queries.
    sealed class ReservationCache
    {
        public string key;public int removed;
        public Vector2Int chunk;
        public NeonForestLayout.Tree[][] trees;
        public Matrix4x4[][] shrubs,ferns,nettles,wildflowers;
        public bool[] stemChanged;public Mesh[] stems;
        public Mesh trail;
    }
    static readonly Dictionary<string,ReservationCache> ReservationCaches=new Dictionary<string,ReservationCache>();
    public static int SessionReservationHits {get;private set;}
    public static bool HasSessionReservations(Vector2Int chunk)
    {
        foreach(var cached in ReservationCaches.Values)
            if(cached.chunk==chunk && cached.key==NeonForestLayout.ExpansionReservationKey)return true;
        return false;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetReservationCaches(){ReservationCaches.Clear();SessionReservationHits=0;}
    Vector2Int ChunkCoordinate()=>cells!=null&&cells.Length>0?NeonWorldStreamer.Cell(cells[0].bounds.center):default;
    string ReservationCacheId()
    {
        if(cells==null||cells.Length==0)return null;
        Vector3 c=cells[0].bounds.center;
        return cells.Length+":"+Mathf.RoundToInt(c.x)+":"+Mathf.RoundToInt(c.z);
    }
    void ApplyCachedReservations(ReservationCache cached)
    {
        for(int index=0;index<cells.Length;index++)
        {
            var cell=cells[index];
            cell.trees=cached.trees[index];cell.shrubs=cached.shrubs[index];cell.ferns=cached.ferns[index];
            cell.nettles=cached.nettles[index];cell.wildflowers=cached.wildflowers[index];
            if(!cached.stemChanged[index])continue;
            var holder=transform.Find("Solid forest stems "+(index%4)+" "+(index/4));
            var collider=holder!=null?holder.GetComponent<MeshCollider>():null;
            if(collider!=null)collider.sharedMesh=cached.stems[index];
        }
        if(cached.trail!=null)
        {
            var holder=transform.Find("Driveable woodland earth trails");
            if(holder!=null)
            {
                holder.GetComponent<MeshFilter>().sharedMesh=cached.trail;
                var collider=holder.GetComponent<MeshCollider>();if(collider!=null)collider.sharedMesh=cached.trail;
            }
        }
    }

    /// <summary>
    /// Same result as RefreshExpansionReservations, in ~4 ms steps. A prebaked
    /// forest whose reservation key no longer matches the current expansion plan
    /// used to filter every tree and plant, rebuild 16 stem colliders and filter
    /// trails in a single frame (28-494 ms per streamed chunk). A revisited chunk
    /// reuses the session cache. With immediate()==true (or null) nothing yields.
    /// </summary>
    public System.Collections.IEnumerator RefreshExpansionReservationsIncremental(Func<bool> immediate)
    {
        var budget=new Budget(immediate);
        if(reservationsChecked)yield break;reservationsChecked=true;
        string current;
        using(NeonForestWorkTrace.Measure(NeonForestWorkTrace.Stage.ReservationKey,this,-1,budget.Now))
            current=NeonForestLayout.ExpansionReservationKey;
        if(expansionReservationKey==current)yield break;
        string cacheId=ReservationCacheId();
        if(cacheId!=null&&ReservationCaches.TryGetValue(cacheId,out var cached)&&cached.key==current)
        {
            using(NeonForestWorkTrace.Measure(NeonForestWorkTrace.Stage.CacheRestore,this,-1,budget.Now))
                ApplyCachedReservations(cached);
            SessionReservationHits++;
            expansionReservationKey=current;
            Debug.Log("FOREST RESERVATIONS FROM SESSION CACHE: "+cacheId+"; removed trees="+cached.removed);
            yield break;
        }
        int count=cells.Length;
        var record=new ReservationCache{key=current,chunk=ChunkCoordinate(),trees=new NeonForestLayout.Tree[count][],shrubs=new Matrix4x4[count][],
            ferns=new Matrix4x4[count][],nettles=new Matrix4x4[count][],wildflowers=new Matrix4x4[count][],
            stemChanged=new bool[count],stems=new Mesh[count]};
        var filtered=new Matrix4x4[1][];
        for(int index=0;index<count;index++)
        {
            var cell=cells[index];var retained=new List<NeonForestLayout.Tree>(cell.trees.Length);
            for(int treeIndex=0;treeIndex<cell.trees.Length;treeIndex++)
            {
                var tree=cell.trees[treeIndex];
                if(!NeonVegetationReservations.Occupies(tree.position.x,tree.position.z,7))retained.Add(tree);
                if(budget.Pause()){yield return null;budget.Restart();}
            }
            if(retained.Count!=cell.trees.Length)
            {
                record.removed+=cell.trees.Length-retained.Count;cell.trees=retained.ToArray();
                record.stemChanged[index]=true;
                var holder=transform.Find("Solid forest stems "+(index%4)+" "+(index/4));
                if(holder!=null)
                {
                    var collider=holder.GetComponent<MeshCollider>();
                    using(NeonForestWorkTrace.Measure(NeonForestWorkTrace.Stage.StemAttach,this,index,budget.Now))
                        collider.sharedMesh=null;
                    if(retained.Count>0)
                    {
                        Mesh mesh;
                        using(NeonForestWorkTrace.Measure(NeonForestWorkTrace.Stage.StemMesh,this,index,budget.Now))
                            mesh=NeonForestCollisionMesh.Build(retained,bank);
                        if(!budget.Now)
                        {
                            yield return null;
                            var bake=OpenWorldLandscape.BakeCollider(mesh);
                            while(!budget.Now&&!bake.IsCompleted)yield return null;
                            using(NeonForestWorkTrace.Measure(NeonForestWorkTrace.Stage.StemAttach,this,index,budget.Now))
                                bake.Complete();
                            budget.Restart();
                        }
                        // The session cache owns the mesh; reloaded chunks share it.
                        record.stems[index]=mesh;
                        if(holder!=null&&collider!=null)
                            using(NeonForestWorkTrace.Measure(NeonForestWorkTrace.Stage.StemAttach,this,index,budget.Now))
                                collider.sharedMesh=mesh;
                    }
                }
            }
            record.trees[index]=cell.trees;
            if(budget.Pause()){yield return null;budget.Restart();}
            var shrubs=FilterUndergrowthIncremental(cell.shrubs,filtered,budget);while(shrubs.MoveNext())yield return null;
            cell.shrubs=record.shrubs[index]=filtered[0];
            var ferns=FilterUndergrowthIncremental(cell.ferns,filtered,budget);while(ferns.MoveNext())yield return null;
            cell.ferns=record.ferns[index]=filtered[0];
            var nettles=FilterUndergrowthIncremental(cell.nettles,filtered,budget);while(nettles.MoveNext())yield return null;
            cell.nettles=record.nettles[index]=filtered[0];
            var flowers=FilterUndergrowthIncremental(cell.wildflowers,filtered,budget);while(flowers.MoveNext())yield return null;
            cell.wildflowers=record.wildflowers[index]=filtered[0];
        }
        var trailResult=new Mesh[1];
        var trails=RefreshTrailReservationsIncremental(budget,trailResult);
        while(trails.MoveNext())yield return null;
        record.trail=trailResult[0];
        if(cacheId!=null)ReservationCaches[cacheId]=record;
        expansionReservationKey=current;
        Debug.Log("FOREST RESERVATIONS REFRESHED: "+name+"; removed trees="+record.removed+"; roads/plots="+current);
    }
    static System.Collections.IEnumerator FilterUndergrowthIncremental(Matrix4x4[] source,Matrix4x4[][] result,Budget budget)
    {
        if(source==null){result[0]=Array.Empty<Matrix4x4>();yield break;}
        var retained=new List<Matrix4x4>(source.Length);
        for(int i=0;i<source.Length;i++)
        {
            Vector3 p=source[i].GetColumn(3);
            if(!NeonVegetationReservations.Occupies(p.x,p.z,2))retained.Add(source[i]);
            if(budget.Pause()){yield return null;budget.Restart();}
        }
        result[0]=retained.Count==source.Length?source:retained.ToArray();
    }
    void RefreshTrailReservations()
    {
        var result=new Mesh[1];var steps=RefreshTrailReservationsIncremental(new Budget(null),result);
        while(steps.MoveNext()){}
    }
    // Trail triangles are tested against the expansion plan in ~4 ms steps.
    System.Collections.IEnumerator RefreshTrailReservationsIncremental(Budget budget,Mesh[] result)
    {
        result[0]=null;
        var holder=transform.Find("Driveable woodland earth trails");if(holder==null)yield break;
        var filter=holder.GetComponent<MeshFilter>();var source=filter.sharedMesh;if(source==null||!source.isReadable)yield break;
        Vector3[] vertices;int[] triangles;
        using(NeonForestWorkTrace.Measure(NeonForestWorkTrace.Stage.TrailRead,this,-1,budget.Now))
        {vertices=source.vertices;triangles=source.triangles;}
        var retained=new List<int>(triangles.Length);
        var corners=new int[4];
        for(int first=0;first+5<triangles.Length;first+=6)
        {
            bool reserved=false;
            corners[0]=triangles[first];corners[1]=triangles[first+1];corners[2]=triangles[first+2];corners[3]=triangles[first+4];
            foreach(int corner in corners)
            {Vector3 p=vertices[corner];if(NeonVegetationReservations.Occupies(p.x,p.z,0)){reserved=true;break;}}
            if(!reserved)for(int i=0;i<6;i++)retained.Add(triangles[first+i]);
            if(budget.Pause()){yield return null;budget.Restart();if(holder==null||filter==null)yield break;}
        }
        if(retained.Count==triangles.Length)yield break;
        Mesh mesh;
        using(NeonForestWorkTrace.Measure(NeonForestWorkTrace.Stage.TrailMesh,this,-1,budget.Now))
        {mesh=Instantiate(source);mesh.name="Trails respecting updated infill";mesh.SetTriangles(retained,0);mesh.RecalculateBounds();filter.sharedMesh=mesh;}
        var collider=holder.GetComponent<MeshCollider>();
        if(collider!=null)
            using(NeonForestWorkTrace.Measure(NeonForestWorkTrace.Stage.TrailAttach,this,-1,budget.Now))
                collider.sharedMesh=mesh;
        result[0]=mesh;   // owned by the session cache
    }
    static Matrix4x4[] FilterUndergrowth(Matrix4x4[] source)
    {
        if(source==null)return Array.Empty<Matrix4x4>();
        var retained=new List<Matrix4x4>(source.Length);
        foreach(var matrix in source){Vector3 p=matrix.GetColumn(3);if(!NeonVegetationReservations.Occupies(p.x,p.z,2))retained.Add(matrix);}
        return retained.Count==source.Length?source:retained.ToArray();
    }
}

/// <summary>One shared instanced renderer, bounded cell culling, three LODs and short-range undergrowth.</summary>
public sealed class NeonForestRenderer : MonoBehaviour
{
    static NeonForestRenderer active;
    static readonly List<NeonForestChunk> chunks=new List<NeonForestChunk>();
    readonly Plane[] planes=new Plane[6];
    readonly Matrix4x4[] buffer=new Matrix4x4[1023];
    readonly List<Matrix4x4>[,] trees=new List<Matrix4x4>[3,6];
    readonly List<Matrix4x4>[,] farShadows=new List<Matrix4x4>[3,4];
    readonly List<Matrix4x4> shrubs=new List<Matrix4x4>(),ferns=new List<Matrix4x4>();
    readonly List<Matrix4x4> nearShrubs=new List<Matrix4x4>();
    readonly List<Matrix4x4> firCrowns=new List<Matrix4x4>(256), broadleafCrowns=new List<Matrix4x4>(256);
    readonly List<Matrix4x4> nettles=new List<Matrix4x4>(),wildflowers=new List<Matrix4x4>();
    MaterialPropertyBlock block;
    public static bool HideForBenchmark;
    public static int VisibleTrees {get;private set;}
    public static int VisibleNettles {get;private set;}
    public static int VisibleWildflowers {get;private set;}
    public static int DrawCalls {get;private set;}
    public static long Triangles {get;private set;}
    public static double CpuMs {get;private set;}
    public const long MaximumNativeModelTriangles=600000;
    // The photographed crown layers also fill the silhouette of trees using
    // their billboard LOD. Reserve near geometry for the closest trunks.
    const long WoodlandModelTriangles=350000;
    const float WoodlandCrownDistance=112f;
    public static long NativeModelTriangles {get;private set;}
    public static int NativeModelTrees {get;private set;}
    public static int NativeBillboardFallbackTrees {get;private set;}
    struct NativeCandidate {public NeonForestLayout.Tree tree;public float squared;}
    readonly List<NativeCandidate> nativeCandidates=new List<NativeCandidate>(256);
    readonly HashSet<Vector3> nativeModels=new HashSet<Vector3>();
    readonly List<Matrix4x4>[,] nativeFallback=new List<Matrix4x4>[3,4],nativeFallbackShadows=new List<Matrix4x4>[3,4];
    readonly long[] nativeNearCost=new long[3],nativeMiddleCost=new long[3];readonly bool[] nativeHigh=new bool[3];
    NeonForestBank nativeCostBank;
    static int CompareNative(NativeCandidate a,NativeCandidate b)
    {int c=a.squared.CompareTo(b.squared);if(c!=0)return c;c=a.tree.position.x.CompareTo(b.tree.position.x);return c!=0?c:a.tree.position.z.CompareTo(b.tree.position.z);}
    static long PartCost(NeonForestBank.Part[] parts)
    {long value=0;foreach(var part in parts){if(part.mesh==null||part.material==null)throw new InvalidOperationException("Actual native forest LOD source missing");value+=(long)part.mesh.GetIndexCount(0)/3;}return value;}
    void SelectNativeModels(Vector3 eye,Vector4 nearFade,Vector4 middleFade)
    {
        nativeCandidates.Clear();nativeModels.Clear();NativeModelTriangles=0;NativeModelTrees=0;NativeBillboardFallbackTrees=0;
        float end=middleFade.w+.25f;
        long modelBudget=MaximumNativeModelTriangles;
        foreach(var chunk in chunks)
        {
            if(chunk==null||!chunk.isActiveAndEnabled||NeonWorldStreamer.IsPreparingTransform(chunk.transform))continue;
            if(nativeCostBank!=chunk.bank)
            {
                nativeCostBank=chunk.bank;
                for(int s=0;s<3;s++){nativeMiddleCost[s]=PartCost(chunk.bank.species[s].middle);long high=PartCost(chunk.bank.species[s].near);nativeHigh[s]=s!=1&&high<=65000;nativeNearCost[s]=nativeHigh[s]?high:nativeMiddleCost[s];}
            }
            foreach(var cell in chunk.cells)
            {
                if(cell.bounds.SqrDistance(eye)>end*end||!GeometryUtility.TestPlanesAABB(planes,cell.bounds))continue;
                // Share the near triangle budget with instanced shrubs, ferns and
                // crowns. Overflow trees already have matching photographic LODs.
                if(cell.firCrowns?.Length>0 || cell.broadleafCrowns?.Length>0)
                    modelBudget=WoodlandModelTriangles;
                foreach(var tree in cell.trees){if(NeonExteriorPlaces.HasReplacement(tree.position))continue;var d=eye-tree.position;float distance=d.x*d.x+d.z*d.z;if(distance<end*end&&TreeInView(tree))nativeCandidates.Add(new NativeCandidate{tree=tree,squared=distance});}
            }
        }
        nativeCandidates.Sort(CompareNative);
        foreach(var c in nativeCandidates)
        {
            float d=Mathf.Sqrt(c.squared);long cost=0;int s=c.tree.species;
            // A downgraded near source IS this same middle mesh. Its
            // complementary 10-15m transition would draw and charge it twice.
            if(!nativeHigh[s]){if(d<middleFade.w+.25f)cost=nativeMiddleCost[s];}
            else
            {
                if(d<nearFade.w+.25f)cost+=nativeNearCost[s];
                if(d>middleFade.x-.25f&&d<middleFade.w+.25f)cost+=nativeMiddleCost[s];
            }
            if(cost<=0||NativeModelTriangles+cost>modelBudget){NativeBillboardFallbackTrees++;continue;}
            nativeModels.Add(c.tree.position);NativeModelTriangles+=cost;NativeModelTrees++;
        }
    }
    public static IReadOnlyList<NeonForestChunk> Chunks=>chunks;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){chunks.Clear();active=null;HideForBenchmark=false;}
    internal static void Register(NeonForestChunk chunk)
    {
        if(!Application.isPlaying)return;
        if(!chunks.Contains(chunk))chunks.Add(chunk);
        if(active==null)new GameObject("Instanced mixed woodland renderer").AddComponent<NeonForestRenderer>();
    }
    internal static void Unregister(NeonForestChunk chunk)=>chunks.Remove(chunk);
    void Awake()
    {
        active=this;block=new MaterialPropertyBlock();NeonMapWorldQaIsolation.Register(NeonMapWorldQaIsolation.Path.Forest,this);
        for(int s=0;s<3;s++)for(int l=0;l<6;l++)trees[s,l]=new List<Matrix4x4>(2048);
        for(int s=0;s<3;s++)for(int v=0;v<4;v++){farShadows[s,v]=new List<Matrix4x4>(128);nativeFallback[s,v]=new List<Matrix4x4>(128);nativeFallbackShadows[s,v]=new List<Matrix4x4>(128);}
        RenderPipelineManager.beginCameraRendering+=Draw;
    }
    void OnDestroy(){NeonMapWorldQaIsolation.Unregister(this);RenderPipelineManager.beginCameraRendering-=Draw;if(active==this)active=null;}
    void Draw(ScriptableRenderContext context,Camera camera)
    {
        bool isolated=NeonMapWorldQaIsolation.BeginDraw(NeonMapWorldQaIsolation.Path.Forest,this,camera,camera.cameraType==CameraType.Game&&!NeonWorldLoading.SuppressCameraRendering(camera),chunks.Count);
        if(camera.cameraType!=CameraType.Game || NeonWorldLoading.SuppressCameraRendering(camera))return;
        long started=System.Diagnostics.Stopwatch.GetTimestamp();
        VisibleTrees=DrawCalls=VisibleNettles=VisibleWildflowers=0;Triangles=0;
        if(isolated||HideForBenchmark||NeonPerformanceQa.HideVegetation){CpuMs=0;return;}
        NeonForestBank bank=null;
        foreach(var list in trees)list.Clear();shrubs.Clear();nearShrubs.Clear();ferns.Clear();nettles.Clear();wildflowers.Clear();
        firCrowns.Clear(); broadleafCrowns.Clear();
        foreach(var list in farShadows)list.Clear();foreach(var list in nativeFallback)list.Clear();foreach(var list in nativeFallbackShadows)list.Clear();
        GeometryUtility.CalculateFrustumPlanes(camera,planes);Vector3 eye=camera.transform.position;bool native=NeonMapRebuildMode.Enabled&&camera.gameObject.scene.path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
        float detail=NeonNaturePresentation.DetailScale;
        var nearFade=native?new Vector4(0,0,10*detail,15*detail):new Vector4(0,0,12*detail,18*detail);
        var middleFade=native?new Vector4(10*detail,15*detail,44*detail,65*detail):new Vector4(12*detail,18*detail,24*detail,34*detail);
        var farFade=new Vector4(middleFade.z,middleFade.w,700,810);
        if(native)SelectNativeModels(eye,nearFade,middleFade);else{NativeModelTriangles=0;NativeModelTrees=0;NativeBillboardFallbackTrees=0;}
        var shadowFade=new Vector4(farFade.x,farFade.y,80,110);
        foreach(var chunk in chunks)
        {
            if(chunk==null||!chunk.isActiveAndEnabled||NeonWorldStreamer.IsPreparingTransform(chunk.transform))continue;
            bank=chunk.bank;
            foreach(var cell in chunk.cells)
            {
                if(cell.bounds.SqrDistance(eye)>850f*850f||!GeometryUtility.TestPlanesAABB(planes,cell.bounds))continue;
                foreach(var tree in cell.trees)
                {
                    Vector3 delta=eye-tree.position;float distance2=delta.x*delta.x+delta.z*delta.z;
                    if(distance2>820f*820f || !TreeInView(tree) || (native && NeonExteriorPlaces.HasReplacement(tree.position)))continue;
                    VisibleTrees++;float distance=Mathf.Sqrt(distance2);int s=tree.species;
                    // Complementary shader dithering overlaps adjacent LODs. Far images are photographs of these same specimens.
                    // A root-based shader fade makes submission agree exactly
                    // with LOD selection. A tall crown no longer pulls a full
                    // near mesh into a distant LOD solely for a few fragments.
                    float padding=.25f;
                    bool model=!native||nativeModels.Contains(tree.position);
                    if(model&&native&&!nativeHigh[s])
                    {
                        // One unchanged source across the union of both ranges;
                        // its exit fade complements the matching far photo.
                        if(distance<middleFade.w+padding)trees[s,1].Add(tree.Matrix);
                    }
                    else
                    {
                        if(model&&distance<nearFade.w+padding)trees[s,0].Add(tree.Matrix);
                        if(model&&distance>middleFade.x-padding&&distance<middleFade.w+padding)trees[s,1].Add(tree.Matrix);
                    }
                    if(distance>farFade.x-padding||native&&!model)
                    {
                        var species=bank.species[s];
                        Vector3 facing=delta;facing.y=0;
                        float angle=Mathf.Repeat(Mathf.Atan2(facing.x,-facing.z)*Mathf.Rad2Deg+tree.yaw+45,360);
                        int view=Mathf.FloorToInt(angle/90)%4;
                        float h=tree.height/species.heightFraction;
                        Vector3 origin=tree.position+Quaternion.Euler(0,tree.yaw,0)*(species.crownOffset*tree.height*tree.width)-Vector3.up*(species.baseFraction*h);
                        var matrix=Matrix4x4.TRS(origin,Quaternion.LookRotation(-facing),new Vector3(h*species.aspect*tree.width,h,1));
                        bool fallback=native&&!model&&distance<farFade.y+padding;
                        (fallback?nativeFallback[s,view]:trees[s,2+view]).Add(matrix);
                        if(distance<110f)(fallback?nativeFallbackShadows[s,view]:farShadows[s,view]).Add(matrix);
                    }
                }
                if(native && cell.bounds.SqrDistance(eye)<WoodlandCrownDistance*WoodlandCrownDistance)
                {
                    AddCrowns(cell.firCrowns,firCrowns,eye);
                    AddCrowns(cell.broadleafCrowns,broadleafCrowns,eye);
                }
                if(cell.bounds.SqrDistance(eye)<95f*95f)
                {
                    AddPlants(cell.shrubs,shrubs,eye,native?37f:46f);
                    AddPlants(cell.ferns,ferns,eye,native?42f:72f);
                    AddPlants(cell.nettles,nettles,eye,48);
                    AddPlants(cell.wildflowers,wildflowers,eye,42);
                }
            }
        }
        if(bank!=null)
        {
            VisibleNettles=nettles.Count;VisibleWildflowers=wildflowers.Count;
            block.SetVector("_FadeOrigin",new Vector4(eye.x,eye.y,eye.z,1));
            block.SetFloat("_RootFade",1);
            for(int s=0;s<3;s++)
            {
                // The fir's existing LOD1 has 240k triangles for one specimen.
                // Its intact 28k source LOD2 keeps the same photographed needles
                // and is the near mesh budget for dense, driveable woodland.
                SubmitParts(native?(nativeHigh[s]?bank.species[s].near:bank.species[s].middle):s==1?bank.species[s].middle:bank.species[s].near,trees[s,0],nearFade,ShadowCastingMode.On,camera);
                var sourceMiddleFade=native&&!nativeHigh[s]?new Vector4(0,0,middleFade.z,middleFade.w):middleFade;
                SubmitParts(bank.species[s].middle,trees[s,1],sourceMiddleFade,ShadowCastingMode.On,camera);
                for(int v=0;v<4;v++)
                {
                    Submit(bank.billboard,bank.species[s].views[v],trees[s,2+v],farFade,ShadowCastingMode.Off,camera);
                    Submit(bank.billboard,bank.species[s].views[v],farShadows[s,v],shadowFade,ShadowCastingMode.ShadowsOnly,camera);
                    // A capped near/middle specimen retains its source-photo
                    // silhouette; no blank tree or near-distance fade hole.
                    if(native){Submit(bank.billboard,bank.species[s].views[v],nativeFallback[s,v],new Vector4(0,0,700,810),ShadowCastingMode.Off,camera);Submit(bank.billboard,bank.species[s].views[v],nativeFallbackShadows[s,v],new Vector4(0,0,80,110),ShadowCastingMode.ShadowsOnly,camera);}
                }
            }
            if(native)
            {
                var fade=new Vector4(0,0,82,WoodlandCrownDistance);
                if(firCrowns.Count>0)Submit(bank.firCrown.mesh,bank.firCrown.material,firCrowns,fade,ShadowCastingMode.Off,camera);
                if(broadleafCrowns.Count>0)Submit(bank.broadleafCrown.mesh,bank.broadleafCrown.material,broadleafCrowns,fade,ShadowCastingMode.Off,camera);
            }
            else
            {
                foreach(var matrix in shrubs)
                {float dx=matrix.m03-eye.x,dz=matrix.m23-eye.z;if(dx*dx+dz*dz<18*18)nearShrubs.Add(matrix);}
                SubmitParts(bank.shrubs,nearShrubs,new Vector4(0,0,12,18),ShadowCastingMode.Off,camera);
            }
            SubmitParts(bank.shrubsMiddle??bank.shrubs,shrubs,native?new Vector4(0,0,26,37):new Vector4(12,18,30,44),ShadowCastingMode.Off,camera);
            SubmitParts(bank.ferns,ferns,native?new Vector4(0,0,28,42):new Vector4(0,0,48,70),ShadowCastingMode.Off,camera);
            SubmitParts(bank.nettles,nettles,new Vector4(0,0,30,46),ShadowCastingMode.Off,camera);
            SubmitParts(bank.wildflowers,wildflowers,new Vector4(0,0,26,40),ShadowCastingMode.Off,camera);
        }
        CpuMs=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000d/System.Diagnostics.Stopwatch.Frequency;
    }
    void AddCrowns(Matrix4x4[] source,List<Matrix4x4> visible,Vector3 eye)
    {
        if(source==null)return;
        foreach(var pose in source)
        {
            float dx=pose.m03-eye.x,dz=pose.m23-eye.z;
            if(dx*dx+dz*dz>=WoodlandCrownDistance*WoodlandCrownDistance || NeonExteriorPlaces.ReplacesCanopy(pose.m03,pose.m23))continue;
            // All crown poses have only yaw. Their up axis contains the exact height.
            var bounds=new Bounds(new Vector3(pose.m03,pose.m13+.5f*pose.m11,pose.m23),new Vector3(14f,pose.m11,14f));
            if(GeometryUtility.TestPlanesAABB(planes,bounds))visible.Add(pose);
        }
    }
    void AddPlants(Matrix4x4[] source,List<Matrix4x4> destination,Vector3 eye,float limit)
    {
        if(source==null)return;
        foreach(var matrix in source)
        {
            Vector3 p=matrix.GetColumn(3);float dx=p.x-eye.x,dz=p.z-eye.z;
            if(dx*dx+dz*dz>=limit*limit)continue;
            float height=((Vector3)matrix.GetColumn(1)).magnitude;
            if(GeometryUtility.TestPlanesAABB(planes,new Bounds(p+Vector3.up*height*.5f,Vector3.one*Mathf.Max(2f,height*3))))destination.Add(matrix);
        }
    }
    bool TreeInView(NeonForestLayout.Tree tree)
    {
        // Value-type plane tests avoid one native transition per visible tree.
        // Enclose wide mature crowns, including the artist's width variation.
        float half=tree.height*.5f*Mathf.Max(1f,tree.width);
        Vector3 centre=tree.position+Vector3.up*tree.height*.5f;
        foreach(var plane in planes)
        {
            var n=plane.normal;float extent=half*(Mathf.Abs(n.x)+Mathf.Abs(n.y)+Mathf.Abs(n.z));
            if(Vector3.Dot(n,centre)+plane.distance < -extent)return false;
        }
        return true;
    }
    void SubmitParts(NeonForestBank.Part[] parts,List<Matrix4x4> matrices,Vector4 fade,ShadowCastingMode shadows,Camera camera)
    {if(parts!=null)foreach(var part in parts)Submit(part.mesh,part.material,matrices,fade,shadows,camera);}
    void Submit(Mesh mesh,Material material,List<Matrix4x4> matrices,Vector4 fade,ShadowCastingMode shadows,Camera camera)
    {
        block.SetVector("_Fade",fade);
        for(int offset=0;offset<matrices.Count;offset+=buffer.Length)
        {
            int count=Mathf.Min(buffer.Length,matrices.Count-offset);matrices.CopyTo(offset,buffer,0,count);
            Graphics.DrawMeshInstanced(mesh,0,material,buffer,count,block,shadows,true,0,camera,LightProbeUsage.Off);
            NeonMapWorldQaIsolation.Submit(this,camera,mesh,0,count);DrawCalls++;Triangles+=(long)mesh.GetIndexCount(0)/3*count;
        }
    }
}
