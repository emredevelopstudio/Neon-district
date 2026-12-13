using UnityEngine;

// The world-side door guards the existing transition into the separate interior.
// It does not claim that the interior and the exterior form a continuous space.
public sealed class NeonExteriorGarageDoor : MonoBehaviour
{
    private const float DoorX = -12f;
    private const float DoorZ = 2f;
    private const float Travel = 3.2f;
    private const float Speed = 1.4f;
    private Transform panel;
    private BoxCollider barrier;
    private Material doorMaterial, seamMaterial;
    private GarageFirstPerson walker;
    private VillaGarageTransition transition;
    private PrototypeCarController car;
    private float height;
    private bool targetOpen;
    private bool safetyReopening;
    private string notice;
    private float noticeUntil;
    private readonly Collider[] occupants = new Collider[128];
    public bool IsFullyOpen => targetOpen && height >= Travel - .001f;
    public bool RequestedOpen => targetOpen;
    // Opening removes an obstruction and can safely precede vehicle placement
    // during loading; closing still goes through the normal safety check.
    public bool PrepareOpenForLoad()
    {
        if (panel == null || barrier == null) return false;
        targetOpen = true; height = Travel; safetyReopening = false;
        panel.position = NeonExactPoiLayout.Home(new Vector3(DoorX, height, DoorZ)); barrier.enabled = false;
        Physics.SyncTransforms(); return true;
    }
    public bool RestoreRequestedState(bool open)
    {
        if (open) { RequestOpen(); return true; }
        if (targetOpen) Toggle();
        return !targetOpen;
    }

    public static NeonExteriorGarageDoor EnsureCreated()
    {
        var existing = FindFirstObjectByType<NeonExteriorGarageDoor>();
        if (existing != null) return existing;
        return new GameObject("Villa exterior garage door controller").AddComponent<NeonExteriorGarageDoor>();
    }

    private void Awake()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        doorMaterial = new Material(shader) { name = "Villa garage door charcoal", color = new Color(.18f, .20f, .21f) };
        seamMaterial = new Material(shader) { name = "Villa garage door joints", color = new Color(.07f, .08f, .085f) };
        if (doorMaterial.HasProperty("_Metallic")) doorMaterial.SetFloat("_Metallic", .55f);
        if (doorMaterial.HasProperty("_Smoothness")) doorMaterial.SetFloat("_Smoothness", .55f);
        panel = new GameObject("Villa exterior overhead shutter").transform;
        panel.SetParent(transform, false);
        panel.position = NeonExactPoiLayout.Home(new Vector3(DoorX, 0f, DoorZ));
        AddPanel("Garage shutter panel", new Vector3(0f, 1.45f, 0f), new Vector3(.16f, 2.9f, 7.7f), doorMaterial);
        for (int i = 1; i < 7; i++)
            AddPanel("Garage shutter seam", new Vector3(.095f, i * 2.9f / 7f, 0f), new Vector3(.025f, .025f, 7.65f), seamMaterial);
        var obstruction = new GameObject("Villa garage door closed barrier");
        obstruction.transform.SetParent(transform, false);
        obstruction.transform.position = NeonExactPoiLayout.Home(new Vector3(DoorX, 1.45f, DoorZ));
        barrier = obstruction.AddComponent<BoxCollider>();
        barrier.size = new Vector3(.22f, 2.9f, 7.7f);
    }

    private void AddPanel(string name, Vector3 localPosition, Vector3 scale, Material material)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(panel, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = material;
        Destroy(part.GetComponent<Collider>());
    }

    private void RefreshReferences()
    {
        if (car == null) car = FindFirstObjectByType<PrototypeCarController>();
        if (car == null) return;
        if (walker == null) walker = car.GetComponent<GarageFirstPerson>();
        if (transition == null) transition = car.GetComponent<VillaGarageTransition>();
    }

    private void Update()
    {
        RefreshReferences();
        if (Time.timeScale <= 0f || NeonPauseMenu.IsPaused) return;
        if (walker != null && transition != null && IsSubjectOutside() && !walker.VehicleMenuOpen && IsNearby())
        {
            // Near the parked car the interaction key belongs to entering it.
            if (!NearCarOnFoot() && NeonInputBindings.GetDown(NeonInputBindings.Action.Interact)) Toggle();
        }
        if (!targetOpen && height > 0f && IsObstructed())
        {
            targetOpen = true;
            safetyReopening = true;
            barrier.enabled = false;
            Say("Torbereich belegt · Tor öffnet wieder");
        }
        float target = targetOpen ? Travel : 0f;
        height = Mathf.MoveTowards(height, target, Speed * Time.deltaTime);
        panel.position = NeonExactPoiLayout.Home(new Vector3(DoorX, height, DoorZ));
        // Keep the opening physically blocked throughout opening. During closing,
        // activate the barrier only after checking the whole safety zone.
        if (IsFullyOpen) safetyReopening = false;
        barrier.enabled = !IsFullyOpen && !safetyReopening;
    }

    private bool IsSubjectOutside()
    {
        if (walker == null || transition == null) return false;
        if (!walker.IsOnFoot) return !transition.InVilla;
        return walker.PlayerTransform != null && walker.PlayerTransform.position.y < 5f;
    }

    private bool NearCarOnFoot()
    {
        return walker != null && walker.IsOnFoot && walker.PlayerTransform != null && car != null &&
            Vector3.Distance(walker.PlayerTransform.position, car.transform.position) < 3.2f;
    }

    private bool IsNearby()
    {
        if (walker == null || car == null) return false;
        Transform subject = walker.IsOnFoot ? walker.PlayerTransform : car.transform;
        if (subject == null) return false;
        Vector3 p = NeonExactPoiLayout.HomeSource(subject.position);
        return Mathf.Abs(p.x - DoorX) < 7f && Mathf.Abs(p.z - DoorZ) < 6f && p.y < 5f;
    }

    public void RequestOpen()
    {
        targetOpen = true;
        Say("Garagentor öffnet · für Ausfahrt warten");
    }

    public void Toggle()
    {
        if (safetyReopening) { Say("Tor öffnet aus Sicherheitsgründen vollständig"); return; }
        if (targetOpen)
        {
            if (IsObstructed()) { Say("Torbereich freimachen, bevor das Tor schließt"); return; }
            targetOpen = false;
        }
        else targetOpen = true;
    }

    private bool IsObstructed()
    {
        // Keep the query above the floor, below the lintel and between the
        // piers. This detects static obstacles as well as moving actors without
        // treating the fixed building shell itself as an obstruction.
        int count = Physics.OverlapBoxNonAlloc(NeonExactPoiLayout.Home(new Vector3(DoorX, 1.55f, DoorZ)),
            new Vector3(2.3f, 1.25f, 3.65f), occupants, Quaternion.identity,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        // A saturated query must fail safely.
        if (count == occupants.Length) return true;
        for (int i = 0; i < count; i++)
        {
            Collider item = occupants[i];
            if (item == null || item == barrier || item.transform.IsChildOf(transform)) continue;
            return true;
        }
        return false;
    }

    // Test a conservative exterior footprint before teleporting the active car
    // out of the separate interior. Never include the car's own colliders.
    public bool IsExitAreaClear(Transform activeCar)
    {
        int count = Physics.OverlapBoxNonAlloc(NeonExactPoiLayout.Home(new Vector3(-8.3f, 1.55f, 2f)),
            new Vector3(2.55f, 1.20f, 1.55f), occupants, Quaternion.identity,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == occupants.Length) return false;
        for (int i = 0; i < count; i++)
        {
            Collider item = occupants[i];
            if (item == null || item == barrier || item.transform.IsChildOf(transform)) continue;
            if (activeCar != null && (item.transform == activeCar || item.transform.IsChildOf(activeCar))) continue;
            return false;
        }
        return true;
    }

    private void Say(string message) { notice = message; noticeUntil = Time.time + 4f; }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (Time.time < noticeUntil)
            GUI.Box(new Rect((Screen.width - 460f) * .5f, 108f, 460f, 30f), notice);
        if (transition != null && walker != null && IsSubjectOutside() && !walker.VehicleMenuOpen && IsNearby())
            GUI.Box(new Rect((Screen.width - 360f) * .5f, 142f, 360f, 30f),
                NearCarOnFoot() ? "Zum Torbedienen vom Fahrzeug weggehen" :
                NeonInputBindings.Label(NeonInputBindings.Action.Interact) + (targetOpen ? "  Garagentor schließen" : "  Garagentor öffnen"));
    }

    private void OnDestroy()
    {
        if (doorMaterial != null) Destroy(doorMaterial);
        if (seamMaterial != null) Destroy(seamMaterial);
    }
}
