#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Unity.Profiling;

// Explicitly opt-in Windows player fixture. It never seeds the production
// product's preferences and never runs merely by entering the house.
public sealed class NeonFontanellesWindowsQa : MonoBehaviour
{
    static bool Requested => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-fontanelles-qa") >= 0;
    static bool PerformanceOnly => Array.IndexOf(Environment.GetCommandLineArgs(), "-fontanelles-performance-only") >= 0;
    static bool KitchenOnly => Array.IndexOf(Environment.GetCommandLineArgs(), "-fontanelles-kitchen-only") >= 0;
    static bool PhotosOnly => Array.IndexOf(Environment.GetCommandLineArgs(), "-fontanelles-photos-only") >= 0;
    static bool FunctionalOnly => Array.IndexOf(Environment.GetCommandLineArgs(), "-fontanelles-functional-only") >= 0;
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    string folder;
    readonly List<string> results = new List<string>();
    PrototypeCarController car;
    Rigidbody body;
    GarageFirstPerson walker;
    VillaGarageTransition villa;
    VillaVehicleSelection selection;
    NeonFontanellesHouse house;
    Camera camera;
    bool failed;
    bool rev;
    float peakRpm;
    void LateUpdate()
    {
        if (!rev || car == null) return;
        typeof(PrototypeCarController).GetField("throttle", Hidden).SetValue(car, 1f);
        peakRpm = Mathf.Max(peakRpm, car.EngineRpm);
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Seed()
    {
        if (!Requested || !Application.productName.StartsWith("NeonFontanellesQA")) return;
        PlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw_m4_f82");
        PlayerPrefs.SetString("NeonDistrict.Garage.OwnedVehicles.v1", "{\"vehicleIds\":[\"bmw\",\"bmw_m4_f82\",\"c63_coupe\"]}");
        foreach (string id in new[] { "bmw_m4_f82", "c63_coupe" })
        {
            PlayerPrefs.SetInt(NeonTuningProfile.LevelKey(id,10), id == "bmw_m4_f82" ? 1 : 2);
            PlayerPrefs.SetInt(NeonTuningProfile.LevelKey(id,7), id == "bmw_m4_f82" ? 2 : 3);
            PlayerPrefs.SetInt(NeonTuningProfile.LevelKey(id,18), id == "bmw_m4_f82" ? 1 : 2);
        }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Requested && Application.productName.StartsWith("NeonFontanellesQA"))
            new GameObject("Fontanelles Windows acceptance").AddComponent<NeonFontanellesWindowsQa>();
    }
    void Check(bool valid, string label)
    {
        results.Add((valid ? "PASS " : "FAIL ") + label);
        if (!valid) failed = true;
        Debug.Log("FONTANELLES " + results[results.Count - 1]);
        if (!string.IsNullOrEmpty(folder)) File.WriteAllLines(Path.Combine(folder, "acceptance-progress.txt"), results);
    }
    IEnumerator Start()
    {
        folder = Path.Combine(Directory.GetCurrentDirectory(), "Projektmaterial/Fontanelles-Start-20261109/"+(KitchenOnly?"WindowsKitchen":PhotosOnly?"WindowsPhotos":PerformanceOnly?"WindowsPerf":"WindowsQA")); Directory.CreateDirectory(folder);
        Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        yield return null; yield return null;
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        while (stack.Count > 0)
        {
            bool more; object next = null;
            try { more = stack.Peek().MoveNext(); if (more) next = stack.Peek().Current; }
            catch (Exception e) { Check(false, e.ToString()); break; }
            if (!more) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
            if (next is IEnumerator nested) stack.Push(nested); else yield return next;
        }
        File.WriteAllLines(Path.Combine(folder, "acceptance.txt"), results);
        Debug.Log("FONTANELLES QA COMPLETED failed=" + failed);
        if (!failed && Array.IndexOf(Environment.GetCommandLineArgs(), "-fontanelles-manual") >= 0)
        {
            var follow = FindFirstObjectByType<PrototypeFollowCamera>(); if (follow != null) follow.enabled = true;
            walker.enabled = true;
            if (villa.EnterFontanelles())
            {
                selection.TryGetActiveParkingPose(out var bay, out var rotation);
                var foot=new Vector3(bay.x+1.9f,.1f,bay.z);
                walker.TryTransferFoot(foot,Quaternion.LookRotation(new Vector3(bay.x-foot.x,0,bay.z-foot.z)));
                camera.transform.localRotation = Quaternion.Euler(12,0,0);
            }
            Destroy(this); yield break;
        }
        Application.Quit(failed ? 2 : 0);
    }
    IEnumerator Run()
    {
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(3);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        car = FindFirstObjectByType<PrototypeCarController>(); body = car.GetComponent<Rigidbody>();
        walker = car.GetComponent<GarageFirstPerson>(); villa = car.GetComponent<VillaGarageTransition>(); selection = car.GetComponent<VillaVehicleSelection>();
        house = FindFirstObjectByType<NeonFontanellesHouse>(); camera = Camera.main;
        camera.allowDynamicResolution = false;
        var pause = FindFirstObjectByType<NeonPauseMenu>(); if (NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume", Hidden).Invoke(pause, null);
        NeonWorldLoading.DismissCover(); NeonWorldLoading.ClearGarageLaunchCover(); NeonLaunchCover.Hide();
        Check(SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12, "Windows DirectX 12: " + SystemInfo.graphicsDeviceName);
        Check(Screen.width == 1920 && Screen.height == 1080, "1920x1080 player render");
        results.Add("BUILD "+Application.buildGUID+" Unity "+Application.unityVersion+" UTC "+DateTime.UtcNow.ToString("o"));
        var pipeline = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        results.Add("QUALITY " + QualitySettings.names[QualitySettings.GetQualityLevel()] + " render-scale=" + (pipeline != null ? pipeline.renderScale.ToString("F2") : "unknown") +
            " MSAA=" + (pipeline != null ? pipeline.msaaSampleCount.ToString() : "unknown") + " shadow-distance=" + (pipeline != null ? pipeline.shadowDistance.ToString("F0") : "unknown"));
        Check(house != null && house.GarageFloor != null, "streamed Fontanelles prefab and garage collider");
        results.Add("STREAM initial-house-spawn-ms="+NeonFontanellesHouse.LastSpawnMilliseconds.ToString("F2"));
        if (house == null) yield break;
        var uniqueMeshes = new HashSet<Mesh>(); var uniqueTextures = new HashSet<Texture>(); long meshBytes = 0, textureBytes = 0,textureStorage=0;
        foreach (var filter in house.GetComponentsInChildren<MeshFilter>())
            if (filter.sharedMesh != null && uniqueMeshes.Add(filter.sharedMesh)) meshBytes += Profiler.GetRuntimeMemorySizeLong(filter.sharedMesh);
        foreach (var renderer in house.GetComponentsInChildren<Renderer>()) foreach (var material in renderer.sharedMaterials)
            if (material != null) foreach (string property in material.GetTexturePropertyNames())
            {
                var texture = material.GetTexture(property);
                if (texture != null && uniqueTextures.Add(texture))
                {
                    textureBytes += Profiler.GetRuntimeMemorySizeLong(texture);
                    if(texture is Texture2D t)textureStorage+=UnityEngine.Experimental.Rendering.GraphicsFormatUtility.ComputeMipChainSize(t.width,t.height,t.graphicsFormat,t.mipmapCount);
                }
            }
        results.Add("RESOURCES unique-referenced-meshes=" + uniqueMeshes.Count + " mesh-MB=" + (meshBytes / 1048576f).ToString("F2") +
            " referenced-textures=" + uniqueTextures.Count + " profiler-texture-MB=" + (textureBytes / 1048576f).ToString("F2")+
            " full-mip-texture-storage-estimate-MB="+(textureStorage/1048576f).ToString("F2"));
        Check(house.ParkingPlaces.Length == 2, "exactly two parking anchors");
        Check(house.transform.Find("Parking anchors") != null && house.transform.Find("Parking anchors").childCount == 2, "two editable prefab bay transforms");
        if (!PerformanceOnly && !PhotosOnly && !KitchenOnly) yield return StarterHomeCheck();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>(); if (follow != null) follow.enabled = false;
        body.position = house.ExitPosition; body.rotation = house.ExitRotation; body.linearVelocity = Vector3.zero;
        car.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        yield return new WaitForSeconds(2);
        yield return NeonWorldLoading.PrepareCurrentArea();
        var day = FindFirstObjectByType<NeonCityLighting>(); if (day != null) day.SetNight(false);
        if(PhotosOnly)
        {
            yield return Photo("01-front",new Vector3(0,7.8f,-46),new Vector3(0,6.3f,0),35);
            yield return Photo("02-reference-angle",new Vector3(-28.147f,20.631f,-47.3f),new Vector3(-9.828f,9.020f,-13.691f),29.635f,2.953f);
            yield return Photo("03-garage-entrance",new Vector3(-34,6,-18),new Vector3(-7,2.8f,-3));
            bool photoEntry=villa.EnterFontanelles(true);Check(photoEntry,"enter house for clean documentary captures");if(!photoEntry)yield break;
            yield return Photo("04-living",new Vector3(-1.8f,11.4f,1.3f),new Vector3(-9.3f,10.7f,-4.2f));
            yield return Photo("05-bedroom",new Vector3(-4.1f,11.3f,3.1f),new Vector3(-6,10.4f,5));
            yield return Photo("06-kitchen",new Vector3(-8.3f,11.35f,3.3f),new Vector3(-11,10.8f,7));
            yield return Photo("07-bathroom",new Vector3(-2.15f,11.9f,5.5f),new Vector3(-2.25f,10.65f,6.9f),83);
            yield return Photo("12-apartment-entry",new Vector3(-2,11.4f,-.7f),new Vector3(-.55f,10.9f,.7f));
            yield return Photo("11-garage-apartment-door",new Vector3(-5,1.65f,4.5f),new Vector3(-5,1.2f,7.4f));
            yield return Photo("15-main-entry-inside",new Vector3(.7f,1.6f,-5.5f),new Vector3(.7f,1.3f,-8));
            yield return Photo("08-garage-two-cars",new Vector3(7.5f,1.65f,-4.7f),new Vector3(7.5f,1.05f,3.5f),60);
            yield return Photo("17-garage-reference",new Vector3(0,1.65f,-5.3f),new Vector3(8,1.1f,3.5f),60);
            if(day!=null)day.SetNight(true);yield return new WaitForSeconds(2);
            yield return Photo("09-night",new Vector3(-31,17,-34),new Vector3(0,6,0),45);
            yield return Photo("10-night-living",new Vector3(-1.8f,11.4f,1.3f),new Vector3(-9.3f,10.7f,-4.2f));
            yield break;
        }
        if(KitchenOnly)
        {
            bool enteredKitchen= villa.EnterFontanelles(true);Check(enteredKitchen,"enter apartment for actual kitchen access traversal");if(!enteredKitchen)yield break;
            walker.enabled=false;
            yield return KitchenWalk();
            Check(villa.TryLeaveFontanellesOnFoot(),"leave house safely after kitchen traversal");
            yield return new WaitForSeconds(1.2f);yield break;
        }
        if(PerformanceOnly){yield return MeasureHouse();yield break;}
        yield return Photo("01-front", new Vector3(0, 7.8f, -46), new Vector3(0, 6.3f, 0), 35);
        yield return Photo("02-reference-angle", new Vector3(-28.147f,20.631f,-47.3f), new Vector3(-9.828f,9.020f,-13.691f),29.635f,2.953f);
        yield return Photo("03-garage-entrance", new Vector3(-34, 6, -18), new Vector3(-7, 2.8f, -3));
        yield return DriveInCheck();
        bool entered = villa.EnterFontanelles(true);
        Check(entered, "enter house using shared transition and F82"); if (!entered) yield break;
        yield return null; yield return null;
        Check(villa.InFontanelles && walker.IsOnFoot && selection.ParkedCount == 1, "two simultaneous cars, one active plus one parked");
        Check(ParkedPaintMatches("c63_coupe",new Color(.72f,.035f,.045f)),"parked C63 renders its saved red paint");
        Check(house.RestoreGateRequest(false), "garage gate accepts safe close");
        yield return new WaitForSeconds(2.3f);
        Check(!house.GateOpen && Physics.Raycast(NeonFontanellesHouse.Point(new Vector3(-15,1.3f,-2)), NeonFontanellesHouse.Rotation * Vector3.right, out var gateHit, 4) && house.IsGateCollider(gateHit.collider), "closed garage gate collision");
        house.RequestGateOpen(); yield return new WaitForSeconds(2.3f);
        Check(house.GateOpen, "garage gate opens physically");
        var gateObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        gateObstacle.name = "Acceptance-only gate obstruction";
        gateObstacle.transform.position = NeonFontanellesHouse.Point(new Vector3(-13,1.3f,-2));
        gateObstacle.transform.localScale = Vector3.one; Physics.SyncTransforms();
        Check(!house.RestoreGateRequest(false), "garage gate refuses closing on an occupied threshold");
        Destroy(gateObstacle); yield return null;
        Check(body.constraints == RigidbodyConstraints.FreezeAll, "garage chassis held stationary");
        var state = NeonVillaGarageStorage.Capture();
        Check(NeonVillaGarageStorage.Validate(state, FindFirstObjectByType<GarageVehicleCollection>().OwnedVehicleIds), "new garage storage validates alongside old houses");
        string json = JsonUtility.ToJson(state); var reloaded = JsonUtility.FromJson<NeonVillaGarageStorage.State>(json);
        NeonVillaGarageStorage.Restore(reloaded, FindFirstObjectByType<GarageVehicleCollection>().OwnedVehicleIds);
        Check(JsonUtility.ToJson(NeonVillaGarageStorage.Capture()) == json, "independent bay IDs survive JSON storage roundtrip");
        Check(villa.TryCaptureInteriorState(out var pose) && pose.homeId == NeonFontanellesHouse.PropertyId && villa.TryRestoreInteriorState(pose), "interior pose capture and restore");
        // This product has its own persistentDataPath/registry. Exercise the
        // real checksum envelope and atomic save path, not only JsonUtility.
        typeof(NeonSaveSystem).GetField("diagnosticRun", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
        var save = NeonSaveSystem.Instance; save.BeginSession();
        Check(save.TrySave(out string saveMessage), "central on-disk save: " + saveMessage);
        Check(save.HasValidSave && save.TryLoad(out _), "central checksum-validated on-disk load");
        Check(NeonSaveSystem.TryConsumeInteriorState(out var diskPose) && villa.TryRestoreInteriorState(diskPose), "saved Fontanelles apartment restored");
        foreach (string id in new[] { "bmw_m4_f82", "c63_coupe" })
        {
            int[] installed = NeonTuningProfile.ReadSavedLevels(id);
            Check(installed[10] == (id == "bmw_m4_f82" ? 1 : 2) && installed[7] == (id == "bmw_m4_f82" ? 2 : 3) &&
                installed[18] == (id == "bmw_m4_f82" ? 1 : 2), "independent paint, rim colour and ECU survive disk load: " + id);
        }
        typeof(NeonSaveSystem).GetField("diagnosticRun", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);
        Check(!VillaGarageTransition.IsValidInteriorState(new VillaGarageTransition.SavedInteriorState { homeId = NeonFontanellesHouse.PropertyId, carPosition = new Vector3(float.NaN, 0, 0) }), "invalid saved positions rejected");
        // Exercise actual CharacterController motion between supported clear
        // waypoints. A failed door or room path cannot pass by teleport alone.
        walker.enabled = false;
        yield return Photo("04-living", new Vector3(-1.8f,11.4f,1.3f), new Vector3(-9.3f,10.7f,-4.2f));
        yield return Photo("05-bedroom", new Vector3(-4.1f, 11.3f, 3.1f), new Vector3(-6, 10.4f, 5));
        yield return Photo("06-kitchen", new Vector3(-8.3f, 11.35f, 3.3f), new Vector3(-11, 10.8f, 7));
        yield return Photo("07-bathroom", new Vector3(-2.15f,11.9f,5.5f),new Vector3(-2.25f,10.65f,6.9f),83);
        yield return Photo("12-apartment-entry", new Vector3(-2,11.4f,-.7f), new Vector3(-.55f,10.9f,.7f));
        foreach (var p in new[] { new Vector3(-2,9.81f,.7f), new Vector3(-2,9.81f,-1.5f), new Vector3(-6.3f,9.81f,1.7f), new Vector3(-4.25f,9.81f,1.2f), new Vector3(-4.25f,9.81f,3.4f), new Vector3(-2.15f,9.81f,5.7f) })
            Check(walker.TryRestoreVillaFootPose(NeonFontanellesHouse.Point(p), NeonFontanellesHouse.Rotation, house.transform), "supported room foot pose " + p);
        walker.TryRestoreVillaFootPose(NeonFontanellesHouse.Point(new Vector3(-2,9.81f,.7f)), NeonFontanellesHouse.Rotation, house.transform);
        yield return WalkTo(new Vector3(-4.25f,9.75f,1.2f), "living circulation");
        yield return WalkTo(new Vector3(-4.25f,9.75f,3.5f), "walk through automatic bedroom door");
        yield return WalkTo(new Vector3(-2.15f,9.75f,3.5f), "bedroom circulation");
        yield return WalkTo(new Vector3(-2.15f,9.75f,5.7f), "walk through automatic bathroom door");
        yield return WalkTo(new Vector3(-2.15f,9.75f,3.5f), "return through bathroom door");
        yield return WalkTo(new Vector3(-4.25f,9.75f,3.5f), "return across bedroom");
        yield return WalkTo(new Vector3(-4.25f,9.75f,1.2f), "return through bedroom door");
        yield return KitchenWalk();
        yield return DirectDoorTransferChecks();
        yield return Photo("11-garage-apartment-door",new Vector3(-5,1.65f,4.5f),new Vector3(-5,1.2f,7.4f));
        Check(walker.TryRestoreVillaFootPose(NeonFontanellesHouse.Point(new Vector3(-23,.1f,-21)), NeonFontanellesHouse.Rotation, house.transform), "outside walk starts on driveway");
        foreach (var p in new[] { new Vector3(23,0,-21), new Vector3(23,0,12), new Vector3(-23,0,12), new Vector3(-23,0,-21) })
            yield return WalkTo(p, "full exterior circuit " + p);
        Check(walker.TryRestoreVillaFootPose(NeonFontanellesHouse.Point(new Vector3(.7f,.1f,-10)), NeonFontanellesHouse.Rotation, house.transform), "front entrance approach supported");
        yield return WalkTo(new Vector3(.7f,0,-6.4f), "walk through main entrance door");
        yield return Photo("15-main-entry-inside", new Vector3(.7f,1.6f,-5.5f),new Vector3(.7f,1.3f,-8));
        yield return Photo("08-garage-two-cars", new Vector3(7.5f,1.65f,-4.7f),new Vector3(7.5f,1.05f,3.5f),60);
        yield return Photo("17-garage-reference",new Vector3(0,1.65f,-5.3f),new Vector3(8,1.1f,3.5f),60);
        // Real model bounds in the physical 3.8 x 6.4 m places, not assumed car dimensions.
        foreach (string id in new[] { "bmw_m4_f82", "c63_coupe" })
        {
            Check(selection.TryGetActiveParkingPose(out _, out _), "active parking pose exists");
            var places = house.ParkingPlaces;
            walker.TryTransferFoot(places[0] + NeonFontanellesHouse.Rotation * new Vector3(-2, .06f, 0), house.ExitRotation);
            bool selected = selection.TrySelectFromTablet(id);
            // Tablet selection is an existing internal roster operation; this
            // fixture does not fabricate or add a third physical bay.
            Check(selected, "select existing owned model " + id);
            if (!selected) yield break;
            yield return null; yield return null;
            var profile = car.GetComponent<NeonTuningProfile>();
            Check(profile.VehicleId == id && profile.GetSavedLevel(10) == (id == "bmw_m4_f82" ? 1 : 2) &&
                profile.GetSavedLevel(7) == (id == "bmw_m4_f82" ? 2 : 3), "selected bay applies its own installed appearance: " + id);
            if(id=="c63_coupe")Check(ParkedPaintMatches("bmw_m4_f82",new Color(.06f,.38f,.8f)),"parked F82 retains its saved blue paint after bay switch");
            Bounds bounds = new Bounds(); bool first = true;
            foreach (var r in car.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer) continue;
                if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds);
            }
            Check(!first && bounds.size.x < 3.8f && bounds.size.z < 6.4f, "real rendered bounds " + id + " " + bounds.size);
        }
        selection.TrySelectFromTablet("bmw_m4_f82"); yield return null;
        selection.TryGetActiveParkingPose(out var active, out var activeRotation);
        Check(StandBesideActive(), "walk beside F82");
        Check(walker.TryEnterNearbyVehicle(false), "enter F82 through existing vehicle action");
        var drivingCamera=FindFirstObjectByType<PrototypeFollowCamera>();bool previousFollow=drivingCamera.enabled;
        drivingCamera.enabled=true;drivingCamera.PrepareAfterWorldLoad();
        for(int view=0;view<4;view++)
        {
            yield return null;yield return new WaitForEndOfFrame();
            Vector3 focus=body.position+Vector3.up*drivingCamera.lookHeight,delta=camera.transform.position-focus;
            bool clear=true;
            foreach(var hit in Physics.RaycastAll(focus,delta.normalized,Mathf.Max(0,delta.magnitude-.05f),Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(hit.collider!=null && hit.collider.transform.IsChildOf(house.transform))clear=false;
            foreach(var hit in Physics.OverlapSphere(camera.transform.position,.08f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(hit.transform.IsChildOf(house.transform))clear=false;
            Check(clear,"actual seated driving camera avoids Fontanelles walls, view "+view);
            if(view==0){ScreenCapture.CaptureScreenshot(Path.Combine(folder,"18-seated-garage-camera.png"));yield return null;}
            typeof(PrototypeFollowCamera).GetMethod("ToggleView",Hidden).Invoke(drivingCamera,null);
        }
        drivingCamera.enabled=previousFollow;
        walker.enabled = true;
        car.EngineRunning = true; yield return new WaitForSeconds(.5f);
        Check(car.EngineRunning && body.constraints == RigidbodyConstraints.FreezeAll, "engine runs while garage chassis stays locked");
        float idle = car.EngineRpm; Vector3 parked = body.position; rev = true; peakRpm = idle;
        yield return new WaitForSeconds(2); rev = false;
        typeof(PrototypeCarController).GetField("throttle", Hidden).SetValue(car, 0f);
        Check(peakRpm > idle + 500 && Vector3.Distance(parked, body.position) < .05f, "stationary throttle revs " + idle + " -> " + peakRpm);
        var m4Audio = car.GetComponent<NeonM4EngineAudio>();
        var engineSource = m4Audio != null ? typeof(NeonM4EngineAudio).GetField("engine", Hidden).GetValue(m4Audio) as AudioSource : null;
        var fmodAudio = car.GetComponent<M4F82FmodEngine>();
        Check(NeonGameSettings.EngineVolume > 0 && ((fmodAudio != null && fmodAudio.PlaybackReady) ||
            (engineSource != null && engineSource.isPlaying && engineSource.clip != null)), "F82 engine playback active in garage (FMOD or existing fallback)");
        car.EngineRunning = false; yield return null; Check(!car.EngineRunning, "engine stop"); car.EngineRunning = true;
        var signals = car.GetComponent<NeonVehicleLightingSystem>();
        if (signals != null) { signals.SetControls(false, false, false, true, false); Check(signals.HeadlightsOn, "shared headlight action"); }
        var horn = car.GetComponent<NeonVehicleHorn>();
        Check(horn!=null,"shared horn component available");
        if (horn != null)
        {
            // Isolate the existing actuator from keyboard polling for this
            // continuous playback check. Native keyboard use is checked separately.
            horn.enabled=false;horn.SetHornPressed(true);yield return new WaitForSeconds(.15f);
            Check(horn.HornSource != null && horn.HornSource.isPlaying && horn.HornSource.clip!=null,"horn audio plays");
            horn.SetHornPressed(false);horn.enabled=true;
        }
        var exitObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        exitObstacle.name = "Acceptance-only exterior spawn obstruction";
        exitObstacle.transform.position = house.ExitPosition + Vector3.up * .6f;
        exitObstacle.transform.localScale = new Vector3(3,2,6); Physics.SyncTransforms();
        Check(!villa.TryStartSeatedDeparture(out _), "direct drive rejects occupied exterior spawn");
        Destroy(exitObstacle); yield return null;
        Check(villa.TryStartSeatedDeparture(out string reason), "direct drive departure requested: " + reason);
        float deadline = Time.time + 12; while (villa.IsDirectDrivePending && Time.time < deadline) yield return null;
        Check(!villa.InVilla && Vector3.Distance(body.position, house.ExitPosition) < 3, "safe exterior vehicle spawn");
        yield return new WaitForSeconds(1.2f);
        bool firstEntered = villa.EnterVilla(); Check(firstEntered, "original Sa Cala villa remains enterable"); if (!firstEntered) yield break;
        yield return null;
        bool firstSeated = StandBesideActive() && walker.TryEnterNearbyVehicle(false); Check(firstSeated, "original villa existing entry API"); if (!firstSeated) yield break;
        bool firstLeft = villa.LeaveVilla(); Check(firstLeft, "original villa existing departure API"); if (!firstLeft) yield break;
        yield return new WaitForSeconds(1.2f);
        bool secondEntered = villa.EnterMeditation(); Check(secondEntered, "second existing villa remains enterable"); if (!secondEntered) yield break;
        yield return null;
        bool secondSeated = StandBesideActive() && walker.TryEnterNearbyVehicle(false); Check(secondSeated, "second villa existing entry API"); if (!secondSeated) yield break;
        bool secondLeft = villa.LeaveVilla(); Check(secondLeft, "second villa existing departure API"); if (!secondLeft) yield break;
        var point = Array.Find(NeonFastTravelPoints.All, p => p.Id == NeonFontanellesHouse.PropertyId);
        Check(point != null && point.Unlocked, "registered unlocked shared fast-travel destination");
        var map = FindFirstObjectByType<NeonWorldMap>();
        if (point != null && map != null)
        {
            bool opened=map.TryOpenMap();Check(opened,"shared world map opens for fast travel");
            if(!opened)yield break;
            typeof(NeonWorldMap).GetField("center",Hidden).SetValue(map,new Vector2(NeonFontanellesHouse.Origin.x,NeonFontanellesHouse.Origin.z));
            typeof(NeonWorldMap).GetField("worldSpan",Hidden).SetValue(map,1800f);
            yield return null;yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(folder,"16-world-map.png"));yield return null;
            yield return (IEnumerator)typeof(NeonWorldMap).GetMethod("Travel", Hidden).Invoke(map, new object[] { point });
            Check(Vector3.Distance(body.position, point.Position) < 8, "actual shared fast travel reaches Fontanelles road spawn");
        }
        var gps = new NeonGpsRoute();
        Check(gps.Calculate(new Vector3(0,.8f,40), new Vector2(NeonFontanellesHouse.GpsEntrance.x, NeonFontanellesHouse.GpsEntrance.z)), "shared GPS route to driveway mouth");
        // Move the streaming observer, not an unprotected body, so this test
        // also proves that the home is owned by its chunk and reappears once.
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        Transform oldObserver = streamer.player; var anchor = new GameObject("Fontanelles streaming acceptance anchor");
        var constraints = body.constraints; bool controls = car.enabled; car.enabled = false; body.constraints = RigidbodyConstraints.FreezeAll;
        anchor.transform.position = new Vector3(3500, .8f, 2500); streamer.player = anchor.transform;
        float streamDeadline = Time.realtimeSinceStartup + 80;
        while ((FindFirstObjectByType<NeonFontanellesHouse>() != null || !streamer.NeighborhoodReadyAt(anchor.transform.position, 1)) && Time.realtimeSinceStartup < streamDeadline) yield return null;
        Check(FindFirstObjectByType<NeonFontanellesHouse>() == null, "house unloads with its 1 km chunk");
        anchor.transform.position = NeonFontanellesHouse.Origin; streamDeadline = Time.realtimeSinceStartup + 80;
        float houseSlice = 0, reloadFrame = 0;
        while ((!streamer.NeighborhoodReadyAt(anchor.transform.position, 1) || FindFirstObjectByType<NeonFontanellesHouse>() == null) && Time.realtimeSinceStartup < streamDeadline)
        {
            if (streamer.LastBuildCell == NeonWorldStreamer.Cell(NeonFontanellesHouse.Origin) && streamer.LastBuildStage == "World destinations") houseSlice = (float)streamer.LastBuildMs;
            reloadFrame = Mathf.Max(reloadFrame, Time.unscaledDeltaTime * 1000); yield return null;
        }
        house = FindFirstObjectByType<NeonFontanellesHouse>();
        Check(house != null && FindObjectsByType<NeonFontanellesHouse>(FindObjectsSortMode.None).Length == 1, "exactly one house reloads with the chunk");
        results.Add("STREAM house-spawn-ms="+NeonFontanellesHouse.LastSpawnMilliseconds.ToString("F2")+" house/destination slice-ms=" + houseSlice.ToString("F2") + " entire neighborhood reload worst-frame-ms=" + reloadFrame.ToString("F2"));
        streamer.player = oldObserver; body.constraints = constraints; car.enabled = controls; Destroy(anchor);
        if (house == null) yield break;
        if (day != null) day.SetNight(true);
        yield return Photo("09-night", new Vector3(-31, 17, -34), new Vector3(0, 6, 0),45);
        yield return Photo("10-night-living",new Vector3(-1.8f,11.4f,1.3f),new Vector3(-9.3f,10.7f,-4.2f));
        if (day != null) day.SetNight(false);
        if(FunctionalOnly)yield break;
        yield return MeasureHouse();
    }
    // A new game opens the catalogue's starter home: apartment, two cars below.
    IEnumerator StarterHomeCheck()
    {
        var menu = FindFirstObjectByType<NeonPauseMenu>();
        var field = typeof(NeonPauseMenu).GetField("freshStartHome", BindingFlags.Static | BindingFlags.NonPublic);
        Check(field != null && (string)field.GetValue(null) == NeonFontanellesHouse.PropertyId &&
              NeonPlayerPropertyCatalog.Starter != null && NeonPlayerPropertyCatalog.Starter.StarterHome, "new games start in the Fontanelles starter home");
        bool started = menu != null && menu.StartInHouse(NeonPlayerPropertyCatalog.StarterHomeId);
        Check(started && villa.InFontanelles && walker.IsOnFoot && Vector3.Distance(walker.PlayerTransform.position, house.HouseSpawn) < .6f,
            "starter home opens on foot in the apartment");
        if (!started) yield break;
        yield return null; yield return new WaitForFixedUpdate();
        Check(selection.ParkedCount == 1, "starter garage holds the active car plus one parked car");
        Check(villa.TryLeaveFontanellesOnFoot(), "leave the starter home through the front door");
        yield return new WaitForSeconds(1.2f);
        bool seated = walker.TryTransferFoot(NeonFontanellesHouse.Point(new Vector3(-17.8f, .1f, -25f)), house.ExitRotation) && walker.TryEnterNearbyVehicle(false);
        Check(seated && !walker.IsOnFoot, "walk to the driveway car and get in");
        yield return new WaitForSeconds(.5f);
    }
    // Drive-in uses the shared Sa Cala presentation: wrong heading and a
    // blocked threshold are refused; an aimed car rolls in and the player
    // ends up on foot in the closed two-bay garage.
    IEnumerator DriveInCheck()
    {
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        car.enabled = true; walker.enabled = true; villa.enabled = true;
        if (follow != null) { follow.enabled = true; follow.PrepareAfterWorldLoad(); }
        Check(!walker.IsOnFoot && !villa.InVilla, "drive-in starts seated outside the house");
        house.RequestGateOpen(); yield return new WaitForSeconds(2.3f);
        Place(new Vector3(-20.5f, .8f, -2f), NeonFontanellesHouse.Rotation * Quaternion.Euler(0, -90, 0));
        for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
        Check(!villa.IsEntrySequencePlaying && !villa.InVilla, "car facing away from the shutter does not enter");
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube); block.name = "Acceptance-only drive-in obstruction";
        block.transform.position = NeonFontanellesHouse.Point(new Vector3(-10f, 1f, -2f)); Physics.SyncTransforms();
        Place(new Vector3(-20.5f, .8f, -2f), house.GarageEntryRotation);
        for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
        Check(!villa.IsEntrySequencePlaying && !villa.InVilla, "occupied garage threshold blocks the drive-in");
        Place(new Vector3(-20.5f, .8f, -2f), NeonFontanellesHouse.Rotation * Quaternion.Euler(0, -90, 0));
        Destroy(block); yield return null; yield return new WaitForSeconds(3.2f);
        Place(new Vector3(-22.6f, .8f, -2.3f), house.GarageEntryRotation * Quaternion.Euler(0, -8, 0));
        float deadline = Time.time + 4; bool begun = false;
        while (Time.time < deadline && !(begun = villa.IsEntrySequencePlaying)) yield return new WaitForFixedUpdate();
        Check(begun, "car aimed at the open shutter starts the drive-in presentation");
        if (!begun) yield break;
        yield return new WaitForSeconds(1.4f); yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(folder, "19-drive-in-presentation.png"));
        deadline = Time.time + 8;
        while (Time.time < deadline && !(villa.InFontanelles && walker.IsOnFoot)) yield return null;
        Check(villa.InFontanelles && walker.IsOnFoot && selection.ParkedCount == 1, "drive-in ends on foot in the garage beside both cars");
        Check(!house.GateRequestedOpen, "shutter closes behind the arrived car");
        Check(selection.TryGetActiveParkingPose(out var arrivedBay, out _) && Vector3.Distance(body.position, arrivedBay) < .05f &&
              body.constraints == RigidbodyConstraints.FreezeAll, "arrived car parked in its own bay and held");
        yield return new WaitForSeconds(2.6f);
        Check(!house.GateOpen, "garage is a closed room after the arrival");
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(folder, "20-arrival-in-garage.png"));
        yield return null; yield return null;
        Check(villa.TryLeaveFontanellesOnFoot(), "leave on foot after the drive-in");
        yield return new WaitForSeconds(1.2f);
    }
    void Place(Vector3 local, Quaternion rotation)
    {
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = NeonFontanellesHouse.Point(local); body.rotation = rotation;
        car.transform.SetPositionAndRotation(body.position, rotation); Physics.SyncTransforms();
    }
    const float ApartmentY=NeonFontanellesHouse.ApartmentLevel;
    IEnumerator KitchenWalk()
    {
        Check(walker.TryRestoreVillaFootPose(house.HouseSpawn,house.HouseFacing,house.transform),"kitchen traversal starts at apartment entry");
        var path=new[]{new Vector3(-1.6f,ApartmentY,-5.5f),new Vector3(-9.15f,ApartmentY,-5.5f),new Vector3(-9.15f,ApartmentY,-3.73f),new Vector3(-12.41f,ApartmentY,-2.21f),new Vector3(-12.45f,ApartmentY,5.8f),new Vector3(-10.5f,ApartmentY,5.8f)};
        for(int i=0;i<path.Length;i++)yield return WalkTo(path[i],"actual kitchen access path "+i);
        for(int i=path.Length-2;i>=0;i--)yield return WalkTo(path[i],"actual return from kitchen "+i);
        yield return WalkTo(new Vector3(-2,ApartmentY,.7f),"return from kitchen to apartment entrance");
    }
    IEnumerator DirectDoorTransferChecks()
    {
        bool noHall=true;
        foreach(var part in house.GetComponentsInChildren<Transform>())
            if(part.name.StartsWith("Stair ") || part.name.StartsWith("Shared lobby") || part.name.Contains("stair guard"))noHall=false;
        Check(noHall,"no hallway or staircase in the house prefab");
        villa.TryCaptureInteriorState(out var legacy);
        legacy.onFoot=true;legacy.playerPosition=NeonFontanellesHouse.Point(new Vector3(1.6f,3.3f,-3));
        Check(villa.TryRestoreInteriorState(legacy) && Vector3.Distance(walker.PlayerTransform.position,house.HouseSpawn)<.5f,"legacy removed-corridor save falls back safely to apartment");
        var obstruction=GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstruction.name="Acceptance-only blocked pedestrian arrivals";
        obstruction.transform.position=NeonFontanellesHouse.Point(new Vector3(-3,1,-4));obstruction.transform.localScale=new Vector3(8,2.4f,6);Physics.SyncTransforms();
        Vector3 before=walker.PlayerTransform.position;
        Check(!villa.TryFontanellesApartmentToGarage() && Vector3.Distance(before,walker.PlayerTransform.position)<.05f,"occupied garage pedestrian arrivals refuse transfer safely");
        Destroy(obstruction);yield return null;yield return null;Physics.SyncTransforms();
        Check(walker.TryRestoreVillaFootPose(NeonFontanellesHouse.Point(new Vector3(-1.4f,ApartmentY+.06f,.7f)),house.HouseFacing,house.transform),"apartment exit approach supported");
        var cc=walker.PlayerTransform.GetComponent<CharacterController>();float deadline=Time.realtimeSinceStartup+6;
        while(Time.realtimeSinceStartup<deadline && NeonFontanellesHouse.Local(cc.transform.position).y>5)
        {cc.Move((Vector3.right+Vector3.down*2)*Time.deltaTime);yield return null;}
        Check(Vector3.Distance(cc.transform.position,house.GarageFootSpawn)<.5f && villa.InFontanelles && walker.IsOnFoot,"walking out of apartment door spawns character directly in garage");
        Check(body.constraints==RigidbodyConstraints.FreezeAll && selection.ParkedCount==1,"door transfer preserves two cars and stationary chassis");
        yield return WalkTo(new Vector3(-5,0,5.8f),"walk to garage apartment door without corridor");
        deadline=Time.realtimeSinceStartup+6;
        while(Time.realtimeSinceStartup<deadline && NeonFontanellesHouse.Local(cc.transform.position).y<5)
        {cc.Move((Vector3.forward+Vector3.down*2)*Time.deltaTime);yield return null;}
        Check(Vector3.Distance(cc.transform.position,house.HouseSpawn)<.5f,"garage apartment door returns directly to living room");
    }
    IEnumerator MeasureHouse()
    {
        var constraints=body.constraints;bool controls=car.enabled;car.enabled=false;body.constraints=RigidbodyConstraints.FreezeAll;
        try{yield return Metrics(true);yield return Metrics(false);}
        finally{body.constraints=constraints;car.enabled=controls;}
    }
    bool ParkedPaintMatches(string id,Color expected)
    {
        var parked=typeof(VillaVehicleSelection).GetField("parked",Hidden).GetValue(selection) as Dictionary<string,GameObject>;
        if(parked==null || !parked.TryGetValue(id,out var model) || model==null)return false;
        var classify=typeof(NeonTuningProfile).GetMethod("MaterialKind",BindingFlags.Static|BindingFlags.NonPublic);
        if(classify==null)return false;
        var block=new MaterialPropertyBlock();int checkedPaint=0;
        foreach(var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            if(id=="c63_coupe" && renderer.name.ToLowerInvariant().Contains("interior"))continue;
            var materials=renderer.sharedMaterials;
            for(int slot=0;slot<materials.Length;slot++)
            {
                var material=materials[slot];if(material==null || (int)classify.Invoke(null,new object[]{id,material.name})!=1)continue;
                string property=material.HasProperty("_BaseColor")?"_BaseColor":material.HasProperty("baseColorFactor")?"baseColorFactor":material.HasProperty("_Color")?"_Color":null;
                if(property==null)continue;
                renderer.GetPropertyBlock(block,slot);Color actual=block.GetColor(property);
                if(Mathf.Abs(actual.r-expected.r)>.015f || Mathf.Abs(actual.g-expected.g)>.015f || Mathf.Abs(actual.b-expected.b)>.015f)return false;
                checkedPaint++;
            }
        }
        return checkedPaint>0;
    }
    bool StandBesideActive()
    {
        if (!walker.IsOnFoot || !selection.TryGetActiveParkingPose(out var bay, out var rotation)) return false;
        foreach (var offset in new[] { new Vector3(-1.9f,0,0),new Vector3(1.9f,0,0),new Vector3(-2.3f,0,0),new Vector3(2.3f,0,0) })
        {
            Vector3 foot = bay + rotation * offset; foot.y = bay.y - .76f + .06f;
            if (walker.TryTransferFoot(foot, rotation)) return true;
        }
        return false;
    }
    IEnumerator WalkTo(Vector3 local, string label)
    {
        Vector3 target = NeonFontanellesHouse.Point(local); var cc = walker.PlayerTransform.GetComponent<CharacterController>();
        float deadline = Time.realtimeSinceStartup + Mathf.Max(6, Vector3.Distance(cc.transform.position, target) / 2.3f + 5);
        while (Time.realtimeSinceStartup < deadline)
        {
            Vector3 delta = target - cc.transform.position; delta.y = 0;
            if (delta.magnitude < .12f) break;
            cc.Move((delta.normalized * 2.3f + Vector3.down * 2) * Time.deltaTime); yield return null;
        }
        var actual = NeonFontanellesHouse.Local(cc.transform.position);
        Check(Vector2.Distance(new Vector2(actual.x, actual.z), new Vector2(local.x, local.z)) < .25f && Mathf.Abs(actual.y - local.y) < .5f,
            label + " at " + actual);
    }
    IEnumerator Photo(string name, Vector3 position, Vector3 target, float fov = 65, float roll = 0)
    {
        var follow = FindFirstObjectByType<PrototypeFollowCamera>(); if (follow != null) follow.enabled = false;
        if (walker != null) walker.enabled = false;
        var hiddenHud=new List<Behaviour>();
        var hiddenBody=new List<Renderer>();
        if(walker!=null && walker.PlayerTransform!=null)foreach(var renderer in walker.PlayerTransform.GetComponentsInChildren<Renderer>(true))
            if(renderer.enabled){hiddenBody.Add(renderer);renderer.enabled=false;}
        void Hide(Behaviour behaviour){if(behaviour!=null && behaviour.enabled){hiddenHud.Add(behaviour);behaviour.enabled=false;}}
        Hide(car);Hide(villa);Hide(car.GetComponent<PrototypeDrivingHUD>());Hide(FindFirstObjectByType<NeonWorldMap>());Hide(NeonSaveSystem.Instance);Hide(car.GetComponent<PrototypeTimeTrial>());
        camera.transform.position = NeonFontanellesHouse.Point(position);
        camera.transform.rotation = Quaternion.LookRotation(NeonFontanellesHouse.Point(target) - camera.transform.position) * Quaternion.Euler(0,0,roll);
        camera.fieldOfView = fov;
        try
        {
            yield return null; yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return null; yield return null;
        }
        finally
        {
            foreach(var behaviour in hiddenHud)if(behaviour!=null)behaviour.enabled=true;
            foreach(var renderer in hiddenBody)if(renderer!=null)renderer.enabled=true;
        }
    }
    IEnumerator Metrics(bool enabledHouse)
    {
        using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        using var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        using var passes = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        house.gameObject.SetActive(enabledHouse);
        yield return Photo(enabledHouse ? "metrics-house" : "metrics-baseline", new Vector3(-31, 17, -34), new Vector3(0, 6, 0));
        Debug.Log("FONTANELLES PERFORMANCE WAITING FOR FOCUS " + enabledHouse);
        float focusedSince=Time.realtimeSinceStartup;
        while(Time.realtimeSinceStartup-focusedSince<1f)
        {
            if(!Application.isFocused || !File.Exists(Path.Combine(folder,"performance-ready")))focusedSince=Time.realtimeSinceStartup;
            yield return null;
        }
        Debug.Log("FONTANELLES PERFORMANCE FOCUSED SAMPLE START " + enabledHouse);
        yield return new WaitForSeconds(2);
        var frames = new List<float>(); float end = Time.realtimeSinceStartup + 20;bool focused=true,exclusive=true;
        double drawSum = 0, triangleSum = 0, passSum = 0;
        while (Time.realtimeSinceStartup < end)
        {
            yield return null; frames.Add(Time.unscaledDeltaTime * 1000);
            focused&=Application.isFocused;
            exclusive&=File.Exists(Path.Combine(folder,"performance-ready"));
            if (draws.Valid) drawSum += draws.LastValue;
            if (triangles.Valid) triangleSum += triangles.LastValue;
            if (passes.Valid) passSum += passes.LastValue;
        }
        File.WriteAllText(Path.Combine(folder,enabledHouse?"frames-house-ms.json":"frames-house-hidden-ms.json"),"["+string.Join(",",frames.ConvertAll(f=>f.ToString("F4",System.Globalization.CultureInfo.InvariantCulture)))+"]");
        frames.Sort(); float sum = 0; foreach (float frame in frames) sum += frame;
        float worstSum = 0; int tail = Mathf.Max(1, frames.Count / 100); for (int i = frames.Count - tail; i < frames.Count; i++) worstSum += frames[i];
        results.Add("METRIC " + (enabledHouse ? "house" : "house-hidden-baseline") + " FPS=" + (1000 * frames.Count / sum).ToString("F1") +
            " 1%-low=" + (1000 * tail / worstSum).ToString("F1") + " p99-ms=" + frames[Mathf.Min(frames.Count - 1, Mathf.FloorToInt(frames.Count * .99f))].ToString("F2") +
            " allocated-MB=" + (Profiler.GetTotalAllocatedMemoryLong() / 1048576f).ToString("F1") +
            " draw-calls=" + (draws.Valid ? (drawSum / frames.Count).ToString("F0") : "unavailable") +
            " triangles=" + (triangles.Valid ? (triangleSum / frames.Count).ToString("F0") : "unavailable") +
            " setpass=" + (passes.Valid ? (passSum / frames.Count).ToString("F0") : "unavailable"));
        using(var process=System.Diagnostics.Process.GetCurrentProcess())
        {
            process.Refresh();
            results.Add("PROCESS "+(enabledHouse?"house":"house-hidden")+(process.WorkingSet64>0?" working-set-MB="+(process.WorkingSet64/1048576f).ToString("F1")+" private-MB="+(process.PrivateMemorySize64/1048576f).ToString("F1"):" managed process counters unavailable; see OS memory samples"));
        }
        Check(focused,"performance sample stayed focused: "+(enabledHouse?"house":"house-hidden"));
        Check(exclusive,"exclusive native performance: "+(enabledHouse?"house":"house-hidden"));
        house.gameObject.SetActive(true);
    }
}
