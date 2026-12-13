using UnityEngine;

[DisallowMultipleComponent]
public sealed class DetachablePart : MonoBehaviour
{
    [SerializeField, Min(.01f)] private float partHealth = 80f;
    [SerializeField, Min(0f)] private float minDetachVelocity = 9f;
    [SerializeField, Min(0f)] private float hitRadius = .55f;
    [SerializeField, Min(.01f)] private float detachedMass = 12f;
    private Transform originalParent;
    private Vector3 originalPosition, originalScale;
    private Quaternion originalRotation;
    private Bounds localBounds;
    private Rigidbody debris;
    private BoxCollider debrisCollider;
    private Collider[] mountedColliders;
    private bool[] mountedEnabled;
    private bool initialized;

    public bool IsDetached { get; private set; }
    public bool IsDamaged => initialized && CurrentPartHealth < partHealth;
    public float CurrentPartHealth { get; private set; }

    private void Start() => CaptureMount();

    private void CaptureMount()
    {
        if (initialized) return;
        initialized = true;
        originalParent = transform.parent;
        mountedColliders = GetComponentsInChildren<Collider>(true);
        mountedEnabled = new bool[mountedColliders.Length];
        originalPosition = transform.localPosition;
        originalRotation = transform.localRotation;
        originalScale = transform.localScale;
        CurrentPartHealth = partHealth;
        // Viele Importmodelle haben ihren Pivot im Fahrzeugzentrum. Die sichtbare Geometrie
        // bestimmt daher Trefferbereich, Schwerpunkt und Form des losen Teils.
        bool first = true;
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
            Bounds bounds = renderer.localBounds;
            var matrix = transform.worldToLocalMatrix * renderer.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                var point = matrix.MultiplyPoint3x4(corner);
                if (first) { localBounds = new Bounds(point, Vector3.zero); first = false; }
                else localBounds.Encapsulate(point);
            }
        }
        if (first) localBounds = new Bounds(Vector3.zero, Vector3.one * .2f);
    }

    public void ApplyImpact(Vector3 point, Vector3 inwardVelocity, float damage, Rigidbody vehicle)
    {
        CaptureMount();
        if (IsDetached || inwardVelocity.magnitude < minDetachVelocity || damage <= 0f) return;
        Vector3 nearest = transform.TransformPoint(localBounds.ClosestPoint(transform.InverseTransformPoint(point)));
        if ((nearest - point).sqrMagnitude > hitRadius * hitRadius) return;
        CurrentPartHealth = Mathf.Max(0, CurrentPartHealth - damage);
        if (CurrentPartHealth > 0f) return;

        Vector3 centre = transform.TransformPoint(localBounds.center);
        Vector3 inheritedVelocity = vehicle.GetPointVelocity(centre);
        for (int i = 0; i < mountedColliders.Length; i++)
        {
            var collider = mountedColliders[i];
            if (!collider) continue;
            mountedEnabled[i] = collider.enabled;
            collider.enabled = false;
        }
        transform.SetParent(null, true);
        IsDetached = true;
        if (!debrisCollider) debrisCollider = gameObject.AddComponent<BoxCollider>();
        debrisCollider.center = localBounds.center;
        debrisCollider.size = Vector3.Max(localBounds.size, Vector3.one * .025f);
        debrisCollider.enabled = true;
        if (!debris) debris = gameObject.AddComponent<Rigidbody>();
        debris.mass = detachedMass;
        debris.isKinematic = false;
        debris.detectCollisions = true;
        debris.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        debris.linearVelocity = inheritedVelocity;
        debris.angularVelocity = vehicle.angularVelocity;
        debris.AddForceAtPosition(-inwardVelocity * .24f + Vector3.up, nearest, ForceMode.VelocityChange);
    }

    public void ReattachPart()
    {
        CaptureMount();
        CurrentPartHealth = partHealth;
        if (!IsDetached || !originalParent) return;
        debris.linearVelocity = Vector3.zero;
        debris.angularVelocity = Vector3.zero;
        debris.isKinematic = true;
        debris.detectCollisions = false;
        debrisCollider.enabled = false;
        transform.SetParent(originalParent, false);
        transform.localPosition = originalPosition;
        transform.localRotation = originalRotation;
        transform.localScale = originalScale;
        for (int i = 0; i < mountedColliders.Length; i++)
            if (mountedColliders[i]) mountedColliders[i].enabled = mountedEnabled[i];
        IsDetached = false;
    }

    // Mehrere Physikschritte können im selben Frame einen erneuten Treffer auslösen.
    private void LateUpdate()
    {
        if (IsDetached || !debris) return;
        Destroy(debrisCollider);
        Destroy(debris);
    }
}
