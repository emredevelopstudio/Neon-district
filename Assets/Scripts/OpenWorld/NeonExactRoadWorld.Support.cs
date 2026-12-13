using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// STAGING ONLY. Existing top meshes, source points, normals and widths are
// untouched. Add the narrowly documented Build hook only after acceptance.
public static partial class NeonExactRoadWorld
{
    public const string EdgeSupportName="Exact map road edge supports";
    [Serializable] public sealed class EdgeSupportReport
    {
        public int CandidateEdges,ExteriorIntervals,CurbIntervals,WaterIntervals,HighGroundIntervals,ActualPrivateTriangles,RejectedUnrepresentablePolygons;
        public double ExteriorMetres,CurbMetres,WaterMetres;
        public float MaximumDryDepth;
        public bool SourceTopGeometryChanged,IsProductionReady,PrivateNeighbourInputProvided;
    }
    public sealed class EdgeSupportData
    {public Vector3 Origin;public SurfaceData Surface;public EdgeSupportReport Report;}
    sealed class SupportFace
    {public List<P> Polygon;public bool Raised;public Rect Bounds;public Vector3[] ActualPrivateTriangle;}
    readonly struct SupportRange
    {public readonly double A,B;public SupportRange(double a,double b){A=a;B=b;}}
    sealed class SupportBatch
    {
        readonly Vector3 origin;readonly List<Vector3> vertices=new List<Vector3>();readonly List<Vector2> uv=new List<Vector2>();readonly List<int> triangles=new List<int>();
        public SupportBatch(Vector3 origin){this.origin=origin;}
        public void Wall(Vector2 a,Vector2 b,float at,float bt,float ab,float bb)
        {
            ab=Mathf.Min(at,ab);bb=Mathf.Min(bt,bb);if(at==ab&&bt==bb)return;
            int n=vertices.Count;float length=Vector2.Distance(a,b);
            vertices.Add(new Vector3(a.x,at,a.y)-origin);vertices.Add(new Vector3(b.x,bt,b.y)-origin);
            vertices.Add(new Vector3(b.x,bb,b.y)-origin);vertices.Add(new Vector3(a.x,ab,a.y)-origin);
            uv.Add(new Vector2(0,at-ab));uv.Add(new Vector2(length,bt-bb));uv.Add(new Vector2(length,0));uv.Add(Vector2.zero);
            // Source polygons are CCW: the exposed side is on their right.
            if(bt!=bb){triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);}
            if(at!=ab){triangles.Add(n);triangles.Add(n+2);triangles.Add(n+3);}
        }
        public SurfaceData Data()=>new SurfaceData{Vertices=vertices.ToArray(),UV=uv.ToArray(),Triangles=triangles.ToArray()};
    }
    public static EdgeSupportData CreateEdgeSupportData(int x,int z,IReadOnlyList<Collider> actualPrivateSurfaces)
    {EdgeSupportData result=null;var work=CreateEdgeSupportDataSteps(Canonical,x,z,actualPrivateSurfaces,value=>result=value);while(work.MoveNext()){}return result;}
    static IEnumerator CreateEdgeSupportDataSteps(Source source,int x,int z,IReadOnlyList<Collider> actualPrivateSurfaces,Action<EdgeSupportData> complete)
    {
        var origin=new Vector3(-5000+x*1000,0,-5000+z*1000);var own=source.Chunk(x,z,true);
        var index=new FaceIndex();var byIndex=new List<SupportFace>();int id=0,rejected=0;
        void Add(List<List<P>> faces,bool raised)
        {
            foreach(var p in faces)
            {
                if(!SupportAreaExists(p)){rejected++;continue;}
                var f=new SupportFace{Polygon=p,Raised=raised,Bounds=Bounds(p)};byIndex.Add(f);
                index.Add(new Face{Index=id++,Polygon=p,Bounds=f.Bounds});
            }
        }
        // Adjacent finished chunks distinguish a genuine endpoint from a
        // temporary chunk-clip edge. The latter must never receive an end wall.
        for(int nz=z-1;nz<=z+1;nz++)for(int nx=x-1;nx<=x+1;nx++)
        {var chunk=source.Chunk(nx,nz,true);Add(chunk.Asphalt,false);Add(chunk.Paving,true);Add(chunk.Islands,true);yield return null;}
        var report=new EdgeSupportReport{PrivateNeighbourInputProvided=actualPrivateSurfaces!=null,RejectedUnrepresentablePolygons=rejected};var batch=new SupportBatch(origin);int work=0;
        // The caller supplies already emitted private meshes, after the POI /
        // destination stage. No guessed road, reservation box or scene-wide
        // object search substitutes for the real driveway/forecourt triangles.
        if(actualPrivateSurfaces!=null)foreach(var collider in actualPrivateSurfaces)
        {
            if(collider==null||!collider.enabled||!collider.gameObject.activeInHierarchy||!IsEdgeSupportPrivateSurface(collider))continue;
            Vector3[] v;int[] t;Matrix4x4 matrix=collider.transform.localToWorldMatrix;
            if(collider is MeshCollider meshCollider)
            {
                var mesh=meshCollider.sharedMesh;if(mesh==null)continue;if(!mesh.isReadable)throw new InvalidOperationException("Private support neighbour is not readable: "+collider.name);v=mesh.vertices;t=mesh.triangles;
            }
            else if(collider is BoxCollider box)
            {
                var c=box.center;var h=box.size*.5f;v=new[]{c+new Vector3(-h.x,h.y,-h.z),c+new Vector3(h.x,h.y,-h.z),c+new Vector3(h.x,h.y,h.z),c+new Vector3(-h.x,h.y,h.z)};t=new[]{0,1,2,0,2,3};
            }
            else continue;
            for(int i=0;i+2<t.Length;i+=3)
            {
                var triangle=new[]{matrix.MultiplyPoint3x4(v[t[i]]),matrix.MultiplyPoint3x4(v[t[i+1]]),matrix.MultiplyPoint3x4(v[t[i+2]])};
                var p=new List<P>{new P(triangle[0].x,triangle[0].z),new P(triangle[1].x,triangle[1].z),new P(triangle[2].x,triangle[2].z)};double area=Area(p);if(area==0)continue;if(area<0)p.Reverse();
                var bounds=Bounds(p);if(!Overlaps(bounds,new Rect(origin.x-1,origin.z-1,1002,1002)))continue;
                byIndex.Add(new SupportFace{Polygon=p,Bounds=bounds,ActualPrivateTriangle=triangle});index.Add(new Face{Index=id++,Polygon=p,Bounds=bounds});report.ActualPrivateTriangles++;
                if((++work&31)==0)yield return null;
            }
        }
        var candidates=new List<SupportFace>();
        foreach(var p in own.Asphalt)if(SupportAreaExists(p))candidates.Add(new SupportFace{Polygon=p});else report.RejectedUnrepresentablePolygons++;
        foreach(var p in own.Paving)if(SupportAreaExists(p))candidates.Add(new SupportFace{Polygon=p,Raised=true});else report.RejectedUnrepresentablePolygons++;
        foreach(var p in own.Islands)if(SupportAreaExists(p))candidates.Add(new SupportFace{Polygon=p,Raised=true});else report.RejectedUnrepresentablePolygons++;
        foreach(var face in candidates)for(int edge=0;edge<face.Polygon.Count;edge++)
        {
            P a=face.Polygon[edge],b=face.Polygon[(edge+1)%face.Polygon.Count];if(a.X==b.X&&a.Z==b.Z)continue;report.CandidateEdges++;
            var bounds=Rect.MinMaxRect((float)Math.Min(a.X,b.X),(float)Math.Min(a.Z,b.Z),(float)Math.Max(a.X,b.X),(float)Math.Max(a.Z,b.Z));
            var exterior=new List<SupportRange>{new SupportRange(0,1)};
            var raisedBoundary=face.Raised?new List<SupportRange>{new SupportRange(0,1)}:null;
            var asphaltOutside=new List<SupportRange>();
            foreach(var entry in index.Query(bounds))
            {
                var other=byIndex[entry.Index];if(!OutsideCoverage(a,b,other.Polygon,out var coverage))continue;
                if(other.ActualPrivateTriangle!=null&&!SameSupportLevel(a,b,coverage,other.ActualPrivateTriangle))continue;
                exterior=SubtractRanges(exterior,coverage);
                // No new curb/end-wall barrier at a real private mouth. Its
                // existing top-surface opening is owned by the pavement cuts.
                if(other.ActualPrivateTriangle!=null){if(raisedBoundary!=null)raisedBoundary=SubtractRanges(raisedBoundary,coverage);continue;}
                if(other.Raised&&raisedBoundary!=null)raisedBoundary=SubtractRanges(raisedBoundary,coverage);
                if(!other.Raised)asphaltOutside.Add(coverage);
            }
            foreach(var range in exterior)EmitSupportRange(batch,a,b,range,face.Raised ? .12f : 0,false,report);
            if(raisedBoundary!=null)
            {
                var curb=new List<SupportRange>();
                foreach(var left in raisedBoundary)foreach(var right in asphaltOutside)
                {double from=Math.Max(left.A,right.A),to=Math.Min(left.B,right.B);if(to>from)curb.Add(new SupportRange(from,to));}
                foreach(var range in MergeRanges(curb))EmitSupportRange(batch,a,b,range,.12f,true,report);
            }
            if((++work&31)==0)yield return null;
        }
        complete(new EdgeSupportData{Origin=origin,Surface=batch.Data(),Report=report});
    }
    public static IEnumerator BuildEdgeSupports(Transform parent,int x,int z,IReadOnlyList<Collider> actualPrivateSurfaces)
    {
        if(actualPrivateSurfaces==null)throw new ArgumentNullException(nameof(actualPrivateSurfaces),"Pass already emitted POI/destination driveway meshes before closing road edges");
        EdgeSupportData data=null;var work=CreateEdgeSupportDataSteps(Canonical,x,z,actualPrivateSurfaces,value=>data=value);while(work.MoveNext())yield return work.Current;
        yield return null;
        // One shared material and one geometry/collider pair per road chunk.
        // The surfaces are vertical and are not an extra navigation lane.
        if(data.Surface.Triangles.Length>0){var owner=new GameObject(EdgeSupportName+" "+x+","+z);owner.transform.SetParent(parent,false);owner.transform.position=data.Origin;AddObject(owner.transform,data.Surface,EdgeSupportName,NeonLandscapeSurface.Paving,true);}
    }
    public static bool IsEdgeSupportPrivateSurface(Collider collider)
    {
        var tag=collider.GetComponent<NeonExpansionSurface>();if(tag!=null&&tag.AccessibleDriveway)return true;
        string n=collider.name;return n=="Destination access asphalt"||n=="Dealer forecourt asphalt"||n=="Motor club forecourt asphalt"||n=="Driftkai continuous asphalt"||n=="Raceway entrance apron"&&collider.GetComponentInParent<NeonRidgeEntrance>()!=null;
    }
    static bool SameSupportLevel(P a,P b,SupportRange coverage,Vector3[] triangle)
    {
        foreach(double t in new[]{coverage.A,(coverage.A+coverage.B)*.5,coverage.B})
        {
            var p=new P(a.X+(b.X-a.X)*t,a.Z+(b.Z-a.Z)*t);var pa=new P(triangle[0].x,triangle[0].z);var pb=new P(triangle[1].x,triangle[1].z);var pc=new P(triangle[2].x,triangle[2].z);double det=Cross(pa,pb,pc);if(det==0)return false;
            double u=Cross(pa,p,pc)/det,v=Cross(pa,pb,p)/det;float y=(float)(triangle[0].y+(triangle[1].y-triangle[0].y)*u+(triangle[2].y-triangle[0].y)*v);
            if(Mathf.Abs(Height(p.Vector)-y)>.001f)return false;
        }
        return true;
    }
    static bool SupportAreaExists(List<P> polygon)
    {
        if(polygon.Count<3)return false;double scale=1,edges=0;
        for(int i=0;i<polygon.Count;i++)
        {var a=polygon[i];var b=polygon[(i+1)%polygon.Count];scale=Math.Max(scale,Math.Max(Math.Abs(a.X),Math.Abs(a.Z)));edges+=Math.Abs(b.X-a.X)+Math.Abs(b.Z-a.Z);}
        // Exact CSG leaves binary64 collinear residues. Their top fan has no
        // representable area; extruding their long edges would invent a wall
        // with no corresponding road/paving surface (native regression5,5).
        if(Math.Abs(Area(polygon))<=32*2.2204460492503131e-16*scale*edges)return false;
        var p=polygon[0].Vector;
        for(int i=1;i+1<polygon.Count;i++)
        {var a=polygon[i].Vector;var b=polygon[i+1].Vector;if(((double)a.x-p.x)*(b.y-p.y)-((double)a.y-p.y)*(b.x-p.x)!=0)return true;}
        return false;
    }
    static bool OutsideCoverage(P a,P b,List<P> polygon,out SupportRange range)=>ClipLineCoverage(a,b,polygon,true,out range);
    static bool LineCoverage(P a,P b,List<P> polygon,out SupportRange range)=>ClipLineCoverage(a,b,polygon,false,out range);
    static bool ClipLineCoverage(P a,P b,List<P> polygon,bool rightSide,out SupportRange range)
    {
        double low=0,high=1,dx=b.X-a.X,dz=b.Z-a.Z;range=default;
        for(int i=0;i<polygon.Count;i++)
        {
            var p=polygon[i];var q=polygon[(i+1)%polygon.Count];double ex=q.X-p.X,ez=q.Z-p.Z;
            double s0=Cross(p,q,a),s1=Cross(p,q,b),delta=s1-s0;
            // Only a binary64 arithmetic residue is treated as collinear.
            // There is no centimetre/millimetre snap or displaced probe point.
            double scale=Math.Max(1,Math.Max(Math.Max(Math.Abs(p.X),Math.Abs(p.Z)),Math.Max(Math.Abs(a.X),Math.Abs(a.Z))));
            double error=64*2.2204460492503131e-16*scale*(Math.Abs(ex)+Math.Abs(ez)+Math.Abs(dx)+Math.Abs(dz));
            if(Math.Abs(s0)<=error)s0=0;if(Math.Abs(s1)<=error)s1=0;delta=s1-s0;
            if(delta==0)
            {
                if(s0<0)return false;
                // A symbolic infinitesimal on the candidate's right: exact
                // opposite shared edges cover that side; the same face does not.
                if(s0==0&&rightSide&&ex*(-dx)-ez*dz<=0)return false;
                continue;
            }
            double t=-s0/delta;if(delta>0)low=Math.Max(low,t);else high=Math.Min(high,t);if(high<=low)return false;
        }
        range=new SupportRange(Math.Max(0,low),Math.Min(1,high));return range.B>range.A;
    }
    static List<SupportRange> SubtractRanges(List<SupportRange> input,SupportRange cut)
    {
        var result=new List<SupportRange>();foreach(var r in input)
        {if(cut.B<=r.A||cut.A>=r.B){result.Add(r);continue;}if(cut.A>r.A)result.Add(new SupportRange(r.A,Math.Min(r.B,cut.A)));if(cut.B<r.B)result.Add(new SupportRange(Math.Max(r.A,cut.B),r.B));}return result;
    }
    static List<SupportRange> MergeRanges(List<SupportRange> input)
    {
        input.Sort((a,b)=>a.A.CompareTo(b.A));var result=new List<SupportRange>();foreach(var r in input)
        {if(result.Count==0||r.A>result[result.Count-1].B)result.Add(r);else{var last=result[result.Count-1];result[result.Count-1]=new SupportRange(last.A,Math.Max(last.B,r.B));}}return result;
    }
    static void EmitSupportRange(SupportBatch batch,P a,P b,SupportRange range,float lift,bool curb,EdgeSupportReport report)
    {
        double dx=b.X-a.X,dz=b.Z-a.Z;var stations=new SortedSet<double>{range.A,range.B};
        // Exactly the current road terrain tessellation boundaries, including
        // its retained 2m Ring refinement. No new XZ curve or widened footprint.
        void Cuts(double start,double delta,double step)
        {if(delta==0)return;double low=start+delta*range.A,high=start+delta*range.B;if(low>high){double swap=low;low=high;high=swap;}for(int i=(int)Math.Ceiling(low/step);i<=Math.Floor(high/step);i++){double t=(i*step-start)/delta;if(t>range.A&&t<range.B)stations.Add(t);}}
        Cuts(a.X,dx,20);Cuts(a.Z,dz,20);Cuts(a.X+a.Z,dx+dz,20);
        if(NeonRingSite.RefinesTerrainCell((float)a.X,(float)a.Z)||NeonRingSite.RefinesTerrainCell((float)b.X,(float)b.Z))
        {Cuts(a.X,dx,2);Cuts(a.Z,dz,2);Cuts(a.X+a.Z,dx+dz,2);}
        double previous=double.NaN;
        foreach(double t in stations)
        {
            if(!double.IsNaN(previous))
            {
                var p=new P(a.X+dx*previous,a.Z+dz*previous).Vector;var q=new P(a.X+dx*t,a.Z+dz*t).Vector;var middle=(p+q)*.5f;double length=Vector2.Distance(p,q);
                bool wet=!curb&&(NeonExactMapTerrain.WaterAt(p.x,p.y,out _)||NeonExactMapTerrain.WaterAt(q.x,q.y,out _)||NeonExactMapTerrain.WaterAt(middle.x,middle.y,out _));
                if(wet){report.WaterIntervals++;report.WaterMetres+=length;}
                float ph=Height(p),qh=Height(q);
                // Water crossings retain the existing dry design datum below
                // the road: only a GroundLift-thick deck edge, never a dam to
                // the water bed. Actual bridge-span engineering remains pending.
                float pb=curb?ph:wet?ph-GroundLift:NeonExactMapTerrain.SurfaceHeight(p.x,p.y),qb=curb?qh:wet?qh-GroundLift:NeonExactMapTerrain.SurfaceHeight(q.x,q.y);
                if(pb>ph+lift||qb>qh+lift)report.HighGroundIntervals++;
                batch.Wall(p,q,ph+lift,qh+lift,pb,qb);
                if(curb){report.CurbIntervals++;report.CurbMetres+=length;}else{report.ExteriorIntervals++;report.ExteriorMetres+=length;report.MaximumDryDepth=Mathf.Max(report.MaximumDryDepth,Mathf.Max(ph+lift-pb,qh+lift-qb));}
            }
            previous=t;
        }
    }
}
