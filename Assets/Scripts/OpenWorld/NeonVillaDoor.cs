using UnityEngine;

// Automatic, single-leaf passage between the house and garage. The separate
// vehicle gate is controlled by VillaGarageTransition and is not touched here.
public sealed class NeonVillaDoor : MonoBehaviour
{
    private const float OpenAngle = 90f;
    private const float Speed = 105f;
    private const float DetectionDepth = 2.8f;
    private const float DetectionMargin = .8f;
    private const float HoldOpenSeconds = 1.5f;
    private const float MaxPenetration = .0001f;
    private readonly Collider[] occupants = new Collider[256];
    private Transform hinge;
    private BoxCollider leaf;
    private GarageFirstPerson walker;
    private Quaternion closedRotation;
    private float width, currentAngle, destinationAngle, holdUntil;
    private bool initialized;

    // IsOpen indicates an opening/open request; FullyOpen is the physical pose.
    public bool IsOpen => Mathf.Abs(destinationAngle) > 1f;
    public float SavedTargetAngle => destinationAngle;
    public bool RestoreSavedPose(bool open, float angle)
    {
        if (!initialized || float.IsNaN(angle) || float.IsInfinity(angle) ||
            (open ? Mathf.Abs(Mathf.Abs(angle) - OpenAngle) > .01f : Mathf.Abs(angle) > .01f) ||
            !CanSweep(currentAngle, angle)) return false;
        currentAngle = destinationAngle = angle;
        hinge.localRotation = closedRotation * Quaternion.Euler(0f, currentAngle, 0f);
        Physics.SyncTransforms(); return true;
    }
    public bool FullyOpen => IsOpen && Mathf.Abs(Mathf.DeltaAngle(currentAngle, destinationAngle)) < .5f;

    public void Initialize(Transform doorHinge, BoxCollider doorLeaf)
    {
        hinge = doorHinge;
        leaf = doorLeaf;
        if (hinge == null || leaf == null || !leaf.transform.IsChildOf(hinge)) return;
        closedRotation = hinge.localRotation;
        Vector3 edgeA = leaf.transform.TransformPoint(leaf.center + Vector3.left * leaf.size.x * .5f);
        Vector3 edgeB = leaf.transform.TransformPoint(leaf.center + Vector3.right * leaf.size.x * .5f);
        width = Vector3.Distance(edgeA, edgeB);
        initialized = width > .1f && width < 5f;
    }

    // Older editor diagnostics constructed two uncollided hinge transforms.
    // Keep their source compatible, but the automatic door requires a real leaf.
    public void Initialize(Transform doorHinge, Transform unusedOtherHinge)
    {
        Initialize(doorHinge, doorHinge != null ? doorHinge.GetComponentInChildren<BoxCollider>() : null);
    }

    private void Start() { walker = FindFirstObjectByType<GarageFirstPerson>(); }

    private void Update()
    {
        if (!initialized || NeonPauseMenu.IsPaused || Time.timeScale <= 0f) return;
        if (walker == null) walker = FindFirstObjectByType<GarageFirstPerson>();
        bool near = TryPersonPosition(out float depth);
        if (near)
        {
            holdUntil = Time.time + HoldOpenSeconds;
            if (!IsOpen)
            {
                // Positive local y opens the +x leaf toward negative local z.
                // Select the side away from the approaching pedestrian.
                float wanted = depth >= 0f ? OpenAngle : -OpenAngle;
                if (CanSweep(currentAngle, wanted)) destinationAngle = wanted;
            }
        }
        else if (Time.time >= holdUntil && IsOpen)
        {
            if (CanSweep(currentAngle, 0f)) destinationAngle = 0f;
        }

        float next = Mathf.MoveTowards(currentAngle, destinationAngle, Speed * Time.deltaTime);
        if (Mathf.Approximately(next, currentAngle)) return;
        if (CanSweep(currentAngle, next))
        {
            currentAngle = next;
            hinge.localRotation = closedRotation * Quaternion.Euler(0f, currentAngle, 0f);
        }
        else if (Mathf.Approximately(destinationAngle, 0f))
        {
            // A newly arriving obstacle interrupts closing. Reopen only as far
            // as the individually collision-checked animation permits.
            destinationAngle = currentAngle >= 0f ? OpenAngle : -OpenAngle;
            holdUntil = Time.time + HoldOpenSeconds;
        }
    }

    private bool TryPersonPosition(out float depth)
    {
        depth = 0f;
        if (walker == null || !walker.IsOnFoot || walker.PlayerTransform == null) return false;
        Vector3 position = walker.PlayerTransform.position;
        Quaternion parentRotation = hinge.parent != null ? hinge.parent.rotation : Quaternion.identity;
        Quaternion closedWorld = parentRotation * closedRotation;
        Vector3 tangent = closedWorld * Vector3.right;
        Vector3 normal = closedWorld * Vector3.forward;
        Vector3 relative = position - hinge.position;
        float across = Vector3.Dot(relative, tangent);
        depth = Vector3.Dot(relative, normal);
        return Mathf.Abs(relative.y) < 3f && across >= -DetectionMargin && across <= width + DetectionMargin &&
               Mathf.Abs(depth) <= DetectionDepth;
    }

    private bool CanSweep(float from, float to)
    {
        if (!initialized || hinge == null || leaf == null || !leaf.enabled || !leaf.gameObject.activeInHierarchy) return false;
        Physics.SyncTransforms();
        float radius = Mathf.Sqrt(width * width + 2.8f * 2.8f) + .5f;
        int count = Physics.OverlapSphereNonAlloc(hinge.position + Vector3.up * 1.25f, radius,
            occupants, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        // An incomplete broad phase must never permit an unchecked movement.
        if (count == occupants.Length) return false;
        Quaternion parentRotation = hinge.parent != null ? hinge.parent.rotation : Quaternion.identity;
        Quaternion inverseHinge = Quaternion.Inverse(hinge.rotation);
        Vector3 offset = leaf.transform.position - hinge.position;
        Quaternion currentLeaf = leaf.transform.rotation;
        int samples = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(to - from)));
        for (int s = 1; s <= samples; s++)
        {
            float angle = Mathf.Lerp(from, to, s / (float)samples);
            Quaternion desired = parentRotation * closedRotation * Quaternion.Euler(0f, angle, 0f);
            Quaternion delta = desired * inverseHinge;
            Vector3 leafPosition = hinge.position + delta * offset;
            Quaternion leafRotation = delta * currentLeaf;
            for (int i = 0; i < count; i++)
            {
                Collider other = occupants[i];
                if (other == null || other == leaf || !other.enabled || other.isTrigger ||
                    other.transform == hinge || other.transform.IsChildOf(hinge)) continue;
                if (Physics.ComputePenetration(leaf, leafPosition, leafRotation,
                    other, other.transform.position, other.transform.rotation, out _, out float distance) && distance > MaxPenetration)
                    return false;
            }
        }
        return true;
    }

    // Compatibility for existing callers. The gameplay path requires no key;
    // explicit requests still use exactly the same obstacle checks.
    public bool TryToggle()
    {
        if (!initialized || NeonPauseMenu.IsPaused || Time.timeScale <= 0f) return false;
        if (walker == null) walker = FindFirstObjectByType<GarageFirstPerson>();
        if (!TryPersonPosition(out float depth)) return false;
        float wanted = IsOpen ? 0f : depth >= 0f ? OpenAngle : -OpenAngle;
        if (!CanSweep(currentAngle, wanted)) return false;
        destinationAngle = wanted;
        holdUntil = Time.time + HoldOpenSeconds;
        return true;
    }
}
