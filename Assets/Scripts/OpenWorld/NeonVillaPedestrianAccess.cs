using UnityEngine;

// Physical front-door control and car/person location guard. The door opens
// in the same streamed world; crossing never moves or fades the pedestrian.
[RequireComponent(typeof(GarageFirstPerson), typeof(VillaGarageTransition))]
public sealed class NeonVillaPedestrianAccess : MonoBehaviour
{
    private const float OuterX = -13.01f, OuterZ = 10.45f;
    private const float OuterExitX = -10.5f;
    private const float InnerX = -11.82f, InnerZ = 18.8f;
    private GarageFirstPerson walker;
    private VillaGarageTransition vehicleTransition;
    private VillaVehicleSelection selection;
    private GarageVehicleUI vehicleUI;
    private GarageWorkshopInteractions workshop;
    private Transform outsideHinge, insideHinge;
    private bool requestedOpen;
    private bool crossing, crossingLeaving, crossingFadingIn;
    private float crossingElapsed;
    private const float CrossingFadeDuration = .18f;
    public bool IsCrossing => crossing;
    public float CrossingOpacity => !crossing ? 0f : crossingFadingIn
        ? 1f - Mathf.Clamp01(crossingElapsed / CrossingFadeDuration)
        : Mathf.Clamp01(crossingElapsed / CrossingFadeDuration);
    private float angle, nextCross, messageUntil;
    private string message;
    private bool guarding, selectionWasEnabled, uiWasEnabled, workshopWasEnabled;
    private bool vehicleFrozen;
    private RigidbodyConstraints priorConstraints;
    private readonly Collider[] doorwayOccupants = new Collider[256];
    public bool PlayerInVilla => walker != null && walker.IsOnFoot && walker.PlayerTransform != null
        ? (vehicleTransition != null && vehicleTransition.InFontanelles ? NeonFontanellesHouse.Contains(walker.PlayerTransform.position) : vehicleTransition != null && vehicleTransition.InMeditation
            ? NeonMeditationVilla.Contains(walker.PlayerTransform.position) : IsWithinVilla(walker.PlayerTransform.position))
        : vehicleTransition != null && vehicleTransition.InVilla;
    public bool DoorFullyOpen => requestedOpen && angle >= 89f;
    public bool IsDoorInteractionAvailable => walker != null && walker.IsOnFoot && walker.PlayerTransform != null &&
        !walker.VehicleMenuOpen && AtDoor(walker.PlayerTransform.position, PlayerInVilla, false);

    private void Awake()
    {
        walker = GetComponent<GarageFirstPerson>();
        vehicleTransition = GetComponent<VillaGarageTransition>();
        selection = GetComponent<VillaVehicleSelection>();
        vehicleUI = GetComponent<GarageVehicleUI>();
        workshop = GetComponent<GarageWorkshopInteractions>();
    }

    private void Update()
    {
        RefreshComponents();
        RefreshGuards();
        if (insideHinge == null && FindFirstObjectByType<VillaInteriorEnvironment>() != null) EnsureInteriorDoor();
        if (NeonPauseMenu.IsPaused || Time.timeScale <= 0f) return;
        if (crossing) { AdvanceCrossing(); return; }
        // Never rotate either physical leaf through an obstacle. Recheck the
        // entire movement made in this frame: new people or vehicles can enter
        // after the initial request. A blocked closing movement requests a safe
        // reopening, but that reopening itself is also collision checked.
        float proposed = Mathf.MoveTowards(angle, requestedOpen ? 90f : 0f, 120f * Time.deltaTime);
        if (!Mathf.Approximately(proposed, angle))
        {
            if (CanSweepDoors(angle, proposed))
            {
                angle = proposed;
                if (insideHinge != null) insideHinge.localRotation = Quaternion.Euler(0f, -angle, 0f);
            }
            else
            {
                if (!requestedOpen) requestedOpen = true;
                Say("Türbereich belegt · bitte freihalten");
            }
        }
        if (IsDoorInteractionAvailable && NeonInputBindings.GetDown(NeonInputBindings.Action.Interact)) TryToggleDoor();
        // Walking through the open leaf is ordinary CharacterController motion.
    }

    private void RefreshComponents()
    {
        if (walker == null) walker = GetComponent<GarageFirstPerson>();
        if (vehicleTransition == null) vehicleTransition = GetComponent<VillaGarageTransition>();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (vehicleUI == null) vehicleUI = GetComponent<GarageVehicleUI>();
        if (workshop == null) workshop = GetComponent<GarageWorkshopInteractions>();
    }

    private static bool AtDoor(Vector3 position, bool inside, bool crossing)
    {
        Vector3 p = VillaInteriorEnvironment.WorldToLocal(position);
        return Mathf.Abs(p.y - VillaInteriorEnvironment.HouseElevation) < 3f &&
               Mathf.Abs(p.z - InnerZ) < (crossing ? .65f : 1.15f) && p.x > -14.5f && p.x < -9.6f;
    }

    private static bool IsWithinVilla(Vector3 world)
    {
        Vector3 p = VillaInteriorEnvironment.WorldToLocal(world);
        bool garage = p.x > -16.3f && p.x < 16.3f && p.z > -14.5f && p.z < 14.2f && p.y > -.5f && p.y < 6f;
        bool house = p.x > -12.3f && p.x < 12.3f && p.z >= 14f && p.z < 42.2f && p.y > -.5f && p.y < 14f;
        bool balcony = p.x >= 12f && p.x < 24.2f && p.z > 20f && p.z < 32.2f && p.y > 7f && p.y < 11f;
        bool bridge = p.x > 2f && p.x < 4.3f && p.z > -2.1f && p.z < 14.2f && p.y > 7f && p.y < 11f;
        return garage || house || balcony || bridge;
    }

    public bool TryToggleDoor()
    {
        RefreshComponents();
        if (crossing || !IsDoorInteractionAvailable || NeonPauseMenu.IsPaused || Time.timeScale <= 0f) return false;
        if (workshop != null && workshop.LiftRaised) { Say("Zuerst die Hebebühne absenken"); return false; }
        if (!EnsureInteriorDoor()) { Say("Haustür nicht verfügbar"); return false; }
        // A request is rejected if any present obstacle lies in the remaining
        // sweep. The same check is repeated for each subsequent animation step.
        float destination = requestedOpen ? 0f : 90f;
        if (!CanSweepDoors(angle, destination))
        { Say("Türbereich belegt · bitte freihalten"); return false; }
        requestedOpen = !requestedOpen;
        return true;
    }

    // Both separated leaves remain synchronized, with opposite physical
    // directions: the outside leaf opens outwards; the inside leaf keeps its
    // existing inward swing. No other door, vehicle or scene object is moved.
    private bool CanSweepDoors(float from, float to)
    {
        if (insideHinge == null) return false;
        Transform insideLeaf = insideHinge.Find("Villa front interior door");
        var insideCollider = insideLeaf != null ? insideLeaf.GetComponent<BoxCollider>() : null;
        if (insideCollider == null || !insideCollider.enabled) return false;
        Physics.SyncTransforms();
        return CanSweepLeaf(insideHinge, insideLeaf, insideCollider, -1f, from, to);
    }

    private bool CanSweepLeaf(Transform hinge, Transform leaf, BoxCollider collider,
                              float sign, float from, float to)
    {
        // Broad phase includes the whole 1.82 m arc, the leaf height and nearby
        // character/vehicle volumes. If the non-alloc buffer fills, fail closed.
        int count = Physics.OverlapSphereNonAlloc(hinge.position + Vector3.up * 1.4f, 3f,
            doorwayOccupants, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == doorwayOccupants.Length) return false;
        Quaternion parentRotation = hinge.parent != null ? hinge.parent.rotation : Quaternion.identity;
        Quaternion currentInverse = Quaternion.Inverse(hinge.rotation);
        Vector3 leafOffset = leaf.position - hinge.position;
        Quaternion currentLeaf = leaf.rotation;
        int samples = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(to - from)));
        for (int sample = 1; sample <= samples; sample++)
        {
            float sampleAngle = Mathf.Lerp(from, to, sample / (float)samples);
            Quaternion nextHinge = parentRotation * Quaternion.Euler(0f, sign * sampleAngle, 0f);
            Quaternion delta = nextHinge * currentInverse;
            Vector3 leafPosition = hinge.position + delta * leafOffset;
            Quaternion leafRotation = delta * currentLeaf;
            for (int i = 0; i < count; i++)
            {
                Collider other = doorwayOccupants[i];
                if (other == null || !other.enabled || other.isTrigger || other == collider ||
                    other.transform == hinge || other.transform.IsChildOf(hinge)) continue;
                if (Physics.ComputePenetration(collider, leafPosition, leafRotation,
                    other, other.transform.position, other.transform.rotation, out _, out float depth) && depth > .0001f)
                    return false;
            }
        }
        return true;
    }

    // Walking into the open doorway begins a brief fade. The destination is
    // checked both before the fade and again immediately before transfer.
    public bool TryCrossDoor()
    {
        // The real doorway is crossed by walking; no transfer or fade is used.
        return false;
    }

    private void AdvanceCrossing()
    {
        crossingElapsed += Time.deltaTime;
        if (crossingElapsed < CrossingFadeDuration) return;
        crossingElapsed = 0f;
        if (crossingFadingIn) { crossing = false; return; }
        crossingFadingIn = true;
        var tuning = GetComponent<VehicleTuning>();
        var map = FindFirstObjectByType<NeonWorldMap>();
        // The player can move, open another menu, or the destination can
        // become occupied during the fade. Never transfer on stale checks.
        if (walker == null || !walker.IsOnFoot || walker.PlayerTransform == null ||
            walker.VehicleMenuOpen || (tuning != null && tuning.ShopOpen) ||
            (map != null && map.IsOpen) || vehicleTransition == null || !DoorFullyOpen ||
            PlayerInVilla != crossingLeaving ||
            !AtDoor(walker.PlayerTransform.position, crossingLeaving, true) ||
            (workshop != null && workshop.LiftRaised) ||
            !TryGetCrossingTarget(crossingLeaving, out Vector3 target, out Quaternion facing) ||
            !walker.TryTransferFoot(target, facing))
        {
            nextCross = Time.time + 1f;
            Say("Übergang unterbrochen · Zielbereich freihalten");
            return;
        }
        nextCross = Time.time + 1.5f;
        RefreshGuards();
        if (PlayerInVilla != vehicleTransition.InVilla)
            Say("Fahrzeug bleibt am bisherigen Ort; Garagenauswahl bei getrenntem Standort gesperrt");
        else Say(crossingLeaving ? "Villa verlassen" : "Villa betreten");
    }

    private bool TryGetCrossingTarget(bool leaving, out Vector3 target, out Quaternion facing)
    {
        target = Vector3.zero;
        facing = Quaternion.Euler(0f, 90f, 0f);
        Physics.SyncTransforms();
        if (leaving)
        {
            if (!Physics.Raycast(NeonExactPoiLayout.Home(new Vector3(OuterExitX, 4f, OuterZ)), Vector3.down, out RaycastHit hit, 8f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.collider == null ||
                hit.collider.attachedRigidbody != null || hit.normal.y < .85f) return false;
            target = NeonExactPoiLayout.Home(new Vector3(OuterExitX, hit.point.y + .06f, OuterZ));
        }
        else
        {
            if (!EnsureInteriorDoor()) return false;
            target = VillaInteriorEnvironment.LocalToWorld(new Vector3(-10.4f, VillaInteriorEnvironment.HouseElevation + .06f, InnerZ));
        }
        // Match GarageFirstPerson.TryTransferFoot: at the midpoint it performs
        // this check again immediately before moving the existing controller.
        return !Physics.CheckCapsule(target + Vector3.up * .31f, target + Vector3.up * 1.49f,
            .28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    private bool EnsureInteriorDoor()
    {
        if (insideHinge != null) return true;
        var interior = VillaInteriorEnvironment.EnsureCreated();
        if (interior == null || interior.GarageFloor == null) return false;
        var existing = GameObject.Find("Villa front interior door hinge");
        if (existing != null) { insideHinge = existing.transform; return true; }
        insideHinge = new GameObject("Villa front interior door hinge").transform;
        insideHinge.SetParent(interior.HouseWingRoot, false);
        insideHinge.localPosition = new Vector3(InnerX, 0f, InnerZ - .91f);
        var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
        leaf.name = "Villa front interior door";
        leaf.transform.SetParent(insideHinge, false);
        leaf.transform.localPosition = new Vector3(0f, 1.5f, .91f);
        leaf.transform.localScale = new Vector3(.10f, 2.8f, 1.82f);
        var passage = GameObject.Find("House passage left door");
        if (passage != null && passage.GetComponent<Renderer>() != null)
            leaf.GetComponent<Renderer>().sharedMaterial = passage.GetComponent<Renderer>().sharedMaterial;
        insideHinge.localRotation = Quaternion.Euler(0f, -angle, 0f);
        return true;
    }

    // Shared selection compares only X/Z. Suspend interaction when person and
    // active chassis occupy different spaces; preserve earlier enabled states.
    private void RefreshGuards()
    {
        if (walker == null || vehicleTransition == null) return;
        bool separate = walker.IsOnFoot && walker.PlayerTransform != null && PlayerInVilla != vehicleTransition.InVilla;
        if (separate && !guarding)
        {
            if (PlayerInVilla && !vehicleTransition.InVilla)
            {
                var vehicleBody = GetComponent<Rigidbody>();
                if (vehicleBody != null)
                {
                    priorConstraints = vehicleBody.constraints;
                    vehicleBody.linearVelocity = Vector3.zero;
                    vehicleBody.angularVelocity = Vector3.zero;
                    vehicleBody.constraints = RigidbodyConstraints.FreezeAll;
                    vehicleFrozen = true;
                }
            }
            selectionWasEnabled = selection != null && selection.enabled;
            uiWasEnabled = vehicleUI != null && vehicleUI.enabled;
            workshopWasEnabled = workshop != null && workshop.enabled;
            if (vehicleUI != null && uiWasEnabled) vehicleUI.enabled = false;
            if (selection != null && selectionWasEnabled) selection.enabled = false;
            if (workshop != null && workshopWasEnabled) workshop.enabled = false;
            guarding = true;
        }
        else if (!separate && guarding) RestoreGuards();
    }

    private void RestoreGuards()
    {
        if (vehicleFrozen)
        {
            var vehicleBody = GetComponent<Rigidbody>();
            if (vehicleBody != null) vehicleBody.constraints = priorConstraints;
            vehicleFrozen = false;
        }
        if (selection != null && selectionWasEnabled) selection.enabled = true;
        if (vehicleUI != null && uiWasEnabled) vehicleUI.enabled = true;
        if (workshop != null && workshopWasEnabled) workshop.enabled = true;
        guarding = false;
    }

    private void OnDisable() { crossing = false; crossingFadingIn = false; crossingElapsed = 0f; }
    private void OnDestroy() { if (guarding) RestoreGuards(); }
    private void Say(string text) { message = text; messageUntil = Time.time + 5f; }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (NeonPauseMenu.IsPaused || Time.timeScale <= 0f) return;
        if (crossing)
        {
            Color previous = GUI.color;
            int depth = GUI.depth;
            GUI.depth = -1000;
            GUI.color = new Color(0f, 0f, 0f, CrossingOpacity);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;
            GUI.depth = depth;
            return;
        }
        if (Time.time < messageUntil) GUI.Box(new Rect((Screen.width - 650f) * .5f, 174f, 650f, 30f), message);
        if (IsDoorInteractionAvailable && (walker == null || !walker.IsAimingAtFrontDoor()))
            GUI.Box(new Rect((Screen.width - 360f) * .5f, Screen.height - 132f, 360f, 28f),
                NeonInputBindings.Label(NeonInputBindings.Action.Interact) + (requestedOpen ? "  Haustür schließen" : "  Haustür öffnen") +
                (DoorFullyOpen ? "  ·  hindurchgehen" : ""));
    }
}
