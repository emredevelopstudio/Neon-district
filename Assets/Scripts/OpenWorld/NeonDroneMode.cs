using System;
using System.Collections;
using UnityEngine;

// Uses the real URP gameplay camera and its existing quality profile. The pause
// owner retains physics/input ownership until the return neighbourhood is ready.
[DefaultExecutionOrder(9000)]
public sealed class NeonDroneMode : MonoBehaviour
{
    public static NeonDroneMode Active { get; private set; }
    public static bool IsActive => Active != null && Active.running;
    public static int ExitFrame { get; private set; } = -1;
    public Transform StreamingAnchor => anchor != null ? anchor.transform : null;
    public bool HudVisible { get; private set; } = true;
    public bool Collisions { get; private set; } = true;
    public bool Returning { get; private set; }
    public bool WaitingForWorld { get; private set; }
    public float SpeedMetresPerSecond => velocity.magnitude;
    public float CruiseSpeed { get; private set; } = 24f;
    public float HeightAboveSurface { get; private set; }
    public Camera View => view;
    public Vector3 OriginPosition => originPosition;
    internal bool DiagnosticControl { get; set; }
    internal event Action Restored;
    const float Skin = .06f, Radius = .42f;
    NeonPauseMenu menu;
    NeonWorldStreamer streamer;
    PrototypeCarController car;
    Camera view;
    GameObject anchor;
    Vector3 originPosition, cameraPosition, cameraLocalPosition, velocity;
    Quaternion cameraRotation, cameraLocalRotation;
    Transform cameraParent;
    Transform pedestrianRoot;
    float cameraFov, cameraNear, cameraFar, yaw, pitch, wantedYaw, wantedPitch;
    float nextHeightSample, nextRestrictionCheck;
    bool running, wasOcclusion;
    int previousLoadRadius, previousUnloadRadius;
    Vector2Int pinnedCell;
    GUIStyle caption, value, help;
    readonly RaycastHit[] hits = new RaycastHit[128];
    readonly Collider[] overlaps = new Collider[128];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = null; ExitFrame = -1; }

    public static bool CanEnter(PrototypeCarController player, out string reason)
    {
        reason = null;
        if (player == null || NeonWorldLoading.IsLoading || NeonWorldMap.TransitionActive || NeonSaveSystem.PositionRestoreActive)
            reason = "Umgebung oder Spieler wird noch vorbereitet.";
        else if (NeonVillaPresence.Active != null || NeonRankedClient.CompetitiveSession)
            reason = "Drohnenmodus ist in Online-Sitzungen gesperrt.";
        else if ((player.TryGetComponent<VillaVehicleSelection>(out var selection) && selection.RaceSelectionActive) ||
                 (player.TryGetComponent<PrototypeTimeTrial>(out var trial) && trial.IsModeActive) ||
                 (player.TryGetComponent<NeonRidgeSession>(out var ridge) && ridge.SessionActive) ||
                 (player.TryGetComponent<NeonRingSession>(out var ring) && (ring.SessionActive || ring.MenuOpen)))
            reason = "Rennsession zuerst verlassen.";
        else
        {
            var suzuka = FindFirstObjectByType<NeonSuzukaLapTimer>();
            if (suzuka != null && suzuka.DroneBlocked) reason = "Rennsession zuerst verlassen.";
        }
        return reason == null;
    }

    internal bool Begin(NeonPauseMenu owner, PrototypeCarController player)
    {
        if (IsActive || !NeonPauseMenu.IsPaused || !CanEnter(player, out _)) return false;
        view = Camera.main;
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (view == null || streamer == null || !streamer.isActiveAndEnabled) return false;
        menu = owner; car = player;
        originPosition = streamer.player != null ? streamer.player.position : player.transform.position;
        pinnedCell = NeonWorldStreamer.Cell(originPosition);
        cameraParent = view.transform.parent;
        var walker = player.GetComponent<GarageFirstPerson>();
        pedestrianRoot = walker != null && walker.IsOnFoot ? cameraParent : null;
        cameraPosition = view.transform.position; cameraRotation = view.transform.rotation;
        cameraLocalPosition = view.transform.localPosition; cameraLocalRotation = view.transform.localRotation;
        cameraFov = view.fieldOfView; cameraNear = view.nearClipPlane; cameraFar = view.farClipPlane;
        wasOcclusion = view.useOcclusionCulling;
        previousLoadRadius = streamer.loadRadius; previousUnloadRadius = streamer.unloadRadius;
        streamer.loadRadius = Mathf.Max(previousLoadRadius, Mathf.Clamp(Mathf.CeilToInt(cameraFar / 1000f), 1, 3));
        streamer.unloadRadius = Mathf.Max(previousUnloadRadius, streamer.loadRadius + 1);
        // Keep URP renderer, volumes, lighting and shadow settings. Exterior
        // occlusion data may not contain cells for an aerial observer.
        view.useOcclusionCulling = false;
        view.nearClipPlane = .12f;
        anchor = new GameObject("Drone streaming observer (player stays parked)");
        anchor.transform.position = GroundFocus(cameraPosition);
        velocity = Vector3.zero;
        yaw = wantedYaw = cameraRotation.eulerAngles.y;
        pitch = wantedPitch = Mathf.DeltaAngle(0, cameraRotation.eulerAngles.x);
        HudVisible = true; Collisions = true; Returning = false; nextRestrictionCheck = 0;
        Active = this; running = true;
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        Input.ResetInputAxes();
        return true;
    }

    internal bool PinsCell(Vector2Int cell) => Mathf.Abs(cell.x - pinnedCell.x) <= 1 && Mathf.Abs(cell.y - pinnedCell.y) <= 1;
    static Vector3 GroundFocus(Vector3 p) => new Vector3(p.x, 0, p.z);

    void Update()
    {
        if (!running || Returning) return;
        if (view == null || car == null || menu == null) { Restore(false); return; }
        if (Input.GetKeyDown(KeyCode.Escape)) { RequestExit(); return; }
        if (Time.unscaledTime >= nextRestrictionCheck)
        {
            nextRestrictionCheck = Time.unscaledTime + .25f;
            if (!CanEnter(car, out _)) { RequestExit(); return; }
        }
        if (Input.GetKeyDown(KeyCode.H) || Input.GetKeyDown(KeyCode.F1)) HudVisible = !HudVisible;
        if (Input.GetKeyDown(KeyCode.C)) SetCollisions(!Collisions);
        if (DiagnosticControl && NeonSaveSystem.IsDiagnosticRun) return;
        if (!Application.isFocused) { velocity = Vector3.zero; return; }
        if (Cursor.lockState != CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        float horizontal = (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0);
        float forward = (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0);
        float vertical = (Input.GetKey(KeyCode.Space) ? 1 : 0) - ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) ? 1 : 0);
        Step(new Vector3(horizontal, vertical, forward), new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")),
            Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift), Input.mouseScrollDelta.y, Time.unscaledDeltaTime);
    }

    // The Windows acceptance harness drives this same movement path; it never
    // changes the vehicle pose or uses a second camera/controller implementation.
    internal void Step(Vector3 input, Vector2 look, bool boost, float scroll, float dt)
    {
        if (!running || Returning || view == null || !float.IsFinite(dt)) return;
        dt = Mathf.Clamp(dt, 0, .05f); // Do not leap through the world after a stall.
        CruiseSpeed = Mathf.Clamp(CruiseSpeed * Mathf.Pow(1.18f, scroll), 2f, 120f);
        wantedYaw += look.x * 2f * NeonGameSettings.LookSensitivity;
        wantedPitch = Mathf.Clamp(wantedPitch - look.y * 2f * NeonGameSettings.LookSensitivity, -88f, 88f);
        float response = 1f - Mathf.Exp(-14f * dt);
        yaw = Mathf.LerpAngle(yaw, wantedYaw, response); pitch = Mathf.Lerp(pitch, wantedPitch, response);
        // Periodic normalization preserves precise mouse control on long flights.
        if (Mathf.Abs(wantedYaw) > 10000f) { float turns = Mathf.Floor(wantedYaw / 360f) * 360f; wantedYaw -= turns; yaw -= turns; }
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0);
        Vector3 desired = Quaternion.Euler(0, yaw, 0) * Vector3.ClampMagnitude(input, 1) * CruiseSpeed * (boost ? 3f : 1f);
        velocity = Vector3.Lerp(velocity, desired, 1f - Mathf.Exp(-(input.sqrMagnitude > .001f ? 4f : 6f) * dt));
        Vector3 start = view.transform.position;
        Vector3 candidate = start + velocity * dt;
        // Preserve the connected Suzuka extension as well as the 10 km grid.
        // An observer starting there must never snap back to the grid edge.
        Rect extension = NeonSuzukaSite.Bounds;
        candidate.z = start.x > 4998f ? Mathf.Clamp(candidate.z, extension.yMin + 2, extension.yMax - 2) : Mathf.Clamp(candidate.z, -4998f, 4998f);
        float east = candidate.z >= extension.yMin + 2 && candidate.z <= extension.yMax - 2 ? extension.xMax - 2 : 4998f;
        candidate.x = Mathf.Clamp(candidate.x, -4998f, east);
        candidate.y = Mathf.Clamp(candidate.y, -80f, Mathf.Clamp(cameraFar * .72f, 200f, 1400f));
        Vector3 ahead = Vector3.ClampMagnitude(new Vector3(velocity.x, 0, velocity.z) * 2f, 350f);
        anchor.transform.position = GroundFocus(candidate + ahead);
        bool ready = ReadyAt(candidate);
        WaitingForWorld = !ready;
        if (!ready) { candidate = start; velocity = Vector3.zero; }
        else if (Collisions) candidate = Collide(start, candidate);
        if (dt > .0001f) velocity = (candidate - start) / dt;
        view.transform.SetPositionAndRotation(candidate, rotation);
        if (Time.unscaledTime >= nextHeightSample)
        {
            nextHeightSample = Time.unscaledTime + .1f;
            HeightAboveSurface = SurfaceHeight(candidate);
        }
    }

    internal bool ReadyAt(Vector3 p)
    {
        if (!NeonWorldMap.NeighborhoodReady(streamer, GroundFocus(p))) return false;
        if (!streamer.NeighborhoodReadyAt(GroundFocus(p), streamer.loadRadius)) return false;
        if (NeonRingSite.Contains(GroundFocus(p), 350f) &&
            (!NeonRingRuntime.EnsureAvailable() || !NeonRingRuntime.Instance.EnvironmentReady)) return false;
        return true;
    }

    bool Ignore(Collider collider) => collider == null || collider.isTrigger ||
        (car != null && collider.transform.IsChildOf(car.transform)) ||
        (pedestrianRoot != null && collider.transform.IsChildOf(pedestrianRoot)) || NeonWorldStreamer.IsPreparingTransform(collider.transform);

    internal Vector3 Collide(Vector3 start, Vector3 end)
    {
        Vector3 position = start;
        Vector3 remaining = end - start;
        // Sweep the complete displacement, then slide along up to three contact
        // planes. No endpoint-only overlap test that can tunnel at boost speed.
        for (int pass = 0; pass < 3 && remaining.sqrMagnitude > .000001f; pass++)
        {
            float distance = remaining.magnitude;
            Vector3 direction = remaining / distance;
            int count = Physics.SphereCastNonAlloc(position, Radius, direction, hits, distance + Skin,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return position; // Saturation must fail closed.
            float nearest = distance + Skin; Vector3 normal = Vector3.zero;
            for (int i = 0; i < count; i++) if (!Ignore(hits[i].collider) && hits[i].distance < nearest)
            { nearest = hits[i].distance; normal = hits[i].normal; }
            if (normal == Vector3.zero) { position += remaining; break; }
            float travel = Mathf.Clamp(nearest - Skin, 0, distance);
            position += direction * travel;
            remaining = Vector3.ProjectOnPlane(remaining - direction * travel, normal);
            velocity = Vector3.ProjectOnPlane(velocity, normal);
        }
        return position;
    }

    internal bool SetCollisions(bool enabled)
    {
        if (enabled && !ClearAt(view.transform.position)) return false;
        Collisions = enabled; velocity = Vector3.zero; return true;
    }

    internal bool ClearAt(Vector3 p)
    {
        int count = Physics.OverlapSphereNonAlloc(p, Radius + Skin, overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == overlaps.Length) return false;
        for (int i = 0; i < count; i++) if (!Ignore(overlaps[i])) return false;
        return true;
    }

    float SurfaceHeight(Vector3 p)
    {
        int count = Physics.RaycastNonAlloc(p, Vector3.down, hits, 2000f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++) if (!Ignore(hits[i].collider)) nearest = Mathf.Min(nearest, hits[i].distance);
        return nearest == float.MaxValue ? Mathf.Max(0, p.y) : nearest;
    }

    public void RequestExit()
    {
        if (!running || Returning) return;
        Returning = true; velocity = Vector3.zero; StartCoroutine(Return());
    }

    IEnumerator Return()
    {
        anchor.transform.position = GroundFocus(cameraPosition);
        // Origin chunks are pinned, but circuit/vegetation systems still get a
        // frame to reacquire their original observer before physics is released.
        yield return null;
        while (streamer != null && (!ReadyAt(cameraPosition) || !streamer.NeighborhoodReadyAt(originPosition, 1))) yield return null;
        Physics.SyncTransforms();
        Restore(true);
    }

    void Restore(bool resume)
    {
        if (!running) return;
        running = false; Active = null; ExitFrame = Time.frameCount;
        if (streamer != null) { streamer.loadRadius = previousLoadRadius; streamer.unloadRadius = previousUnloadRadius; }
        if (view != null)
        {
            view.transform.SetParent(cameraParent, false);
            view.transform.localPosition = cameraLocalPosition; view.transform.localRotation = cameraLocalRotation;
            view.fieldOfView = cameraFov; view.nearClipPlane = cameraNear; view.farClipPlane = cameraFar;
            view.useOcclusionCulling = wasOcclusion;
        }
        if (anchor != null) Destroy(anchor); anchor = null;
        Returning = false;
        if (resume && menu != null) menu.ResumeFromDrone();
        Input.ResetInputAxes();
        Action restored = Restored; Restored = null;
        restored?.Invoke();
    }
    void OnDisable() { Restore(true); }
    void OnDestroy() { Restore(true); }

    void OnGUI()
    {
        if (!running || (!HudVisible && !Returning)) return;
        if (caption == null)
        {
            caption = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold };
            caption.normal.textColor = new Color(.35f, .91f, .94f);
            value = new GUIStyle(GUI.skin.label) { fontSize = 25, fontStyle = FontStyle.Bold };
            value.normal.textColor = Color.white;
            help = new GUIStyle(GUI.skin.label) { fontSize = 13 };
            help.normal.textColor = new Color(.78f, .84f, .88f);
        }
        Matrix4x4 matrix = GUI.matrix; Color color = GUI.color; int depth = GUI.depth;
        GUI.depth = -9000;
        float scale = Mathf.Max(.5f, Screen.height / 1080f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        float bottom = Screen.height / scale - 172;
        GUI.color = new Color(.025f, .045f, .065f, .91f); GUI.DrawTexture(new Rect(28, bottom, 480, 144), Texture2D.whiteTexture);
        GUI.color = new Color(.24f, .85f, .91f); GUI.DrawTexture(new Rect(28, bottom, 3, 144), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(47, bottom + 12, 445, 22), Returning ? "RÜCKKEHR WIRD VORBEREITET" : "D R O H N E N M O D U S", caption);
        GUI.Label(new Rect(47, bottom + 39, 445, 36), $"{velocity.magnitude * 3.6f:0} km/h     {HeightAboveSurface:0} m AGL", value);
        GUI.Label(new Rect(47, bottom + 79, 445, 23), $"Tempo {CruiseSpeed:0} m/s · Kollision {(Collisions ? "AN" : "AUS")} · " + (WaitingForWorld ? "Lade Umgebung …" : "Freier Flug"), help);
        GUI.Label(new Rect(47, bottom + 108, 445, 23), "H / F1  HUD     C  Kollision     ESC  Zurück", help);
        GUI.color = new Color(.025f, .045f, .065f, .86f);
        GUI.DrawTexture(new Rect(28, 20, Mathf.Min(900, Screen.width / scale - 56), 36), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(43, 28, 870, 24), "WASD  Bewegen     Maus  Umschauen     Leertaste / Strg  Höhe     Shift  Turbo     Mausrad  Tempo", help);
        GUI.matrix = matrix; GUI.color = color; GUI.depth = depth;
    }
}
