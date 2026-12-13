using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Phase = NeonPrologueData.Phase;

[DisallowMultipleComponent]
[DefaultExecutionOrder(-9500)]
internal sealed class NeonPrologue : MonoBehaviour
{
    private static NeonPrologue active;
    private PrototypeCarController car;
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private NeonDestinationDialog dealer;
    private NeonWorldMap map;
    private Rigidbody body;
    private NeonPrologueData.Line caption;
    private float captionUntil, problemUntil;
    private NeonPrologueRace race;
    private NeonStoryMotorist martin;
    private GameObject finishGate, meetingMarker;
    private Material meetingMarkerMaterial;
    private float countdownUntil, nextCommit, nextRacePlan, boardingDeadline;
    private RigidbodyConstraints originalConstraints;
    private bool held, racing, martinBoarding;
    private Vector3 previousRacePosition;
    private int finishPlace;
    private string loanRating;
    internal static string VisibleCaption => NeonCityPreview.Running ? NeonCityPreview.VisibleCaption : active == null ? null :
        Time.time < active.problemUntil ? NeonPrologueData.Current?.tryAgain :
        active.caption != null && Time.time < active.captionUntil ? active.caption.text :
        NeonPrologueData.Stage == Phase.Shopping ? NeonPrologueData.Current?.openDealer :
        ReadyToHandoff ? NeonPrologueData.Current?.handoffObjective : active.loanRating;

    internal static bool ReadyToHandoff => active != null && active.car != null && active.walker != null &&
        (NeonPrologueData.Stage is Phase.Delivery or Phase.Handoff) &&
        !active.walker.IsOnFoot && NeonPrologueData.AtHandoff(active.transform.position, active.car.SpeedKmh);

    internal static IEnumerator StartDrive(PrototypeCarController car, NeonPauseMenu menu, bool resume)
    {
        var book = NeonPrologueData.Current;
        if (car == null || book == null || NeonUsedCarMarket.Lot == null)
        {
            NeonWorldLoading.DismissCover();
            menu.ShowMainMenu(book?.arrivalFailed);
            yield break;
        }
        var flow = car.GetComponent<NeonPrologue>() ?? car.gameObject.AddComponent<NeonPrologue>();
        // Story 2026-12-03: a fresh career first drives the look ahead (NeonCityPreview), then starts at the lot.
        var preview = NeonCityPreview.TakeRequest() && !resume && NeonPrologueData.Stage == Phase.Shopping ? NeonCityPreview.Plan() : null;
        ResumePose(resume, out Vector3 position, out Quaternion rotation);
        if (preview != null)
        {
            var grid = NeonCityPreview.GridPose(preview);
            position = grid.position;
            rotation = grid.rotation;
        }
        NeonWorldLoading.ShowStartupCover();
        NeonWorldLoading.ReleaseStartupHoldForRestore();
        var restore = car.gameObject.AddComponent<NeonSavedPositionRestore>();
        float neighborhoodTimeout = 60f;
#if UNITY_EDITOR
        if (!resume && NeonSaveSystem.IsIsolatedUiTest && UnityEditor.SessionState.GetBool(NeonPrologueData.QaKey, false))
            neighborhoodTimeout = 90f;
#endif
        yield return restore.Restore(position, rotation, neighborhoodTimeout);
        Pose fallback = NeonPrologueData.RestartPose(NeonPrologueData.Stage);
        if (!restore.Succeeded && position != fallback.position)
        {
            restore.RestoreInterpolation();
            position = fallback.position;
            preview = null; // without its grid the look ahead is skipped
            yield return restore.Restore(position, fallback.rotation, neighborhoodTimeout);
        }
        bool safe = restore.Succeeded;
        restore.RestoreInterpolation();
        Destroy(restore);
        if (safe && preview != null && !flow.PreparePreviewActors(NeonCityPreview.Settings.model))
        {
            preview = null;
            position = NeonUsedCarMarket.Lot.Exit.position; // PrepareActors below parks at the lot
        }
        if (!safe || preview == null && !flow.PrepareActors())
        {
            NeonWorldLoading.DismissCover();
            menu.ShowMainMenu(book?.arrivalFailed);
            yield break;
        }
        yield return NeonWorldLoading.Prepare(position, NeonWorldMap.TravelReach);
        if (!NeonWorldLoading.Succeeded)
        {
            menu.ShowMainMenu(NeonWorldLoading.Error);
            yield break;
        }
        NeonSaveSystem.Instance.BeginSession();
        if (preview != null) NeonCityPreview.Begin(flow, preview);
        else flow.EnterPhase(NeonPrologueData.Stage, resume);
    }

    // The look ahead borrows a top car at night; the save still holds the career start at the lot.
    internal bool PreparePreviewActors(string model)
    {
        active = this;
        car = GetComponent<PrototypeCarController>();
        walker = GetComponent<GarageFirstPerson>();
        selection = GetComponent<VillaVehicleSelection>();
        dealer = GetComponent<NeonDestinationDialog>();
        body = GetComponent<Rigidbody>();
        map = FindAnyObjectByType<NeonWorldMap>();
        if (car == null || walker == null || selection == null || dealer == null || body == null ||
            NeonPrologueData.Current == null || !selection.TrySelectPrologueCar(model)) return false;
        NeonVehiclePerformance.Build build;
        try { build = NeonVehiclePerformance.StockBuild(model); }
        catch (System.ArgumentException) { return false; }
        if (!car.RequestPowertrainSetup(build.Motor)) return false;
        loanRating = NeonVehiclePerformance.Evaluate(build).Label;
        walker.SeatForPrologue();
        car.EngineRunning = true;
        var lighting = FindAnyObjectByType<NeonCityLighting>();
        if (lighting != null && !lighting.IsNight) lighting.SetNight(true);
        return true;
    }

    // Behind the black of "Drei Monate vorher": the same start at the lot a career without the look ahead gets.
    internal IEnumerator ReturnToLotAfterPreview()
    {
        var lot = NeonUsedCarMarket.Lot;
        if (lot == null || car == null || body == null) yield break;
        var exit = lot.Exit;
        car.ClearDriverInput();
        NeonWorldLoading.ShowStartupCover();
        NeonWorldLoading.ReleaseStartupHoldForRestore();
        var restore = gameObject.AddComponent<NeonSavedPositionRestore>();
        yield return restore.Restore(exit.position, exit.rotation, 90f);
        restore.RestoreInterpolation();
        Destroy(restore);
        if (!PrepareActors()) Debug.LogWarning("Vorschau: Start beim Haendler nicht vollstaendig vorbereitet");
        yield return NeonWorldLoading.Prepare(exit.position, NeonWorldMap.TravelReach);
        if (!NeonWorldLoading.Succeeded) NeonWorldLoading.DismissCover();
    }

    internal void BeginShoppingAfterPreview() => EnterPhase(Phase.Shopping, false);

    internal static void ResumePose(bool resume, out Vector3 position, out Quaternion rotation)
    {
        bool saved = NeonSaveSystem.TryConsumeVehiclePosition(out position, out rotation);
        var phase = NeonPrologueData.Stage;
        if (!resume || !saved || phase is not (Phase.Approach or Phase.Delivery))
        {
            Pose pose = NeonPrologueData.RestartPose(phase);
            position = pose.position;
            rotation = pose.rotation;
        }
    }

    private bool PrepareActors()
    {
        active = this;
        car = GetComponent<PrototypeCarController>();
        walker = GetComponent<GarageFirstPerson>();
        selection = GetComponent<VillaVehicleSelection>();
        dealer = GetComponent<NeonDestinationDialog>();
        body = GetComponent<Rigidbody>();
        map = FindAnyObjectByType<NeonWorldMap>();
        if (car == null || walker == null || selection == null || dealer == null || body == null ||
            NeonPrologueData.Current == null || !selection.TrySelectPrologueCar(NeonPrologueData.LoanModel)) return false;
        if (NeonPrologueData.Stage != Phase.Shopping)
        {
            if (!car.RequestPowertrainSetup(NeonPrologueData.LoanBuild().Motor)) return false;
            loanRating = NeonVehiclePerformance.Evaluate(NeonPrologueData.LoanBuild()).Label;
            car.EngineRunning = true;
            return true;
        }
        return walker.TryExitAtDestination(true) && ParkLoan() && PlaceShopper();
    }

    internal bool PlaceShopper()
    {
        var lot = NeonUsedCarMarket.Lot;
        var pose = lot.Exit;
        body.position = pose.position;
        body.rotation = pose.rotation;
        transform.SetPositionAndRotation(pose.position, pose.rotation);
        Physics.SyncTransforms();
        caption = null;
        var foot = lot.Foot;
        if (walker.TryTransferFoot(foot.position, foot.rotation)) return true;
        // A parked visitor may occupy the authored landing spot.
        foreach (float side in new[] { 2f, -2f, 4f, -4f })
            if (walker.TryTransferFoot(foot.position + lot.Rotation * Vector3.right * side, foot.rotation)) return true;
        return false;
    }

    internal bool ParkLoan()
    {
        car.EngineRunning = false;
        body.detectCollisions = false;
        body.isKinematic = true;
        selection.HidePrologueCar();
        return true;
    }

    private bool Playing => NeonSaveSystem.SessionRunning && NeonPrologueData.Pending && !NeonWorldLoading.IsLoading &&
        !NeonPauseMenu.IsPaused && !NeonSaveSystem.PositionRestoreActive && !NeonWorldMap.TransitionActive &&
        map?.IsOpen != true && !NeonDroneMode.IsActive && !NeonDealerTestDrive.Running && !NeonCityPreview.Running && Time.timeScale > 0;

    private void Update()
    {
        if (walker == null || !Playing || walker.VehicleMenuOpen || NeonProloguePickup.Showing) return;
        var phase = NeonPrologueData.Stage;
        var book = NeonPrologueData.Current;
        Vector3 target = NeonPrologueData.GuideTarget;
        if (map != null && (!map.FirstDriveWaypoint || map.Waypoint != new Vector2(target.x, target.z))) map.GuideFirstDrive(target);
        bool interact = NeonInputBindings.GetDown(NeonInputBindings.Action.Interact);
        switch (phase)
        {
            case Phase.Approach:
                ReadTutorial(book);
                if (book.race.WithinMeeting(body.position, target, 125f))
                {
                    StageMartin();
                    PlaceMeetingMarker(book.race.meeting);
                }
                TryStartMeeting(interact);
                break;
            case Phase.Meeting:
                StageMartin();
                if (race != null && Time.time >= captionUntil && TryAdvance(Phase.Race))
                    EnterPhase(Phase.Race, false);
                break;
            case Phase.Race:
                if (countdownUntil <= 0f && !BeginCountdown()) break;
                if (!racing && Time.time >= countdownUntil)
                {
                    ReleaseCar();
                    previousRacePosition = body.position;
                    racing = true;
                }
                if ((body.position - target).sqrMagnitude < 170f * 170f) PlaceFinishGate();
                if (finishPlace != 0 && TryAdvance(Phase.Handoff, finishPlace)) EnterPhase(Phase.Handoff, false);
                break;
            case Phase.Shopping:
                if (interact) dealer.TryOpenPrologueDealer();
                break;
            case Phase.Delivery:
            case Phase.Handoff:
                if (ReadyToHandoff && (interact || phase == Phase.Handoff && Time.time >= captionUntil) &&
                    Time.time >= problemUntil) Handoff();
                break;
        }
    }

    private Vector3 MartinPosition(NeonPrologueData.Race settings) =>
        martin?.Person != null && martin.Standing ? martin.Person.position : NeonPrologueRace.MartinAtMeeting(settings, race);

    internal bool TryStartMeeting(bool interact)
    {
        if (NeonPrologueData.Stage != Phase.Approach) return false;
        var settings = NeonPrologueData.Current.race;
        if (!settings.AtMeeting(body.position, car.SpeedKmh, MartinPosition(settings), interact) || !TryAdvance(Phase.Meeting))
            return false;
        EnterPhase(Phase.Meeting, false);
        return true;
    }

    private bool TryAdvance(Phase next, int place = 0)
    {
        if (Time.unscaledTime < nextCommit) return false;
        nextCommit = Time.unscaledTime + .8f;
        if (NeonSaveSystem.Instance?.CommitPrologueAdvance(next, place) == true) return true;
        problemUntil = Time.time + 3f;
        return false;
    }

    private void EnterPhase(Phase phase, bool resume)
    {
        var book = NeonPrologueData.Current;
        map?.GuideFirstDrive(NeonPrologueData.GuideTarget);
        switch (phase)
        {
            case Phase.Approach:
            case Phase.Shopping:
                if (!resume) Say(book.opening);
                break;
            case Phase.Delivery:
                if (!resume) Say(book.delivery);
                break;
            case Phase.Meeting:
                ClearMeetingMarker();
                HoldCar();
                Say(book.meeting);
                break;
            case Phase.Race:
                BeginCountdown();
                break;
            case Phase.Handoff:
                ReleaseCar();
                ClearRace();
                Say(NeonMissionJournal.Current.prologuePlace == 1 ? book.win : book.second);
                break;
        }
    }

    private bool BeginCountdown()
    {
        HoldCar();
        if (!EnsureRace()) return false;
        if (boardingDeadline <= 0f) boardingDeadline = Time.time + 9f;
        if (!martinBoarding)
        {
            StageMartin(facePlayer: false);
            martinBoarding = martin?.Standing == true;
        }
        bool boarded = martinBoarding && martin.BoardDriverSeat();
        if (!boarded && Time.time < boardingDeadline) return false;
        var settings = NeonPrologueData.Current.race;
        var grid = settings.Meeting;
        if (NeonSavedPositionRestore.SafeSurface(car, body, grid.position, grid.rotation)) PlaceTemporaryVehicle(body, grid);
        countdownUntil = Time.time + settings.countdownSeconds;
        return true;
    }

    private bool EnsureRace()
    {
        if (race != null) return true;
        if (Time.unscaledTime < nextRacePlan) return false;
        nextRacePlan = Time.unscaledTime + 1f;
        var settings = NeonPrologueData.Current.race;
        race = map?.PlanPrologueRace(settings);
        if (race == null && NeonEuropeanRoadNetwork.Shared is { } network)
            race = NeonPrologueRace.Plan(settings, new NeonGpsRoute(network));
        return race != null;
    }

    private void StageMartin(bool facePlayer = true)
    {
        if (!EnsureRace()) return;
        var book = NeonPrologueData.Current;
        martin ??= new NeonStoryMotorist(transform.parent, book.meeting.speaker, book.race.rivalModel,
            NeonPrologueRace.MartinOffset);
        martin.Show(race.RivalPosition, race.RivalHeading, true, 0f, false, true);
        if (facePlayer) martin.Attend(body.position);
        if (martin.Car != null && martin.Car.TryGetComponent(out Collider collider)) collider.enabled = false;
    }

    private void FixedUpdate()
    {
        if (!racing || finishPlace != 0 || race == null || !Playing || NeonPrologueData.Stage != Phase.Race) return;
        var settings = NeonPrologueData.Current.race;
        var position = body.position;
        if (NeonPrologueRace.CrossesFinish(settings, previousRacePosition, position))
            finishPlace = race.FinishPlace;
        previousRacePosition = position;
        float speed = race.AdvanceRival(Time.fixedDeltaTime, !race.RivalFinished &&
            martin?.Blocked(race.RivalPosition, race.RivalHeading, 10f) == true);
        martin?.Show(race.RivalPosition, race.RivalHeading, false, speed, speed < 1f);
    }

    private void HoldCar()
    {
        if (held) return;
        car.ClearDriverInput();
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        originalConstraints = body.constraints;
        body.constraints = RigidbodyConstraints.FreezeAll;
        held = true;
    }

    private void ReleaseCar()
    {
        if (!held) return;
        if (body != null) body.constraints = originalConstraints;
        held = false;
    }

    private static void ReadTutorial(NeonPrologueData.Book book)
    {
        var journal = NeonMissionJournal.Current;
        int completed = journal.prologueTutorial;
        int index = NeonPrologueData.TutorialIndex(book, completed);
        if (index == book.tutorial.Length) return;
        var step = book.tutorial[index];
        foreach (var action in step.Bindings)
            if (NeonInputBindings.GetDown(action)) completed = NeonPrologueData.RecordTutorialKey(step, completed, action);
        if (completed == journal.prologueTutorial) return;
        journal.prologueTutorial = completed;
        NeonSaveSystem.RequestAutosave();
    }

    private void PlaceFinishGate()
    {
        if (finishGate != null) return;
        var settings = NeonPrologueData.Current.race;
        finishGate = new GameObject("Prologue finish gate");
        finishGate.transform.SetPositionAndRotation(settings.finish, Quaternion.Euler(0, settings.finishYaw, 0));
        AddFinishBeam(new Vector3(-settings.finishHalfWidth, 1.8f, 0), new Vector3(.14f, 3.6f, .14f));
        AddFinishBeam(new Vector3(settings.finishHalfWidth, 1.8f, 0), new Vector3(.14f, 3.6f, .14f));
        AddFinishBeam(new Vector3(0, 3.6f, 0), new Vector3(settings.finishHalfWidth * 2f, .15f, .15f));
    }

    private void PlaceMeetingMarker(Vector3 road)
    {
        if (meetingMarker != null) return;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;
        meetingMarkerMaterial = new Material(shader) { color = new Color(.15f, 1f, .82f) };
        meetingMarkerMaterial.SetFloat("_Cull", 0f);
        meetingMarker = new GameObject("Prologue meeting stop ring");
        meetingMarker.transform.position = road + Vector3.up * .065f;
        var ring = meetingMarker.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.alignment = LineAlignment.TransformZ;
        ring.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        ring.widthMultiplier = .18f;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        ring.sharedMaterial = meetingMarkerMaterial;
        ring.positionCount = 40;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = 2f * Mathf.PI * i / ring.positionCount;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 2.4f);
        }
    }

    private void ClearMeetingMarker()
    {
        if (meetingMarker != null) Destroy(meetingMarker);
        if (meetingMarkerMaterial != null) Destroy(meetingMarkerMaterial);
        meetingMarker = null;
        meetingMarkerMaterial = null;
    }

    private void AddFinishBeam(Vector3 position, Vector3 scale)
    {
        var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
        beam.transform.SetParent(finishGate.transform, false);
        beam.transform.localPosition = position;
        beam.transform.localScale = scale;
        beam.GetComponent<Collider>().enabled = false;
        var renderer = beam.GetComponent<Renderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var trial = GetComponent<PrototypeTimeTrial>();
        if (trial != null && trial.gateMaterial != null) renderer.sharedMaterial = trial.gateMaterial;
    }

    private void ClearRace()
    {
        martin?.Clear();
        martin = null;
        race = null;
        martinBoarding = false;
        boardingDeadline = 0f;
        countdownUntil = 0f;
        racing = false;
        finishPlace = 0;
        if (finishGate != null) Destroy(finishGate);
        finishGate = null;
    }

    private void Handoff()
    {
        var rotation = Quaternion.Euler(0f, NeonPrologueData.WestYaw, 0f);
        if (!NeonSavedPositionRestore.SafeSurface(car, body, NeonPrologueData.WestSpawn, rotation))
        { problemUntil = Time.time + 4f; return; }
        MoveCar(NeonPrologueData.WestSpawn, rotation);
        if (!walker.TryExitAtDestination()) { problemUntil = Time.time + 4f; return; }
        if (!NeonSaveSystem.Instance.CommitPrologueHandoff())
        {
            walker.SeatForPrologue();
            problemUntil = Time.time + 4f;
            return;
        }
        ParkLoan();
        Say(NeonPrologueData.Current.handoff);
        gameObject.AddComponent<NeonProloguePickup>().Begin(this, walker);
    }

    internal void DeliverPurchasedCar(string model)
    {
        dealer.Close();
        if (!selection.TrySelectPrologueCar(model))
        {
            NeonStartMenu.ContinueAfterReload = NeonSaveSystem.Instance.TryLoad(out _);
            if (!NeonStartMenu.ContinueAfterReload) return;
            NeonWorldLoading.ShowStartupCover();
            SceneManager.LoadSceneAsync(gameObject.scene.buildIndex);
            return;
        }
        body.isKinematic = false;
        body.detectCollisions = true;
        var exit = NeonUsedCarMarket.Lot.Exit;
        MoveCar(exit.position, exit.rotation);
        walker.SeatForPrologue();
        car.EngineRunning = true;
        BeginGarageDrive(car, map, true);
        enabled = false;
        Destroy(this);
    }

    internal static void BeginGarageDrive(PrototypeCarController car, NeonWorldMap map, bool announce)
    {
        if (car == null || !NeonPrologueData.ChosenStarter || !NeonMissionJournal.Current.introPending) return;
        var firstDrive = car.GetComponent<NeonFirstDrive>() ?? car.gameObject.AddComponent<NeonFirstDrive>();
        firstDrive.Begin(map, FindAnyObjectByType<PrototypeFollowCamera>(), announce);
    }

#if UNITY_EDITOR
    private static bool CanStageQa => active != null && active.Playing && NeonSaveSystem.IsIsolatedUiTest &&
        UnityEditor.SessionState.GetBool(NeonPrologueData.QaKey, false);

    internal static bool CanStageQaMeeting => CanStageQa && NeonPrologueData.Stage == Phase.Approach;
    internal static bool CanStageQaHandoff => CanStageQa &&
        (NeonPrologueData.Stage == Phase.Delivery || NeonPrologueData.Stage == Phase.Race && active.racing);

    internal static void StageQaMeeting()
    {
        if (CanStageQaMeeting) active.StartCoroutine(active.StageQaPose(NeonPrologueData.Current.race.Meeting));
    }

    internal static void StageQaHandoff()
    {
        if (!CanStageQaHandoff) return;
        var pose = NeonPrologueData.RestartPose(Phase.Handoff);
        if (NeonPrologueData.Stage == Phase.Race)
        {
            var settings = NeonPrologueData.Current.race;
            var rotation = Quaternion.Euler(0, settings.finishYaw, 0);
            pose = new Pose(settings.finish - rotation * Vector3.forward * 12f + Vector3.up * .8f, rotation);
        }
        active.StartCoroutine(active.StageQaPose(pose));
    }

    private IEnumerator StageQaPose(Pose pose)
    {
        NeonWorldLoading.ShowStartupCover();
        NeonWorldLoading.ReleaseStartupHoldForRestore();
        var restore = gameObject.AddComponent<NeonSavedPositionRestore>();
        yield return restore.Restore(pose.position, pose.rotation, 90f);
        bool safe = restore.Succeeded;
        restore.RestoreInterpolation();
        Destroy(restore);
        if (safe)
        {
            previousRacePosition = pose.position;
            yield return NeonWorldLoading.Prepare(pose.position, NeonWorldMap.TravelReach);
        }
        else NeonWorldLoading.DismissCover();
        if (!safe || !NeonWorldLoading.Succeeded) Debug.LogWarning("Prologue QA could not stage the car at the requested checkpoint.");
    }
#endif

    private void MoveCar(Vector3 position, Quaternion rotation) => PlaceTemporaryVehicle(body, new Pose(position, rotation));

    internal static void PlaceTemporaryVehicle(Rigidbody body, Pose pose)
    {
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = pose.position;
        body.rotation = pose.rotation;
        body.transform.SetPositionAndRotation(pose.position, pose.rotation);
        Physics.SyncTransforms();
    }

    private void Say(NeonPrologueData.Line line)
    {
        caption = line;
        captionUntil = Time.time + Mathf.Max(5f, line.text.Length / 19f, NeonWorldAmbience.PlayRadioVoice(line.id) + .25f);
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || walker == null || !Playing || walker.VehicleMenuOpen || NeonProloguePickup.Showing) return;
        var book = NeonPrologueData.Current;
        if (Time.time < problemUntil) NeonCareerCaption.Draw(book.title, book.tryAgain, null);
        else if (caption != null && Time.time < captionUntil) NeonCareerCaption.Draw(caption.speaker, caption.text, null);
        else if (NeonPrologueData.Stage == Phase.Shopping && walker.PlayerTransform != null && NeonPrologueData.AtMarket(walker.PlayerTransform.position))
            NeonCareerCaption.Draw(book.title, book.openDealer, NeonInputBindings.Label(NeonInputBindings.Action.Interact));
        else if (NeonPrologueData.Stage != Phase.Shopping)
            NeonCareerCaption.Draw(book.loanLabel, ReadyToHandoff ? book.handoffObjective : loanRating,
                ReadyToHandoff ? NeonInputBindings.Label(NeonInputBindings.Action.Interact) : null);
        if (!NeonCareerHud.For(car, map).Visible) return;
        if (NeonPrologueData.Stage == Phase.Approach)
        {
            if (book.race.WithinMeeting(body.position, MartinPosition(book.race), book.race.meetingInteractRadius))
                DrawBottom(book.meetingObjective, string.Format(book.meetingPrompt, NeonInputBindings.Label(NeonInputBindings.Action.Interact)));
            else DrawTutorial(book);
        }
        else if (NeonPrologueData.Stage == Phase.Race && race != null) DrawRace(book);
    }

    private static void DrawTutorial(NeonPrologueData.Book book)
    {
        int completed = NeonMissionJournal.Current.prologueTutorial;
        int index = NeonPrologueData.TutorialIndex(book, completed);
        if (index == book.tutorial.Length) return;
        var step = book.tutorial[index];
        string keys = "";
        foreach (var action in step.Bindings)
        {
            if (keys.Length > 0) keys += "  /  ";
            keys += NeonInputBindings.Label(action);
            if (NeonPrologueData.RecordTutorialKey(step, completed, action) == completed) keys += " ✓";
        }
        DrawBottom(string.Format(book.tutorialLabel, index + 1, book.tutorial.Length), step.text + "  ·  " + keys);
    }

    private void DrawRace(NeonPrologueData.Book book)
    {
        float station = race.Station(body.position);
        float remaining = Mathf.Max(0f, race.Length - station);
        string distance = remaining >= 1000f ? (remaining / 1000f).ToString("F1") + " km" : Mathf.RoundToInt(remaining) + " m";
        string detail = racing ? string.Format(book.raceHud, station >= race.RivalStation ? 1 : 2, distance) :
            countdownUntil > 0f ? string.Format(book.countdownHud, Mathf.Max(1, Mathf.CeilToInt(countdownUntil - Time.time))) : book.boardingHud;
        DrawBottom(book.raceObjective, detail);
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

    private void OnDestroy()
    {
        ReleaseCar();
        ClearMeetingMarker();
        ClearRace();
        if (active == this) active = null;
    }
}
