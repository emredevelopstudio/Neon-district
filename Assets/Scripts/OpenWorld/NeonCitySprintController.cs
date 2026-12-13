using System;
using UnityEngine;

[DisallowMultipleComponent]
internal sealed class NeonCitySprintController : MonoBehaviour
{
    private const float StartRadius = 25f, HeatDistance = 600f;
    private PrototypeCarController car;
    private Rigidbody body;
    private GarageFirstPerson walker;
    private VehicleTuning tuning;
    private VillaVehicleSelection selection;
    private NeonCityLighting lighting;
    private NeonCityHeatSystem heat;
    private NeonWorldMap map;
    private NeonCitySprintTiming timing;
    private GameObject gate;
    private string attemptId, result;
    private bool showdown, pending, restoreShortTrial;
    private PrototypeTimeTrial shortTrial;
    private Vector2 previous;
    private float nextHeatAt, showUntil, retryAt;
    private int finishMs;
    // After a finished free sprint the same route can be driven again at once.
    private NeonCitySprintData.Route lastRoute;
    private float againUntil;
    private bool restarting;
    internal bool IsActive => timing != null;
    internal NeonCitySprintTiming Timing => timing;
    internal bool OffersRestart => !IsActive && !restarting && lastRoute != null && Time.unscaledTime < againUntil;
    internal bool Restarting => restarting;

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        body = GetComponent<Rigidbody>();
        walker = GetComponent<GarageFirstPerson>();
        tuning = GetComponent<VehicleTuning>();
        selection = GetComponent<VillaVehicleSelection>();
        heat = GetComponent<NeonCityHeatSystem>();
        shortTrial = GetComponent<PrototypeTimeTrial>();
    }

    private void Start()
    {
        lighting = FindAnyObjectByType<NeonCityLighting>();
        map = FindAnyObjectByType<NeonWorldMap>();
    }

    private bool Blocked => body == null || car == null || NeonSaveSystem.LocalGarage == null ||
        NeonPauseMenu.IsPaused || Time.timeScale <= 0f || NeonWorldLoading.IsLoading || NeonWorldMap.TransitionActive ||
        NeonSaveSystem.PositionRestoreActive || NeonDroneMode.IsActive || map?.IsOpen == true ||
        walker?.IsOnFoot == true || walker?.VehicleMenuOpen == true || tuning?.ShopOpen == true ||
        selection?.IsInside == true || selection?.RaceSelectionActive == true;

    private void Update()
    {
        if (Blocked) return;
        if (pending) { if (Time.unscaledTime >= retryAt) Settle(); return; }
        if (restarting) return;
        if (OffersRestart && NeonInputBindings.GetDown(NeonInputBindings.Action.Interact) &&
            !NeonLateShift.IsRunning && !NeonThursdayRuns.IsRunning) { StartCoroutine(Again(lastRoute)); return; }
        if (IsActive && showdown && !NeonLateShift.IsRunningType("sprint") && !NeonThursdayRuns.IsRunningType("sprint")) { End(false); return; }
        if (car.SpeedKmh >= 3f || !NeonInputBindings.GetDown(NeonInputBindings.Action.Interact)) return;
        if (IsActive) { End(false); return; }
        if (NeonLateShift.IsRunning || NeonThursdayRuns.IsRunning || NeonFirstDrive.HidesObjective || NeonSceneAwakens.HidesObjective) return;
        var route = Nearby();
        if (route != null) StartRoute(route, false);
    }

    internal bool StartRoute(NeonCitySprintData.Route route, bool isShowdown)
    {
        if (route == null || IsActive || Blocked || !car.isActiveAndEnabled || car.SpeedKmh >= 4f) return false;
        Vector2 position = Flat(body.position);
        Vector2 origin = route.At(0f, out var forward), offset = position - origin;
        Vector2 side = new Vector2(forward.y, -forward.x);
        if ((position - route.Staging).sqrMagnitude > StartRadius * StartRadius || Vector2.Dot(offset, forward) > -.5f ||
            Mathf.Abs(Vector2.Dot(offset, side)) > NeonCitySprintData.GateHalfWidth ||
            Vector2.Dot(Flat(body.rotation * Vector3.forward), forward) < .55f)
        {
            Show("Vor der Startlinie nach Fahrtrichtung ausrichten");
            return false;
        }

        if (lighting != null && !lighting.IsNight && !(lighting.IsTransitioning && lighting.TargetIsNight))
            lighting.TransitionToNight(true);
        restoreShortTrial = shortTrial != null && shortTrial.enabled;
        if (restoreShortTrial)
        {
            if (shortTrial.IsModeActive) shortTrial.SetTimeTrialActive(false);
            shortTrial.enabled = false;
        }
        attemptId = Guid.NewGuid().ToString("N");
        timing = new NeonCitySprintTiming(route);
        showdown = isShowdown;
        previous = position;
        nextHeatAt = HeatDistance;
        heat?.RaiseForSprint();
        PositionGate();
        return true;
    }

    private void FixedUpdate()
    {
        if (!IsActive || pending) return;
        if (NeonWorldMap.TransitionActive || NeonSaveSystem.PositionRestoreActive || walker?.IsOnFoot == true ||
            tuning?.ShopOpen == true || selection?.IsInside == true || selection?.RaceSelectionActive == true ||
            !NeonSaveSystem.SessionRunning)
        { End(false); return; }
        if (Blocked) return;
        Vector2 position = Flat(body.position);
        int last = timing.NextGate;
        var outcome = timing.Sample(previous, position, Time.fixedDeltaTime);
        previous = position;
        if (outcome == NeonCitySprintTiming.Result.Invalid) { End(false); return; }
        if (timing.Started && AdvanceHeat(timing.Progress, car.SpeedKmh, ref nextHeatAt)) heat?.RaiseForSprint();
        if (outcome == NeonCitySprintTiming.Result.Finished)
        {
            finishMs = Math.Max(1, (int)Math.Round(timing.Seconds * 1000d));
            pending = true;
            if (gate != null) gate.SetActive(false);
            Settle();
        }
        else if (last != timing.NextGate) PositionGate();
    }

    internal static bool AdvanceHeat(float progress, float speed, ref float next)
    {
        if (progress < next || speed < 65f) return false;
        next += HeatDistance;
        return true;
    }

    private void Settle()
    {
        var save = NeonSaveSystem.Instance;
        if (save == null || !save.AwardCitySprint(attemptId, timing.Route, finishMs, out int medal, out int credits))
        {
            retryAt = Time.unscaledTime + 2f;
            Show("Ergebnis wartet auf Speicherung");
            return;
        }
        string name = medal switch { 3 => "Gold", 2 => "Silber", 1 => "Bronze", _ => "Gültig" };
        Show($"{name} · {NeonRaceLeaderboard.Time(finishMs)} · +{credits:N0} Cr");
        if (!showdown) { lastRoute = timing.Route; againUntil = showUntil = Time.unscaledTime + 12f; }
        End(true);
    }

    private void End(bool finished)
    {
        bool notify = showdown;
        timing = null;
        pending = showdown = false;
        if (gate != null) gate.SetActive(false);
        if (restoreShortTrial && shortTrial != null) shortTrial.enabled = true;
        restoreShortTrial = false;
        if (notify) NeonLateShift.Finish("sprint", finishMs, finished);
        if (!finished) Show("Sprint abgebrochen · Strecke oder Checkpoint verlassen");
    }

    // "Nochmal fahren": back to the start line through the normal loading gate, then
    // straight into the next attempt. Driving on simply leaves the offer to expire.
    private System.Collections.IEnumerator Again(NeonCitySprintData.Route route)
    {
        restarting = true; lastRoute = null; againUntil = 0f;
        Vector2 forward2 = (route.path[1].Position - route.path[0].Position).normalized, staging = route.Staging;
        var heading = Quaternion.LookRotation(new Vector3(forward2.x, 0f, forward2.y));
        var pose = new Vector3(staging.x, NeonExactMapTerrain.RoadReferenceHeight(staging.x, staging.y) + .95f, staging.y);
        car.ClearDriverInput();
        bool kinematic = body.isKinematic;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.isKinematic = true; body.position = pose; body.rotation = heading;
        transform.SetPositionAndRotation(pose, heading); Physics.SyncTransforms();
        yield return NeonWorldLoading.Prepare(pose);
        body.position = pose; body.rotation = heading; transform.SetPositionAndRotation(pose, heading); Physics.SyncTransforms();
        body.isKinematic = kinematic;
        if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        NeonWorldLoading.DismissCover();
        var follow = FindAnyObjectByType<PrototypeFollowCamera>(); if (follow != null) follow.PrepareAfterWorldLoad();
        if (!NeonWorldLoading.Succeeded) { restarting = false; Show("Start nicht erreichbar · bitte selbst zur Startlinie fahren"); yield break; }
        float until = Time.unscaledTime + 4f;
        while (Time.unscaledTime < until && (Blocked || car.SpeedKmh >= 4f)) yield return null;
        restarting = false;
        if (!StartRoute(route, false)) Show("Zurück am Start · " + NeonInputBindings.Label(NeonInputBindings.Action.Interact) + " Start");
    }

    private NeonCitySprintData.Route Nearby()
    {
        var routes = NeonCitySprintData.Current?.routes;
        return routes == null ? null : Array.Find(routes, route => (route.Staging - Flat(body.position)).sqrMagnitude < StartRadius * StartRadius);
    }

    private void PositionGate()
    {
        if (gate == null)
        {
            gate = new GameObject("Innenstadt Sprint – Checkpoint");
            if (gameObject.scene.IsValid()) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gate, gameObject.scene);
            AddBeam(new Vector3(-NeonCitySprintData.GateHalfWidth, 1.65f, 0), new Vector3(.17f, 3.3f, .17f));
            AddBeam(new Vector3(NeonCitySprintData.GateHalfWidth, 1.65f, 0), new Vector3(.17f, 3.3f, .17f));
            AddBeam(new Vector3(0, 3.3f, 0), new Vector3(2f * NeonCitySprintData.GateHalfWidth, .16f, .16f));
        }
        Vector2 point = timing.Route.At(timing.Route.GateDistance(timing.NextGate), out Vector2 forward);
        float height = NeonExactMapTerrain.RoadReferenceHeight(point.x, point.y);
        gate.transform.SetPositionAndRotation(new Vector3(point.x, height + .03f, point.y),
            Quaternion.LookRotation(new Vector3(forward.x, 0, forward.y)));
        gate.SetActive(true);
    }

    private void AddBeam(Vector3 local, Vector3 scale)
    {
        var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
        beam.transform.SetParent(gate.transform, false);
        beam.transform.localPosition = local;
        beam.transform.localScale = scale;
        var collider = beam.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        var renderer = beam.GetComponent<Renderer>();
        if (shortTrial?.gateMaterial != null) renderer.sharedMaterial = shortTrial.gateMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static Vector2 Flat(Vector3 point) => new Vector2(point.x, point.z);
    private void Show(string text) { result = text; showUntil = Time.unscaledTime + 5f; }

    internal NeonCareerHud.EventLevel HudLevel => Blocked ? NeonCareerHud.EventLevel.None : IsActive ? NeonCareerHud.EventLevel.Running :
        Time.unscaledTime < showUntil ? NeonCareerHud.EventLevel.Result :
        NearbyHudRoute() != null ? NeonCareerHud.EventLevel.Hint : NeonCareerHud.EventLevel.None;

    private NeonCitySprintData.Route NearbyHudRoute() => car.SpeedKmh < 3f && !NeonLateShift.IsRunning && !NeonThursdayRuns.IsRunning ? Nearby() : null;

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Blocked) return;
        var layout = NeonCareerHud.For(car, map);
        // The finish gets its own card in the middle of the screen: the shared event panel
        // may be taken by a radio message at that very moment.
        if (OffersRestart)
        {
            NeonGarageMenuTheme.Initialize();
            // Sized by the screen, not by the small corner panel: this is the result of the run.
            float s = Mathf.Max(1f, Screen.height / 1080f) * 1.9f, width = 620f * s, edge = 14f * s;
            var card = new Rect((Screen.width - width) * .5f, Screen.height * .22f, width, 112f * s);
            NeonGarageMenuTheme.Fill(card, new Color(.025f, .065f, .08f, .94f));
            NeonGarageMenuTheme.Fill(new Rect(card.x, card.y, card.width, 3f * s), new Color(.10f, .85f, 1f, .95f));
            NeonCareerCaption.ActivityLabel(new Rect(card.x + edge, card.y + 9f * s, width - 2f * edge, 26f * s), "ZIEL · " + lastRoute.name, s, title: true);
            NeonCareerCaption.ActivityLabel(new Rect(card.x + edge, card.y + 40f * s, width - 2f * edge, 26f * s), result, s, title: true);
            NeonCareerCaption.ActivityLabel(new Rect(card.x + edge, card.y + 74f * s, width - 2f * edge, 24f * s),
                NeonInputBindings.Label(NeonInputBindings.Action.Interact) + "  Nochmal fahren      ·      Weiterfahren = zurück in die freie Fahrt", s);
            return;
        }
        if (layout.Panel != NeonCareerHud.EventPanel.Sprint) return;
        string title, detail;
        string vehicleClass = null;
        NeonVehicleClassRecommendation recommendation = default;
        if (IsActive)
        {
            title = timing.Route.name;
            detail = pending ? result : !timing.Started ? "Über die Startlinie fahren" :
                $"{NeonRaceLeaderboard.Time((int)(timing.Seconds * 1000))} · Tor {timing.NextGate}/{timing.Route.GateCount - 1}";
            if (!pending && timing.NextGate < timing.Route.GateCount)
                detail += $" · {(timing.Route.At(timing.Route.GateDistance(timing.NextGate), out _) - Flat(body.position)).magnitude:0} m";
            if (!pending && timing.TurnHint() is string turn) detail += " · " + turn;
            if (!pending && car.SpeedKmh < 3f)
                detail += " · " + NeonInputBindings.Label(NeonInputBindings.Action.Interact) + " Abbruch";
        }
        else if (Time.unscaledTime < showUntil)
        {
            title = "Innenstadt-Sprint"; detail = result;
        }
        else
        {
            var near = NearbyHudRoute();
            if (near == null) return;
            title = near.name;
            recommendation = new NeonVehicleClassRecommendation(near.recommendedClass);
            if (recommendation.Visible) vehicleClass = NeonVehicleClassRecommendation.ActiveClass(car);
            detail = $"{NeonInputBindings.Label(NeonInputBindings.Action.Interact)} Start · {(near.Length / 1000f):0.00} km";
            var best = NeonRaceLeaderboard.CitySprintBest(near.id);
            if (best != null) detail += " · PB " + NeonRaceLeaderboard.Time(best.bestMilliseconds);
        }
        NeonGarageMenuTheme.Initialize();
        var panel = layout.Event;
        float scale = layout.Scale, pad = 12f * scale;
        panel.height = (recommendation.Visible ? 81f : 57f) * scale;
        NeonGarageMenuTheme.Fill(panel, new Color(.025f, .065f, .08f, .93f));
        NeonCareerCaption.ActivityLabel(new Rect(panel.x + pad, panel.y + 4f * scale, panel.width - 2f * pad, 24f * scale), title, scale, title: true);
        NeonCareerCaption.ActivityLabel(new Rect(panel.x + pad, panel.y + 29f * scale, panel.width - 2f * pad, 23f * scale), detail, scale);
        if (recommendation.Visible)
            NeonCareerCaption.ActivityLabel(new Rect(panel.x + pad, panel.y + 53f * scale, panel.width - 2f * pad, 23f * scale),
                recommendation.Text(vehicleClass), scale, tint: recommendation.StatusTint(vehicleClass));
    }

    private void OnDestroy() { if (gate != null) Destroy(gate); }
}
