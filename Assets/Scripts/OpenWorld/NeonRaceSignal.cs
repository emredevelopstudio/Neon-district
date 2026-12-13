using UnityEngine;
using UnityEngine.Rendering;

// Light faces attach to the existing start gantry. They are render-only.
internal sealed class NeonRaceSignal : MonoBehaviour
{
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorProperty = Shader.PropertyToID("_Color");
    private Material lens;
    private Mesh disc;
    private Color displayed;
    internal Color Displayed => displayed;

    internal static NeonRaceSignal FindOrMount(Transform circuit, Vector3 line, Vector3 forward,
        float height, float spacing, float faceDepth)
    {
        var existing = circuit.GetComponentInChildren<NeonRaceSignal>();
        if (existing != null) return existing;
        var root = new GameObject("Startampel");
        root.transform.SetParent(circuit, false);
        var heading = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
        root.transform.SetPositionAndRotation(line + Vector3.up * height - heading * faceDepth,
            Quaternion.LookRotation(heading, Vector3.up));
        var signal = root.AddComponent<NeonRaceSignal>();
        signal.Build(spacing);
        return signal;
    }

    private void Build(float spacing)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        lens = new Material(shader) { name = "Startampel · Leuchtlinse" };
        const int segments = 24;
        var vertices = new Vector3[segments + 1];
        var triangles = new int[segments * 3];
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            vertices[i + 1] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * .24f;
            triangles[i * 3 + 1] = (i + 1) % segments + 1;
            triangles[i * 3 + 2] = i + 1;
        }
        disc = new Mesh { name = "Startampel · Linse", vertices = vertices, triangles = triangles };
        disc.RecalculateBounds();
        for (int i = -2; i <= 2; i++)
        {
            var lamp = new GameObject("Startsignal " + (i + 3));
            lamp.transform.SetParent(transform, false);
            lamp.transform.localPosition = Vector3.right * (i * spacing);
            lamp.AddComponent<MeshFilter>().sharedMesh = disc;
            var renderer = lamp.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = lens;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }

    internal void Show(Color color)
    {
        displayed = color;
        Color light = color.a > 0f ? color * 1.2f : new Color(.035f, .038f, .043f);
        light.a = 1f;
        lens.SetColor(lens.HasProperty(BaseColor) ? BaseColor : ColorProperty, light);
    }

    private void OnDestroy()
    {
        Destroy(disc);
        Destroy(lens);
    }
}
