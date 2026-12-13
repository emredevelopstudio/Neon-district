using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
internal sealed class NeonDealerTestDrive : MonoBehaviour
{
    internal const float Duration = 120f;
    internal static NeonDealerTestDrive Active { get; private set; }
    internal static bool Running => Active != null;
    internal NeonUsedCarMarket.Offer Offer { get; private set; }
    internal Pose OwnCheckpoint { get; private set; }
    private float remaining;
    private bool returning;
    private VillaVehicleSelection selection;
    private PrototypeCarController car;
    private GarageFirstPerson walker;
    private NeonWorldMap map;
    private Rigidbody body;

    internal static Pose Departure => NeonUsedCarMarket.Lot.Exit;

    internal bool TryStart(NeonUsedCarMarket.Offer offer, out string message)
    {
        message = "Die Probefahrt ist gerade nicht verfügbar.";
        car = GetComponent<PrototypeCarController>();
        walker = GetComponent<GarageFirstPerson>();
        body = GetComponent<Rigidbody>();
        selection = GetComponent<VillaVehicleSelection>();
        map = FindAnyObjectByType<NeonWorldMap>();
        var save = NeonSaveSystem.Instance;
        var starter = NeonPrologueData.Stage == NeonPrologueData.Phase.Shopping ? GetComponent<NeonPrologue>() : null;
        bool eligible = starter != null ? NeonSaveSystem.SessionGarage != null && NeonCustomerDeliveryController.CanStartLoan(car) :
            NeonCustomerDeliveryController.CanStart(car);
        if (walker?.IsOnFoot == true && !NeonUsedCarLot.InsideHall(walker.PlayerTransform.position))
        {
            message = "Geh für die Probefahrt in die Verkaufshalle.";
            return false;
        }
        if (Running || offer == null || NeonUsedCarMarket.Find(offer.Id, offer.model) != offer ||
            !eligible || walker?.IsOnFoot != true || body == null || save == null || map == null)
            return false;
        var departure = Departure;
        if (!NeonSavedPositionRestore.SafeSurface(car, body, departure.position, departure.rotation) ||
            (starter == null && !save.TryPrepareCustomerDeliveryCheckpoint(departure, out _))) return false;
        return Begin(offer, departure, save, out message);
    }

    private bool Begin(NeonUsedCarMarket.Offer offer, Pose departure, NeonSaveSystem save, out string message)
    {
        message = "Die Probefahrt ist gerade nicht verfügbar.";
        if (!selection.BeginCustomerLoan(offer.model)) return false;
        OwnCheckpoint = departure;
        Offer = offer;
        remaining = Duration;
        Active = this;
        if (!save.TrySave(out _))
        {
            ReturnForLoad();
            if (NeonPrologueData.Pending) GetComponent<NeonPrologue>()?.ParkLoan();
            message = "Der Ausgangspunkt der Probefahrt konnte nicht gespeichert werden.";
            return false;
        }

        GetComponent<NeonDestinationDialog>()?.Close();
        walker?.SeatForPrologue();
        body.isKinematic = false;
        body.detectCollisions = true;
        NeonPrologue.PlaceTemporaryVehicle(body, departure);
        car.EngineRunning = true;
        var setup = new PowertrainSetup(offer.model, 0) { UsedConditionPermille = offer.conditionPermille };
        car.RequestPowertrainSetup(setup);
        GetComponent<NeonVehicleOdometer>()?.ResetTracking();
        message = null;
        return true;
    }

    internal static float Advance(float seconds, float elapsed, bool paused) =>
        paused ? seconds : Mathf.Max(0f, seconds - Mathf.Max(0f, elapsed));

    private void Update()
    {
        if (Active != this || returning) return;
        bool covered = NeonPauseMenu.IsPaused || map?.IsOpen == true || NeonWorldLoading.IsLoading ||
            NeonWorldMap.TransitionActive || NeonSaveSystem.PositionRestoreActive;
        remaining = Advance(remaining, Time.unscaledDeltaTime, covered);
        if (!covered && (remaining <= 0f || Input.GetKeyDown(KeyCode.Backspace))) Abort();
    }

    internal NeonMissionJournal.Objective Objective() => new("Probefahrt · " + VillaVehicleSelection.DisplayName(Offer.model),
        $"{Mathf.CeilToInt(remaining) / 60}:{Mathf.CeilToInt(remaining) % 60:00} verbleibend · Rücktaste zum Beenden");

    internal void Abort()
    {
        if (Active != this || returning) return;
        var departure = Departure;
        if ((body.position - departure.position).sqrMagnitude < 40f * 40f &&
            NeonSavedPositionRestore.SafeSurface(car, body, departure.position, departure.rotation))
        {
            FinishAt(departure);
            return;
        }
        StartCoroutine(ReturnToDealer());
    }

    private IEnumerator ReturnToDealer()
    {
        returning = true;
        var departure = Departure;
        var arrival = departure;
        var restore = gameObject.AddComponent<NeonSavedPositionRestore>();
        yield return restore.Restore(departure.position, departure.rotation);
        bool ready = restore.Succeeded;
        restore.RestoreInterpolation();
        Destroy(restore);
        if (!ready)
        {
            arrival = OwnCheckpoint;
            restore = gameObject.AddComponent<NeonSavedPositionRestore>();
            yield return restore.Restore(arrival.position, arrival.rotation);
            ready = restore.Succeeded;
            restore.RestoreInterpolation();
            Destroy(restore);
        }
        returning = false;
        if (!ready || !FinishAt(arrival))
        {
            // An unavailable environment must never retire the stored own-car checkpoint.
            Debug.LogWarning("Probefahrt: " + NeonUsedCarMarket.Lot.name + " konnte nicht sicher erreicht werden.");
            remaining = 1f;
            yield break;
        }
    }

    private bool FinishAt(Pose arrival)
    {
        var offer = Offer;
        var starter = NeonPrologueData.Stage == NeonPrologueData.Phase.Shopping ? GetComponent<NeonPrologue>() : null;
        if (starter != null)
        {
            NeonPrologue.PlaceTemporaryVehicle(body, arrival);
            if (walker?.IsOnFoot != true && walker?.TryExitAtDestination() != true) return false;
        }
        if (!ReturnForLoad())
        {
            if (starter != null) walker?.SeatForPrologue();
            return false;
        }
        if (starter != null) starter.ParkLoan();
        else
        {
            NeonPrologue.PlaceTemporaryVehicle(body, arrival);
            if (walker?.TryExitAtDestination() != true) return true;
        }
        if (NeonUsedCarLot.Active?.ReturnToDisplay(walker, offer) == true)
            GetComponent<NeonDestinationDialog>()?.ReopenUsed(offer);
        return true;
    }

    internal bool ReturnForLoad()
    {
        if (returning || Active != this || !selection.EndCustomerLoan()) return false;
        Active = null;
        Offer = null;
        GetComponent<NeonVehicleOdometer>()?.ResetTracking();
        return true;
    }

    private void OnDestroy()
    {
        if (Active == this) Active = null;
    }
}
