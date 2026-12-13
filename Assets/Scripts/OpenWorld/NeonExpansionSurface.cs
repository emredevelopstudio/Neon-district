using UnityEngine;

// Explicit road ownership for GPS landing, traffic and collision audits.
// Garden walls and other meshes using asphalt never become public roads.
public sealed class NeonExpansionSurface : MonoBehaviour
{
    public bool PublicRoad;
    public bool AccessibleDriveway;
}
