using System.Collections.Generic;
using UnityEngine;

// The weather probe keeps its own time-sliced capture. This single temporary
// batch represents luminous surfaces that would be subpixel at 32/64 texels.
internal sealed class NeonWetLightEmitters
{
    const int Limit = 48;
    readonly List<Vector3> vertices = new(Limit*4);
    readonly List<Color> colors = new(Limit*4);
    readonly List<Vector3> normals = new(Limit*4);
    readonly List<int> indices = new(Limit*6);
    readonly Mesh mesh;
    readonly MeshRenderer renderer;
    readonly MaterialPropertyBlock properties = new();
    internal Vector3 Eye { get; private set; }
    internal float Range { get; private set; }
    internal int Count => vertices.Count/4;
    internal int YardCount { get; private set; }
    internal int SignCount { get; private set; }
    internal int LampCount => Count-YardCount-SignCount;
    int resolution;

    internal NeonWetLightEmitters(Transform probe)
    {
        var go = new GameObject("Luminous surfaces in wet-road cubemap");
        go.transform.SetParent(probe,false);
        mesh = new Mesh { name = go.name };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh=mesh;
        renderer=go.AddComponent<MeshRenderer>();
        NeonYardLightCones.Setup(renderer);
        End();
    }

    internal void Begin(ReflectionProbe probe)
    {
        Eye=probe.transform.position; Range=probe.farClipPlane; resolution=probe.resolution;
        vertices.Clear(); colors.Clear(); normals.Clear(); indices.Clear();
        NeonDestinationPresentation.CollectWetLights(this);
        YardCount=Count;
        NeonMapFacadeSigns.CollectWetSigns(this);
        SignCount=Count-YardCount;
        NeonMapStreetLighting.CollectWetLamps(this);
        mesh.Clear(false);
        if (Count == 0) { End(); return; }
        mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetColors(colors); mesh.SetTriangles(indices,0);
        properties.SetVector("_WetCaptureEye", new Vector4(Eye.x,Eye.y,Eye.z,1));
        renderer.SetPropertyBlock(properties);
        renderer.enabled = true;
    }

    internal void End() => renderer.enabled = false;
    internal void Dispose() => Object.Destroy(mesh);

    internal void Panel(Vector3 center, Vector3 right, float width, float height, Color emission)
    {
        Vector3 delta = center-Eye;
        float distance = delta.magnitude;
        if (Count >= Limit || distance > Range || distance < .5f) return;
        // Conserve area as far as the coarse cube allows, retaining one readable bright texel.
        float texel = 2*distance/resolution;
        float w=Mathf.Max(width,texel*1.15f), h=Mathf.Max(height,texel*1.15f);
        float weight = Mathf.Clamp(width*height/(w*h),.24f,1);
        right=right.normalized*(w*.5f);
        Vector3 up=Vector3.up*(h*.5f);
        int i=vertices.Count;
        vertices.Add(delta-right-up); vertices.Add(delta-right+up);
        vertices.Add(delta+right+up); vertices.Add(delta+right-up);
        emission.a=weight;
        for(int j=0;j<4;j++) { colors.Add(emission); normals.Add(Vector3.up); }
        indices.Add(i); indices.Add(i+1); indices.Add(i+2);
        indices.Add(i); indices.Add(i+2); indices.Add(i+3);
    }

    internal void Bulb(Vector3 center, Color emission)
    {
        Vector3 right = Vector3.Cross(Vector3.up,center-Eye);
        if (right.sqrMagnitude < .0001f) right=Vector3.right;
        Panel(center,right,1.05f,.57f,emission);
    }
}
