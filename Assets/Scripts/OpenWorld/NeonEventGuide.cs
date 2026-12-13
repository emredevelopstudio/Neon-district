using System;
using UnityEngine;
using UnityEngine.Rendering;

// Reads the city sprint state and draws its guidance in the world: a ring and a light
// column on every start line while no sprint runs, light columns on the next gate and a
// dim ghost of the gate after it during a run. Additive geometry only (the lamp emitter
// material), no lights, no colliders, no scene objects.
internal static class NeonEventGuide
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-eventguide") < 0;
    internal static float MarkerRange = 240f, MarkerLevel = 1.5f, GateLevel = 1.9f, GhostLevel = .5f;
    static readonly Color StartColour = new Color(.10f, .85f, 1f), GateColour = new Color(1f, .62f, .12f);
    public static int StartMarkers { get; private set; }
    public static int GuideGates { get; private set; }

    static NeonCitySprintController sprint; static float nextSearch; static bool subscribed;
    static Mesh cube, ring; static MaterialPropertyBlock block;
    static readonly int BaseColour = Shader.PropertyToID("_BaseColor");

    internal static void Tick()
    {
        if (!Enabled) return;
        if (sprint == null && Time.unscaledTime >= nextSearch)
        {
            nextSearch = Time.unscaledTime + 2f;
            sprint = UnityEngine.Object.FindAnyObjectByType<NeonCitySprintController>();
        }
        if (!subscribed) { subscribed = true; RenderPipelineManager.beginCameraRendering -= Draw; RenderPipelineManager.beginCameraRendering += Draw; }
    }

    static Mesh Ring()
    {
        if (ring != null) return ring;
        const int steps = 48; const float inner = .88f;
        var vertices = new Vector3[steps * 2]; var indices = new int[steps * 6];
        for (int i = 0; i < steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps; float c = Mathf.Cos(a), s = Mathf.Sin(a);
            vertices[i * 2] = new Vector3(c * inner, 0f, s * inner); vertices[i * 2 + 1] = new Vector3(c, 0f, s);
            int n = (i + 1) % steps, o = i * 6;
            indices[o] = i * 2; indices[o + 1] = n * 2 + 1; indices[o + 2] = i * 2 + 1; indices[o + 3] = i * 2; indices[o + 4] = n * 2; indices[o + 5] = n * 2 + 1;
        }
        ring = new Mesh { name = "Event start ring", hideFlags = HideFlags.DontUnloadUnusedAsset };
        ring.vertices = vertices; ring.uv = new Vector2[vertices.Length]; ring.triangles = indices; ring.RecalculateBounds();
        return ring;
    }
    static void Box(Camera camera, Material material, Vector3 centre, Quaternion rotation, Vector3 size, Color colour)
    {
        if (cube == null) cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        Shape(camera, material, cube, Matrix4x4.TRS(centre, rotation, size), colour);
    }
    static void Shape(Camera camera, Material material, Mesh mesh, Matrix4x4 matrix, Color colour)
    {
        if (mesh == null) return;
        if (block == null) block = new MaterialPropertyBlock();
        block.SetColor(BaseColour, colour);
        var rp = new RenderParams(material)
        {
            camera = camera, matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off, layer = 0
        };
        Graphics.RenderMesh(rp, mesh, 0, matrix);
    }
    static void Gate(Camera camera, Material material, NeonCitySprintData.Route route, int index, Color colour, bool columns)
    {
        Vector2 point = route.At(route.GateDistance(index), out Vector2 forward);
        var ground = new Vector3(point.x, NeonExactMapTerrain.RoadReferenceHeight(point.x, point.y) + .03f, point.y);
        var rotation = Quaternion.LookRotation(new Vector3(forward.x, 0f, forward.y));
        float half = NeonCitySprintData.GateHalfWidth;
        if (columns)
        {
            // Tall columns above the posts of the gate that counts next: readable from far away.
            Box(camera, material, ground + rotation * new Vector3(-half, 9.5f, 0f), rotation, new Vector3(.22f, 12f, .22f), colour);
            Box(camera, material, ground + rotation * new Vector3(half, 9.5f, 0f), rotation, new Vector3(.22f, 12f, .22f), colour);
        }
        else
        {
            Box(camera, material, ground + rotation * new Vector3(-half, 1.65f, 0f), rotation, new Vector3(.14f, 3.3f, .14f), colour);
            Box(camera, material, ground + rotation * new Vector3(half, 1.65f, 0f), rotation, new Vector3(.14f, 3.3f, .14f), colour);
            Box(camera, material, ground + rotation * new Vector3(0f, 3.3f, 0f), rotation, new Vector3(half * 2f, .12f, .12f), colour);
        }
        GuideGates++;
    }

    static void Draw(ScriptableRenderContext context, Camera camera)
    {
        StartMarkers = GuideGates = 0;
        if (!Enabled || sprint == null || camera == null || camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera") ||
            NeonWorldLoading.SuppressCameraRendering(camera)) return;
        var material = NeonLampGlare.SharedEmitterMaterial; if (material == null) return;
        var timing = sprint.Timing;
        if (timing != null)
        {
            var route = timing.Route; int next = timing.NextGate;
            if (next < route.GateCount) Gate(camera, material, route, next, GateColour * GateLevel, true);
            if (next + 1 < route.GateCount) Gate(camera, material, route, next + 1, GateColour * GhostLevel, false);
            return;
        }
        var routes = NeonCitySprintData.Current?.routes; if (routes == null) return;
        Vector3 eye = camera.transform.position; float pulse = .8f + .2f * Mathf.Sin(Time.unscaledTime * 2.4f);
        foreach (var route in routes)
        {
            if (route == null || route.path == null || route.path.Length < 2) continue;
            Vector2 staging = route.Staging;
            float distance = new Vector2(eye.x - staging.x, eye.z - staging.y).magnitude;
            if (distance > MarkerRange) continue;
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(MarkerRange * .7f, MarkerRange, distance));
            var ground = new Vector3(staging.x, NeonExactMapTerrain.RoadReferenceHeight(staging.x, staging.y) + .04f, staging.y);
            var colour = StartColour * (MarkerLevel * fade * pulse);
            Shape(camera, material, Ring(), Matrix4x4.TRS(ground, Quaternion.identity, Vector3.one * 4.6f), colour);
            Shape(camera, material, Ring(), Matrix4x4.TRS(ground, Quaternion.identity, Vector3.one * 3.2f), colour * .5f);
            // The column fades when the car stands in the ring, so it never hides the view.
            float column = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6f, 22f, distance));
            if (column > .01f) Box(camera, material, ground + Vector3.up * 11f, Quaternion.identity, new Vector3(.35f, 22f, .35f), colour * (.55f * column));
            StartMarkers++;
        }
    }
}
