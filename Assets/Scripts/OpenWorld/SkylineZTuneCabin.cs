using System;
using System.Collections.Generic;
using UnityEngine;

// Fit the user's earlier, more detailed Z-Tune cabin to the current R34 body.
public sealed class SkylineZTuneCabin : MonoBehaviour
{
    GameObject donor;
    Mesh cutMesh;
    Renderer previousCabin;
    Renderer previousWheel;
    Transform steering;
    PrototypeCarController controller;
    Material wheelMaterial, emblemMaterial;
    Texture2D emblemTexture;
    Mesh emblemMesh;
    public bool Ready { get; private set; }
    static int Root(int[] parent,int i){while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}return i;}
    static void Union(int[] parent,int a,int b){a=Root(parent,a);b=Root(parent,b);if(a!=b)parent[b]=a;}

    public void Configure(PrototypeCarController car)
    {
        var source = Resources.Load<GameObject>("GarageVehicles/nissan_skyline_r34_ztune");
        if (source == null || car == null) return;
        donor = VillaVehicleSelection.CreateModel(source, -.7f, "R34 Z-Tune detailed cabin", "nissan_skyline_rb26");
        if (donor == null) return;
        donor.transform.SetParent(transform, false);
        MeshRenderer interior = null;
        foreach (var r in donor.GetComponentsInChildren<Renderer>(true))
        {
            bool wanted = r.name.StartsWith("r3n:Interior_Geo_", StringComparison.OrdinalIgnoreCase);
            r.enabled = wanted;
            if (wanted && r is MeshRenderer meshRenderer) interior = meshRenderer;
        }
        var f = interior != null ? interior.GetComponent<MeshFilter>() : null;
        if (f == null || f.sharedMesh == null || !f.sharedMesh.isReadable)
        { Debug.LogWarning("Detailed R34 cabin could not be isolated"); Destroy(donor); donor = null; return; }

        // The supplied Z-Tune donor has an aftermarket MOMO wheel merged into
        // the cabin. Keep the current car's separate, animated GT-R wheel.
        var sourceMesh = f.sharedMesh;
        var vertices = sourceMesh.vertices;
        var toCar = transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
        var points=new Vector3[vertices.Length];var parent=new int[vertices.Length];var weld=new Dictionary<Vector3Int,int>();
        for(int i=0;i<vertices.Length;i++)
        {
            parent[i]=i;points[i]=toCar.MultiplyPoint3x4(vertices[i]);var p=points[i];
            var key=new Vector3Int(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));
            if(weld.TryGetValue(key,out int other))Union(parent,i,other);else weld.Add(key,i);
        }
        var submeshTriangles=new int[sourceMesh.subMeshCount][];
        for(int s=0;s<sourceMesh.subMeshCount;s++)
        {
            submeshTriangles[s]=sourceMesh.GetTriangles(s);var indices=submeshTriangles[s];
            for(int i=0;i+2<indices.Length;i+=3){Union(parent,indices[i],indices[i+1]);Union(parent,indices[i],indices[i+2]);}
        }
        var bounds=new Dictionary<int,Bounds>();
        foreach(var indices in submeshTriangles)foreach(int i in indices)
        {
            int key=Root(parent,i);if(bounds.TryGetValue(key,out var b)){b.Encapsulate(points[i]);bounds[key]=b;}else bounds[key]=new Bounds(points[i],Vector3.zero);
        }
        var wheelParts=new HashSet<int>();
        foreach(var item in bounds)
        {
            var b=item.Value;
            if(b.min.x>.08f&&b.max.x<.62f&&b.min.y>-.16f&&b.max.y<.35f&&b.min.z>.14f&&b.max.z<.48f)wheelParts.Add(item.Key);
        }
        if(wheelParts.Count==0){Debug.LogWarning("R34 donor wheel could not be separated");Destroy(donor);donor=null;return;}
        cutMesh = Instantiate(sourceMesh);
        cutMesh.name = "R34 Z-Tune cabin without aftermarket wheel";
        for (int s = 0; s < sourceMesh.subMeshCount; s++)
        {
            var indices = submeshTriangles[s];
            var keep = new List<int>(indices.Length);
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                bool isAftermarketWheel = wheelParts.Contains(Root(parent,indices[i]));
                if (!isAftermarketWheel) { keep.Add(indices[i]); keep.Add(indices[i + 1]); keep.Add(indices[i + 2]); }
            }
            cutMesh.SetTriangles(keep, s, false);
        }
        cutMesh.RecalculateBounds();
        f.sharedMesh = cutMesh;
        foreach (var r in GetComponentsInChildren<Renderer>(true))
            if (r.name == "Object_12" && r.transform.IsChildOf(transform)) { previousCabin = r; break; }
        if (previousCabin == null) { Debug.LogWarning("R34 original cabin not found"); Destroy(donor); donor = null; return; }
        var wheel = Resources.Load<GameObject>("SkylineZTuneCockpit/OriginalGT-RWheel");
        if (wheel == null) { Debug.LogWarning("Original R34 GT-R wheel unavailable"); Destroy(donor); donor = null; return; }
        foreach (var r in GetComponentsInChildren<Renderer>(true)) if (r.name == "Object_23") { previousWheel = r; break; }
        if (previousWheel == null) { Debug.LogWarning("Current R34 steering wheel unavailable"); Destroy(donor); donor = null; return; }
        previousCabin.enabled = false;
        previousWheel.enabled = false;
        var pivot = new GameObject("Original GT-R steering pivot");
        pivot.transform.SetParent(transform, false);
        pivot.transform.localPosition = new Vector3(.323f,.096f,.307f);
        var wheelObject = Instantiate(wheel, pivot.transform, false);
        var leatherShader = Shader.Find("Universal Render Pipeline/Lit");
        if (leatherShader != null)
        {
            wheelMaterial = new Material(leatherShader) { name = "R34 GT-R black leather" };
            wheelMaterial.SetColor("_BaseColor", new Color(.045f,.045f,.045f,1f));
            wheelMaterial.SetFloat("_Metallic",0f); wheelMaterial.SetFloat("_Smoothness",.32f);
            foreach (var r in wheelObject.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = wheelMaterial;
        }
        AddOriginalEmblem(pivot.transform);
        steering = pivot.transform;
        controller = car;
        var dash = gameObject.AddComponent<SkylineZTuneDashboard>();
        dash.Configure(car, interior);
        Ready = dash.Ready;
        if (!Ready) { previousCabin.enabled = true; previousWheel.enabled = true; Destroy(pivot); steering = null; Destroy(donor); donor = null; }
    }

    void LateUpdate()
    {
        if (steering != null && controller != null)
            steering.localRotation = Quaternion.AngleAxis(-controller.SteeringAngle * 14f, new Vector3(0,.35f,-.94f).normalized);
    }

    void AddOriginalEmblem(Transform pivot)
    {
        var data = Resources.Load<TextAsset>("SkylineZTuneCockpit/gtr_wheel_emblem");
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (data == null || shader == null) return;
        emblemTexture = new Texture2D(2,2,TextureFormat.RGBA32,true,false) { name = "Original GT-R wheel emblem" };
        if (!ImageConversion.LoadImage(emblemTexture,data.bytes,false)) { Destroy(emblemTexture); emblemTexture=null; return; }
        emblemMaterial = new Material(shader) { name = "GT-R wheel emblem" };
        emblemMaterial.SetTexture("_BaseMap",emblemTexture); emblemMaterial.SetColor("_BaseColor",Color.white);
        emblemMaterial.SetFloat("_Cull",0f);
        const int segments=64;
        var vertices=new Vector3[segments+1];var uvs=new Vector2[segments+1];var triangles=new int[segments*3];
        uvs[0]=new Vector2(.5f,.5f);
        for(int i=0;i<segments;i++)
        {
            float angle=i*2f*Mathf.PI/segments;float x=Mathf.Cos(angle)*.5f,y=Mathf.Sin(angle)*.5f;
            vertices[i+1]=new Vector3(x,y,0f);uvs[i+1]=new Vector2(x+.5f,y+.5f);
            triangles[i*3]=0;triangles[i*3+1]=i+1;triangles[i*3+2]=(i+1)%segments+1;
        }
        emblemMesh=new Mesh{name="Round GT-R emblem"};emblemMesh.vertices=vertices;emblemMesh.uv=uvs;emblemMesh.triangles=triangles;emblemMesh.RecalculateBounds();
        var badge=new GameObject("Original GT-R wheel badge");
        badge.AddComponent<MeshFilter>().sharedMesh=emblemMesh;
        badge.AddComponent<MeshRenderer>().sharedMaterial=emblemMaterial;
        badge.transform.SetParent(pivot,false);
        badge.transform.localPosition=new Vector3(0f,.019f,-.052f);
        badge.transform.localRotation=Quaternion.LookRotation(new Vector3(0f,.35f,-.94f),Vector3.up);
        badge.transform.localScale=Vector3.one*.085f;
    }

    void OnDestroy()
    {
        if (previousCabin != null) previousCabin.enabled = true;
        if (previousWheel != null) previousWheel.enabled = true;
        if (steering != null) Destroy(steering.gameObject);
        if (donor != null) Destroy(donor);
        if (cutMesh != null) Destroy(cutMesh);
        if (wheelMaterial != null) Destroy(wheelMaterial);
        if (emblemMaterial != null) Destroy(emblemMaterial);
        if (emblemTexture != null) Destroy(emblemTexture);
        if (emblemMesh != null) Destroy(emblemMesh);
    }
}
