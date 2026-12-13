using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The authored 6.00,2.00 map junction, built as an actual replacement of the
// four-way ground-road crossing. No old asphalt runs through the island.
public static class NeonMasterPlanRoundabouts
{
    public const float Radius = 26f, Width = 8f, PortRadius = 36f;
    public static readonly Vector3 Center = new Vector3(4000f, NeonOpenWorldRoads.RoadHeight, -2000f);
    public static bool Enabled => !NeonMapRebuildMode.Enabled && NeonWorldExpansionPlan.MasterPlanRoadsEnabled &&
        (!NeonExactRoadWorld.Enabled || NeonExactBuildingLayout.IsReadingOriginalStock);
    public static readonly IReadOnlyList<Rect> AsphaltExclusions = new[]
    {
        new Rect(Center.x - PortRadius, Center.z - PortRadius, PortRadius * 2f, PortRadius * 2f)
    };
    public static readonly IReadOnlyList<Vector3> NodeCuts = new[]
    {
        Center + Vector3.right * PortRadius, Center + Vector3.forward * PortRadius,
        Center - Vector3.right * PortRadius, Center - Vector3.forward * PortRadius
    };
    public static Vector3 Point(float angleRadians) => Center + new Vector3(Mathf.Cos(angleRadians), 0f, Mathf.Sin(angleRadians)) * Radius;
    public static bool Reserves(float x, float z, float margin = 0f) => Enabled &&
        Mathf.Abs(x - Center.x) <= PortRadius + margin && Mathf.Abs(z - Center.z) <= PortRadius + margin;

    // One star-shaped outer boundary is the exact union of the 30 m outer
    // circle and four 14 m approach strips. The shared inner boundary stays
    // at 22 m: radial tessellation creates neither overlapping asphalt nor
    // coplanar ring/spoke colliders. Extra rays land exactly on all corners.
    static readonly float[] Angles = MakeAngles();
    static float[] MakeAngles()
    {
        var values = new List<float>();
        for (int i = 0; i < 180; i++) values.Add(i * Mathf.PI / 90f);
        float corner = Mathf.Atan2(7f, PortRadius), mouth = Mathf.Asin(7f / (Radius + Width * .5f));
        for (int arm = 0; arm < 4; arm++)
            foreach (float delta in new[] { -mouth, -corner, 0f, corner, mouth })
                values.Add(Mathf.Repeat(arm * Mathf.PI * .5f + delta, Mathf.PI * 2f));
        values.Sort();
        var unique = new List<float>();
        foreach (float value in values)
            if (unique.Count == 0 || value - unique[unique.Count - 1] > .00001f) unique.Add(value);
        return unique.ToArray();
    }
    static float OuterRadius(float angle)
    {
        float along = Mathf.Max(Mathf.Abs(Mathf.Cos(angle)), Mathf.Abs(Mathf.Sin(angle)));
        float across = Mathf.Min(Mathf.Abs(Mathf.Cos(angle)), Mathf.Abs(Mathf.Sin(angle)));
        return Mathf.Max(Radius + Width * .5f, Mathf.Min(PortRadius / along, across > .00001f ? 7f / across : PortRadius));
    }
    static Vector3 At(float angle, float radius, float lift = 0f) =>
        Center + new Vector3(Mathf.Cos(angle) * radius, lift, Mathf.Sin(angle) * radius);
    static void Asphalt(System.Action<Vector3, Vector3, Vector3> triangle)
    {
        for (int i = 0; i < Angles.Length; i++)
        {
            float a = Angles[i], b = Angles[(i + 1) % Angles.Length];
            Vector3 p = At(a, Radius - Width * .5f), q = At(b, Radius - Width * .5f);
            Vector3 r = At(b, OuterRadius(b)), s = At(a, OuterRadius(a));
            triangle(p, q, r); triangle(p, r, s);
        }
    }
    public static void AppendMapTriangles(List<Vector2> triangles)
    {
        if (!Enabled) return;
        Asphalt((a,b,c) => { triangles.Add(new Vector2(a.x,a.z)); triangles.Add(new Vector2(b.x,b.z)); triangles.Add(new Vector2(c.x,c.z)); });
    }

    // Each of the four touched kilometre chunks owns only its clipped piece.
    // Loading an adjacent chunk never depends on the centre's owner chunk.
    public static void BuildChunk(Transform parent, int x, int z)
    {
        if (!Enabled) return;
        float x0 = -5000f + x * 1000f, z0 = -5000f + z * 1000f;
        if (x0 > Center.x + 39f || x0 + 1000f < Center.x - 39f || z0 > Center.z + 39f || z0 + 1000f < Center.z - 39f) return;
        var root = new GameObject("Master plan Suzuka roundabout");
        root.transform.SetParent(parent, false); root.transform.position = Center;
        var asphalt = new Batch(x0,z0); var curb = new Batch(x0,z0); var island = new Batch(x0,z0);
        var paving = new Batch(x0,z0); var paint = new Batch(x0,z0);
        Asphalt(asphalt.Triangle);
        const float inner = Radius - Width * .5f;
        for (int i = 0; i < Angles.Length; i++)
        {
            float a = Angles[i], b = Angles[(i + 1) % Angles.Length];
            island.Triangle(Center + Vector3.up * .10f, At(b,inner-.55f,.10f), At(a,inner-.55f,.10f));
            curb.Quad(At(a,inner-.55f,.12f),At(b,inner-.55f,.12f),At(b,inner,.12f),At(a,inner,.12f));
            curb.Quad(At(b,inner),At(a,inner),At(a,inner,.12f),At(b,inner,.12f));
            float deltaA = Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, Mathf.Round(a / (Mathf.PI * .5f)) * 90f));
            float deltaB = Mathf.Abs(Mathf.DeltaAngle(b * Mathf.Rad2Deg, Mathf.Round(b / (Mathf.PI * .5f)) * 90f));
            if (Mathf.Min(deltaA,deltaB) > 16f)
            {
                curb.Quad(At(a,30f,.10f),At(b,30f,.10f),At(b,30.25f,.10f),At(a,30.25f,.10f));
                paving.Quad(At(a,30.25f,.10f),At(b,30.25f,.10f),At(b,32f,.10f),At(a,32f,.10f));
            }
            // Solid inner edge keeps the circulating lane clear of the island.
            paint.Quad(At(a,22.4f,.004f),At(b,22.4f,.004f),At(b,22.52f,.004f),At(a,22.52f,.004f));
        }
        for (int arm = 0; arm < 4; arm++)
        {
            float angle = arm * Mathf.PI * .5f;
            Vector3 outward = new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
            // Right-hand inbound lane: right of the inward travel direction.
            Vector3 right = new Vector3(-outward.z,0f,outward.x);
            for (int mark = 0; mark < 4; mark++)
            {
                Vector3 basePoint = Center + outward * 34.5f + right * (1.45f + mark * 1.25f) + Vector3.up * .005f;
                paint.Triangle(basePoint-right*.45f,basePoint+right*.45f,basePoint-outward*1.4f);
            }
            // A short centre divider ends before the circulating carriageway.
            Vector3 a = Center + outward * 34.7f + Vector3.up * .005f, b = Center + outward * PortRadius + Vector3.up * .005f;
            paint.Quad(a-right*.06f,b-right*.06f,b+right*.06f,a+right*.06f);
        }
        asphalt.Finish(root.transform,"Master plan roundabout asphalt",NeonRoadSurface.Shared,true,true);
        curb.Finish(root.transform,"Roundabout raised granite kerbs",NeonCity50Materials.Get("Granite"),true,false);
        island.Finish(root.transform,"Roundabout central island",NeonLandscapeSurface.Ground,true,false);
        paving.Finish(root.transform,"Roundabout outer footways",NeonLandscapeSurface.Paving,true,false);
        paint.Finish(root.transform,"Roundabout yield and edge markings",NeonRoadSurface.WhitePaint,false,false);
    }
    sealed class Batch
    {
        readonly float x0,z0;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<int> triangles = new List<int>();
        readonly List<Vector2> uv = new List<Vector2>();
        public Batch(float x,float z) { x0=x;z0=z; }
        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d) { Triangle(a,b,c);Triangle(a,c,d); }
        public void Triangle(Vector3 a,Vector3 b,Vector3 c)
        {
            var polygon = new List<Vector3>{a,b,c};
            polygon=Clip(polygon,0,x0,true);polygon=Clip(polygon,0,x0+1000f,false);
            polygon=Clip(polygon,2,z0,true);polygon=Clip(polygon,2,z0+1000f,false);
            for(int i=1;i+1<polygon.Count;i++)
            {
                Vector3 p=polygon[0],q=polygon[i],r=polygon[i+1];
                if(Vector3.Cross(q-p,r-p).sqrMagnitude<.00000001f)continue;
                int index=vertices.Count;
                foreach(var value in new[]{p,q,r}) { vertices.Add(value-Center);uv.Add(new Vector2(value.x/3f,value.z/3f)); }
                bool flip=Vector3.Cross(q-p,r-p).y<-.000001f;
                triangles.Add(index);triangles.Add(index+(flip?2:1));triangles.Add(index+(flip?1:2));
            }
        }
        static List<Vector3> Clip(List<Vector3> input,int axis,float bound,bool minimum)
        {
            var output=new List<Vector3>();if(input.Count==0)return output;
            Vector3 a=input[input.Count-1];float da=minimum?a[axis]-bound:bound-a[axis];
            foreach(var b in input)
            {
                float db=minimum?b[axis]-bound:bound-b[axis];
                if((da>=0)!=(db>=0))output.Add(Vector3.Lerp(a,b,da/(da-db)));
                if(db>=0)output.Add(b);a=b;da=db;
            }
            return output;
        }
        public void Finish(Transform root,string name,Material material,bool collision,bool publicRoad)
        {
            if(vertices.Count==0)return;
            var mesh=new Mesh{name=name,indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            var go=new GameObject(name);go.transform.SetParent(root,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;
            go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
            if(collision) { go.AddComponent<MeshCollider>().sharedMesh=mesh;if(publicRoad)go.AddComponent<NeonExpansionSurface>().PublicRoad=true; }
        }
    }
}
