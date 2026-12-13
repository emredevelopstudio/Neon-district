#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

// Optional Editor-only fleet evidence. Never normal Full14/FPS acceptance.
[InitializeOnLoad]
public static class NeonFleetVisualBudgetValidation
{
    const string Flag = "NeonFleetVisualBudgetValidation.Running";
    public const string OutputFlag = "-neon-fleet-visual-budget-output";
    static NeonFleetVisualBudgetValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonMapEditorProjectGuard.Require();
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-quit") >= 0 || Array.IndexOf(args, "-nographics") >= 0 || Array.IndexOf(args, NeonCityQaPlayerPrefs.Flag) >= 0)
                throw new InvalidOperationException("Asynchronous real-graphics fleet fixture requires no -quit/-nographics/stock-single-car flag");
            int at = Array.IndexOf(args, OutputFlag);
            if (at < 0 || at + 1 >= args.Length || !Path.IsPathRooted(args[at + 1])) throw new InvalidOperationException("Explicit absolute fresh fleet output required");
            string output = Path.GetFullPath(args[at + 1]);
            string allowed = Path.GetFullPath(Path.Combine(Application.dataPath, "../Projektmaterial/"));
            if (!output.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || Directory.Exists(output)) throw new InvalidOperationException("Fresh MAIN Projektmaterial output required");
            // Establish the same Editor in-memory backend used by the current
            // stock initialization fixture. Do not use the older text-regex
            // scanner: comments in inert QA files are not preference accesses.
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                throw new InvalidOperationException("Fresh nonplaying isolated batch session required");
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved source scene prevents fleet fixture");
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            SessionState.SetBool(Flag + ".Complete", false); SessionState.SetBool(Flag, true);
            Directory.CreateDirectory(output); SessionState.SetString(Flag + ".Output", output);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (SessionState.GetBool(Flag, false)) NeonPhase5AIsolatedPrefs.End(Flag);
            EditorApplication.Exit(1);
        }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Actual seventeen-car visual budget fixture").AddComponent<NeonFleetVisualBudgetRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static string Output => SessionState.GetString(Flag + ".Output", "");
    public static void Finish(bool completed) { NeonInputBindings.EndValidationInput(); NeonPhase5AIsolatedPrefs.Complete(Flag, completed); }
}

public sealed class NeonFleetVisualBudgetTap : MonoBehaviour
{
    public Renderer target;
    public int serial;
    void OnWillRenderObject()
    {
        if (target != null && target.enabled && target.gameObject.activeInHierarchy && !target.forceRenderingOff)
            NeonFleetVisualBudgetRunner.Observe(this, Camera.current);
    }
}

public sealed class NeonFleetVisualBudgetRunner : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    [Serializable] public sealed class Budget
    {
        public string rendererPath, mesh, type, unavailableMeshGeometryReason;
        public bool nativeMeshGeometryAvailable;
        public bool enabled, active, forceRenderingOff, cameraCullCallbackObserved, nativeAutomaticLodUnresolved;
        public int vertices, submeshes, materialSlots, forceMeshLod;
        public long meshTriangleOccurrences;
        public string[] materials, shaders;
    }
    [Serializable] public sealed class ImageRow
    {
        public string label, path, sha256;
        public bool productionCockpitCameraUsed, productionFirstPersonState, productionFollowEnabled;
        public Vector3 cameraWorldPosition, cameraWorldEuler, productionDriverEyeLocal;
        public float cameraFieldOfView, cameraNearClipPlane, productionConfiguredPitch;
        public string cameraContract = "Exterior authored pose, or a snapshot of the actual enabled production first-person camera after normal view cycling and settled LateUpdates. No copied model-specific profiles.";
        public int width = 1920, height = 1080, cameraCallbacks, beginCameraCallbacks, endCameraCallbacks, materialSlots, unavailableMeshGeometryRenderers;
        public long cameraVisibleMeshTriangleOccurrences;
        public bool positiveVisibleControlObserved, negativeBehindCameraControlRejected, complete;
        public string scope = "Actual per-camera post-culling OnWillRenderObject observations, deduplicated per renderer/capture. Mesh triangle occurrences/material slots are visible geometry budgets, not GPU pass/draw submissions, fragment cost, shadow triangles or FPS.";
        public List<Budget> renderers = new List<Budget>();
    }
    [Serializable] public sealed class MaterialRow
    {
        public string material, shader, property, texture, graphicsFormat;
        public bool dataMap, srgb;
    }
    [Serializable] public sealed class Rig
    {
        public string component;
        public int colliderBindings;
        public bool fourDistinctActualWheelColliders;
        public List<string> status = new List<string>();
    }
    [Serializable] public sealed class Vehicle
    {
        public string id, canonicalResource, effectiveAssetPath, sourceAssetGuid, physicsBefore, physicsAfter;
        public bool actualNormalSelectorUsed, physicsUnchangedDuringGallery, hierarchyUnchangedDuringGallery;
        public bool actualBoundPoseSteeringChecksPassed;
        public int actualBoundPoseSteeringChecks;
        public bool sourceHierarchyOrCanonicalMeshesModified = false, photorealAccepted = false, dynamicDriveRigExercised = false;
        public int enabledRenderers, allRenderers, badSrgbDataMaps, missingMaterialsOrShaders, existingOpeningCatalogPanels, approvedOpeningCatalogPanels, unavailableEnabledMeshGeometryRenderers;
        public long enabledMeshTriangleOccurrences;
        public List<Budget> enabledInventory = new List<Budget>();
        public List<MaterialRow> materialMaps = new List<MaterialRow>();
        public List<Rig> rigs = new List<Rig>();
        public List<ImageRow> images = new List<ImageRow>();
    }
    [Serializable] public sealed class Report
    {
        public bool completed, nativeExecuted = true, actualRoutesCovered, saveIsolated, assetsModified = false;
        public bool acceptanceEligible = false, promotionEligible = false, full14Acceptance = false, fpsAcceptance = false, all17VisualsAccepted = false, wholeWorldFinished = false;
        public string failure, scope = "Actual normal production selector and bound models, per-camera render observations, material formats, binding availability and current day/night/cockpit pixels. Human visual review plus a separate native dynamic-drive/steering/opening/tuning suite are mandatory. This fixture does not certify photoreal quality or dynamic rig motion.";
        public List<Vehicle> vehicles = new List<Vehicle>();
    }
    static Camera activeCamera;
    static Transform activeRoot;
    static ImageRow activeImage;
    static Renderer positiveControl, negativeControl;
    static int captureSerial;
    static void Need(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    static string Hash(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    static string PhysicsOf(PrototypeCarController car)
    {
        string value = JsonUtility.ToJson(car.CurrentVehicleProfile) + "|" + EditorJsonUtility.ToJson(car.GetComponent<Rigidbody>());
        foreach (var wheel in car.wheels) value += "|" + EditorJsonUtility.ToJson(wheel.collider);
        return Hash(System.Text.Encoding.UTF8.GetBytes(value));
    }
    static string HierarchyOf(Transform root)
    {
        var rows = new List<string>();
        foreach (Transform node in root.GetComponentsInChildren<Transform>(true)) rows.Add(PathOf(root, node) + "|" + node.GetEntityId() + "|" + (node.parent != null ? node.parent.GetEntityId().ToString() : "root"));
        rows.Sort(StringComparer.Ordinal); return Hash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", rows)));
    }
    static string PathOf(Transform root, Transform node)
    {
        string path = "";
        while (node != null && node != root) { path = node.name + "#" + node.GetSiblingIndex() + (path.Length == 0 ? "" : "/" + path); node = node.parent; }
        return path;
    }
    static Budget Describe(Renderer renderer, Transform root)
    {
        Mesh mesh = null;
        if (renderer is SkinnedMeshRenderer skin) mesh = skin.sharedMesh;
        else
        {
            // Unity-generated TextMesh renderers have no public MeshFilter.
            // Use Unity's null comparison: ?. bypasses its missing-object guard.
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter != null) mesh = filter.sharedMesh;
        }
        var row = new Budget { rendererPath = PathOf(root, renderer.transform), type = renderer.GetType().Name,
            enabled = renderer.enabled, active = renderer.gameObject.activeInHierarchy, forceRenderingOff = renderer.forceRenderingOff,
            forceMeshLod = renderer.forceMeshLod, nativeMeshGeometryAvailable = mesh != null };
        if (mesh != null)
        {
            row.mesh = mesh.name; row.vertices = mesh.vertexCount; row.submeshes = mesh.subMeshCount;
            row.nativeAutomaticLodUnresolved = mesh.lodCount > 1 && renderer.forceMeshLod < 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                if (mesh.lodCount > 1 && renderer.forceMeshLod >= 0)
                {
                    var ranges = new List<MeshLodRange>(); mesh.GetLods(ranges, sub);
                    row.meshTriangleOccurrences += ranges[Mathf.Min(renderer.forceMeshLod, ranges.Count - 1)].indexCount / 3;
                }
                else row.meshTriangleOccurrences += mesh.GetIndexCount(sub) / 3;
            }
        }
        else row.unavailableMeshGeometryReason = renderer.GetComponent<TextMesh>() != null
            ? "Unity-generated TextMesh geometry has no public MeshFilter; renderer/material/camera observations retained, triangle count unavailable"
            : "Renderer exposes neither a live MeshFilter mesh nor a SkinnedMeshRenderer mesh; triangle count unavailable";
        var materials = renderer.sharedMaterials; row.materialSlots = materials.Length;
        row.materials = new string[materials.Length]; row.shaders = new string[materials.Length];
        for (int i = 0; i < materials.Length; i++) { var material = materials[i]; row.materials[i] = material != null ? material.name : "MISSING"; row.shaders[i] = material != null && material.shader != null ? material.shader.name : "MISSING"; }
        return row;
    }
    public static void Observe(NeonFleetVisualBudgetTap tap, Camera camera)
    {
        if (activeImage == null || camera != activeCamera || tap.serial == captureSerial) return;
        tap.serial = captureSerial;
        if (tap.target == positiveControl) { activeImage.positiveVisibleControlObserved = true; return; }
        if (tap.target == negativeControl) { activeImage.negativeBehindCameraControlRejected = false; return; }
        var row = Describe(tap.target, activeRoot); row.cameraCullCallbackObserved = true;
        activeImage.renderers.Add(row); activeImage.cameraCallbacks++;
        if (!row.nativeMeshGeometryAvailable) activeImage.unavailableMeshGeometryRenderers++;
        activeImage.cameraVisibleMeshTriangleOccurrences += row.meshTriangleOccurrences; activeImage.materialSlots += row.materialSlots;
    }
    static void BeginCamera(ScriptableRenderContext context, Camera camera) { if (activeImage != null && camera == activeCamera) activeImage.beginCameraCallbacks++; }
    static void EndCamera(ScriptableRenderContext context, Camera camera) { if (activeImage != null && camera == activeCamera) activeImage.endCameraCallbacks++; }
    IEnumerator Start()
    {
        var report = new Report(); var test = Run(report);
        while (true)
        {
            bool more; object current = null;
            try { more = test.MoveNext(); if (more) current = test.Current; }
            catch (Exception error) { report.failure = error.ToString(); Save(report); Debug.LogException(error); NeonFleetVisualBudgetValidation.Finish(false); yield break; }
            if (!more) { report.completed = report.actualRoutesCovered = report.vehicles.Count == 17; Save(report); NeonFleetVisualBudgetValidation.Finish(report.completed); yield break; }
            yield return current;
        }
    }
    static void Save(Report report) { File.WriteAllText(Path.Combine(NeonFleetVisualBudgetValidation.Output, "Fleet-Visual-Budget.json"), JsonUtility.ToJson(report, true)); }
    IEnumerator Run(Report report)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 420;
        while (NeonWorldLoading.IsLoading || FindAnyObjectByType<PrototypeCarController>() == null)
        { Need(Time.realtimeSinceStartupAsDouble < deadline, "Actual world startup timeout"); yield return null; }
        for (int i = 0; i < 8; i++) yield return null;
        report.saveIsolated = SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) && NeonSaveSystem.IsDiagnosticRun && NeonAudioOutput.TestMuted;
        Need(report.saveIsolated, "Native preference/save/audio isolation absent");
            var car = FindAnyObjectByType<PrototypeCarController>(); var body = car.GetComponent<Rigidbody>();
        var selection = car.GetComponent<VillaVehicleSelection>(); var main = Camera.main; var follow = main.GetComponent<PrototypeFollowCamera>();
        Need(selection != null && follow != null && car.wheels.Length == 4, "Production selector/camera/four physical wheels absent");
        var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        var load = typeof(VillaVehicleSelection).GetMethod("LoadVisualAsset", Hidden);
        var fleet = typeof(GarageVehicleCollection).GetField("StandardFleetIds", Hidden).GetValue(null) as IEnumerable;
        Need(apply != null && load != null && fleet != null, "Actual selector/fleet contracts absent");
        var ids = new List<string>(); foreach (var id in fleet) ids.Add((string)id); Need(ids.Count == 17 && new HashSet<string>(ids).Count == 17, "Actual standard fleet must contain exactly seventeen distinct IDs");
        car.ClearDriverInput(); car.enabled = false; body.isKinematic = true;
        foreach (var id in ids)
        {
            Need((bool)apply.Invoke(selection, new object[] { id, false }), "Normal selector failed: " + id);
            // Let normal Start/LateUpdate/owned batch/cockpit initializers settle.
            for (int i = 0; i < 8; i++) yield return null;
            var root = car.transform.Find("Selected car - " + id); Need(root != null && selection.ActiveVehicleId == id, "Actual selected root mismatch");
            var asset = load.Invoke(null, new object[] { id }) as GameObject; Need(asset != null, "Actual effective asset unavailable");
            var row = new Vehicle { id = id, canonicalResource = VillaVehicleSelection.ResourcePath(id), effectiveAssetPath = AssetDatabase.GetAssetPath(asset), actualNormalSelectorUsed = true };
            row.sourceAssetGuid = AssetDatabase.AssetPathToGUID(row.effectiveAssetPath); report.vehicles.Add(row);
            var actualPoses = new HashSet<NeonWheelVisualPose>();
            foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component == null) throw new InvalidOperationException("Missing selected visual script");
                var rig = new Rig { component = component.GetType().FullName };
                var bound = new HashSet<WheelCollider>();
                foreach (var componentField in component.GetType().GetFields(Hidden))
                {
                    if (componentField.Name != "wheels" && componentField.Name != "poses") continue;
                    var wheels = componentField.GetValue(component) as IEnumerable;
                    if (wheels == null || componentField.FieldType == typeof(string)) continue;
                    foreach (var wheel in wheels)
                    {
                        if (wheel == null) continue;
                        if (wheel is NeonWheelVisualPose directPose)
                        {
                            actualPoses.Add(directPose);
                            foreach (var actual in car.wheels) if (actual.collider == directPose.Collider) bound.Add(directPose.Collider);
                            continue;
                        }
                        foreach (var field in wheel.GetType().GetFields(Hidden))
                        {
                            var value = field.GetValue(wheel);
                            if (value is NeonWheelVisualPose pose) actualPoses.Add(pose);
                            if (value is WheelCollider collider) foreach (var actual in car.wheels) if (actual.collider == collider) bound.Add(collider);
                        }
                    }
                }
                rig.colliderBindings = bound.Count; rig.fourDistinctActualWheelColliders = bound.Count == 4;
                foreach (var property in component.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
                    if (property.GetIndexParameters().Length == 0 && property.CanRead && (property.PropertyType == typeof(bool) || property.PropertyType == typeof(int)) &&
                        (property.Name.Contains("Ready") || property.Name.Contains("Connected") || property.Name.Contains("Bound") || property.Name.Contains("Steering")))
                        rig.status.Add(property.Name + "=" + property.GetValue(component));
                if (rig.colliderBindings > 0 || rig.status.Count > 0) row.rigs.Add(rig);
            }
            Need(row.rigs.Exists(r => r.fourDistinctActualWheelColliders), "No selected visual rig proves four actual distinct WheelCollider bindings: " + id);
            var openingCatalog = Resources.Load<NeonVehicleOpeningCatalog>("VehicleOpenings/" + id);
            if (openingCatalog != null)
            {
                row.existingOpeningCatalogPanels = openingCatalog.panels != null ? openingCatalog.panels.Length : 0;
                row.approvedOpeningCatalogPanels = openingCatalog.approved ? row.existingOpeningCatalogPanels : 0;
            }
            Need(actualPoses.Count == 4, "Exactly four actual shared wheel-pose owners required, never inferred from names: " + id);
            var steeringTelemetry = typeof(PrototypeCarController).GetField("currentSteeringAngle", Hidden);
            Need(steeringTelemetry != null, "Current production steering telemetry contract absent");
            var previousSteering = (float)steeringTelemetry.GetValue(car); var priorAngles = new float[4];
            for (int i = 0; i < 4; i++) priorAngles[i] = car.wheels[i].collider.steerAngle;
            try
            {
                foreach (int sign in new[] { 1, -1 })
                {
                    steeringTelemetry.SetValue(car, 4f * sign);
                    foreach (var physical in car.wheels) physical.collider.steerAngle = physical.steering ? 12f * sign : 0f;
                    yield return new WaitForSecondsRealtime(.4f);
                    foreach (var pose in actualPoses)
                    {
                        Need(pose.Collider != null && pose.Steering != null && pose.Rolling != null && pose.Rolling.GetComponentInChildren<Renderer>() != null,
                            "Actual bound wheel geometry/owners absent");
                        Need(Quaternion.Angle(pose.Steering.localRotation, Quaternion.AngleAxis(pose.Collider.steerAngle, Vector3.up)) < .1f,
                            "Actual rendered-frame wheel pose did not follow its own collider steering command");
                        row.actualBoundPoseSteeringChecks++;
                    }
                }
                row.actualBoundPoseSteeringChecksPassed = row.actualBoundPoseSteeringChecks == 8;
            }
            finally
            {
                steeringTelemetry.SetValue(car, previousSteering);
                for (int i = 0; i < 4; i++) car.wheels[i].collider.steerAngle = priorAngles[i];
            }
            for (int i = 0; i < 4; i++) yield return null;
            var taps = new List<NeonFleetVisualBudgetTap>(); var materials = new HashSet<Material>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Need(renderer.GetComponents<Renderer>().Length == 1, "Callback attribution requires one exact renderer on each original GameObject");
                row.allRenderers++; var description = Describe(renderer, root);
                if (description.enabled && description.active && !description.forceRenderingOff) { row.enabledRenderers++; row.enabledMeshTriangleOccurrences += description.meshTriangleOccurrences; row.enabledInventory.Add(description); if (!description.nativeMeshGeometryAvailable) row.unavailableEnabledMeshGeometryRenderers++; }
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null || material.shader == null || material.shader.name.Contains("Error")) { row.missingMaterialsOrShaders++; continue; }
                    if (!materials.Add(material)) continue;
                    foreach (string property in new[] { "normalTexture", "metallicRoughnessTexture", "occlusionTexture", "clearcoatNormalTexture", "clearcoatRoughnessTexture", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" })
                    {
                        if (!material.HasProperty(property)) continue; var texture = material.GetTexture(property); if (texture == null) continue;
                        bool srgb = GraphicsFormatUtility.IsSRGBFormat(texture.graphicsFormat);
                        row.materialMaps.Add(new MaterialRow { material = material.name, shader = material.shader.name, property = property, texture = texture.name, graphicsFormat = texture.graphicsFormat.ToString(), dataMap = true, srgb = srgb });
                        if (srgb) row.badSrgbDataMaps++;
                    }
                }
                var tap = renderer.gameObject.AddComponent<NeonFleetVisualBudgetTap>(); tap.target = renderer; taps.Add(tap);
            }
            row.physicsBefore = PhysicsOf(car); string hierarchyBefore = HierarchyOf(root);
            var light = FindAnyObjectByType<NeonCityLighting>(); Need(light != null, "Actual world lighting absent");
            light.SetNight(false); yield return new WaitForSecondsRealtime(2);
            Need(light.SkyReflectionReady, "Actual day reflection not ready");
            Capture(row, root, car.transform, main, "front-left-day", new Vector3(-5.7f, 1.8f, 6.8f), new Vector3(0, .05f, 0), 45);
            Capture(row, root, car.transform, main, "rear-right-day", new Vector3(4.7f, 1.8f, -6.5f), new Vector3(0, .05f, 0), 45);
            var cockpitDay = CaptureProductionCockpit(row, root, car.transform, main, follow, "cockpit-day");
            while (cockpitDay.MoveNext()) yield return cockpitDay.Current;
            light.SetNight(true); yield return new WaitForSecondsRealtime(2);
            Need(light.SkyReflectionReady, "Actual night reflection not ready");
            Capture(row, root, car.transform, main, "front-left-night", new Vector3(-5.7f, 1.8f, 6.8f), new Vector3(0, .05f, 0), 45);
            var cockpitNight = CaptureProductionCockpit(row, root, car.transform, main, follow, "cockpit-night");
            while (cockpitNight.MoveNext()) yield return cockpitNight.Current;
            row.physicsAfter = PhysicsOf(car); row.physicsUnchangedDuringGallery = row.physicsBefore == row.physicsAfter;
            row.hierarchyUnchangedDuringGallery = hierarchyBefore == HierarchyOf(root);
            foreach (var tap in taps) Destroy(tap);
            Need(row.physicsUnchangedDuringGallery && row.hierarchyUnchangedDuringGallery, "Gallery changed original physics/hierarchy");
            Need(row.missingMaterialsOrShaders == 0 && row.badSrgbDataMaps == 0, "Actual material/shader/data-space defects detected; preserve failed evidence");
            Save(report);
        }
    }
    // Editor-only: exercise the existing view-cycle implementation. Production
    // owns the eye, pitch, lens, clip plane and view-dependent glass behaviour.
    // No runtime profile table or renderer visibility policy is duplicated here.
    static IEnumerator CaptureProductionCockpit(Vehicle vehicle, Transform selected, Transform car, Camera main, PrototypeFollowCamera follow, string label)
    {
        Need(follow != null && follow.isActiveAndEnabled && follow.GetComponent<Camera>() == main && !follow.ShowroomActive,
            "Actual enabled non-showroom production follow camera required");
        var toggle = typeof(PrototypeFollowCamera).GetMethod("ToggleView", Hidden);
        var outside = typeof(PrototypeFollowCamera).GetField("outsideView", Hidden);
        Need(toggle != null && outside != null, "Production view-cycle contract absent");
        bool priorFirstPerson = follow.IsFirstPerson;
        object priorOutside = outside.GetValue(follow);
        try
        {
            for (int step = 0; !follow.IsFirstPerson && step < 4; step++) toggle.Invoke(follow, null);
            Need(follow.IsFirstPerson && !follow.ForceChaseView, "Normal view cycle did not enter the selected model cockpit");
            // yield null works in the owned batch Editor. Give every normal
            // C63/G82/other adapter several complete Update/LateUpdate frames;
            // do not use WaitForEndOfFrame, which may not run in batch mode.
            for (int frame = 0; frame < 4; frame++) yield return null;
            // This existing loading hook evaluates the same production camera
            // at its current first-person state, including the real pitch/.05 clip.
            follow.PrepareAfterWorldLoad();
            Need(follow.IsFirstPerson && follow.isActiveAndEnabled && Mathf.Abs(main.nearClipPlane - .05f) < .00001f,
                "Production first-person camera/clip was not evaluated");
            Need(Mathf.Abs(main.fieldOfView - PrototypeFollowCamera.CockpitFieldOfView) < .01f,
                "Actual stationary production cockpit lens has not settled to its configured field of view");
            Capture(vehicle, selected, car, main, label, Vector3.zero, Vector3.forward, 0, main, follow);
        }
        finally
        {
            for (int step = 0; (follow.IsFirstPerson != priorFirstPerson || !Equals(outside.GetValue(follow), priorOutside)) && step < 4; step++)
                toggle.Invoke(follow, null);
            Need(follow.IsFirstPerson == priorFirstPerson && Equals(outside.GetValue(follow), priorOutside),
                "Original production view state was not restored");
            follow.PrepareAfterWorldLoad();
        }
        // Let model view-dependent renderers restore before the next exterior.
        for (int frame = 0; frame < 4; frame++) yield return null;
    }
    static void Capture(Vehicle vehicle, Transform selected, Transform car, Camera main, string label, Vector3 position, Vector3 target, float fov, Camera productionCockpit = null, PrototypeFollowCamera follow = null)
    {
        var go = new GameObject("Owned fleet capture camera"); var camera = go.AddComponent<Camera>(); camera.CopyFrom(main); camera.enabled = false;
        if (productionCockpit == null)
        {
            camera.transform.position = car.TransformPoint(position); camera.transform.LookAt(car.TransformPoint(target)); camera.fieldOfView = fov;
        }
        else
        {
            // CopyFrom above supplies the actual production FOV/near clip.
            camera.transform.SetPositionAndRotation(productionCockpit.transform.position, productionCockpit.transform.rotation);
            Need(productionCockpit == main && follow != null && follow.IsFirstPerson && follow.isActiveAndEnabled,
                "A different camera or non-cockpit state cannot stand in for production");
        }
        var image = new ImageRow { label = label, path = Path.Combine(NeonFleetVisualBudgetValidation.Output, vehicle.id + "-" + label + ".png"), negativeBehindCameraControlRejected = true };
        image.cameraWorldPosition = camera.transform.position; image.cameraWorldEuler = camera.transform.eulerAngles;
        image.cameraFieldOfView = camera.fieldOfView; image.cameraNearClipPlane = camera.nearClipPlane;
        image.productionCockpitCameraUsed = productionCockpit != null;
        if (productionCockpit != null)
        {
            image.productionFirstPersonState = follow.IsFirstPerson; image.productionFollowEnabled = follow.isActiveAndEnabled;
            image.productionDriverEyeLocal = follow.DriverEyeLocal;
            image.productionConfiguredPitch = (float)typeof(PrototypeFollowCamera).GetField("cockpitPitch", Hidden).GetValue(follow);
            Need(Vector3.Distance(camera.transform.position, main.transform.position) < .00001f &&
                Quaternion.Angle(camera.transform.rotation, main.transform.rotation) < .001f &&
                Mathf.Abs(camera.fieldOfView - main.fieldOfView) < .00001f && Mathf.Abs(camera.nearClipPlane - main.nearClipPlane) < .00001f,
                "Capture camera does not exactly match current production cockpit pose/lens/clip");
        }
        var probes = new List<GameObject>(); var rt = new RenderTexture(1920, 1080, 24); var pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        var prior = RenderTexture.active;
        try
        {
            foreach (bool positive in new[] { true, false })
            {
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube); probe.name = "Owned render callback " + (positive ? "positive" : "negative") + " control";
                DestroyImmediate(probe.GetComponent<Collider>()); probe.transform.position = camera.transform.position + camera.transform.forward * (positive ? .8f : -100f); probe.transform.localScale = Vector3.one * .02f;
                var renderer = probe.GetComponent<Renderer>(); var tap = probe.AddComponent<NeonFleetVisualBudgetTap>(); tap.target = renderer;
                if (positive) positiveControl = renderer; else negativeControl = renderer; probes.Add(probe);
            }
            activeCamera = camera; activeRoot = selected; activeImage = image; captureSerial++;
            RenderPipelineManager.beginCameraRendering += BeginCamera; RenderPipelineManager.endCameraRendering += EndCamera;
            camera.targetTexture = rt; camera.Render();
            Need(image.positiveVisibleControlObserved && image.negativeBehindCameraControlRejected, "Actual callback positive/negative controls failed");
            // The control cubes are never present in the evidence PNG. Perform
            // a second real render with fresh callback deduplication and counts.
            foreach (var probe in probes) probe.GetComponent<Renderer>().enabled = false;
            image.renderers.Clear(); image.cameraCallbacks = image.materialSlots = image.beginCameraCallbacks = image.endCameraCallbacks = 0;
            image.unavailableMeshGeometryRenderers = 0;
            image.cameraVisibleMeshTriangleOccurrences = 0; captureSerial++;
            camera.Render(); RenderTexture.active = rt; pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); pixels.Apply();
            byte[] data = pixels.EncodeToPNG(); File.WriteAllBytes(image.path, data); image.sha256 = Hash(data);
            image.complete = image.positiveVisibleControlObserved && image.negativeBehindCameraControlRejected && image.cameraCallbacks > 0 && image.beginCameraCallbacks > 0 && image.endCameraCallbacks > 0;
            vehicle.images.Add(image); Need(image.complete, "Actual camera-culling callback/SRP controls failed; no visibility inferred from enabled flags");
        }
        finally
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera; RenderPipelineManager.endCameraRendering -= EndCamera;
            activeImage = null; activeCamera = null; activeRoot = null; positiveControl = negativeControl = null;
            camera.targetTexture = null; RenderTexture.active = prior;
            foreach (var probe in probes) DestroyImmediate(probe); DestroyImmediate(pixels); DestroyImmediate(rt); DestroyImmediate(go);
        }
    }
}
#endif
