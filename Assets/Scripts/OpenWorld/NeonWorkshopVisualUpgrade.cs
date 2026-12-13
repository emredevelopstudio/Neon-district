using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Small visual-only addition to the original workshop. No physics or V4 assets change.
public static class NeonWorkshopVisualUpgrade
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var roof=GameObject.Find("Garage roof"); var sign=GameObject.Find("Front sign accent");
        if (roof==null || sign==null) return;
        var roofRenderer=roof.GetComponent<Renderer>(); var signRenderer=sign.GetComponent<Renderer>();
        if (roofRenderer==null || signRenderer==null) return;
        var root=new GameObject("Workshop visual improvements");
        var metal=new BoxBatch(); var glow=new BoxBatch(); var steel=new BoxBatch();
        // Roof ventilation and raised trims, all above existing roof/colliders.
        metal.Box(new Vector3(-20f,5.73f,3.4f),new Vector3(3.0f,.7f,2.0f));
        metal.Box(new Vector3(-16f,5.62f,-3.4f),new Vector3(1.4f,.5f,1.1f));
        metal.Box(new Vector3(-17.75f,5.52f,2f),new Vector3(14.1f,.12f,18.45f));
        // Gutter, downpipes and a shallow projecting fascia give the open bay a
        // readable roof edge. Everything is visual-only and above the entrance.
        metal.Box(new Vector3(-10.40f,5.27f,2f),new Vector3(.65f,.16f,18.5f));
        foreach(float z in new[] {-6.95f,10.95f})
        {
            metal.Box(new Vector3(-10.55f,4.38f,z),new Vector3(.16f,1.55f,.16f));
            metal.Box(new Vector3(-10.65f,4.03f,z),new Vector3(.35f,.10f,.34f));
        }
        // Louvres and service access panels break up the large plain side walls.
        foreach(float z in new[] {-7.19f,11.19f})
        {
            metal.Box(new Vector3(-20.0f,3.15f,z),new Vector3(3.35f,1.25f,.08f));
            for(int i=0;i<6;i++)
                steel.Box(new Vector3(-20.0f,2.70f+i*.18f,z+(z<0?-.05f:.05f)),new Vector3(3.05f,.055f,.07f));
            metal.Box(new Vector3(-14.2f,2.15f,z),new Vector3(2.2f,3.2f,.08f));
            steel.Box(new Vector3(-14.2f,2.15f,z+(z<0?-.05f:.05f)),new Vector3(2.0f,2.98f,.05f));
            metal.Box(new Vector3(-13.45f,2.1f,z+(z<0?-.085f:.085f)),new Vector3(.07f,.32f,.04f));
        }
        // Roof plant equipment has visible grilles rather than featureless boxes.
        for(int i=0;i<8;i++)
            steel.Box(new Vector3(-21.3f+i*.36f,6.10f,2.37f),new Vector3(.18f,.04f,.8f));
        metal.Box(new Vector3(-20f,6.10f,3.4f),new Vector3(3.05f,.08f,2.05f));
        // Wall-mounted rails inside the bay leave the vehicle and floor clear.
        foreach(float x in new[] {-21f,-18f,-15f})
        {
            metal.Box(new Vector3(x,3.55f,-6.77f),new Vector3(2.5f,.14f,.12f));
            steel.Box(new Vector3(x,3.40f,-6.71f),new Vector3(2.3f,.08f,.08f));
        }
        // Fine illuminated frame stays outside the existing lettering.
        glow.Box(new Vector3(-10.49f,5.15f,2f),new Vector3(.06f,.07f,8.7f));
        glow.Box(new Vector3(-10.49f,4.34f,2f),new Vector3(.06f,.07f,8.7f));
        glow.Box(new Vector3(-10.49f,4.75f,-2.36f),new Vector3(.06f,.82f,.07f));
        glow.Box(new Vector3(-10.49f,4.75f,6.36f),new Vector3(.06f,.82f,.07f));
        Add(root.transform,"Workshop roof details",metal.Build("Workshop rooftop trim"),roofRenderer.sharedMaterial,false);
        var cabinet=GameObject.Find("Cabinet door");
        var cabinetRenderer=cabinet!=null ? cabinet.GetComponent<Renderer>() : null;
        Add(root.transform,"Workshop steel details",steel.Build("Workshop steel trim"),cabinetRenderer!=null ? cabinetRenderer.sharedMaterial : roofRenderer.sharedMaterial,false);
        Add(root.transform,"Workshop sign glow",glow.Build("Workshop sign glow"),signRenderer.sharedMaterial,true);
        root.transform.position+=NeonExactPoiLayout.HomeOffset;
    }
    private static void Add(Transform parent,string name,Mesh mesh,Material material,bool emissive)
    {
        var go=new GameObject(name); go.transform.SetParent(parent,false); go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=go.AddComponent<MeshRenderer>(); renderer.sharedMaterial=material; renderer.shadowCastingMode=ShadowCastingMode.Off;
        go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
        if(emissive) NeonCityLighting.RegisterEmissive(renderer,new Color(.25f,.30f,.13f),new Color(.28f,.75f,.18f));
    }
    private sealed class BoxBatch
    {
        readonly List<Vector3> vertices=new List<Vector3>(); readonly List<int> triangles=new List<int>();
        public void Box(Vector3 center,Vector3 size)
        {
            Vector3 h=size*.5f; Vector3[] p={new Vector3(-h.x,-h.y,-h.z),new Vector3(h.x,-h.y,-h.z),new Vector3(h.x,-h.y,h.z),new Vector3(-h.x,-h.y,h.z),new Vector3(-h.x,h.y,-h.z),new Vector3(h.x,h.y,-h.z),new Vector3(h.x,h.y,h.z),new Vector3(-h.x,h.y,h.z)};
            int[,] faces={{0,3,2,1},{4,5,6,7},{0,1,5,4},{1,2,6,5},{2,3,7,6},{3,0,4,7}};
            for(int f=0;f<6;f++){int i=vertices.Count; for(int n=0;n<4;n++)vertices.Add(center+p[faces[f,n]]); triangles.Add(i);triangles.Add(i+2);triangles.Add(i+1); triangles.Add(i);triangles.Add(i+3);triangles.Add(i+2);}
        }
        public Mesh Build(string name){var m=new Mesh{name=name};m.SetVertices(vertices);m.SetTriangles(triangles,0);m.RecalculateNormals();m.RecalculateBounds();return m;}
    }
}
