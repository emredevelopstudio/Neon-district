using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Presentation only, for the player car: glowing brake discs from a small temperature
// model, extra water thrown up by spinning or locked tyres on a wet road, a wet-road
// hiss under the tyre sounds and a reverb for underpasses and street canyons (the same
// technique as the motorway tunnel reverb, which does not exist in the map world).
// Reads wheel and input state, never writes it.
internal static class NeonActionFx
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-actionfx") < 0;
    // Brake discs: share of full heat per second of hard braking at 200 km/h, cooling at
    // rest and in the air stream, rear axle share, temperature where the glow starts.
    internal static float BrakeHeatRate = .55f, BrakeCoolStill = .035f, BrakeCoolWind = .16f, RearShare = .55f, GlowStart = .3f;
    internal static float GlowPeak = 6.5f;
    internal static float WetHissGain = .11f;
    // Reverb send (0..1 before the portal curve) in a street canyon and under cover.
    internal static float CanyonBlend = .42f, CoverBlend = 1f;

    public static float PeakDisc { get; private set; }
    public static float Enclosure { get; private set; }
    public static float WetHiss { get; private set; }
    public static float[] Disc => disc;

    static readonly float[] disc = new float[8];
    static readonly float[] sprayRemainder = new float[8];
    static readonly MaterialPropertyBlock[] blocks = new MaterialPropertyBlock[8];
    static PrototypeCarController car; static Rigidbody body; static PrototypeFollowCamera follow;
    static float nextSearch, nextAcoustics, nextWet, enclosureTarget, gap = 12f, wetTarget;
    static bool subscribed;
    static Mesh ring;
    static AudioSource hiss; static AudioClip hissClip;
    sealed class Reverb
    {
        public FMOD.System System; public FMOD.ChannelGroup Group; public FMOD.DSP Dsp; public MonoBehaviour Owner; public FieldInfo Field;
        // A vehicle mixer may already have released its system; ask its managed field first.
        public bool Alive => Owner != null && Field != null && ((FMOD.System)Field.GetValue(Owner)).handle == System.handle;
    }
    static readonly List<Reverb> reverbs = new List<Reverb>();
    static readonly List<AudioReverbFilter> filters = new List<AudioReverbFilter>();
    static float nextScan, appliedEnclosure = -1f;
    public static int ReverbOwners => reverbs.Count + filters.Count;
    static readonly int BaseColour = Shader.PropertyToID("_BaseColor");

    // Called every frame from the presentation update of the open world.
    internal static void Tick()
    {
        if (!Enabled) return;
        if (car == null)
        {
            if (Time.unscaledTime < nextSearch) return;
            nextSearch = Time.unscaledTime + 2f;
            car = UnityEngine.Object.FindAnyObjectByType<PrototypeCarController>();
            if (car == null) return;
            body = car.GetComponent<Rigidbody>(); hiss = null; reverbs.Clear(); filters.Clear(); appliedEnclosure = -1f;
            Array.Clear(disc, 0, disc.Length);
        }
        if (!subscribed) { subscribed = true; RenderPipelineManager.beginCameraRendering -= Draw; RenderPipelineManager.beginCameraRendering += Draw; }
        float dt = Time.deltaTime;
        bool paused = dt <= 0f || NeonPauseMenu.IsPaused || !car.isActiveAndEnabled;
        float speed = body != null ? Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude : 0f;
        if (!paused) { Brakes(dt, speed); Spray(dt); }
        Acoustics(paused);
        Hiss(paused, speed);
    }

    // ---------- brake discs ----------
    static void Brakes(float dt, float speed)
    {
        var wheels = car.wheels; if (wheels == null) return;
        float wind = speed / 55.6f, load = Mathf.Pow(wind, 1.3f);
        bool braking = car.BrakeInput && speed > 1f, handbrake = car.HandbrakeInput && speed > 1f;
        float peak = 0f;
        for (int i = 0; i < wheels.Length && i < disc.Length; i++)
        {
            var wheel = wheels[i]; if (wheel == null) continue;
            float heat = braking ? (wheel.steering ? 1f : RearShare) : 0f;
            if (handbrake && !wheel.steering) heat = Mathf.Max(heat, .4f);
            float t = disc[i] + dt * BrakeHeatRate * heat * load;
            t -= dt * t * (BrakeCoolStill + BrakeCoolWind * wind);
            disc[i] = Mathf.Clamp01(t); peak = Mathf.Max(peak, disc[i]);
        }
        PeakDisc = peak;
    }
    static Mesh Ring()
    {
        if (ring != null) return ring;
        const int steps = 40; const float inner = .30f, outer = .56f;
        var vertices = new Vector3[steps * 2]; var indices = new int[steps * 6];
        for (int i = 0; i < steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps; float c = Mathf.Cos(a), s = Mathf.Sin(a);
            vertices[i * 2] = new Vector3(0f, c * inner, s * inner); vertices[i * 2 + 1] = new Vector3(0f, c * outer, s * outer);
            int n = (i + 1) % steps, o = i * 6;
            indices[o] = i * 2; indices[o + 1] = i * 2 + 1; indices[o + 2] = n * 2 + 1; indices[o + 3] = i * 2; indices[o + 4] = n * 2 + 1; indices[o + 5] = n * 2;
        }
        ring = new Mesh { name = "Brake disc glow ring", hideFlags = HideFlags.DontUnloadUnusedAsset };
        ring.vertices = vertices; ring.uv = new Vector2[vertices.Length]; ring.triangles = indices; ring.RecalculateBounds(); ring.UploadMeshData(true);
        return ring;
    }
    static void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (!Enabled || car == null || PeakDisc <= GlowStart || camera == null || camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera")) return;
        var material = NeonLampGlare.SharedEmitterMaterial; var wheels = car.wheels;
        if (material == null || wheels == null) return;
        for (int i = 0; i < wheels.Length && i < disc.Length; i++)
        {
            var collider = wheels[i]?.collider;
            if (collider == null || disc[i] <= GlowStart) continue;
            float g = (disc[i] - GlowStart) / (1f - GlowStart);
            // Dark red first, bright orange when really hot; the camera bloom does the rest.
            var colour = new Color(1f, Mathf.Lerp(.03f, .40f, g), Mathf.Lerp(0f, .05f, g)) * Mathf.Lerp(.6f, GlowPeak, g * Mathf.Sqrt(g));
            var block = blocks[i] ?? (blocks[i] = new MaterialPropertyBlock());
            block.SetColor(BaseColour, colour);
            collider.GetWorldPose(out var position, out var rotation);
            var rp = new RenderParams(material)
            {
                camera = camera, matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off, layer = 0
            };
            Graphics.RenderMesh(rp, Ring(), 0, Matrix4x4.TRS(position, rotation, Vector3.one * collider.radius));
        }
    }

    // ---------- water thrown up by slipping tyres ----------
    static void Spray(float dt)
    {
        var weather = NeonWeatherSystem.Instance; var wheels = car.wheels;
        if (weather == null || wheels == null || body == null || NeonWeatherSystem.VisualWetness < .05f) return;
        for (int i = 0; i < wheels.Length && i < sprayRemainder.Length; i++)
        {
            var collider = wheels[i]?.collider;
            if (collider == null || !collider.GetGroundHit(out WheelHit hit) || hit.force < 30f) { sprayRemainder[i] = 0f; continue; }
            float tread = collider.rpm * (2f * Mathf.PI / 60f) * collider.radius;
            float scrub = tread - Vector3.Dot(body.GetPointVelocity(hit.point), hit.forwardDir);
            if (Mathf.Abs(scrub) < 3f) { sprayRemainder[i] = 0f; continue; }
            float wet = NeonWeatherSystem.ContactSprayWetness(hit.collider, hit.point);
            if (wet < .05f) continue;
            // A spinning tyre throws the water backwards, a locked one pushes it ahead.
            weather.EmitTyreSpray(hit.point, hit.normal, -hit.forwardDir * Mathf.Clamp(scrub, -26f, 26f), Mathf.Min(1f, wet * 1.4f), dt, ref sprayRemainder[i]);
        }
    }

    // ---------- wet road hiss ----------
    static void Hiss(bool paused, float speed)
    {
        if (Time.unscaledTime >= nextWet)
        {
            nextWet = Time.unscaledTime + .1f; wetTarget = 0f; var wheels = car.wheels; int grounded = 0, total = 0;
            if (wheels != null)
                foreach (var wheel in wheels)
                {
                    if (wheel?.collider == null) continue; total++;
                    if (!wheel.collider.GetGroundHit(out WheelHit hit) || hit.force <= 1f) continue;
                    grounded++; wetTarget = Mathf.Max(wetTarget, NeonWeatherSystem.ContactSprayWetness(hit.collider, hit.point));
                }
            wetTarget *= total > 0 ? grounded / (float)total : 0f;
        }
        float roll = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, 40f, speed));
        float target = paused ? 0f : WetHissGain * Mathf.Clamp01(wetTarget * 1.5f) * roll * Mathf.Clamp01(NeonDrivingSound.TyreGain) * NeonGameSettings.EngineVolume;
        if (target <= .0005f && (hiss == null || !hiss.isPlaying)) { WetHiss = 0f; return; }
        if (hiss == null)
        {
            if (hissClip == null)
            {
                // One second of soft noise; the filter below leaves the airy band of water under a tyre.
                const int rate = 44100; var data = new float[rate]; var random = new System.Random(4711); float low = 0f;
                for (int i = 0; i < data.Length; i++) { float white = (float)random.NextDouble() * 2f - 1f; low += (white - low) * .35f; data[i] = (white - low * .6f) * .5f; }
                for (int i = 0; i < 2048; i++) { float k = i / 2048f; data[i] = data[i] * k + data[data.Length - 2048 + i] * (1f - k); }
                hissClip = AudioClip.Create("Wet road hiss", rate - 2048, 1, rate, false);
                var loop = new float[rate - 2048]; Array.Copy(data, loop, loop.Length); hissClip.SetData(loop, 0);
                hissClip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            var child = new GameObject("Wet road hiss"); child.transform.SetParent(car.transform, false);
            hiss = child.AddComponent<AudioSource>(); hiss.clip = hissClip; hiss.loop = true; hiss.playOnAwake = false;
            hiss.spatialBlend = .55f; hiss.minDistance = 3f; hiss.maxDistance = 45f; hiss.rolloffMode = AudioRolloffMode.Logarithmic; hiss.volume = 0f;
            child.AddComponent<AudioHighPassFilter>().cutoffFrequency = 1700f;
        }
        if (follow == null) follow = UnityEngine.Object.FindAnyObjectByType<PrototypeFollowCamera>();
        if (follow != null && follow.isActiveAndEnabled && follow.IsFirstPerson) target *= .58f;
        hiss.volume = Mathf.MoveTowards(hiss.volume, target, Time.unscaledDeltaTime * .5f);
        hiss.pitch = Mathf.Lerp(.82f, 1.22f, Mathf.InverseLerp(4f, 60f, speed));
        if (hiss.volume > .0005f) { if (!hiss.isPlaying) hiss.Play(); }
        else if (hiss.isPlaying) hiss.Stop();
        WetHiss = hiss.volume;
    }

    // ---------- enclosure for the reverb ----------
    static bool Wall(Vector3 origin, Vector3 direction, float range, out float distance)
    {
        distance = range;
        if (!Physics.Raycast(origin, direction, out var hit, range, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (hit.collider.attachedRigidbody != null || NeonMapGrassSurface.IsTerrainCollider(hit.collider)) return false;
        distance = hit.distance; return true;
    }
    static void Acoustics(bool paused)
    {
        if (Time.unscaledTime >= nextAcoustics)
        {
            nextAcoustics = Time.unscaledTime + .15f;
            var t = car.transform; Vector3 origin = t.position + Vector3.up * 2.6f;
            bool cover = Wall(origin, Vector3.up, 16f, out _);
            bool left = Wall(origin, -t.right, 24f, out float l), right = Wall(origin, t.right, 24f, out float r);
            float canyon = left && right ? 1f - Mathf.InverseLerp(14f, 44f, l + r) : 0f;
            enclosureTarget = Mathf.Max(cover ? CoverBlend : 0f, canyon * CanyonBlend);
            if (left && right) gap = l + r; else if (cover) gap = 12f;
        }
        Enclosure = Mathf.MoveTowards(Enclosure, paused ? 0f : enclosureTarget, Time.unscaledDeltaTime * .9f);
        if (Enclosure < .01f && appliedEnclosure <= 0f) return;
        if (Enclosure >= .01f && Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 1f; Scan(); }
        if (Mathf.Abs(Enclosure - appliedEnclosure) < .004f) return;
        appliedEnclosure = Enclosure < .01f ? 0f : Enclosure;
        if (follow == null) follow = UnityEngine.Object.FindAnyObjectByType<PrototypeFollowCamera>();
        bool cockpit = follow != null && follow.isActiveAndEnabled && follow.IsFirstPerson;
        float strength = appliedEnclosure * (cockpit ? .76f : 1f), width = Mathf.Clamp(gap, 6f, 44f);
        float fadeDb = 20f * Mathf.Log10(Mathf.Max(.0001f, strength)), decay = Mathf.Lerp(.9f, 2f, Mathf.InverseLerp(8f, 40f, width));
        for (int i = filters.Count - 1; i >= 0; i--)
        {
            var f = filters[i]; if (f == null) { filters.RemoveAt(i); continue; }
            f.enabled = strength > .001f; f.room = -850;
            f.reverbLevel = Mathf.Clamp(Mathf.RoundToInt(-450 + fadeDb * 100f), -10000, 2000);
            f.reflectionsLevel = Mathf.Clamp(Mathf.RoundToInt(-450 + fadeDb * 100f), -10000, 1000);
            f.decayTime = decay; f.roomHF = cockpit ? -1200 : -450; f.reflectionsDelay = Mathf.Clamp(width / 343f, .002f, .08f);
        }
        for (int i = reverbs.Count - 1; i >= 0; i--)
        {
            var r = reverbs[i]; if (!r.Alive) { reverbs.RemoveAt(i); continue; }
            if (!r.Dsp.hasHandle()) continue;
            r.Dsp.setBypass(strength < .001f);
            r.Dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.WETLEVEL, Mathf.Max(-80f, (cockpit ? -14f : -10f) + fadeDb));
            r.Dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.DECAYTIME, decay * 1000f);
            r.Dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.EARLYDELAY, Mathf.Clamp(width * 1000f / 343f, 1f, 80f));
            r.Dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.HIGHCUT, cockpit ? 5500f : 10500f);
        }
    }
    // Engine and exhaust: every FMOD system and Unity source on the car gets one reverb,
    // created once and bypassed while the car is in the open.
    static void Scan()
    {
        foreach (var source in car.GetComponentsInChildren<AudioSource>(true))
        {
            // Only the looping engine and exhaust voices of cars without an FMOD mixer; at most eight filters.
            if (filters.Count >= 8) break;
            if (source == null || source == hiss || !source.loop || source.clip == null || source.GetComponent<AudioReverbFilter>() != null) continue;
            string label = source.name;
            if (label.IndexOf("engine", StringComparison.OrdinalIgnoreCase) < 0 && label.IndexOf("exhaust", StringComparison.OrdinalIgnoreCase) < 0) continue;
            var filter = source.gameObject.AddComponent<AudioReverbFilter>(); filter.reverbPreset = AudioReverbPreset.User; filter.dryLevel = 0; filter.enabled = false;
            filters.Add(filter); appliedEnclosure = -1f;
        }
        foreach (var component in car.GetComponents<MonoBehaviour>())
        {
            if (component == null) continue;
            foreach (var field in component.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.FieldType != typeof(FMOD.System)) continue;
                var system = (FMOD.System)field.GetValue(component); if (!system.hasHandle()) continue;
                bool seen = false; foreach (var r in reverbs) if (r.System.handle == system.handle) seen = true;
                if (seen) continue;
                if (system.getMasterChannelGroup(out var group) != FMOD.RESULT.OK || system.createDSPByType(FMOD.DSP_TYPE.SFXREVERB, out var dsp) != FMOD.RESULT.OK) continue;
                dsp.setParameterFloat((int)FMOD.DSP_SFXREVERB.WETLEVEL, -80f); dsp.setBypass(true);
                if (group.addDSP((int)FMOD.CHANNELCONTROL_DSP_INDEX.TAIL, dsp) == FMOD.RESULT.OK)
                { reverbs.Add(new Reverb { System = system, Group = group, Dsp = dsp, Owner = component, Field = field }); appliedEnclosure = -1f; }
                else dsp.release();
            }
        }
    }
}
