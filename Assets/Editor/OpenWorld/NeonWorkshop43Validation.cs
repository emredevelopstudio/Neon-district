#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Play-mode integration checks. Prefs and the external save file are isolated.
[InitializeOnLoad]
public static class NeonWorkshop43Validation
{
    const string Running = "NeonWorkshop43Validation.Running";
    const string Graphics = "NeonWorkshop43Validation.Graphics";
    static readonly BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    static NeonWorkshop43Validation()
    {
        EditorApplication.playModeStateChanged += StateChanged;
        EditorApplication.quitting += Cleanup;
    }
    public static void RunLogic() { Run(false); }
    public static void RunGraphics() { Run(true); }
    public static bool Capture => SessionState.GetBool(Graphics, false);
    static void Run(bool graphics)
    {
        if (SessionState.GetBool(Running, false)) Cleanup();
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("Another isolated test is active.");
        if (graphics && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) throw new InvalidOperationException("Graphics device required.");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        SessionState.SetBool(Graphics, graphics);
        try
        {
            if (graphics) typeof(NeonWorkshop40Validation).GetMethod("SetGameViewResolution", PrivateStatic).Invoke(null, null);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    static void StateChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Workshop 4.3 validation").AddComponent<NeonWorkshop43ValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        if (!SessionState.GetBool(Running, false)) return;
        try
        {
            if (Capture) typeof(NeonWorkshop40Validation).GetMethod("RestoreGameViewResolution", PrivateStatic).Invoke(null, null);
        }
        catch (Exception ex) { Debug.LogError("Game view cleanup: " + ex); }
        SessionState.SetBool(Running, false); SessionState.SetBool(Graphics, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

[DefaultExecutionOrder(32500)]
public sealed class NeonWorkshop43ValidationRunner : MonoBehaviour
{
    static readonly string[] Ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    static readonly string[] Labels = { "Optik", "Leistung", "Fahrwerk", "Lack" };
    static readonly string[] WheelPrefixes = { "BMW", "C63", "F82", "G82" };
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    const float StepTimeout = 15f;
    bool done, waitFailed;
    readonly Vector3[] renderedWheels = new Vector3[4];
    readonly Vector3[] renderedSvjPivots = new Vector3[4];
    readonly float[] renderedSteerBottom = new float[4], renderedRollingBottom = new float[4];
    Transform[] watchedSvjRolls;
    void LateUpdate()
    {
        if (shop == null || !shop.ShopOpen) return;
        for (int w=0; w<4; w++) {
            renderedWheels[w] = shop.WorkshopWheelCenter(w);
            if (watchedSvjRolls != null && watchedSvjRolls[w] != null && watchedSvjRolls[w].parent != null) {
                renderedSvjPivots[w] = watchedSvjRolls[w].parent.position;
                renderedSteerBottom[w] = renderedRollingBottom[w] = float.PositiveInfinity;
                foreach (var r in watchedSvjRolls[w].parent.GetComponentsInChildren<Renderer>())
                    if (r.enabled && r.gameObject.activeInHierarchy) renderedSteerBottom[w] = Mathf.Min(renderedSteerBottom[w], r.bounds.min.y);
                foreach (var r in watchedSvjRolls[w].GetComponentsInChildren<Renderer>())
                    if (r.enabled && r.gameObject.activeInHierarchy) renderedRollingBottom[w] = Mathf.Min(renderedRollingBottom[w], r.bounds.min.y);
            }
        }
    }
    PrototypeCarController car;
    Rigidbody body;
    VehicleTuning shop;
    NeonTuningProfile profile;
    VillaVehicleSelection selection;
    NeonWorkshopStations stations;
    MethodInfo swap;
    readonly Dictionary<string, int> savedPaint = new Dictionary<string, int>();
    readonly Dictionary<string, int> savedEngine = new Dictionary<string, int>();
    readonly Dictionary<string, int> savedDrivetrain = new Dictionary<string, int>();

    IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        StartCoroutine(Watchdog());
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        if (!Bind()) { Finish(false, "missing workshop dependencies"); yield break; }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-workshop-realistic") >= 0)
        {
            var floor=Resources.Load<Material>("WorkshopRealistic/GarageFloor");
            var tread=Resources.Load<Material>("WorkshopRealistic/DynoTread");
            var floorObject=Array.Find(stations.GetComponentsInChildren<Transform>(true),t=>t.name=="concrete floor finish");
            var treadObject=Array.Find(stations.GetComponentsInChildren<Transform>(true),t=>t.name=="dyno anti-slip steel surface");
            if(floor==null || tread==null || floor.GetTexture("_BaseMap")==null || floor.GetTexture("_BumpMap")==null ||
               floor.GetTexture("_MetallicGlossMap")==null || tread.GetTexture("_BumpMap")==null ||
               floorObject==null || floorObject.GetComponent<Renderer>().sharedMaterial!=floor ||
               treadObject==null || treadObject.GetComponent<Renderer>().sharedMaterial!=tread || treadObject.GetComponent<Collider>()!=null)
            { Finish(false,"realistic workshop surface setup missing"); yield break; }
        }
        foreach (Transform t in stations.GetComponentsInChildren<Transform>(true))
            if (t.gameObject.activeInHierarchy && t.name.ToLowerInvariant().Contains("lift"))
            { Finish(false, "unexpected lift object: " + t.name); yield break; }
        bool chironOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-chiron-only") >= 0;
        bool skipSvj = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-skip-svj") >= 0;
        bool svjOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-svj-only") >= 0;
        bool porscheOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-porsche-only") >= 0;
        if (chironOnly || porscheOnly) goto ChironStart;
        if (svjOnly) goto SvjStart;
        for (int model = 0; model < Ids.Length; model++)
        {
            string id = Ids[model];
            if (!(bool)swap.Invoke(selection, new object[] { id, false })) { Finish(false, id + ": swap failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if (profile.VehicleId != id) { Finish(false, id + ": profile mismatch"); yield break; }
            profile.BeginPreview();
            profile.SetPreviewLevel(NeonTuningProfile.RideHeightCategory, 0);
            profile.Commit();
            var sameCar = car.gameObject;
            Place(NeonTuningWorkshop.BayCenter + Vector3.up * .75f);
            Vector3 entry = body.position; Quaternion entryRotation = body.rotation;
            if (!shop.TryOpenShop()) { Finish(false, id + ": shop open failed"); yield break; }
            yield return WaitStation();
            if (waitFailed) { Finish(false, id + ": entry transition failed"); yield break; }
            watchedSvjRolls = RollingPivots(model);
            if (watchedSvjRolls == null) { Finish(false,id+": wheel pivots missing"); yield break; }
            yield return null; yield return null;
            var radiusMethod=typeof(VehicleTuning).GetMethod("MeasureVisualWheelRadius",BindingFlags.Static|BindingFlags.NonPublic);
            if(radiusMethod==null) { Finish(false,id+": tyre measurement missing"); yield break; }
            for(int w=0;w<4;w++) {
                var roll=watchedSvjRolls[w]; Quaternion before=roll.localRotation;
                roll.localRotation=Quaternion.identity;
                float neutral=(float)radiusMethod.Invoke(null,new object[]{roll.parent,roll,car.wheels[w].collider.radius});
                roll.localRotation=Quaternion.AngleAxis(45f,Vector3.right);
                float rotated=(float)radiusMethod.Invoke(null,new object[]{roll.parent,roll,car.wheels[w].collider.radius});
                roll.localRotation=before;
                if(Mathf.Abs(neutral-rotated)>.002f || Mathf.Abs(shop.WorkshopWheelRadius(w)-neutral)>.005f)
                { Finish(false,id+": wheel radius changes with rotation "+w); yield break; }
            }
            for (int category = 0; category < 3; category++)
            {
                Vector3 beforeCategory = body.position;
                shop.PreviewWorkshopCategory(category);
                if (shop.WorkshopTransitioning)
                { Finish(false, id + ": central category unexpectedly started a station transition " + category); yield break; }
                yield return WaitStation(); yield return null;
                if (new Vector2(body.position.x - beforeCategory.x, body.position.z - beforeCategory.z).magnitude > .005f)
                { Finish(false, id + ": central category moved the vehicle " + category); yield break; }
                Vector3 expected = NeonWorkshopStations.CenterForCategory(category);
                if (waitFailed || shop.ShopCategoryIndex != category || shop.WorkshopStationIndex != 0 ||
                    car.gameObject != sameCar || !body.isKinematic ||
                    new Vector2(body.position.x-expected.x,body.position.z-expected.z).magnitude > 1f ||
                    stations.DynoRestraintsVisible)
                { Finish(false, id + ": showroom category/identity/position failed " + category); yield break; }
                string wheelError = CheckWheelSupport(model,category);
                if (wheelError != null) { Finish(false,id+": "+wheelError); yield break; }
                if (NeonWorkshop43Validation.Capture)
                {
                    if (category == 2)
                    {
                        var select = typeof(VehicleTuning).GetMethod("SelectMenuItem", PrivateInstance);
                        if (select == null || !profile.Available(22))
                        { Finish(false, id + ": tire selection for focus screenshot unavailable"); yield break; }
                        select.Invoke(shop, new object[] { 22 });
                        yield return new WaitForSecondsRealtime(1.2f);
                    }
                    yield return CaptureUI(id + "-Zentrum-" + Labels[category]);
                    if (waitFailed) { Finish(false,id+": showroom image failed"); yield break; }
                }
            }
            // A committed ride-height change must not visually snap back when
            // a fresh preview session starts in the same showroom.
            // Allow the final station positioning and wheel visuals to settle.
            yield return null; yield return null;
            float stockY = body.position.y;
            if (profile.GetSavedLevel(9) != 0) { Finish(false,id+": unexpected initial ride height"); yield break; }
            Vector3[] wheelsBeforeLowering = new Vector3[4];
            for (int w=0;w<4;w++) wheelsBeforeLowering[w]=renderedWheels[w];
            profile.SetPreviewLevel(9,3); yield return null; yield return null;
            for (int w=0;w<4;w++)
                if (Vector3.Distance(wheelsBeforeLowering[w],renderedWheels[w]) > .004f)
                { Finish(false,id+": lowering moved wheel "+w+" before="+wheelsBeforeLowering[w].ToString("F5")+" current="+renderedWheels[w].ToString("F5")+" body="+body.position.ToString("F5")); yield break; }
            string loweredSupport=CheckWheelSupport(model,2);
            if(loweredSupport!=null) { Finish(false,id+": lowered "+loweredSupport); yield break; }
            if (profile.CurrentChassisSelection.VehicleId != id || profile.CurrentChassisSelection.RideHeight != 3 ||
                profile.SavedChassisSelection.RideHeight != 0)
            { Finish(false,id+": chassis selection preview facts incorrect"); yield break; }
            float loweredY = body.position.y;
            if (Mathf.Abs((stockY-loweredY)-.06f) > .004f)
            { Finish(false,id+": lowering preview did not move body by 6cm"); yield break; }
            shop.ApplyWorkshopPreview(); yield return WaitStation(); yield return null;
            if (waitFailed || !shop.ShopOpen || profile.GetSavedLevel(9)!=3 || Mathf.Abs(body.position.y-loweredY)>.004f)
            { Finish(false,id+": applied lowering snapped back"); yield break; }
            profile.SetPreviewLevel(9,0); yield return null; yield return null;
            if (Mathf.Abs(body.position.y-stockY)>.004f)
            { Finish(false,id+": stock-height preview incorrect"); yield break; }
            shop.CancelWorkshopPreview(); yield return WaitStation(); yield return null;
            if (waitFailed || profile.GetSavedLevel(9)!=3 || profile.GetLevel(9)!=3 || Mathf.Abs(body.position.y-loweredY)>.004f)
            { Finish(false,id+": cancelling height preview failed to restore committed lowering"); yield break; }
            profile.SetPreviewLevel(9,0); yield return null; yield return null;
            shop.ApplyWorkshopPreview(); yield return WaitStation(); yield return null;
            if (waitFailed || profile.GetSavedLevel(9)!=0 || Mathf.Abs(body.position.y-stockY)>.004f)
            { Finish(false,id+": restoring stock height failed"); yield break; }
            // A supported optical change can be previewed then cancelled in-place.
            shop.PreviewWorkshopCategory(0); yield return WaitStation();
            Light light = UnderbodyLight(); int originalGlow = profile.GetSavedLevel(15);
            if (!profile.Available(15) || light == null) { Finish(false,id+": no underbody light"); yield break; }
            bool oldEnabled = light.enabled; Color oldColor = light.color;
            profile.SetPreviewLevel(15,1);
            if (!GlowIsCyan(light)) { Finish(false,id+": optical preview failed"); yield break; }
            shop.CancelWorkshopPreview(); yield return WaitStation();
            if (waitFailed || !shop.ShopOpen || shop.WorkshopStationIndex != 0 || profile.GetLevel(15) != originalGlow ||
                light.enabled != oldEnabled || light.color != oldColor)
            { Finish(false,id+": optical cancel did not restore"); yield break; }
            shop.PreviewWorkshopCategory(1); yield return WaitStation();
            if (waitFailed || shop.WorkshopStationIndex != 0 || stations.DynoRestraintsVisible)
            { Finish(false,id+": selecting power moved to dyno"); yield break; }
            // Do not move or measure while the drivetrain request is pending.
            int originalDrive = profile.GetLevel(NeonTuningProfile.DrivetrainCategory);
            profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory,1-originalDrive);
            if (!car.DrivetrainChangePending) { Finish(false,id+": drivetrain request was not queued"); yield break; }
            shop.StartDynoRun();
            if (shop.WorkshopTransitioning || shop.WorkshopStationIndex != 0 || shop.Dyno.IsActive)
            { Finish(false,id+": dyno started before drivetrain was applied"); yield break; }
            profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory,originalDrive);
            yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            // Even after the candidate reaches physics, an unconfirmed engine
            // installation must never enter or run the dynamometer.
            profile.SetPreviewLevel(16, 1);
            yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            if (car.PowertrainChangePending) { Finish(false,id+": engine preview did not settle"); yield break; }
            shop.StartDynoRun();
            if (shop.WorkshopTransitioning || shop.WorkshopStationIndex != 0 || shop.Dyno.IsActive)
            { Finish(false,id+": dyno accepted unconfirmed engine preview"); yield break; }
            var compare = typeof(VehicleTuning).GetMethod("SetComparison", PrivateInstance);
            if (compare == null) { Finish(false,id+": comparison unavailable"); yield break; }
            compare.Invoke(shop, new object[] { true });
            yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            shop.StartDynoRun();
            if (shop.WorkshopTransitioning || shop.WorkshopStationIndex != 0 || shop.Dyno.IsActive)
            { Finish(false,id+": comparison bypassed unconfirmed engine guard"); yield break; }
            compare.Invoke(shop, new object[] { false });
            shop.CancelWorkshopPreview();
            yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            shop.StartDynoRun(); yield return WaitStation(); yield return null;
            if (waitFailed || shop.WorkshopStationIndex != 1 || !shop.Dyno.IsActive ||
                !stations.DynoRestraintsVisible || !body.isKinematic || car.gameObject != sameCar)
            { Finish(false,id+": dyno entry failed"); yield break; }
            string tangentError = CheckWheelSupport(model,4);
            if (tangentError != null) { Finish(false,id+": "+tangentError); yield break; }
            Transform[] rolls = RollingPivots(model);
            if (rolls == null) { Finish(false,id+": rolling pivots missing"); yield break; }
            Quaternion[] rotations = new Quaternion[4];
            bool[] observedRotation = new bool[4];
            for (int w=0;w<4;w++) rotations[w] = rolls[w].localRotation;
            float rollerBefore = stations.RollerTravelDegrees, maxPower = 0f, maxSpeed = 0f;
            var step = typeof(VehicleTuning).GetMethod("StepDynoPresentation", PrivateInstance);
            if (step == null) { Finish(false,id+": dyno step missing"); yield break; }
            bool monitorCaptured = false;
            for (int i=0;i<80;i++)
            {
                step.Invoke(shop,new object[]{1f,4000f,.1f});
                for (int w=0;w<4;w++)
                {
                    if (Quaternion.Angle(rotations[w],rolls[w].localRotation)>.05f) observedRotation[w]=true;
                    rotations[w]=rolls[w].localRotation;
                }
                float rpm=shop.Dyno.EngineRpm, torque=shop.Dyno.EngineTorqueNm, ps=shop.Dyno.EnginePowerPS;
                float expected=torque*rpm/9549f*1.35962f;
                if(float.IsNaN(ps)||Mathf.Abs(ps-expected)>Mathf.Max(.1f,expected*.01f) ||
                   ps>shop.Dyno.PeakPowerPS+.01f || torque>shop.Dyno.PeakTorqueNm+.01f)
                { Finish(false,id+": dyno values inconsistent"); yield break; }
                maxPower=Mathf.Max(maxPower,ps); maxSpeed=Mathf.Max(maxSpeed,shop.WorkshopDynoSpeed);
                if(NeonWorkshop43Validation.Capture && !monitorCaptured && rpm>=car.MaxEngineRpm*.55f && torque>0f && ps>0f)
                {
                    shop.SetWorkshopValidationThrottle(.65f);
                    yield return null;
                    yield return CaptureUI(id+"-Pruefstand-Live");
                    shop.SetWorkshopValidationThrottle(null);
                    if(waitFailed) { Finish(false,id+": live dyno UI capture failed"); yield break; }
                    monitorCaptured=true;
                }
            }
            if(NeonWorkshop43Validation.Capture && !monitorCaptured)
            { Finish(false,id+": no positive-power dyno UI capture point"); yield break; }
            if (maxPower<=1f || maxSpeed<=.01f || stations.RollerTravelDegrees-rollerBefore<.1f)
            { Finish(false,id+": dyno failed to rotate or produce power"); yield break; }
            for(int w=0;w<4;w++) if(!car.wheels[w].steering && !observedRotation[w])
            { Finish(false,id+": rear wheel did not rotate "+w); yield break; }
            if(NeonWorkshop43Validation.Capture && !RenderCamera(Camera.main,id+"-Pruefstand-Rollen"))
            { Finish(false,id+": dyno capture failed"); yield break; }
            shop.StopDynoRun(false);
            for(int i=0;i<1200 && shop.Dyno.IsActive;i++) step.Invoke(shop,new object[]{0f,850f,.1f});
            yield return WaitStation();
            if(waitFailed || shop.Dyno.IsActive || shop.WorkshopStationIndex!=0 || !shop.ShopOpen || stations.DynoRestraintsVisible)
            { Finish(false,id+": dyno coast/return failed"); yield break; }
            // A second run exercises the separate abort path for every car.
            shop.StartDynoRun(); yield return WaitStation(); yield return null;
            if(waitFailed || !shop.Dyno.IsActive || shop.WorkshopStationIndex!=1 ||
               shop.Dyno.DrivenWheelCount != (car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Awd ? 4 : 2))
            { Finish(false,id+": abort run did not use the active drivetrain"); yield break; }
            for(int i=0;i<30;i++) step.Invoke(shop,new object[]{1f,4000f,.1f});
            shop.StopDynoRun(true);
            for(int i=0;i<1200 && shop.Dyno.IsActive;i++) step.Invoke(shop,new object[]{0f,850f,.1f});
            yield return WaitStation();
            if(waitFailed || shop.Dyno.IsActive || shop.Dyno.State!=NeonWorkshopDyno.RunState.Aborted ||
               shop.WorkshopStationIndex!=0 || stations.DynoRestraintsVisible)
            { Finish(false,id+": dyno abort/coast/return failed"); yield break; }
            shop.PreviewWorkshopCategory(3); yield return WaitStation(); yield return null;
            if(waitFailed || shop.WorkshopStationIndex!=3 || stations.PaintDoorFraction>.05f || !body.isKinematic)
            { Finish(false,id+": paint entry failed"); yield break; }
            string paintSupport=CheckWheelSupport(model,3);
            if(paintSupport!=null) { Finish(false,id+": "+paintSupport); yield break; }
            var protectedMaterials=id=="c63_coupe" ? SnapshotProtected() : null;
            if (id=="c63_coupe") LogC63Materials("before paint");
            int oldPaint=profile.GetSavedLevel(10); int paint=model+1;
            profile.SetPreviewLevel(10,paint);
            if (id=="c63_coupe") LogC63Materials("paint preview");
            if(profile.GetLevel(10)!=paint || (protectedMaterials!=null && (protectedMaterials.Count==0 || !ProtectedUnchanged(protectedMaterials))))
            { Finish(false,id+": paint preview/protected materials failed"); yield break; }
            if(NeonWorkshop43Validation.Capture)
            {
                yield return CaptureUI(id+"-Lack-Vorschau");
                if(waitFailed) { Finish(false,id+": paint screenshot failed"); yield break; }
            }
            shop.CancelWorkshopPreview(); yield return WaitStation();
            if(waitFailed || !shop.ShopOpen || shop.WorkshopStationIndex!=0 || profile.GetLevel(10)!=oldPaint)
            { Finish(false,id+": paint cancel/return failed"); yield break; }
            shop.PreviewWorkshopCategory(3); yield return WaitStation();
            if(waitFailed || shop.WorkshopStationIndex!=3) { Finish(false,id+": paint revisit failed"); yield break; }
            profile.SetPreviewLevel(10,paint); profile.SetPreviewLevel(15,1); profile.SetPreviewLevel(16,1);
            int drivetrain = model % 2; profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory,drivetrain);
            PowertrainMetrics preview=car.PreviewPowertrain(profile.BuildPowertrainSetup(false));
            yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            if(car.PowertrainChangePending || car.DrivetrainChangePending || (int)car.CurrentDrivetrain != drivetrain ||
               Mathf.Abs(car.AppliedPowertrain.PeakPowerPS-preview.PeakPowerPS)>.1f)
            { Finish(false,id+": power preview not applied"); yield break; }
            shop.ApplyWorkshopPreview(); yield return WaitStation();
            if(waitFailed || !shop.ShopOpen || shop.WorkshopStationIndex!=0 || profile.GetSavedLevel(10)!=paint ||
               profile.GetSavedLevel(15)!=1 || profile.GetSavedLevel(16)!=1 || !GlowIsCyan(UnderbodyLight()))
            { Finish(false,id+": apply/return failed"); yield break; }
            savedPaint[id]=paint; savedEngine[id]=1; savedDrivetrain[id]=drivetrain;
            shop.PreviewWorkshopCategory(3); yield return WaitStation();
            shop.ReturnToWorkshopCenter(); yield return WaitStation();
            if(waitFailed || !shop.ShopOpen || shop.WorkshopStationIndex!=0)
            { Finish(false,id+": explicit return failed"); yield break; }
            if (model == 0)
            {
                // A parked obstruction at the actual exit must reject closing and preserve the profile.
                var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blocker.name = "Temporary workshop exit obstruction";
                blocker.transform.position = new Vector3(-30f, .9f, -90f);
                blocker.transform.localScale = Vector3.one;
                Physics.SyncTransforms();
                shop.RequestWorkshopClose(true); yield return WaitStation();
                if (waitFailed || !shop.ShopOpen || profile.GetSavedLevel(10) != paint || profile.GetLevel(10) != paint || profile.GetSavedLevel(15) != 1)
                { Destroy(blocker); Finish(false,id+": blocked exit did not preserve the open shop and profile"); yield break; }
                Destroy(blocker); yield return null;
            }
            shop.RequestWorkshopClose(true); yield return WaitClose();
            if(waitFailed || shop.ShopOpen || body.isKinematic ||
               Vector3.Distance(new Vector3(body.position.x,0f,body.position.z),new Vector3(-30f,0f,-90f))>.3f ||
               Quaternion.Angle(body.rotation,Quaternion.Euler(0f,90f,0f))>2f)
            { Finish(false,id+": safe exit/physics restore failed"); yield break; }
            // Reopening then disabling is the emergency path, which restores its entry pose.
            Place(NeonTuningWorkshop.BayCenter + Vector3.up*.75f);
            entry=body.position; entryRotation=body.rotation;
            if(!shop.TryOpenShop()) { Finish(false,id+": emergency reopen failed"); yield break; }
            yield return WaitStation();
            shop.enabled=false; yield return null;
            if(shop.ShopOpen || Vector3.Distance(body.position,entry)>.15f || Quaternion.Angle(body.rotation,entryRotation)>1f)
            { Finish(false,id+": disable emergency restoration failed"); yield break; }
            shop.enabled=true;
        }
        // A targeted regression can skip the SVJ if its optional asset is unavailable.
        if (skipSvj) goto ChironStart;
        SvjStart:
        // The SVJ uses named LF/RF/LR/RR pivots, rather than numeric pivots.
        // Validate the same grounded body movement and AWD roller operation.
        const string svjId="lamborghini_svj";
        if (!(bool)swap.Invoke(selection,new object[]{svjId,false})) { Finish(false,"SVJ swap failed"); yield break; }
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        Place(NeonTuningWorkshop.BayCenter + Vector3.up*.75f);
        if(!shop.TryOpenShop()) { Finish(false,"SVJ shop open failed"); yield break; }
        yield return WaitStation();
        if(waitFailed || shop.WorkshopStationIndex!=0) { Finish(false,"SVJ central entry failed"); yield break; }
        shop.PreviewWorkshopCategory(2); yield return WaitStation();
        var selectSvjPart=typeof(VehicleTuning).GetMethod("SelectMenuItem",PrivateInstance);
        if(selectSvjPart==null) { Finish(false,"SVJ height selection unavailable"); yield break; }
        selectSvjPart.Invoke(shop,new object[]{9});
        // Compare settled rendered positions after the station handoff.
        yield return null; yield return null;
        Transform[] svjRolls=SvjRollingPivots();
        if(svjRolls==null) { Finish(false,"SVJ wheel pivots not bound"); yield break; }
        watchedSvjRolls=svjRolls; yield return null; yield return null;
        Vector3[] svjBefore = new Vector3[4];
        for(int w=0;w<4;w++) svjBefore[w]=renderedWheels[w];
        float svjBodyY=body.position.y;
        profile.SetPreviewLevel(9,3); yield return null; yield return null;
        if(Mathf.Abs((svjBodyY-body.position.y)-.06f)>.004f) { Finish(false,"SVJ body did not lower by 6 cm"); yield break; }
        for(int w=0;w<4;w++)
        {
            if(Vector3.Distance(svjBefore[w],renderedWheels[w])>.004f ||
               Vector3.Distance(svjBefore[w],renderedSvjPivots[w])>.004f)
            { Finish(false,"SVJ lowering moved wheel "+w+" before="+svjBefore[w].ToString("F5")+" current="+renderedWheels[w].ToString("F5")+" pivot="+renderedSvjPivots[w].ToString("F5")); yield break; }
            float bottom=renderedRollingBottom[w];
            float floor=NeonWorkshopStations.FloorSurfaceForCategory(2);
            if(float.IsInfinity(bottom) || Mathf.Abs(bottom-floor)>.02f)
            { Finish(false,"SVJ tyre "+w+" is not on floor: "+bottom+" vs "+floor); yield break; }
        }
        if (NeonWorkshop43Validation.Capture) {
            yield return new WaitForSecondsRealtime(1.2f);
            yield return CaptureUI("svj-Tieferlegung");
            if(waitFailed) { Finish(false,"SVJ lowered screenshot failed"); yield break; }
        }
        shop.CancelWorkshopPreview(); yield return WaitStation();
        if(waitFailed || Mathf.Abs(body.position.y-svjBodyY)>.004f) { Finish(false,"SVJ lowering cancel failed"); yield break; }
        shop.PreviewWorkshopCategory(1); yield return WaitStation();
        profile.SetPreviewLevel(16,1);
        yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
        var confirmRun=typeof(VehicleTuning).GetMethod("ConfirmAndStartDyno",PrivateInstance);
        if(confirmRun==null) { Finish(false,"confirm/start action missing"); yield break; }
        confirmRun.Invoke(shop,null);
        float svjTimeout=Time.realtimeSinceStartup+StepTimeout;
        while(!shop.Dyno.IsActive && Time.realtimeSinceStartup<svjTimeout) yield return null;
        if(!shop.Dyno.IsActive || shop.WorkshopStationIndex!=1 || profile.GetSavedLevel(16)!=1 || shop.Dyno.DrivenWheelCount!=4)
        { Finish(false,"SVJ confirmed dyno start failed"); yield break; }
        svjRolls=SvjRollingPivots();
        if(svjRolls==null) { Finish(false,"SVJ dyno wheel pivots missing"); yield break; }
        var svjRadiusMethod=typeof(VehicleTuning).GetMethod("MeasureVisualWheelRadius",BindingFlags.Static|BindingFlags.NonPublic);
        if(svjRadiusMethod==null) { Finish(false,"SVJ tyre measurement missing"); yield break; }
        for(int w=0;w<4;w++) {
            var roll=svjRolls[w]; Quaternion before=roll.localRotation;
            roll.localRotation=Quaternion.identity;
            float neutral=(float)svjRadiusMethod.Invoke(null,new object[]{roll.parent,roll,car.wheels[w].collider.radius});
            roll.localRotation=Quaternion.AngleAxis(45f,Vector3.right);
            float rotated=(float)svjRadiusMethod.Invoke(null,new object[]{roll.parent,roll,car.wheels[w].collider.radius});
            roll.localRotation=before;
            if(Mathf.Abs(neutral-rotated)>.002f || Mathf.Abs(shop.WorkshopWheelRadius(w)-neutral)>.005f)
            { Finish(false,"SVJ tyre radius changes with wheel rotation "+w); yield break; }
        }
        var svjStep=typeof(VehicleTuning).GetMethod("StepDynoPresentation",PrivateInstance);
        Quaternion[] svjRotation=new Quaternion[4]; for(int w=0;w<4;w++) svjRotation[w]=svjRolls[w].localRotation;
        float svjRollers=stations.RollerTravelDegrees;
        for(int i=0;i<80;i++) svjStep.Invoke(shop,new object[]{1f,4000f,.1f});
        if(shop.Dyno.PeakPowerPS<=1f || stations.RollerTravelDegrees<=svjRollers+.1f)
        { Finish(false,"SVJ dyno produced no power or roller motion"); yield break; }
        for(int w=0;w<4;w++) if(Quaternion.Angle(svjRotation[w],svjRolls[w].localRotation)<.05f)
        { Finish(false,"SVJ AWD wheel did not rotate "+w); yield break; }
        if (NeonWorkshop43Validation.Capture) {
            yield return CaptureUI("svj-Pruefstand");
            if(waitFailed) { Finish(false,"SVJ dyno screenshot failed"); yield break; }
        }
        shop.StopDynoRun(true);
        for(int i=0;i<1200 && shop.Dyno.IsActive;i++) svjStep.Invoke(shop,new object[]{0f,850f,.1f});
        yield return WaitStation();
        if(waitFailed || shop.Dyno.IsActive || shop.WorkshopStationIndex!=0)
        { Finish(false,"SVJ dyno abort/return failed"); yield break; }
        shop.RequestWorkshopClose(true); yield return WaitClose();
        if(waitFailed || shop.ShopOpen) { Finish(false,"SVJ workshop exit failed"); yield break; }
        if(svjOnly) { Finish(true,"SVJ grounded lowering, rotation-independent tyres and AWD dyno, abort and return"); yield break; }
        ChironStart:
        // The Chiron uses named LF/RF/LR/RR pivots, rather than numeric pivots.
        // Validate the same grounded body movement and AWD roller operation.
        string chironId=porscheOnly ? "porsche_911_turbo_s" : "bugatti_chiron";
        string namedRollingPrefix=porscheOnly ? "Porsche rolling " : "Chiron rolling ";
        if (!(bool)swap.Invoke(selection,new object[]{chironId,false})) { Finish(false,"Chiron swap failed"); yield break; }
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        Place(NeonTuningWorkshop.BayCenter + Vector3.up*.75f);
        if(!shop.TryOpenShop()) { Finish(false,"Chiron shop open failed"); yield break; }
        yield return WaitStation();
        if(waitFailed || shop.WorkshopStationIndex!=0) { Finish(false,"Chiron central entry failed"); yield break; }
        shop.PreviewWorkshopCategory(2); yield return WaitStation();
        var selectChironPart=typeof(VehicleTuning).GetMethod("SelectMenuItem",PrivateInstance);
        if(selectChironPart==null) { Finish(false,"Chiron height selection unavailable"); yield break; }
        selectChironPart.Invoke(shop,new object[]{9});
        // Compare settled rendered positions after the station handoff.
        yield return null; yield return null;
        Transform[] chironRolls=NamedRollingPivots(namedRollingPrefix);
        if(chironRolls==null) { Finish(false,"Chiron wheel pivots not bound"); yield break; }
        watchedSvjRolls=chironRolls; yield return null; yield return null;
        Vector3[] chironBefore = new Vector3[4];
        for(int w=0;w<4;w++) chironBefore[w]=renderedWheels[w];
        float chironBodyY=body.position.y;
        profile.SetPreviewLevel(9,3); yield return null; yield return null;
        if(Mathf.Abs((chironBodyY-body.position.y)-.06f)>.004f) { Finish(false,"Chiron body did not lower by 6 cm"); yield break; }
        for(int w=0;w<4;w++)
        {
            if(Vector3.Distance(chironBefore[w],renderedWheels[w])>.004f ||
               Vector3.Distance(chironBefore[w],renderedSvjPivots[w])>.004f)
            { Finish(false,"Chiron lowering moved wheel "+w+" before="+chironBefore[w].ToString("F5")+" current="+renderedWheels[w].ToString("F5")+" pivot="+renderedSvjPivots[w].ToString("F5")); yield break; }
            float bottom=renderedRollingBottom[w];
            float floor=NeonWorkshopStations.FloorSurfaceForCategory(2);
            if(float.IsInfinity(bottom) || Mathf.Abs(bottom-floor)>.02f)
            { Finish(false,"Chiron tyre "+w+" is not on floor: "+bottom+" vs "+floor); yield break; }
        }
        if (NeonWorkshop43Validation.Capture) {
            yield return new WaitForSecondsRealtime(1.2f);
            yield return CaptureUI("chiron-Tieferlegung");
            if(waitFailed) { Finish(false,"Chiron lowered screenshot failed"); yield break; }
        }
        shop.CancelWorkshopPreview(); yield return WaitStation();
        if(waitFailed || Mathf.Abs(body.position.y-chironBodyY)>.004f) { Finish(false,"Chiron lowering cancel failed"); yield break; }
        profile.SetPreviewLevel(9,3); yield return null; yield return null;
        shop.ApplyWorkshopPreview(); yield return WaitStation();
        if(waitFailed || profile.GetSavedLevel(9)!=3) { Finish(false,"Chiron lowering apply failed"); yield break; }
        shop.PreviewWorkshopCategory(1); yield return WaitStation();
        profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory,1);
        profile.SetPreviewLevel(16,1);
        yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
        shop.StartDynoRun(); yield return null;
        if(shop.Dyno.IsActive || shop.WorkshopStationIndex!=0) { Finish(false,"Chiron ran unconfirmed engine preview"); yield break; }
        var confirmChironRun=typeof(VehicleTuning).GetMethod("ConfirmAndStartDyno",PrivateInstance);
        confirmChironRun.Invoke(shop,null);
        float chironTimeout=Time.realtimeSinceStartup+StepTimeout;
        while(!shop.Dyno.IsActive && Time.realtimeSinceStartup<chironTimeout) yield return null;
        if(!shop.Dyno.IsActive || shop.WorkshopStationIndex!=1 || profile.GetSavedLevel(16)!=1 || shop.Dyno.DrivenWheelCount!=4)
        { Finish(false,"Chiron confirmed dyno start failed"); yield break; }
        chironRolls=NamedRollingPivots(namedRollingPrefix);
        if(chironRolls==null) { Finish(false,"Chiron dyno wheel pivots missing"); yield break; }
        yield return null; yield return null;
        var measureRadius=typeof(VehicleTuning).GetMethod("MeasureVisualWheelRadius",BindingFlags.Static|BindingFlags.NonPublic);
        if(measureRadius==null) { Finish(false,"rotation-independent wheel measurement missing"); yield break; }
        for(int w=0;w<4;w++) {
            var rolling=chironRolls[w]; Quaternion before=rolling.localRotation;
            rolling.localRotation=Quaternion.identity;
            float neutral=(float)measureRadius.Invoke(null,new object[]{rolling.parent,rolling,car.wheels[w].collider.radius});
            rolling.localRotation=Quaternion.AngleAxis(45f,Vector3.right);
            float rotated=(float)measureRadius.Invoke(null,new object[]{rolling.parent,rolling,car.wheels[w].collider.radius});
            rolling.localRotation=before;
            if(Mathf.Abs(neutral-rotated)>.002f || Mathf.Abs(shop.WorkshopWheelRadius(w)-neutral)>.005f)
            { Finish(false,"Chiron tyre radius changes with wheel rotation "+w); yield break; }
        }
        var chironStep=typeof(VehicleTuning).GetMethod("StepDynoPresentation",PrivateInstance);
        Quaternion[] chironRotation=new Quaternion[4]; for(int w=0;w<4;w++) chironRotation[w]=chironRolls[w].localRotation;
        float chironRollers=stations.RollerTravelDegrees;
        for(int i=0;i<80;i++) chironStep.Invoke(shop,new object[]{1f,4000f,.1f});
        float maximumClearance=0f, minimumClearance=0f; int measuredContacts=0;
        for(int sample=0;sample<48;sample++) {
            chironStep.Invoke(shop,new object[]{1f,4000f,.033f});
            for(int w=0;w<4;w++) foreach(int pair in new[]{0,1}) {
                var roller=stations.RollerCenter(w,pair); float nearest=float.PositiveInfinity;
                foreach(var mf in chironRolls[w].GetComponentsInChildren<MeshFilter>()) {
                    if(mf.sharedMesh==null || !mf.sharedMesh.isReadable) continue;
                    foreach(var vertex in mf.sharedMesh.vertices) {
                        Vector3 point=mf.transform.TransformPoint(vertex);
                        float distance=Vector2.Distance(new Vector2(point.x,point.y),new Vector2(roller.x,roller.y));
                        nearest=Mathf.Min(nearest,distance);
                    }
                }
                if(float.IsInfinity(nearest)) continue;
                float gap=nearest-NeonWorkshopStations.DynoRollerRadius; measuredContacts++;
                maximumClearance=Mathf.Max(maximumClearance,gap); minimumClearance=Mathf.Min(minimumClearance,gap);
            }
        }
        Debug.Log("DYNO ROTATING VERTEX "+chironId+" clearance="+minimumClearance.ToString("F5")+".."+maximumClearance.ToString("F5"));
        if(measuredContacts<48*4*2 || maximumClearance>.012f || minimumClearance<-.012f)
        { Finish(false,chironId+" tyre does not contact rollers through rotation: "+minimumClearance+".."+maximumClearance); yield break; }
        for(int w=0;w<4;w++) {
            float rollerTop=stations.RollerCenter(w,0).y+NeonWorkshopStations.DynoRollerRadius;
            float tyreBottom=renderedWheels[w].y-shop.WorkshopWheelRadius(w);
            if(rollerTop-tyreBottom<.055f) { Finish(false,"Chiron wheel not visibly seated in roller pair "+w); yield break; }
        }
        if(shop.Dyno.PeakPowerPS<=1f || stations.RollerTravelDegrees<=chironRollers+.1f)
        { Finish(false,"Chiron dyno produced no power or roller motion"); yield break; }
        for(int w=0;w<4;w++) if(Quaternion.Angle(chironRotation[w],chironRolls[w].localRotation)<.05f)
        { Finish(false,"Chiron AWD wheel did not rotate "+w); yield break; }
        if (NeonWorkshop43Validation.Capture) {
            yield return CaptureUI("chiron-Pruefstand");
            if(waitFailed) { Finish(false,"Chiron dyno screenshot failed"); yield break; }
        }
        shop.StopDynoRun(true);
        for(int i=0;i<1200 && shop.Dyno.IsActive;i++) chironStep.Invoke(shop,new object[]{0f,850f,.1f});
        yield return WaitStation();
        if(waitFailed || shop.Dyno.IsActive || shop.WorkshopStationIndex!=0)
        { Finish(false,"Chiron dyno abort/return failed"); yield break; }
        // Confirm RWD separately: only rear wheels and their rollers should turn.
        profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory,0);
        confirmChironRun.Invoke(shop,null);
        float rwdTimeout=Time.realtimeSinceStartup+StepTimeout;
        while(!shop.Dyno.IsActive && Time.realtimeSinceStartup<rwdTimeout) yield return null;
        if(!shop.Dyno.IsActive || car.CurrentDrivetrain!=PrototypeCarController.DrivetrainMode.Rwd || shop.Dyno.DrivenWheelCount!=2)
        { Finish(false,"Chiron RWD dyno start failed"); yield break; }
        chironRolls=NamedRollingPivots(namedRollingPrefix);
        if(chironRolls==null) { Finish(false,"Chiron RWD wheel pivots missing"); yield break; }
        Quaternion[] rwdRotations=new Quaternion[4]; for(int w=0;w<4;w++) rwdRotations[w]=chironRolls[w].localRotation;
        for(int i=0;i<80;i++) chironStep.Invoke(shop,new object[]{1f,4000f,.1f});
        for(int w=0;w<4;w++) {
            float angle=Quaternion.Angle(rwdRotations[w],chironRolls[w].localRotation);
            if(car.wheels[w].steering ? angle>.05f : angle<.05f)
            { Finish(false,"Chiron RWD wheel rotation mismatch "+w); yield break; }
        }
        shop.StopDynoRun(true);
        for(int i=0;i<1200 && shop.Dyno.IsActive;i++) chironStep.Invoke(shop,new object[]{0f,850f,.1f});
        yield return WaitStation();
        if(waitFailed || shop.Dyno.IsActive || shop.WorkshopStationIndex!=0)
        { Finish(false,"Chiron RWD abort/return failed"); yield break; }
        shop.RequestWorkshopClose(true); yield return WaitClose();
        if(waitFailed || shop.ShopOpen) { Finish(false,"Chiron workshop exit failed"); yield break; }
        if (!(bool)swap.Invoke(selection,new object[]{"bmw",false})) { Finish(false,"Chiron switch away failed"); yield break; }
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        if (!(bool)swap.Invoke(selection,new object[]{chironId,false})) { Finish(false,"Chiron switch back failed"); yield break; }
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        if(profile.VehicleId!=chironId || profile.GetLevel(9)!=3 || profile.GetLevel(16)!=1 || profile.GetLevel(NeonTuningProfile.DrivetrainCategory)!=0)
        { Finish(false,"Chiron settings lost after vehicle switch"); yield break; }
        if (chironOnly || porscheOnly) { Finish(true,(porscheOnly ? "Porsche" : "Chiron")+" grounded lowering, AWD/RWD dyno, abort, return and vehicle switch"); yield break; }
        foreach (string id in Ids)
        {
            if (!(bool)swap.Invoke(selection,new object[]{id,false})) { Finish(false,id+": revisit swap failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if(profile.VehicleId!=id || profile.GetLevel(10)!=savedPaint[id] || profile.GetLevel(16)!=savedEngine[id] ||
               profile.GetLevel(NeonTuningProfile.DrivetrainCategory)!=savedDrivetrain[id] ||
               profile.GetLevel(15)!=1 || !GlowIsCyan(UnderbodyLight()))
            { Finish(false,id+": values lost on vehicle switch"); yield break; }
        }
        Place(NeonTuningWorkshop.BayCenter + Vector3.up*.75f);
        if(!shop.TryOpenShop()) { Finish(false,"scene reload shop open failed"); yield break; }
        yield return WaitStation(); shop.PreviewWorkshopCategory(1); yield return WaitStation();
        shop.StartDynoRun(); yield return WaitStation();
        var oldDyno=shop.Dyno;
        if(waitFailed || !oldDyno.IsActive || shop.WorkshopStationIndex!=1) { Finish(false,"reload dyno did not start"); yield break; }
        string scene=SceneManager.GetActiveScene().path; SceneManager.LoadScene(scene);
        yield return null; yield return null; yield return null; yield return new WaitForFixedUpdate();
        if(oldDyno.IsActive || !Bind() || shop.ShopOpen || stations.MechanismsMoving || stations.DynoRestraintsVisible)
        { Finish(false,"scene reload did not reset dyno/workshop"); yield break; }
        foreach(string id in Ids)
        {
            if(!(bool)swap.Invoke(selection,new object[]{id,false})) { Finish(false,id+": reload swap failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if(profile.VehicleId!=id || profile.GetLevel(10)!=savedPaint[id] || profile.GetLevel(16)!=savedEngine[id] ||
               profile.GetLevel(NeonTuningProfile.DrivetrainCategory)!=savedDrivetrain[id] ||
               profile.GetLevel(15)!=1 || !GlowIsCyan(UnderbodyLight()))
            { Finish(false,id+": values lost after scene reload"); yield break; }
        }
        if (!(bool)swap.Invoke(selection,new object[]{"bugatti_chiron",false})) { Finish(false,"Chiron reload swap failed"); yield break; }
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        if(profile.VehicleId!="bugatti_chiron" || profile.GetLevel(9)!=3 || profile.GetLevel(16)!=1 || profile.GetLevel(NeonTuningProfile.DrivetrainCategory)!=0)
        { Finish(false,"Chiron settings lost after scene reload"); yield break; }
        Finish(true,(skipSvj ? "four cars plus Chiron (SVJ skipped)" : "four cars plus SVJ and Chiron")+": grounded lowering, controlled dyno, preview/apply/cancel, exit and scene reload; injected input, no physical road drive or keyboard test");
    }

    Transform[] RollingPivots(int model)
    {
        Transform[] result=new Transform[4];
        foreach(Transform t in car.GetComponentsInChildren<Transform>(true)) if(t.gameObject.activeInHierarchy)
            for(int w=0;w<4;w++) if(t.name==WheelPrefixes[model]+" rolling pivot "+(w+1))
            { if(result[w]!=null) return null; result[w]=t; }
        foreach(var t in result) if(t==null || t.parent==null) return null;
        return result;
    }

    Transform[] SvjRollingPivots() => NamedRollingPivots("SVJ rolling pivot ");

    Transform[] NamedRollingPivots(string prefix)
    {
        var result=new Transform[4];
        foreach(Transform t in car.GetComponentsInChildren<Transform>(true))
        {
            if(!t.gameObject.activeInHierarchy || !t.name.StartsWith(prefix) || t.parent==null) continue;
            for(int w=0;w<4;w++) if(Vector3.Distance(t.parent.position,shop.WorkshopWheelCenter(w))<.01f)
            { if(result[w]!=null) return null; result[w]=t; }
        }
        foreach(var t in result) if(t==null) return null;
        return result;
    }

    bool Bind()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        var workshop = FindFirstObjectByType<NeonTuningWorkshop>();
        stations = workshop != null ? workshop.GetComponent<NeonWorkshopStations>() : null;
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        shop = car != null ? car.GetComponent<VehicleTuning>() : null;
        profile = car != null ? car.GetComponent<NeonTuningProfile>() : null;
        selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        swap = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", PrivateInstance);
        return car != null && stations != null && stations.StationsReady && body != null && shop != null && profile != null && selection != null && swap != null;
    }
    void Place(Vector3 position)
    {
        body.isKinematic = false;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = position; body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
    }
    IEnumerator WaitStation()
    {
        waitFailed = false;
        float until = Time.realtimeSinceStartup + StepTimeout;
        yield return null;
        while ((shop.WorkshopTransitioning || stations.MechanismsMoving) && Time.realtimeSinceStartup < until) yield return null;
        waitFailed = shop.WorkshopTransitioning || stations.MechanismsMoving;
    }
    IEnumerator WaitClose()
    {
        waitFailed = false;
        float until = Time.realtimeSinceStartup + StepTimeout;
        yield return null;
        while (shop.ShopOpen && Time.realtimeSinceStartup < until) yield return null;
        waitFailed = shop.ShopOpen;
    }
    Light UnderbodyLight()
    {
        Transform fixture = car != null ? car.transform.Find("Tuning underbody light") : null;
        return fixture != null ? fixture.GetComponent<Light>() : null;
    }
    static bool GlowIsCyan(Light light)
    {
        return light != null && light.enabled && light.color == new Color(.05f, .75f, 1f);
    }
    string CheckWheelSupport(int model, int category)
    {
        Transform[] rolling = new Transform[4];
        foreach (Transform t in car.GetComponentsInChildren<Transform>(true))
            if (t.gameObject.activeInHierarchy)
                for (int w = 0; w < 4; w++)
                    if (t.name == WheelPrefixes[model] + " rolling pivot " + (w + 1))
                    {
                        if (rolling[w] != null) return "duplicate rolling pivot " + w;
                        rolling[w] = t;
                    }
        for (int w = 0; w < 4; w++)
        {
            if (rolling[w] == null || rolling[w].parent == null) return "missing rolling pivot " + w;
            float bottom = renderedSteerBottom[w];
            if (float.IsInfinity(bottom)) return "no visible wheel renderer " + w;
            Vector3 wheel = renderedSvjPivots[w];
            if (Vector3.Distance(wheel, renderedWheels[w]) > .005f)
                return "wheel visual position mismatch " + w;
            if (category == 4)
            {
                float radius = shop.WorkshopWheelRadius(w);
                if (radius <= 0f) return "invalid wheel radius " + w;
                for (int pair = 0; pair < 2; pair++)
                {
                    Vector3 roller = stations.RollerCenter(w, pair);
                    float error = Mathf.Abs(Vector3.Distance(wheel, roller) - radius - NeonWorkshopStations.DynoRollerRadius);
                    if (error > .02f || Mathf.Abs(wheel.z - roller.z) > .01f)
                        return "wheel/roller tangent " + w + "/" + pair + " error=" + error + " lateral=" + Mathf.Abs(wheel.z - roller.z);
                }
            }
            else
            {
                float floor = NeonWorkshopStations.FloorSurfaceForCategory(category);
                if (Mathf.Abs(bottom - floor) > .015f)
                    return "visible wheel bottom " + w + "=" + bottom + " floor=" + floor;
            }
        }
        return null;
    }
    sealed class MaterialSnapshot { public Material Material; public string Property; public Color Color; }
    void LogC63Materials(string phase)
    {
        var block = new MaterialPropertyBlock();
        foreach (var renderer in car.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.gameObject.activeInHierarchy || !renderer.transform.IsChildOf(car.transform)) continue;
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                var m = materials[i]; if (m == null) continue;
                string label = (renderer.name + " " + m.name).ToLowerInvariant();
                if (!label.Contains("c63mat") && !label.Contains("light_glass") && !label.Contains("light")) continue;
                block.Clear(); renderer.GetPropertyBlock(block);
                bool globalBlock = !block.isEmpty;
                block.Clear(); renderer.GetPropertyBlock(block, i);
                string color = m.HasProperty("baseColorFactor") ? m.GetColor("baseColorFactor").ToString("F3") :
                    m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString("F3") : "none";
                string emission = m.HasProperty("emissiveFactor") ? m.GetColor("emissiveFactor").ToString("F3") :
                    m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor").ToString("F3") : "none";
                Debug.Log("WORKSHOP44 C63 MATERIAL " + phase + " renderer=" + renderer.name + " material=" + m.name +
                    " shader=" + (m.shader != null ? m.shader.name : "null") + " color=" + color + " emission=" + emission +
                    " emissionKeyword=" + m.IsKeywordEnabled("_EMISSION") + " rendererBlock=" + globalBlock + " propertyBlock=" + !block.isEmpty +
                    " blockBase=" + block.GetColor("_BaseColor").ToString("F3") + " blockEmission=" + block.GetColor("_EmissionColor").ToString("F3"));
            }
        }
    }
    List<MaterialSnapshot> SnapshotProtected()
    {
        var result = new List<MaterialSnapshot>();
        foreach (var r in car.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.gameObject.activeInHierarchy) continue;
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null) continue;
                string n = (r.name + " " + m.name).ToLowerInvariant();
                if (!(n.Contains("interior") || n.Contains("tire") || n.Contains("tyre") || n.Contains("glass") || n.Contains("lights"))) continue;
                string prop = m.HasProperty("baseColorFactor") ? "baseColorFactor" : m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
                if (prop != null) result.Add(new MaterialSnapshot { Material = m, Property = prop, Color = m.GetColor(prop) });
            }
        }
        return result;
    }
    static bool ProtectedUnchanged(List<MaterialSnapshot> materials)
    {
        foreach (var s in materials) if (s.Material == null || s.Material.GetColor(s.Property) != s.Color) return false;
        return true;
    }
    IEnumerator CaptureUI(string name)
    {
        waitFailed = false;
        string prefix = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-workshop-realistic") >= 0 ?
            "Werkstatt49-Texturen-UI-" : "Werkstatt48-Helligkeit-UI-";
        string path = Path.GetFullPath("Projektmaterial/Vorschauen/" + prefix + name + ".png");
        if (File.Exists(path) || Screen.width != 1920 || Screen.height != 1080) { Debug.LogError("UI capture exists or Game view not 1920x1080: " + path); waitFailed = true; yield break; }
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        // URP renders the bright cyan FallbackLoading shader while an editor
        // shader variant is still compiling. Do not mistake it for car paint.
        yield return null; yield return null; yield return null;
        float shaderDeadline = Time.realtimeSinceStartup + 45f;
        while (ShaderUtil.anythingCompiling && Time.realtimeSinceStartup < shaderDeadline) yield return null;
        if (ShaderUtil.anythingCompiling) { Debug.LogError("Shader compilation did not settle for " + name); waitFailed = true; yield break; }
        yield return null; yield return null;
        ScreenCapture.CaptureScreenshot(path);
        for (int frame = 0; frame < 500 && !File.Exists(path); frame++) yield return null;
        yield return null; yield return null;
        if (!Is1080(path) || !HasVisiblePixels(path)) { Debug.LogError("Invalid or black UI capture: " + path); waitFailed = true; }
        else Debug.Log("WORKSHOP43 UI SCREENSHOT " + path);
    }
    static bool HasVisiblePixels(string path)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        try {
            if (!texture.LoadImage(File.ReadAllBytes(path))) return false;
            Color32[] pixels = texture.GetPixels32();
            int bright = 0;
            for (int i=0; i<pixels.Length; i+=97)
                if (pixels[i].r>12 || pixels[i].g>12 || pixels[i].b>12) bright++;
            return bright > 100;
        } catch (Exception ex) { Debug.LogError(ex); return false; }
        finally { Destroy(texture); }
    }

    static bool Is1080(string path)
    {
        try
        {
            using (var f = File.OpenRead(path))
            {
                byte[] h = new byte[24]; if (f.Read(h, 0, h.Length) != h.Length) return false;
                byte[] signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
                for (int i = 0; i < 8; i++) if (h[i] != signature[i]) return false;
                return ((h[16] << 24) | (h[17] << 16) | (h[18] << 8) | h[19]) == 1920 &&
                       ((h[20] << 24) | (h[21] << 16) | (h[22] << 8) | h[23]) == 1080;
            }
        }
        catch (Exception ex) { Debug.LogError(ex); return false; }
    }
    static bool Overview(string name, Vector3 position, Vector3 targetPosition)
    {
        var main = Camera.main; if (main == null) return false;
        var camera = new GameObject("Workshop 4.3 overview camera").AddComponent<Camera>();
        camera.CopyFrom(main); camera.transform.position = position; camera.transform.LookAt(targetPosition);
        bool result = RenderCamera(camera, name);
        Destroy(camera.gameObject);
        return result;
    }
    static bool RenderCamera(Camera camera, string name)
    {
        if (camera == null) return false;
        string path = Path.GetFullPath("Projektmaterial/Vorschauen/Werkstatt45b-Kamera-" + name + ".png");
        if (File.Exists(path)) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var previous = RenderTexture.active; var rt = new RenderTexture(1920, 1080, 24);
        var texture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
            texture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); texture.Apply(); File.WriteAllBytes(path, texture.EncodeToPNG());
            Debug.Log("WORKSHOP43 CAMERA RENDER WITHOUT UI " + path); return true;
        }
        catch (Exception ex) { Debug.LogError(ex); return false; }
        finally { camera.targetTexture = null; RenderTexture.active = previous; Destroy(texture); rt.Release(); Destroy(rt); }
    }
    static void ReportPerformance()
    {
        FrameTimingManager.CaptureFrameTimings();
        var timings = new FrameTiming[1];
        uint count = FrameTimingManager.GetLatestTimings(1, timings);
        Debug.Log("WORKSHOP43 PERFORMANCE allocatedBytes=" + Profiler.GetTotalAllocatedMemoryLong() +
                  (count > 0 ? " cpuFrameMs=" + timings[0].cpuFrameTime + " gpuFrameMs=" + timings[0].gpuFrameTime : " CPU/GPU frame timings unavailable") +
                  "; single sample, not a benchmark");
    }
    IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(300f); if (!done) Finish(false, "validation timeout"); }
    void Finish(bool success, string detail)
    {
        if (done) return; done = true;
        Debug.Log("WORKSHOP43 " + (success ? "PASS: " : "FAIL: ") + detail);
        NeonWorkshop43Validation.Cleanup(); EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
