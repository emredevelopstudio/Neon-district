using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Action = NeonInputBindings.Action;

[DisallowMultipleComponent]
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed partial class NeonDriftZoneController : MonoBehaviour
{
    private enum Mode { Idle, Menu, Practice, Timed, Result }

    private const string OpenWorld = "Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    private const float MenuSpeed = 3f, StrongImpact = 3f;
    // The clear part of the existing asphalt around DriftLine, including its GPS arrival.
    private static readonly Rect ScoringArea = Rect.MinMaxRect(-62f, 41f, 114f, 281f);
    private PrototypeCarController car;
    private Rigidbody body;
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private VehicleTuning tuning;
    private NeonWorldMap map;
    private NeonNightRun nightRun;
    private Mode mode;
    private NeonDriftScore score;
    private Vector3 previousPosition;
    private string runId, notice;
    private NeonDriftPayout result;
    private bool savePending, practiceSelected, previousCursorVisible;
    private CursorLockMode previousCursorLock;
    private int closedFrame = -1;
    private float noticeUntil;

    internal bool MenuOpen => mode == Mode.Menu;
    internal bool BlocksPause => MenuOpen || closedFrame == Time.frameCount;
    internal bool TimedRunActive => mode == Mode.Timed;
    internal bool Running => mode == Mode.Timed || mode == Mode.Practice;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install() => OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != OpenWorld) return;
        var driver = FindFirstObjectByType<PrototypeCarController>();
        if (driver != null && driver.gameObject.scene == scene && !driver.TryGetComponent<NeonDriftZoneController>(out _))
            driver.gameObject.AddComponent<NeonDriftZoneController>();
    }

    internal static bool Contains(Vector3 position)
    {
        Vector3 local = position - NeonDestinations.Drift.Origin;
        return local.y >= NeonDestinations.RoadY - .75f && local.y <= NeonDestinations.RoadY + 3f &&
            ScoringArea.Contains(new Vector2(local.x, local.z));
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        body = GetComponent<Rigidbody>();
    }

    private void RefreshContext()
    {
        if (walker == null) walker = GetComponent<GarageFirstPerson>();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        if (map == null) map = FindFirstObjectByType<NeonWorldMap>();
        if (nightRun == null) nightRun = GetComponent<NeonNightRun>();
    }

    private bool CanDrive => car != null && NeonSaveSystem.LocalGarage != null &&
        (walker == null || (!walker.IsOnFoot && !walker.VehicleMenuOpen)) &&
        (selection == null || (!selection.RaceSelectionActive && !selection.IsInside)) &&
        (tuning == null || !tuning.ShopOpen);

    private bool OverlayOpen => Time.timeScale <= 0f || NeonWorldMap.TransitionActive || NeonWorldLoading.IsLoading ||
        NeonSaveSystem.PositionRestoreActive || NeonPauseMenu.IsPaused || NeonDroneMode.IsActive || PrototypeDrivingHUD.ControlsOpen ||
        (map != null && map.IsOpen) || NeonFirstDrive.HidesObjective || NeonSceneAwakens.HidesObjective ||
        (nightRun != null && nightRun.Speaking);

    private void Update()
    {
        if (body == null || car == null) return;
        bool atKai = Contains(body.position);
        if (!atKai && !Running && mode != Mode.Result)
        {
            if (MenuOpen) CloseMenu();
            return;
        }

        RefreshContext();
        if (OverlayOpen || !CanDrive)
        {
            if (MenuOpen) CloseMenu();
            return;
        }

        bool interact = NeonInputBindings.GetDown(Action.Interact);
        if (MenuOpen)
        {
            if (interact || NeonInputBindings.ReadKey(KeyCode.Escape, true) || car.SpeedKmh >= MenuSpeed) CloseMenu();
            else if (NeonInputBindings.ReadKey(KeyCode.Tab, true)) practiceSelected = !practiceSelected;
            else if (ConfirmPressed()) BeginRun(practiceSelected);
            return;
        }
        if (mode == Mode.Result && savePending)
        {
            if (ConfirmPressed()) SettleRun();
            return;
        }
        if (mode == Mode.Result && Time.unscaledTime >= noticeUntil) mode = Mode.Idle;
        if (!interact || car.SpeedKmh >= MenuSpeed) return;
        if (Running)
        {
            Cancel(mode == Mode.Timed ? "Zeitlauf abgebrochen" : "Training beendet");
            return;
        }
        if (atKai) OpenMenu();
    }

    private static bool ConfirmPressed() => NeonInputBindings.ReadKey(KeyCode.Return, true) || NeonInputBindings.ReadKey(KeyCode.KeypadEnter, true);

    private void OpenMenu()
    {
        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        practiceSelected = false;
        mode = Mode.Menu;
    }

    private void CloseMenu()
    {
        if (!MenuOpen) return;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
        mode = Mode.Idle;
        closedFrame = Time.frameCount;
    }

    private void BeginRun(bool practice)
    {
        if (!MenuOpen || !Contains(body.position) || !CanDrive || car.SpeedKmh >= MenuSpeed) return;
        CloseMenu();
        StartRun(practice, NeonDriftScore.RunSeconds);
    }

    internal bool StartLateShift(int seconds)
    {
        if (Running || mode == Mode.Result && savePending || body == null || !Contains(body.position)) return false;
        RefreshContext();
        if (OverlayOpen || !CanDrive || car.SpeedKmh >= MenuSpeed) return false;
        CloseMenu();
        StartRun(false, seconds);
        return true;
    }

    private void StartRun(bool practice, float seconds)
    {
        score = new NeonDriftScore(seconds);
        runId = practice ? null : Guid.NewGuid().ToString("N");
        savePending = false;
        previousPosition = body.position;
        mode = practice ? Mode.Practice : Mode.Timed;
    }

    private void FixedUpdate()
    {
        if (!Running) return;
        if (NeonSaveSystem.LocalGarage == null)
        {
            Cancel("Driftversuch abgebrochen");
            return;
        }
        Vector3 position = body.position;
        Vector3 travel = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
        float step = Time.fixedUnscaledDeltaTime;
        float maximumMove = Mathf.Max(8f, travel.magnitude * Time.fixedDeltaTime + 4f);
        bool eligible = Contains(position) && CanDrive && !NeonWorldMap.TransitionActive && !NeonSaveSystem.PositionRestoreActive &&
            (position - previousPosition).sqrMagnitude <= maximumMove * maximumMove;
        previousPosition = position;
        Vector3 forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
        float angle = Mathf.Atan2(Vector3.Dot(Vector3.Cross(Vector3.up, forward), travel), Vector3.Dot(forward, travel)) * Mathf.Rad2Deg;
        if (!score.Step(step, angle, car.SpeedKmh, eligible && HasGroundContact(), mode == Mode.Timed, eligible)) return;
        mode = Mode.Result;
        SettleRun();
    }

    private bool HasGroundContact()
    {
        if (car.wheels == null || Vector3.Dot(body.rotation * Vector3.up, Vector3.up) < .65f) return false;
        int contacts = 0;
        foreach (var wheel in car.wheels)
            if (wheel?.collider != null && wheel.collider.isGrounded && ++contacts >= 2) return true;
        return false;
    }

    private void OnCollisionEnter(Collision hit) => CheckImpact(hit);
    private void OnCollisionStay(Collision hit) => CheckImpact(hit);

    private void CheckImpact(Collision hit)
    {
        if (Running && Contains(body.position) && CanDrive && IsStrongImpact(hit.impulse, body.mass)) score.Impact();
    }

    internal static bool IsStrongImpact(Vector3 impulse, float mass)
    {
        float threshold = mass * StrongImpact;
        return Vector3.ProjectOnPlane(impulse, Vector3.up).sqrMagnitude >= threshold * threshold;
    }

    private void SettleRun()
    {
        var save = NeonSaveSystem.Instance;
        savePending = save == null || !save.AwardHarborDrift(runId, score.Total, !score.HadFault, out result);
        if (!savePending) NeonLateShift.Finish("drift", score.Total, true);
        noticeUntil = Time.unscaledTime + 12f;
    }

    private void Cancel(string reason)
    {
        if (mode == Mode.Timed) NeonLateShift.Finish("drift", 0, false);
        mode = Mode.Idle;
        notice = reason;
        noticeUntil = Time.unscaledTime + 5f;
    }

    private void OnDisable()
    {
        if (mode == Mode.Timed || savePending) NeonLateShift.Finish("drift", 0, false);
        CloseMenu();
        mode = Mode.Idle;
    }
}
