#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated runtime/API validation. No physical mouse/keyboard or user save access.
[InitializeOnLoad]
public static class NeonGarageSelectionActionsValidation
{
    private const string Flag = "NeonGarageSelectionActionsValidation.Running";
    static NeonGarageSelectionActionsValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            Debug.LogError("GARAGE ACTIONS TEST NOT STARTED: " + ex);
            if (SessionState.GetBool(Flag, false))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                { NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
                NeonPhase5AIsolatedPrefs.End(Flag);
            }
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            { Debug.LogError("GARAGE ACTIONS TEST NOT STARTED: preference isolation missing"); Finish(false); return; }
            new GameObject("TEMP garage selection action validation").AddComponent<NeonGarageSelectionActionsValidationRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { Time.timeScale = 1f; NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonGarageSelectionActionsValidationRunner : MonoBehaviour
{
    private static readonly string[] Ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82", "bugatti_chiron", "lamborghini_svj", "porsche_911_turbo_s" };
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private PrototypeCarController car;
    private Rigidbody body;
    private FieldInfo throttle, steering, braking, handbraking;
    private bool injectDrive;

    private IEnumerator Start()
    {
        IEnumerator test = RunTest();
        while (true)
        {
            bool more = false; Exception failure = null;
            try { more = test.MoveNext(); } catch (Exception ex) { failure = ex; }
            if (failure != null)
            {
                Debug.LogError("GARAGE ACTIONS FAIL: " + failure);
                NeonGarageSelectionActionsValidation.Finish(false);
                yield break;
            }
            if (!more) yield break;
            yield return test.Current;
        }
    }

    private IEnumerator RunTest()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) && NeonSaveSystem.IsDiagnosticRun,
              "isolated preferences or save suppression not active");
        car = FindFirstObjectByType<PrototypeCarController>();
        Check(car != null && car.GetComponents<VillaGarageTransition>().Length == 1, "expected exactly one garage transition on the car");
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var menu = FindFirstObjectByType<GarageVehicleUI>();
        var workshop = FindFirstObjectByType<GarageWorkshopInteractions>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        Check(car != null && body != null && selection != null && collection != null && transition != null && walker != null && menu != null && workshop != null,
              "garage, vehicle, menu or walker missing");
        Check(FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None).Length == 1, "multiple active vehicle controllers");
        foreach (string id in Ids) Check(collection.TryAddOwnedVehicle(id), "isolated test model unavailable: " + id);
        foreach (string id in Ids)
        {
            bool owned = false;
            foreach (string ownedId in collection.OwnedVehicleIds) if (ownedId == id) owned = true;
            Check(owned, "required vehicle is not owned or its resource is missing: " + id);
        }
        throttle = typeof(PrototypeCarController).GetField("throttle", Private);
        steering = typeof(PrototypeCarController).GetField("steering", Private);
        braking = typeof(PrototypeCarController).GetField("braking", Private);
        handbraking = typeof(PrototypeCarController).GetField("handbraking", Private);
        var exit = typeof(GarageFirstPerson).GetMethod("ExitCar", Private);
        Check(throttle != null && steering != null && braking != null && handbraking != null && exit != null,
              "existing control or exit method not found");
        Check(transition.EnterVilla() && walker.IsOnFoot, "existing villa setup failed");
        yield return null;

        foreach (string id in Ids)
        {
            Check(transition.InVilla && walker.IsOnFoot && walker.PlayerTransform != null, id + ": expected on-foot garage start");
            Vector3 target, assigned;
            if (id == selection.ActiveVehicleId) { assigned = body.position; target = body.position + body.rotation * new Vector3(1.9f, 0f, 0f); }
            else
            {
                var parked = GameObject.Find("Villa parked - " + id);
                Check(parked != null, id + ": parked display missing");
                assigned = parked.transform.position + Vector3.up * .76f;
                target = parked.transform.position + parked.transform.rotation * new Vector3(0f, .06f, 2.7f);
            }
            MoveWalker(walker, target);
            string previousId = selection.ActiveVehicleId;
            Vector3 previousPosition = body.position;
            Check(menu.TryOpen() && menu.IsOpen && menu.SelectedVehicleId == id && selection.ActiveVehicleId == previousId,
                  id + ": preview did not preserve the active vehicle");
            menu.Close();
            Check(selection.ActiveVehicleId == previousId && Vector3.Distance(body.position, previousPosition) < .01f,
                  id + ": cancelling preview changed the active vehicle or bay");
            Check(menu.TryOpenTarget(id) && menu.IsOpen && menu.SelectedVehicleId == id, id + ": could not reopen vehicle actions");
            menu.PerformAction(0); // EINSTEIGEN
            Check(!walker.IsOnFoot && !menu.IsOpen && !transition.IsDirectDrivePending && transition.InVilla && car.enabled && selection.ActiveVehicleId == id,
                  id + ": entering did not retain the selected car in the garage");
            yield return null; // deferred display destruction must complete before duplicate check
            Check(GameObject.Find("Villa parked - " + id) == null && selection.ParkedCount == Ids.Length - 1,
                  id + ": duplicate selected vehicle or wrong remaining parked count");
            yield return new WaitForFixedUpdate();
            Check(Vector3.Distance(body.position, assigned) < .05f && transition.InVilla,
                  id + ": entering moved the car away from its bay or drove out");
            exit.Invoke(walker, null);
            Check(walker.IsOnFoot && walker.PlayerTransform != null, id + ": cannot leave parked car for direct-drive selection");
            Check(menu.TryOpen() && menu.IsOpen && selection.ActiveVehicleId == id, id + ": could not reopen selection menu");
            menu.PerformAction(1); // DIREKT FAHREN, no J or other input
            Check(transition.IsDirectDrivePending && !walker.IsOnFoot && !menu.IsOpen && selection.ActiveVehicleId == id,
                  id + ": direct driving did not begin with selected vehicle and player seated");
            menu.PerformAction(1); // must not initiate another operation when menu is closed
            Check(transition.IsDirectDrivePending && !transition.TryStartDirectDrive(out _), id + ": duplicate start accepted");
            Check(FindObjectsByType<NeonExteriorGarageDoor>(FindObjectsSortMode.None).Length == 1,
                  id + ": repeated input created a duplicate automatic gate");
            if (id == "bmw")
            {
                // Controlled time-scale pause: this tests runtime suspension,
                // not the physical Escape key or the pause-menu UI.
                var pausedGate = FindFirstObjectByType<NeonExteriorGarageDoor>();
                var gatePanel = GameObject.Find("Villa exterior overhead shutter");
                Check(pausedGate != null && gatePanel != null, "automatic gate missing for pause test");
                Vector3 pausedPanelPosition = gatePanel.transform.position;
                Vector3 pausedCarPosition = body.position;
                Time.timeScale = 0f;
                yield return new WaitForSecondsRealtime(.35f);
                Check(transition.IsDirectDrivePending && transition.InVilla && !pausedGate.IsFullyOpen &&
                      Vector3.Distance(gatePanel.transform.position, pausedPanelPosition) < .001f &&
                      Vector3.Distance(body.position, pausedCarPosition) < .001f,
                      "gate or vehicle advanced during direct-drive pause");
                Time.timeScale = 1f;
                // The normal bounded loop below must observe opening and exit.
            }
            bool observedGate = false, observedOpenGate = false;
            float deadline = Time.realtimeSinceStartup + 20f;
            while (transition.InVilla && Time.realtimeSinceStartup < deadline)
            {
                var gate = FindFirstObjectByType<NeonExteriorGarageDoor>();
                observedGate |= gate != null;
                observedOpenGate |= gate != null && gate.IsFullyOpen;
                yield return null;
            }
            Check(!transition.InVilla && observedGate && observedOpenGate, id + ": direct exit failed or automatic gate not observed fully open");
            deadline = Time.realtimeSinceStartup + 3f;
            while (transition.IsDirectDrivePending && Time.realtimeSinceStartup < deadline) yield return null;
            Check(!transition.IsDirectDrivePending && !walker.IsOnFoot && car.enabled && selection.ActiveVehicleId == id && body.position.y < 5f,
                  id + ": player/car/identity or pending state incorrect after exit");
            Check(FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None).Length == 1,
                  id + ": direct drive created another vehicle controller");
            Check(body.constraints != RigidbodyConstraints.FreezeAll && !body.isKinematic && car.EngineRunning,
                  id + ": selected car was not immediately controllable with engine on");
            // Exercise the normal drivetrain after automatic exit with simulated input.
            yield return new WaitForFixedUpdate();
            Vector3 exteriorStart = body.position;
            injectDrive = true;
            yield return new WaitForSeconds(1.5f);
            injectDrive = false;
            Check(Vector3.Distance(body.position, exteriorStart) > .15f, id + ": chassis failed to respond to injected driving input");
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            Check(transition.EnterVilla() && walker.IsOnFoot, id + ": could not prepare next repeated vehicle selection");
            yield return null;
            Debug.Log("GARAGE ACTION MODEL PASS: " + id + "; both actions, stable bay, automatic open/exit, identity and simulated motion");
        }

        // Seated departure uses the same animated gate and safety checks.
        MoveWalker(walker, body.position + body.rotation * new Vector3(1.9f, 0f, 0f));
        Check(menu.TryOpenTarget(selection.ActiveVehicleId), "seated departure menu unavailable");
        menu.PerformAction(0);
        Check(!walker.IsOnFoot && transition.InVilla, "seated departure entry failed");
        Check(transition.TryStartSeatedDeparture(out string seatedReason), "seated departure failed: " + seatedReason);
        bool seatedSawOpen = false;
        float seatedDeadline = Time.realtimeSinceStartup + 20f;
        while (transition.InVilla && Time.realtimeSinceStartup < seatedDeadline)
        {
            var gate = FindFirstObjectByType<NeonExteriorGarageDoor>();
            seatedSawOpen |= gate != null && gate.IsFullyOpen;
            yield return null;
        }
        Check(!transition.InVilla && seatedSawOpen && !walker.IsOnFoot, "seated departure did not wait for the open gate");
        Check(transition.EnterVilla() && walker.IsOnFoot, "return after seated departure failed");
        yield return null;

        // A static obstacle at the outside spawn must prevent direct departure.
        Check(transition.InVilla && walker.IsOnFoot && walker.PlayerTransform != null, "missing garage state for obstruction test");
        MoveWalker(walker, body.position + body.rotation * new Vector3(1.9f, 0f, 0f));
        var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.name = "TEMP direct drive exit obstacle";
        obstacle.transform.position = new Vector3(-8.3f, 1.1f, 2f);
        obstacle.transform.localScale = new Vector3(1f, 1.5f, 1f);
        Physics.SyncTransforms();
        Vector3 blockedPosition = body.position;
        string blockedId = selection.ActiveVehicleId;
        Check(menu.TryOpen(), "could not open menu for blocked exit");
        menu.PerformAction(1);
        yield return null;
        Check(transition.InVilla && !transition.IsDirectDrivePending && Vector3.Distance(body.position, blockedPosition) < .05f && selection.ActiveVehicleId == blockedId,
              "blocked exterior exit started or moved the vehicle");
        var noticeField = typeof(GarageVehicleUI).GetField("notice", Private);
        string notice = noticeField != null ? noticeField.GetValue(menu) as string : null;
        Check(menu.IsOpen && walker.IsOnFoot && !string.IsNullOrEmpty(notice) &&
              notice.IndexOf("belegt", StringComparison.OrdinalIgnoreCase) >= 0,
              "blocked exit did not reopen the menu with a clear occupied-area notice");
        Destroy(obstacle); yield return null; Physics.SyncTransforms();
        if (menu.IsOpen) menu.Close();

        // An obstruction that arrives after opening begins must abort safely,
        // restore the seated controls and remove the temporary external gate.
        Check(walker.IsOnFoot && walker.PlayerTransform != null, "walking player unavailable for moving-obstacle test");
        MoveWalker(walker, body.position + body.rotation * new Vector3(1.9f, 0f, 0f));
        Check(menu.TryOpen(), "could not open menu for moving-obstacle test");
        Vector3 interruptedPosition = body.position;
        Quaternion interruptedRotation = body.rotation;
        string interruptedId = selection.ActiveVehicleId;
        menu.PerformAction(1);
        Check(transition.IsDirectDrivePending && !walker.IsOnFoot, "direct drive did not start for moving-obstacle test");
        yield return null; // allow the temporary gate to begin opening
        Check(transition.IsDirectDrivePending && FindFirstObjectByType<NeonExteriorGarageDoor>() != null,
              "gate or pending operation disappeared before obstruction");
        var lateObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lateObstacle.name = "TEMP late direct-drive obstacle";
        lateObstacle.transform.position = new Vector3(-8.3f, 1.1f, 2f);
        lateObstacle.transform.localScale = new Vector3(1f, 1.5f, 1f);
        Physics.SyncTransforms();
        float cancelDeadline = Time.realtimeSinceStartup + 3f;
        while (transition.IsDirectDrivePending && Time.realtimeSinceStartup < cancelDeadline) yield return null;
        Check(!transition.IsDirectDrivePending && transition.InVilla && !walker.IsOnFoot && walker.enabled && car.enabled &&
              selection.ActiveVehicleId == interruptedId && Vector3.Distance(body.position, interruptedPosition) < .05f &&
              Quaternion.Angle(body.rotation, interruptedRotation) < .2f,
              "new obstruction did not restore the seated player and original garage vehicle state");
        var transitionNoticeField = typeof(VillaGarageTransition).GetField("notice", Private);
        string transitionNotice = transitionNoticeField != null ? transitionNoticeField.GetValue(transition) as string : null;
        Check(!string.IsNullOrEmpty(transitionNotice) && transitionNotice.IndexOf("belegt", StringComparison.OrdinalIgnoreCase) >= 0,
              "new obstruction did not produce a clear occupied-area notice");
        Check(FindFirstObjectByType<NeonExteriorGarageDoor>() == null,
              "temporary external gate remained active after interrupted departure");
        Destroy(lateObstacle); yield return null; Physics.SyncTransforms();
        exit.Invoke(walker, null);
        Check(walker.IsOnFoot && walker.PlayerTransform != null, "could not leave parked car after interrupted departure");

        // The villa no longer contains a lift. Simulate a raised safety state
        // to retain coverage of the existing direct-drive interlock for later reuse.
        Check(walker.IsOnFoot && walker.PlayerTransform != null, "walking player unavailable for simulated lift safety test");
        MoveWalker(walker, body.position + body.rotation * new Vector3(1.9f, 0f, 0f));
        var liftRaisedField = typeof(GarageWorkshopInteractions).GetField("liftRaised", Private);
        Check(liftRaisedField != null && !workshop.LiftRaised && !workshop.LiftMoving,
              "cannot prepare simulated raised-lift safety state");
        Vector3 safetyPosition = body.position;
        string safetyId = selection.ActiveVehicleId;
        liftRaisedField.SetValue(workshop, true);
        try
        {
            Check(menu.TryOpen(), "could not open menu for simulated raised-lift test");
            menu.PerformAction(1);
            yield return null;
            Check(transition.InVilla && !transition.IsDirectDrivePending && workshop.LiftRaised && walker.IsOnFoot &&
                  selection.ActiveVehicleId == safetyId && Vector3.Distance(body.position, safetyPosition) < .05f,
                  "simulated raised-lift state failed to block direct driving");
            if (menu.IsOpen) menu.Close();
        }
        finally { liftRaisedField.SetValue(workshop, false); }
        Check(!workshop.LiftRaised && !workshop.LiftMoving, "simulated lift safety state was not cleared");
        Debug.Log("GARAGE ACTIONS PASS: all seven existing vehicle IDs including Chiron, SVJ and Porsche, enter without exit, direct drive without J, automatic gate, identity, no duplicate chassis, injected drivetrain response, repeated selections, controlled time-scale pause/resume, blocked exit, late obstruction cancellation and simulated raised-lift interlock. Setup and action APIs simulated; no physical lift operation, mouse/keyboard or manual driving test.");
        NeonGarageSelectionActionsValidation.Finish(true);
    }

    private static void MoveWalker(GarageFirstPerson walker, Vector3 position)
    {
        var character = walker.PlayerTransform.GetComponent<CharacterController>();
        Check(character != null, "missing walking character");
        character.enabled = false;
        character.transform.position = position;
        character.enabled = true;
        Physics.SyncTransforms();
    }
    private void LateUpdate()
    {
        if (!injectDrive || car == null || !car.enabled) return;
        throttle.SetValue(car, .65f); steering.SetValue(car, 0f);
        braking.SetValue(car, false); handbraking.SetValue(car, false);
    }
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
#endif
