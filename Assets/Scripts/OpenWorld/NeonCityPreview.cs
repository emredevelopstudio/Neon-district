using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using NeonDistrict.LivingCity;

// Story 2026-12-03: a new career opens with a look three months ahead. The final night: the player drives a borrowed
// top car (StoryData/city_story.json "preview") behind Rafa while Hana's patrols join the chase. At the finish (or when
// skipped) the screen goes black with "Drei Monate vorher" and the career starts at Martin's used-car lot as before.
// Nothing of it is saved: quitting during the look ahead simply starts at the lot. The real heat system is off during
// the prologue, so the chasing patrols are staged here and can never fine or arrest the player.
[DisallowMultipleComponent]
internal sealed class NeonCityPreview : MonoBehaviour
{
    private enum Stage { Title, Racing, Ending, Leaving }
    private const float TitleSeconds = 4.5f, CountdownSeconds = 3f, SkipHoldSeconds = 1f, MaxRaceSeconds = 210f;
    private const float FadeSeconds = 1.4f, BlackSeconds = 2.6f, ControlSeconds = 4f, LeaveCourseMetres = 300f;
    private static readonly NeonInputBindings.Action[][] ControlKeys =
    {
        new[] { NeonInputBindings.Action.DriveForward, NeonInputBindings.Action.DriveReverse },
        new[] { NeonInputBindings.Action.SteerLeft, NeonInputBindings.Action.SteerRight },
        new[] { NeonInputBindings.Action.Handbrake },
        new[] { NeonInputBindings.Action.Nitro },
        new[] { NeonInputBindings.Action.Camera }
    };

    // Set by a fresh career start; NeonPrologue.StartDrive takes it once.
    internal static bool Requested;
    private static NeonCityPreview active;
    internal static bool Running => active != null;
    internal static NeonCityStoryData.Preview Settings => NeonCityStoryData.Current?.preview;
    internal static string VisibleCaption => active != null && active.caption != null && Time.time < active.captionUntil ? active.caption.text : null;

    private NeonPrologue flow;
    private NeonCityStoryRace race;
    private PrototypeCarController car;
    private Rigidbody body;
    private NeonWorldMap map;
    private NeonCityLighting lighting;
    private NeonStoryMotorist[] rivals;
    private readonly List<Patrol> patrols = new List<Patrol>();
    private readonly Queue<NeonCityStoryData.Line> lines = new Queue<NeonCityStoryData.Line>();
    private NeonCityStoryData.Line caption;
    private Stage stage;
    private bool held, finished, introSaid;
    private bool[] spotsFired, patrolJoined;
    private RigidbodyConstraints heldConstraints;
    private Vector3 previous, guided = new Vector3(float.NaN, 0f, 0f);
    private GameObject finishGate;
    private float started, goAt, racingSince, captionUntil, playerStation, skipHeld, offCourseSince = -1f, stillSince = -1f;
    private float endAt, fade, blackUntil;
    private GUIStyle cardTitle, cardText, skipStyle;

    internal static bool TakeRequest()
    {
        bool requested = Requested;
        Requested = false;
        return requested;
    }

    // The course is planned from map data before the world around it is loaded, so the career can start on its grid.
    internal static NeonCityStoryRace Plan()
    {
        var settings = Settings;
        if (settings == null || NeonEuropeanRoadNetwork.Shared is not { } network) return null;
        if (Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(settings.model)) == null) return null;
        return NeonCityStoryRace.Plan(settings.race, new NeonGpsRoute(network));
    }

    internal static Pose GridPose(NeonCityStoryRace race) => new Pose(race.Grid.position + Vector3.up * .6f, race.Grid.rotation);

    internal static void Begin(NeonPrologue flow, NeonCityStoryRace race)
    {
        var preview = flow.GetComponent<NeonCityPreview>() ?? flow.gameObject.AddComponent<NeonCityPreview>();
        preview.Setup(flow, race);
    }

    internal static NeonMissionJournal.Objective Objective()
    {
        var settings = Settings;
        if (active == null || settings == null || active.stage is Stage.Leaving) return default;
        Vector3? target = active.stage is Stage.Racing && active.race != null ? active.race.NextTarget(active.playerStation) : null;
        return new NeonMissionJournal.Objective(settings.raceTitle, settings.objective, target);
    }

    private void Setup(NeonPrologue owner, NeonCityStoryRace course)
    {
        active = this;
        flow = owner;
        race = course;
        car = GetComponent<PrototypeCarController>();
        body = GetComponent<Rigidbody>();
        map = FindAnyObjectByType<NeonWorldMap>();
        lighting = FindAnyObjectByType<NeonCityLighting>();
        race.Reset();
        spotsFired = new bool[race.Settings.spots?.Length ?? 0];
        patrolJoined = new bool[Settings.policeAt.Length];
        rivals = new NeonStoryMotorist[race.Rivals];
        for (int i = 0; i < rivals.Length; i++)
            rivals[i] = new NeonStoryMotorist(transform.parent, race.Settings.rivals[i].who, race.Settings.rivals[i].model);
        ShowRivalsStanding();
        PlaceFinishGate();
        HoldCar();
        started = Time.time;
        goAt = started + TitleSeconds + CountdownSeconds;
        stage = Stage.Title;
    }

    private bool Playing => NeonSaveSystem.SessionRunning && !NeonWorldLoading.IsLoading && !NeonPauseMenu.IsPaused &&
        !NeonSaveSystem.PositionRestoreActive && !NeonWorldMap.TransitionActive && map?.IsOpen != true && Time.timeScale > 0f;

    private float Speed => car != null ? car.SpeedKmh : 0f;

    private void Update()
    {
        if (stage == Stage.Leaving || car == null || body == null) return;
        if (!Playing) return;
        PlayLines();
        if (stage is Stage.Title or Stage.Racing)
        {
            skipHeld = Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter) ? skipHeld + Time.unscaledDeltaTime : 0f;
            if (skipHeld >= SkipHoldSeconds) { BeginEnding(false); return; }
        }
        switch (stage)
        {
            case Stage.Title:
                ShowRivalsStanding();
                if (!introSaid && Time.time >= started + TitleSeconds) { introSaid = true; Say(race.Settings.intro); }
                if (Time.time < goAt) break;
                ReleaseCar();
                previous = body.position;
                racingSince = Time.time;
                stage = Stage.Racing;
                break;
            case Stage.Racing:
                TickRacing();
                break;
            case Stage.Ending:
                if (Time.time < endAt) break;
                fade = Mathf.Min(1f, fade + Time.unscaledDeltaTime / FadeSeconds);
                if (fade < 1f) break;
                stage = Stage.Leaving;
                StartCoroutine(Leave());
                break;
        }
        Guide();
    }

    private void TickRacing()
    {
        var settings = race.Settings;
        if (settings.spots != null)
            for (int i = 0; i < settings.spots.Length; i++)
            {
                if (spotsFired[i] || playerStation < settings.spots[i].at * race.FinishStation) continue;
                spotsFired[i] = true;
                Say(settings.spots[i].line);
            }
        for (int i = 0; i < patrolJoined.Length; i++)
        {
            if (patrolJoined[i] || playerStation < Settings.policeAt[i] * race.FinishStation) continue;
            patrolJoined[i] = true;
            var patrol = Patrol.Create(transform.parent, Settings.policeModel, patrols.Count == 0);
            if (patrol == null) continue;
            patrol.Station = Mathf.Max(0f, playerStation - 75f);
            patrol.Speed = body.linearVelocity.magnitude * .9f;
            patrols.Add(patrol);
        }
        if (finished) { BeginEnding(true); return; }
        bool off = race.DistanceFromCourse(body.position, playerStation) > LeaveCourseMetres;
        offCourseSince = off ? offCourseSince < 0f ? Time.time : offCourseSince : -1f;
        stillSince = Speed < 4f ? stillSince < 0f ? Time.time : stillSince : -1f;
        if (offCourseSince >= 0f && Time.time - offCourseSince > 6f || stillSince >= 0f && Time.time - stillSince > 25f ||
            Time.time - racingSince > MaxRaceSeconds) BeginEnding(false);
    }

    private void FixedUpdate()
    {
        if (stage is not (Stage.Racing or Stage.Ending) || race == null || !Playing) return;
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
        float playerSpeed = body.linearVelocity.magnitude;
        for (int i = 0; i < patrols.Count; i++)
        {
            // Close in to a fixed gap behind the player, never overtake: they are there to be seen in the mirror.
            var patrol = patrols[i];
            float target = Mathf.Max(0f, playerStation - (17f + 15f * i));
            float wanted = Mathf.Max(0f, playerSpeed + Mathf.Clamp((target - patrol.Station) * .8f, -15f, 25f));
            patrol.Speed = Mathf.MoveTowards(patrol.Speed, wanted, 14f * dt);
            float next = Mathf.Min(patrol.Station + patrol.Speed * dt, target);
            float step = Mathf.Max(0f, next - patrol.Station);
            patrol.Station = Mathf.Max(patrol.Station, next);
            patrol.Place(race.At(patrol.Station), race.Heading(patrol.Station), step);
        }
        if (stage == Stage.Racing && !finished && race.CrossesFinish(previous, position)) finished = true;
        previous = position;
    }

    private void BeginEnding(bool atFinish)
    {
        stage = Stage.Ending;
        lines.Clear();
        captionUntil = Mathf.Min(captionUntil, Time.time + .3f);
        Say(race.Settings.win);
        endAt = Time.time + (atFinish ? 2.4f : .3f);
        if (finishGate != null) Destroy(finishGate);
        finishGate = null;
        if (map != null && map.MissionWaypoint) map.ReleaseMissionWaypoint(); // no turn hints past the finish
    }

    // The screen is black: put the career where it belongs and fade back in at the lot.
    private IEnumerator Leave()
    {
        blackUntil = Time.unscaledTime + BlackSeconds;
        ClearActors();
        if (map != null && map.MissionWaypoint) map.ReleaseMissionWaypoint();
        ReleaseCar();
        car.ClearDriverInput();
        lines.Clear();
        caption = null;
        if (lighting != null && lighting.IsNight) lighting.SetNight(false);
        yield return flow.ReturnToLotAfterPreview();
        while (Time.unscaledTime < blackUntil) yield return null;
        while (fade > 0f)
        {
            fade = Mathf.Max(0f, fade - Time.unscaledDeltaTime / FadeSeconds);
            yield return null;
        }
        active = null;
        flow.BeginShoppingAfterPreview();
        Destroy(this);
    }

    private void OnDestroy()
    {
        if (active == this) active = null;
        ClearActors();
        ReleaseCar();
    }

    // ---- Actors ------------------------------------------------------------------------------------------

    private void ShowRivalsStanding()
    {
        for (int i = 0; i < rivals.Length; i++)
            rivals[i].Show(race.At(race.RivalStation[i]), race.Heading(race.RivalStation[i]), false, 0f, true);
    }

    private void ClearActors()
    {
        if (rivals != null) foreach (var rival in rivals) rival?.Clear();
        rivals = System.Array.Empty<NeonStoryMotorist>();
        foreach (var patrol in patrols) patrol.Clear();
        patrols.Clear();
        if (finishGate != null) Destroy(finishGate);
        finishGate = null;
    }

    private void PlaceFinishGate()
    {
        var pose = race.FinishPose;
        finishGate = new GameObject("Vorschau Ziel");
        finishGate.transform.SetPositionAndRotation(pose.position, pose.rotation);
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var material = shader != null ? new Material(shader) { color = new Color(1f, .55f, .2f) } : null;
        Beam(new Vector3(-7f, 2f, 0f), new Vector3(.18f, 4f, .18f), material);
        Beam(new Vector3(7f, 2f, 0f), new Vector3(.18f, 4f, .18f), material);
        Beam(new Vector3(0f, 4f, 0f), new Vector3(14f, .18f, .18f), material);
    }

    private void Beam(Vector3 position, Vector3 scale, Material material)
    {
        var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
        beam.transform.SetParent(finishGate.transform, false);
        beam.transform.localPosition = position;
        beam.transform.localScale = scale;
        beam.GetComponent<Collider>().enabled = false;
        var renderer = beam.GetComponent<Renderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (material != null) renderer.sharedMaterial = material;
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

    private void Guide()
    {
        if (map == null || stage is Stage.Ending or Stage.Leaving) return;
        var target = Objective().Target;
        if (!target.HasValue) return;
        if ((target.Value - guided).sqrMagnitude < 4f && map.MissionWaypoint) return;
        guided = target.Value;
        map.GuideMission(target.Value);
    }

    private void Say(NeonCityStoryData.Line[] said)
    {
        if (said != null) foreach (var line in said) Say(line);
    }

    private void Say(NeonCityStoryData.Line line)
    {
        if (line != null) lines.Enqueue(line);
    }

    private void PlayLines()
    {
        if (Time.time < captionUntil || lines.Count == 0) return;
        caption = lines.Dequeue();
        float voice = caption.id != null ? NeonWorldAmbience.PlayRadioVoice(caption.id) : 0f;
        captionUntil = Time.time + Mathf.Max(3.4f, caption.text.Length / 17f, voice + .25f);
    }

    // ---- Screen ------------------------------------------------------------------------------------------

    private void OnGUI()
    {
        // Unity orders scripts by the depth their OnGUI leaves behind, so it is set in every event and kept:
        // above the loading cover (-30000), the black and its title stay while the lot loads behind it.
        GUI.depth = -31000;
        if (Event.current.type != EventType.Repaint) return;
        var settings = Settings;
        if (settings == null) return;
        if (fade < 1f && stage != Stage.Leaving && Playing)
        {
            if (caption != null && Time.time < captionUntil) NeonCareerCaption.Draw(caption.speaker, caption.text, null);
            DrawBottomBox(settings);
            if (stage is Stage.Title or Stage.Racing) DrawSkipHint(settings.skipHint);
        }
        if (stage == Stage.Title && Time.time < started + TitleSeconds && !NeonPauseMenu.IsPaused)
        {
            float t = Time.time - started;
            float alpha = Mathf.Clamp01(Mathf.Min(t / .6f, (TitleSeconds - t) / .8f));
            DrawCard(settings.title, settings.subtitle, alpha, .55f * alpha);
        }
        if (fade > 0f) DrawCard(settings.endTitle, settings.endSubtitle, Mathf.Clamp01(fade * 1.6f - .6f), fade);
    }

    private void DrawBottomBox(NeonCityStoryData.Preview settings)
    {
        if (stage == Stage.Title)
        {
            if (Time.time < started + TitleSeconds) return;
            DrawBottom(settings.raceTitle, string.Format(NeonCityStoryData.Current.countdownHud, Mathf.Max(1, Mathf.CeilToInt(goAt - Time.time))));
            return;
        }
        if (stage != Stage.Racing) return;
        float driven = Time.time - racingSince;
        int hint = Mathf.FloorToInt(driven / ControlSeconds);
        if (hint < ControlKeys.Length)
        {
            string keys = "";
            foreach (var action in ControlKeys[hint])
                keys += (keys.Length > 0 ? "  /  " : "") + NeonInputBindings.Label(action);
            DrawBottom(settings.controlsTitle, settings.controls[hint] + "  ·  " + keys);
            return;
        }
        float remaining = Mathf.Max(0f, race.FinishStation - playerStation);
        string distance = remaining >= 1000f ? (remaining / 1000f).ToString("F1") + " km" : Mathf.RoundToInt(remaining) + " m";
        DrawBottom(settings.raceTitle, string.Format(settings.raceHud, distance));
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

    // Top right under the driving-aid button: the bottom right belongs to the speedometer.
    private void DrawSkipHint(string text)
    {
        var safe = Screen.safeArea;
        float scale = Mathf.Clamp(safe.height / 900f, .7f, 1f);
        var box = new Rect(safe.xMax - 312f * scale, Screen.height - safe.yMax + 44f * scale, 300f * scale, 24f * scale);
        NeonGarageMenuTheme.Initialize();
        skipStyle ??= new GUIStyle(NeonGarageMenuTheme.Small) { alignment = TextAnchor.MiddleRight };
        NeonGarageMenuTheme.Label(box, text, skipStyle, new Color(1f, 1f, 1f, .72f));
    }

    private void DrawCard(string title, string text, float textAlpha, float blackAlpha)
    {
        NeonGarageMenuTheme.Initialize();
        var screen = new Rect(0f, 0f, Screen.width, Screen.height);
        if (blackAlpha > 0f) NeonGarageMenuTheme.Fill(screen, new Color(0f, 0f, 0f, Mathf.Clamp01(blackAlpha)));
        if (textAlpha <= 0f) return;
        float scale = Mathf.Clamp(Screen.height / 900f, .7f, 1.6f);
        cardTitle ??= new GUIStyle(NeonGarageMenuTheme.Heading) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
        cardText ??= new GUIStyle(NeonGarageMenuTheme.Body) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
        cardTitle.fontSize = Mathf.RoundToInt(54f * scale);
        cardText.fontSize = Mathf.RoundToInt(20f * scale);
        float width = Mathf.Min(Screen.width - 80f, 900f * scale);
        float x = (Screen.width - width) * .5f, y = Screen.height * .42f;
        var color = new Color(1f, 1f, 1f, textAlpha);
        NeonGarageMenuTheme.Label(new Rect(x, y - 44f * scale, width, 76f * scale), title.ToUpperInvariant(), cardTitle, color);
        NeonGarageMenuTheme.Fill(new Rect(Screen.width * .5f - 40f * scale, y + 38f * scale, 80f * scale, 2f * scale),
            new Color(.2f, .85f, 1f, textAlpha));
        NeonGarageMenuTheme.Label(new Rect(x, y + 50f * scale, width, 60f * scale), text, cardText, new Color(.85f, .93f, .96f, textAlpha));
    }

    // ---- Staged patrol -------------------------------------------------------------------------------------

    private sealed class Patrol
    {
        private GameObject root;
        private NeonPoliceLightbar lightbar;
        private AudioSource siren;
        private readonly Transform[] wheels = new Transform[4];
        private readonly Quaternion[] rest = new Quaternion[4];
        private float rideHeight, wheelRadius, roll, flashSeconds, flashPhase;
        internal float Station, Speed;

        internal static Patrol Create(Transform parent, string resource, bool withSiren)
        {
            var spec = Resources.Load<CityTrafficVehicleSpec>(resource);
            if (spec == null || spec.Prefab == null) return null;
            var patrol = new Patrol { root = new GameObject("Vorschau Streife") };
            patrol.root.transform.SetParent(parent, false);
            patrol.rideHeight = NeonPolicePatrol.RideHeight(spec);
            patrol.wheelRadius = Mathf.Max(.1f, spec.WheelRadius);
            var model = Object.Instantiate(spec.Prefab, patrol.root.transform, false);
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var light in model.GetComponentsInChildren<Light>(true)) light.enabled = false;
            foreach (var audio in model.GetComponentsInChildren<AudioSource>(true)) audio.enabled = false;
            for (int i = 0; i < patrol.wheels.Length && spec.WheelPaths != null && i < spec.WheelPaths.Length; i++)
            {
                patrol.wheels[i] = model.transform.Find(spec.WheelPaths[i]);
                if (patrol.wheels[i] != null) patrol.rest[i] = patrol.wheels[i].localRotation;
            }
            foreach (var lamp in spec.Lamps ?? System.Array.Empty<CityTrafficLampBinding>())
            {
                if (lamp.Kind is not (CityTrafficLampKind.Headlight or CityTrafficLampKind.Tail)) continue;
                var renderer = model.transform.Find(lamp.RendererPath)?.GetComponent<Renderer>();
                if (renderer != null && lamp.OnMaterial != null) renderer.sharedMaterial = lamp.OnMaterial;
            }
            patrol.lightbar = model.GetComponent<NeonPoliceLightbar>();
            var book = NeonPolicePursuitData.Current;
            patrol.flashSeconds = book != null ? book.flashSeconds : .2f;
            patrol.flashPhase = Time.time + Random.value;
            var clip = withSiren && book != null && !string.IsNullOrEmpty(book.sirenResource) ? Resources.Load<AudioClip>(book.sirenResource) : null;
            if (clip != null)
            {
                patrol.siren = patrol.root.AddComponent<AudioSource>();
                patrol.siren.clip = clip;
                patrol.siren.loop = true;
                patrol.siren.spatialBlend = 1f;
                patrol.siren.maxDistance = 90f;
                patrol.siren.volume = .3f;
                patrol.siren.Play();
            }
            return patrol;
        }

        internal void Place(Vector3 road, Quaternion heading, float travelled)
        {
            if (root == null) return;
            root.transform.SetPositionAndRotation(road + Vector3.up * rideHeight, heading);
            roll = Mathf.Repeat(roll + travelled * Mathf.Rad2Deg / wheelRadius, 360f);
            for (int i = 0; i < wheels.Length; i++)
                if (wheels[i] != null) wheels[i].localRotation = rest[i] * Quaternion.Euler(roll, 0f, 0f);
            lightbar?.Show(Mathf.FloorToInt((Time.time - flashPhase) / Mathf.Max(.05f, flashSeconds)) & 1);
        }

        internal void Clear()
        {
            if (root != null) Object.Destroy(root);
            root = null;
        }
    }
}
