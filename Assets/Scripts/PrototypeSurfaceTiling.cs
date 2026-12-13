using UnityEngine;

// Stores per-object UV repetition in the scene without duplicating materials.
[RequireComponent(typeof(Renderer))]
public sealed class PrototypeSurfaceTiling : MonoBehaviour
{
    public Vector2 tiling = Vector2.one;

    private void OnEnable()
    {
        Renderer surface = GetComponent<Renderer>();
        var properties = new MaterialPropertyBlock();
        surface.GetPropertyBlock(properties);
        properties.SetVector("_BaseMap_ST", new Vector4(tiling.x, tiling.y, 0f, 0f));
        surface.SetPropertyBlock(properties);
    }
}
