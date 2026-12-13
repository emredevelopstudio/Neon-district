using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Real glow for the player car's signal lamps: indicators (amber, front and
// rear), reversing lamps (white, rear) and the high-beam optic (white, front).
// It only reads the public lamp states of NeonVehicleLightingSystem and the
// materials that actually emit in each state, so every model glows with its
// own original lamp geometry. Vehicle-only; never part of world production.
[DisallowMultipleComponent]
public sealed class NeonLampSignalGlow : MonoBehaviour
{
    enum Kind { IndicatorLeft, IndicatorRight, Reverse, HighBeam }
    sealed class Slot { public Kind kind; public bool pending = true; public int litFrames; public NeonLampGlare.Group[] groups = new NeonLampGlare.Group[4]; }

    NeonVehicleLightingSystem lamps;
    VillaVehicleSelection selection;
    string modelId;
    readonly Slot[] slots = { new Slot { kind = Kind.IndicatorLeft }, new Slot { kind = Kind.IndicatorRight }, new Slot { kind = Kind.Reverse }, new Slot { kind = Kind.HighBeam } };

    // Faces found per model and lamp state; read once per session.
    sealed class Faces
    {
        public readonly List<Vector3>[] centres = { new List<Vector3>(), new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };
        public readonly List<float>[] areas = { new List<float>(), new List<float>(), new List<float>(), new List<float>() };
        public readonly List<Vector3>[] tris = { new List<Vector3>(), new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };
    }
    static readonly Dictionary<string, Faces> cache = new Dictionary<string, Faces>();

    static readonly Color Amber = new Color(1f, .38f, .02f);
    static readonly Color ReverseWhite = new Color(1f, .97f, .92f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { cache.Clear(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void InstallOnSceneLoad() { SceneManager.sceneLoaded -= Install; SceneManager.sceneLoaded += Install; }
    static void Install(Scene scene, LoadSceneMode mode)
    {
        foreach (var car in FindObjectsByType<PrototypeCarController>(FindObjectsInactive.Include))
            if (car.gameObject.scene == scene && car.GetComponent<NeonLampSignalGlow>() == null)
                car.gameObject.AddComponent<NeonLampSignalGlow>();
    }

    void Awake()
    {
        lamps = GetComponent<NeonVehicleLightingSystem>();
        selection = GetComponent<VillaVehicleSelection>();
    }

    void LateUpdate()
    {
        if (lamps == null) { lamps = GetComponent<NeonVehicleLightingSystem>(); if (lamps == null) return; }
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        string id = selection != null ? selection.ActiveVehicleId : "bmw";
        if (id != modelId) Rebuild(id);
        bool blink = NeonVehicleLightProfile.BlinkOn;
        foreach (var slot in slots)
        {
            bool on = State(slot.kind, blink);
            // Read the lamp faces once the lamp has been lit for a few frames
            // (indicators late in their on-phase, when a sweep is complete).
            if (slot.pending)
            {
                // Indicators: count lit frames over several on-phases; read
                // the faces late in a phase, when a sweep is complete.
                if (on) slot.litFrames++;
                bool ready = on && slot.litFrames > 2 && (slot.kind > Kind.IndicatorRight || NeonVehicleLightProfile.BlinkPhase > .25f);
                if (cache.TryGetValue(Key(slot.kind), out var known)) Apply(slot, known);
                else if (ready) Apply(slot, Scan(slot.kind));
            }
            foreach (var g in slot.groups) g?.Set(on ? 1f : 0f);
        }
    }

    bool State(Kind kind, bool blink)
    {
        switch (kind)
        {
            case Kind.IndicatorLeft: return blink && lamps.LeftIndicatorOn;
            case Kind.IndicatorRight: return blink && lamps.RightIndicatorOn;
            case Kind.Reverse: return lamps.ReverseLightsOn;
            default: return lamps.HighBeamOn;
        }
    }

    string Key(Kind kind) => modelId + "/" + kind;

    void Rebuild(string id)
    {
        foreach (var slot in slots)
        {
            for (int i = 0; i < slot.groups.Length; i++) { NeonLampGlare.Unregister(slot.groups[i]); slot.groups[i] = null; }
            slot.pending = true; slot.litFrames = 0;
        }
        modelId = id;
    }

    static Color Emission(Material m)
    {
        if (m == null) return Color.black;
        if (m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_EMISSION")) return m.GetColor("_EmissionColor");
        if (m.HasProperty("emissiveFactor")) return m.GetColor("emissiveFactor");
        return Color.black;
    }

    // Colour classes of real lamp light. Tail/brake red is excluded from the
    // amber class by its very low green share.
    static bool Matches(Kind kind, Color e, string rendererName, string materialName)
    {
        float r = e.r, g = e.g, b = e.b;
        if (kind <= Kind.IndicatorRight) return r > .05f && g > .12f * r && g < .7f * r && b < .3f * r;
        bool white = g > .7f * r && b > .55f * r;
        if (kind == Kind.Reverse) return white;
        // High beam: the dedicated high-beam optic only, not the low beam.
        return white && (rendererName.IndexOf("high", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         materialName.IndexOf("high", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    Faces Scan(Kind kind)
    {
        // Slot layout: 0 = front left, 1 = front right, 2 = rear left, 3 = rear right.
        var all = new List<(Vector3 c, float a, float peak, int slot, Vector3 p, Vector3 q, Vector3 r)>();
        Transform space = transform;
        foreach (var renderer in GetComponentsInChildren<MeshRenderer>())
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            var filter = renderer.GetComponent<MeshFilter>(); var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) continue;
            Material[] materials = renderer.sharedMaterials; Vector3[] vertices = null;
            Matrix4x4 matrix = space.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            for (int sub = 0; sub < materials.Length && sub < mesh.subMeshCount; sub++)
            {
                Color e = Emission(materials[sub]);
                float peak = Mathf.Max(e.r, Mathf.Max(e.g, e.b));
                if (peak < .08f || materials[sub] == null || !Matches(kind, e, renderer.name, materials[sub].name)) continue;
                if (vertices == null) vertices = mesh.vertices;
                int[] tris = mesh.GetTriangles(sub);
                for (int k = 0; k + 2 < tris.Length; k += 3)
                {
                    Vector3 a = matrix.MultiplyPoint3x4(vertices[tris[k]]), b = matrix.MultiplyPoint3x4(vertices[tris[k + 1]]), c = matrix.MultiplyPoint3x4(vertices[tris[k + 2]]);
                    Vector3 n = Vector3.Cross(b - a, c - a); float area = n.magnitude * .5f;
                    if (area < 1e-8f) continue;
                    Vector3 centre = (a + b + c) / 3f;
                    bool front = centre.z > 0f;
                    if (kind == Kind.Reverse && front) continue;
                    if (kind == Kind.HighBeam && !front) continue;
                    if (Mathf.Abs(centre.x) < .2f) continue;
                    int slot = (front ? 0 : 2) + (centre.x < 0f ? 0 : 1);
                    all.Add((centre, area, peak, slot, a, b, c));
                }
            }
        }
        var faces = new Faces();
        // Lamps sit at the car's ends (or, for side repeaters, near the
        // wheel arches): keep faces within the outer 1.1 m of each end and
        // at least a quarter as bright as the brightest matching emitter.
        float minZ = float.MaxValue, maxZ = float.MinValue, brightest = 0f;
        foreach (var f in all) { minZ = Mathf.Min(minZ, f.c.z); maxZ = Mathf.Max(maxZ, f.c.z); brightest = Mathf.Max(brightest, f.peak); }
        foreach (var f in all)
        {
            bool front = f.slot < 2;
            if (front ? f.c.z < maxZ - 1.1f : f.c.z > minZ + 1.1f) continue;
            if (f.peak < .25f * brightest) continue;
            NeonLampGlare.AddTriangleSamples(faces.centres[f.slot], faces.areas[f.slot], f.p, f.q, f.r, f.a);
            faces.tris[f.slot].Add(f.p); faces.tris[f.slot].Add(f.q); faces.tris[f.slot].Add(f.r);
        }
        cache[Key(kind)] = faces;
        Debug.Log("Signal glow scan " + modelId + " " + kind + " " + faces.tris[0].Count / 3 + "/" + faces.tris[1].Count / 3 + "/" + faces.tris[2].Count / 3 + "/" + faces.tris[3].Count / 3 + " faces");
        return faces;
    }

    void Apply(Slot slot, Faces faces)
    {
        slot.pending = false;
        // A sequential indicator (R8) animates its own sweep; a static glow
        // over the whole guide would contradict it.
        bool sequential = false;
        try { sequential = NeonVehicleLightProfile.For(modelId).SequentialIndicators; } catch (ArgumentException) { }
        if (sequential && slot.kind <= Kind.IndicatorRight) return;
        // Models whose reverse light is drawn exactly by NeonLampLensDetail.
        if (slot.kind == Kind.Reverse && NeonLampLensDetail.DrawsReverse(modelId)) return;
        Color colour = slot.kind <= Kind.IndicatorRight ? Amber : slot.kind == Kind.Reverse ? ReverseWhite : new Color(.93f, .965f, 1f);
        float scale = slot.kind <= Kind.IndicatorRight ? .25f : slot.kind == Kind.Reverse ? .35f : .8f;
        for (int i = 0; i < 4; i++)
        {
            if (faces.tris[i].Count < 3) continue;
            bool front = i < 2;
            var group = NeonLampGlare.RegisterShape(transform, faces.centres[i], faces.areas[i], front ? Vector3.forward : Vector3.back, colour, .02f, 60, -.35f, .35f);
            group.SetEmitter(transform, faces.tris[i], front ? Vector3.forward : Vector3.back);
            group.EmitterScale = scale;
            slot.groups[i] = group;
        }
    }

    void OnDestroy() { foreach (var slot in slots) foreach (var g in slot.groups) NeonLampGlare.Unregister(g); }
}
