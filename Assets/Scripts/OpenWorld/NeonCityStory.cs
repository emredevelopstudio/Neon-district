using System.Collections.Generic;
using UnityEngine;
using Phase = NeonPrologueData.Phase;

// Story 2026-12-03: "Die Stadt gehoert den Schnellsten". Runs on the player car after the first car purchase
// and replaces the old night run and journey (they are switched off while it runs, their code stays dormant).
// Talk steps play at the Midnight Yard; race steps are street races against rival cars. A dangerous race raises
// the city heat at once (crash, top speed, a spot where the police sees the field); after the finish the prize is
// paid only once the player has shaken off the police. Caught or beaten, the race is driven again.
[DisallowMultipleComponent]
internal sealed class NeonCityStory : MonoBehaviour
{
    private enum Stage { Travel, Talking, ToStart, Countdown, Racing, Escape, Settling, Done }

    private const float YardRadius = 26f, StartRadius = 18f, CountdownSeconds = 3f, LeaveCourseMetres = 260f;
    private static NeonCityStory active;
    private PrototypeCarController car;
    private Rigidbody body;
    private GarageFirstPerson walker;
    private NeonWorldMap map;
    private NeonCityHeatSystem heat;
    private Stage stage;
    private int shownStep = -1;
    private readonly Queue<NeonCityStoryData.Line> lines = new Queue<NeonCityStoryData.Line>();
    private NeonCityStoryData.Line caption;
    private float captionUntil, noticeUntil, nextCommit, nextPlan, nextLegacyCheck, countdownUntil, nextCrashRaise;
    private string notice;
    private readonly NeonVenueCharacter[] cast = { new NeonVenueCharacter(), new NeonVenueCharacter(), new NeonVenueCharacter(), new NeonVenueCharacter() };
    private bool castShown;
    private NeonCityStoryRace race;
    private NeonStoryMotorist[] rivals;
    private GameObject startGate, finishGate;
    private float playerStation, rivalsVisibleUntil;
    private Vector3 previous;
    private bool speedRaised, held, wonPending;
    private bool[] spotsFired;
    private int finishPlace;
    private RigidbodyConstraints heldConstraints;
    private float lastArrestAt = -99f, stillSince = -1f;
    private int lastCredits = -1, lastHeat;
    private Vector3 guided = new Vector3(float.NaN, 0f, 0f);

    // The new story takes over once the prologue purchase and the drive home are done (or for any older save).
    internal static bool Running => NeonCityStoryData.Current != null && NeonPrologueData.Stage == Phase.None &&
        NeonFirstDrive.Active == null;
    internal static int CurrentStep => NeonMissionJournal.Find(NeonCityStoryData.MissionId)?.step ?? 0;
    internal static string ProgressLabel =>
        NeonCityStoryData.At(NeonCityStoryData.Current, Mathf.Max(1, CurrentStep))?.chapter ?? "Prolog";

    internal static NeonMissionJournal.Objective Objective()
    {
        var book = NeonCityStoryData.Current;
        var step = NeonCityStoryData.At(book, Mathf.Max(1, CurrentStep));
        if (step == null) return default;
        if (active != null && active.shownStep == CurrentStep) return active.Describe(book, step);
        return new NeonMissionJournal.Objective(step.chapter, step.objective, step.IsTalk ? YardPoint : step.IsRace ? step.race.start.Road : null);
    }

    private static Vector3 YardPoint => NeonDestinations.Meeting.At(0f, 50f, NeonDestinations.RoadY);

    private NeonMissionJournal.Objective Describe(NeonCityStoryData.Book book, NeonCityStoryData.Step step)
    {
        switch (stage)
        {
            case Stage.ToStart:
                return new NeonMissionJournal.Objective(step.chapter, step.objective, race != null ? race.Grid.position : step.race.start.Road);
            case Stage.Countdown:
            case Stage.Racing:
                return new NeonMissionJournal.Objective(book.raceTitle, step.race.name, race?.NextTarget(playerStation));
            case Stage.Escape:
            case Stage.Settling:
                return new NeonMissionJournal.Objective(book.escapeTitle, book.escapeObjective, Hideout());
            case Stage.Talking:
            case Stage.Done:
                return new NeonMissionJournal.Objective(step.chapter, step.objective);
            default:
                return new NeonMissionJournal.Objective(step.chapter, step.objective, YardPoint);
        }
    }

    private void Awake()
    {
        active = this;
        car = GetComponent<PrototypeCarController>();
        body = GetComponent<Rigidbody>();
        walker = GetComponent<GarageFirstPerson>();
        heat = GetComponent<NeonCityHeatSystem>();
    }

    private void OnDestroy()
    {
        ClearRace();
        ClearCast();
        ReleaseCar();
        if (active == this) active = null;
    }

    private bool Playing => NeonSaveSystem.SessionRunning && !NeonWorldLoading.IsLoading && !NeonPauseMenu.IsPaused &&
        !NeonSaveSystem.PositionRestoreActive && !NeonWorldMap.TransitionActive && map?.IsOpen != true &&
        !NeonDroneMode.IsActive && !NeonDealerTestDrive.Running && !NeonCustomerDeliveryController.Running && Time.timeScale > 0f;

    private bool InCar => walker == null || !walker.IsOnFoot;
    private float Speed => car != null ? car.SpeedKmh : 0f;
    private static int HeatLevel => NeonSaveSystem.LocalGarage?.NightHeat.level ?? 0;

    private void Update()
    {
        var book = NeonCityStoryData.Current;
        if (book == null || car == null || body == null) return;
        if (!Running)
        {
            if (shownStep != -1) Leave();
            return;
        }
        if (map == null) map = FindAnyObjectByType<NeonWorldMap>();
        if (heat == null) heat = GetComponent<NeonCityHeatSystem>();
        DisableLegacy();
        if (!Playing) return;
        int number = CurrentStep;
        if (number == 0)
        {
            TryCommit(1, 0, null);
            return;
        }
        var step = NeonCityStoryData.At(book, number);
        if (step == null) return;
        if (number != shownStep) EnterStep(number, step);
        PlayLines();
        Guide();
        switch (stage)
        {
            case Stage.Travel: TickTravel(step); break;
            case Stage.Talking:
                ShowCast(step); // models load asynchronously; keep asking until every actor stands
                if (lines.Count == 0 && Time.time >= captionUntil && TryCommit(number + 1, 0, step.phone)) shownStep = -1;
                break;
            case Stage.ToStart: TickToStart(book, step); break;
            case Stage.Countdown:
                if (Time.time >= countdownUntil)
                {
                    ReleaseCar();
                    previous = body.position;
                    stage = Stage.Racing;
                }
                break;
            case Stage.Racing: TickRacing(book, step); break;
            case Stage.Escape: TickEscape(step); break;
            case Stage.Settling:
                if (TryCommit(number + 1, step.race.prize, step.phone))
                {
                    Notice(string.Format(book.prize, step.race.prize.ToString("N0"), step.race.name));
                    // The chase is over: drop radio calls still waiting and let the "escaped" line follow quickly.
                    lines.Clear();
                    captionUntil = Mathf.Min(captionUntil, Time.time + 1f);
                    Say(step.race.escaped);
                    shownStep = -1;
                }
                break;
        }
        if (rivals != null && stage is Stage.ToStart && race != null) StageRivalsAtGrid();
        if (rivals != null && stage is Stage.Escape or Stage.Settling && Time.time > rivalsVisibleUntil) ClearRivals();
        if (castShown && !step.IsTalk && (stage != Stage.ToStart || Flat(Here - YardPoint) > 170f)) ClearCast();
    }

    private Vector3 Here => walker != null && walker.IsOnFoot && walker.PlayerTransform != null ? walker.PlayerTransform.position : body.position;

    private void FixedUpdate()
    {
        if (stage != Stage.Racing || race == null || rivals == null || !Playing) return;
        Vector3 position = body.position;
        playerStation = race.Station(position, playerStation);
        float dt = Time.fixedDeltaTime;
        for (int i = 0; i < rivals.Length; i++)
        {
            float station = race.RivalStation[i];
            bool blocked = station < race.Length - 1f && rivals[i].Blocked(race.At(station), race.Heading(station), 10f);
            race.AdvanceRival(i, dt, playerStation, blocked);
            float speed = race.RivalSpeed[i];
            rivals[i].Show(race.At(race.RivalStation[i]), race.Heading(race.RivalStation[i]), false, speed, speed < 1f);
        }
        if (finishPlace == 0 && race.CrossesFinish(previous, position)) finishPlace = 1 + race.FinishedRivals;
        previous = position;
    }

    private void OnCollisionEnter(Collision hit)
    {
        if (stage != Stage.Racing || Time.time < nextCrashRaise || body == null) return;
        if (hit.impulse.magnitude / Mathf.Max(1f, body.mass) < 3f) return;
        nextCrashRaise = Time.time + 6f;
        RaiseHeat(HeatLevel + 1);
        Radio(NeonCityStoryData.Current?.crashLine);
    }

    // ---- Steps -------------------------------------------------------------------------------------------

    private void EnterStep(int number, NeonCityStoryData.Step step)
    {
        ClearRace();
        ReleaseCar();
        shownStep = number;
        wonPending = false;
        stage = step.IsTalk ? Stage.Travel : step.IsRace ? Stage.ToStart : Stage.Done;
        // After a talk the crew stays on the yard until the player drives off or the countdown starts (see Update).
        guided = new Vector3(float.NaN, 0f, 0f);
    }

    private void Leave()
    {
        ClearRace();
        ClearCast();
        ReleaseCar();
        lines.Clear();
        caption = null;
        shownStep = -1;
        stage = Stage.Travel;
        if (map != null && map.MissionWaypoint) map.ReleaseMissionWaypoint();
    }

    private void TickTravel(NeonCityStoryData.Step step)
    {
        float distance = Flat(Here - YardPoint);
        if (distance < 170f) ShowCast(step);
        else if (castShown) ClearCast();
        if (distance > YardRadius || InCar && Speed > 14f) return;
        stage = Stage.Talking;
        Say(step.lines);
    }

    private void TickToStart(NeonCityStoryData.Book book, NeonCityStoryData.Step step)
    {
        if (!EnsureRace(step)) return;
        PlaceGate(ref startGate, race.Grid, new Color(.2f, .85f, 1f));
        float distance = Flat(body.position - race.Grid.position);
        if (distance < 260f) EnsureRivals(step);
        if (distance > StartRadius || !InCar || Speed > 3f) { stillSince = -1f; return; }
        if (stillSince < 0f) stillSince = Time.time;
        if (Time.time - stillSince < 1.2f) return;
        if (HeatLevel > 0) { if (Time.time >= noticeUntil) Notice(book.heatFirst); return; }
        var grid = GroundPose(race.Grid);
        if (grid == null || !NeonSavedPositionRestore.SafeSurface(car, body, grid.Value.position, grid.Value.rotation))
        {
            if (Time.time >= noticeUntil) Notice(book.gridBlocked);
            return;
        }
        stillSince = -1f;
        NeonPrologue.PlaceTemporaryVehicle(body, grid.Value);
        HoldCar();
        countdownUntil = Time.time + CountdownSeconds;
        playerStation = 0f;
        previous = body.position;
        finishPlace = 0;
        speedRaised = false;
        spotsFired = new bool[step.race.spots?.Length ?? 0];
        lastArrestAt = -99f;
        lastHeat = 0;
        if (startGate != null) Destroy(startGate);
        startGate = null;
        PlaceGate(ref finishGate, race.FinishPose, new Color(1f, .55f, .2f));
        Say(step.race.intro);
        stage = Stage.Countdown;
    }

    private void TickRacing(NeonCityStoryData.Book book, NeonCityStoryData.Step step)
    {
        var settings = step.race;
        if (!speedRaised && Speed > settings.dangerKmh)
        {
            speedRaised = true;
            RaiseHeat(HeatLevel + 1);
            Radio(book.speedLine);
        }
        if (settings.spots != null)
            for (int i = 0; i < settings.spots.Length; i++)
            {
                if (spotsFired[i] || playerStation < settings.spots[i].at * race.FinishStation) continue;
                spotsFired[i] = true;
                RaiseHeat(settings.spots[i].level);
                Say(settings.spots[i].line);
            }
        var pursuit = heat != null ? heat.MapPursuit : null;
        if (pursuit != null && pursuit.ArrestProgress > .3f) lastArrestAt = Time.time;
        int level = HeatLevel;
        bool caught = level == 0 && lastHeat > 0 && Time.time - lastArrestAt < 2.5f;
        lastHeat = level;
        if (caught)
        {
            Say(settings.busted);
            ClearRivals();
            race.Reset();
            if (finishGate != null) Destroy(finishGate);
            finishGate = null;
            stage = Stage.ToStart;
            return;
        }
        if (finishPlace == 0 && (race.DistanceFromCourse(body.position, playerStation) > LeaveCourseMetres || !InCar))
            finishPlace = race.Rivals + 1;
        if (finishPlace == 0) return;
        if (finishGate != null) Destroy(finishGate);
        finishGate = null;
        rivalsVisibleUntil = Time.time + 10f;
        if (finishPlace == 1)
        {
            Say(settings.win);
            lastCredits = NeonSaveSystem.LocalGarage?.Credits ?? -1;
            lastHeat = HeatLevel;
            if (lastHeat > 0) Say(settings.escape);
            stage = lastHeat > 0 ? Stage.Escape : Stage.Settling;
            return;
        }
        Say(settings.lost);
        ClearRivals();
        race.Reset();
        stage = Stage.ToStart;
    }

    private void TickEscape(NeonCityStoryData.Step step)
    {
        var pursuit = heat != null ? heat.MapPursuit : null;
        if (pursuit != null && pursuit.ArrestProgress > .3f) lastArrestAt = Time.time;
        int level = HeatLevel;
        int credits = NeonSaveSystem.LocalGarage?.Credits ?? lastCredits;
        if (level > 0)
        {
            lastHeat = level;
            lastCredits = credits;
            return;
        }
        bool busted = Time.time - lastArrestAt < 2.5f || lastCredits >= 0 && credits < lastCredits;
        if (!busted)
        {
            stage = Stage.Settling;
            return;
        }
        Say(step.race.busted);
        ClearRivals();
        race?.Reset();
        stage = Stage.ToStart;
    }

    private bool TryCommit(int next, int reward, NeonCityStoryData.Line[] phone)
    {
        if (Time.unscaledTime < nextCommit) return false;
        nextCommit = Time.unscaledTime + .8f;
        var save = NeonSaveSystem.Instance;
        if (save != null && save.CommitCityStory(next, reward, phone)) return true;
        if (Time.time >= noticeUntil) Notice(NeonCityStoryData.Current?.saveProblem);
        return false;
    }

    // ---- Race --------------------------------------------------------------------------------------------

    private bool EnsureRace(NeonCityStoryData.Step step)
    {
        if (race != null) return true;
        if (Time.unscaledTime < nextPlan) return false;
        nextPlan = Time.unscaledTime + 1f;
        if (NeonEuropeanRoadNetwork.Shared is not { } network) return false;
        race = NeonCityStoryRace.Plan(step.race, new NeonGpsRoute(network));
        return race != null;
    }

    private void EnsureRivals(NeonCityStoryData.Step step)
    {
        if (rivals != null) return;
        rivals = new NeonStoryMotorist[step.race.rivals.Length];
        for (int i = 0; i < rivals.Length; i++)
            rivals[i] = new NeonStoryMotorist(transform.parent, step.race.rivals[i].who, step.race.rivals[i].model);
        StageRivalsAtGrid();
    }

    private void StageRivalsAtGrid()
    {
        for (int i = 0; i < rivals.Length; i++)
            rivals[i].Show(race.At(race.RivalStation[i]), race.Heading(race.RivalStation[i]), false, 0f, true);
    }

    private void ClearRivals()
    {
        if (rivals != null) foreach (var rival in rivals) rival?.Clear();
        rivals = null;
    }

    private void ClearRace()
    {
        ClearRivals();
        race = null;
        if (startGate != null) Destroy(startGate);
        if (finishGate != null) Destroy(finishGate);
        startGate = finishGate = null;
        finishPlace = 0;
    }

    private void RaiseHeat(int atLeast)
    {
        var garage = NeonSaveSystem.LocalGarage;
        if (garage == null || heat == null) return;
        atLeast = Mathf.Min(3, atLeast);
        for (int guard = 0; garage.NightHeat.level < atLeast && guard < 3; guard++) heat.RaiseForSprint();
    }

    private Vector3 Hideout()
    {
        Vector3 here = body != null ? body.position : Vector3.zero;
        Vector3 best = YardPoint;
        float nearest = float.PositiveInfinity;
        foreach (var shelter in NeonCityHeatSystem.Shelters)
        {
            if (shelter.Property != null && shelter.Property != NeonPlayerPropertyCatalog.StarterHomeId && !shelter.IsOwned) continue;
            float distance = Flat(here - shelter.Position);
            if (distance >= nearest) continue;
            nearest = distance;
            best = shelter.Position;
        }
        return best;
    }

    private Pose? GroundPose(Pose pose)
    {
        var hits = Physics.RaycastAll(pose.position + Vector3.up * 8f, Vector3.down, 20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        Vector3? ground = null;
        foreach (var hit in hits)
        {
            if (hit.collider == null || hit.collider.attachedRigidbody == body || hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.normal.y < .9f || hit.distance >= nearest) continue;
            nearest = hit.distance;
            ground = hit.point;
        }
        return ground is Vector3 point ? new Pose(point + Vector3.up * .6f, pose.rotation) : null;
    }

    private void HoldCar()
    {
        if (held) return;
        car.ClearDriverInput();
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        heldConstraints = body.constraints;
        body.constraints = RigidbodyConstraints.FreezeAll;
        held = true;
    }

    private void ReleaseCar()
    {
        if (!held) return;
        if (body != null) body.constraints = heldConstraints;
        held = false;
    }

    private void PlaceGate(ref GameObject gate, Pose pose, Color color)
    {
        if (gate != null) return;
        gate = new GameObject("Stadt-Story Tor");
        gate.transform.SetPositionAndRotation(pose.position, pose.rotation);
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var material = shader != null ? new Material(shader) { color = color } : null;
        Beam(gate.transform, new Vector3(-7f, 2f, 0f), new Vector3(.18f, 4f, .18f), material);
        Beam(gate.transform, new Vector3(7f, 2f, 0f), new Vector3(.18f, 4f, .18f), material);
        Beam(gate.transform, new Vector3(0f, 4f, 0f), new Vector3(14f, .18f, .18f), material);
    }

    private static void Beam(Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
        beam.transform.SetParent(parent, false);
        beam.transform.localPosition = position;
        beam.transform.localScale = scale;
        beam.GetComponent<Collider>().enabled = false;
        var renderer = beam.GetComponent<Renderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (material != null) renderer.sharedMaterial = material;
    }

    // ---- People, lines, guidance -------------------------------------------------------------------------

    private void ShowCast(NeonCityStoryData.Step step)
    {
        var parent = NeonSaveSystem.Instance != null ? NeonSaveSystem.Instance.transform : transform.parent;
        int count = step.cast?.Length ?? 0;
        for (int i = 0; i < cast.Length; i++)
        {
            if (i >= count) { cast[i].Clear(); continue; }
            // A small group beside the yard lane, close enough to read faces when the car stops at the talk point.
            float x = -7.5f + (i - (count - 1) * .5f) * 1.8f;
            cast[i].Show(step.cast[i], NeonDestinations.Meeting.At(x, 44f + Mathf.Abs(x + 7.5f) * .3f), Quaternion.Euler(0f, 160f, 0f), parent);
        }
        castShown = true;
    }

    private void ClearCast()
    {
        foreach (var actor in cast) actor.Clear();
        castShown = false;
    }

    private void Say(NeonCityStoryData.Line line)
    {
        if (line != null) lines.Enqueue(line);
    }

    private void Say(NeonCityStoryData.Line[] said)
    {
        if (said != null) foreach (var line in said) Say(line);
    }

    private void Radio(string text)
    {
        if (!string.IsNullOrEmpty(text)) Say(new NeonCityStoryData.Line { id = "stadt_funk", speaker = "Leyla · Funk", text = text });
    }

    private void Notice(string text)
    {
        notice = text;
        noticeUntil = Time.time + 4f;
    }

    private void PlayLines()
    {
        if (Time.time < captionUntil || lines.Count == 0) return;
        caption = lines.Dequeue();
        float voice = caption.id != null ? NeonWorldAmbience.PlayRadioVoice(caption.id) : 0f;
        captionUntil = Time.time + Mathf.Max(3.4f, caption.text.Length / 17f, voice + .25f);
    }

    private void Guide()
    {
        if (map == null || stage is Stage.Done) return;
        var target = Objective().Target;
        if (!target.HasValue)
        {
            // While the crew is talking at the yard there is nowhere to drive: no arrow, no distance.
            if (map.MissionWaypoint) map.ReleaseMissionWaypoint();
            guided = new Vector3(float.NaN, 0f, 0f);
            return;
        }
        Vector3 point = target.Value;
        if (Flat(point - guided) < 2f && map.MissionWaypoint) return;
        guided = point;
        map.GuideMission(point);
    }

    private void DisableLegacy()
    {
        if (Time.unscaledTime < nextLegacyCheck) return;
        nextLegacyCheck = Time.unscaledTime + 1f;
        if (TryGetComponent(out NeonNightRun night) && night.enabled) night.enabled = false;
        if (TryGetComponent(out NeonSceneAwakens scenes) && scenes.enabled) scenes.enabled = false;
    }

    private static float Flat(Vector3 offset)
    {
        offset.y = 0f;
        return float.IsFinite(offset.x) ? offset.magnitude : float.PositiveInfinity;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || !Running || !Playing || walker != null && walker.VehicleMenuOpen) return;
        var book = NeonCityStoryData.Current;
        var step = NeonCityStoryData.At(book, CurrentStep);
        if (caption != null && Time.time < captionUntil) NeonCareerCaption.Draw(caption.speaker, caption.text, null);
        else if (notice != null && Time.time < noticeUntil) NeonCareerCaption.Draw(step?.chapter ?? book.raceTitle, notice, null);
        else if (stage == Stage.ToStart && race != null && Flat(body.position - race.Grid.position) <= StartRadius && InCar)
            NeonCareerCaption.Draw(step?.race?.name ?? book.raceTitle, HeatLevel > 0 ? book.heatFirst : book.startPrompt, null);
        if (step?.race == null || race == null || !NeonCareerHud.For(car, map).Visible) return;
        if (stage == Stage.Countdown)
            DrawBottom(step.race.name, string.Format(book.countdownHud, Mathf.Max(1, Mathf.CeilToInt(countdownUntil - Time.time))));
        else if (stage == Stage.Racing)
        {
            float remaining = Mathf.Max(0f, race.FinishStation - playerStation);
            string distance = remaining >= 1000f ? (remaining / 1000f).ToString("F1") + " km" : Mathf.RoundToInt(remaining) + " m";
            DrawBottom(step.race.name, string.Format(book.raceHud, race.Place(playerStation), race.Rivals + 1, distance));
        }
    }

    private static void DrawBottom(string title, string detail)
    {
        var safe = Screen.safeArea;
        float scale = Mathf.Clamp(safe.height / 900f, .7f, 1f);
        float width = Mathf.Min(420f * scale, safe.width * .48f);
        var box = new Rect(safe.center.x - width * .5f, Screen.height - safe.yMin - 92f * scale, width, 61f * scale);
        NeonGarageMenuTheme.Initialize();
        NeonGarageMenuTheme.Fill(box, new Color(.025f, .065f, .075f, .94f));
        NeonCareerCaption.ActivityLabel(new Rect(box.x + 12f * scale, box.y, width - 24f * scale, 28f * scale), title, scale, true);
        NeonCareerCaption.ActivityLabel(new Rect(box.x + 12f * scale, box.y + 26f * scale, width - 24f * scale, 29f * scale), detail, scale);
    }
}
