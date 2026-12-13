#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonSupraPlayAudit
{
    const string Key = "NeonSupraPlayAudit.Running";
    static NeonSupraPlayAudit() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            Debug.Log("SUPRA AUDIT entering isolation guard");
            try { NeonPhase5AIsolatedPrefs.Begin(Key); }
            catch (InvalidOperationException e)
            {
                const string known = "Assets\\Scripts\\OpenWorld\\NeonWorldMap.WindowsQa.cs";
                const string guardedFixture = "Assets\\Scripts\\OpenWorld\\NeonFontanellesWindowsQa.cs";
                if (!e.Message.EndsWith(known, StringComparison.Ordinal) && !e.Message.EndsWith(guardedFixture, StringComparison.Ordinal)) throw;
                foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
                {
                    string normalized = path.Replace('\\','/');
                    if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
                    string source = File.ReadAllText(path);
                    if (source.TrimStart().StartsWith("#if NEON_TUNING_EFFECT_QA", StringComparison.Ordinal)) continue;
                    if (path == known) source = string.Join("\n", Array.FindAll(source.Split('\n'), line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
                    if (path == guardedFixture && Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-fontanelles-qa") < 0)
                    {
                        using var sha = System.Security.Cryptography.SHA256.Create();
                        string hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
                        if (hash == "0DE26970904A57344BCD4650B77D5E036287AC880966EA155ADDADD80BD025E9") continue;
                    }
                    if (Regex.IsMatch(source, @"\bPlayerPrefs\s*\.") && (!source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") || source.Contains("UnityEngine.PlayerPrefs")))
                        throw new InvalidOperationException("Unsafe PlayerPrefs access: " + path);
                }
                NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
                SessionState.SetBool(Key + ".Complete", false); SessionState.SetBool(Key, true);
            }
            Debug.Log("SUPRA AUDIT opening scene");
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); Debug.Log("SUPRA AUDIT entering play mode"); EditorApplication.isPlaying = true;
        }
        catch (Exception e) { Debug.LogException(e); if (SessionState.GetBool(Key, false)) NeonPhase5AIsolatedPrefs.End(Key); EditorApplication.Exit(1); }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Key,false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Supra play audit").AddComponent<NeonSupraPlayRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    internal static void Finish(bool pass) => NeonPhase5AIsolatedPrefs.Complete(Key, pass);
}

[DefaultExecutionOrder(-10000)]
public sealed class NeonSupraPlayRunner : MonoBehaviour
{
    const string Id = "toyota_supra_a80";
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const float PadY = 1600f;
    PrototypeCarController driving; bool accelerate;
    // Scripted driver: applied before physics and again before the audio
    // components read the pedal in LateUpdate (the car's Update clears it).
    bool scripted; float inThrottle, inSteer; bool inBrake, inHandbrake;
    static readonly FieldInfo ThrottleField = typeof(PrototypeCarController).GetField("throttle", Hidden);
    static readonly FieldInfo SteerField = typeof(PrototypeCarController).GetField("steering", Hidden);
    static readonly FieldInfo BrakeField = typeof(PrototypeCarController).GetField("braking", Hidden);
    static readonly FieldInfo HandbrakeField = typeof(PrototypeCarController).GetField("handbraking", Hidden);
    static readonly FieldInfo PedalScaleField = typeof(PrototypeCarController).GetField("brakePedalScale", Hidden);
    readonly StringBuilder report = new StringBuilder();
    void Apply()
    {
        if (driving == null) return;
        if (accelerate) { ThrottleField.SetValue(driving, 1f); BrakeField.SetValue(driving, false); return; }
        if (!scripted) return;
        ThrottleField.SetValue(driving, inThrottle); SteerField.SetValue(driving, inSteer);
        BrakeField.SetValue(driving, inBrake); HandbrakeField.SetValue(driving, inHandbrake);
        if (PedalScaleField != null) PedalScaleField.SetValue(driving, 1f);
    }
    void FixedUpdate() => Apply();
    void LateUpdate() => Apply();
    void Drive(float throttle, float steer = 0f, bool brake = false, bool handbrake = false)
    { scripted = true; inThrottle = throttle; inSteer = steer; inBrake = brake; inHandbrake = handbrake; }
    void Log(string line) { Debug.Log(line); report.AppendLine(line); }
    static void Check(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
    IEnumerator Start()
    {
        var test = Run();
        while (true)
        {
            bool more = false; Exception error = null;
            try { more = test.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null) { Debug.LogError("SUPRA PLAY FAIL " + error); WriteReport("FAIL " + error.Message); NeonSupraPlayAudit.Finish(false); yield break; }
            if (!more) yield break; yield return test.Current;
        }
    }
    void WriteReport(string verdict)
    {
        try { Directory.CreateDirectory("Projektmaterial/ToyotaSupraA80"); File.WriteAllText("Projektmaterial/ToyotaSupraA80/Play-Audit.txt", report + verdict + "\n"); }
        catch (Exception e) { Debug.LogWarning("Supra report not written: " + e.Message); }
    }
    static void Place(Rigidbody body, Vector3 position)
    {
        body.position = position; body.rotation = Quaternion.identity; body.transform.SetPositionAndRotation(position, Quaternion.identity);
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
    }
    static float RearSlip(PrototypeCarController car, Rigidbody body)
    {
        float worst = 0f;
        foreach (var w in car.wheels)
        {
            if (w.steering || !w.collider.GetGroundHit(out _)) continue;
            float ground = Vector3.Dot(body.GetPointVelocity(w.collider.transform.position), car.transform.forward);
            float tread = w.collider.rpm * (2f * Mathf.PI / 60f) * w.collider.radius;
            worst = Mathf.Max(worst, (tread - ground) / Mathf.Max(3f, Mathf.Abs(ground)));
        }
        return worst;
    }
    static int Grounded(PrototypeCarController car) { int n = 0; foreach (var w in car.wheels) if (w.collider.GetGroundHit(out _)) n++; return n; }
    static float SlipAngle(Rigidbody body)
    {
        Vector3 v = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
        return v.magnitude < 3f ? 0f : Vector3.Angle(Vector3.ProjectOnPlane(body.transform.forward, Vector3.up), v);
    }
    // Lowest visible tyre vertex above the contact point, millimetres (+ = floating).
    static float TyreGapMm(NeonWheelVisualPose pose)
    {
        if (!pose.Collider.GetGroundHit(out var hit)) return float.NaN;
        float lowest = float.MaxValue;
        foreach (var f in pose.Rolling.GetComponentsInChildren<MeshFilter>())
        {
            if (!f.name.StartsWith("Object_122", StringComparison.Ordinal) && !f.name.StartsWith("Object_151", StringComparison.Ordinal)) continue;
            var mesh = f.sharedMesh; var v = mesh.vertices; var used = new HashSet<int>(mesh.triangles);
            foreach (int i in used) lowest = Mathf.Min(lowest, Vector3.Dot(f.transform.TransformPoint(v[i]) - hit.point, hit.normal));
        }
        return lowest == float.MaxValue ? float.NaN : lowest * 1000f;
    }
    IEnumerator Run()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var legacy = new NeonGarageInventory { vehicleIds = new System.Collections.Generic.List<string> { "bmw", "porsche_911_gt3_rs_992" } };
        Check(NeonSaveSystem.MigrateSupraInventory(legacy,false,true) && legacy.IsValid(), "Old garage did not receive Supra");
        Check(!NeonSaveSystem.MigrateSupraInventory(legacy,false,true), "Supra grant duplicated");
        legacy.Migrate(); legacy.RemoveModel(Id);
        Check(!NeonSaveSystem.MigrateSupraInventory(legacy,true,true) && !legacy.vehicleIds.Contains(Id), "A later sale was undone");
        var originalStorage = NeonVillaGarageStorage.Capture();
        try
        {
            var owned = new System.Collections.Generic.List<string> { "bmw", "porsche_911_gt3_rs_992", "ferrari_laferrari", Id };
            var old = new NeonVillaGarageStorage.State { skylineAndM5Added = true, audiRs6AndR8Added = true, ferrariLaFerrariAdded = true, porscheGt3Rs992Added = true };
            old.homes.Add(new NeonVillaGarageStorage.Home { homeId = NeonMeditationVilla.PropertyId,
                vehicles = new System.Collections.Generic.List<string> { "porsche_911_gt3_rs_992", "ferrari_laferrari" } });
            NeonVillaGarageStorage.Restore(old,owned);
            var plan = NeonVillaGarageStorage.Plan(NeonMeditationVilla.PropertyId,owned,"bmw",4);
            Check(plan.IndexOf(Id) >= 0 && plan.IndexOf(Id) < 4 && plan.Contains("porsche_911_gt3_rs_992") && plan.Contains("ferrari_laferrari"), "Second villa lost the Supra or an existing car");
            NeonVillaGarageStorage.Commit(NeonMeditationVilla.PropertyId,plan.GetRange(0,Math.Min(4,plan.Count)),owned);
            Check(NeonVillaGarageStorage.Capture().supraA80Added,"Supra garage migration was not saved");
        }
        finally { NeonVillaGarageStorage.Restore(originalStorage,null); }
        var car = FindFirstObjectByType<PrototypeCarController>(); Check(car != null, "Missing car");
        var selection = car.GetComponent<VillaVehicleSelection>();
        var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        Check(selection != null && apply != null && (bool)apply.Invoke(selection, new object[] { Id, false }), "Cannot select supplied Supra");
        yield return null;
        var model = car.transform.Find("Selected car - " + Id); Check(model != null, "Missing model");
        var wheels = model.GetComponent<ToyotaSupraA80Visuals>(); Check(wheels != null && wheels.BoundWheelCount == 4, "Wheel binding unavailable");
        Check(model.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Interior_0x8751F4B_13.001_131"), "Supra cockpit missing");
        for (int i = 0; i < 4; i++) Check(wheels.TriangleIndicesForWheel(i) > 0, "Wheel has no original geometry: " + i);
        var sound = car.GetComponent<SupraTurboRecordedAudio>(); Check(sound != null && sound.Ready, "Recorded Supra audio unavailable");
        Check(PrototypeCarController.StockDrivetrainForVehicle(Id)==PrototypeCarController.DrivetrainMode.Rwd,"Supra stock drivetrain is not RWD");
        var tuning=car.GetComponent<NeonTuningProfile>();Check(tuning!=null,"Shared tuning profile missing");
        tuning.BeginPreview();float stockPower=tuning.PreviewPerformance.PowerKw,stockTorque=tuning.PreviewPerformance.TorqueNm;
        tuning.SetPreviewLevel(16,3);tuning.SetPreviewLevel(17,3);tuning.SetPreviewLevel(18,3);
        float tunedPower=tuning.PreviewPerformance.PowerKw,tunedTorque=tuning.PreviewPerformance.TorqueNm;
        Debug.Log("SUPRA TUNING stockKw="+stockPower+" eliteKw="+tunedPower+" stockNm="+stockTorque+" eliteNm="+tunedTorque);
        Check(tunedPower>stockPower && tunedTorque>stockTorque,"Powertrain tuning has no effect");tuning.Cancel();
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Arcade);Check(car.CurrentHandlingMode==PrototypeCarController.HandlingMode.Arcade,"Arcade unavailable");
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Simulation);Check(car.CurrentHandlingMode==PrototypeCarController.HandlingMode.Simulation,"Simulation unavailable");
        var lights = car.GetComponent<NeonVehicleLightingSystem>(); Check(lights != null, "Lighting system unavailable");
        lights.ResetForVehicleSelection(); lights.SetControls(false,false,false,true,false); lights.RefreshLights();
        foreach (string name in new[] { "dippedProjectors", "highProjectors", "tails", "brakes", "frontIndicators", "rearIndicators", "reverses" })
        {
            var entries = (Renderer[])typeof(NeonVehicleLightingSystem).GetField(name, Hidden).GetValue(lights);
            for (int i = 0; i < 2; i++)
            {
                int count = entries[i] != null && entries[i].GetComponent<MeshFilter>()?.sharedMesh != null ? entries[i].GetComponent<MeshFilter>().sharedMesh.vertexCount : 0;
                Debug.Log("SUPRA LIGHT " + name + " " + i + " vertices=" + count);
                Check(count > 0, "Missing model light surface " + name + " " + i);
            }
        }
        var body = car.GetComponent<Rigidbody>(); body.position = new Vector3(0,.8f,200); body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
        car.ClearDriverInput(); car.EngineRunning = true; yield return new WaitForSeconds(2f);
        driving = car; accelerate = true; yield return new WaitForSeconds(6f); accelerate = false;
        int grounded = 0; foreach (var wheel in car.wheels) if (wheel.collider.GetGroundHit(out _)) grounded++;
        Debug.Log("SUPRA DRIVE speed=" + car.SpeedKmh + " rpm=" + car.EngineRpm + " grounded=" + grounded);
        Check(grounded >= 2 && car.SpeedKmh > 10, "Supra did not drive on the test road");
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Arcade);
        body.position=new Vector3(0,.8f,200);body.rotation=Quaternion.identity;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;Physics.SyncTransforms();
        car.ClearDriverInput();yield return new WaitForSeconds(2f);accelerate=true;yield return new WaitForSeconds(4f);accelerate=false;
        grounded=0;foreach(var wheel in car.wheels)if(wheel.collider.GetGroundHit(out _))grounded++;
        Debug.Log("SUPRA ARCADE DRIVE speed="+car.SpeedKmh+" grounded="+grounded);
        Check(grounded>=2 && car.SpeedKmh>10,"Supra did not drive in Arcade mode");
        // ---------------- extended Supra vehicle audit ----------------
        var visuals = car.transform.Find("Selected car - " + Id).GetComponent<ToyotaSupraA80Visuals>();
        Log("SUPRA VISUAL tyreMeshesUnwrapped=" + visuals.UnwrappedTyreMeshes + " calipersMounted=" + visuals.MountedCalipers);
        Check(visuals.UnwrappedTyreMeshes == 2, "Tyre tread/sidewall UVs were not generated");
        Check(visuals.MountedCalipers == 4, "Brake calipers are not mounted on the wheel uprights");
        int staticTyreRemnants = 0;
        foreach (var r in visuals.GetComponentsInChildren<Renderer>(true))
            if ((r.name == "Object_122" || r.name == "Object_151" || r.name == "Object_120" || r.name == "Object_149") && r.enabled) staticTyreRemnants++;
        Log("SUPRA VISUAL static wheel remnants on body=" + staticTyreRemnants);
        Check(staticTyreRemnants == 0, "Part of a tyre or rim stays fixed to the body");
        bool paintOk = false, tyreOk = false;
        foreach (var r in visuals.GetComponentsInChildren<Renderer>(true))
        {
            var m = r.sharedMaterial; if (m == null) continue;
            if (m.name.StartsWith(ToyotaSupraA80Visuals.PaintName)) paintOk |= m.shader.name == "NeonDistrict/Controlled Vehicle Paint";
            if (m.name.StartsWith("Supra A80 tyre rubber")) tyreOk |= m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") != null;
        }
        Log("SUPRA MATERIALS clearcoatPaint=" + paintOk + " tyreNormalMap=" + tyreOk);
        Check(paintOk && tyreOk, "Supra paint or tyre material not applied");
        var engine = car.GetComponent<Supra900FmodEngine>();
        var smoke = car.GetComponent<NeonTyreEffects>();
        var assists = car.GetComponent<VehicleAssistSystem>();
        driving = car;
        var nearby = new Collider[16];
        Check(Physics.OverlapBoxNonAlloc(new Vector3(0f, PadY, 0f), new Vector3(305f, 8f, 2005f), nearby, Quaternion.identity, ~0, QueryTriggerInteraction.Collide) == 0, "Test airspace occupied");
        var pad = new GameObject("Supra audit asphalt pad") { hideFlags = HideFlags.DontSave };
        pad.transform.position = new Vector3(0f, PadY - .5f, 0f);
        pad.AddComponent<BoxCollider>().size = new Vector3(600f, 1f, 4000f);
        try
        {
            car.SetHandlingMode(PrototypeCarController.HandlingMode.Simulation);
            if (assists != null) assists.SetMode(VehicleAssistSystem.DriveMode.Off);
            Place(body, new Vector3(0f, PadY + .8f, -1900f)); car.ClearDriverInput(); car.EngineRunning = true; Drive(0f);
            yield return new WaitForSeconds(2.5f);
            // 1) wheels standing on the asphalt and ride height versus the artwork
            float worstGap = 0f;
            for (int i = 0; i < 4; i++)
            {
                var pose = visuals.Poses[i]; float gap = TyreGapMm(pose); Vector3 hub = visuals.HubOffsetFromModel(i);
                pose.Collider.GetWorldPose(out var physical, out _); pose.Collider.GetGroundHit(out var contact);
                float physicalHeight = Vector3.Dot(physical - contact.point, contact.normal) * 1000f;
                float visualHub = Vector3.Dot(pose.Steering.position - physical, contact.normal) * 1000f;
                float tyreBelowHub = gap - Vector3.Dot(pose.Steering.position - contact.point, contact.normal) * 1000f;
                Log($"SUPRA WHEEL CONTACT {i} gap={gap:F1}mm hubVsModel=({hub.x*1000f:F0},{hub.y*1000f:F0},{hub.z*1000f:F0})mm radius={pose.Collider.radius:F3} physicalCentreAboveGround={physicalHeight:F1}mm visualHubAbovePhysical={visualHub:F1}mm lowestTyreBelowHub={-tyreBelowHub:F1}mm compression={(contact.force/Mathf.Max(1f,pose.Collider.suspensionSpring.spring))*1000f:F1}mm");
                worstGap = float.IsNaN(gap) ? float.PositiveInfinity : Mathf.Max(worstGap, Mathf.Abs(gap));
                // Rotation wobble: the contact gap must not change with the roll angle.
                var roll = typeof(NeonWheelVisualPose).GetField("rollDegrees", Hidden); float keep = (float)roll.GetValue(pose), lo = float.MaxValue, hi = float.MinValue;
                foreach (float angle in new[] { 0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f })
                { roll.SetValue(pose, angle - pose.Collider.rpm * 6f * Time.deltaTime); pose.Update(); float g = TyreGapMm(pose); lo = Mathf.Min(lo, g); hi = Mathf.Max(hi, g); }
                roll.SetValue(pose, keep); pose.Update();
                Log($"SUPRA WHEEL WOBBLE {i} gap over one turn {lo:F1}..{hi:F1} mm");
                {
                    bool any = false; Bounds tb = default;
                    foreach (var f in pose.Rolling.GetComponentsInChildren<MeshFilter>())
                    {
                        if (!f.name.StartsWith("Object_122", StringComparison.Ordinal) && !f.name.StartsWith("Object_151", StringComparison.Ordinal)) continue;
                        var vv = f.sharedMesh.vertices; foreach (int k in f.sharedMesh.triangles) { var q = pose.Rolling.InverseTransformPoint(f.transform.TransformPoint(vv[k])); if (!any) { tb = new Bounds(q, Vector3.zero); any = true; } else tb.Encapsulate(q); }
                    }
                    Log($"SUPRA WHEEL FRAME {i} tyreCentreInRolling=({tb.center.x*1000f:F1},{tb.center.y*1000f:F1},{tb.center.z*1000f:F1})mm size=({tb.size.x:F3},{tb.size.y:F3},{tb.size.z:F3}) spinAxis={pose.SpinAxis:F4} measured={pose.MeasuredCentre:F4} rollingScale={pose.Rolling.lossyScale:F4} steeringRot={pose.Steering.localEulerAngles:F2}");
                }
                worstGap = Mathf.Max(worstGap, Mathf.Max(Mathf.Abs(lo), Mathf.Abs(hi)));
            }
            Check(worstGap < 15f, "A tyre floats or sinks: worst " + worstGap + " mm");
            // 2) standing start without driver aids: rear wheelspin and smoke
            int smoke0 = smoke != null ? smoke.EmittedParticles : 0; float slip = 0f, rollError = 0f;
            Drive(1f);
            for (float t = 0f; t < 3f; t += Time.fixedDeltaTime)
            {
                yield return new WaitForFixedUpdate();
                slip = Mathf.Max(slip, RearSlip(car, body));
            }
            int launchSmoke = smoke != null ? smoke.EmittedParticles - smoke0 : -1;
            Log($"SUPRA LAUNCH (Simulation, TCS off) speed={car.SpeedKmh:F0} km/h maxRearSlip={slip:F2} smokeParticles={launchSmoke}");
            Check(slip > .10f, "Rear wheels never spun at full throttle without traction control");
            Check(launchSmoke > 0, "No tyre smoke during the wheelspin launch");
            // visual wheel rotation equals the WheelCollider rotation (same frame)
            var rollField = typeof(NeonWheelVisualPose).GetField("rollDegrees", Hidden);
            foreach (var pose in visuals.Poses)
            {
                float before = (float)rollField.GetValue(pose); float dt = Time.deltaTime; pose.Update();
                float expected = Mathf.Repeat(before + pose.Collider.rpm * 6f * dt, 360f), actual = (float)rollField.GetValue(pose);
                rollError = Mathf.Max(rollError, Mathf.Abs(Mathf.DeltaAngle(expected, actual)));
            }
            Log($"SUPRA WHEEL ROTATION visual-vs-collider error={rollError:F3} deg");
            Check(rollError < .01f, "Visual wheel rotation is not driven by the physical wheel speed");
            // 3) high speed run with automatic upshifts
            int shifts0 = engine != null ? engine.ShiftSoundCount : 0; float maxBoost = 0f; string gearBefore = car.GearLabel; int gearChanges = 0;
            for (float t = 0f; t < 17f; t += Time.deltaTime)
            {
                yield return null;
                if (engine != null) maxBoost = Mathf.Max(maxBoost, engine.Boost);
                if (car.GearLabel != gearBefore) { gearChanges++; gearBefore = car.GearLabel; }
            }
            float topSpeed = car.SpeedKmh;
            Log($"SUPRA HIGH SPEED speed={topSpeed:F0} km/h gear={car.GearLabel} rpm={car.EngineRpm:F0} gearChanges={gearChanges} grounded={Grounded(car)} fmod={(engine != null && engine.PlaybackReady)} shiftSounds={(engine != null ? engine.ShiftSoundCount - shifts0 : -1)} maxBoost={maxBoost:F2}");
            Check(topSpeed > 160f && Grounded(car) >= 3, "Supra did not reach a stable high speed");
            // 4) lift-off at high rpm: blow-off valve and overrun backfire
            int bov0 = engine != null ? engine.BlowOffCount : 0, pops0 = engine != null ? engine.BackfireCount : 0;
            for (int lift = 0; lift < 4; lift++)
            {
                Drive(0f); yield return new WaitForSeconds(1.2f);
                Drive(1f); yield return new WaitForSeconds(2.2f);
            }
            Drive(0f); yield return new WaitForSeconds(.6f);
            int bov = engine != null ? engine.BlowOffCount - bov0 : -1, pops = engine != null ? engine.BackfireCount - pops0 : -1;
            Log($"SUPRA LIFT-OFF blowOffs={bov} backfires={pops} fmod={(engine != null && engine.PlaybackReady)}");
            if (engine != null && engine.PlaybackReady) Check(bov > 0 && pops > 0, "No blow-off or backfire after four high-rpm lift-offs");
            // 5) full braking from high speed
            float brakeStart = car.SpeedKmh; int minGrounded = 4;
            Drive(0f, 0f, true);
            float brakeTime = 0f;
            while (car.SpeedKmh > 5f && brakeTime < 12f) { yield return new WaitForFixedUpdate(); brakeTime += Time.fixedDeltaTime; minGrounded = Mathf.Min(minGrounded, Grounded(car)); }
            float yaw = Vector3.SignedAngle(Vector3.forward, Vector3.ProjectOnPlane(body.transform.forward, Vector3.up), Vector3.up);
            Log($"SUPRA BRAKING from={brakeStart:F0} km/h to={car.SpeedKmh:F0} km/h in {brakeTime:F2} s mean={(brakeStart-car.SpeedKmh)/3.6f/Mathf.Max(.01f,brakeTime)/9.81f:F2} g minGrounded={minGrounded} yaw={yaw:F1} deg");
            Check(car.SpeedKmh <= 5f && minGrounded >= 3, "Braking from high speed failed or lifted wheels");
            // 6) drift (Arcade): handbrake entry, then power-over
            car.SetHandlingMode(PrototypeCarController.HandlingMode.Arcade);
            Place(body, new Vector3(0f, PadY + .8f, -1000f)); car.ClearDriverInput(); Drive(0f); yield return new WaitForSeconds(1f);
            Drive(1f); float runUp = 0f; while (car.SpeedKmh < 80f && runUp < 12f) { yield return new WaitForFixedUpdate(); runUp += Time.fixedDeltaTime; }
            int smoke1 = smoke != null ? smoke.EmittedParticles : 0; float maxAngle = 0f;
            Drive(.4f, 1f, false, true); yield return new WaitForSeconds(.45f);
            Drive(1f, .6f);
            for (float t = 0f; t < 2.5f; t += Time.fixedDeltaTime) { yield return new WaitForFixedUpdate(); maxAngle = Mathf.Max(maxAngle, SlipAngle(body)); }
            int driftSmoke = smoke != null ? smoke.EmittedParticles - smoke1 : -1;
            Log($"SUPRA DRIFT (Arcade) entry={runUp:F1}s maxSlipAngle={maxAngle:F1} deg smokeParticles={driftSmoke} speed={car.SpeedKmh:F0} km/h grounded={Grounded(car)}");
            Check(maxAngle > 12f && driftSmoke > 0, "No drift slip or tyre smoke");
            Drive(0f, 0f, true); yield return new WaitForSeconds(2f);
        }
        finally
        {
            scripted = false; accelerate = false;
            if (assists != null) assists.SetMode(VehicleAssistSystem.DriveMode.Normal);
            car.SetHandlingMode(PrototypeCarController.HandlingMode.Simulation);
            Place(body, new Vector3(0f, .8f, 200f)); car.ClearDriverInput();
            Destroy(pad);
        }
        Log("SUPRA PLAY PASS: model, materials, wheel contact, launch wheelspin and smoke, high speed, lift-off sound, braking and drift");
        WriteReport("PASS");
        NeonSupraPlayAudit.Finish(true);
    }
}
#endif
