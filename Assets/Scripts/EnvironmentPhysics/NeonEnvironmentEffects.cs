using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Scene-owned, bounded impact feedback. Clips and particle resources are shared
/// by eight reusable voices and released with the scene; no persistent objects or assets.</summary>
[DisallowMultipleComponent]
public sealed class NeonEnvironmentEffects : MonoBehaviour
{
    private const int Capacity = 8;
    private const int SampleRate = 24000;
    private static NeonEnvironmentEffects instance;
    private readonly AudioSource[] voices = new AudioSource[Capacity];
    private readonly ParticleSystem[] particles = new ParticleSystem[Capacity];
    private readonly float[] availableAt = new float[Capacity];
    private readonly AudioClip[] clips = new AudioClip[4];
    private Material particleMaterial;
    private Texture2D particleTexture;
    private int sequence;
    private bool initialized;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { instance = null; }

    public static void Emit(NeonEnvironmentProp.Surface surface, Vector3 position,
        Vector3 direction, float intensity, bool sparks)
    {
        if (!Application.isPlaying || !Finite(position) || !Finite(direction) ||
            float.IsNaN(intensity) || float.IsInfinity(intensity)) return;
        if (instance == null)
        {
            // Also recover an existing scene-owned pool when domain reload is disabled.
            instance = FindFirstObjectByType<NeonEnvironmentEffects>();
            if (instance == null)
                instance = new GameObject("Environment impact effects (pooled)").AddComponent<NeonEnvironmentEffects>();
        }
        instance.Play(surface, position, direction, Mathf.Clamp01(intensity), sparks);
    }

    private static bool Finite(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z) &&
            !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);
    }

    private void Awake() { if (instance == null) instance = this; }

    public static void Prewarm()
    {
        if(!Application.isPlaying)return;
        if(instance==null)instance=new GameObject("Environment impact effects (pooled)").AddComponent<NeonEnvironmentEffects>();
        instance.Initialize();
    }

    private void Initialize()
    {
        if (initialized) return;
        initialized = true;
        for (int i = 0; i < clips.Length; i++) clips[i] = MakeClip((NeonEnvironmentProp.Surface)i);
        bool render = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
        if (render) CreateParticleMaterial();
        for (int i = 0; i < Capacity; i++)
        {
            var voice = new GameObject("Impact voice " + i);
            voice.transform.SetParent(transform, false);
            var audio = voice.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.loop = false;
            audio.spatialBlend = 1f;
            audio.dopplerLevel = 0f;
            audio.minDistance = 3f;
            audio.maxDistance = 48f;
            audio.rolloffMode = AudioRolloffMode.Logarithmic;
            audio.priority = 160;
            voices[i] = audio;
            if (particleMaterial == null) continue;
            var effect = new GameObject("Impact particles " + i);
            effect.transform.SetParent(voice.transform, false);
            var ps = effect.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.maxParticles = 24;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = .7f;
            main.startSpeed = 0f;
            main.gravityModifier = .35f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var fading = ps.colorOverLifetime;
            fading.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.65f, .3f), new GradientAlphaKey(0f, 1f) });
            fading.color = gradient;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = particleMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            particles[i] = ps;
        }
    }

    private void Play(NeonEnvironmentProp.Surface surface, Vector3 position, Vector3 direction, float intensity, bool sparks)
    {
        Initialize();
        int slot = 0;
        for (int i = 0; i < Capacity; i++)
        {
            if (availableAt[i] <= Time.time) { slot = i; break; }
            if (availableAt[i] < availableAt[slot]) slot = i;
        }
        var source = voices[slot];
        source.Stop();
        source.transform.position = position;
        source.clip = clips[Mathf.Clamp((int)surface, 0, clips.Length - 1)];
        sequence++;
        source.pitch = .92f + (sequence % 7) * .025f;
        source.volume = Mathf.Lerp(.10f, .38f, intensity);
        source.Play();
        availableAt[slot] = Time.time + 1f;
        var ps = particles[slot];
        if (ps == null) return;
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ps.Play();
        Vector3 forward = direction.sqrMagnitude > .001f ? direction.normalized : Vector3.up;
        Vector3 side = Vector3.Cross(forward, Vector3.up);
        if (side.sqrMagnitude < .01f) side = Vector3.right;
        side.Normalize();
        Color dust = surface == NeonEnvironmentProp.Surface.Wood
            ? new Color(.45f, .34f, .23f, .23f) : new Color(.48f, .47f, .43f, .19f);
        int dustCount = 3 + Mathf.RoundToInt(5f * intensity);
        for (int i = 0; i < dustCount; i++)
        {
            float spread = Mathf.Sin((sequence * 17 + i * 23) * 1.63f);
            var emit = new ParticleSystem.EmitParams
            {
                position = position + Vector3.up * .035f,
                velocity = forward * (.25f + intensity * .65f) + side * spread * .7f + Vector3.up * (.35f + (i % 3) * .15f),
                startLifetime = .55f + (i % 3) * .12f,
                startSize = .07f + intensity * .11f,
                startColor = dust
            };
            ps.Emit(emit, 1);
        }
        if (!sparks || surface != NeonEnvironmentProp.Surface.Metal) return;
        int sparkCount = 3 + Mathf.RoundToInt(intensity * 5f);
        for (int i = 0; i < sparkCount; i++)
        {
            float spread = Mathf.Sin((sequence * 31 + i * 11) * 1.17f);
            var emit = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = forward * (1f + intensity * 1.6f) + side * spread * 1.8f + Vector3.up * (.7f + (i % 3) * .3f),
                startLifetime = .12f + (i % 4) * .045f,
                startSize = .018f + intensity * .013f,
                startColor = new Color(1f, .64f, .19f, .85f)
            };
            ps.Emit(emit, 1);
        }
    }

    private void CreateParticleMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) return;
        particleTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        particleTexture.name = "Environment soft impact dot";
        particleTexture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color[32 * 32];
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
        {
            float r = new Vector2((x - 15.5f) / 15.5f, (y - 15.5f) / 15.5f).magnitude;
            float alpha = Mathf.Clamp01(1f - r);
            pixels[y * 32 + x] = new Color(1f, 1f, 1f, alpha * alpha);
        }
        particleTexture.SetPixels(pixels);
        particleTexture.Apply(false, true);
        particleMaterial = new Material(shader) { name = "Environment impact particles", renderQueue = 3000 };
        if (particleMaterial.HasProperty("_BaseMap")) particleMaterial.SetTexture("_BaseMap", particleTexture);
        if (particleMaterial.HasProperty("_MainTex")) particleMaterial.SetTexture("_MainTex", particleTexture);
        if (particleMaterial.HasProperty("_Surface")) particleMaterial.SetFloat("_Surface", 1f);
        if (particleMaterial.HasProperty("_SrcBlend")) particleMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (particleMaterial.HasProperty("_DstBlend")) particleMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (particleMaterial.HasProperty("_ZWrite")) particleMaterial.SetFloat("_ZWrite", 0f);
        if (particleMaterial.HasProperty("_Cull")) particleMaterial.SetFloat("_Cull", (float)CullMode.Off);
        particleMaterial.SetOverrideTag("RenderType", "Transparent");
        particleMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
    }

    private static AudioClip MakeClip(NeonEnvironmentProp.Surface surface)
    {
        float duration = surface == NeonEnvironmentProp.Surface.Metal ? .36f : .23f;
        var samples = new float[Mathf.CeilToInt(duration * SampleRate)];
        var noise = new System.Random(1741 + (int)surface * 103);
        float low = 0f, peak = .001f;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / SampleRate;
            float n = (float)noise.NextDouble() * 2f - 1f;
            low += (n - low) * .16f;
            float value;
            switch (surface)
            {
                case NeonEnvironmentProp.Surface.Metal:
                    value = (Mathf.Sin(t * 2f * Mathf.PI * 710f) * .30f + Mathf.Sin(t * 2f * Mathf.PI * 1213f) * .13f) * Mathf.Exp(-t * 18f)
                        + n * .45f * Mathf.Exp(-t * 95f) + low * .7f * Mathf.Exp(-t * 35f);
                    break;
                case NeonEnvironmentProp.Surface.Plastic:
                    value = Mathf.Sin(t * 2f * Mathf.PI * 185f) * .45f * Mathf.Exp(-t * 40f) + low * 1.1f * Mathf.Exp(-t * 45f) + n * .13f * Mathf.Exp(-t * 95f);
                    break;
                case NeonEnvironmentProp.Surface.Wood:
                    value = Mathf.Sin(t * 2f * Mathf.PI * 105f) * .5f * Mathf.Exp(-t * 32f) + low * .7f * Mathf.Exp(-t * 38f) + n * .18f * Mathf.Exp(-t * 80f);
                    break;
                default:
                    value = low * 1.5f * Mathf.Exp(-t * 27f) + n * .18f * Mathf.Exp(-t * 58f);
                    break;
            }
            value *= Mathf.Clamp01(t / .0015f) * Mathf.Clamp01((duration - t) / .025f);
            samples[i] = value;
            peak = Mathf.Max(peak, Mathf.Abs(value));
        }
        for (int i = 0; i < samples.Length; i++) samples[i] *= .7f / peak;
        var clip = AudioClip.Create("Environment " + surface + " impact (procedural)", samples.Length, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void OnDisable() { Release(); }
    private void OnDestroy() { if(instance==this)instance=null;Release(); }
    private void Release()
    {
        for(int i=0;i<Capacity;i++)
        {
            if(voices[i]!=null){voices[i].Stop();Destroy(voices[i].gameObject);}
            voices[i]=null;particles[i]=null;availableAt[i]=0;
        }
        for(int i=0;i<clips.Length;i++){if(clips[i]!=null)Destroy(clips[i]);clips[i]=null;}
        if(particleMaterial!=null)Destroy(particleMaterial);
        if(particleTexture!=null)Destroy(particleTexture);
        particleMaterial=null;particleTexture=null;initialized=false;
    }
}

