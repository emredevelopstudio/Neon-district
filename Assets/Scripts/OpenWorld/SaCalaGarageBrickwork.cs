using UnityEngine;
using UnityEngine.Rendering;

// Narrow brick accents reference the existing CC0 Poly Haven material. These
// panels are visuals only; the original walls and their colliders stay intact.
[DisallowMultipleComponent]
public sealed class SaCalaGarageBrickwork : MonoBehaviour
{
    private Mesh panelMesh;

    private void Start()
    {
        Material brick = Resources.Load<Material>("SaCalaGarageBrick");
        if (brick == null)
        {
            Debug.LogWarning("Sa Cala brick material unavailable; preserving the existing wall surfaces.");
            return;
        }

        const float width = .80f;
        const float height = 4.15f;
        panelMesh = new Mesh { name = "Sa Cala brick wall detail" };
        panelMesh.vertices = new[]
        {
            new Vector3(-width * .5f, -height * .5f, 0f),
            new Vector3(width * .5f, -height * .5f, 0f),
            new Vector3(-width * .5f, height * .5f, 0f),
            new Vector3(width * .5f, height * .5f, 0f)
        };
        // One texture tile per metre keeps the brick pattern proportionate.
        panelMesh.uv = new[] { Vector2.zero, new Vector2(width, 0f),
                               new Vector2(0f, height), new Vector2(width, height) };
        panelMesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        panelMesh.RecalculateNormals();
        panelMesh.RecalculateBounds();

        // Frame the red house-end walls but leave the central house passage,
        // the panoramic artwork and the parking bays completely untouched.
        foreach (float x in new[] { -11.05f, -3.9f, 3.9f, 11.05f })
        {
            var panel = new GameObject("Sa Cala brick wall accent");
            panel.transform.SetParent(transform, false);
            panel.transform.localPosition = new Vector3(x, 2.75f, 13.60f);
            panel.AddComponent<MeshFilter>().sharedMesh = panelMesh;
            var renderer = panel.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = brick;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }
    }

    private void OnDestroy()
    {
        if (panelMesh != null) Destroy(panelMesh);
    }
}
