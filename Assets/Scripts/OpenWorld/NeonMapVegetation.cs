using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Reuse the installed forest models on the
/// supplied map's actual green land. No old road masks, trails or terrain Y.</summary>
public static class NeonMapVegetation
{
    static readonly Dictionary<Vector2Int,NeonForestChunk.Cell[]> cache=new Dictionary<Vector2Int,NeonForestChunk.Cell[]>();
    static readonly Queue<Vector2Int> order=new Queue<Vector2Int>();
    static readonly Dictionary<Vector2Int,List<NeonMapRoadReferences.Corridor>> references=new Dictionary<Vector2Int,List<NeonMapRoadReferences.Corridor>>();
    static bool referencesReady;
    const int MaximumCachedChunks=16;
    const double CandidateSliceMilliseconds=2.0;
    static readonly Unity.Profiling.ProfilerMarker candidateMarker=new Unity.Profiling.ProfilerMarker("Neon.MapVegetation.CandidateQuery");
    static readonly Unity.Profiling.ProfilerMarker stemBuildMarker=new Unity.Profiling.ProfilerMarker("Neon.MapVegetation.StemMesh");
    static readonly Unity.Profiling.ProfilerMarker stemAttachMarker=new Unity.Profiling.ProfilerMarker("Neon.MapVegetation.StemAttach");
    public static double MaximumCandidateSliceMilliseconds{get;private set;}
    public static double MaximumCandidateQueryMilliseconds{get;private set;}
    public static double MaximumStemBuildMilliseconds{get;private set;}
    public static double MaximumStemAttachMilliseconds{get;private set;}
    public static int CandidateSlices{get;private set;}
    static double Elapsed(long start)=>(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000d/System.Diagnostics.Stopwatch.Frequency;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){cache.Clear();order.Clear();references.Clear();referencesReady=false;MaximumCandidateSliceMilliseconds=MaximumCandidateQueryMilliseconds=MaximumStemBuildMilliseconds=MaximumStemAttachMilliseconds=0;CandidateSlices=0;}
    static void PrepareReferences()
    {
        if(referencesReady)return;referencesReady=true;
        foreach(var surface in NeonMapRoadReferences.VisibleCorridors)
        {
            var b=surface.BoundsXZ;
            for(int z=Mathf.FloorToInt(b.yMin/128);z<=Mathf.FloorToInt(b.yMax/128);z++)
            for(int x=Mathf.FloorToInt(b.xMin/128);x<=Mathf.FloorToInt(b.xMax/128);x++)
            {var key=new Vector2Int(x,z);if(!references.TryGetValue(key,out var list))references.Add(key,list=new List<NeonMapRoadReferences.Corridor>());list.Add(surface);}
        }
    }
    static float RectDistance(Rect r,Vector2 p)
    {float x=Mathf.Max(r.xMin-p.x,0,p.x-r.xMax),z=Mathf.Max(r.yMin-p.y,0,p.y-r.yMax);return Mathf.Sqrt(x*x+z*z);}
    public static bool CanPlant(Vector2 p,float margin)
    {
        if(!NeonMapGrassSurface.InPhysicalDomain(p))return false;
        if (NeonUsedCarMarket.Lot?.ReservesGround(p, margin) == true) return false;
        if(!NeonExactMapTerrain.NativeGroundIsGreen(p,out _))return false;
        var cover=NeonExactMapTerrain.CoverAt(p.x,p.y);
        if(cover==NeonExactMapTerrain.Cover.Water||cover==NeonExactMapTerrain.Cover.Pier||cover==NeonExactMapTerrain.Cover.Urban)return false;
        if(!NeonExactRoadLayout.Shared.CorridorClear(p,Vector2.zero,0,margin,out _))return false;
        foreach(var r in NeonExactPoiLayout.ProposedReservations)if(RectDistance(r,p)<=margin)return false;
        if(NeonDestinations.Reserves(p.x,p.y,margin)||NeonMapUrbanLayout.VegetationOccupied(p,margin))return false;
        PrepareReferences();HashSet<NeonMapRoadReferences.Corridor> seen=null;
        for(int z=Mathf.FloorToInt((p.y-margin)/128);z<=Mathf.FloorToInt((p.y+margin)/128);z++)
        for(int x=Mathf.FloorToInt((p.x-margin)/128);x<=Mathf.FloorToInt((p.x+margin)/128);x++)
        {
            if(!references.TryGetValue(new Vector2Int(x,z),out var list))continue;
            if(seen==null)seen=new HashSet<NeonMapRoadReferences.Corridor>();
            foreach(var r in list)
            {
                if(!seen.Add(r)||RectDistance(r.BoundsXZ,p)>margin)continue;
                if(NeonExactRoundabouts.Contains(r.PolygonXZ,p))return false;
                for(int i=0;i<r.PolygonXZ.Length;i++)
                {Vector2 a=r.PolygonXZ[i],d=r.PolygonXZ[(i+1)%r.PolygonXZ.Length]-a;float t=Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(.000001f,d.sqrMagnitude));if((p-a-d*t).sqrMagnitude<=margin*margin)return false;}
            }
        }
        return true;
    }
    static uint Hash(int x,int z)
    {unchecked{uint h=(uint)x*374761393u+(uint)z*668265263u+2246822519u;h=(h^(h>>13))*1274126177u;return h^(h>>16);}}
    static float WoodlandDensity(Vector2 root, NeonExactMapTerrain.Cover cover)
    {
        if (cover == NeonExactMapTerrain.Cover.Hills) return .92f;
        if (cover == NeonExactMapTerrain.Cover.Park) return .72f;
        // The wooded verge continues onto the green land between Neon-Ost and
        // the northern park. Feather its edge across several tree spacings.
        float rim = Mathf.Min(Mathf.Min(root.x - 1630, 2900 - root.x), Mathf.Min(root.y - 1630, 2700 - root.y));
        return Mathf.Clamp01(rim / 120f);
    }

    static void AddWoodland(List<Matrix4x4> crowns, List<Matrix4x4> shrubs, List<Matrix4x4> ferns,
        NeonForestLayout.Tree tree, uint seed)
    {
        // Limit the entire added crown to the seven metres cleared at the root.
        bool fir = tree.species != 2;
        float width = Mathf.Min(tree.height * (fir ? 1.07f : .96f), fir ? 25f : 13.2f);
        var rotation = Quaternion.Euler(0, tree.yaw, 0);
        float lift = tree.species == 0 ? .15f : .035f;
        float crownHeight = tree.height * (.94f - lift + (seed & 15) * .002f);
        crowns.Add(Matrix4x4.TRS(tree.position + Vector3.up * (lift * tree.height), rotation,
            new Vector3(width, crownHeight, width)));
        if ((seed >> 13) % 5 >= 3) return;

        // In the forest interior the group fits inside the cleared root envelope.
        // Near the lane it follows the outer verge and needs its own clearance.
        Vector3 centre = tree.position + rotation * new Vector3(2.35f, 0, .45f);
        Vector2 root = new Vector2(tree.position.x,tree.position.z);
        bool verge = !NeonExactRoadLayout.Shared.CorridorClear(root,Vector2.zero,0,24f,out var hit);
        if(verge)
        {
            var foot = hit.Footpoint;
            var normal = (root - foot.PositionXZ).normalized;
            var nearEdge = foot.PositionXZ + normal * (foot.Segment.HalfCorridorWidth + 4.8f + (seed & 7) * .31f);
            centre = new Vector3(nearEdge.x,tree.position.y,nearEdge.y);
        }
        for (int i = 0; i < 4; i++)
        {
            uint h = Hash(unchecked((int)seed), i);
            float yaw = h % 360;
            var turn = Quaternion.Euler(0, yaw, 0);
            var foot = i == 0 ? centre : centre + turn * Vector3.forward * (1.25f + ((h >> 8) & 255) / 170f);
            var patch = new Vector2(foot.x,foot.z);
            if (verge ? !CanPlant(patch,i==0?3f:2f) : !NeonExactMapTerrain.NativeGroundIsGreen(patch,out _)) continue;
            foot.y = NeonExactMapTerrain.SurfaceHeight(foot.x, foot.z) - .035f;
            float variation = ((h >> 20) & 255) / 255f;
            Vector3 scale = i == 0 ? new Vector3(1.23f, 1.62f + .68f * variation, 1.38f)
                : Vector3.one * (.79f + .50f * variation);
            (i == 0 ? shrubs : ferns).Add(Matrix4x4.TRS(foot, turn, scale));
        }
    }

    static void AddMapCandidate(List<NeonForestLayout.Tree> trees, List<Matrix4x4> firs, List<Matrix4x4> broadleaves,
        List<Matrix4x4> shrubs, List<Matrix4x4> ferns, float px, float pz)
    {
        uint h=Hash(Mathf.RoundToInt(px),Mathf.RoundToInt(pz));float wx=px+((h&255)/255f-.5f)*6,wz=pz+(((h>>8)&255)/255f-.5f)*6;
        var cover=NeonExactMapTerrain.CoverAt(wx,wz);
        if(cover==NeonExactMapTerrain.Cover.Park&&h%3!=0||!CanPlant(new Vector2(wx,wz),7))return;
        var tree = new NeonForestLayout.Tree{position=new Vector3(wx,NeonExactMapTerrain.SurfaceHeight(wx,wz),wz),height=12f+((h>>16)&255)/255f*10,width=.8f,yaw=(h%360),species=(int)(h%3)};
        trees.Add(tree);
        if (((h >> 5) & 1023) / 1024f < WoodlandDensity(new Vector2(wx,wz), cover))
            AddWoodland(tree.species == 2 ? broadleaves : firs, shrubs, ferns, tree, h);
    }
    static IEnumerator MapCellIncremental(Vector2Int key,int cx,int cz,Action<NeonForestChunk.Cell> complete)
    {
        float x0=-5000+key.x*1000,z0=-5000+key.y*1000;
        var trees=new List<NeonForestLayout.Tree>();long started=System.Diagnostics.Stopwatch.GetTimestamp();
        var firs=new List<Matrix4x4>(); var broadleaves=new List<Matrix4x4>();
        var shrubs=new List<Matrix4x4>(); var ferns=new List<Matrix4x4>();
        // Keep the original nested float loop/order exactly: deterministic roots
        // and every original source cover/ROW/POI/parcel reservation stay intact.
        for(float pz=z0+cz*250+8;pz<z0+(cz+1)*250;pz+=16)
        for(float px=x0+cx*250+8;px<x0+(cx+1)*250;px+=16)
        {
            long query=System.Diagnostics.Stopwatch.GetTimestamp();
            using(candidateMarker.Auto())AddMapCandidate(trees,firs,broadleaves,shrubs,ferns,px,pz);
            MaximumCandidateQueryMilliseconds=Math.Max(MaximumCandidateQueryMilliseconds,Elapsed(query));
            if(Elapsed(started)>=CandidateSliceMilliseconds)
            {
                MaximumCandidateSliceMilliseconds=Math.Max(MaximumCandidateSliceMilliseconds,Elapsed(started));CandidateSlices++;
                yield return "Native map vegetation candidate slice";started=System.Diagnostics.Stopwatch.GetTimestamp();
            }
        }
        MaximumCandidateSliceMilliseconds=Math.Max(MaximumCandidateSliceMilliseconds,Elapsed(started));CandidateSlices++;
        complete(new NeonForestChunk.Cell{bounds=new Bounds(new Vector3(x0+cx*250+125,45,z0+cz*250+125),new Vector3(290,110,290)),
            trees=trees.ToArray(),firCrowns=firs.ToArray(),broadleafCrowns=broadleaves.ToArray(),shrubs=shrubs.ToArray(),ferns=ferns.ToArray(),
            nettles=Array.Empty<Matrix4x4>(),wildflowers=Array.Empty<Matrix4x4>()});
    }
    static IEnumerator PrepareCells(Vector2Int key,Action<NeonForestChunk.Cell[]> complete)
    {
        if(cache.TryGetValue(key,out var existing)){complete(existing);yield break;}
        var cells=new NeonForestChunk.Cell[16];
        for(int z=0;z<4;z++)for(int x=0;x<4;x++)
        {
            var cellWork=MapCellIncremental(key,x,z,value=>cells[z*4+x]=value);
            try{while(cellWork.MoveNext())yield return cellWork.Current;}
            finally{(cellWork as IDisposable)?.Dispose();}
            yield return null;
        }
        while(cache.Count>=MaximumCachedChunks&&order.Count>0){var evicted=order.Dequeue();cache.Remove(evicted);NeonExactMapTerrain.ForgetGroundCoverChunk(evicted.x,evicted.y);}cache[key]=cells;order.Enqueue(key);complete(cells);
    }
#if UNITY_EDITOR
    // Editor-only read access to the EXACT same immutable recipe/cache used by
    // BuildChunk. Return deep array copies so an audit cannot mutate a live cell.
    public static IEnumerator ReadCellsForEditorAudit(int x,int z,Action<NeonForestChunk.Cell[]> complete)
    {
        if(Application.isPlaying)throw new InvalidOperationException("Offline native-cell read only");
        if(complete==null)throw new ArgumentNullException(nameof(complete));
        NeonForestChunk.Cell[] native=null;
        var work=PrepareCells(new Vector2Int(x,z),value=>native=value);
        try{while(work.MoveNext())yield return work.Current;}
        finally{(work as IDisposable)?.Dispose();}
        if(native==null||native.Length!=16)throw new InvalidOperationException("Actual native16-cell recipe incomplete");
        var copy=new NeonForestChunk.Cell[native.Length];
        for(int i=0;i<copy.Length;i++)
        {
            var c=native[i];if(c==null||c.trees==null)throw new InvalidOperationException("Native tree cell missing");
            copy[i]=new NeonForestChunk.Cell{bounds=c.bounds,trees=(NeonForestLayout.Tree[])c.trees.Clone(),shrubs=(Matrix4x4[])c.shrubs.Clone(),ferns=(Matrix4x4[])c.ferns.Clone(),nettles=(Matrix4x4[])c.nettles.Clone(),wildflowers=(Matrix4x4[])c.wildflowers.Clone(),
                firCrowns=(Matrix4x4[])c.firCrowns.Clone(),broadleafCrowns=(Matrix4x4[])c.broadleafCrowns.Clone()};
        }
        complete(copy);
    }
#endif
    public static IEnumerator BuildChunk(Transform parent,int x,int z)
    {
        if(!NeonMapRebuildMode.Enabled)yield break;
        var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");
        if(bank==null)throw new InvalidOperationException("Installed PBR forest bank is missing");
        NeonForestChunk.Cell[] cells=null;var prepare=PrepareCells(new Vector2Int(x,z),value=>cells=value);while(prepare.MoveNext())yield return prepare.Current;
        var owner=new GameObject("Native map vegetation "+x+","+z);owner.transform.SetParent(parent,false);
        var forest=owner.AddComponent<NeonForestChunk>();forest.bank=bank;forest.cells=cells;
        for(int i=0;i<cells.Length;i++)
        {
            var trees=cells[i].trees;if(trees.Length==0)continue;
            long buildStarted=System.Diagnostics.Stopwatch.GetTimestamp();Mesh mesh;
            using(stemBuildMarker.Auto())mesh=NeonForestCollisionMesh.Build(trees,bank);
            MaximumStemBuildMilliseconds=Math.Max(MaximumStemBuildMilliseconds,Elapsed(buildStarted));
            var child=new GameObject("Map native solid stems "+i);child.transform.SetParent(owner.transform,false);
            var generated=child.AddComponent<OpenWorldGeneratedMesh>();generated.mesh=mesh;
            // Match the production MeshCollider cooking options exactly, but
            // prepare the immutable native collision mesh on a Unity worker.
            // Completion also runs on iterator disposal before a caller may
            // release this generated mesh or its pending chunk.
            var cooking=OpenWorldLandscape.BakeCollider(mesh);
            try
            {
                generated.TrackCollisionPreparation(cooking);
                while(!cooking.IsCompleted)yield return "Native map stem collider cooking";
            }
            finally
            {
                if(generated!=null)generated.CompleteCollisionPreparation();
                cooking.Complete();
            }
            long attachStarted=System.Diagnostics.Stopwatch.GetTimestamp();
            using(stemAttachMarker.Auto())child.AddComponent<MeshCollider>().sharedMesh=mesh;
            MaximumStemAttachMilliseconds=Math.Max(MaximumStemAttachMilliseconds,Elapsed(attachStarted));
            yield return null;
        }
    }
}
