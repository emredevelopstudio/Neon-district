using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Small workshop-side court. Visual only: the existing terrain and its collision
// continue to provide the ground. The entrance and both road corridors stay clear.
public static class NeonWorkshopGroundDetails
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var streamer = Object.FindFirstObjectByType<NeonWorldStreamer>();
        var ground = GameObject.Find("Ground");
        var driveway = GameObject.Find("Garage driveway");
        var renderer = ground != null ? ground.GetComponent<Renderer>() : null;
        var paving = driveway != null ? driveway.GetComponent<Renderer>() : null;
        if (streamer == null || streamer.roadMaterial == null || streamer.markingMaterial == null ||
            streamer.treeFoliageMaterial == null || renderer == null || paving == null) return;

        // The authored original ground sits above the streamed terrain near the
        // garage. Sample both surfaces so the court is above either one.
        float y = Mathf.Max(renderer.bounds.max.y, OpenWorldLandscape.GroundHeight(-35f, 16f)) + .012f;
        var root = new GameObject("Workshop side court - visual only");
        if(NeonNeighbourhoodDetail.Enabled)
        {
            BuildFinishedCourt(root.transform,y);
            root.transform.position+=NeonExactPoiLayout.HomeOffset;
            return;
        }
        var court = new MeshParts(); var walk = new MeshParts(); var paint = new MeshParts(); var hedge = new MeshParts();
        // West of the garage. Original building back face is at x=-24.5; the
        // original driveway and the x=0 / z=0 road approaches are untouched.
        court.Quad(-46f, -26f, -22f, 28f, y, 3f);
        // South side service walkway stays outside the wall and opening.
        walk.Quad(-26f, -12f, -21f, -8.3f, y + .004f, 2f);
        // Parking bays are deliberately arranged in two small groups, leaving
        // a wide manoeuvring strip down the middle of the private court.
        for (int i = 0; i <= 3; i++)
        {
            float z = -18f + i * 2.7f;
            paint.Quad(-44.5f, -39f, z, z + .10f, y + .012f, 1f);
            z = 15f + i * 2.7f;
            paint.Quad(-44.5f, -39f, z, z + .10f, y + .012f, 1f);
        }
        // Low clipped planting along the back edge, away from the roads.
        for (int i = 0; i < 8; i++)
        {
            float z = -19f + i * 6.5f;
            if (z > -8f && z < 22f) continue; // Garage and attached living room occupy this space.
            hedge.Box(new Vector3(-45.2f, y + .42f, z), new Vector3(.9f, .84f, 2.0f));
        }
        Add(root.transform, "Workshop court asphalt", court.Build("Workshop court asphalt"), streamer.roadMaterial);
        Add(root.transform, "Workshop side path", walk.Build("Workshop side path"), NeonLandscapeSurface.Paving != null ? NeonLandscapeSurface.Paving : streamer.cityConcreteMaterial);
        Add(root.transform, "Workshop parking markings", paint.Build("Workshop parking markings"), streamer.markingMaterial);
        Add(root.transform, "Workshop court planting", hedge.Build("Workshop court planting"), streamer.treeFoliageMaterial);
        root.transform.position+=NeonExactPoiLayout.HomeOffset;
    }

    private static void BuildFinishedCourt(Transform root,float height)
    {
        root.name="Villa serviced garden court";
        var asphalt=new NeonPilotBatch(root,"Villa court shared main-road asphalt",NeonRoadSurface.Shared);
        var granite=new NeonPilotBatch(root,"Villa court limestone planters",NeonCity40.Material("StoneWarm"));
        var soil=new NeonPilotBatch(root,"Villa court planted soil",NeonCity40.Material("Soil"));
        var paint=new NeonPilotBatch(root,"Villa court visitor bays",NeonRoadSurface.WhitePaint);
        // Existing house: garage z=-14..18, residential wing z=-10..14.
        // Keep both courts outside those real walls, with 7m/8m access aisles.
        asphalt.Horizontal(-46,-22,-10,-15,height);
        asphalt.Horizontal(-46,20,-10,28,height);
        foreach(float z in new[]{-21.3f,-18.6f,-15.9f,20.4f,23.1f,25.8f})
            paint.Horizontal(-43.8f,z,-38.5f,z+.09f,height+.006f);
        foreach(float z in new[]{-19f,-12.5f,26.5f})
        {
            float x=-45.2f;
            granite.Box(new Vector3(x,height+.13f,z),new Vector3(1.05f,.26f,2.25f));
            soil.Horizontal(x-.43f,z-.99f,x+.43f,z+.99f,height+.267f);
            NeonCity50UrbanLots.Hedge(root,new Vector2(x,z-.88f),new Vector2(x,z+.88f),height+.275f,.75f,Mathf.RoundToInt(z*31f)+1703);
        }
        var surface=asphalt.Finish(false);
        if(surface!=null)surface.gameObject.AddComponent<MeshCollider>().sharedMesh=surface.GetComponent<MeshFilter>().sharedMesh;
        granite.Finish();soil.Finish(false);paint.Finish(false);
    }

    private static void Add(Transform parent, string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var meshRenderer = go.AddComponent<MeshRenderer>(); meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        go.AddComponent<OpenWorldGeneratedMesh>().mesh = mesh;
    }

    private sealed class MeshParts
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> indices = new List<int>();
        public void Quad(float x0, float x1, float z0, float z1, float y, float tile)
        {
            int i = vertices.Count;
            vertices.Add(new Vector3(x0,y,z0)); vertices.Add(new Vector3(x0,y,z1));
            vertices.Add(new Vector3(x1,y,z1)); vertices.Add(new Vector3(x1,y,z0));
            uv.Add(new Vector2(x0/tile,z0/tile)); uv.Add(new Vector2(x0/tile,z1/tile));
            uv.Add(new Vector2(x1/tile,z1/tile)); uv.Add(new Vector2(x1/tile,z0/tile));
            indices.Add(i); indices.Add(i+1); indices.Add(i+2); indices.Add(i); indices.Add(i+2); indices.Add(i+3);
        }
        public void Box(Vector3 center, Vector3 size)
        {
            float x0=center.x-size.x*.5f,x1=center.x+size.x*.5f,z0=center.z-size.z*.5f,z1=center.z+size.z*.5f;
            Quad(x0,x1,z0,z1,center.y+size.y*.5f,1f);
            Face(new Vector3(x0,center.y-size.y*.5f,z0),new Vector3(x0,center.y+size.y*.5f,z0),new Vector3(x1,center.y+size.y*.5f,z0),new Vector3(x1,center.y-size.y*.5f,z0));
            Face(new Vector3(x1,center.y-size.y*.5f,z1),new Vector3(x1,center.y+size.y*.5f,z1),new Vector3(x0,center.y+size.y*.5f,z1),new Vector3(x0,center.y-size.y*.5f,z1));
            Face(new Vector3(x0,center.y-size.y*.5f,z1),new Vector3(x0,center.y+size.y*.5f,z1),new Vector3(x0,center.y+size.y*.5f,z0),new Vector3(x0,center.y-size.y*.5f,z0));
            Face(new Vector3(x1,center.y-size.y*.5f,z0),new Vector3(x1,center.y+size.y*.5f,z0),new Vector3(x1,center.y+size.y*.5f,z1),new Vector3(x1,center.y-size.y*.5f,z1));
        }
        private void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i=vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            uv.Add(Vector2.zero); uv.Add(Vector2.up); uv.Add(Vector2.one); uv.Add(Vector2.right);
            indices.Add(i); indices.Add(i+1); indices.Add(i+2); indices.Add(i); indices.Add(i+2); indices.Add(i+3);
        }
        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name }; mesh.SetVertices(vertices); mesh.SetUVs(0,uv); mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
        }
    }
}
