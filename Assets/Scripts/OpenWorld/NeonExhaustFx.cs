using UnityEngine;
using UnityEngine.Rendering;

// Layered exhaust effects shared by every vehicle (the AMG GT 63 S gets the
// same layers through NeonExhaustFxAmgLayers; its own file stays hash-pinned).
//
// Overrun flame : animated turbulent flame tongues (4x4 flipbook + noise), a
//                 white-hot core, a short muzzle flash, gravity sparks and a
//                 faint smoke puff.
// Nitro jet     : bright plasma core, flickering blue envelope, shock diamonds
//                 (stationary bright nodes in the jet), ignition flash and
//                 blue sparks.
// Positions come from VehicleNitro.ExhaustOutletPositions; PipeScale fits the
// layers to each car's real tailpipe diameter. Textures and materials are
// generated once and shared by all vehicles.
internal static class NeonExhaustFx
{
    internal static readonly Color FlashColour = new Color(1f, .55f, .2f), NitroGlowColour = new Color(.45f, .58f, 1f);
    internal const float FlashRange = 3.5f, NitroGlowRange = 3f, FlashSeconds = .075f;
    internal static readonly Quaternion Rearward = Quaternion.Euler(-2f, 180f, 0f);

    internal sealed class FlameRig
    {
        internal GameObject root;
        internal ParticleSystem body, core, flash, embers, smoke;
        internal float scale = 1f;
    }

    internal sealed class NitroRig
    {
        internal GameObject root;
        internal ParticleSystem core, envelope, diamonds, flash, sparks;
        internal float scale = 1f;
    }

    // Tailpipe diameter relative to the AMG GT 63 S round quad pipes.
    internal static float PipeScale(string id)
    {
        switch (id)
        {
            case "bugatti_chiron": return .85f;            // four small pipes inside the centre grille
            case "porsche_911_turbo_s": return .92f;       // two oval outlets, measured as pairs
            case "bmw_m4_g82": return 1.05f;               // 100 mm quad pipes
            case "nissan_gtr_r35_nismo": return 1.05f;     // titanium quad pipes
            case "porsche_911_gt3_rs_992": return 1.1f;    // central twin pipes
            case "audi_r8_v10_gt": return 1.2f;            // two large oval pipes
            case "toyota_supra_a80": return 1.2f;          // single large muffler outlet
            case "porsche_911_gt2_rs": return 1.25f;       // two large titanium pipes
            case "lamborghini_svj": return 1.3f;           // two high central race pipes
            case "nissan_skyline_rb26": return 1.3f;       // single large tuned tailpipe
            default: return 1f;
        }
    }

    // Both banks usually fire; a weak pop may light only one pipe per side.
    // Two-pipe cars pick one side, a single pipe always fires.
    internal static int FlameMask(int count, float strength)
    {
        int all = (1 << count) - 1;
        if (count <= 1) return all;
        if (strength > .7f || (strength > .45f && Random.value < .5f)) return all;
        if (count == 4) return Random.value < .5f ? 0b1001 : 0b0110;
        if (count == 2) return Random.value < .5f ? 0b01 : 0b10;
        int mask = 0;
        for (int i = 0; i < count; i++) if (Random.value < .5f) mask |= 1 << i;
        return mask == 0 ? all : mask;
    }

    // ------------------------------------------------------------------ flame

    // withBody=false builds only the extra layers (the AMG brings its own body).
    internal static FlameRig BuildFlame(Transform parent, Vector3 local, Quaternion rotation, string name, float scale, bool withBody)
    {
        var rig = new FlameRig { scale = scale };
        Transform holder;
        if (withBody)
        {
            rig.body = Emitter(parent, local, rotation, name, FlameMaterial, .05f, .11f, 3.2f, 5.6f, .065f * scale, .12f * scale, 64,
                FlameGradient(), ParticleSystemRenderMode.Stretch, 1.7f, .04f, false, 6f, .022f * scale);
            UpgradeFlameBody(rig.body, .35f);
            rig.root = rig.body.gameObject; holder = rig.root.transform;
        }
        else
        {
            rig.root = new GameObject(name); rig.root.transform.SetParent(parent, false);
            rig.root.transform.localPosition = local; rig.root.transform.localRotation = rotation;
            holder = rig.root.transform;
        }
        rig.core = Emitter(holder, Vector3.zero, Quaternion.identity, "Flame core", GlowMaterial, .03f, .06f, 2.6f, 4.2f, .035f * scale, .06f * scale, 40,
            Gradient(new[] { K(1f, .98f, .9f, 0f), K(1f, .85f, .45f, .35f), K(1f, .45f, .1f, 1f) }, new[] { A(1f, 0f), A(.8f, .4f), A(0f, 1f) }),
            ParticleSystemRenderMode.Stretch, 1.3f, .03f, false, 4f, .012f * scale);
        rig.flash = Emitter(holder, new Vector3(0f, 0f, .02f), Quaternion.identity, "Flame flash", GlowMaterial, .045f, .07f, 0f, 0f, .2f * scale, .28f * scale, 4,
            Gradient(new[] { K(1f, .9f, .65f, 0f), K(1f, .55f, .18f, 1f) }, new[] { A(.85f, 0f), A(0f, 1f) }),
            ParticleSystemRenderMode.Billboard, 0f, 0f, false, 0f, 0f);
        SizeCurve(rig.flash, 1f, .75f, .5f);
        rig.embers = Emitter(holder, Vector3.zero, Quaternion.identity, "Flame embers", SparkMaterial, .22f, .45f, 1.6f, 4.2f, .009f, .016f, 48,
            Gradient(new[] { K(1f, .95f, .7f, 0f), K(1f, .55f, .12f, .4f), K(.8f, .15f, .02f, 1f) }, new[] { A(1f, 0f), A(.9f, .5f), A(0f, 1f) }),
            ParticleSystemRenderMode.Stretch, 1f, .025f, true, 16f, .02f * scale);
        var em = rig.embers.main; em.gravityModifier = .35f;
        SizeCurve(rig.embers, 1f, .8f, .2f);
        rig.smoke = Emitter(holder, new Vector3(0f, 0f, .05f), Quaternion.identity, "Flame smoke", SmokeMaterial, .55f, .95f, .35f, .8f, .09f * scale, .14f * scale, 16,
            Gradient(new[] { K(.32f, .31f, .3f, 0f), K(.45f, .45f, .46f, 1f) }, new[] { A(0f, 0f), A(.16f, .15f), A(0f, 1f) }),
            ParticleSystemRenderMode.Billboard, 0f, 0f, true, 12f, .02f * scale);
        SizeCurve(rig.smoke, 1f, 2.2f, 3.2f);
        var sm = rig.smoke.main; sm.gravityModifier = -.04f;
        foreach (var p in new[] { rig.body, rig.core, rig.flash, rig.embers, rig.smoke }) if (p != null) p.Play(false);
        return rig;
    }

    // One overrun pop on one pipe; sizeScale carries engine character / tuning.
    internal static void Pop(FlameRig rig, float strength, float sizeScale)
    {
        if (rig == null || rig.root == null) return;
        int count = Mathf.RoundToInt(Mathf.Lerp(6f, 14f, strength));
        float s = rig.scale * sizeScale;
        if (rig.body != null)
        {
            var main = rig.body.main; main.startSize = new ParticleSystem.MinMaxCurve(.065f * s, .12f * s);
            rig.body.Emit(count);
        }
        rig.core.Emit(Mathf.Max(3, Mathf.RoundToInt(count * .6f)));
        rig.flash.Emit(1);
        int embers = strength > .8f ? Random.Range(3, 9) : Random.Range(0, 3);
        if (embers > 0) rig.embers.Emit(embers);
        rig.smoke.Emit(strength > .6f ? 2 : 1);
    }

    internal static void ClearFlame(FlameRig rig)
    {
        if (rig == null || rig.root == null) return;
        foreach (var p in new[] { rig.body, rig.core, rig.flash, rig.embers, rig.smoke }) if (p != null) p.Clear(false);
    }

    // ------------------------------------------------------------------ nitro

    // withJet=false builds only the extra layers (the AMG brings core/envelope).
    internal static NitroRig BuildNitro(Transform parent, Vector3 local, Quaternion rotation, string name, float scale, bool withJet)
    {
        var rig = new NitroRig { scale = scale };
        Transform holder;
        if (withJet)
        {
            rig.core = Emitter(parent, local, rotation, name, GlowMaterial, .05f, .10f, 3f, 4.5f, .045f * scale, .075f * scale, 70,
                Gradient(new[] { K(.95f, .99f, 1f, 0f), K(.45f, .75f, 1f, .3f), K(.18f, .22f, .95f, 1f) }, new[] { A(1f, 0f), A(.85f, .3f), A(0f, 1f) }),
                ParticleSystemRenderMode.Stretch, 1.5f, .04f, false, 5f, .02f * scale);
            rig.root = rig.core.gameObject; holder = rig.root.transform;
            rig.envelope = Emitter(holder, Vector3.zero, Quaternion.identity, "Nitro envelope", FlameMaterial, .06f, .13f, 2f, 3.2f, .07f * scale, .115f * scale, 36,
                Gradient(new[] { K(.5f, .62f, 1f, 0f), K(.28f, .32f, .98f, .45f), K(.32f, .14f, .7f, 1f) }, new[] { A(.3f, 0f), A(.18f, .5f), A(0f, 1f) }),
                ParticleSystemRenderMode.Stretch, 1f, .04f, false, 7f, .024f * scale);
            UpgradeFlameBody(rig.envelope, .3f);
        }
        else
        {
            rig.root = new GameObject(name); rig.root.transform.SetParent(parent, false);
            rig.root.transform.localPosition = local; rig.root.transform.localRotation = rotation;
            holder = rig.root.transform;
        }
        rig.diamonds = Emitter(holder, Vector3.zero, Quaternion.identity, "Nitro shock diamonds", GlowMaterial, .04f, .04f, 0f, 0f, .04f, .04f, 96,
            Gradient(new[] { K(1f, 1f, 1f, 0f), K(.85f, .92f, 1f, 1f) }, new[] { A(1f, 0f), A(.6f, .5f), A(0f, 1f) }),
            ParticleSystemRenderMode.Billboard, 0f, 0f, false, 0f, 0f);
        SizeCurve(rig.diamonds, 1f, 1f, .8f);
        rig.flash = Emitter(holder, new Vector3(0f, 0f, .03f), Quaternion.identity, "Nitro ignition", GlowMaterial, .07f, .1f, 0f, 0f, .26f * scale, .34f * scale, 4,
            Gradient(new[] { K(.85f, .95f, 1f, 0f), K(.35f, .5f, 1f, 1f) }, new[] { A(.9f, 0f), A(0f, 1f) }),
            ParticleSystemRenderMode.Billboard, 0f, 0f, false, 0f, 0f);
        SizeCurve(rig.flash, .7f, 1f, .6f);
        rig.sparks = Emitter(holder, Vector3.zero, Quaternion.identity, "Nitro sparks", SparkMaterial, .12f, .28f, 3f, 6.5f, .007f, .013f, 64,
            Gradient(new[] { K(.9f, .97f, 1f, 0f), K(.4f, .65f, 1f, .4f), K(.25f, .3f, 1f, 1f) }, new[] { A(1f, 0f), A(.8f, .5f), A(0f, 1f) }),
            ParticleSystemRenderMode.Stretch, 1f, .03f, true, 9f, .018f * scale);
        SizeCurve(rig.sparks, 1f, .8f, .3f);
        foreach (var p in new[] { rig.core, rig.envelope, rig.diamonds, rig.flash, rig.sparks }) if (p != null) p.Play(false);
        if (rig.core != null) rig.core.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (withJet) DriveNitro(rig, .85f, 1f, 0f, false);
        return rig;
    }

    // Burst when the bottle opens.
    internal static void IgniteNitro(NitroRig rig)
    {
        if (rig == null || rig.root == null) return;
        if (rig.core != null) rig.core.Emit(6);
        rig.flash.Emit(1);
        rig.sparks.Emit(Random.Range(6, 11));
    }

    // Per frame while boosting: throttle/rpm level, speed stretches the jet;
    // emitDiamonds=false only sets rates (used at build time).
    internal static void DriveNitro(NitroRig rig, float level, float flicker, float speedKmh, bool emitDiamonds = true)
    {
        if (rig == null || rig.root == null) return;
        float speed = Mathf.Abs(speedKmh);
        if (rig.core != null)
        {
            var emission = rig.core.emission; emission.rateOverTime = 120f * level * flicker;
            var main = rig.core.main; main.startSpeed = new ParticleSystem.MinMaxCurve(2.6f + 1.2f * level, 3.8f + 1.6f * level);
            rig.core.GetComponent<ParticleSystemRenderer>().lengthScale = 1.5f * (1.0f + speed / 240f);
        }
        if (rig.envelope != null) { var e2 = rig.envelope.emission; e2.rateOverTime = 30f * level; }
        var e3 = rig.sparks.emission; e3.rateOverTime = 14f * level;
        if (!emitDiamonds || level <= .05f) return;
        float stretch = 1f + speed / 400f;
        // White-hot throat right at the nozzle and a soft blue plume around
        // the jet give it body; four stationary shock diamonds sit behind it.
        Glint(rig, .012f, .12f * rig.scale * Mathf.Lerp(.8f, 1.1f, level) * flicker, new Color(.72f, .86f, 1f, .9f));
        Glint(rig, .15f * rig.scale * stretch, .3f * rig.scale * level, new Color(.32f, .46f, 1f, .2f * flicker));
        float spacing = Mathf.Lerp(.055f, .075f, level) * rig.scale * stretch;
        for (int i = 0; i < 4; i++)
        {
            float fade = 1f - i * .2f;
            Glint(rig, spacing * (i + 1), .068f * rig.scale * fade * Mathf.Lerp(.7f, 1.05f, level) * Random.Range(.85f, 1.1f),
                new Color(.88f, .95f, 1f, Mathf.Clamp01(.95f * fade * flicker)));
        }
    }

    // One short-lived stationary glow inside the jet (local space, no motion).
    static void Glint(NitroRig rig, float distance, float size, Color colour)
    {
        var p = new ParticleSystem.EmitParams
        {
            position = new Vector3(0f, 0f, distance), velocity = Vector3.zero,
            startSize = size, startLifetime = .04f, startColor = colour, applyShapeToPosition = false
        };
        rig.diamonds.Emit(p, 1);
    }

    internal static void StopNitro(NitroRig rig)
    {
        if (rig == null || rig.root == null) return;
        var e3 = rig.sparks.emission; e3.rateOverTime = 0f;
        if (rig.core != null && rig.core.isPlaying) rig.core.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    // ------------------------------------------------------------- utilities

    // Turbulent animated flame tongues for a body or envelope (also applied
    // to the AMG's own systems so every car shows the same quality).
    internal static void UpgradeFlameBody(ParticleSystem p, float turbulence)
    {
        if (p == null) return;
        var r = p.GetComponent<ParticleSystemRenderer>();
        if (FlameMaterial != null) r.sharedMaterial = FlameMaterial;
        var sheet = p.textureSheetAnimation; sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid; sheet.numTilesX = 4; sheet.numTilesY = 4;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 15f);
        sheet.cycleCount = 1;
        var noise = p.noise; noise.enabled = true; noise.strength = turbulence; noise.frequency = 3.5f;
        noise.scrollSpeed = 2f; noise.damping = true; noise.quality = ParticleSystemNoiseQuality.Medium; noise.octaveCount = 2;
        var rot = p.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
    }

    internal static Gradient FlameGradient() => Gradient(
        new[] { K(.78f, .87f, 1f, 0f), K(1f, .86f, .5f, .12f), K(1f, .58f, .14f, .3f), K(.92f, .24f, .03f, .65f), K(.32f, .05f, .01f, 1f) },
        new[] { A(.95f, 0f), A(.85f, .35f), A(.55f, .65f), A(0f, 1f) });

    internal static Vector3 GlowPosition(Vector3[] outlets, float back)
    {
        Vector3 centre = Vector3.zero;
        foreach (var o in outlets) centre += o;
        return centre / Mathf.Max(1, outlets.Length) + new Vector3(0f, .05f, -back);
    }

    internal static Light Glow(Transform car, string name, Vector3 local, Color colour, float range)
    {
        var go = new GameObject(name); go.transform.SetParent(car, false); go.transform.localPosition = local;
        var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = colour; l.range = range; l.intensity = 0f;
        l.shadows = LightShadows.None; l.enabled = false; l.renderMode = LightRenderMode.ForcePixel;
        return l;
    }

    static ParticleSystem Emitter(Transform parent, Vector3 local, Quaternion rotation, string name, Material material,
        float lifeMin, float lifeMax, float speedMin, float speedMax, float sizeMin, float sizeMax, int max, Gradient colour,
        ParticleSystemRenderMode mode, float lengthScale, float velocityScale, bool world, float coneAngle, float radius)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.transform.localPosition = local; go.transform.localRotation = rotation;
        var p = go.AddComponent<ParticleSystem>();
        p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = p.main; main.playOnAwake = false; main.loop = true; main.duration = 1f;
        main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = max;
        var emission = p.emission; emission.rateOverTime = 0f;
        var shape = p.shape;
        if (radius > 0f || coneAngle > 0f) { shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = coneAngle; shape.radius = Mathf.Max(.001f, radius); }
        else shape.enabled = false;
        var col = p.colorOverLifetime; col.enabled = true; col.color = colour;
        SizeCurve(p, .55f, 1f, .3f);
        var r = p.GetComponent<ParticleSystemRenderer>();
        if (material != null) r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        r.renderMode = mode;
        if (mode == ParticleSystemRenderMode.Stretch) { r.lengthScale = lengthScale; r.velocityScale = velocityScale; }
        return p;
    }

    static void SizeCurve(ParticleSystem p, float start, float mid, float end)
    {
        var size = p.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, start), new Keyframe(.3f, mid), new Keyframe(1f, end)));
    }

    static GradientColorKey K(float r, float g, float b, float t) => new GradientColorKey(new Color(r, g, b), t);
    static GradientAlphaKey A(float a, float t) => new GradientAlphaKey(a, t);
    static Gradient Gradient(GradientColorKey[] c, GradientAlphaKey[] a) { var g = new Gradient(); g.SetKeys(c, a); return g; }

    // --------------------------------------------- shared textures/materials

    static Material flameMaterial, glowMaterial, sparkMaterial, smokeMaterial;
    internal static Material FlameMaterial => flameMaterial != null ? flameMaterial : flameMaterial = Make("Exhaust flame flipbook", FlameFlipbook(), true, 3.4f);
    internal static Material GlowMaterial => glowMaterial != null ? glowMaterial : glowMaterial = Make("Exhaust glow", RadialTexture("Exhaust glow sprite", 64, 2.6f, 0f), true, 3.2f);
    internal static Material SparkMaterial => sparkMaterial != null ? sparkMaterial : sparkMaterial = Make("Exhaust spark", RadialTexture("Exhaust spark sprite", 32, 5f, 0f), true);
    internal static Material SmokeMaterial => smokeMaterial != null ? smokeMaterial : smokeMaterial = Make("Exhaust smoke", RadialTexture("Exhaust smoke sprite", 64, 1.4f, .45f), false);

    static Material Make(string name, Texture2D texture, bool additive, float radiance = 1f)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null) return null;
        var m = new Material(shader) { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset };
        // Particle vertex colours are UNorm. Multiply in the unlit shader after
        // vertex colour interpolation, leaving texture alpha and smoke intact.
        if (radiance != 1f)
            m.SetVector(m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", new Vector4(radiance, radiance, radiance, 1));
        m.SetTexture("_BaseMap", texture); m.SetTexture("_MainTex", texture);
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", additive ? 1f : 0f);
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", additive ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = (int)RenderQueue.Transparent;
        return m;
    }

    // 4x4 frames of 64 px: soft blobs with drifting fractal noise, so each
    // particle animates through its own flickering flame shape.
    static Texture2D FlameFlipbook()
    {
        const int cell = 64, tiles = 4, n = cell * tiles;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true)
        { name = "Exhaust flame flipbook", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontUnloadUnusedAsset };
        var px = new Color32[n * n];
        for (int f = 0; f < tiles * tiles; f++)
        {
            int ox = (f % tiles) * cell, oy = (tiles - 1 - f / tiles) * cell;
            float phase = f * .37f;
            for (int y = 0; y < cell; y++) for (int x = 0; x < cell; x++)
            {
                float dx = (x + .5f) / cell * 2f - 1f, dy = (y + .5f) / cell * 2f - 1f;
                // Warp the radius with noise so the outline breaks into tongues.
                float warp = Fbm(dx * 1.6f + phase, dy * 1.6f - phase * 1.7f, 3) - .5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) + warp * .45f;
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - r) / .5f));
                float detail = Fbm(dx * 3.5f - phase * 2.1f, dy * 3.5f + phase, 4);
                float core = Mathf.Pow(Mathf.Clamp01(1f - r), 1.6f);
                float a = env * Mathf.Clamp01(.25f + .55f * detail + .55f * core);
                a = Mathf.Clamp01(a * 1.1f);
                px[(oy + y) * n + ox + x] = new Color(a, a, a, a);
            }
        }
        t.SetPixels32(px); t.Apply(true, true); return t;
    }

    static Texture2D RadialTexture(string name, int n, float falloff, float noise)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true)
        { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontUnloadUnusedAsset };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float dx = (x + .5f) / n * 2f - 1f, dy = (y + .5f) / n * 2f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Pow(Mathf.Clamp01(1f - r), falloff);
            if (noise > 0f) a *= 1f - noise + noise * Fbm(dx * 2.5f + 4.1f, dy * 2.5f + 1.3f, 4);
            // Additive sprites keep colour = alpha (dark transparent edges);
            // the alpha-blended smoke stays white and is tinted by the gradient.
            px[y * n + x] = noise > 0f ? new Color(1f, 1f, 1f, a) : new Color(a, a, a, a);
        }
        t.SetPixels32(px); t.Apply(true, true); return t;
    }

    static float Fbm(float x, float y, int octaves)
    {
        float sum = 0f, amp = .5f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amp * Mathf.PerlinNoise(x + 13.7f * i, y + 7.3f * i);
            norm += amp; x *= 2f; y *= 2f; amp *= .5f;
        }
        return sum / norm;
    }
}
