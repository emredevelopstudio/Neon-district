#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// A showroom selection uses the existing driving chassis for every visual model.
// This is intentionally a shared prototype handling model, not unique physics.
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed class VillaVehicleSelection : MonoBehaviour
{
    private const string ActiveKey = "NeonDistrict.Garage.ActiveVehicle.v1";
    private const string ResourceFolder = "GarageVehicles/";
    private static GameObject f82GraphicsAsset;
    private readonly Dictionary<string, GameObject> parked = new Dictionary<string, GameObject>();
    private readonly Dictionary<Renderer, bool> occludedGarageRenderers = new Dictionary<Renderer, bool>();
    private readonly Dictionary<string, Vector3> assignedPlaces = new Dictionary<string, Vector3>();
    private readonly Dictionary<string, Quaternion> assignedRotations = new Dictionary<string, Quaternion>();
    private GarageVehicleCollection collection;
    private GarageFirstPerson walker;
    private PrototypeFollowCamera follow;
    private Rigidbody body;
    private Transform originalModel;
    private GameObject substitute;
    private bool inside;
    private string garageHome=NeonVillaGarageStorage.PrimaryHomeId;
    private Vector3[] garagePlaces;
    private string activeId = "bmw";
    private string raceOriginalId;
    public bool RaceSelectionActive => raceOriginalId != null;
    private string message;
    private float messageUntil;
    public string ActiveVehicleId => activeId;
    internal string CheckpointVehicleId => raceOriginalId ?? activeId;
    public int ParkedCount => parked.Count;
    public bool IsInside => inside;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SubscribeSceneLoads()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }

    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var controller in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (controller.gameObject.scene == scene && controller.GetComponent<VillaVehicleSelection>() == null)
                controller.gameObject.AddComponent<VillaVehicleSelection>();
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        walker = GetComponent<GarageFirstPerson>();
        follow = FindFirstObjectByType<PrototypeFollowCamera>();
        originalModel = transform.Find("Imported BMW (visual)");
        string saved = PlayerPrefs.GetString(ActiveKey, "bmw");
        if (saved == "gtr")
        {
            if (Application.isEditor || !NeonSaveSystem.IsDiagnosticRun) { PlayerPrefs.SetString(ActiveKey, "bmw"); PlayerPrefs.Save(); }
            saved = "bmw";
        }
        if (saved != "bmw" && LoadVisualAsset(saved) != null)
            ApplyModel(saved);
        else if (saved == "bmw" && LoadVisualAsset("bmw") != null)
            ApplyModelInternal("bmw", false);
    }

    public void EnterInterior(GarageVehicleCollection vehicles, Vector3[] places, Quaternion[] rotations = null, IReadOnlyList<string> preferredVehicles = null,string propertyId=NeonVillaGarageStorage.PrimaryHomeId)
    {
        collection = vehicles;
        garageHome=propertyId;garagePlaces=(Vector3[])places.Clone();
        inside = true;
        assignedPlaces.Clear();
        assignedRotations.Clear();
        var available = new List<string>();
        IEnumerable<string> candidates = NeonVillaGarageStorage.Plan(garageHome,collection.OwnedVehicleIds,activeId,places.Length,preferredVehicles);
        foreach (string id in candidates)
        {
            if (string.IsNullOrEmpty(id) || available.Contains(id)) continue;
            bool owned = false; foreach (string existing in collection.OwnedVehicleIds) if (existing == id) { owned = true; break; }
            if (!owned) continue;
            if (id != "bmw" && LoadVisualAsset(id) == null) continue;
            available.Add(id);
        }
        if (preferredVehicles != null && !available.Contains(activeId)) available.Add(activeId);
        // A collection can grow beyond the number of bays. Keep the active
        // vehicle accessible even when it appears later in the saved list.
        int activeIndex = available.IndexOf(activeId);
        if (places.Length > 0 && activeIndex >= places.Length)
        {
            available.RemoveAt(activeIndex);
            available.Insert(places.Length - 1, activeId);
        }
        for (int i = 0; i < available.Count && i < places.Length; i++)
        {
            assignedPlaces.Add(available[i], places[i]);
            assignedRotations.Add(available[i], rotations != null && i < rotations.Length ? rotations[i] : VillaInteriorEnvironment.ParkingRotation(i));
        }
        // Do not silently replace or save an unavailable active vehicle.
        // The transition checks this assignment and cancels entry safely.
        if (!assignedPlaces.ContainsKey(activeId)) return;
        RefreshParked();
    }

    public void CommitGarageArrival()
    {
        if(NeonVillaPresence.Active != null || !inside || collection==null || garagePlaces==null)return;
        var visible=new List<string>();foreach(Vector3 place in garagePlaces)foreach(var entry in assignedPlaces)
            if((entry.Value-place).sqrMagnitude<.001f){visible.Add(entry.Key);break;}
        NeonVillaGarageStorage.Commit(garageHome,visible,collection.OwnedVehicleIds);
    }

    public void LeaveInterior()
    {
        inside = false;
        ClearParked();
        assignedPlaces.Clear();
        assignedRotations.Clear();
    }

    // The selected chassis and its display-only neighbours share this same
    // per-vehicle assignment; the active car occupies its own reserved bay.
    public bool TryGetActiveParkingPosition(out Vector3 position)
    {
        return TryGetActiveParkingPose(out position, out _);
    }

    public bool TryGetActiveParkingPose(out Vector3 position, out Quaternion rotation)
    {
        if (inside && assignedPlaces.TryGetValue(activeId, out Vector3 place) &&
            assignedRotations.TryGetValue(activeId, out rotation))
        {
            position = new Vector3(place.x, place.y + .76f, place.z);
            return true;
        }
        position = Vector3.zero;
        rotation = Quaternion.identity;
        return false;
    }

    private void Update()
    {
        // The workshop may create its BMW door pivots in a later Start callback.
        bool legacyBmw = activeId == "bmw" && substitute == null;
        SetDoorVisibility(legacyBmw);
        SetBmwWheelVisibility(legacyBmw);
        SetBmwCockpitVisibility(legacyBmw);
        if (walker == null) walker = GetComponent<GarageFirstPerson>();
        UpdateGarageOcclusion();
        if (!inside || walker == null || !walker.IsOnFoot || walker.PlayerTransform == null || walker.VehicleMenuOpen) return;
        var tuning = GetComponent<VehicleTuning>();
        if (tuning != null && tuning.ShopOpen) return;
        if (!NeonInputBindings.GetDown(NeonInputBindings.Action.SelectVehicle)) return;
        var vehicleUI = GetComponent<GarageVehicleUI>();
        if (vehicleUI != null && vehicleUI.isActiveAndEnabled) walker.TryOpenVisibleVehicle();
        else TrySelectNearest();
    }

    private void UpdateGarageOcclusion()
    {
        if (!inside || garageHome != NeonVillaGarageStorage.PrimaryHomeId ||
            walker == null || !walker.IsOnFoot || walker.PlayerTransform == null)
        {
            RestoreGarageRenderers();
            return;
        }
        Vector3 feet = walker.PlayerTransform.position;
        Vector3 room = VillaInteriorEnvironment.WorldToLocal(feet);
        // The upper house's solid floor hides the garage fleet. Keep the
        // stair opening, exterior and lower landing on the normal render path.
        bool behindFloor = room.y >= VillaInteriorEnvironment.HouseElevation - .15f &&
            Mathf.Abs(room.x) < 11.2f && room.z > 16f && room.z < 31.6f &&
            !(room.x > 3.5f && room.x < 9.6f && room.z < 25.5f) &&
            !VillaInteriorEnvironment.IsStairConnectorPosition(feet);
        if (!behindFloor)
        {
            RestoreGarageRenderers();
            return;
        }
        if (occludedGarageRenderers.Count != 0) return;
        foreach (var holder in parked.Values)
            if (holder != null) OccludeGarageModel(holder.transform);
        OccludeGarageModel(substitute != null ? substitute.transform : originalModel);
    }

    private void OccludeGarageModel(Transform model)
    {
        if (model == null) return;
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            occludedGarageRenderers.Add(renderer, renderer.forceRenderingOff);
            renderer.forceRenderingOff = true;
        }
    }

    private void RestoreGarageRenderers()
    {
        foreach (var entry in occludedGarageRenderers)
            if (entry.Key != null) entry.Key.forceRenderingOff = entry.Value;
        occludedGarageRenderers.Clear();
    }

    private void OnDisable() => RestoreGarageRenderers();

    private string NearestParked()
    {
        string nearest = null;
        float best = 3.8f * 3.8f;
        foreach (var item in parked)
        {
            if (item.Value == null) continue;
            Vector3 delta = item.Value.transform.position - walker.PlayerTransform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < best) { best = delta.sqrMagnitude; nearest = item.Key; }
        }
        return nearest;
    }

    // Used by the showroom menu: choose the closest reachable car, including
    // the active chassis. A parked display must be selected before entering.
    public bool TryGetNearbyVehicle(out string id)
    {
        id = null;
        if (!inside || walker == null || !walker.IsOnFoot || walker.PlayerTransform == null) return false;
        Vector3 player = walker.PlayerTransform.position;
        Vector3 activeDelta = transform.position - player;
        activeDelta.y = 0f;
        float best = 3.2f * 3.2f;
        if (activeDelta.sqrMagnitude < best)
        {
            best = activeDelta.sqrMagnitude;
            id = activeId;
        }
        foreach (var item in parked)
        {
            if (item.Value == null) continue;
            Vector3 delta = item.Value.transform.position - player;
            delta.y = 0f;
            float distance = delta.sqrMagnitude;
            if (distance < 3.1f * 3.1f && distance < best)
            {
                best = distance;
                id = item.Key;
            }
        }
        return id != null;
    }

    // Resolve an actual collider belonging to a reachable vehicle in this garage.
    public bool TryGetVehicleForCollider(Collider hit, out string id)
    {
        id = null;
        if (hit == null || !inside || walker == null || !walker.IsOnFoot || walker.PlayerTransform == null) return false;
        Transform target = hit.transform;
        if ((target == transform || target.IsChildOf(transform)) && IsVehicleReachable(activeId))
        { id = activeId; return true; }
        foreach (var item in parked)
        {
            if (item.Value != null && (target == item.Value.transform || target.IsChildOf(item.Value.transform)) &&
                IsVehicleReachable(item.Key)) { id = item.Key; return true; }
        }
        return false;
    }

    public bool IsVehicleReachable(string id)
    {
        if (!inside || walker == null || !walker.IsOnFoot || walker.PlayerTransform == null || string.IsNullOrEmpty(id)) return false;
        Vector3 point;
        float radius;
        if (id == activeId) { point = transform.position; radius = 3f; }
        else if (parked.TryGetValue(id, out GameObject display) && display != null)
        { point = display.transform.position; radius = 3f; }
        else return false;
        Vector3 delta = point - walker.PlayerTransform.position;
        if (Mathf.Abs(delta.y) > 2f) return false;
        delta.y = 0f;
        return delta.sqrMagnitude < radius * radius;
    }

    internal void RemoveParkedVehicle(string id)
    {
        assignedPlaces.Remove(id);
        assignedRotations.Remove(id);
        if (!parked.Remove(id, out GameObject display) || display == null) return;
        display.SetActive(false);
        Destroy(display);
    }

    public bool TryGetReachableVehiclePoint(string id, out Vector3 point)
    {
        point = Vector3.zero;
        if (!IsVehicleReachable(id)) return false;
        if (id == activeId) { point = transform.position + Vector3.up * .35f; return true; }
        if (!parked.TryGetValue(id, out GameObject display) || display == null) return false;
        var box = display.GetComponent<Collider>();
        point = box != null ? box.bounds.center : display.transform.position + Vector3.up;
        return true;
    }

    // Select only a parked car the player can actually reach. The active
    // car wins if both happen to be within interaction range and it is closer.
    public bool TrySelectNearest()
    {
        if (!inside || walker == null || !walker.IsOnFoot || walker.PlayerTransform == null) return false;
        string nearest = NearestParked();
        if (nearest == null || !parked.TryGetValue(nearest, out GameObject display) || display == null) return false;
        Vector3 player = walker.PlayerTransform.position;
        Vector3 displayDelta = display.transform.position - player;
        Vector3 carDelta = transform.position - player;
        displayDelta.y = carDelta.y = 0f;
        if (displayDelta.sqrMagnitude >= 3.1f * 3.1f) return false;
        if (carDelta.sqrMagnitude < 3.2f * 3.2f && carDelta.sqrMagnitude <= displayDelta.sqrMagnitude) return false;
        return TrySelect(nearest);
    }

    public bool TrySelect(string id) => (NeonVillaPresence.Active == null || NeonVillaPresence.CanSelectVehicle(id)) &&
        TrySelect(id, NeonVillaPresence.Active == null);

    private bool TrySelect(string id, bool persist)
    {
        if (!inside || walker == null || !walker.IsOnFoot || !assignedPlaces.TryGetValue(id, out Vector3 place) || id == activeId) return false;
        var workshop = GetComponent<GarageWorkshopInteractions>();
        if (workshop != null && workshop.LiftRaised) { Say("Zuerst die Hebebühne absenken"); return false; }
        if (!ApplyModelInternal(id, persist)) { Say("Fahrzeugmodell nicht verfügbar"); return false; }
        // Parked displays are closed models. Do not carry an open BMW door
        // state across a vehicle swap and reveal it unexpectedly on return.
        if (workshop != null) workshop.CloseDoors();
        // Swap the active chassis to the chosen bay. Its former vehicle occupies
        // its own reserved space, keeping the central entrance aisle clear.
        var car = GetComponent<PrototypeCarController>();
        if (car != null) { car.ResetDrivetrainForVehicleSelection(); car.EngineRunning = true; }
        var lights = GetComponent<NeonVehicleLightingSystem>();
        if (lights != null) lights.ResetForVehicleSelection();
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = new Vector3(place.x, place.y + .76f, place.z);
        body.rotation = assignedRotations[id];
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        RefreshParked();
        Say(DisplayName(id) + " · " + NeonVehiclePerformance.Saved(id).Label + " · TAB für Fahrzeugaktionen");
        return true;
    }

    // The wall tablet can select any owned, available model, including one
    // beyond the visible bays. It replaces only the active bay in that case.
    public bool CanSelectFromTablet(string id)
    {
        if(!inside || collection==null || walker==null || !walker.IsOnFoot || string.IsNullOrEmpty(id))return false;
        bool owned=false;foreach(string item in collection.OwnedVehicleIds)if(item==id){owned=true;break;}
        if(!owned)return false;
        return id==activeId || LoadVisualAsset(id)!=null || (id=="bmw" && originalModel!=null);
    }

    public bool TrySelectFromTablet(string id) => TrySelectFromTablet(id, NeonVillaPresence.Active == null);

    internal bool TrySelectOnlineVehicle(string id) => TrySelectFromTablet(id, false);

    private bool TrySelectFromTablet(string id, bool persist)
    {
        if(!CanSelectFromTablet(id))return false;
        if(id==activeId)return true;
        if (assignedPlaces.ContainsKey(id))
        {
            if (!TrySelect(id, persist)) return false;
        }
        else
        {
            string previous = activeId;
            if (!assignedPlaces.TryGetValue(previous,out Vector3 place) ||
                !assignedRotations.TryGetValue(previous,out Quaternion rotation)) return false;
            assignedPlaces[id] = place;
            assignedRotations[id] = rotation;
            if (!TrySelect(id, persist))
            {
                assignedPlaces.Remove(id);
                assignedRotations.Remove(id);
                return false;
            }
            assignedPlaces.Remove(previous);
            assignedRotations.Remove(previous);
            RefreshParked();
        }
        if (persist)
        {
            CommitGarageArrival();
            NeonSaveSystem.SaveGarageArrival();
        }
        return true;
    }

    // The racing session must never replace the persistent garage choice.
    // A process restart therefore still restores the original road car.
    public bool BeginRaceSelection()
    {
        if (NeonPrologueData.Pending || RaceSelectionActive || inside) return false;
        raceOriginalId = activeId;
        return true;
    }

    public bool CanSelectRaceVehicle(string id, GarageVehicleCollection vehicles)
    {
        if (vehicles == null || string.IsNullOrEmpty(id)) return false;
        bool owned = false;
        foreach (string candidate in vehicles.OwnedVehicleIds) if (candidate == id) { owned = true; break; }
        if (!owned) return false;
        return id == "bmw" ? originalModel != null : LoadVisualAsset(id) != null;
    }
    public bool TrySelectRaceVehicle(string id, GarageVehicleCollection vehicles)
    {
        if (!RaceSelectionActive || CustomerLoanActive || !CanSelectRaceVehicle(id, vehicles)) return false;
        if (id == activeId) return true;
        if (!ApplyModelInternal(id, false)) return false;
        var car = GetComponent<PrototypeCarController>();
        if (car != null) car.ResetDrivetrainForVehicleSelection();
        var lights = GetComponent<NeonVehicleLightingSystem>();
        if (lights != null) lights.ResetForVehicleSelection();
        return true;
    }

    internal bool TryRestoreOnlineVehicle(string id, GarageVehicleCollection vehicles)
    {
        if (inside || RaceSelectionActive || !NeonVillaPresence.CanSelectVehicle(id) || !CanSelectRaceVehicle(id, vehicles))
            return false;
        if (id == activeId) return true;
        if (!ApplyModelInternal(id, false)) return false;
        GetComponent<PrototypeCarController>()?.ResetDrivetrainForVehicleSelection();
        GetComponent<NeonVehicleLightingSystem>()?.ResetForVehicleSelection();
        return true;
    }

    public bool EndRaceSelection()
        => !CustomerLoanActive && RestoreOriginalSelection();

    private bool RestoreOriginalSelection()
    {
        if (!RaceSelectionActive) return true;
        if (activeId != raceOriginalId && !ApplyModelInternal(raceOriginalId, false)) return false;
        raceOriginalId = null;
        var car = GetComponent<PrototypeCarController>();
        if (car != null) car.ResetDrivetrainForVehicleSelection();
        return true;
    }

    private bool ApplyModel(string id) => ApplyModelInternal(id, true);

    internal bool TrySelectPrologueCar(string id) => TrySelectTemporaryCar(id);

    internal bool CustomerLoanActive { get; private set; }

    internal bool BeginCustomerLoan(string id)
    {
        if (NeonPrologueData.Stage == NeonPrologueData.Phase.Shopping)
        {
            if (RaceSelectionActive || inside || activeId != NeonPrologueData.LoanModel) return false;
            raceOriginalId = activeId;
        }
        else if (!BeginRaceSelection()) return false;
        CustomerLoanActive = true;
        if (TrySelectTemporaryCar(id)) return true;
        CustomerLoanActive = false;
        raceOriginalId = null;
        return false;
    }

    internal bool EndCustomerLoan()
    {
        if (!CustomerLoanActive) return true;
        if (!RestoreOriginalSelection()) return false;
        CustomerLoanActive = false;
        return true;
    }

    private bool TrySelectTemporaryCar(string id)
    {
        if (id != activeId && !ApplyModelInternal(id, false)) return false;
        GetComponent<PrototypeCarController>()?.ResetDrivetrainForVehicleSelection();
        return true;
    }

    internal void HidePrologueCar()
    {
        if (substitute != null) substitute.SetActive(false);
    }

    private bool ApplyModelInternal(string id, bool persist)
    {
        GameObject next = null;
        GameObject asset = LoadVisualAsset(id);
        bool useGts = id == "bmw" && asset != null;
        // Keep the previous BMW as a fallback if the replacement cannot load.
        if (id == "bmw" && !useGts && originalModel == null) return false;
        if (id != "bmw" || useGts)
        {
            if (asset == null) return false;
            next = CreateModel(asset, -.7f, "Selected car - " + id, id);
            if (next == null) return false;
            if (id == "nissan_gtr_r35_nismo") NissanGtrCiasnyCabin.AlignBody(next, -.7f);
            next.transform.SetParent(transform, false);
            // Configure collision geometry before wheel visual pivots are bound.
            var controller = GetComponent<PrototypeCarController>();
            if (controller != null) controller.ApplyVehicleProfileGeometry(id);
            if (id == GarageVehicleCollection.E46Id && controller != null)
                next.AddComponent<BmwM3E46WheelVisuals>().Configure(controller);
            if (useGts)
            {
                next.AddComponent<E92GtsVisuals>().Configure(controller);
                next.AddComponent<E92GtsLightVisuals>().Configure(GetComponent<NeonVehicleLightingSystem>());
                next.AddComponent<E92GtsGlass>().Configure();
                next.AddComponent<E92GtsDashboard>().Configure(controller);
            }
            if (id == "c63_coupe")
            {
                next.AddComponent<C63WheelVisuals>().Configure(GetComponent<PrototypeCarController>());
                // Lower the body only after the four wheel groups have been detached.
                // Their collider-driven positions stay unchanged, closing the wheel gap.
                if (next.transform.Find("C63 steering pivot 1") != null && next.transform.childCount > 0)
                    next.transform.GetChild(0).localPosition += Vector3.down * .06f;
                next.AddComponent<C63SteeringWheelVisuals>().Configure(GetComponent<PrototypeCarController>());
                next.AddComponent<C63DashboardVisuals>().Configure(GetComponent<PrototypeCarController>());
                next.AddComponent<C63CockpitGlass>().Configure(follow);
            }
            if (id == "bmw_m4_f82")
            {
                next.AddComponent<F82VorsteinerVisuals>().Configure(GetComponent<PrototypeCarController>());
                next.AddComponent<F82DashboardVisuals>().Configure(controller);
            }
            if (id == "ferrari_laferrari") next.AddComponent<FerrariLaFerrariVisuals>().Configure(controller);
            if (id == MercedesAmgGt63Visuals.Id)
            {
                next.AddComponent<MercedesAmgGt63Visuals>().Configure(controller, GetComponent<NeonVehicleLightingSystem>());
                if (GetComponent<MercedesAmgGt63EngineAudio>() == null) gameObject.AddComponent<MercedesAmgGt63EngineAudio>();
                MercedesAmgGt63Exhaust.Ensure(gameObject);
            }
            if (id == "porsche_911_gt3_rs_992")
            {
                next.AddComponent<PorscheGt3RsVisuals>().Configure(controller);
                next.AddComponent<PorscheGt3RsAero>().Configure(controller);
                var cockpit = next.AddComponent<PorscheGt3RsCockpit>(); cockpit.Configure(controller);
                next.AddComponent<NeonTwoCarCockpitControls>().ConfigureGt3Rs(controller, cockpit.SetPage);
            }
            if (id == "bugatti_chiron") next.AddComponent<ChironVehicleVisuals>().Configure(controller);
            if (id == "bmw_m5_f90")
            {
                next.GetComponent<M5OutpistonVisuals>().Configure(controller, GetComponent<NeonVehicleLightingSystem>());
            }
            if (id == "nissan_skyline_rb26")
                next.GetComponent<SkylineNeuVisuals>().Configure(controller);
            if (id == "toyota_supra_a80")
            {
                next.AddComponent<ToyotaSupraA80Visuals>().Configure(controller);
                if (GetComponent<SupraTurboRecordedAudio>() == null) gameObject.AddComponent<SupraTurboRecordedAudio>();
            }
            if (id == "nissan_gtr_r35_nismo")
            {
                var cabin = NissanGtrCiasnyCabin.Attach(next.transform, -.7f);
                if (cabin != null) next.AddComponent<NissanGtrCiasnyCockpitMotion>().Configure(controller, cabin.transform);
                next.AddComponent<NissanGtrCiasnyVisuals>().Configure(controller);
                if (GetComponent<NissanGtrNismoAudio>() == null) gameObject.AddComponent<NissanGtrNismoAudio>();
            }
            if (id == "audi_r8_v10_gt")
            {
                next.AddComponent<M8Gt2VehicleVisuals>().Configure(controller, false, true, id);
                next.AddComponent<AudiOriginalAppearance>().Configure();
                if (id == "audi_r8_v10_gt") next.AddComponent<AudiR8CockpitDisplay>().Configure(controller);
            }
            if (id == "bmw_m8_f92" || id == "porsche_911_gt2_rs")
            {
                if (id == "bmw_m8_f92" && ResourcePath(id).EndsWith("bmw_m8_blendkit_exterior")) AttachBlendkitM8Interior(next, -.7f);
                next.AddComponent<M8Gt2VehicleVisuals>().Configure(controller, id == "bmw_m8_f92");
                if (id == "bmw_m8_f92")
                {
                    next.AddComponent<M8OriginalAppearance>().Configure();
                    next.AddComponent<M8RearGuideAppearance>().Configure();
                    next.AddComponent<M8Gt2Dashboard>().Configure(controller, true);
                    var display = next.AddComponent<M8CockpitDisplay>(); display.Configure(controller);
                    next.AddComponent<NeonTwoCarCockpitControls>().Configure(controller, true, display.SetPage);
                }
                else
                {
                    next.AddComponent<PorscheGt2Appearance>().Configure();
                    var display = next.AddComponent<PorscheGt2CockpitDisplay>(); display.Configure(controller);
                    next.AddComponent<NeonTwoCarCockpitControls>().Configure(controller, false, display.SetPage);
                }
            }
            if (id == "porsche_911_turbo_s")
            {
                next.AddComponent<Porsche911Visuals>().Configure(controller);
                next.AddComponent<Porsche911DashboardVisuals>().Configure(controller);
            }
            if (id == "lamborghini_svj")
            {
                next.AddComponent<SVJVisuals>().Configure(controller);
                next.AddComponent<SVJDashboard>().Configure(controller);
            }
            if (id == "bmw_m4_g82")
            {
                next.AddComponent<G82ReplacementVisuals>().Configure(controller);
                next.AddComponent<G82ReplacementLightVisuals>().Configure(controller);
                next.AddComponent<G82ReplacementDashboard>().Configure(controller);
            }
        }
        var vehicleDamage = GetComponent<VehicleDamageController>();
        if (vehicleDamage && substitute) vehicleDamage.RepairAll();
        if (substitute != null) { substitute.SetActive(false); Destroy(substitute); }
        substitute = next;
        var selectedController = GetComponent<PrototypeCarController>();
        if (selectedController != null) selectedController.SetGt3RsAero(next != null ? next.GetComponent<PorscheGt3RsAero>() : null);
        bool bmw = id == "bmw";
        if (bmw)
        {
            var controller = GetComponent<PrototypeCarController>();
            if (controller != null) controller.ApplyVehicleProfileGeometry(id);
        }
        bool useLegacyBmw = bmw && next == null;
        if (originalModel != null) originalModel.gameObject.SetActive(useLegacyBmw);
        SetDoorVisibility(useLegacyBmw);
        SetBmwWheelVisibility(useLegacyBmw);
        SetBmwCockpitVisibility(useLegacyBmw);
        if (follow == null) follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (follow != null) follow.SetVehicleCockpit(id);
        if (id == "bmw_m4_g82" && next != null)
            next.AddComponent<G82CockpitWindshield>().Configure(follow, transform);
        var odometer = GetComponent<NeonVehicleOdometer>();
        if (odometer != null) { odometer.Flush(); odometer.ResetTracking(); }
        activeId = id;
        NeonVehicleDamageSetup.Bind(next, id, vehicleDamage);
        var lights = GetComponent<NeonVehicleLightingSystem>();
        if (lights != null) lights.NotifyVehicleVisualChanged();
        if (persist && (Application.isEditor || !NeonSaveSystem.IsDiagnosticRun))
        {
            PlayerPrefs.SetString(ActiveKey, id);
            PlayerPrefs.Save();
            NeonSaveSystem.RequestAutosave();
        }
        return true;
    }

    private void SetDoorVisibility(bool value)
    {
        var left = transform.Find("Garage left door hinge");
        var right = transform.Find("Garage right door hinge");
        if (left != null) left.gameObject.SetActive(value);
        if (right != null) right.gameObject.SetActive(value);
    }

    private void SetBmwWheelVisibility(bool value)
    {
        // BmwWheelVisuals reparents its wheel pivots to the chassis, outside
        // Imported BMW (visual); hiding that model alone leaves wheels behind.
        for (int i = 1; i <= 4; ++i)
        {
            Transform pivot = transform.Find("BMW steering pivot " + i);
            if (pivot != null && pivot.gameObject.activeSelf != value)
                pivot.gameObject.SetActive(value);
        }
    }

    private void SetBmwCockpitVisibility(bool value)
    {
        // These parts are moved out of the BMW model when their animation
        // pivots are built, so the model toggle alone cannot hide them.
        string[] names = { "BMW steering wheel pivot", "e92_needle_speedo_pivot", "e92_needle_tacho_pivot" };
        foreach (string name in names)
        {
            Transform pivot = transform.Find(name);
            if (pivot != null && pivot.gameObject.activeSelf != value) pivot.gameObject.SetActive(value);
        }
    }

    private void RefreshParked()
    {
        ClearParked();
        NeonRoofShadowGuard.RegisterVehicle(gameObject);
        foreach (var item in assignedPlaces)
        {
            if (item.Key == activeId) continue;
            GameObject asset = LoadVisualAsset(item.Key);
            if (asset == null) continue;
            GameObject holder = CreateStaticDisplay(asset, "Villa parked - " + item.Key, item.Key);
            if (holder == null) continue;
            if (garageHome == NeonFontanellesHouse.PropertyId) NeonFontanellesHouse.ApplyParkedAppearance(holder,item.Key);
            holder.transform.position = item.Value;
            var renderers = holder.GetComponentsInChildren<Renderer>();
            Bounds bounds = BoundsOf(renderers);
            var collider = holder.AddComponent<BoxCollider>();
            collider.center = holder.transform.InverseTransformPoint(bounds.center);
            collider.size = bounds.size;
            // Bounds were measured before rotation, so this remains a local
            // oriented collider rather than an enlarged world-space AABB.
            holder.transform.rotation = assignedRotations[item.Key];
            holder.AddComponent<NeonParkedVehicleDetail>().Configure(item.Key);
            NeonInteriorVehicleVisibility.RegisterParkedVehicle(holder);
            NeonRoofShadowGuard.RegisterVehicle(holder);
            parked.Add(item.Key, holder);
        }
    }

    internal static GameObject CreateStaticDisplay(GameObject asset, string name, string id, bool useSavedTuning = true)
    {
        GameObject holder = CreateModel(asset, 0f, name, id);
        if (holder == null) return null;
        if (id == "nissan_gtr_r35_nismo")
        {
            NissanGtrCiasnyCabin.AlignBody(holder, 0f);
            NissanGtrCiasnyCabin.Attach(holder.transform, 0f);
        }
        if (id == "bmw")
        {
            holder.AddComponent<E92GtsLightVisuals>().Configure(null);
            holder.AddComponent<E92GtsGlass>().Configure();
        }
        if (id == "bmw_m8_f92" || id == "porsche_911_gt2_rs")
        {
            bool m8 = id == "bmw_m8_f92";
            if (m8 && ResourcePath(id).EndsWith("bmw_m8_blendkit_exterior")) AttachBlendkitM8Interior(holder, 0f);
            var visuals = holder.AddComponent<M8Gt2VehicleVisuals>();
            visuals.SetupGlassAndPaint(m8);
            if (m8)
            {
                visuals.OptimizeParkedM8();
                holder.AddComponent<M8OriginalAppearance>().Configure();
                holder.AddComponent<M8RearGuideAppearance>().Configure();
            }
            else holder.AddComponent<PorscheGt2Appearance>().Configure();
        }
        if (id == "ferrari_laferrari") holder.AddComponent<FerrariLaFerrariVisuals>().ConfigureAppearance();
        if (id == MercedesAmgGt63Visuals.Id) holder.AddComponent<MercedesAmgGt63Visuals>().ConfigureAppearance();
        if (id == "toyota_supra_a80") holder.AddComponent<ToyotaSupraA80Visuals>().ConfigureAppearance();
        if (id == "audi_r8_v10_gt")
        {
            holder.AddComponent<AudiOriginalAppearance>().Configure();
            holder.AddComponent<M8Gt2VehicleVisuals>().OptimizeParkedM8(true);
        }
        if (useSavedTuning) NeonVisualTuning.ApplySavedDisplay(holder,id);
        return holder;
    }

    private void ClearParked()
    {
        RestoreGarageRenderers();
        foreach (var item in parked) if (item.Value != null) Destroy(item.Value);
        parked.Clear();
    }

    private static GameObject LoadVisualAsset(string id)
    {
        if (id == "bmw_m4_f82" && !NeonF82GraphicsLod.OriginalRequested)
        {
            if (f82GraphicsAsset == null) f82GraphicsAsset = Resources.Load<GameObject>(NeonF82GraphicsLod.Resource);
            if (f82GraphicsAsset != null) return f82GraphicsAsset;
        }
        return Resources.Load<GameObject>(ResourcePath(id));
    }

    public static string ResourcePath(string id)
    {
        if (id == "nissan_skyline_rb26") return ResourceFolder + "nissan_skyline_ztune_neu";
        // Keep the historic saved vehicle ID so existing inventories survive.
        if (id == "nissan_gtr_r35_nismo") return ResourceFolder + "nissan_gtr_r35_ciasny";
        if (id == "bmw_m8_f92" && Resources.Load<GameObject>(ResourceFolder + "bmw_m8_blendkit_exterior") != null &&
            Resources.Load<GameObject>(ResourceFolder + "bmw_m8_f92_sketchfab_interior_source") != null)
            return ResourceFolder + "bmw_m8_blendkit_exterior";
        return ResourceFolder + (id == "bmw" ? "bmw_e92_gts" : id == "bmw_m4_f82" ? "bmw_m4_f82_vorsteiner" : id == "bmw_m4_g82" ? "bmw_m4_g82_neues_modell" : id == "bmw_m5_f90" ? "bmw_m5_f90_outpiston" : id);
    }

    // Reuse the existing normalized vehicle loader. Only the donor's original
    // M8 cabin surfaces are visible; its body and wheels stay hidden.
    private static void AttachBlendkitM8Interior(GameObject holder, float bottomY)
    {
        var asset = Resources.Load<GameObject>(ResourceFolder + "bmw_m8_f92_sketchfab_interior_source");
        if (asset == null) return;
        var cabin = CreateModel(asset, bottomY, "M8 F92 donor interior", "bmw_m8_f92");
        if (cabin == null) return;
        cabin.transform.SetParent(holder.transform, false);
        foreach (var renderer in cabin.GetComponentsInChildren<Renderer>(true))
        {
            string n = renderer.name.ToLowerInvariant();
            bool interior = (n.Contains("gauges") && !n.StartsWith("#") && !n.Contains("decals_gauges")) || n.Contains("sunvisor") || n.Contains("pedal") ||
                n.Contains("seat_") || n.Contains("_interior_") || n.Contains("interiorem") || n.Contains("intmirror") ||
                n.Contains("_dash") || n.Contains("_steer_") || n.Contains("_steer.") || n.Contains("doorpanel") ||
                (n.Contains("_body") && n.Contains("interior")) || (n.Contains("_door_") && n.Contains("interior"));
            renderer.enabled = interior;
        }
    }

    internal static GameObject CreateModel(GameObject asset, float bottomY, string name, string id)
    {
        GameObject holder = new GameObject(name);
        // Keep the canonical resource identity for the approved opening catalog;
        // only the instantiated F82 visual asset changes to the prepared model.
        GameObject f82Graphics = null;
        if (id == "bmw_m4_f82" && !NeonF82GraphicsLod.OriginalRequested)
        {
            if (f82GraphicsAsset == null) f82GraphicsAsset = Resources.Load<GameObject>(NeonF82GraphicsLod.Resource);
            f82Graphics = f82GraphicsAsset;
        }
        GameObject model = Instantiate(f82Graphics != null ? f82Graphics : asset, holder.transform, false);
        if (id == "nissan_skyline_rb26") holder.AddComponent<SkylineNeuVisuals>().ConfigureAppearance();
        if(id=="bmw_m4_f82")
        {
            holder.AddComponent<F82MirrorFinish>().Configure(model.transform);
        }
        if (id == "bmw") holder.AddComponent<E92GtsTireMaterial>().Configure();
        if (id == "bmw_m4_g82")
        {
            HideEldaarG82WheelVariant(model);
            if (!NeonFleetLedWindowsQa.UseOriginalMaterials) holder.AddComponent<NeonG82RearGlazing>().Configure(model);
        }
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) { Destroy(holder); return null; }
        foreach (Collider collider in model.GetComponentsInChildren<Collider>(true)) Destroy(collider);
        Bounds bounds = BoundsOf(renderers);
        // Reset the imported prefab root so this asset faces +Z in the chassis;
        // the editor importer and runtime GLB loader use different root poses.
        if (id == "lamborghini_svj") model.transform.localRotation = Quaternion.identity;
        else if (bounds.size.x > bounds.size.z) model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        bounds = BoundsOf(renderers);
        float length = bounds.size.z;
        if (length < .01f || float.IsNaN(length) || float.IsInfinity(length)) { Destroy(holder); return null; }
        model.transform.localScale *= (id == "bugatti_chiron" ? 4.544f : id == "lamborghini_svj" ? 4.94f : id == "porsche_911_turbo_s" ? 4.535f : id == "bmw_m8_f92" ? 4.87f : id == "bmw_m5_f90" ? 4.966f : id == "nissan_skyline_rb26" ? 4.60f : id == "nissan_gtr_r35_nismo" ? 4.69f : id == "toyota_supra_a80" ? 4.52f : id == "porsche_911_gt2_rs" ? 4.55f : id == "porsche_911_gt3_rs_992" ? 4.572f : id == "audi_r8_v10_gt" ? 4.429f : id == "ferrari_laferrari" ? 4.702f : id == MercedesAmgGt63Visuals.Id ? 5.054f : id == GarageVehicleCollection.E46Id ? 4.492f : 4.58f) / length;
        bounds = BoundsOf(renderers);
        model.transform.localPosition += new Vector3(-bounds.center.x, bottomY - bounds.min.y, -bounds.center.z);
        if(id=="bmw_m4_f82")NeonF82GeometryCache.Apply(model);
        if (f82Graphics != null) holder.AddComponent<NeonF82GraphicsLod>().Configure(model);
        if (f82Graphics != null && NeonF82GraphicsLod.Phase2Available)
        {
            holder.AddComponent<NeonF82Phase2Visuals>().Configure(model);
            holder.AddComponent<NeonF82Phase2Batch>().Configure(model);
        }
        if (id == "bmw_m5_f90") holder.AddComponent<M5OutpistonVisuals>().ConfigureAppearance();
        if (id == "lamborghini_svj") holder.AddComponent<SVJAppearance>().Configure();
        return holder;
    }

    // eldaaar's G82 contains two complete wheel sets at the same positions.
    // Only alter that exact imported hierarchy, and only after every expected
    // node is uniquely identified. A different model with the same ID is safe.
    private static void HideEldaarG82WheelVariant(GameObject model)
    {
        const string marker = "BMW_M4CompetitionCoupe_2021_Modified_CSB.obj.cleaner.materialmerger.gles";
        string[] variants = { "Object_27", "Object_28", "Object_29", "Object_30", "Object_34", "Object_39",
                              "Object_35", "Object_36", "Object_37", "Object_38", "Object_40", "Object_43" };
        var transforms = model.GetComponentsInChildren<Transform>(true);
        Transform parent = null;
        foreach (Transform part in transforms)
        {
            if (part.name != marker) continue;
            if (parent != null) return;
            parent = part;
        }
        if (parent == null) return;
        var found = new Transform[variants.Length];
        foreach (Transform part in transforms)
        {
            for (int i = 0; i < variants.Length; ++i)
            {
                if (part.name != variants[i]) continue;
                if (found[i] != null || part.parent != parent || part.GetComponent<Renderer>() == null) return;
                found[i] = part;
            }
        }
        foreach (Transform part in found) if (part == null) return;
        // Retain variant A and the shared calipers; hide the duplicate B set.
        for (int i = 6; i < found.Length; ++i) found[i].gameObject.SetActive(false);
        Debug.Log("G82 duplicate wheel set hidden");
    }

    private static Bounds BoundsOf(Renderer[] renderers)
    {
        Bounds result = default;
        bool hasBounds = false;
        foreach (var renderer in renderers)
        {
            // This F90 indicator mesh contains a stray outlier in the source;
            // retain its visible geometry, but don't let it resize the car.
            if (renderer == null || renderer.name == "f_bmw_f90_m5_099_gauge_emissive_001_0") continue;
            if (!hasBounds) { result = renderer.bounds; hasBounds = true; }
            else result.Encapsulate(renderer.bounds);
        }
        return result;
    }
    public static string DisplayName(string id)
    {
        if (id == GarageVehicleCollection.E46Id) return "BMW M3 E46";
        if (id == "porsche_911_gt3_rs_992") return "Porsche 911 GT3 RS (992)";
        if (id == "nissan_gtr_r35_nismo") return "Nissan GT-R R35";
        if (id == "toyota_supra_a80") return "Toyota Supra MK4";
        if (id == MercedesAmgGt63Visuals.Id) return MercedesAmgGt63Visuals.DisplayName;
        switch (id) { case "bmw": return "BMW M3 E92"; case "c63_coupe": return "Mercedes C63"; case "bmw_m4_f82": return "BMW M4 F82"; case "bmw_m4_g82": return "BMW M4 G82"; case "bugatti_chiron": return "Bugatti Chiron"; case "lamborghini_svj": return "Lamborghini Aventador SVJ"; case "porsche_911_turbo_s": return "Porsche 911 Turbo S"; case "bmw_m8_f92": return "BMW M8 Coupé"; case "bmw_m5_f90": return "BMW M5 F90"; case "nissan_skyline_rb26": return "Nissan Skyline GT-R R34"; case "porsche_911_gt2_rs": return "Porsche 911 GT2 RS"; case "audi_r8_v10_gt": return "Audi R8 V10 GT RWD"; case "ferrari_laferrari": return "Ferrari LaFerrari"; default: return id; }
    }
    private void Say(string value) { message = value; messageUntil = Time.time + 4f; }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (!inside || walker == null || !walker.IsOnFoot || walker.PlayerTransform == null || walker.VehicleMenuOpen) return;
        var tuning = GetComponent<VehicleTuning>();
        if (tuning != null && tuning.ShopOpen) return;
        string hint = Time.time < messageUntil ? message : null;
        if (hint != null) GUI.Box(new Rect((Screen.width - 440f) * .5f, Screen.height - 135f, 440f, 30f), hint);
    }
}
