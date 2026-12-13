using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Gives the Mercedes-AMG GT 63 S the same layered exhaust as every other car
// (NeonExhaustFx) without touching MercedesAmgGt63Exhaust.cs, whose hash is
// pinned by the world recovery. Its flame bodies and nitro jets get the
// animated flame texture; core, flash, sparks, smoke, shock diamonds and the
// ignition burst are added on its outlet markers. Flames follow the AMG's
// audible backfires (FlameBackfire), nitro follows VehicleNitro.IsBoosting.
[DefaultExecutionOrder(120)]
[RequireComponent(typeof(PrototypeCarController))]
public sealed class NeonExhaustFxAmgLayers : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController car;
    VillaVehicleSelection selection;
    MercedesAmgGt63Exhaust amg;
    MercedesAmgGt63EngineAudio engine;
    VehicleNitro nitro;
    Transform builtFor;
    NeonExhaustFx.FlameRig[] flameRigs;
    NeonExhaustFx.NitroRig[] nitroRigs;
    List<ParticleSystem> amgFlames;
    float nitroLevel, nitroOnset;
    bool wasBoosting;
    internal int LayeredPops { get; private set; }

    public static void Ensure(GameObject car)
    {
        if (car.GetComponent<NeonExhaustFxAmgLayers>() == null) car.AddComponent<NeonExhaustFxAmgLayers>();
    }

    void Awake() { car = GetComponent<PrototypeCarController>(); }

    void OnDisable() { Clear(); }

    void Update()
    {
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (amg == null) amg = GetComponent<MercedesAmgGt63Exhaust>();
        if (nitro == null) nitro = GetComponent<VehicleNitro>();
        bool selected = selection != null && selection.ActiveVehicleId == MercedesAmgGt63Visuals.Id;
        Transform first = selected && amg != null && amg.isActiveAndEnabled && amg.OutletCount > 0 ? amg.Outlets[0] : null;
        if (first != builtFor || (builtFor != null && (flameRigs.Length == 0 || flameRigs[0].root == null))) { Clear(); if (first != null) Build(first); }
        if (builtFor == null) return;
        Bind();

        bool paused = Time.timeScale <= 0f || NeonPauseMenu.IsPaused;
        bool boosting = !paused && nitro != null && nitro.isActiveAndEnabled && nitro.IsBoosting;
        bool started = boosting && !wasBoosting;
        wasBoosting = boosting;
        if (started) nitroOnset = Time.time;
        float throttle = Mathf.Clamp01(car.ThrottleInput);
        float rpm01 = Mathf.InverseLerp(1500f, Mathf.Max(2000f, car.MaxEngineRpm), car.EngineRpm);
        float onset = boosting ? Mathf.Clamp01(1f - (Time.time - nitroOnset) / .35f) : 0f;
        float target = boosting ? Mathf.Lerp(.65f, 1f, throttle) * Mathf.Lerp(.85f, 1.05f, rpm01) + .35f * onset : 0f;
        nitroLevel = Mathf.MoveTowards(nitroLevel, target, Time.deltaTime * (target > nitroLevel ? 12f : 6f));
        float flicker = .82f + .18f * Mathf.PerlinNoise(Time.time * 23f, .37f);
        foreach (var rig in nitroRigs)
        {
            if (boosting)
            {
                NeonExhaustFx.DriveNitro(rig, nitroLevel, flicker, car.SpeedKmh);
                if (started) NeonExhaustFx.IgniteNitro(rig);
            }
            else NeonExhaustFx.StopNitro(rig);
        }
    }

    void Bind()
    {
        if (engine == null) engine = GetComponent<MercedesAmgGt63EngineAudio>();
        if (engine != null) { engine.FlameBackfire -= OnBackfire; engine.FlameBackfire += OnBackfire; }
    }

    // Diagnostics only (NeonExhaustFxAllPreview): the same path as a backfire.
    internal void QaPop(float strength) => OnBackfire(strength);

    void OnBackfire(float strength)
    {
        if (builtFor == null || flameRigs == null) return;
        if (Time.timeScale <= 0f || NeonPauseMenu.IsPaused) return;
        // The AMG handler runs first and picks the pipes; follow its choice.
        int lit = 0;
        for (int i = 0; i < flameRigs.Length; i++)
            if (amgFlames != null && i < amgFlames.Count && amgFlames[i] != null && amgFlames[i].particleCount > 0)
            { NeonExhaustFx.Pop(flameRigs[i], strength, 1f); lit++; }
        if (lit == 0)
        {
            int mask = NeonExhaustFx.FlameMask(flameRigs.Length, strength);
            for (int i = 0; i < flameRigs.Length; i++) if ((mask & (1 << i)) != 0) NeonExhaustFx.Pop(flameRigs[i], strength, 1f);
        }
        LayeredPops++;
    }

    void Build(Transform first)
    {
        builtFor = first;
        var outlets = amg.Outlets;
        flameRigs = new NeonExhaustFx.FlameRig[outlets.Count];
        nitroRigs = new NeonExhaustFx.NitroRig[outlets.Count];
        Quaternion rearward = transform.rotation * NeonExhaustFx.Rearward;
        for (int i = 0; i < outlets.Count; i++)
        {
            flameRigs[i] = NeonExhaustFx.BuildFlame(outlets[i], Vector3.zero, Quaternion.identity, "AMG GT 63 S flame layers", 1f, false);
            flameRigs[i].root.transform.rotation = rearward;
            nitroRigs[i] = NeonExhaustFx.BuildNitro(outlets[i], Vector3.zero, Quaternion.identity, "AMG GT 63 S nitro layers", 1f, false);
            nitroRigs[i].root.transform.rotation = rearward;
        }
        // Same animated flame texture and gradient as the other cars.
        amgFlames = Field("flames");
        if (amgFlames != null) foreach (var p in amgFlames)
            {
                NeonExhaustFx.UpgradeFlameBody(p, .35f);
                var col = p.colorOverLifetime; col.color = NeonExhaustFx.FlameGradient();
            }
        var shells = Field("nitroShell");
        if (shells != null) foreach (var p in shells) NeonExhaustFx.UpgradeFlameBody(p, .3f);
        var cores = Field("nitroCore");
        if (cores != null && NeonExhaustFx.GlowMaterial != null)
            foreach (var p in cores) if (p != null) p.GetComponent<ParticleSystemRenderer>().sharedMaterial = NeonExhaustFx.GlowMaterial;
        nitroLevel = 0f; wasBoosting = false;
    }

    List<ParticleSystem> Field(string name) =>
        typeof(MercedesAmgGt63Exhaust).GetField(name, Private)?.GetValue(amg) as List<ParticleSystem>;

    void Clear()
    {
        if (engine != null) engine.FlameBackfire -= OnBackfire;
        if (flameRigs != null) foreach (var r in flameRigs) if (r != null && r.root != null) Destroy(r.root);
        if (nitroRigs != null) foreach (var r in nitroRigs) if (r != null && r.root != null) Destroy(r.root);
        flameRigs = new NeonExhaustFx.FlameRig[0]; nitroRigs = new NeonExhaustFx.NitroRig[0];
        amgFlames = null; builtFor = null; nitroLevel = 0f; wasBoosting = false;
    }
}
