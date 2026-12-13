using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Streamed mountain switchbacks in chunk (8,8). World-space 3D centerline,
/// 14 m carriageway, two signposted lay-bys, four different hairpin radii.
/// Entry and exit end on existing axes at ground height. The graph data is
/// geometry only: lane turns and traffic rules are not validated.
/// </summary>
public static class NeonPhase5A3MountainRoad
{
    public const string Id = "p5a3:mountain:switchbacks";
    public const int ChunkX=8, ChunkZ=8;
    public const float Width=14f, PeakHeight=90f;
    public const float BaseHeight=NeonOpenWorldRoads.RoadHeight;
    private const float OriginX=2700f, OriginZ=2800f, Bucket=100f;
    private const int BX=16, BZ=14;
    private const float QueryRange=300f;
    private const float NearRange=70f;
    private const float FlatRange=45f;
    private static readonly Vector2[] points;
    private static readonly float[] distance, elevation;
    private static readonly int[][] buckets,nearBuckets;
    private static readonly Vector2[] segmentDelta;
    private static readonly float[] segmentLengthSquared,segmentLength,minX,maxX,minZ,maxZ;
    public static readonly float Length;
    public static readonly IReadOnlyList<Vector3> Centerline;
    public static readonly float[] HairpinRadii={70f,90f,80f,100f};
    public static Vector3 Start => Centerline[0];
    public static Vector3 End => Centerline[Centerline.Count-1];
    public static Vector3[] GetLane(bool forward)
    {
        var result=new Vector3[points.Length];
        for(int i=0;i<result.Length;i++)
        {
            int n=forward?i:result.Length-1-i;
            Vector2 tangent=Tangent(n); if(!forward)tangent=-tangent;
            Vector2 right=new Vector2(tangent.y,-tangent.x);
            result[i]=new Vector3(points[n].x+right.x*3.5f,BaseHeight+elevation[n],points[n].y+right.y*3.5f);
        }
        return result;
    }
    static NeonPhase5A3MountainRoad()
    {
        var p=new List<Vector2>();
        AddLine(p,new Vector2(3000,3100),new Vector2(3800,3100));
        AddArc(p,3800,3170,70,false); AddLine(p,new Vector2(3800,3240),new Vector2(3200,3240));
        AddArc(p,3200,3330,90,true); AddLine(p,new Vector2(3200,3420),new Vector2(3800,3420));
        AddArc(p,3800,3500,80,false); AddLine(p,new Vector2(3800,3580),new Vector2(3200,3580));
        AddArc(p,3200,3680,100,true); AddLine(p,new Vector2(3200,3780),new Vector2(4000,3780));
        points=p.ToArray(); distance=new float[points.Length]; elevation=new float[points.Length];
        for(int i=1;i<points.Length;i++)distance[i]=distance[i-1]+Vector2.Distance(points[i-1],points[i]);
        Length=distance[distance.Length-1]; var line=new Vector3[points.Length];
        for(int i=0;i<points.Length;i++)
        {
            float h=Mathf.Sin(Mathf.PI*distance[i]/Length); elevation[i]=PeakHeight*h*h;
            if(i==0 || i==points.Length-1)elevation[i]=0f;
            line[i]=new Vector3(points[i].x,BaseHeight+elevation[i],points[i].y);
        }
        Centerline=Array.AsReadOnly(line);
        segmentDelta=new Vector2[points.Length-1];segmentLengthSquared=new float[segmentDelta.Length];segmentLength=new float[segmentDelta.Length];
        minX=new float[segmentDelta.Length];maxX=new float[segmentDelta.Length];minZ=new float[segmentDelta.Length];maxZ=new float[segmentDelta.Length];
        for(int i=0;i<segmentDelta.Length;i++)
        {
            Vector2 d=points[i+1]-points[i];segmentDelta[i]=d;segmentLengthSquared[i]=d.sqrMagnitude;segmentLength[i]=Mathf.Sqrt(segmentLengthSquared[i]);
            // One metre of slack keeps floating-point boundary rounding conservative.
            minX[i]=Mathf.Min(points[i].x,points[i+1].x)-(QueryRange+1f);maxX[i]=Mathf.Max(points[i].x,points[i+1].x)+(QueryRange+1f);
            minZ[i]=Mathf.Min(points[i].y,points[i+1].y)-(QueryRange+1f);maxZ[i]=Mathf.Max(points[i].y,points[i+1].y)+(QueryRange+1f);
        }
        var lists=new List<int>[BX*BZ];var near=new List<int>[BX*BZ];
        for(int i=0;i<lists.Length;i++){lists[i]=new List<int>();near[i]=new List<int>();}
        for(int i=0;i<points.Length-1;i++)
        {
            int x0=BucketX(Mathf.Min(points[i].x,points[i+1].x)-QueryRange),x1=BucketX(Mathf.Max(points[i].x,points[i+1].x)+QueryRange);
            int z0=BucketZ(Mathf.Min(points[i].y,points[i+1].y)-QueryRange),z1=BucketZ(Mathf.Max(points[i].y,points[i+1].y)+QueryRange);
            for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)lists[z*BX+x].Add(i);
            x0=BucketX(Mathf.Min(points[i].x,points[i+1].x)-NearRange);x1=BucketX(Mathf.Max(points[i].x,points[i+1].x)+NearRange);
            z0=BucketZ(Mathf.Min(points[i].y,points[i+1].y)-NearRange);z1=BucketZ(Mathf.Max(points[i].y,points[i+1].y)+NearRange);
            for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)near[z*BX+x].Add(i);
        }
        buckets=new int[lists.Length][];nearBuckets=new int[lists.Length][];
        for(int i=0;i<lists.Length;i++){buckets[i]=lists[i].ToArray();nearBuckets[i]=near[i].ToArray();}
    }
    private static int BucketX(float x)=>Mathf.Clamp(Mathf.FloorToInt((x-OriginX)/Bucket),0,BX-1);
    private static int BucketZ(float z)=>Mathf.Clamp(Mathf.FloorToInt((z-OriginZ)/Bucket),0,BZ-1);
    private static void Add(List<Vector2> p,Vector2 v){if(p.Count==0||(p[p.Count-1]-v).sqrMagnitude>.0001f)p.Add(v);}
    private static void AddLine(List<Vector2> p,Vector2 a,Vector2 b)
    { int n=Mathf.CeilToInt(Vector2.Distance(a,b)/10f);for(int i=0;i<=n;i++)Add(p,Vector2.Lerp(a,b,i/(float)n)); }
    private static void AddArc(List<Vector2> p,float x,float z,float radius,bool clockwise)
    { int n=Mathf.CeilToInt(Mathf.PI*radius/10f);for(int i=0;i<=n;i++){float a=-Mathf.PI*.5f+(clockwise?-1f:1f)*Mathf.PI*i/n;Add(p,new Vector2(x+radius*Mathf.Cos(a),z+radius*Mathf.Sin(a)));} }
    private static Vector2 Tangent(int i)=>(points[Mathf.Min(points.Length-1,i+1)]-points[Mathf.Max(0,i-1)]).normalized;
    private static bool Find(float x,float z,out float clearance,out float height)
    {
        clearance=float.PositiveInfinity;height=0f;
        if(float.IsNaN(x)||float.IsNaN(z)||x<OriginX||x>OriginX+BX*Bucket||z<OriginZ||z>OriginZ+BZ*Bucket)return false;
        int[] b=nearBuckets[BucketZ(z)*BX+BucketX(x)];var q=new Vector2(x,z);float best=float.PositiveInfinity;
        foreach(int i in b)
        {
            Vector2 d=points[i+1]-points[i];float t=Mathf.Clamp01(Vector2.Dot(q-points[i],d)/d.sqrMagnitude);
            float d2=(q-(points[i]+t*d)).sqrMagnitude;
            if(d2>=best)continue;best=d2;height=Mathf.Lerp(elevation[i],elevation[i+1],t);
        }
        if(float.IsPositiveInfinity(best))return false;
        clearance=Mathf.Sqrt(best);return clearance<=NearRange;
    }
    /// <summary>Distance to road centerline; finite only within the protected corridor.</summary>
    public static float Distance(float x,float z){return Find(x,z,out float d,out _)?d:float.PositiveInfinity;}
    /// <summary>
    /// Exact 45 m road bed, then a continuous length-weighted field of nearby
    /// centerline segments. Per-segment weighting avoids endpoint jumps at
    /// equal distance from opposite ends of a hairpin. Legacy axes retain
    /// their original flat corridor away from the real road ports.
    /// </summary>
    public static float AdaptGround(float x,float z,float original)
    {
        if(float.IsNaN(x)||float.IsNaN(z)||x<OriginX||x>OriginX+BX*Bucket||z<OriginZ||z>OriginZ+BZ*Bucket)return original;
        // Use the small index for probes that must preserve the exact road bed.
        bool hasNear=Find(x,z,out float nearDistance,out float nearHeight);
        if(hasNear&&nearDistance<=FlatRange)return nearHeight-.20f;
        float axisDistance=Mathf.Min(Mathf.Abs(x-Mathf.Round(x/1000f)*1000f),Mathf.Abs(z-Mathf.Round(z/1000f)*1000f));
        // Here both the axis blend and road lock are exactly zero.
        if(axisDistance<=45f&&(!hasNear||nearDistance>=60f))return original;
        var q=new Vector2(x,z);int[] bin=buckets[BucketZ(z)*BX+BucketX(x)];
        float nearestSquared=float.PositiveInfinity,nearestHeight=0f,weights=0f,sum=0f;
        foreach(int i in bin)
        {
            // Segments outside this conservative box cannot influence a 300 m query.
            if(x<minX[i]||x>maxX[i]||z<minZ[i]||z>maxZ[i])continue;
            Vector2 delta=segmentDelta[i];float lenSquared=segmentLengthSquared[i];
            float t=Mathf.Clamp01(Vector2.Dot(q-points[i],delta)/lenSquared);
            float d2=(q-(points[i]+t*delta)).sqrMagnitude;float h=Mathf.Lerp(elevation[i],elevation[i+1],t);
            if(d2<nearestSquared){nearestSquared=d2;nearestHeight=h;}
            if(d2<QueryRange*QueryRange)
            {
                float w=Mathf.Clamp01((QueryRange-Mathf.Sqrt(d2))/(QueryRange-FlatRange));
                w=w*w*segmentLength[i];sum+=w*h;weights+=w;
            }
        }
        if(float.IsPositiveInfinity(nearestSquared))return original;
        float d=Mathf.Sqrt(nearestSquared);if(d>=QueryRange)return original;
        if(d<=FlatRange)return nearestHeight-.20f;
        float blendedHeight=weights>0f?sum/weights:nearestHeight;
        float neighbours=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(FlatRange,70f,d));
        float target=Mathf.Lerp(nearestHeight,blendedHeight,neighbours)-.20f;
        float coverage=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(160f,QueryRange,d));
        // A 20 m terrain cell touching the 14 m old road can use vertices
        // up to 27 m from its centre. Protect a 45 m band, not just the road
        // width, so interpolation cannot lift ground through its collider.
        float protectAxis=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(45f,110f,axisDistance));
        float roadLock=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(FlatRange,60f,d));
        return Mathf.Lerp(original,target,Mathf.Max(roadLock,coverage*protectAxis));
    }
#if UNITY_EDITOR
    // Frozen pre-optimization algorithm, retained only for bit-exact validation.
    public static float AdaptGroundReferenceForValidation(float x,float z,float original)
    {
        if(float.IsNaN(x)||float.IsNaN(z)||x<OriginX||x>OriginX+BX*Bucket||z<OriginZ||z>OriginZ+BZ*Bucket)return original;
        // Use the small index for probes that must preserve the exact road bed.
        if(Find(x,z,out float nearDistance,out float nearHeight)&&nearDistance<=FlatRange)return nearHeight-.20f;
        var q=new Vector2(x,z);int[] bin=buckets[BucketZ(z)*BX+BucketX(x)];
        float nearestSquared=float.PositiveInfinity,nearestHeight=0f,weights=0f,sum=0f;
        foreach(int i in bin)
        {
            Vector2 delta=points[i+1]-points[i];float lenSquared=delta.sqrMagnitude;
            float t=Mathf.Clamp01(Vector2.Dot(q-points[i],delta)/lenSquared);
            float d2=(q-(points[i]+t*delta)).sqrMagnitude;float h=Mathf.Lerp(elevation[i],elevation[i+1],t);
            if(d2<nearestSquared){nearestSquared=d2;nearestHeight=h;}
            if(d2<QueryRange*QueryRange)
            {
                float w=Mathf.Clamp01((QueryRange-Mathf.Sqrt(d2))/(QueryRange-FlatRange));
                w=w*w*Mathf.Sqrt(lenSquared);sum+=w*h;weights+=w;
            }
        }
        if(float.IsPositiveInfinity(nearestSquared))return original;
        float d=Mathf.Sqrt(nearestSquared);if(d>=QueryRange)return original;
        if(d<=FlatRange)return nearestHeight-.20f;
        float blendedHeight=weights>0f?sum/weights:nearestHeight;
        float neighbours=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(FlatRange,70f,d));
        float target=Mathf.Lerp(nearestHeight,blendedHeight,neighbours)-.20f;
        float coverage=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(160f,QueryRange,d));
        float axisDistance=Mathf.Min(Mathf.Abs(x-Mathf.Round(x/1000f)*1000f),Mathf.Abs(z-Mathf.Round(z/1000f)*1000f));
        // A 20 m terrain cell touching the 14 m old road can use vertices
        // up to 27 m from its centre. Protect a 45 m band, not just the road
        // width, so interpolation cannot lift ground through its collider.
        float protectAxis=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(45f,110f,axisDistance));
        float roadLock=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(FlatRange,60f,d));
        return Mathf.Lerp(original,target,Mathf.Max(roadLock,coverage*protectAxis));
    }
#endif
    public static bool LegacyPaintAtPort(float axis,float start,float end,bool vertical)
    {
        if(!vertical)return false;
        return (Mathf.Abs(axis-3000f)<.01f && start<3120f && end>3080f)||
               (Mathf.Abs(axis-4000f)<.01f && start<3800f && end>3760f);
    }
    private static float Turnout(float s)
    {
        float d=Mathf.Min(Mathf.Abs(s-1280f),Mathf.Abs(s-2980f));
        return 6f*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(25f,45f,d)));
    }
    private sealed class MeshBuilder
    {
        public readonly List<Vector3> V=new List<Vector3>();public readonly List<Vector2> UV=new List<Vector2>();public readonly List<int> T=new List<int>();
        public void Triangle(Vector3 a,Vector3 b,Vector3 c)
        {int n=V.Count;V.Add(a-new Vector3(3000,0,3000));V.Add(b-new Vector3(3000,0,3000));V.Add(c-new Vector3(3000,0,3000));UV.Add(new Vector2(a.x/3,a.z/3));UV.Add(new Vector2(b.x/3,b.z/3));UV.Add(new Vector2(c.x/3,c.z/3));T.Add(n);T.Add(n+1);T.Add(n+2);}
        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d){Triangle(a,b,c);Triangle(c,b,d);}
        public void ClippedQuad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            var p=new List<Vector3>{a,b,d,c};p=Clip(p,3007f,true);p=Clip(p,3993f,false);
            for(int i=1;i+1<p.Count;i++)
            {Vector3 x=p[i]-p[0],y=p[i+1]-p[0];if(Vector3.Cross(x,y).sqrMagnitude>.000001f)Triangle(p[0],p[i],p[i+1]);}
        }
        public void ProjectedPaint(Vector3 a,Vector3 b,Vector3 c,Vector3 d,
            Vector3 roadA,Vector3 roadB,Vector3 roadC,Vector3 roadD)
        {
            // The clipped road polygon is triangulated by ClippedQuad as a fan.
            // Project each painted part onto those same triangles, not onto a
            // narrower independently triangulated quad with a different plane.
            var road=new List<Vector3>{roadA,roadB,roadD,roadC};
            road=Clip(road,3007f,true);road=Clip(road,3993f,false);
            NeonRoadPaintProjection.Project(new[]{a,b,d,c},road,.003f,polygon=>
            {
                for(int i=1;i+1<polygon.Count;i++)
                    if(Vector3.Cross(polygon[i]-polygon[0],polygon[i+1]-polygon[0]).sqrMagnitude>.0000000001f)
                        Triangle(polygon[0],polygon[i],polygon[i+1]);
            });
        }
        private static List<Vector3> Clip(List<Vector3> input,float bound,bool minimum)
        {
            var outp=new List<Vector3>();if(input.Count==0)return outp;Vector3 a=input[input.Count-1];bool ia=minimum?a.x>=bound:a.x<=bound;
            foreach(Vector3 b in input){bool ib=minimum?b.x>=bound:b.x<=bound;if(ia!=ib){Vector3 q=Vector3.Lerp(a,b,(bound-a.x)/(b.x-a.x));q.x=bound;outp.Add(q);}if(ib)outp.Add(b);a=b;ia=ib;}return outp;
        }
        public Mesh Mesh(string name)
        {var m=new Mesh{name=name,indexFormat=V.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};m.SetVertices(V);m.SetUVs(0,UV);m.SetTriangles(T,0);m.RecalculateNormals();m.RecalculateBounds();return m;}
    }
    private static Vector3 Point(int i,float side,float up=0f)
    {Vector2 t=Tangent(i),r=new Vector2(t.y,-t.x);return new Vector3(points[i].x+r.x*side,BaseHeight+elevation[i]+up,points[i].y+r.y*side);}
    public static void BuildChunk(Transform parent,int x,int z,Material asphalt,Material marking)
    {
        if(x!=ChunkX||z!=ChunkZ)return;
        var surface=new MeshBuilder();var paint=new MeshBuilder();var rails=new MeshBuilder();
        for(int i=1;i<points.Length;i++)
        {
            Vector3 roadA=Point(i-1,-7),roadB=Point(i,-7),roadC=Point(i-1,7+Turnout(distance[i-1])),roadD=Point(i,7+Turnout(distance[i]));
            surface.ClippedQuad(roadA,roadB,roadC,roadD);
            float s=(distance[i-1]+distance[i])*.5f;
            if(s>35f&&s<Length-35f&&((int)(s/14f)%2)==0)
                paint.ProjectedPaint(Point(i-1,-.10f),Point(i,-.10f),Point(i-1,.10f),Point(i,.10f),roadA,roadB,roadC,roadD);
            if(s<45f||s>Length-45f)continue;
            foreach(float side in new[]{-1f,1f})
            {
                // Keep access to both lay-bys clear; the barriers sit entirely outside the driving surface.
                if(side>0f&&(Turnout(distance[i-1])>.01f||Turnout(distance[i])>.01f))continue;
                float w=side*8.0f;
                Vector3 a=Point(i-1,w,.35f),b=Point(i,w,.35f),c=Point(i-1,w,1.05f),d=Point(i,w,1.05f);
                rails.Quad(a,b,c,d);rails.Quad(b,a,d,c);
            }
        }
        asphalt=NeonRoadSurface.Shared;
        var root=new GameObject("Phase 5A3 Mountain Road");root.transform.SetParent(parent,false);
        var owner=root.AddComponent<NeonPhase5A3MountainMeshOwner>();
        try
        {
            owner.surface=surface.Mesh("Mountain road surface");owner.paint=paint.Mesh("Mountain markings");owner.rails=rails.Mesh("Mountain guardrails");
            Add(root.transform,"Mountain roadway",owner.surface,asphalt,true);
            if(marking!=null)Add(root.transform,"Mountain markings",owner.paint,marking,false);
            Add(root.transform,"Mountain guardrails",owner.rails,marking!=null?marking:asphalt,true);
            AddViewpoint(root.transform,1280f,"Aussichtspunkt West",marking!=null?marking:asphalt);
            AddViewpoint(root.transform,2980f,"Aussichtspunkt Ost",marking!=null?marking:asphalt);
        }
        catch{if(Application.isPlaying)UnityEngine.Object.Destroy(root);else UnityEngine.Object.DestroyImmediate(root);throw;}
    }
    private static void Add(Transform parent,string name,Mesh m,Material material,bool collider)
    {var o=new GameObject(name);o.transform.SetParent(parent,false);o.AddComponent<MeshFilter>().sharedMesh=m;o.AddComponent<MeshRenderer>().sharedMaterial=material;if(collider&&m.vertexCount>0)o.AddComponent<MeshCollider>().sharedMesh=m;}
    private static void AddViewpoint(Transform parent,float s,string name,Material material)
    {
        int i=Array.BinarySearch(distance,s);if(i<0)i=~i;i=Mathf.Clamp(i,0,points.Length-1);
        var sign=GameObject.CreatePrimitive(PrimitiveType.Cube);sign.name=name;sign.transform.SetParent(parent,false);
        Vector3 p=Point(i,15.5f,1f)-new Vector3(3000,0,3000);sign.transform.localPosition=p;sign.transform.localScale=new Vector3(.3f,2f,.3f);
        sign.GetComponent<MeshRenderer>().sharedMaterial=material;
        var panel=GameObject.CreatePrimitive(PrimitiveType.Cube);panel.name="Viewpoint sign";panel.transform.SetParent(sign.transform,false);panel.transform.localPosition=new Vector3(0,.65f,0);panel.transform.localScale=new Vector3(3f,.3f,.3f);panel.GetComponent<MeshRenderer>().sharedMaterial=material;
    }
}

[ExecuteAlways]
public sealed class NeonPhase5A3MountainMeshOwner:MonoBehaviour
{
    public Mesh surface,paint,rails;
    private void OnDestroy()
    {
        if(Application.isPlaying){if(surface!=null)Destroy(surface);if(paint!=null)Destroy(paint);if(rails!=null)Destroy(rails);}
        else{if(surface!=null)DestroyImmediate(surface);if(paint!=null)DestroyImmediate(paint);if(rails!=null)DestroyImmediate(rails);}
        surface=paint=rails=null;
    }
}
