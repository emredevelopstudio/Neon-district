using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Camera-facing elliptical lobes are batched per yard. No cone silhouette or intersecting rings.
internal static class NeonYardLightCones
{
    internal static readonly Color Sodium = Mathf.CorrelatedColorTemperatureToRGB(3200);

    internal static MeshRenderer Create(Transform parent, List<Light> lights)
    {
        if (lights.Count == 0) return null;
        var vertices = new List<Vector3>();
        var corners = new List<Vector2>();
        var radii = new List<Vector2>();
        var colors = new List<Color>();
        var indices = new List<int>();
        void Lobe(Vector3 center, Vector2 radius, Color color, float opacity)
        {
            int i = vertices.Count;
            color.a = opacity;
            foreach (var corner in new[] {new Vector2(-1,-1),new Vector2(-1,1),Vector2.one,new Vector2(1,-1)})
            {
                vertices.Add(center); corners.Add(corner); radii.Add(radius); colors.Add(color);
            }
            indices.Add(i); indices.Add(i+1); indices.Add(i+2);
            indices.Add(i); indices.Add(i+2); indices.Add(i+3);
        }
        foreach (var light in lights)
        {
            Vector3 top = parent.InverseTransformPoint(light.transform.position);
            bool crane = top.y>14;
            Color tint = crane ? new Color(.47f,.78f,1) : Sodium;
            Lobe(top,new Vector2(2.8f,2.4f),tint,.48f);
            Lobe(top-Vector3.up*.8f,new Vector2(5.7f,4.4f),tint,.10f);
            var ground = new Vector3(top.x,.9f,top.z);
            Lobe(ground,new Vector2(12,1.65f),Color.Lerp(tint,new Color(.32f,.47f,.58f),.6f),.14f);
            Lobe(ground+new Vector3(5,-.32f,-2),new Vector2(9,1.1f),tint,.075f);
        }
        var mesh = new Mesh { name = "Lamp halos and low drifting haze" };
        mesh.SetVertices(vertices); mesh.SetUVs(0,corners); mesh.SetUVs(1,radii);
        mesh.SetColors(colors); mesh.SetTriangles(indices,0);
        var bounds=mesh.bounds; bounds.Expand(new Vector3(24,10,24)); mesh.bounds=bounds;
        mesh.UploadMeshData(true);
        var go = new GameObject(mesh.name) { layer = 2 };
        go.transform.SetParent(parent,false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer=go.AddComponent<MeshRenderer>();
        Setup(renderer);
        renderer.sharedMaterial=Resources.Load<Material>("Weather/YardMist");
        renderer.enabled=false;
        return renderer;
    }

    internal static void Setup(MeshRenderer renderer)
    {
        renderer.sharedMaterial = Resources.Load<Material>("Weather/NightEmitters");
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }
}
