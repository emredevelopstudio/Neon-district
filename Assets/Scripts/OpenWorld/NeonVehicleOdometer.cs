#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// The garage swaps visual models on one chassis, so mileage belongs to an ID,
// never to a model instance or wheel rotation (which also spins on the lift).
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody), typeof(PrototypeCarController))]
public sealed class NeonVehicleOdometer : MonoBehaviour
{
    public const string KeyPrefix = "NeonDistrict.VehicleOdometer.Metres.v1.";
    private readonly Dictionary<string, double> metres = new Dictionary<string, double>();
    private Rigidbody body;
    private PrototypeCarController car;
    private VillaVehicleSelection selection;
    private GarageFirstPerson walker;
    private GarageWorkshopInteractions workshop;
    private NeonCityHeatSystem nightHeat;
    private Vector3 previousPosition;
    private float previousSpeed;
    private bool sampled;
    private float nextFlush;

    public string VehicleId
    {
        get
        {
            if (selection == null) selection = GetComponent<VillaVehicleSelection>();
            return selection != null ? selection.ActiveVehicleId : "bmw";
        }
    }
    public double TotalKilometres => MetresFor(VehicleId) / 1000d;
    public string DisplayText => FormatKilometres(TotalKilometres);
    public static string FormatKilometres(double kilometres) =>
        (Math.Floor(Math.Max(0d, kilometres) * 10d) / 10d).ToString("000000.0", CultureInfo.GetCultureInfo("de-DE")) + " km";

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        car = GetComponent<PrototypeCarController>();
        nextFlush = Time.unscaledTime + 5f;
    }

    public double KilometresFor(string id) => MetresFor(id) / 1000d;
    private double MetresFor(string id)
    {
        if (string.IsNullOrEmpty(id)) return 0d;
        if (!metres.TryGetValue(id, out double value))
        {
            value = Math.Max(0, PlayerPrefs.GetInt(KeyPrefix + id, 0));
            metres.Add(id, value);
        }
        return value;
    }

    private void FixedUpdate()
    {
        if (body == null || car == null) return;
        if (walker == null) walker = GetComponent<GarageFirstPerson>();
        if (workshop == null) workshop = GetComponent<GarageWorkshopInteractions>();
        bool driving = !NeonPrologueData.Pending && !NeonCustomerDeliveryController.LoanRunning && NeonVillaPresence.Active == null && car.enabled && !body.isKinematic && !body.IsSleeping() &&
            !NeonPauseMenu.IsPaused && !NeonWorldLoading.IsLoading &&
            !NeonWorldMap.TransitionActive && !NeonSaveSystem.PositionRestoreActive &&
            (walker == null || !walker.IsOnFoot) && (workshop == null || !workshop.LiftRaised);
        bool grounded = false;
        if (car.wheels != null) foreach (var wheel in car.wheels)
            if (wheel?.collider != null && wheel.collider.GetGroundHit(out _)) { grounded = true; break; }
        Sample(body.position, car.SpeedKmh / 3.6f, Time.fixedDeltaTime, driving && grounded);
    }

    // Sample real displacement, with a velocity envelope rejecting resets and
    // teleports. Ground-plane distance excludes suspension bobbing at rest.
    internal void Sample(Vector3 position, float speed, float seconds, bool driving)
    {
        if (sampled && driving && seconds > 0f)
        {
            Vector3 delta = position - previousPosition;
            delta.y = 0f;
            float distance = delta.magnitude;
            float maximum = Mathf.Min(200f, Mathf.Max(previousSpeed, speed) + 5f) * seconds;
            if (speed > .1f && float.IsFinite(distance) && distance <= maximum)
            {
                string id = VehicleId;
                metres[id] = Math.Min(int.MaxValue, MetresFor(id) + distance);
                if (selection == null || !selection.RaceSelectionActive)
                {
                    NeonSaveSystem.LocalGarage?.RecordDrivenMetres(distance);
                    if (nightHeat == null) TryGetComponent(out nightHeat);
                    nightHeat?.AddCityDistance(distance);
                }
            }
        }
        previousPosition = position;
        previousSpeed = speed;
        sampled = driving;
    }

    public void ResetTracking() { sampled = false; }
    public void ReloadReadings()
    {
        // Loading a checkpoint must never rewind a vehicle's lifetime mileage,
        // including the sub-metre portion still held by the live chassis.
        foreach (string id in new List<string>(metres.Keys))
            metres[id] = Math.Max(metres[id], Math.Max(0, PlayerPrefs.GetInt(KeyPrefix + id, 0)));
        ResetTracking();
    }

    public static void FlushAll()
    {
        foreach (var odometer in FindObjectsByType<NeonVehicleOdometer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            odometer.Flush();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextFlush) return;
        nextFlush = Time.unscaledTime + 5f;
        Flush();
    }

    // Flush before a snapshot, vehicle switch, scene change, pause or exit.
    // Editor checks use the project's existing in-memory preference isolation.
    public void Flush()
    {
        if (!Application.isEditor && NeonSaveSystem.IsDiagnosticRun) return;
        bool changed = false;
        foreach (string id in new List<string>(metres.Keys))
        {
            string key = KeyPrefix + id;
            int stored = Math.Max(0, PlayerPrefs.GetInt(key, 0));
            metres[id] = Math.Max(metres[id], stored);
            int value = (int)Math.Floor(metres[id]);
            if (value <= stored) continue;
            PlayerPrefs.SetInt(key, value);
            changed = true;
        }
        if (changed) PlayerPrefs.Save();
    }

    private void OnApplicationPause(bool paused) { if (paused) { Flush(); ResetTracking(); } }
    private void OnApplicationFocus(bool focused) { if (!focused) { Flush(); ResetTracking(); } }
    private void OnApplicationQuit() { Flush(); }
    private void OnDisable() { Flush(); ResetTracking(); }
}
