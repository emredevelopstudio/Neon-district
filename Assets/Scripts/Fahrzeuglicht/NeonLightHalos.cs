using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Soft light presence without real lights or shadows: wide additive halos around the
// street lanterns, the neon facade signs and every lit vehicle lamp, plus a glow smeared
// over the road in front of headlamps and behind tail lamps while the road is wet.
// Red lamps get no halo sprite (it would paint over the LED signature); only their
// wet-road glow is drawn here. Blue hour, plus (Grafik-Paket 1) a weaker lantern and sign
// halo at plain night; by day only the brake glow on a wet road.
internal static class NeonLightHalos
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-halos") < 0;
    internal static float LanternLevel = .15f, LanternSize = 3.4f, SignLevel = .11f;
    // Fahrzeuge 03.12.2026: headlamp halo 0.9 m instead of 2.3 m and a weaker white wet-road smear (HeadRoadLevel).
    // The 2.3 m halos of the several lamp sources of one car (E92: projector, ring and shape groups per side)
    // overlapped into a white sheet over the whole front in evening rain; red lamps keep WetRoadLevel.
    internal static float LampLevel = .20f, HeadSize = .9f, TailSize = 1.15f, BrakeDayLevel = .28f;
    internal static float WetGain = .7f, WetRoadLevel = .34f, HeadRoadLevel = .12f;
    public static int Quads { get; private set; }

    static bool installed;
    static Mesh mesh;
    static readonly List<Vector3> vertices = new List<Vector3>(1024);
    static readonly List<Color> colours = new List<Color>(1024);
    static readonly List<Vector2> uvs = new List<Vector2>(1024);
    static readonly List<int> indices = new List<int>(1536);
    static readonly List<NeonMapStreetFurniturePlan.Fixture> fixtures = new List<NeonMapStreetFurniturePlan.Fixture>(128);
    static NeonMapStreetLampBank lampBank; static bool lampBankSearched;
    static NeonWorldStreamer streamer; static float nextStreamerSearch;
    static Dictionary<Vector2Int, List<NeonMapFacadeBank.Sign>> signs; static bool signsSearched;
    sealed class LampState { public Vector3 local; public int count; public float ground; public float nextGround; public bool hasGround; }
    static readonly Dictionary<object, LampState> lampStates = new Dictionary<object, LampState>();
    static float nextPrune;

    // Low beam on the road: one shadowless spot in front of the player car while the
    // headlamps are on in the evening or at night, so the road ahead really is lit.
    internal static float RoadBeamIntensity = 390f, RoadBeamRange = 62f, RoadBeamAngle = 74f;
    static Light roadBeam; static NeonVehicleLightingSystem lamps; static float nextLampSearch; static Texture2D roadBeamCookie;
    // Fahrzeuge 03.12.2026: the fill spot sits low at the bumper, so without a pattern the first metres of road
    // took most of its light (a burnt-out patch on a wet road). The cookie keeps the far road as before and fades
    // the near field like a real low beam: full light from 6 degrees below the horizon up, less below it.
    static Texture2D RoadBeamCookie()
    {
        if (roadBeamCookie != null) return roadBeamCookie;
        const int size = 128;
        float tanHalf = Mathf.Tan(RoadBeamAngle * .5f * Mathf.Deg2Rad);
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float across = (x + .5f) / size * 2f - 1f, vertical = (y + .5f) / size * 2f - 1f;
                float depression = 5.5f - Mathf.Atan(vertical * tanHalf) * Mathf.Rad2Deg;
                float mask = NeonVehicleLightingSystem.NearFieldFade(depression, 6f, 1.8f) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, .7f, Mathf.Abs(across)));
                byte value = (byte)Mathf.RoundToInt(255f * mask);
                pixels[y * size + x] = new Color32(value, value, value, value);
            }
        roadBeamCookie = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { name = "Road beam fill cookie", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        roadBeamCookie.SetPixels32(pixels); roadBeamCookie.Apply(false, true);
        return roadBeamCookie;
    }
    static void RoadBeam()
    {
        if (lamps == null && Time.unscaledTime >= nextLampSearch)
        {
            nextLampSearch = Time.unscaledTime + 2f;
            var car = UnityEngine.Object.FindAnyObjectByType<PrototypeCarController>();
            lamps = car != null ? car.GetComponentInChildren<NeonVehicleLightingSystem>() : null;
        }
        bool on = Enabled && lamps != null && lamps.isActiveAndEnabled && lamps.FrontLightsOn && NeonCityLighting.NightActive && RoadBeamIntensity > 0f;
        if (!on) { if (roadBeam != null && roadBeam.enabled) roadBeam.enabled = false; return; }
        if (roadBeam == null)
        {
            var go = new GameObject("Road beam fill"); go.transform.SetParent(lamps.transform, false);
            roadBeam = go.AddComponent<Light>(); roadBeam.type = LightType.Spot; roadBeam.shadows = LightShadows.None;
            roadBeam.color = new Color(1f, .96f, .88f); roadBeam.renderMode = LightRenderMode.ForcePixel;
            roadBeam.cookie = RoadBeamCookie();
        }
        var body = lamps.transform;
        roadBeam.transform.SetPositionAndRotation(body.position + body.up * .15f + body.forward * 1.9f, body.rotation * Quaternion.Euler(5.5f, 0f, 0f));
        roadBeam.intensity = RoadBeamIntensity; roadBeam.range = RoadBeamRange; roadBeam.spotAngle = RoadBeamAngle; roadBeam.innerSpotAngle = RoadBeamAngle * .45f;
        roadBeam.enabled = true;
    }

    internal static void Tick()
    {
        RoadBeam();
        if (installed || !Enabled) return;
        RenderPipelineManager.beginCameraRendering -= Draw; RenderPipelineManager.beginCameraRendering += Draw;
        installed = true;
    }

    static void Quad(Vector3 centre, Vector3 rx, Vector3 ry, Color colour)
    {
        int b = vertices.Count;
        vertices.Add(centre - rx - ry); vertices.Add(centre - rx + ry); vertices.Add(centre + rx + ry); vertices.Add(centre + rx - ry);
        colours.Add(colour); colours.Add(colour); colours.Add(colour); colours.Add(colour);
        uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(0, 1)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(1, 0));
        indices.Add(b); indices.Add(b + 1); indices.Add(b + 2); indices.Add(b); indices.Add(b + 2); indices.Add(b + 3);
    }
    static Color Tone(Color colour, float level) { var c = colour * level; c.a = Mathf.Clamp01(level); return c; }

    static void Draw(ScriptableRenderContext context, Camera camera)
    {
        Quads = 0;
        if (!Enabled || NeonLampGlare.Hidden || camera == null || camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera")) return;
        bool night = NeonCityLighting.NightActive, evening = NeonCityLighting.EveningActive;
        // Plain night: since Grafik-Paket 1 a weaker lantern and sign halo (NFS night), never the vehicle
        // lamps (their glare belongs to the vehicle lighting). Day: brake lamps only.
        bool nightHalos = night && !evening && NeonGrafikPaket1.On && NeonGrafikPaket1.NightHaloScale > 0f;
        if (night && !evening && !nightHalos) return;
        if (NeonWorldLoading.SuppressCameraRendering(camera)) return;
        var material = NeonLampGlare.SharedSoftMaterial;
        if (material == null) return;
        float wet = Mathf.Clamp01(NeonWeatherSystem.VisualWetness);
        float presence = evening ? 1f + WetGain * wet : nightHalos ? NeonGrafikPaket1.NightHaloScale * (1f + WetGain * wet) : 0f;
        vertices.Clear(); colours.Clear(); uvs.Clear(); indices.Clear();
        var view = camera.transform; Vector3 eye = view.position, right = view.right, up = view.up;
        if ((evening || nightHalos) && NeonMapRebuildMode.Enabled) { Lanterns(eye, right, up, presence); Signs(eye, right, up, presence); }
        if (!nightHalos) VehicleLamps(eye, right, up, evening, presence, wet);
        if (indices.Count == 0) return;
        if (mesh == null) { mesh = new Mesh { name = "Evening light halos", indexFormat = IndexFormat.UInt32 }; mesh.MarkDynamic(); }
        mesh.Clear();
        mesh.SetVertices(vertices); mesh.SetColors(colours); mesh.SetUVs(0, uvs); mesh.SetTriangles(indices, 0, false);
        mesh.bounds = new Bounds(eye, Vector3.one * 700f);
        Quads = indices.Count / 6;
        var rp = new RenderParams(material)
        {
            camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off, worldBounds = mesh.bounds, layer = 0
        };
        Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
    }

    static bool Loaded(int x, int z)
    {
        if (streamer == null && Time.unscaledTime >= nextStreamerSearch) { nextStreamerSearch = Time.unscaledTime + 2f; streamer = UnityEngine.Object.FindAnyObjectByType<NeonWorldStreamer>(); }
        return streamer != null && streamer.IsChunkLoaded(new Vector2Int(x, z));
    }

    static void Lanterns(Vector3 eye, Vector3 right, Vector3 up, float presence)
    {
        if (!lampBankSearched) { lampBankSearched = true; lampBank = Resources.Load<NeonMapStreetLampBank>(NeonMapStreetLampBank.ResourcePath); }
        if (lampBank == null || !NeonMapStreetFurniturePlan.Ready) return;
        const float range = 170f;
        fixtures.Clear(); NeonMapStreetFurniturePlan.Query(new Vector2(eye.x, eye.z), range, fixtures);
        var warm = new Color(1f, .78f, .52f);
        foreach (var f in fixtures)
        {
            Vector3 bulb = Matrix4x4.TRS(f.Foot - Vector3.up * (lampBank.rootBounds.min.y * f.Scale), Quaternion.Euler(0, f.Yaw, 0), Vector3.one * f.Scale).MultiplyPoint3x4(lampBank.bulbInRoot);
            Vector3 toEye = eye - bulb; float distance = toEye.magnitude;
            if (distance < 2f || distance > range || !Loaded(f.ChunkX, f.ChunkZ)) continue;
            toEye /= distance;
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(range * .7f, range, distance));
            // Grows slower than the distance: far lanterns stay points of light.
            float size = LanternSize * f.Scale * Mathf.Pow(Mathf.Max(1f, distance / 14f), .55f);
            Quad(bulb + toEye * .35f, right * size * .5f, up * size * .5f, Tone(warm, LanternLevel * presence * fade));
        }
    }

    static void Signs(Vector3 eye, Vector3 right, Vector3 up, float presence)
    {
        if (!signsSearched)
        {
            signsSearched = true;
            try
            {
                var bank = NeonMapFacadeTreatment.ActiveBank;
                if (bank != null && bank.signs != null)
                {
                    signs = new Dictionary<Vector2Int, List<NeonMapFacadeBank.Sign>>();
                    foreach (var sign in bank.signs)
                    {
                        var key = new Vector2Int(Mathf.FloorToInt(sign.center.x / 128f), Mathf.FloorToInt(sign.center.z / 128f));
                        if (!signs.TryGetValue(key, out var list)) signs.Add(key, list = new List<NeonMapFacadeBank.Sign>());
                        list.Add(sign);
                    }
                }
            }
            catch (Exception) { signs = null; }
        }
        if (signs == null) return;
        const float range = 120f;
        for (int z = Mathf.FloorToInt((eye.z - range) / 128f); z <= Mathf.FloorToInt((eye.z + range) / 128f); z++)
            for (int x = Mathf.FloorToInt((eye.x - range) / 128f); x <= Mathf.FloorToInt((eye.x + range) / 128f); x++)
            {
                if (!signs.TryGetValue(new Vector2Int(x, z), out var list)) continue;
                foreach (var sign in list)
                {
                    Vector3 toEye = eye - sign.center; float distance = toEye.magnitude;
                    if (distance < 3f || distance > range || !Loaded(sign.chunkX, sign.chunkZ)) continue;
                    toEye /= distance;
                    // Only from the front of the panel.
                    Vector3 normal = sign.matrix.GetColumn(2); float facing = Mathf.Abs(Vector3.Dot(normal.normalized, toEye));
                    if (facing < .2f) continue;
                    Vector3 across = sign.matrix.GetColumn(0), tall = sign.matrix.GetColumn(1);
                    float size = Mathf.Max(across.magnitude, tall.magnitude) * 2.2f + 1.2f;
                    var hue = Mathf.Repeat(sign.label * .38197f, 1) < .5f ? new Color(.10f, 1f, 1.1f) : new Color(1.2f, .19f, .50f);
                    float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(range * .65f, range, distance));
                    Quad(sign.center + toEye * .45f, right * size * .5f, up * size * .5f, Tone(hue, SignLevel * presence * fade * Mathf.SmoothStep(0f, 1f, facing * 2f)));
                }
            }
    }

    static void VehicleLamps(Vector3 eye, Vector3 right, Vector3 up, bool evening, float presence, float wet)
    {
        var sources = NeonLampGlare.RegisteredSources;
        float now = Time.unscaledTime;
        for (int i = 0; i < sources.Count; i++)
        {
            var s = sources[i];
            if (s == null || s.anchor == null || !s.anchor.gameObject.activeInHierarchy || s.Power <= .03f) continue;
            // A shaped lamp (LED guide) counts once, at the middle of its points.
            object key = s.group != null ? (object)s.group : s;
            if (s.group != null && (s.group.items.Count == 0 || !ReferenceEquals(s.group.items[0], s))) continue;
            bool red = s.Colour.r > 4f * s.Colour.g;
            float level;
            if (evening) level = Mathf.Min(1.5f, s.Power) * LampLevel * presence * (red ? 1.15f : 1f);
            else if (red) level = Mathf.Min(1.4f, s.Power) * BrakeDayLevel * (1f + WetGain * wet);
            else continue;
            if (!lampStates.TryGetValue(key, out var state)) lampStates.Add(key, state = new LampState());
            int count = s.group != null ? s.group.items.Count : 1;
            if (state.count != count)
            {
                state.count = count; state.local = s.local;
                if (s.group != null) { Vector3 sum = Vector3.zero; foreach (var item in s.group.items) sum += item.local; state.local = sum / count; }
            }
            Vector3 position = s.anchor.TransformPoint(state.local);
            Vector3 toEye = eye - position; float distance = toEye.magnitude;
            if (distance < .6f || distance > 260f) continue;
            toEye /= distance;
            Vector3 forward = s.anchor.TransformDirection(s.localForward);
            float facing = Vector3.Dot(forward, toEye);
            // Wider than the lamp's own beam: a halo also shows from the side.
            float visible = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.45f, .35f, facing));
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(170f, 260f, distance));
            float size = (red ? TailSize * (s.Power > 1.01f ? 1.35f : 1f) : HeadSize) * Mathf.Pow(Mathf.Max(1f, distance / 9f), .6f);
            var tint = red ? new Color(1f, .05f, .03f) : new Color(Mathf.Max(s.Colour.r, .01f), s.Colour.g, s.Colour.b) / Mathf.Max(.01f, s.Colour.maxColorComponent);
            // Tail and brake lamps get no sprite: their glow comes from the lamp faces
            // themselves (NeonLampGlare.RedEveningGain), so the LED signature stays sharp.
            if (visible > .003f && !red)
                Quad(position + toEye * Mathf.Min(.3f, distance * .08f), right * size * .5f, up * size * .5f, Tone(tint, level * visible * fade));
            // Wet road: the light smears over the surface ahead of or behind the lamp.
            if (wet < .12f || distance > 70f) continue;
            if (now >= state.nextGround)
            {
                state.nextGround = now + .35f + (i & 7) * .02f;
                state.hasGround = Physics.Raycast(position + Vector3.up * .1f, Vector3.down, out var hit, 2.6f, ~0, QueryTriggerInteraction.Ignore) && hit.normal.y > .8f;
                if (state.hasGround) state.ground = position.y - hit.point.y;
            }
            if (!state.hasGround) continue;
            Vector3 flat = new Vector3(forward.x, 0f, forward.z);
            if (flat.sqrMagnitude < .05f) continue;
            flat.Normalize(); Vector3 side = new Vector3(flat.z, 0f, -flat.x);
            float reach = red ? 1.9f : 5.5f, width = red ? 1.15f : 2.1f;
            Vector3 pool = position + flat * (reach * .78f); pool.y = position.y - state.ground + .035f;
            Quad(pool, side * width, flat * reach, Tone(tint, level * (red ? WetRoadLevel : HeadRoadLevel) * wet * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(40f, 70f, distance)))));
        }
        if (now >= nextPrune && lampStates.Count > 400) { nextPrune = now + 20f; lampStates.Clear(); }
    }
}
