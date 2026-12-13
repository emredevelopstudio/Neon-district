using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Presentation layer of the private-garage vehicle menu.
//
// GarageVehicleUI stays the single owner of how the menu is requested (TAB,
// E, vehicle-select key, tablet/QA calls) and of the existing vehicle actions
// (enter, direct drive, sale). When it opens, this component takes the
// request over in LateUpdate - before any OnGUI runs - and presents it as a
// full-screen showroom with a camera rig, live vehicle data and the menu. The
// existing actions are executed by handing the request back to
// GarageVehicleUI.PerformAction, so their safety checks are not duplicated.
//
// GarageVehicleUI.cs is hash-pinned by the reference-world build guard, so
// this adapter lives outside Assets/Scripts/OpenWorld on purpose.
[DefaultExecutionOrder(-40)]
public sealed partial class NeonGarageShowroom : MonoBehaviour
{
    // Main list matches the classic garage menu: five buttons plus the round
    // back control. Body parts, tuning and sale are reached through the
    // function symbols of the data panel; the interior through the views.
    public enum Item { Drive, Enter, Data, Compare, Back, BodyMenu, Interior, Doors, Hood, Boot, TuningShop, Sell }
    internal static readonly Item[] MainItems = { Item.Drive, Item.Enter, Item.Data, Item.Compare, Item.Back };
    internal static readonly Item[] BodyItems = { Item.Doors, Item.Hood, Item.Boot, Item.Back };
    private static readonly int ItemCount = System.Enum.GetValues(typeof(Item)).Length;
    private int menu;
    internal Item[] Items => menu == 1 ? BodyItems : MainItems;
    private static NeonGarageShowroom current;
    // While the vehicle menu is visible the walking hints, crosshair and
    // garage notices of the other garage systems stay hidden.
    public static bool HidesGarageHud => current != null && current.isActiveAndEnabled && (current.open || current.near);
    internal int Submenu => menu;

    private PrototypeCarController car;
    private GarageVehicleUI legacy;
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private GarageWorkshopInteractions workshop;
    private VehicleTuning tuning;
    private VillaGarageTransition transition;
    private PrototypeFollowCamera follow;
    private GarageVehicleCollection collection;
    private NeonWorldMap map;
    private NeonGarageShowroomCamera rig;
    private readonly NeonShowroomPad pad = new NeonShowroomPad();

    private bool open, releaseAfterUpdate;
    private string vehicleId, compareId;
    private int selected;
    private bool detail, comparing;
    private string notice;
    private float noticeUntil, openedAt, switchedAt, closedAt = -10f;
    private bool dragging;
    private int viewCycle;
    private readonly List<string> present = new List<string>();
    private readonly Dictionary<string, NeonVehicleSpecSheet.Snapshot> data = new Dictionary<string, NeonVehicleSpecSheet.Snapshot>();
    private readonly Dictionary<string, float> dataAge = new Dictionary<string, float>();
    private readonly List<Behaviour> hiddenNotices = new List<Behaviour>();
    private string targetId;
    private Transform targetTransform;
    private Bounds targetBounds;
    private float targetBoundsAge = -1f;
    private readonly bool[] available = new bool[ItemCount];
    private readonly string[] reasons = new string[ItemCount];
    private float availabilityAge = -1f;

    public bool IsOpen => open;
    public string VehicleId => open || near ? vehicleId : null;
    public bool DetailPage => detail;
    public bool Comparing => comparing;
    public string CompareId => comparing ? compareId : null;
    public Item SelectedItem => Items[Mathf.Clamp(selected, 0, Items.Length - 1)];
    public NeonGarageShowroomCamera Rig => rig;
    public IReadOnlyList<string> PresentVehicles => present;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install() => InstallForScene(SceneManager.GetActiveScene());

    // The start menu reloads the world scene (new game / continue). Install
    // on every load of the open-world scene, like the other garage systems.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SubscribeSceneLoads()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
    }

    private static void SceneLoaded(Scene scene, LoadSceneMode mode) => InstallForScene(scene);

    private static void InstallForScene(Scene scene)
    {
        if (!scene.IsValid() || scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var vehicle in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (vehicle.gameObject.scene == scene && vehicle.GetComponent<NeonGarageShowroom>() == null)
                vehicle.gameObject.AddComponent<NeonGarageShowroom>();
    }

    private void Awake() { car = GetComponent<PrototypeCarController>(); current = this; }

    private void RefreshDependencies()
    {
        if (car == null) car = GetComponent<PrototypeCarController>();
        if (legacy == null) legacy = GetComponent<GarageVehicleUI>();
        if (walker == null) walker = GetComponent<GarageFirstPerson>();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (workshop == null) workshop = GetComponent<GarageWorkshopInteractions>();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        if (transition == null) transition = GetComponent<VillaGarageTransition>();
        if (follow == null) follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (collection == null) collection = FindFirstObjectByType<GarageVehicleCollection>();
        if (map == null) map = FindFirstObjectByType<NeonWorldMap>();
        if (rig == null) rig = GetComponent<NeonGarageShowroomCamera>() ?? gameObject.AddComponent<NeonGarageShowroomCamera>();
    }

    private bool Usable()
    {
        return legacy != null && legacy.isActiveAndEnabled && walker != null && walker.IsOnFoot && walker.VehicleMenuOpen &&
               selection != null && selection.IsInside && !NeonPauseMenu.IsPaused && !NeonDroneMode.IsActive &&
               (map == null || !map.IsOpen) && (tuning == null || !tuning.ShopOpen) &&
               (transition == null || !transition.IsDirectDrivePending) && selection.IsVehicleReachable(vehicleId);
    }

    private void Update()
    {
        RefreshDependencies();
        if (!open) { UpdateProximity(); return; }
        if (!Usable())
        {
            bool stayOnFoot = walker != null && walker.IsOnFoot;
            open = false;
            if (rig != null) rig.End(stayOnFoot && !NeonPauseMenu.IsPaused);
            releaseAfterUpdate = stayOnFoot && walker.VehicleMenuOpen;
            return;
        }
        pad.Poll();
        HandleInput();
        if (open && Time.unscaledTime - availabilityAge > .25f) RefreshAvailability();
    }

    private void RefreshAvailability()
    {
        availabilityAge = Time.unscaledTime;
        for (int i = 0; i < ItemCount; i++) available[i] = Available((Item)i, out reasons[i]);
    }

    internal bool IsAvailable(Item item, out string reason)
    {
        reason = reasons[(int)item];
        return available[(int)item];
    }

    private void LateUpdate()
    {
        RefreshDependencies();
        // Take over any request GarageVehicleUI accepted during this frame.
        if (legacy != null && legacy.IsOpen)
        {
            string requested = legacy.SelectedVehicleId;
            legacy.Close();
            if (walker != null && walker.IsOnFoot && !string.IsNullOrEmpty(requested)) Open(requested);
        }
        if (releaseAfterUpdate)
        {
            releaseAfterUpdate = false;
            if (!open && walker != null && walker.VehicleMenuOpen) walker.SetVehicleMenuOpen(false);
        }
        if (open) Retarget();
        else if (!near && hiddenNotices.Count > 0) ShowDeveloperNotices();
        QuietGarageHud(HidesGarageHud);
    }

    // The QA candidate marker of the world system is a developer overlay;
    // hide it only while this player menu is open and restore it afterwards.
    private void HideDeveloperNotices()
    {
        foreach (var marker in FindObjectsByType<NeonExactNavigationCandidateNotice>(FindObjectsSortMode.None))
            if (marker.enabled && !hiddenNotices.Contains(marker)) { marker.enabled = false; hiddenNotices.Add(marker); }
    }

    private void ShowDeveloperNotices()
    {
        foreach (var marker in hiddenNotices) if (marker != null) marker.enabled = true;
        hiddenNotices.Clear();
    }

    private void Open(string id)
    {
        bool reopen = open;
        near = false; dismissedId = null;
        vehicleId = id;
        open = true;
        releaseAfterUpdate = false;
        walker.SetVehicleMenuOpen(true);
        if (!reopen)
        {
            selected = 0; menu = 0; detail = false; comparing = false; compareId = null;
            openedAt = switchedAt = Time.unscaledTime;
        }
        Camera view = follow != null ? follow.GetComponent<Camera>() : Camera.main;
        if (view == null) view = Camera.main;
        rig.Begin(view, walker.PlayerTransform);
        CollectPresent();
        targetId = null;
        Retarget();
        if (!reopen) rig.SetView(NeonGarageShowroomCamera.View.ThreeQuarter);
        Data(vehicleId, true);
        RefreshAvailability();
        HideDeveloperNotices();
    }

    // Close with an animated return to the walking view (Back / Escape).
    public void Close()
    {
        if (!open) return;
        open = false; dragging = false;
        closedAt = Time.unscaledTime;
        dismissedId = vehicleId;
        if (rig != null) rig.End(true);
        // Keep the walking/menu lock until every Update of this frame ran:
        // the pause menu reads Escape in the same frame.
        releaseAfterUpdate = true;
    }

    private void OnDisable()
    {
        ShowDeveloperNotices();
        QuietGarageHud(false);
        if (!open) return;
        open = false;
        if (rig != null) rig.End(false);
        if (walker != null && walker.VehicleMenuOpen) walker.SetVehicleMenuOpen(false);
    }

    // ---------------- input ----------------
    private void HandleInput()
    {
        bool up = Input.GetKeyDown(KeyCode.UpArrow) || pad.Vertical < 0;
        bool down = Input.GetKeyDown(KeyCode.DownArrow) || pad.Vertical > 0;
        int horizontal = (Input.GetKeyDown(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKeyDown(KeyCode.LeftArrow) ? 1 : 0) + pad.Horizontal;
        bool accept = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || pad.Pressed(NeonShowroomPad.A);
        bool back = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab) || pad.Pressed(NeonShowroomPad.B);

        if (back) { Back(); return; }
        if (up) Move(-1);
        if (down) Move(1);
        if (horizontal != 0) Horizontal(horizontal);
        if (accept) Activate(SelectedItem);

        if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShowroomFront)) SetView(NeonGarageShowroomCamera.View.Front);
        if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShowroomRear)) SetView(NeonGarageShowroomCamera.View.Rear);
        if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShowroomAngle)) SetView(NeonGarageShowroomCamera.View.ThreeQuarter);
        if (Input.GetKeyDown(KeyCode.Alpha4)) SetView(NeonGarageShowroomCamera.View.Side);
        if (Input.GetKeyDown(KeyCode.Alpha5)) Activate(Item.Interior);
        // Same keys as the workshop presentation controls.
        if (Input.GetKeyDown(KeyCode.F1)) Activate(Item.Doors);
        if (Input.GetKeyDown(KeyCode.F2)) Activate(Item.Hood);
        if (Input.GetKeyDown(KeyCode.F3)) Activate(Item.Boot);
        if (pad.Pressed(NeonShowroomPad.Y)) CycleView();
        if (pad.Pressed(NeonShowroomPad.X)) Activate(Item.Data);

        // Mouse: right drag anywhere or left drag on free screen space rotates;
        // the wheel zooms. Gamepad: right stick rotates, triggers zoom.
        if (Input.GetMouseButtonDown(0)) dragging = !PointerOverPanel(Input.mousePosition);
        if (!Input.GetMouseButton(0)) dragging = false;
        float sensitivity = 2.4f * NeonGameSettings.LookSensitivity;
        if (Input.GetMouseButton(1) || dragging)
            rig.Orbit(Input.GetAxis("Mouse X") * sensitivity, -Input.GetAxis("Mouse Y") * sensitivity * .7f);
        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(scroll) > .001f && !PointerOverPanel(Input.mousePosition)) rig.Zoom(Mathf.Exp(-scroll * 1.3f));
        float dt = Time.unscaledDeltaTime;
        if (pad.Look.sqrMagnitude > .0001f) rig.Orbit(pad.Look.x * 140f * dt, -pad.Look.y * 70f * dt);
        if (Mathf.Abs(pad.Zoom) > .01f) rig.Zoom(Mathf.Exp(pad.Zoom * 1.4f * dt));
    }

    private void Move(int direction)
    {
        selected = (selected + direction + Items.Length) % Items.Length;
    }

    internal void Select(Item item)
    {
        if (System.Array.IndexOf(MainItems, item) >= 0 && item != Item.Back) menu = 0;
        else if (System.Array.IndexOf(BodyItems, item) >= 0 && item != Item.Back) menu = 1;
        int index = System.Array.IndexOf(Items, item);
        if (index >= 0) selected = index;
    }

    private void OpenMenu(int next)
    {
        menu = next; selected = 0;
    }

    private void Horizontal(int direction)
    {
        switch (SelectedItem)
        {
            case Item.Compare: CycleCompare(direction); break;
            default: break;
        }
    }

    private void Back()
    {
        if (open && rig.CurrentView == NeonGarageShowroomCamera.View.Interior) { SetView(NeonGarageShowroomCamera.View.ThreeQuarter); return; }
        if (menu != 0) { menu = 0; selected = 0; return; }
        if (!open) { dismissedId = vehicleId; EndProximity(); return; }
        if (comparing) { comparing = false; return; }
        if (detail) { detail = false; return; }
        Close();
    }

    internal void SetView(NeonGarageShowroomCamera.View next)
    {
        if (next == NeonGarageShowroomCamera.View.Interior) { Activate(Item.Interior); return; }
        rig.SetView(next);
    }

    private void CycleView()
    {
        var order = new[] { NeonGarageShowroomCamera.View.ThreeQuarter, NeonGarageShowroomCamera.View.Front,
            NeonGarageShowroomCamera.View.Side, NeonGarageShowroomCamera.View.Rear, NeonGarageShowroomCamera.View.Interior };
        viewCycle = (System.Array.IndexOf(order, rig.CurrentView) + 1) % order.Length;
        if (order[viewCycle] == NeonGarageShowroomCamera.View.Interior && !InteriorReady()) viewCycle = 0;
        SetView(order[viewCycle]);
    }

    private bool InteriorReady() => vehicleId == selection.ActiveVehicleId && rig.InteriorAvailable;

    // ---------------- actions ----------------
    internal bool Available(Item item, out string reason)
    {
        reason = null;
        bool active = selection != null && vehicleId == selection.ActiveVehicleId;
        bool lift = workshop != null && (workshop.LiftRaised || workshop.LiftMoving);
        switch (item)
        {
            case Item.Drive:
                if (transition == null) { reason = "Direktausfahrt nicht verfügbar"; return false; }
                if (!transition.CanPrepareDirectDrive(vehicleId, out reason))
                { if (string.IsNullOrEmpty(reason)) reason = "Direktausfahrt nicht verfügbar"; return false; }
                return true;
            case Item.Enter:
                if (lift) { reason = "Hebebühne zuerst mit " + NeonInputBindings.Label(NeonInputBindings.Action.Lift) + " absenken"; return false; }
                return true;
            case Item.Interior:
                if (follow == null) { reason = "Keine Innenraumkamera verfügbar"; return false; }
                if (!active && lift) { reason = "Hebebühne zuerst absenken"; return false; }
                if (active && follow.ForceChaseView) { reason = "Für dieses Modell gibt es keine Innenraumkamera"; return false; }
                if (!active) reason = "Wählt dieses Fahrzeug als aktives Fahrzeug aus";
                return true;
            case Item.Data: return true;
            case Item.BodyMenu:
                if (!active) { reason = "Türen, Haube und Kofferraum nur am aktiven Fahrzeug"; return false; }
                if (workshop == null || (!workshop.DoorsAvailable && !workshop.HoodAvailable && !workshop.BootAvailable)) { reason = "Keine beweglichen Karosserieteile"; return false; }
                return true;
            case Item.TuningShop:
                reason = "Tuning und Anpassung gibt es in der Tuning-Werkstatt";
                return false;
            case Item.Doors:
                if (!active) { reason = "Nur am aktiven Fahrzeug (Innenraum ansehen wählt es aus)"; return false; }
                if (workshop == null || !workshop.DoorsAvailable) { reason = "Türen lassen sich hier nicht öffnen"; return false; }
                return true;
            case Item.Hood:
                if (!active) { reason = "Nur am aktiven Fahrzeug (Innenraum ansehen wählt es aus)"; return false; }
                if (workshop == null || !workshop.HoodAvailable) { reason = "Keine bewegliche Motorhaube"; return false; }
                return true;
            case Item.Boot:
                if (!active) { reason = "Nur am aktiven Fahrzeug (Innenraum ansehen wählt es aus)"; return false; }
                if (workshop == null || !workshop.BootAvailable) { reason = "Kein beweglicher Kofferraum"; return false; }
                return true;
            case Item.Compare:
                if (collection == null || collection.OwnedVehicleIds.Count < 2) { reason = "Mindestens zwei eigene Fahrzeuge nötig"; return false; }
                return true;
            case Item.Sell:
                if (NeonVillaPresence.Active != null) { reason = "Im Mehrspieler-Besuch nicht verfügbar"; return false; }
                return true;
            default: return true;
        }
    }

    internal void Activate(Item item)
    {
        if (!Interactive) return;
        Select(item);
        availabilityAge = -1f;
        if (!Available(item, out string reason))
        {
            Notice(reason);
            return;
        }
        switch (item)
        {
            case Item.Drive: HandOff(1); break;
            case Item.Enter: HandOff(0); break;
            case Item.Interior: if (EnsurePresentation()) ToggleInterior(); break;
            case Item.Data: if (!EnsurePresentation()) break; detail = !detail; if (detail) comparing = false; break;
            case Item.Compare: if (!EnsurePresentation()) break; if (!comparing) StartCompare(); else CycleCompare(1); break;
            case Item.BodyMenu: OpenMenu(1); break;
            case Item.Doors: ToggleBody(0); break;
            case Item.Hood: ToggleBody(1); break;
            case Item.Boot: ToggleBody(2); break;
            case Item.Sell: HandOff(4); break;
            case Item.Back: Back(); break;
        }
    }

    // The existing GarageVehicleUI action performs the real work and keeps
    // its own checks; a failure reopens the menu, which this layer re-takes.
    private void HandOff(int legacyAction)
    {
        string id = vehicleId;
        open = false; dragging = false;
        if (near) { dismissedId = id; EndProximity(); }
        rig.End(false);
        if (legacy != null && legacy.TryOpenTarget(id))
        {
            legacy.PerformAction(legacyAction);
            return;
        }
        Open(id);
        Notice("Aktion gerade nicht verfügbar");
    }

    private void ToggleInterior()
    {
        if (rig.CurrentView == NeonGarageShowroomCamera.View.Interior) { rig.SetView(NeonGarageShowroomCamera.View.ThreeQuarter); return; }
        if (vehicleId != selection.ActiveVehicleId)
        {
            if (!selection.TrySelect(vehicleId)) { Notice("Fahrzeugauswahl nicht möglich · Fahrzeugbereich prüfen"); return; }
            targetId = null; Retarget();
            Data(vehicleId, true);
            Notice(NeonVehicleSpecSheet.FullName(vehicleId) + " ist jetzt dein aktives Fahrzeug");
        }
        if (!rig.InteriorAvailable) { Notice("Für dieses Modell gibt es keine Innenraumkamera"); return; }
        rig.SetView(NeonGarageShowroomCamera.View.Interior);
    }

    private void ToggleBody(int slot)
    {
        if (workshop == null) return;
        bool done = slot == 0 ? workshop.DoorsAvailable && workshop.TryToggleDoors() :
                    slot == 1 ? workshop.HoodAvailable && workshop.TryToggleHood() :
                                workshop.BootAvailable && workshop.TryToggleBoot();
        if (!done) Notice(slot == 0 ? "Türen lassen sich gerade nicht bewegen" : slot == 1 ? "Keine bewegliche Motorhaube" : "Kein beweglicher Kofferraum");
    }

    private void StartCompare()
    {
        comparing = true; detail = false;
        compareId = null;
        CycleCompare(1);
    }

    private void CycleCompare(int direction)
    {
        if (collection == null) return;
        var owned = collection.OwnedVehicleIds;
        if (owned.Count < 2) return;
        if (!comparing) { comparing = true; detail = false; }
        int start = compareId != null ? IndexOf(owned, compareId) : IndexOf(owned, vehicleId);
        for (int k = 1; k <= owned.Count; k++)
        {
            string next = owned[((start + direction * k) % owned.Count + owned.Count) % owned.Count];
            if (next != vehicleId && NeonVehicleSpecSheet.HasSeries(next)) { compareId = next; Data(next, true); return; }
        }
    }

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (int i = 0; i < list.Count; i++) if (list[i] == value) return i;
        return 0;
    }

    // ---------------- vehicles in this garage ----------------
    private void CollectPresent()
    {
        present.Clear();
        if (selection == null) return;
        var places = new List<KeyValuePair<string, Vector3>>();
        if (!string.IsNullOrEmpty(selection.ActiveVehicleId)) places.Add(new KeyValuePair<string, Vector3>(selection.ActiveVehicleId, transform.position));
        if (collection != null)
            foreach (string id in collection.OwnedVehicleIds)
            {
                if (id == selection.ActiveVehicleId) continue;
                var display = GameObject.Find("Villa parked - " + id);
                if (display != null) places.Add(new KeyValuePair<string, Vector3>(id, display.transform.position));
            }
        // Row-wise garage order so left/right steps to the neighbouring bay.
        places.Sort((a, b) =>
        {
            int row = Mathf.RoundToInt(a.Value.z / 2.5f).CompareTo(Mathf.RoundToInt(b.Value.z / 2.5f));
            return row != 0 ? row : a.Value.x.CompareTo(b.Value.x);
        });
        foreach (var p in places) present.Add(p.Key);
    }

    private Transform ResolveTransform(string id)
    {
        if (selection != null && id == selection.ActiveVehicleId) return transform;
        var display = GameObject.Find("Villa parked - " + id);
        return display != null ? display.transform : null;
    }

    private void Retarget()
    {
        if (rig == null || string.IsNullOrEmpty(vehicleId)) return;
        bool chassis = selection != null && vehicleId == selection.ActiveVehicleId;
        if (targetId != vehicleId || targetTransform == null || (chassis && targetTransform != transform) || (!chassis && targetTransform == transform))
        {
            targetId = vehicleId;
            targetTransform = ResolveTransform(vehicleId);
            targetBoundsAge = -1f;
        }
        if (targetTransform == null) return;
        if (targetBoundsAge < 0f || Time.unscaledTime - targetBoundsAge > 1f)
        {
            targetBoundsAge = Time.unscaledTime;
            targetBounds = MeasureBounds(targetTransform, chassis);
        }
        bool interior = chassis && follow != null && !follow.ForceChaseView;
        rig.SetTarget(targetTransform, targetBounds, interior, follow != null ? follow.DriverEyeLocal : Vector3.zero);
    }

    private Bounds MeasureBounds(Transform vehicle, bool chassis)
    {
        if (!chassis)
        {
            var box = vehicle.GetComponent<BoxCollider>();
            if (box != null) return new Bounds(box.center, box.size);
        }
        Transform visual = chassis ? vehicle.Find("Selected car - " + vehicleId) : vehicle;
        if (visual == null || !visual.gameObject.activeInHierarchy) visual = vehicle.Find("Imported BMW (visual)");
        if (visual == null) visual = vehicle;
        bool found = false;
        Bounds local = default;
        foreach (Renderer r in visual.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            Bounds world = r.bounds;
            for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
            {
                Vector3 p = vehicle.InverseTransformPoint(world.center + Vector3.Scale(world.extents, new Vector3(x, y, z)));
                if (!found) { local = new Bounds(p, Vector3.zero); found = true; } else local.Encapsulate(p);
            }
        }
        if (!found || local.size.sqrMagnitude < .01f || local.size.z > 8f) local = new Bounds(new Vector3(0f, -.1f, 0f), new Vector3(2f, 1.3f, 4.6f));
        return local;
    }

    // ---------------- data ----------------
    internal NeonVehicleSpecSheet.Snapshot Data(string id, bool force = false)
    {
        if (string.IsNullOrEmpty(id)) return null;
        float now = Time.unscaledTime;
        if (force || !data.TryGetValue(id, out var snapshot) || !dataAge.TryGetValue(id, out float age) || now - age > 1.5f)
        {
            snapshot = NeonVehicleSpecSheet.Read(id);
            data[id] = snapshot; dataAge[id] = now;
        }
        return snapshot;
    }

    private void Notice(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        notice = text; noticeUntil = Time.unscaledTime + 4.5f;
    }

}
