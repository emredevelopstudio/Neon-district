using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Read-only presentation adapter. Never writes wheel commands, friction or body forces.
[DefaultExecutionOrder(200)]
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed class NeonTyreEffects : MonoBehaviour
{
    [SerializeField, Range(.1f, 2f)] private float slipThreshold = .38f;
    [SerializeField, Range(0f, 80f)] private float maxSmokePerSecond = 52f;
    private PrototypeCarController car;
    private Rigidbody body;
    private VillaVehicleSelection selection;
    private WheelState[] states;
    private ParticleSystem smoke;
    private NeonTyreMarkWorld marks;
    private Camera viewCamera;
    private UniversalAdditionalCameraData depthCamera;
    private bool originalDepth;
    private string vehicleId;
    private readonly System.Random variation = new System.Random(8202026);
    private float Range(float min, float max) => min + (float)variation.NextDouble() * (max - min);
    public int LiveParticles => smoke != null ? smoke.particleCount : 0;
    public int EmittedParticles { get; private set; }
    public float PeakIntensity { get; private set; }
    public float CurrentIntensity { get; private set; }
    public int ActiveMarkSegments => marks != null ? marks.VisibleSegments : 0;

    private sealed class WheelState
    {
        public WheelCollider collider;
        public Collider ground;
        public Vector3 point;
        public float remainder, heat, response;
        public NeonTyreSurface.SampleData surface;
        public NeonTyreSurface surfaceOverride;
        public readonly NeonTyreMarkWorld.Trail trail = new NeonTyreMarkWorld.Trail();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Subscribe()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }
    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var target in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (target.gameObject.scene == scene && target.GetComponent<NeonTyreEffects>() == null)
                target.gameObject.AddComponent<NeonTyreEffects>();
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-tyre-build-check") >= 0)
        {
            var effect = FindAnyObjectByType<NeonTyreEffects>();
            var poolObject = effect != null ? effect.transform.Find("Tyre smoke pool") : null;
            var pool = poolObject != null ? poolObject.GetComponent<ParticleSystem>() : null;
            var smokeAsset = Resources.Load<Material>("TyreVfx/TyreSmoke");
            var rubberAsset = Resources.Load<Material>("TyreVfx/TyreRubber");
            if (effect == null || effect.marks == null || pool == null ||
                smokeAsset == null || rubberAsset == null || !smokeAsset.shader.isSupported || !rubberAsset.shader.isSupported)
                throw new System.InvalidOperationException("Tyre VFX Windows integration: missing effect, pool or supported material");
            Debug.Log("TYRE VFX WINDOWS INTEGRATION PASS: live vehicle adapter, scene-owned marks, particle pool and both supported URP materials");
        }
    }
    private void Awake()
    {
        car = GetComponent<PrototypeCarController>(); body = GetComponent<Rigidbody>();
        ResizeStates(); CreateSmoke(); marks = NeonTyreMarkWorld.ForScene(gameObject.scene);
    }

    // Pure response, with physical speeds in m/s. Contact/load gate is applied by the caller.
    public static float FrictionResponse(float forwardSlip, float sideSlip, float longitudinalScrub,
        float lateralScrub, float rollingSpeed, bool driven, bool braking, float motorTorque, float threshold = .38f)
    {
        float side = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(threshold, 1.25f, Mathf.Abs(sideSlip))) *
                     Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.8f, 5f, lateralScrub));
        // A lifted throttle or an ignition cut does not stop an already
        // spinning tyre. Gate by measured tread/contact speed, not engine torque.
        bool spinning = driven && longitudinalScrub > 1.3f;
        float longitudinal = (spinning || (braking && rollingSpeed > 1.5f))
            ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(threshold + .08f, 1.5f, Mathf.Abs(forwardSlip))) *
              Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.3f, 8f, longitudinalScrub)) : 0f;
        return Mathf.Clamp01(Mathf.Max(side, longitudinal));
    }
    private void FixedUpdate()
    {
        if (car == null || car.wheels == null) return;
        if (states == null || states.Length != car.wheels.Length) ResizeStates();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        string id = selection != null ? selection.ActiveVehicleId : "bmw";
        if (vehicleId != id) { vehicleId = id; foreach (var s in states) Reset(s); }
        if (viewCamera == null || !viewCamera.isActiveAndEnabled)
        {
            if (depthCamera != null) depthCamera.requiresDepthTexture = originalDepth;
            viewCamera = Camera.main;
            depthCamera = viewCamera != null ? viewCamera.GetComponent<UniversalAdditionalCameraData>() : null;
            originalDepth = depthCamera != null && depthCamera.requiresDepthTexture;
        }
        float distance = viewCamera != null ? Vector3.Distance(viewCamera.transform.position, transform.position) : 0f;
        float lod = distance < 30f ? 1f : distance < 75f ? .55f : distance < 160f ? .22f : 0f;
        CurrentIntensity = 0f;
        for (int i = 0; i < states.Length; i++)
        {
            var state = states[i]; var binding = car.wheels[i]; var wheel = binding?.collider;
            if (state.collider != wheel) { Reset(state); state.collider = wheel; }
            if (wheel == null || !wheel.enabled || !wheel.GetGroundHit(out WheelHit hit) || hit.force < 30f)
            { Reset(state); continue; }
            Vector3 velocity = body.GetPointVelocity(hit.point);
            float forward = Vector3.Dot(velocity, hit.forwardDir);
            float lateral = Mathf.Abs(Vector3.Dot(velocity, hit.sidewaysDir));
            float tread = wheel.rpm * (2f * Mathf.PI / 60f) * wheel.radius;
            float scrub = Mathf.Abs(tread - forward);
            float response = FrictionResponse(hit.forwardSlip, hit.sidewaysSlip, scrub, lateral, velocity.magnitude,
                binding.driven, wheel.brakeTorque > 10f || car.BrakeInput || car.HandbrakeInput, wheel.motorTorque, slipThreshold);
            if (state.ground != null && Vector3.Distance(state.point, hit.point) > 4f) Reset(state);
            state.response = Mathf.MoveTowards(state.response, response, Time.fixedDeltaTime * (response > state.response ? 4f : 2.8f));
            state.heat = Mathf.Clamp(state.heat + Time.fixedDeltaTime * (response > .12f ? response : -1.2f), 0f, 5f);
            if (state.ground != hit.collider)
            {
                state.surface = NeonTyreSurface.Sample(hit.collider);
                state.surfaceOverride = hit.collider.GetComponentInParent<NeonTyreSurface>();
            }
            var surface = state.surfaceOverride != null
                ? new NeonTyreSurface.SampleData { kind = state.surfaceOverride.kind, wetness = state.surfaceOverride.wetness }
                : state.surface;
            surface.wetness = Mathf.Max(surface.wetness, NeonWeatherSystem.ContactWetness(hit.collider, hit.point));
            CurrentIntensity = Mathf.Max(CurrentIntensity, state.response); PeakIntensity = Mathf.Max(PeakIntensity, state.response);
            if (response > .015f && state.response > .012f && surface.kind != NeonTyreSurface.Kind.Unknown)
                Emit(hit, velocity, state, surface, lod);
            else state.remainder = 0f;
            if (response > .025f && surface.kind == NeonTyreSurface.Kind.Asphalt)
                marks.Add(state.trail, hit, ContactWidth(id, binding.steering), Mathf.Clamp01(state.response * 1.55f) * Mathf.Lerp(1f, .5f, surface.wetness));
            else
            {
                if (state.trail.valid && surface.kind == NeonTyreSurface.Kind.Asphalt)
                    marks.Add(state.trail, hit, ContactWidth(id, binding.steering), 0f);
                state.trail.valid = false;
            }
            state.point = hit.point; state.ground = hit.collider;
        }
        // Ordinary driving does not pay for a depth copy when the smoke pool is empty.
        if (depthCamera != null) depthCamera.requiresDepthTexture = originalDepth || LiveParticles > 0;
    }
    public static float ContactWidth(string id, bool front)
    {
        switch (id)
        {
            case "bmw_m4_f82": return front ? .255f : .275f;
            case "bmw_m4_g82": return front ? .275f : .285f;
            case "c63_coupe": return front ? .255f : .285f;
            default: return front ? .245f : .265f;
        }
    }
    private void Emit(WheelHit hit, Vector3 velocity, WheelState state, NeonTyreSurface.SampleData surface, float lod)
    {
        if (smoke == null || lod <= 0f) return;
        bool rubber = surface.kind == NeonTyreSurface.Kind.Asphalt; float wet = surface.wetness;
        float density = state.response * Mathf.Lerp(.35f, 1.25f, state.heat / 5f);
        state.remainder += maxSmokePerSecond * density * lod * Time.fixedDeltaTime;
        int count = Mathf.Min(8, Mathf.FloorToInt(state.remainder)); state.remainder -= count;
        for (int n = 0; n < count; n++)
        {
            float t = (n + Range(0f, 1f)) / Mathf.Max(1, count);
            Vector3 p = state.ground != null ? Vector3.Lerp(state.point, hit.point, t) : hit.point;
            Vector3 wake = -Vector3.ProjectOnPlane(velocity, hit.normal) * Range(.025f, .075f);
            Color tint = rubber ? Color.Lerp(new Color(.73f,.75f,.78f), new Color(.8f,.84f,.87f), wet)
                : surface.kind == NeonTyreSurface.Kind.Grass ? new Color(.38f,.34f,.23f) : new Color(.58f,.47f,.32f);
            tint.a = (rubber ? .44f : .3f) * Mathf.Lerp(.5f, 1f, state.response) * Mathf.Lerp(1f, .32f, wet);
            var emit = new ParticleSystem.EmitParams {
                position = p + hit.normal * .055f + hit.sidewaysDir * Range(-.07f,.07f),
                velocity = hit.normal * Range(.32f,.85f) + wake + hit.sidewaysDir * Range(-.22f,.22f),
                startSize = Range(.28f,.6f) * Mathf.Lerp(.8f,1.25f,density),
                startLifetime = rubber ? Range(3.2f,5.8f) * Mathf.Lerp(1f,.42f,wet) : Range(1.6f,3.5f),
                startColor = tint, rotation = Range(-180f,180f), randomSeed = (uint)variation.Next(1,int.MaxValue) };
            smoke.Emit(emit, 1); EmittedParticles++;
        }
    }
    private void ResizeStates()
    {
        states = new WheelState[car.wheels == null ? 0 : car.wheels.Length];
        for (int i = 0; i < states.Length; i++) states[i] = new WheelState();
    }
    private static void Reset(WheelState s) { s.trail.valid = false; s.ground = null; s.heat = s.response = s.remainder = 0f; }
    private void CreateSmoke()
    {
        var material = Resources.Load<Material>("TyreVfx/TyreSmoke");
        if (material == null) { Debug.LogError("Tyre VFX: missing TyreSmoke material", this); return; }
        var emitter = new GameObject("Tyre smoke pool"); emitter.transform.SetParent(transform, false);
        smoke = emitter.AddComponent<ParticleSystem>(); smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = smoke.main; main.playOnAwake = false; main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 1400;
        main.startSpeed = 0f; main.gravityModifier = -.025f; main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = smoke.emission; emission.enabled = false;
        var shape = smoke.shape; shape.enabled = false;
        var colour = smoke.colorOverLifetime; colour.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white,0f), new GradientColorKey(new Color(.91f,.93f,.95f),1f) },
            new[] { new GradientAlphaKey(0f,0f), new GradientAlphaKey(.85f,.09f), new GradientAlphaKey(.7f,.38f), new GradientAlphaKey(0f,1f) });
        colour.color = gradient;
        var size = smoke.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f,.55f), new Keyframe(.3f,2.4f), new Keyframe(1f,5.8f)));
        var rotation = smoke.rotationOverLifetime; rotation.enabled = true; rotation.z = new ParticleSystem.MinMaxCurve(-.2f,.2f);
        var noise = smoke.noise; noise.enabled = true; noise.quality = ParticleSystemNoiseQuality.Medium;
        noise.strength = new ParticleSystem.MinMaxCurve(.15f,.45f); noise.frequency = .42f;
        noise.scrollSpeed = .28f; noise.octaveCount = 2; noise.damping = true;
        var sheet = smoke.textureSheetAnimation; sheet.enabled = true;
        sheet.numTilesX = sheet.numTilesY = 4; sheet.frameOverTime = 0f; sheet.startFrame = new ParticleSystem.MinMaxCurve(0f,1f);
        var renderer = smoke.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = material;
        renderer.sortMode = ParticleSystemSortMode.Distance; renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true; renderer.maxParticleSize = .45f;
        renderer.SetActiveVertexStreams(new System.Collections.Generic.List<ParticleSystemVertexStream> {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV });
        smoke.Play();
    }
    private void OnDisable() { if (states != null) foreach (var s in states) Reset(s); }
    private void OnDestroy()
    {
        if (depthCamera != null) depthCamera.requiresDepthTexture = originalDepth;
        if (smoke != null) Destroy(smoke.gameObject);
    }
}
