using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// A compact foreground treatment for the workshop block. New sidewalk and
// parking surfaces have colliders; existing road and pavement stay untouched.
public static class NeonPhase4GroundUpgrade
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        if (GameObject.Find("Phase 4 workshop block surfaces") != null) return;
        var streamer = Object.FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || streamer.roadMaterial == null || streamer.cityConcreteMaterial == null || streamer.markingMaterial == null) return;
        var root = new GameObject("Phase 4 workshop block surfaces");
        var pavement = new Surface(); var parking = new Surface(); var paint = new Surface();

        // A one-metre PBR-concrete frontage sits between the existing sidewalk
        // and the three new facade planes. Their physical box colliders stay intact.
        pavement.Quad(10.02f, 13.4f, 10.58f, 70f, .077f, 2f);
        // Short section joins the original sidewalk ending at z=70 to the new
        // intersection sidewalk at z=75. The latter is x=7..9, not overlapped.
        pavement.Quad(9.02f, 70f, 10.58f, 87f, .077f, 2f);

        // A modest paved forecourt beside the northern end of the shop row.
        // Keep a deliberately shaped planted bed at x=24..28,z=78..83.
        pavement.Quad(10.6f,70f,24f,86f,.076f,2f);
        pavement.Quad(28f,70f,30f,86f,.076f,2f);
        pavement.Quad(24f,70f,28f,78f,.076f,2f);
        pavement.Quad(24f,83f,28f,86f,.076f,2f);

        // A small asphalt car park uses a grass area west of the street. It is
        // set back from the existing trees and from the workshop's own court.
        // The connection lies in the z=70..75 gap between old and new sidewalks.
        parking.Quad(-36f,29f,-20f,82f,.012f,4f);
        parking.Quad(-20f,70.1f,-10.02f,74.8f,.012f,4f);
        parking.Quad(-10.02f,70.1f,-7.01f,74.8f,.012f,4f);
        // Mark eight ordinary perpendicular parking bays. No bollards or other
        // new objects are placed in the manoeuvring or road surface.
        for (int i = 0; i <= 8; i++)
        {
            float z = 36f + i * 2.7f;
            paint.Quad(-35.5f,z,-30.5f,z+.10f,.022f,1f);
        }
        paint.Quad(-35.5f,36f,-35.40f,57.7f,.022f,1f);

        Add(root.transform,"Workshop block pavement",pavement.Build("Workshop block PBR pavement"),streamer.cityConcreteMaterial,true);
        Add(root.transform,"Workshop block parking surface",parking.Build("Workshop block parking"),streamer.roadMaterial,true);
        Add(root.transform,"Workshop block parking markings",paint.Build("Workshop block parking paint"),streamer.markingMaterial,false);
        AddShrub(root.transform, new Vector3(25.1f,0f,79.3f), 1);
        AddShrub(root.transform, new Vector3(27.0f,0f,81.4f), 2);
    }

    // Reuse the existing, attributed Poly Haven shrub_02 instances, so mesh
    // and material references are shared and no extra download is needed.
    private static void AddShrub(Transform parent, Vector3 target, int variant)
    {
        var original = GameObject.Find("Realistic planter shrub " + variant);
        if (original == null) return;
        var shrub = Object.Instantiate(original, parent, false);
        shrub.name = "Workshop block shrub " + variant;
        shrub.transform.localScale = original.transform.lossyScale;
        shrub.transform.position = target;
        foreach (var c in shrub.GetComponentsInChildren<Collider>(true)) { c.enabled=false; Object.Destroy(c); }
        var renderers = shrub.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) { Object.Destroy(shrub); return; }
        Bounds bounds = renderers[0].bounds;
        for (int i=1; i<renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        shrub.transform.position += new Vector3(target.x-bounds.center.x, .02f-bounds.min.y, target.z-bounds.center.z);
    }

    private static void Add(Transform parent, string name, Mesh mesh, Material material, bool collidable)
    {
        var obj = new GameObject(name); obj.transform.SetParent(parent, false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        if (collidable) obj.AddComponent<MeshCollider>().sharedMesh = mesh;
        obj.AddComponent<OpenWorldGeneratedMesh>().mesh = mesh;
    }

    private sealed class Surface
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> indices = new List<int>();
        public void Quad(float x0,float z0,float x1,float z1,float y,float scale)
        {
            int start=vertices.Count;
            vertices.Add(new Vector3(x0,y,z0)); vertices.Add(new Vector3(x0,y,z1));
            vertices.Add(new Vector3(x1,y,z1)); vertices.Add(new Vector3(x1,y,z0));
            uvs.Add(new Vector2(x0/scale,z0/scale)); uvs.Add(new Vector2(x0/scale,z1/scale));
            uvs.Add(new Vector2(x1/scale,z1/scale)); uvs.Add(new Vector2(x1/scale,z0/scale));
            indices.Add(start); indices.Add(start+1); indices.Add(start+2);
            indices.Add(start); indices.Add(start+2); indices.Add(start+3);
        }
        public Mesh Build(string name)
        {
            var mesh=new Mesh { name=name, indexFormat=IndexFormat.UInt16 };
            mesh.SetVertices(vertices); mesh.SetUVs(0,uvs); mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
