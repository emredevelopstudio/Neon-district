using System.Collections.Generic;
using UnityEngine;

// Add to any future tunnel root. The local box contains the driveable bore;
// its local X axis points along the tunnel. No collider or trigger is required.
[DisallowMultipleComponent]
public sealed class NeonTunnelAcousticVolume : MonoBehaviour
{
    public Vector3 center;
    public Vector3 size = new Vector3(100f, 8f, 12f);
    [Min(1f)] public float portalFadeDistance = 24f;
    private static readonly List<NeonTunnelAcousticVolume> volumes = new List<NeonTunnelAcousticVolume>();
    void OnEnable() { if (!volumes.Contains(this)) volumes.Add(this); }
    void OnDisable() { volumes.Remove(this); }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetVolumes() { volumes.Clear(); }

    public static bool Sample(Vector3 world, out float blend, out float width, out float wallDistance)
    {
        blend = 0f; width = 12f; wallDistance = 6f;
        foreach (var volume in volumes)
        {
            if (volume == null || !volume.isActiveAndEnabled) continue;
            Vector3 p = volume.transform.InverseTransformPoint(world) - volume.center;
            Vector3 half = volume.size * .5f;
            if (half.x <= 0 || half.y <= 0 || half.z <= 0 || Mathf.Abs(p.x) > half.x ||
                Mathf.Abs(p.y) > half.y || Mathf.Abs(p.z) > half.z) continue;
            float scaleX = volume.transform.lossyScale.x;
            float edge = (half.x - Mathf.Abs(p.x)) * Mathf.Abs(scaleX);
            float amount = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / Mathf.Max(1f, volume.portalFadeDistance)));
            if (amount < blend) continue;
            blend = amount;
            width = volume.size.z * Mathf.Abs(volume.transform.lossyScale.z);
            wallDistance = (half.z - Mathf.Abs(p.z)) * Mathf.Abs(volume.transform.lossyScale.z);
        }
        return blend > 0f;
    }
}
