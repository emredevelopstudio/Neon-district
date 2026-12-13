using UnityEngine;

[DisallowMultipleComponent]
internal sealed class NeonPoliceLightbar : MonoBehaviour
{
    private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    private static readonly int BeaconColor = Shader.PropertyToID("_BeaconColor");
    private static readonly int BeaconWidth = Shader.PropertyToID("_BeaconWidth");
    private static Material beaconMaterial;
    private static Mesh billboard;

    [SerializeField] private MeshRenderer[] lenses;
    [SerializeField] private Light[] lamps;

    private MaterialPropertyBlock properties;
    private readonly MeshRenderer[] glows = new MeshRenderer[2];
    private int previousSide = -2;

    internal bool IsReady => lenses?.Length == 2 && lamps?.Length == 2 &&
        lenses[0] != null && lenses[1] != null && lamps[0] != null && lamps[1] != null;

#if UNITY_EDITOR
    internal void Bind(MeshRenderer[] pair, Light[] lights)
    {
        lenses = pair;
        lamps = lights;
    }
#endif

    internal void Show(int side)
    {
        if (previousSide == side || !IsReady) return;
        previousSide = side;
        properties ??= new MaterialPropertyBlock();
        for (int i = 0; i < lenses.Length; i++)
        {
            bool lit = i == side;
            properties.Clear();
            properties.SetColor(Emission, lit ? lamps[i].color * 9f : Color.black);
            lenses[i].SetPropertyBlock(properties);
            lamps[i].intensity = 8f;
            lamps[i].range = 18f;
            lamps[i].enabled = lit;
            if (lit && glows[i] == null) glows[i] = CreateGlow(lamps[i]);
            if (glows[i] != null) glows[i].enabled = lit;
        }
    }

    private MeshRenderer CreateGlow(Light lamp)
    {
        if (beaconMaterial == null)
        {
            var shader = Resources.Load<Shader>("Police/EmergencyBeacon");
            if (shader == null || !shader.isSupported) return null;
            beaconMaterial = new Material(shader) { name = "Police beacon", hideFlags = HideFlags.HideAndDontSave };
        }
        if (billboard == null)
        {
            billboard = new Mesh { name = "Police beacon billboard", hideFlags = HideFlags.HideAndDontSave };
            billboard.vertices = new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) };
            billboard.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            billboard.bounds = new Bounds(Vector3.zero, Vector3.one * 5f);
        }
        var glow = new GameObject("Flashing beacon");
        glow.transform.SetParent(lamp.transform, false);
        glow.transform.localPosition = Vector3.down * .055f;
        glow.AddComponent<MeshFilter>().sharedMesh = billboard;
        var emitter = glow.AddComponent<MeshRenderer>();
        emitter.sharedMaterial = beaconMaterial;
        emitter.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        emitter.receiveShadows = false;
        properties.Clear();
        properties.SetColor(BeaconColor, lamp.color);
        properties.SetFloat(BeaconWidth, .40f);
        emitter.SetPropertyBlock(properties);
        return emitter;
    }
}
