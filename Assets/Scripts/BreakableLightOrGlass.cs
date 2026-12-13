using UnityEngine;

[DisallowMultipleComponent]
public sealed class BreakableLightOrGlass : MonoBehaviour
{
    [SerializeField] private Renderer targetRenderer;
    [SerializeField, Min(0)] private int materialIndex;
    [SerializeField] private Material brokenMaterial;
    [SerializeField] private Light targetLight;
    [SerializeField, Min(0f)] private float breakVelocity = 7f;
    [SerializeField, Min(0f)] private float hitRadius = .48f;

    private Material originalMaterial;
    private bool lightWasEnabled, replacedMaterial;
    public bool IsBroken { get; private set; }

    private void Reset()
    {
        targetRenderer = GetComponent<Renderer>();
        targetLight = GetComponentInChildren<Light>();
    }

    internal void Configure(Renderer surface, int slot, Material broken)
    {
        targetRenderer = surface;
        materialIndex = slot;
        brokenMaterial = broken;
    }

    internal void Configure(Light lamp) => targetLight = lamp;

    public void ApplyImpact(Vector3 point, float speed)
    {
        if (IsBroken || speed < breakVelocity) return;
        Vector3 nearest = transform.position;
        if (targetRenderer)
        {
            var t = targetRenderer.transform;
            nearest = t.TransformPoint(targetRenderer.localBounds.ClosestPoint(t.InverseTransformPoint(point)));
        }
        if ((nearest - point).sqrMagnitude > hitRadius * hitRadius) return;

        if (targetRenderer && brokenMaterial)
        {
            var slots = targetRenderer.sharedMaterials;
            if (materialIndex >= 0 && materialIndex < slots.Length)
            {
                originalMaterial = slots[materialIndex];
                slots[materialIndex] = brokenMaterial;
                targetRenderer.sharedMaterials = slots;
                replacedMaterial = true;
            }
        }
        if (targetLight)
        {
            lightWasEnabled = targetLight.enabled;
            targetLight.enabled = false;
        }
        IsBroken = replacedMaterial || targetLight;
    }

    public void Repair()
    {
        if (!IsBroken) return;
        if (targetRenderer && replacedMaterial)
        {
            var slots = targetRenderer.sharedMaterials;
            if (materialIndex >= 0 && materialIndex < slots.Length)
            {
                slots[materialIndex] = originalMaterial;
                targetRenderer.sharedMaterials = slots;
            }
        }
        if (targetLight) targetLight.enabled = lightWasEnabled;
        IsBroken = replacedMaterial = false;
    }
}
