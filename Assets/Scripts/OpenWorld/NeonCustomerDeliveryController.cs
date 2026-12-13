using System.Collections;
using UnityEngine;
using Job = NeonCustomerDeliveryData.Job;

[DisallowMultipleComponent]
internal sealed class NeonCustomerDeliveryController : MonoBehaviour
{
    internal static NeonCustomerDeliveryController Active { get; private set; }
    internal static bool Running => Active != null;
    internal static bool LoanRunning => Running || NeonDealerTestDrive.Running;
    internal Job Order { get; private set; }
    internal int Condition { get; private set; }
    internal Pose OwnCheckpoint { get; private set; }
    internal NeonWorldMap.DeliveryWaypoint OwnWaypoint { get; private set; }
    internal bool Returning { get; private set; }
    private PrototypeCarController car;
    private VillaVehicleSelection selection;
    private GarageFirstPerson walker;
    private Rigidbody body;
    private NeonWorldMap map;
    private float nextDamage;
    private bool paid;
    private int credits;
    private string notice;
    private float noticeUntil;
    internal string VisibleNotice => Time.unscaledTime < noticeUntil ? notice : null;
    private NeonCustomerDeliveryData.Labels Ui => NeonCustomerDeliveryData.Current.ui;

    internal static bool CanStart(PrototypeCarController car) =>
        NeonSaveSystem.LocalGarage != null && CanStartLoan(car);

    internal static bool CanStartLoan(PrototypeCarController car) =>
        car != null && !NeonSaveSystem.IsDiagnosticRun && !NeonProloguePickup.Showing &&
        NeonVillaPresence.Active == null && !LoanRunning && !NeonPauseMenu.IsPaused && !NeonWorldLoading.IsLoading &&
        !NeonWorldMap.TransitionActive && !NeonSaveSystem.PositionRestoreActive && !NeonDroneMode.IsActive &&
        !NeonFirstDrive.HidesObjective && !NeonSceneAwakens.HidesObjective && NeonLateShift.CurrentTransmission == null &&
        !NeonLateShift.IsRunning && !NeonThursdayRuns.IsRunning &&
        car.GetComponent<NeonSceneAwakens>()?.Tracking != true &&
        car.GetComponent<NeonNightRun>()?.Tracking != true && car.GetComponent<NeonNightRun>()?.Speaking != true &&
        car.GetComponent<VillaGarageTransition>()?.IsEntrySequencePlaying != true &&
        car.GetComponent<NeonCitySprintController>()?.IsActive != true &&
        car.GetComponent<NeonDriftZoneController>()?.Running != true &&
        !(car.GetComponent<PrototypeTimeTrial>() is PrototypeTimeTrial trial && trial.IsModeActive && !trial.IsFinished) &&
        car.GetComponent<VillaVehicleSelection>() is VillaVehicleSelection selection &&
        !selection.IsInside && !selection.RaceSelectionActive &&
        car.GetComponent<VehicleTuning>()?.ShopOpen != true;

    internal bool StartOrder(Job order, out string message)
    {
        var book = NeonCustomerDeliveryData.Current;
        message = book?.ui.blocked;
        var driver = GetComponent<PrototypeCarController>();
        if (book == null || System.Array.IndexOf(book.jobs, order) < 0 || !CanStart(driver)) return false;
        var driverWalker = GetComponent<GarageFirstPerson>();
        var currentMap = FindAnyObjectByType<NeonWorldMap>();
        var currentBody = GetComponent<Rigidbody>();
        var save = NeonSaveSystem.Instance;
        var departure = book.Departure;
        message = Ui.unavailable;
        if (driverWalker == null || !driverWalker.IsOnFoot || currentMap == null || currentBody == null || save == null ||
            !NeonSavedPositionRestore.SafeSurface(driver, currentBody, departure.position, departure.rotation) ||
            !save.TryPrepareCustomerDeliveryCheckpoint(departure, out Pose checkpoint)) return false;
        return Begin(order, driver, driverWalker, currentMap, currentBody, checkpoint, out message);
    }

    private bool Begin(Job order, PrototypeCarController driver, GarageFirstPerson driverWalker, NeonWorldMap currentMap,
        Rigidbody currentBody, Pose checkpoint, out string message)
    {
        car = driver; walker = driverWalker; map = currentMap; body = currentBody;
        selection = car.GetComponent<VillaVehicleSelection>();
        message = Ui.unavailable;
        if (!selection.BeginCustomerLoan(order.model)) return false;
        OwnCheckpoint = checkpoint;
        OwnWaypoint = map != null ? map.CaptureDeliveryWaypoint() : default;
        Order = order;
        Condition = 100;
        paid = false;
        notice = null;
        nextDamage = 0f;
        Active = this;
        if (!NeonSaveSystem.Instance.TrySave(out _))
        {
            EndLoan(null, null);
            message = Ui.saveFailed;
            return false;
        }
        GetComponent<NeonDestinationDialog>()?.Close();
        NeonPrologue.PlaceTemporaryVehicle(body, NeonCustomerDeliveryData.Current.Departure);
        walker?.SeatForPrologue();
        body.isKinematic = false;
        body.detectCollisions = true;
        car.EngineRunning = true;
        car.RequestPowertrainSetup(new PowertrainSetup(order.model, 0));
        EnsureGuidance();
        message = null;
        return true;
    }

    internal NeonMissionJournal.Objective Objective()
    {
        string title = string.Format(Ui.loan, VillaVehicleSelection.DisplayName(Order.model));
        string line = ReadyToHandoff ? string.Format(Ui.handoff, Order.destination,
            NeonInputBindings.Label(NeonInputBindings.Action.Interact), Condition) : string.Format(Ui.goal, Order.destination, Condition);
        return new NeonMissionJournal.Objective(title, line, Order.target);
    }

    private bool ReadyToHandoff => body != null && Order.AtTarget(body.position, car.SpeedKmh);
    private Pose CurrentPose => new Pose(body.position, Quaternion.Euler(0f, body.rotation.eulerAngles.y, 0f));

    internal bool CanSettle(Pose pose) => Active == this && !Returning && !paid && selection.CustomerLoanActive &&
        ReadyToHandoff && pose.position == body.position && pose.rotation == CurrentPose.rotation;

    private void Update()
    {
        if (Active != this || Returning || NeonPauseMenu.IsPaused || NeonWorldLoading.IsLoading ||
            NeonWorldMap.TransitionActive || NeonSaveSystem.PositionRestoreActive || map?.IsOpen == true) return;
        EnsureGuidance();
        if (!ReadyToHandoff || !NeonInputBindings.GetDown(NeonInputBindings.Action.Interact)) return;
        var pose = CurrentPose;
        if (!NeonSavedPositionRestore.SafeSurface(car, body, pose.position, pose.rotation))
        { Show(Ui.unavailable); return; }
        if (!TrySettle(pose)) Show(paid ? Ui.restoreFailed : Ui.saveFailed);
    }

    private void EnsureGuidance()
    {
        if (map == null) return;
        var target = new Vector2(Order.target.x, Order.target.z);
        if (!map.HasWaypoint || !map.MissionWaypoint || map.Waypoint != target) map.GuideMission(Order.target);
    }

    private bool TrySettle(Pose pose)
    {
        if (!paid)
        {
            if (!NeonSaveSystem.Instance.AwardCustomerDelivery(this, pose, out credits)) return false;
            paid = true;
        }
        return EndLoan(pose, string.Format(Ui.paid, credits));
    }

    internal void Abort()
    {
        if (Active != this || Returning) return;
        var pose = CurrentPose;
        string result = paid ? string.Format(Ui.paid, credits) : Ui.cancelled;
        if (NeonSavedPositionRestore.SafeSurface(car, body, pose.position, pose.rotation))
        {
            if (!EndLoan(pose, result)) Show(Ui.restoreFailed);
        }
        else StartCoroutine(ReturnToCheckpoint(result));
    }

    private IEnumerator ReturnToCheckpoint(string result)
    {
        Returning = true;
        var restore = gameObject.AddComponent<NeonSavedPositionRestore>();
        yield return restore.Restore(OwnCheckpoint.position, OwnCheckpoint.rotation);
        bool safe = restore.Succeeded;
        restore.RestoreInterpolation();
        Destroy(restore);
        Returning = false;
        if (!safe || !EndLoan(OwnCheckpoint, result)) Show(Ui.restoreFailed);
    }

    internal bool ReturnForLoad() => !Returning && EndLoan(null, null);

    private bool EndLoan(Pose? pose, string result)
    {
        if (!selection.EndCustomerLoan()) return false;
        if (pose.HasValue) NeonPrologue.PlaceTemporaryVehicle(body, pose.Value);
        Active = null;
        Order = null;
        map?.RestoreDeliveryWaypoint(OwnWaypoint);
        GetComponent<NeonVehicleOdometer>()?.ResetTracking();
        if (result != null) Show(result);
        return true;
    }

    private void OnCollisionEnter(Collision hit) => Damage(hit);
    private void OnCollisionStay(Collision hit) => Damage(hit);

    private void Damage(Collision hit)
    {
        if (Active != this || Returning || paid || Time.time < nextDamage || body == null) return;
        int loss = ConditionLoss(hit.impulse, body.mass);
        if (loss == 0) return;
        Condition = Mathf.Max(0, Condition - loss);
        nextDamage = Time.time + .35f;
    }

    internal static int ConditionLoss(Vector3 impulse, float mass)
    {
        if (!(mass > 0f)) return 0;
        float speedChange = Vector3.ProjectOnPlane(impulse, Vector3.up).magnitude / mass;
        return speedChange < 1.75f ? 0 : Mathf.Clamp(Mathf.CeilToInt(2f + (speedChange - 1.75f) * 5f), 2, 35);
    }

    private void Show(string text) { notice = text; noticeUntil = Time.unscaledTime + 4f; }

    private void OnGUI()
    {
        if (Event.current.type == EventType.Repaint && VisibleNotice is string text &&
            NeonCareerHud.For(car, map).Visible) NeonCareerCaption.Draw(Ui.title, text, null);
    }

    private void OnDestroy() { if (Active == this) Active = null; }
}
