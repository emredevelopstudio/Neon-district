using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Exhaust flames, nitro jets and heat glow for the Mercedes-AMG GT 63 S.
// Emitters sit on the four outlet markers of the prepared model (inside each
// tailpipe ring) and point straight back. Overrun/shift flames are only
// emitted when MercedesAmgGt63EngineAudio fires an audible backfire, so every
// flame has a matching crackle. Nitro follows VehicleNitro.IsBoosting, the
// same flag that adds torque and plays the nitro sound.
[DefaultExecutionOrder(110)]
[RequireComponent(typeof(PrototypeCarController))]
public sealed class MercedesAmgGt63Exhaust : MonoBehaviour
{
    PrototypeCarController car;
    VillaVehicleSelection selection;
    VehicleNitro nitro;
    MercedesAmgGt63EngineAudio engine;
    PrototypeFollowCamera follow;
    Transform model;
    readonly List<Transform> outlets = new List<Transform>();
    readonly List<ParticleSystem> flames = new List<ParticleSystem>(), nitroCore = new List<ParticleSystem>(),
        nitroShell = new List<ParticleSystem>(), smoke = new List<ParticleSystem>();
    readonly List<Object> owned = new List<Object>();
    Light flash, nitroLight;
    float flashUntil, flashPeak, nitroOnset, nitroLevel;
    bool wasBoosting;
    Material flameMaterial, smokeMaterial;
    Texture2D flameTexture, smokeTexture;
    public int FlameCount { get; private set; }
    public int NitroActivations { get; private set; }
    public int OutletCount => outlets.Count;
    public IReadOnlyList<Transform> Outlets => outlets;

    public static void Ensure(GameObject car)
    {
        if (car.GetComponent<MercedesAmgGt63Exhaust>() == null) car.AddComponent<MercedesAmgGt63Exhaust>();
    }

    void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        selection = GetComponent<VillaVehicleSelection>();
        nitro = GetComponent<VehicleNitro>();
    }

    void OnEnable() { Bind(); }
    void Bind()
    {
        if (engine == null) engine = GetComponent<MercedesAmgGt63EngineAudio>();
        if (engine != null) { engine.FlameBackfire -= OnBackfire; engine.FlameBackfire += OnBackfire; }
    }

    void OnDisable()
    {
        if (engine != null) engine.FlameBackfire -= OnBackfire;
        Clear();
    }

    void Update()
    {
        if (engine == null) Bind();
        if (nitro == null) nitro = GetComponent<VehicleNitro>();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (follow == null) follow = FindFirstObjectByType<PrototypeFollowCamera>();
        bool selected = selection != null && selection.ActiveVehicleId == MercedesAmgGt63Visuals.Id;
        Transform current = selected ? transform.Find("Selected car - " + MercedesAmgGt63Visuals.Id) : null;
        if (current != model) { Clear(); model = current; if (model != null) Build(); }
        if (model == null) return;

        bool paused = Time.timeScale <= 0f || NeonPauseMenu.IsPaused;
        bool boosting = !paused && nitro != null && nitro.isActiveAndEnabled && nitro.IsBoosting;
        if (boosting && !wasBoosting) { nitroOnset = Time.time; NitroActivations++; foreach (var p in nitroCore) p.Emit(6); }
        wasBoosting = boosting;
        float throttle = Mathf.Clamp01(car.ThrottleInput);
        float rpm01 = Mathf.InverseLerp(1500f, Mathf.Max(2000f, car.MaxEngineRpm), car.EngineRpm);
        float onset = boosting ? Mathf.Clamp01(1f - (Time.time - nitroOnset) / .35f) : 0f;
        float target = boosting ? Mathf.Lerp(.65f, 1f, throttle) * Mathf.Lerp(.85f, 1.05f, rpm01) + .35f * onset : 0f;
        nitroLevel = Mathf.MoveTowards(nitroLevel, target, Time.deltaTime * (target > nitroLevel ? 12f : 6f));
        float speed = Mathf.Abs(car.SpeedKmh);
        float flicker = .82f + .18f * Mathf.PerlinNoise(Time.time * 23f, .37f);
        for (int i = 0; i < nitroCore.Count; i++)
        {
            var emission = nitroCore[i].emission; emission.rateOverTime = 120f * nitroLevel * flicker;
            var e2 = nitroShell[i].emission; e2.rateOverTime = 28f * nitroLevel;
            var main = nitroCore[i].main; main.startSpeed = new ParticleSystem.MinMaxCurve(2.6f + 1.2f * nitroLevel, 3.8f + 1.6f * nitroLevel);
            // Faster driving stretches the jet back along the airflow.
            var r = nitroCore[i].GetComponent<ParticleSystemRenderer>(); r.lengthScale = 1.0f + speed / 240f;
            if (nitroLevel > .02f && !nitroCore[i].isPlaying) { nitroCore[i].Play(); nitroShell[i].Play(); }
            if (nitroLevel <= .02f && nitroCore[i].isPlaying) { nitroCore[i].Stop(true, ParticleSystemStopBehavior.StopEmitting); nitroShell[i].Stop(true, ParticleSystemStopBehavior.StopEmitting); }
        }
        if (nitroLight != null)
        {
            nitroLight.intensity = nitroLevel * (1.1f + .6f * flicker);
            nitroLight.enabled = nitroLevel > .02f;
        }
        if (flash != null)
        {
            float k = Mathf.Clamp01((flashUntil - Time.time) / .12f);
            flash.intensity = flashPeak * k * k;
            flash.enabled = flash.intensity > .02f;
        }
    }

    // Diagnostics only (NeonAmgGt63WindowsQa): the same path as an audible backfire.
    internal void QaFlame(float strength) => OnBackfire(strength);

    void OnBackfire(float strength)
    {
        if (model == null || flames.Count == 0) return;
        if (Time.timeScale <= 0f || NeonPauseMenu.IsPaused) return;
        // Both banks usually fire; a weak pop may light only one pipe per side.
        int mask = strength > .7f ? 15 : Random.value < .5f ? 0b1001 : 0b0110;
        if (strength > .45f && Random.value < .5f) mask = 15;
        for (int i = 0; i < flames.Count; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            flames[i].Emit(Mathf.RoundToInt(Mathf.Lerp(6f, 14f, strength)));
        }
        flashPeak = Mathf.Lerp(3.5f, 8f, strength); flashUntil = Time.time + .12f;
        FlameCount++;
    }

    void Build()
    {
        outlets.Clear();
        for (int i = 0; i < 4; i++)
        {
            Transform marker = null;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) if (t.name == "AMG_Exhaust_" + i) { marker = t; break; }
            if (marker == null)
            {
                var go = new GameObject("AMG GT 63 S exhaust outlet " + i); go.transform.SetParent(transform, false);
                go.transform.localPosition = MercedesAmgGt63Visuals.OutletPositions(MercedesAmgGt63Visuals.DefaultBodyOffset)[i];
                owned.Add(go); marker = go.transform;
            }
            outlets.Add(marker);
        }
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) { Debug.LogWarning("AMG GT 63 S exhaust: particle shader unavailable"); return; }
        flameTexture = FlameTexture(); smokeTexture = SmokeTexture();
        flameMaterial = ParticleMaterial(shader, flameTexture, true); smokeMaterial = ParticleMaterial(shader, smokeTexture, false);
        owned.Add(flameTexture); owned.Add(smokeTexture); owned.Add(flameMaterial); owned.Add(smokeMaterial);
        for (int i = 0; i < outlets.Count; i++)
        {
            flames.Add(Emitter(outlets[i], "overrun flame", flameMaterial, false, .05f, .11f, 3.2f, 5.6f, .065f, .12f, 64,
                new[] { new GradientColorKey(new Color(.75f, .85f, 1f), 0f), new GradientColorKey(new Color(1f, .62f, .16f), .25f), new GradientColorKey(new Color(.9f, .22f, .03f), .7f), new GradientColorKey(new Color(.35f, .05f, .01f), 1f) },
                new[] { new GradientAlphaKey(.9f, 0f), new GradientAlphaKey(.75f, .45f), new GradientAlphaKey(0f, 1f) }, 1.7f));
            nitroCore.Add(Emitter(outlets[i], "nitro core", flameMaterial, true, .05f, .10f, 3f, 4.5f, .045f, .075f, 70,
                new[] { new GradientColorKey(new Color(.92f, .98f, 1f), 0f), new GradientColorKey(new Color(.35f, .62f, 1f), .35f), new GradientColorKey(new Color(.18f, .20f, .95f), 1f) },
                new[] { new GradientAlphaKey(.95f, 0f), new GradientAlphaKey(.8f, .3f), new GradientAlphaKey(0f, 1f) }, 1.5f));
            nitroShell.Add(Emitter(outlets[i], "nitro envelope", flameMaterial, true, .06f, .12f, 2f, 3.2f, .07f, .11f, 30,
                new[] { new GradientColorKey(new Color(.45f, .55f, 1f), 0f), new GradientColorKey(new Color(.25f, .30f, .95f), .5f), new GradientColorKey(new Color(.20f, .15f, .60f), 1f) },
                new[] { new GradientAlphaKey(.22f, 0f), new GradientAlphaKey(.14f, .5f), new GradientAlphaKey(0f, 1f) }, 1.0f));
            var s = Emitter(outlets[i], "backfire smoke", smokeMaterial, false, .5f, .9f, .6f, 1.2f, .14f, .26f, 12,
                new[] { new GradientColorKey(new Color(.25f, .25f, .27f), 0f), new GradientColorKey(new Color(.4f, .4f, .42f), 1f) },
                new[] { new GradientAlphaKey(.22f, 0f), new GradientAlphaKey(0f, 1f) }, 0f);
            var sm = s.main; sm.simulationSpace = ParticleSystemSimulationSpace.World;
            s.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
            smoke.Add(s);
        }
        Vector3 centre = Vector3.zero; foreach (var o in outlets) centre += transform.InverseTransformPoint(o.position); centre /= outlets.Count;
        flash = PointLight("AMG GT 63 S backfire glow", centre + new Vector3(0f, .05f, -.25f), new Color(1f, .55f, .2f), 3.5f);
        nitroLight = PointLight("AMG GT 63 S nitro glow", centre + new Vector3(0f, .05f, -.30f), new Color(.45f, .58f, 1f), 3f);
    }

    ParticleSystem Emitter(Transform outlet, string label, Material material, bool loop, float lifeMin, float lifeMax, float speedMin, float speedMax,
        float sizeMin, float sizeMax, int max, GradientColorKey[] colours, GradientAlphaKey[] alphas, float stretch)
    {
        var go = new GameObject("AMG GT 63 S " + label); go.transform.SetParent(outlet, false);
        go.transform.rotation = transform.rotation * Quaternion.Euler(-2f, 180f, 0f);
        owned.Add(go);
        var p = go.AddComponent<ParticleSystem>();
        p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = p.main; main.playOnAwake = false; main.loop = loop; main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = max;
        var emission = p.emission; emission.rateOverTime = 0f;
        var shape = p.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 6f; shape.radius = .022f;
        var col = p.colorOverLifetime; col.enabled = true;
        var gradient = new Gradient(); gradient.SetKeys(colours, alphas); col.color = gradient;
        var size = p.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .55f), new Keyframe(.3f, 1f), new Keyframe(1f, .3f)));
        var r = p.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        if (stretch > 0f) { r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = stretch; r.velocityScale = .04f; }
        return p;
    }

    Light PointLight(string name, Vector3 local, Color colour, float range)
    {
        var go = new GameObject(name); go.transform.SetParent(transform, false); go.transform.localPosition = local;
        owned.Add(go);
        var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = colour; l.range = range; l.intensity = 0f;
        l.shadows = LightShadows.None; l.enabled = false; l.renderMode = LightRenderMode.ForcePixel;
        return l;
    }

    static Material ParticleMaterial(Shader shader, Texture2D texture, bool additive)
    {
        var m = new Material(shader) { name = additive ? "AMG GT 63 S flame" : "AMG GT 63 S exhaust smoke" };
        m.SetTexture("_BaseMap", texture); m.SetTexture("_MainTex", texture);
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", additive ? 1f : 0f);
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", additive ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = (int)RenderQueue.Transparent;
        return m;
    }

    static Texture2D FlameTexture()
    {
        const int n = 64; var t = new Texture2D(n, n, TextureFormat.RGBA32, false, true) { name = "AMG flame sprite", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float dx = (x + .5f) / n * 2f - 1f, dy = (y + .5f) / n * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
            float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - r) / .45f));
            float wisp = .55f + .45f * Mathf.PerlinNoise(x * .13f + 3.1f, y * .17f + 8.7f);
            float a = env * Mathf.Clamp01(.35f * wisp + .65f * Mathf.Pow(Mathf.Clamp01(1f - r), 1.8f));
            px[y * n + x] = new Color(a, a, a, a);
        }
        t.SetPixels32(px); t.Apply(false, true); return t;
    }

    static Texture2D SmokeTexture()
    {
        const int n = 64; var t = new Texture2D(n, n, TextureFormat.RGBA32, false, true) { name = "AMG smoke sprite", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float dx = (x + .5f) / n * 2f - 1f, dy = (y + .5f) / n * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - r)) * (.6f + .4f * Mathf.PerlinNoise(x * .09f, y * .09f));
            px[y * n + x] = new Color(1f, 1f, 1f, a);
        }
        t.SetPixels32(px); t.Apply(false, true); return t;
    }

    void Clear()
    {
        foreach (var o in owned) if (o != null) Destroy(o);
        owned.Clear(); flames.Clear(); nitroCore.Clear(); nitroShell.Clear(); smoke.Clear(); outlets.Clear();
        flash = nitroLight = null; model = null; wasBoosting = false; nitroLevel = 0f;
    }
}
