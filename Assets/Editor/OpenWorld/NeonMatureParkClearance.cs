#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;

// The complete native exclusion predicates below are copied from the current
// Nature baker, pinned in the preparation receipt. No validator/mask is edited.
public static class NeonMatureParkClearance
{
    struct Face{public Vector2 a,b,c;}
    struct TreeCircle{public Vector2 position;public float radius;}
    sealed class Park{public int id;public NeonMasterPlan.Fill fill;public List<(Vector2,Vector2)> edges=new List<(Vector2,Vector2)>();}
    sealed class Counts{public int nativeForestCells,originalForestTrees,degenerateTrianglesIgnored;}
    static Counts report;
    static readonly Dictionary<Vector2Int,List<Face>> faces=new Dictionary<Vector2Int,List<Face>>();
    static readonly Dictionary<Vector2Int,List<TreeCircle>> forest=new Dictionary<Vector2Int,List<TreeCircle>>();
    static readonly System.Text.StringBuilder nativeForestTreeBits=new System.Text.StringBuilder();
    public static string ForestPoseSha256{get;private set;}
    public static int ForestTreeCount{get;private set;}
    public static int RoadFaces{get;private set;}
    public static int SidewalkFaces{get;private set;}
    public static List<NeonMatureTreeBank.Override> Review(NeonMapNaturalAssetBank original,NeonMapNaturalAssetBank.Species[] replacements,bool[] eligible)
    {
        bool previous=NeonExactRoadWorld.AuditForce;GameObject owner=null;
        report=new Counts();faces.Clear();forest.Clear();nativeForestTreeBits.Clear();RoadFaces=SidewalkFaces=0;
        var result=new List<NeonMatureTreeBank.Override>();
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonMapUrbanLayout.Prepare();var layout=NeonMapUrbanLayout.Shared;var plan=NeonMasterPlan.Load();
            owner=new GameObject("TEMP mature-tree actual-road review");
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonWorldBounds.StreamsChunk(x,z))
            {
                var chunk=new GameObject("Actual road "+x+","+z);chunk.transform.SetParent(owner.transform,false);
                var build=NeonExactRoadWorld.Build(chunk.transform,x,z);try{while(build.MoveNext()){}}finally{(build as IDisposable)?.Dispose();}
                foreach(var collider in chunk.GetComponentsInChildren<MeshCollider>(true))
                {
                    bool road=collider.name==NeonExactRoadWorld.AsphaltName,side=collider.name==NeonExactRoadWorld.PavementName;if((!road&&!side)||collider.sharedMesh==null)continue;
                    var v=collider.sharedMesh.vertices;var t=collider.sharedMesh.triangles;
                    for(int i=0;i<t.Length;i+=3){Vector3 a=collider.transform.TransformPoint(v[t[i]]),b=collider.transform.TransformPoint(v[t[i+1]]),c=collider.transform.TransformPoint(v[t[i+2]]);AddFace(new Face{a=new Vector2(a.x,a.z),b=new Vector2(b.x,b.z),c=new Vector2(c.x,c.z)});if(road)RoadFaces++;else SidewalkFaces++;}
                }
                var meshes=chunk.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).Where(m=>m!=null&&!EditorUtility.IsPersistent(m)).Distinct().ToArray();UnityEngine.Object.DestroyImmediate(chunk);foreach(var mesh in meshes)UnityEngine.Object.DestroyImmediate(mesh);
                ReadForest(x,z);
            }
            foreach(var corridor in NeonMapRoadReferences.VisibleCorridors){var p=corridor.WorldCorners;if(p==null||p.Length!=4)throw new InvalidOperationException("Reference road quad missing");Vector2 P(int i)=>new Vector2(p[i].x,p[i].z);AddFace(new Face{a=P(0),b=P(1),c=P(2)});AddFace(new Face{a=P(0),b=P(2),c=P(3)});}
            if(RoadFaces<10000||SidewalkFaces<10000||report.nativeForestCells==0||report.originalForestTrees==0)throw new InvalidOperationException("Mature actual road/forest corpus incomplete");
            var tiny=new[]{new Vector2(.59f,.15f),new Vector2(.61f,.15f),new Vector2(.60f,.17f)};if(!CircleTriangles(Vector2.zero,1,tiny)||InTriangle(Vector2.zero,Vector2.one,Vector2.one,Vector2.one))throw new InvalidOperationException("Full disk/tiny triangle rejection control failed");
            foreach(var list in faces.Values)if(list.Count>0){var face=list[0];if(RoadClear((face.a+face.b+face.c)/3,.1f))throw new InvalidOperationException("Actual road positive rejection control failed");break;}
            var parks=new Dictionary<string,Park>();for(int i=0;i<plan.Ground.Count;i++)if(plan.Ground[i].color==NeonMasterPlan.Park)parks.Add("MasterPlan.Ground["+i+"]",ReadPark(i,plan.Ground[i]));
            var mask=NeonMapGrassMask.Prepare();
            var originalById=original.placements.ToDictionary(p=>p.id,StringComparer.Ordinal);
            foreach(var p in original.placements)
            {
                if(!p.id.StartsWith("map:park:",StringComparison.Ordinal)||!original.species[p.species].tree||!parks.TryGetValue(p.mapFillId,out var park)||p.scale<.85f||p.scale>1.25f)continue;
                // Keep source family assignment deterministic. If its review is
                // not eligible, retain the original tree, never move its root.
                int index=original.species[p.species].id=="island_tree_03"?1:0;if(index>=eligible.Length||!eligible[index])continue;
                var source=replacements[index];var centre=new Vector2(p.position.x,p.position.z);float radius=NeonMatureTreeBank.RequiredClearanceRadius(source.actualVertexRadius,p.scale);if(float.IsNaN(radius)||float.IsInfinity(radius)||!(radius>0))throw new InvalidOperationException("Nonfinite mature certified clearance radius");var rect=new Rect(centre-Vector2.one*radius,Vector2.one*(2*radius));
                if(!NeonWorldBounds.Playable(centre,radius)||NeonExactMapTerrain.CoverAt(centre.x,centre.y)!=NeonExactMapTerrain.Cover.Park||!Inside(park.fill.triangles,centre)||park.edges.Any(edge=>Distance(centre,edge.Item1,edge.Item2)<radius)||!OverlayClear(park,plan,centre,radius)||!mask.Clear(centre,radius)||!RoadClear(centre,radius+2)||NeonExactPoiLayout.ConflictsWithReservation(rect,3)||NeonDestinations.Reserves(centre.x,centre.y,radius+3)||layout.Parcels.Any(q=>q.OriginalMapRect.Overlaps(rect))||ForestConflict(centre,radius))continue;
                // Crown/wood may naturally cover old low grass/shrubs; preserve
                // those poses. Keep all other tree crowns separate.
                if(original.placements.Any(q=>q.id!=p.id&&original.species[q.species].tree&&Vector2.Distance(centre,new Vector2(q.position.x,q.position.z))<radius+original.species[q.species].actualVertexRadius*q.scale+.5f))continue;
                if(result.Any(q=>Vector2.Distance(centre,new Vector2(originalById[q.placementId].position.x,originalById[q.placementId].position.z))<radius+q.clearanceRadius+.5f))continue;
                bool supported=true;float y=NeonExactMapTerrain.SurfaceHeight(centre.x,centre.y);for(int j=0;j<16;j++){float a=j*Mathf.PI/8;var q=centre+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius;if(NeonExactMapTerrain.WaterAt(q.x,q.y,out _)||NeonExactMapTerrain.CoverAt(q.x,q.y)!=NeonExactMapTerrain.Cover.Park||Mathf.Abs(NeonExactMapTerrain.SurfaceHeight(q.x,q.y)-y)>.18f){supported=false;break;}}
                if(!supported)continue;result.Add(new NeonMatureTreeBank.Override{placementId=p.id,originalPoseSha256=NeonMatureTreeBank.PoseHash(p),species=index,clearanceRadius=radius});
            }
            ForestTreeCount=report.originalForestTrees;ForestPoseSha256=NeonMatureTreeBank.Hash(System.Text.Encoding.UTF8.GetBytes(nativeForestTreeBits.ToString()));return result;
        }
        finally{if(owner!=null)UnityEngine.Object.DestroyImmediate(owner);NeonExactRoadWorld.AuditForce=previous;faces.Clear();forest.Clear();}
    }
    static float Radius(IEnumerable<Vector3> vertices){float r=0;foreach(var v in vertices)r=Mathf.Max(r,new Vector2(v.x,v.z).magnitude);return r;}

    static void AddFace(Face f)
    {
        if(Degenerate(f.a,f.b,f.c)){report.degenerateTrianglesIgnored++;return;}
        for(int z=Mathf.FloorToInt(Mathf.Min(f.a.y,Mathf.Min(f.b.y,f.c.y))/32);z<=Mathf.FloorToInt(Mathf.Max(f.a.y,Mathf.Max(f.b.y,f.c.y))/32);z++)
        for(int x=Mathf.FloorToInt(Mathf.Min(f.a.x,Mathf.Min(f.b.x,f.c.x))/32);x<=Mathf.FloorToInt(Mathf.Max(f.a.x,Mathf.Max(f.b.x,f.c.x))/32);x++)
        {var k=new Vector2Int(x,z);if(!faces.TryGetValue(k,out var l))faces.Add(k,l=new List<Face>());l.Add(f);}
    }

    static bool RoadClear(Vector2 p,float r)
    {for(int z=Mathf.FloorToInt((p.y-r)/32);z<=Mathf.FloorToInt((p.y+r)/32);z++)for(int x=Mathf.FloorToInt((p.x-r)/32);x<=Mathf.FloorToInt((p.x+r)/32);x++)if(faces.TryGetValue(new Vector2Int(x,z),out var list))foreach(var f in list)if(InTriangle(p,f.a,f.b,f.c)||Distance(p,f.a,f.b)<=r||Distance(p,f.b,f.c)<=r||Distance(p,f.c,f.a)<=r)return false;return true;}

    static void ReadForest(int x,int z)
    {
        var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");
        if(bank==null||bank.species==null||bank.species.Length==0||bank.billboard==null)throw new InvalidOperationException("Actual native forest bank incomplete");
        NeonForestChunk.Cell[] cells=null;var read=NeonMapVegetation.ReadCellsForEditorAudit(x,z,value=>cells=value);
        try{while(read.MoveNext()){}}finally{(read as IDisposable)?.Dispose();}
        if(cells==null||cells.Length!=16)throw new InvalidOperationException("Actual native recipe did not return16 cells");report.nativeForestCells+=cells.Length;
        var localRadius=new float[bank.species.Length];var localBend=new float[localRadius.Length];var wind=new float[localRadius.Length];
        for(int i=0;i<localRadius.Length;i++)
        {
            var species=bank.species[i];if(species.near==null||species.near.Length==0||species.middle==null||species.middle.Length==0||species.views==null||species.views.Length!=4||!(species.heightFraction>0))throw new InvalidOperationException("Complete native near/middle/four-view source required");
            foreach(var parts in new[]{species.near,species.middle})foreach(var part in parts)
            {
                if(part.mesh==null)throw new InvalidOperationException("Actual native crown mesh missing");
                localRadius[i]=Mathf.Max(localRadius[i],Radius(part.mesh.vertices));Envelope(part.material,out float bend,out float gust);localBend[i]=Mathf.Max(localBend[i],bend);wind[i]=Mathf.Max(wind[i],gust);
            }
            foreach(var material in species.views){Envelope(material,out float bend,out float gust);localBend[i]=Mathf.Max(localBend[i],bend);wind[i]=Mathf.Max(wind[i],gust);}
        }
        var billboard=bank.billboard.vertices;if(billboard.Length==0)throw new InvalidOperationException("Actual native billboard vertices missing");
        foreach(var cell in cells)foreach(var tree in cell.trees)
        {
            if(tree.species<0||tree.species>=bank.species.Length)throw new InvalidOperationException("Native tree species index invalid");
            int i=tree.species;var s=bank.species[i];float scale=tree.height*tree.width;
            float radius=(localRadius[i]+localBend[i])*scale;float height=tree.height/s.heightFraction;
            float offset=new Vector2(s.crownOffset.x,s.crownOffset.z).magnitude*scale;
            foreach(var v in billboard)
            {
                // This encloses every camera-facing orientation used by the
                // actual renderer; vertical baseFraction does not affect XZ.
                float horizontal=v.x*height*s.aspect*tree.width;
                radius=Mathf.Max(radius,Mathf.Sqrt(horizontal*horizontal+v.z*v.z)+offset+localBend[i]*Mathf.Abs(height*s.aspect*tree.width));
            }
            radius+=wind[i]+.02f;
            var item=new TreeCircle{position=new Vector2(tree.position.x,tree.position.z),radius=radius};report.originalForestTrees++;
            nativeForestTreeBits.Append(x).Append('|').Append(z).Append('|').Append(BitConverter.SingleToInt32Bits(tree.position.x)).Append('|').Append(BitConverter.SingleToInt32Bits(tree.position.y)).Append('|').Append(BitConverter.SingleToInt32Bits(tree.position.z)).Append('|').Append(BitConverter.SingleToInt32Bits(tree.height)).Append('|').Append(BitConverter.SingleToInt32Bits(tree.width)).Append('|').Append(BitConverter.SingleToInt32Bits(tree.yaw)).Append('|').Append(tree.species).Append('\n');
            int r=Mathf.CeilToInt(item.radius/32);var centre=new Vector2Int(Mathf.FloorToInt(item.position.x/32),Mathf.FloorToInt(item.position.y/32));
            for(int zz=centre.y-r;zz<=centre.y+r;zz++)for(int xx=centre.x-r;xx<=centre.x+r;xx++){var key=new Vector2Int(xx,zz);if(!forest.TryGetValue(key,out var list))forest.Add(key,list=new List<TreeCircle>());list.Add(item);}
        }
    }

    static void Envelope(Material material,out float localBend,out float worldWind)
    {
        if(material==null)throw new InvalidOperationException("Native crown material missing");
        localBend=material.HasProperty("_SwardBend")?Mathf.Abs(material.GetFloat("_SwardBend")):0;
        float gust=material.HasProperty("_Wind")?Mathf.Abs(material.GetFloat("_Wind")):0;
        if(material.HasProperty("_Lawn")){float lawn=material.GetFloat("_Lawn");if(lawn<0||lawn>1)throw new InvalidOperationException("Native lawn wind envelope outside source policy");}
        // Actual GrassWind: |(1,.4)| * |sin+.24sin| * Wind *
        // strength<=1 * (1+.55*Rain), with Rain in its authored[0,1].
        worldWind=Mathf.Sqrt(1.16f)*1.24f*gust*1.55f;
        if(float.IsNaN(localBend)||float.IsInfinity(localBend)||float.IsNaN(worldWind)||float.IsInfinity(worldWind))throw new InvalidOperationException("Nonfinite native crown displacement");
    }

    static bool OverlayClear(Park park,NeonMasterPlan plan,Vector2 p,float radius)
    {
        // Ground order is the actual TopFill order. Earlier Urban/Hills below
        // this Park do not prohibit it; later nonpark triangles conservatively
        // do. All water/pier records come after Ground in the source contract.
        for(int i=park.id+1;i<plan.Ground.Count;i++)if(plan.Ground[i].color!=NeonMasterPlan.Park&&CircleTriangles(p,radius,plan.Ground[i].triangles))return false;
        foreach(var water in plan.Waters)if(CircleTriangles(p,radius,water.triangles))return false;
        return true;
    }

    static bool CircleTriangles(Vector2 p,float radius,Vector2[] triangles)
    {
        for(int i=0;i+2<triangles.Length;i+=3)
        {
            var a=triangles[i];var b=triangles[i+1];var c=triangles[i+2];if(Degenerate(a,b,c))continue;
            if(InTriangle(p,a,b,c)||Distance(p,a,b)<=radius||Distance(p,b,c)<=radius||Distance(p,c,a)<=radius)return true;
        }return false;
    }

    static bool Degenerate(Vector2 a,Vector2 b,Vector2 c)=>Math.Abs(((double)b.x-a.x)*((double)c.y-a.y)-((double)b.y-a.y)*((double)c.x-a.x))<=1e-10;

    static bool ForestConflict(Vector2 p,float r)
    {for(int z=Mathf.FloorToInt((p.y-r)/32);z<=Mathf.FloorToInt((p.y+r)/32);z++)for(int x=Mathf.FloorToInt((p.x-r)/32);x<=Mathf.FloorToInt((p.x+r)/32);x++)if(forest.TryGetValue(new Vector2Int(x,z),out var list))foreach(var t in list)if((t.position-p).sqrMagnitude<(r+t.radius)*(r+t.radius))return true;return false;}

    static Park ReadPark(int id,NeonMasterPlan.Fill fill)
    {
        var p=new Park{id=id,fill=fill};var map=new Dictionary<string,(Vector2 a,Vector2 b,int n)>();
        string K(Vector2 v)=>BitConverter.SingleToInt32Bits(v.x)+","+BitConverter.SingleToInt32Bits(v.y);
        for(int i=0;i<fill.triangles.Length;i+=3)for(int j=0;j<3;j++){var a=fill.triangles[i+j];var b=fill.triangles[i+(j+1)%3];string aa=K(a),bb=K(b),k=StringComparer.Ordinal.Compare(aa,bb)<0?aa+"|"+bb:bb+"|"+aa;map.TryGetValue(k,out var old);map[k]=(a,b,old.n+1);}
        foreach(var e in map.Values)if(e.n==1)p.edges.Add((e.a,e.b));return p;
    }

    static bool Inside(Vector2[] t,Vector2 p){for(int i=0;i<t.Length;i+=3)if(InTriangle(p,t[i],t[i+1],t[i+2]))return true;return false;}

    static bool InTriangle(Vector2 p,Vector2 a,Vector2 b,Vector2 c)
    {if(Degenerate(a,b,c))return false;double Cross(Vector2 x,Vector2 y,Vector2 q)=>(double)(y.x-x.x)*(q.y-x.y)-(double)(y.y-x.y)*(q.x-x.x);double x=Cross(a,b,p),y=Cross(b,c,p),z=Cross(c,a,p);return x>=0&&y>=0&&z>=0||x<=0&&y<=0&&z<=0;}

    static float Distance(Vector2 p,Vector2 a,Vector2 b){var d=b-a;float t=d.sqrMagnitude>0?Mathf.Clamp01(Vector2.Dot(p-a,d)/d.sqrMagnitude):0;return Vector2.Distance(p,a+d*t);}
}
#endif
