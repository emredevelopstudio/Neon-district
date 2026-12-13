using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Reuse the installed forest models on the
/// supplied map's actual green land. No old road masks, trails or terrain Y.</summary>
public static class NeonMapVegetationC1Reference
{
    static readonly Dictionary<Vector2Int,NeonForestChunk.Cell[]> cache=new Dictionary<Vector2Int,NeonForestChunk.Cell[]>();
    static readonly Queue<Vector2Int> order=new Queue<Vector2Int>();
    static readonly Dictionary<Vector2Int,List<NeonMapRoadReferences.Corridor>> references=new Dictionary<Vector2Int,List<NeonMapRoadReferences.Corridor>>();
    static bool referencesReady;
    const int MaximumCachedChunks=16;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){cache.Clear();order.Clear();references.Clear();referencesReady=false;}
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
        var cover=NeonExactMapTerrain.CoverAt(p.x,p.y);
        if(cover==NeonExactMapTerrain.Cover.Water||cover==NeonExactMapTerrain.Cover.Pier||cover==NeonExactMapTerrain.Cover.Urban)return false;
        if(!NeonExactRoadLayout.Shared.CorridorClear(p,Vector2.zero,0,margin,out _))return false;
        foreach(var r in NeonExactPoiLayout.ProposedReservations)if(RectDistance(r,p)<=margin)return false;
        if(NeonDestinations.Reserves(p.x,p.y,margin)||NeonMapUrbanLayout.VegetationOccupied(p,margin))return false;
        PrepareReferences();var seen=new HashSet<NeonMapRoadReferences.Corridor>();
        for(int z=Mathf.FloorToInt((p.y-margin)/128);z<=Mathf.FloorToInt((p.y+margin)/128);z++)
        for(int x=Mathf.FloorToInt((p.x-margin)/128);x<=Mathf.FloorToInt((p.x+margin)/128);x++)
        {
            if(!references.TryGetValue(new Vector2Int(x,z),out var list))continue;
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
    static NeonForestChunk.Cell MapCell(Vector2Int key,int cx,int cz)
    {
        // Cosmetic tree positions follow only actual native green fill areas;
        // no inherited kilometre-road clearing or old trail is carried over.
        float x0=-5000+key.x*1000,z0=-5000+key.y*1000;
        var trees=new List<NeonForestLayout.Tree>();
        for(float pz=z0+cz*250+8;pz<z0+(cz+1)*250;pz+=16)
        for(float px=x0+cx*250+8;px<x0+(cx+1)*250;px+=16)
        {
            uint h=Hash(Mathf.RoundToInt(px),Mathf.RoundToInt(pz));float wx=px+((h&255)/255f-.5f)*6,wz=pz+(((h>>8)&255)/255f-.5f)*6;
            var cover=NeonExactMapTerrain.CoverAt(wx,wz);
            if(cover==NeonExactMapTerrain.Cover.Park&&h%3!=0||!CanPlant(new Vector2(wx,wz),7))continue;
            trees.Add(new NeonForestLayout.Tree{position=new Vector3(wx,NeonExactMapTerrain.SurfaceHeight(wx,wz),wz),height=12f+((h>>16)&255)/255f*10,width=.8f,yaw=(h%360),species=(int)(h%3)});
        }
        return new NeonForestChunk.Cell{bounds=new Bounds(new Vector3(x0+cx*250+125,45,z0+cz*250+125),new Vector3(290,110,290)),trees=trees.ToArray(),shrubs=Array.Empty<Matrix4x4>(),ferns=Array.Empty<Matrix4x4>(),nettles=Array.Empty<Matrix4x4>(),wildflowers=Array.Empty<Matrix4x4>()};
    }
    static IEnumerator PrepareCells(Vector2Int key,Action<NeonForestChunk.Cell[]> complete)
    {
        if(cache.TryGetValue(key,out var existing)){complete(existing);yield break;}
        var cells=new NeonForestChunk.Cell[16];
        for(int z=0;z<4;z++)for(int x=0;x<4;x++)
        {cells[z*4+x]=MapCell(key,x,z);yield return null;}
        while(cache.Count>=MaximumCachedChunks&&order.Count>0)cache.Remove(order.Dequeue());cache[key]=cells;order.Enqueue(key);complete(cells);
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
            copy[i]=new NeonForestChunk.Cell{bounds=c.bounds,trees=(NeonForestLayout.Tree[])c.trees.Clone(),shrubs=(Matrix4x4[])c.shrubs.Clone(),ferns=(Matrix4x4[])c.ferns.Clone(),nettles=(Matrix4x4[])c.nettles.Clone(),wildflowers=(Matrix4x4[])c.wildflowers.Clone()};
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
            Mesh mesh=NeonForestCollisionMesh.Build(trees,bank);
            var child=new GameObject("Map native solid stems "+i);child.transform.SetParent(owner.transform,false);
            child.AddComponent<MeshCollider>().sharedMesh=mesh;child.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
            yield return null;
        }
    }
}
