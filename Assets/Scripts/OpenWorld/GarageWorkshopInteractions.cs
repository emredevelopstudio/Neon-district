using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Interactions for the existing drivable BMW in the open-world workshop.
public sealed class GarageWorkshopInteractions : MonoBehaviour
{
    private PrototypeCarController car;
    private Rigidbody body;
    private GarageFirstPerson pedestrian;
    private Transform leftDoor, rightDoor;
    private bool doorsOpen;
    private float doorAngle;
    private bool liftRaised;
    private float liftBaseY;
    private bool originalKinematic;
    private bool liftMoving;
    private float liftHeight;
    private float liftTargetHeight;
    // Villa equipment is unavailable until it is installed in a workshop.
    // Keep the lift implementation dormant for that future integration.
    private static bool VillaEquipmentAvailable => false;
    private const float LiftMaximumHeight = 1.2f;
    private const float LiftSpeed = 0.6f;
    private readonly List<Transform> liftPads = new List<Transform>();
    private readonly List<Vector3> liftPadBasePositions = new List<Vector3>();
    private string message;
    private float messageUntil;
    // Raised remains true during both transitions, until the car is safely down.
    public bool LiftRaised => liftRaised;
    public bool LiftMoving => liftMoving;
    private NeonVehicleOpenings VehicleOpenings=>GetComponent<NeonVehicleOpenings>();
    public bool DoorsOpen => VehicleOpenings!=null&&VehicleOpenings.DoorsAvailable?VehicleOpenings.DoorsOpen:doorsOpen;
    public bool HoodAvailable=>VehicleOpenings!=null&&VehicleOpenings.Has(NeonVehicleOpeningCatalog.Kind.Hood);
    public bool BootAvailable=>VehicleOpenings!=null&&VehicleOpenings.Has(NeonVehicleOpeningCatalog.Kind.Boot);
    public bool HoodOpen=>VehicleOpenings!=null&&VehicleOpenings.IsOpen(NeonVehicleOpeningCatalog.Kind.Hood);
    public bool BootOpen=>VehicleOpenings!=null&&VehicleOpenings.IsOpen(NeonVehicleOpeningCatalog.Kind.Boot);
    public bool TryToggleHood()=>VehicleOpenings!=null&&VehicleOpenings.TryToggle(NeonVehicleOpeningCatalog.Kind.Hood);
    public bool TryToggleBoot()=>VehicleOpenings!=null&&VehicleOpenings.TryToggle(NeonVehicleOpeningCatalog.Kind.Boot);
    private PorscheGt3RsVisuals SelectedGt3
    {
        get
        {
            var model = transform.Find("Selected car - porsche_911_gt3_rs_992");
            return model != null && model.gameObject.activeSelf ? model.GetComponent<PorscheGt3RsVisuals>() : null;
        }
    }
    public bool DoorsAvailable
    {
        get
        {
            if(VehicleOpenings!=null&&VehicleOpenings.DoorsAvailable)return true;
            var selection = GetComponent<VillaVehicleSelection>();
            if (selection != null && selection.ActiveVehicleId == "porsche_911_gt3_rs_992")
                return SelectedGt3 != null && SelectedGt3.DoorsReady;
            return (selection == null || selection.ActiveVehicleId == "bmw") && (leftDoor != null || rightDoor != null);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var car = UnityEngine.Object.FindFirstObjectByType<PrototypeCarController>();
        if (car != null && car.GetComponent<GarageWorkshopInteractions>() == null)
            car.gameObject.AddComponent<GarageWorkshopInteractions>();
    }

    private void Start()
    {
        if(GetComponent<NeonVehicleOpenings>()==null)gameObject.AddComponent<NeonVehicleOpenings>();
        car = GetComponent<PrototypeCarController>();
        body = GetComponent<Rigidbody>();
        pedestrian = GetComponent<GarageFirstPerson>();
        leftDoor = MakeDoor(true);
        rightDoor = MakeDoor(false);
        foreach (var part in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (part.name == "Villa Lift pad") liftPads.Add(part);
    }

    private Transform MakeDoor(bool left)
    {
        var parts = new List<Transform>();
        string side = left ? "_L_" : "_R_";
        foreach (Transform part in GetComponentsInChildren<Transform>(true))
        {
            string n = part.name;
            if ((n.StartsWith("e92_door_", StringComparison.OrdinalIgnoreCase) ||
                 n.StartsWith("e92_doorpanel_", StringComparison.OrdinalIgnoreCase) ||
                 n.StartsWith("e92_doorglass_", StringComparison.OrdinalIgnoreCase)) && n.IndexOf(side, StringComparison.OrdinalIgnoreCase) >= 0 && part.GetComponent<Renderer>() != null)
                parts.Add(part);
        }
        if (parts.Count == 0) return null;
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity, maxZ = float.NegativeInfinity;
        foreach (var part in parts)
        {
            Bounds b = part.GetComponent<Renderer>().bounds;
            for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) for (int z = 0; z < 2; z++)
            {
                Vector3 p = transform.InverseTransformPoint(new Vector3(x == 0 ? b.min.x : b.max.x, y == 0 ? b.min.y : b.max.y, z == 0 ? b.min.z : b.max.z));
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); maxZ = Mathf.Max(maxZ, p.z);
            }
        }
        var pivot = new GameObject(left ? "Garage left door hinge" : "Garage right door hinge").transform;
        pivot.SetParent(transform, false);
        // Use the actual side after import; glTF handedness can swap left and right.
        float sideX = (minX + maxX) * .5f;
        pivot.localPosition = new Vector3(sideX, 0f, maxZ - .08f);
        foreach (Transform part in parts) part.SetParent(pivot, true);
        return pivot;
    }

    private void Update()
    {
        if (car == null || body == null) return;
        AdvanceLift();
        if (pedestrian == null) pedestrian = GetComponent<GarageFirstPerson>();
        var transition = GetComponent<VillaGarageTransition>();
        bool inside = transition != null && transition.InVilla;
        bool onFoot = inside && pedestrian != null && pedestrian.IsOnFoot;
        bool menuOpen = pedestrian != null && pedestrian.VehicleMenuOpen;
        var tuning = GetComponent<VehicleTuning>();
        if (tuning != null && tuning.ShopOpen) return;
        bool near = onFoot && pedestrian.PlayerTransform != null && Vector3.Distance(pedestrian.PlayerTransform.position, transform.position) < 4f;
        if (!menuOpen && (near || (!inside && !onFoot) || (inside && pedestrian != null && !pedestrian.IsOnFoot)) && NeonInputBindings.GetDown(NeonInputBindings.Action.Engine))
        {
            if (car.SpeedKmh < 3f) { car.EngineRunning = !car.EngineRunning; Say(car.EngineRunning ? "Motor gestartet" : "Motor ausgeschaltet"); }
            else Say("Zum Ausschalten zuerst anhalten");
        }
        if (near && !pedestrian.VehicleMenuOpen && NeonInputBindings.GetDown(NeonInputBindings.Action.Doors)) TryToggleDoors();
        doorAngle = Mathf.MoveTowards(doorAngle, doorsOpen ? 65f : 0f, 100f * Time.deltaTime);
        RotateDoor(leftDoor); RotateDoor(rightDoor);
        var gt3 = SelectedGt3; if (gt3 != null) gt3.SetDoorAngle(doorAngle);
        if (!menuOpen && inside && VillaEquipmentAvailable && NeonInputBindings.GetDown(NeonInputBindings.Action.Lift)) TryToggleLift();
        if (!menuOpen && onFoot && VillaEquipmentAvailable && NeonInputBindings.GetDown(NeonInputBindings.Action.Dyno) && NearBay(VillaInteriorEnvironment.DynoCenter, 3f))
        {
            if (!car.EngineRunning) Say("Motor mit " + NeonInputBindings.Label(NeonInputBindings.Action.Engine) + " starten");
            else Say("Prüfstand: Motor " + Mathf.RoundToInt(car.EngineRpm) + " U/min · Leistungsprüfung noch nicht simuliert");
        }
    }

    public bool TryToggleDoors()
    {
        if (pedestrian == null) pedestrian = GetComponent<GarageFirstPerson>();
        var transition = GetComponent<VillaGarageTransition>();
        var tuning = GetComponent<VehicleTuning>();
        if (transition == null || !transition.InVilla || pedestrian == null || !pedestrian.IsOnFoot ||
            pedestrian.PlayerTransform == null || Vector3.Distance(pedestrian.PlayerTransform.position, transform.position) >= 4f ||
            (tuning != null && tuning.ShopOpen)) return false;
        if (!DoorsAvailable)
        {
            Say("Für dieses Modell sind keine beweglichen Türen vorhanden");
            return false;
        }
        if(VehicleOpenings!=null&&VehicleOpenings.DoorsAvailable)return VehicleOpenings.TryToggleDoors();
        doorsOpen = !doorsOpen;
        return true;
    }

    public void CloseDoors()
    {
        VehicleOpenings?.CloseImmediate();
        doorsOpen = false;
        doorAngle = 0f;
        RotateDoor(leftDoor);
        RotateDoor(rightDoor);
        var gt3 = SelectedGt3; if (gt3 != null) gt3.SetDoorAngle(0f);
    }

    private void RotateDoor(Transform pivot)
    {
        if (pivot == null) return;
        float sign = pivot.localPosition.x < 0f ? 1f : -1f;
        pivot.localRotation = Quaternion.Euler(0f, sign * doorAngle, 0f);
    }

    private bool NearBay(Vector3 point, float radius)
    {
        Vector3 p = transform.position; p.y = 0f;
        Vector3 player = pedestrian.PlayerTransform.position; player.y = 0f;
        return Vector3.Distance(p, point) < radius && Vector3.Distance(player, point) < 6f && car.SpeedKmh < 3f;
    }

    // G may be used from the driver's seat or near the active car on foot.
    // All selected models share this Rigidbody, so the operation is model independent.
    public bool TryToggleLift()
    {
        if (car == null) car = GetComponent<PrototypeCarController>();
        if (body == null) body = GetComponent<Rigidbody>();
        if (pedestrian == null) pedestrian = GetComponent<GarageFirstPerson>();
        var transition = GetComponent<VillaGarageTransition>();
        var tuning = GetComponent<VehicleTuning>();
        if (car == null || body == null || transition == null || !transition.InVilla || transition.InteriorFloor == null)
            return false;
        if (!VillaEquipmentAvailable) return false;
        if (tuning != null && tuning.ShopOpen) { Say("Tuning zuerst schließen"); return false; }
        if (liftMoving) { Say("Bitte warten, bis die Hebebühne steht"); return false; }
        if (car.SpeedKmh >= 3f) { Say("Zum Benutzen der Hebebühne zuerst anhalten"); return false; }
        if (pedestrian != null && pedestrian.IsOnFoot)
        {
            if (pedestrian.PlayerTransform == null) return false;
            Vector3 delta = pedestrian.PlayerTransform.position - body.position;
            delta.y = 0f;
            if (delta.sqrMagnitude > 4f * 4f)
            { Say("Zum ausgewählten Auto gehen, dann " + NeonInputBindings.Label(NeonInputBindings.Action.Lift) + " drücken"); return false; }
        }

        Bounds floor = transition.InteriorFloor.bounds;
        Vector3 carPosition = body.position;
        if (carPosition.x < floor.min.x || carPosition.x > floor.max.x ||
            carPosition.z < floor.min.z || carPosition.z > floor.max.z || Mathf.Abs(carPosition.y - floor.max.y) > 4f)
        { Say("Das Auto muss in der Garage stehen"); return false; }
        if (!IsLiftAreaClear(floor.max.y))
        { Say("Hebebühne freihalten, dann " + NeonInputBindings.Label(NeonInputBindings.Action.Lift) + " drücken"); return false; }

        if (!liftRaised)
        {
            CacheLiftPads();
            originalKinematic = body.isKinematic;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            foreach (var wheel in car.wheels ?? Array.Empty<PrototypeCarController.Wheel>())
                if (wheel != null && wheel.collider != null)
                { wheel.collider.motorTorque = 0f; wheel.collider.brakeTorque = car.brakeTorque; }
            liftBaseY = floor.max.y + .76f;
            Vector3 liftPosition = new Vector3(VillaInteriorEnvironment.LiftCenter.x, liftBaseY, VillaInteriorEnvironment.LiftCenter.z);
            body.isKinematic = true;
            body.position = liftPosition;
            body.rotation = Quaternion.identity;
            body.transform.SetPositionAndRotation(liftPosition, Quaternion.identity);
            Physics.SyncTransforms();
            liftHeight = 0f;
            liftTargetHeight = LiftMaximumHeight;
            liftRaised = true;
            liftMoving = true;
            Say("Auto auf der Hebebühne · Bühne fährt hoch");
        }
        else
        {
            liftTargetHeight = 0f;
            liftMoving = true;
            Say("Hebebühne fährt herunter");
        }
        return true;
    }

    private void CacheLiftPads()
    {
        liftPads.Clear();
        liftPadBasePositions.Clear();
        foreach (var part in FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (part.name != "Villa Lift pad") continue;
            liftPads.Add(part);
            liftPadBasePositions.Add(part.position);
        }
    }

    private bool IsLiftAreaClear(float floorY)
    {
        Vector3 center = new Vector3(VillaInteriorEnvironment.LiftCenter.x, floorY + .9f,
                                     VillaInteriorEnvironment.LiftCenter.z);
        // Ignore the selected car itself, but never place/lower it into a person
        // or another collider. Pads are visual-only and do not obstruct the box.
        foreach (Collider hit in Physics.OverlapBox(center, new Vector3(1.15f, .8f, 2.45f), Quaternion.identity,
                                                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (hit != null && !hit.transform.IsChildOf(transform)) return false;
        return true;
    }

    private void AdvanceLift()
    {
        if (!liftMoving || body == null) return;
        if (!IsLiftAreaClear(liftBaseY - .76f))
        {
            liftMoving = false;
            Say("Hebebühne angehalten · Bereich freimachen und " + NeonInputBindings.Label(NeonInputBindings.Action.Lift) + " drücken");
            return;
        }
        liftHeight = Mathf.MoveTowards(liftHeight, liftTargetHeight, LiftSpeed * Time.deltaTime);
        body.position = new Vector3(VillaInteriorEnvironment.LiftCenter.x, liftBaseY + liftHeight,
                                    VillaInteriorEnvironment.LiftCenter.z);
        for (int i = 0; i < liftPads.Count; i++)
            if (liftPads[i] != null) liftPads[i].position = liftPadBasePositions[i] + Vector3.up * liftHeight;
        if (Mathf.Abs(liftHeight - liftTargetHeight) > .001f) return;
        liftMoving = false;
        if (liftTargetHeight > 0f)
        {
            Say("Hebebühne oben · " + NeonInputBindings.Label(NeonInputBindings.Action.Lift) + " zum Absenken");
            return;
        }
        body.position = new Vector3(VillaInteriorEnvironment.LiftCenter.x, liftBaseY, VillaInteriorEnvironment.LiftCenter.z);
        body.isKinematic = originalKinematic;
        if (!body.isKinematic) body.WakeUp();
        liftRaised = false;
        Say("Hebebühne abgesenkt");
    }

    private void Say(string text) { message = text; messageUntil = Time.time + 4f; }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        var shop = GetComponent<VehicleTuning>();
        if (shop != null && shop.ShopOpen) return;
        if (pedestrian != null && pedestrian.VehicleMenuOpen) return;
        if (Time.time < messageUntil) GUI.Box(new Rect((Screen.width - 520f) / 2f, Screen.height - 100f, 520f, 34f), message);
        var transition = GetComponent<VillaGarageTransition>();
        if (transition == null || !transition.InVilla || pedestrian == null || pedestrian.VehicleMenuOpen) return;
        if (!pedestrian.IsOnFoot) return;
        if (pedestrian.PlayerTransform == null || Vector3.Distance(pedestrian.PlayerTransform.position, transform.position) > 4f) return;
        GUI.Box(new Rect((Screen.width - 560f) / 2f, Screen.height - 60f, 560f, 30f), NeonInputBindings.Label(NeonInputBindings.Action.Doors) + " Türen  ·  " + NeonInputBindings.Label(NeonInputBindings.Action.Engine) + " Motor");
    }
}
