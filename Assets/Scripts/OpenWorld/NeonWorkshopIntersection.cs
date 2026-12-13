using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One workshop crossing at (0, 100). Each neighbouring chunk builds its own
/// two corners, so unloading and rebuilding a chunk also owns all its details.
/// Existing carriageways keep their original mesh and collider. Only the new
/// outside quarter circles and sidewalk ring receive their own colliders.
/// </summary>
public static class NeonWorkshopIntersection
{
    private const float CrossingZ = 100f;
    private const float HalfRoad = 7f;
    private const float Radius = 6f;
    private const int Steps = 16;
    private const float PaintY = NeonOpenWorldRoads.RoadHeight + .003f;
    private static Material red, amber, green;

    public static void Generate(Transform roadRoot, int sideX, Material asphalt, Material paint)
    {
        if (roadRoot == null || asphalt == null || (sideX != -1 && sideX != 1)) return;
        Vector3 origin = roadRoot.position;
        var road = new Surface(origin); var walkway = new Surface(origin);
        var curbs = new Surface(origin); var stripes = new Surface(origin);
        var fixtures = new Surface(origin); var redLens = new Surface(origin);
        var amberLens = new Surface(origin); var greenLens = new Surface(origin);

        foreach (int sideZ in new[] { -1, 1 })
        {
            Vector3 inside = P(sideX, sideZ, 0f, 0f, NeonOpenWorldRoads.RoadHeight);
            for (int i = 0; i < Steps; i++)
            {
                float a = i * Mathf.PI * .5f / Steps;
                float b = (i + 1) * Mathf.PI * .5f / Steps;
                Vector3 edgeA = Arc(sideX, sideZ, Radius, a, NeonOpenWorldRoads.RoadHeight);
                Vector3 edgeB = Arc(sideX, sideZ, Radius, b, NeonOpenWorldRoads.RoadHeight);
                road.UpTriangle(inside, edgeA, edgeB);
                Vector3 walkA = Arc(sideX, sideZ, Radius, a, .09f);
                Vector3 walkB = Arc(sideX, sideZ, Radius, b, .09f);
                Vector3 innerA = Arc(sideX, sideZ, Radius - 2f, a, .09f);
                Vector3 innerB = Arc(sideX, sideZ, Radius - 2f, b, .09f);
                walkway.UpTriangle(walkA, walkB, innerB);
                walkway.UpTriangle(walkA, innerB, innerA);
                curbs.TwoSidedWall(edgeA, edgeB, .09f);
            }

            // Sidewalks join the curved corners and stay clear of the garage
            // and the perpendicular road. The paved segment is collidable.
            float x0 = sideX > 0 ? 7f : -9f, x1 = sideX > 0 ? 9f : -7f;
            float z0 = sideZ > 0 ? 113f : 75f, z1 = sideZ > 0 ? 175f : 87f;
            if (sideX > 0 && sideZ > 0)
            {
                // Leave the new eastward street completely open: the previous
                // continuous raised pavement otherwise obstructed its entrance.
                walkway.Quad(x0, z0, x1, 151f, .09f);
                walkway.Quad(x0, 159f, x1, z1, .09f);
                curbs.TwoSidedWall(new Vector3(7f, .025f, z0), new Vector3(7f, .025f, 151f), .09f);
                curbs.TwoSidedWall(new Vector3(7f, .025f, 159f), new Vector3(7f, .025f, z1), .09f);
            }
            else
            {
                walkway.Quad(x0, z0, x1, z1, .09f);
                curbs.TwoSidedWall(new Vector3(sideX * 7f, .025f, z0), new Vector3(sideX * 7f, .025f, z1), .09f);
            }
            x0 = sideX > 0 ? 13f : -75f; x1 = sideX > 0 ? 75f : -13f;
            z0 = CrossingZ + (sideZ > 0 ? 7f : -9f); z1 = CrossingZ + (sideZ > 0 ? 9f : -7f);
            walkway.Quad(x0, z0, x1, z1, .09f);
            curbs.TwoSidedWall(new Vector3(x0, .025f, CrossingZ + sideZ * 7f), new Vector3(x1, .025f, CrossingZ + sideZ * 7f), .09f);

            // Signal poles occupy the pedestrian corner, not a traffic lane.
            float px = sideX * 10f, pz = CrossingZ + sideZ * 10f;
            fixtures.Box(new Vector3(px, 2.15f, pz), new Vector3(.13f, 4.30f, .13f));
            fixtures.Box(new Vector3(px, 3.75f, pz - sideZ * .21f), new Vector3(.46f, 1.12f, .32f));
            fixtures.Box(new Vector3(px - sideX * .21f, 3.75f, pz), new Vector3(.32f, 1.12f, .46f));
            // Each direction has one colored face; these are static signals.
            AddLens(redLens, px, 4.10f, pz, sideX, sideZ);
            AddLens(amberLens, px, 3.75f, pz, sideX, sideZ);
            AddLens(greenLens, px, 3.40f, pz, sideX, sideZ);

            // Pedestrian crossings: 0.7 m stripes on a 1.4 m pitch, 3 m long.
            // This chunk contributes only its x half to each vertical crossing.
            for (float stripe = .7f; stripe < 6.8f; stripe += 1.4f)
            {
                float sx = sideX * stripe;
                stripes.Quad(sx - .35f, CrossingZ + sideZ * 10f - 1.5f,
                             sx + .35f, CrossingZ + sideZ * 10f + 1.5f, PaintY);
                float sz = CrossingZ + sideZ * stripe;
                stripes.Quad(sideX * 10f - 1.5f, sz - .35f,
                             sideX * 10f + 1.5f, sz + .35f, PaintY);
            }
        }

        if (sideX > 0)
        {
            // Chunk-owned walks run along the new street and its eastern link.
            // Their open ends leave the junction carriageways unobstructed.
            walkway.Quad(9.001f, 150f, 13f, 151f, .09f);
            walkway.Quad(11.12f, 149f, 13f, 150f, .09f);
            walkway.Quad(9f, 159f, 13f, 161f, .09f);
            walkway.Quad(13f, 149f, 93f, 151f, .09f);
            walkway.Quad(13f, 159f, 107f, 161f, .09f);
            walkway.Quad(91f, 113f, 93f, 149f, .09f);
            walkway.Quad(107f, 113f, 109f, 161f, .09f);
            curbs.TwoSidedWall(new Vector3(9.001f,.025f,151f), new Vector3(93f,.025f,151f), .09f);
            curbs.TwoSidedWall(new Vector3(9f,.025f,159f), new Vector3(107f,.025f,159f), .09f);
            curbs.TwoSidedWall(new Vector3(93f,.025f,113f), new Vector3(93f,.025f,151f), .09f);
            curbs.TwoSidedWall(new Vector3(107f,.025f,113f), new Vector3(107f,.025f,159f), .09f);
        }

        // Stop lines cover only the approach lanes (right-hand traffic).
        if (sideX > 0) stripes.Quad(.2f, 85.7f, 6.8f, 86.0f, PaintY);
        else stripes.Quad(-6.8f, 114.0f, -.2f, 114.3f, PaintY);
        if (sideX < 0) stripes.Quad(-14.3f, 93.2f, -14f, 99.8f, PaintY);
        else stripes.Quad(14f, 100.2f, 14.3f, 106.8f, PaintY);

        var pavement = GameObject.Find("Right sidewalk")?.GetComponent<Renderer>();
        var pole = GameObject.Find("Streetlight pole")?.GetComponent<Renderer>();
        Material paving = pavement != null ? pavement.sharedMaterial : asphalt;
        Material metal = pole != null ? pole.sharedMaterial : asphalt;
        Create(roadRoot, "Roads workshop rounded corners", road, asphalt, true);
        Create(roadRoot, "Workshop crossing sidewalks", walkway, paving, true);
        Create(roadRoot, "Workshop crossing curb faces", curbs, paving, true);
        if (paint != null) Create(roadRoot, "Workshop crossing lines", stripes, NeonRoadSurface.WhitePaint, false);
        Create(roadRoot, "Workshop crossing signals", fixtures, metal, false);
        Create(roadRoot, "Workshop signal red", redLens, Lens(ref red, new Color(.48f,.02f,.02f)), false);
        Create(roadRoot, "Workshop signal amber", amberLens, Lens(ref amber, new Color(.40f,.17f,.01f)), false);
        Create(roadRoot, "Workshop signal green", greenLens, Lens(ref green, new Color(.02f,.35f,.08f)), false);
    }

    // Same vertices and subdivision as the collidable rounded road corners.
    // They are generated independently of the chunks currently in memory.
    public static List<Vector2> GetMapRoadCornerTriangles()
    {
        var result = new List<Vector2>(2 * 2 * Steps * 3);
        foreach (int sideX in new[] { -1, 1 })
        foreach (int sideZ in new[] { -1, 1 })
        {
            Vector3 inside = P(sideX, sideZ, 0f, 0f, NeonOpenWorldRoads.RoadHeight);
            for (int i = 0; i < Steps; i++)
            {
                Vector3 a = Arc(sideX, sideZ, Radius, i * Mathf.PI * .5f / Steps, NeonOpenWorldRoads.RoadHeight);
                Vector3 b = Arc(sideX, sideZ, Radius, (i + 1) * Mathf.PI * .5f / Steps, NeonOpenWorldRoads.RoadHeight);
                result.Add(new Vector2(inside.x, inside.z));
                result.Add(new Vector2(a.x, a.z));
                result.Add(new Vector2(b.x, b.z));
            }
        }
        return result;
    }

    private static Vector3 P(int sx, int sz, float u, float v, float y) =>
        new Vector3(sx * (HalfRoad + u), y, CrossingZ + sz * (HalfRoad + v));
    private static Vector3 Arc(int sx, int sz, float r, float angle, float y) =>
        P(sx, sz, Radius - r * Mathf.Cos(angle), Radius - r * Mathf.Sin(angle), y);

    private static void AddLens(Surface batch, float x, float y, float z, int sx, int sz)
    {
        batch.Box(new Vector3(x, y, z - sz * .385f), new Vector3(.23f,.23f,.035f));
        batch.Box(new Vector3(x - sx * .385f, y, z), new Vector3(.035f,.23f,.23f));
    }
    private static Material Lens(ref Material value, Color color)
    {
        if (value != null) return value;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) return null;
        value = new Material(shader) { name = "Workshop crossing signal lens", color = color };
        return value;
    }
    private static void Create(Transform parent, string name, Surface surface, Material material, bool collidable)
    {
        if (material == null || surface.Count == 0) return;
        Mesh mesh = surface.Build(name);
        var obj = new GameObject(name); obj.transform.SetParent(parent, false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        if (collidable) obj.AddComponent<MeshCollider>().sharedMesh = mesh;
        obj.AddComponent<NeonRoadMeshLifetime>().surface = mesh;
    }

    private sealed class Surface
    {
        private readonly Vector3 origin;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> indices = new List<int>();
        public int Count => vertices.Count;
        public Surface(Vector3 origin) { this.origin = origin; }
        private int Add(Vector3 p) { int i=vertices.Count; vertices.Add(p-origin); uv.Add(new Vector2(p.x/3f,p.z/3f)); return i; }
        public void UpTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Vector3.Cross(b-a,c-a).y < 0f) { Vector3 t=b; b=c; c=t; }
            int i=Add(a); Add(b); Add(c); indices.Add(i); indices.Add(i+1); indices.Add(i+2);
        }
        public void Quad(float x0,float z0,float x1,float z1,float y)
        {
            UpTriangle(new Vector3(x0,y,z0),new Vector3(x0,y,z1),new Vector3(x1,y,z1));
            UpTriangle(new Vector3(x0,y,z0),new Vector3(x1,y,z1),new Vector3(x1,y,z0));
        }
        public void TwoSidedWall(Vector3 a,Vector3 b,float top)
        {
            // Wall height needs its own UV axis. Opposite faces also need
            // separate vertices, otherwise RecalculateNormals cancels them.
            Vector2 along=new Vector2(b.x-a.x,b.z-a.z).normalized;
            Vector3[] points={a,new Vector3(a.x,top,a.z),new Vector3(b.x,top,b.z),b};
            int i=vertices.Count;
            for(int side=0;side<2;side++)foreach(Vector3 p in points)
            {
                vertices.Add(p-origin);
                uv.Add(new Vector2(Vector2.Dot(new Vector2(p.x,p.z),along)/3f,p.y/3f));
            }
            indices.Add(i); indices.Add(i+1); indices.Add(i+2); indices.Add(i); indices.Add(i+2); indices.Add(i+3);
            indices.Add(i+6); indices.Add(i+5); indices.Add(i+4); indices.Add(i+7); indices.Add(i+6); indices.Add(i+4);
        }
        public void Box(Vector3 center,Vector3 size)
        {
            Vector3 h=size*.5f;
            Vector3[] p={new Vector3(-h.x,-h.y,-h.z),new Vector3(h.x,-h.y,-h.z),new Vector3(h.x,-h.y,h.z),new Vector3(-h.x,-h.y,h.z),new Vector3(-h.x,h.y,-h.z),new Vector3(h.x,h.y,-h.z),new Vector3(h.x,h.y,h.z),new Vector3(-h.x,h.y,h.z)};
            int[,] f={{0,3,2,1},{4,5,6,7},{0,1,5,4},{1,2,6,5},{2,3,7,6},{3,0,4,7}};
            for(int face=0;face<6;face++) { int i=vertices.Count; for(int j=0;j<4;j++) Add(center+p[f[face,j]]); indices.Add(i); indices.Add(i+2); indices.Add(i+1); indices.Add(i); indices.Add(i+3); indices.Add(i+2); }
        }
        public Mesh Build(string name)
        {
            var m=new Mesh {name=name,indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            m.SetVertices(vertices); m.SetUVs(0,uv); m.SetTriangles(indices,0); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds(); return m;
        }
    }
}
