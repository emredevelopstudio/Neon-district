#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Repeatable real WheelCollider comparison on an isolated temporary flat road.
// Invoke with -executeMethod NeonElitePowerComparison.Run in the existing project.
[InitializeOnLoad]
public static class NeonElitePowerComparison
{
    private const string Pending = "NeonElitePowerComparison.Pending";
    internal const string AudioOnlyScope = "NeonElitePowerComparison.LimiterAudioOnly";
    static NeonElitePowerComparison() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run() => Begin(false);
    public static void RunLimiterAudio() => Begin(true);
    private static void Begin(bool audioOnly)
    {
        SessionState.SetBool(AudioOnlyScope, audioOnly);
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("ELITE COMPARISON FAIL: Edit mode required"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, false);
        if (audioOnly)
        {
            try { PreloadEditorAudioSdk(); }
            catch (Exception error)
            {
                SessionState.SetBool(AudioOnlyScope, false);
                Debug.LogError("LIMITER AUDIO BLOCKED: " + error.Message);
                EditorApplication.Exit(1); return;
            }
        }
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("ELITE COMPARISON FAIL: isolated scene bootstrap refused"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, true);
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadAudioLibrary(string path, IntPtr reserved, uint flags);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "GetProcAddress", CharSet = System.Runtime.InteropServices.CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr FindAudioExport(IntPtr library, string name);
    private static IntPtr audioNativeLibrary;
    private static void PreloadEditorAudioSdk()
    {
        if (Application.platform != RuntimePlatform.WindowsEditor || IntPtr.Size != 8)
            throw new InvalidOperationException("FMOD audio probe requires the Windows x64 Editor.");
        // This SDK's Core and Studio editor bindings both name fmodstudioL.
        // Its matching combined binary already exists in SDK staging. Do not
        // relocate it or change plugin import settings to run an editor probe.
        string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,
            "Plugins", "FMOD", "staging", "win", "lib", "x86_64", "fmodstudioL.dll"));
        if (!System.IO.File.Exists(path)) throw new System.IO.FileNotFoundException("Existing FMOD editor SDK binary missing", path);
        var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
        int sdk = FMOD.VERSION.number;
        string expected = string.Format(CultureInfo.InvariantCulture, "{0:X}.{1:X}.{2:X}",
            (sdk >> 16) & 0xffff, (sdk >> 8) & 0xff, sdk & 0xff);
        if (!string.Equals(version.ProductVersion, expected, StringComparison.Ordinal))
            throw new InvalidOperationException("FMOD SDK/binary version mismatch: expected " + expected + ", file=" + version.ProductVersion);
        string hash;
        using (var stream = System.IO.File.OpenRead(path))
        using (var sha = System.Security.Cryptography.SHA256.Create())
            hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
        if (audioNativeLibrary == IntPtr.Zero)
        {
            // Search only this absolute DLL directory and Windows default DLL
            // directories for dependencies; never add a global search path.
            audioNativeLibrary = LoadAudioLibrary(path, IntPtr.Zero, 0x00000100u | 0x00001000u);
            if (audioNativeLibrary == IntPtr.Zero)
                throw new InvalidOperationException("LoadLibraryExW failed for " + path + "; Win32=" + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        }
        foreach (string export in new[] { "FMOD_System_Create", "FMOD_Studio_System_Create" })
            if (FindAudioExport(audioNativeLibrary, export) == IntPtr.Zero)
                throw new InvalidOperationException("Combined FMOD SDK export missing: " + export + "; Win32=" + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        Debug.Log("LIMITER AUDIO NATIVE library=" + path + " sha256=" + hash + " sdk_version=" + expected + " combined_core_studio=True");
        // Intentionally no FreeLibrary: play-mode domain reloads and live FMOD
        // instances must keep this module resident until this test process exits.
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        { SessionState.SetBool(Pending, false); SessionState.SetBool(AudioOnlyScope, false); NeonInputBindings.EndValidationInput(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        SessionState.SetBool(Pending, false);
        new GameObject("TEMP Elite power comparison").AddComponent<NeonElitePowerComparisonRunner>();
    }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonElitePowerComparisonRunner : MonoBehaviour
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const float PadY = 500f;
    // Optional "-elite-vehicles id1,id2" selects other cars (default unchanged).
    private static readonly string[] Vehicles = SelectedVehicles();
    private static string[] SelectedVehicles()
    {
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-elite-vehicles");
        if (at >= 0 && at + 1 < args.Length) return args[at + 1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        return new[] { "bmw_m4_f82", "bmw", "c63_coupe", "bmw_m4_g82" };
    }
    // Turbo first permits a naturally aspirated vehicle to install forced induction
    // before supporting parts. Transmission is independent of the engine budget.
    private static readonly int[] EngineParts = { 17, 16, 18, 24, 26, 27, 28, 29, 30 };
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private readonly Result[,] results = new Result[4, 2];
    private PrototypeCarController car;
    private Rigidbody body;
    private VehicleTuning tuning;
    private NeonTuningProfile profile;
    private VillaVehicleSelection selection;
    private VehicleAssistSystem assist;
    private VehicleNitro nitro;
    private NeonBakedWorldStreamer streamer;
    private MethodInfo selectModel, gearLimitMethod;
    private FieldInfo manualField, gearField, reverseField, shiftField, engineRpmField, filteredWheelRpmField;
    private GameObject pad;
    private Collider padCollider;
    private float oldStep, oldScale;
    private int oldTarget, oldVsync;
    private bool settingsCaptured, active, done, audioOnly;
    private AudioOutputMeter audioMeter;
    private float start, commandAt, previousTime, previousSpeed, t100, t200, peakSpeed, finalSpeed, maxTilt, maxSlip;
    private float plateauStart, plateauMin, plateauMax, maxBeta;
    private double plateauSpeedSum;
    private int plateauSamples, convergedWindowSamples;
    private float convergedWindowMin, convergedWindowMax, convergedWindowSeconds;
    private float driveCutSeconds, earlyCutSeconds, earlyCutBeforeGuardSeconds, earlyCutAfterGuardSeconds;
    private int earlyGearChanges;
    private EarlyDrivelineSample previousEarlySample;
    private bool hasEarlySample;
    private struct EarlyDrivelineSample
    {
        public int gear;
        public float time, roadSpeed, rpm, filteredCoupledRpm, roadGuard;
        public bool cut, guardPassed;
    }
    private int minContacts;
    private bool converged;
    private string currentVehicle;
    private bool elite;
    private LimiterSamples limiterSamples;
    private bool neutralLimiterProbe, manualLimiterProbe, speedLimiterProbeStarted;
    private sealed class LimiterCycle
    {
        public float peakRpm, troughRpm, coupledPeakRpm, coupledTroughRpm, seconds;
        public float RpmDrop => peakRpm - troughRpm;
        public float CoupledRpmDrop => coupledPeakRpm - coupledTroughRpm;
    }
    // FixedUpdate executes after the controller (order 20000), so torque and
    // cut state refer to the same physics step, not an audio/render frame.
    private sealed class LimiterSamples
    {
        public int steps, cutEntries, recoveries, cutSteps, poweredRecoverySteps;
        public float maxCutEngineTorque, maxCutNetWheelTorque, maxWheelPropulsionTorque;
        public float minCutEnvelope = float.PositiveInfinity;
        public float minRpm = float.PositiveInfinity, maxRpm = float.NegativeInfinity, maxRpmStep;
        public float cutRpmFall, recoveryRpmRise;
        public float maxCoupledRpm, maxTachoCouplingError, maxLongitudinalAcceleration, maxLongitudinalJerk;
        public readonly List<LimiterCycle> cycles = new List<LimiterCycle>();
        public readonly List<float> integratedCycleDrops = new List<float>();
        public int missedIntegratedCycles;
        private int previousControllerCycleCount = -1;
        private bool cycleOpen, cycleRecovered;
        private float cyclePeak, cycleTrough, coupledCyclePeak, coupledCycleTrough, cycleStarted;
        private float previousCoupledRpm, previousRoadSpeed, previousAcceleration;
        public bool finite = true;
        private bool previousCut, hasPrevious;
        private float previousRpm;
        public void Record(PrototypeCarController controller, Rigidbody rigidbody)
        {
            bool cut = controller.IsIgnitionCutActive;
            float rpm = controller.EngineRpm, wheelSum = 0f, wheelRpmSum = 0f, contactDriveWeight = 0f;
            float roadSpeed = Vector3.Dot(rigidbody.linearVelocity, controller.transform.forward);
            int cycleCount = controller.RevLimiterCycleCount;
            if (previousControllerCycleCount >= 0 && cycleCount > previousControllerCycleCount)
            {
                missedIntegratedCycles += cycleCount - previousControllerCycleCount - 1;
                integratedCycleDrops.Add(controller.LastRevLimiterDropRpm);
                finite &= IsFinite(controller.LastRevLimiterDropRpm);
            }
            previousControllerCycleCount = cycleCount;
            finite &= IsFinite(rpm) && IsFinite(controller.CurrentEngineTorqueNm) && IsFinite(controller.LimiterCutAmount);
            foreach (var wheel in controller.wheels)
            {
                if (wheel == null || wheel.collider == null) continue;
                float torque = wheel.collider.motorTorque;
                finite &= IsFinite(torque) && IsFinite(wheel.DifferentialTransferNm); wheelSum += torque;
                maxWheelPropulsionTorque = Mathf.Max(maxWheelPropulsionTorque, Mathf.Abs(torque - wheel.DifferentialTransferNm));
                if (wheel.driven && wheel.collider.GetGroundHit(out _))
                {
                    wheelRpmSum += Mathf.Abs(wheel.collider.rpm) * wheel.DriveFraction;
                    contactDriveWeight += wheel.DriveFraction;
                }
            }
            float coupledRpm = contactDriveWeight > 0f ? wheelRpmSum / contactDriveWeight *
                Mathf.Abs(controller.ActiveGearRatio) * controller.ActiveFinalDriveRatio : float.NaN;
            finite &= IsFinite(coupledRpm) && IsFinite(roadSpeed);
            maxCoupledRpm = Mathf.Max(maxCoupledRpm, coupledRpm);
            if (controller.ActiveGearRatio != 0f) maxTachoCouplingError = Mathf.Max(maxTachoCouplingError, Mathf.Abs(rpm - coupledRpm));
            if (cut && !previousCut)
            {
                cutEntries++;
                if (cycleOpen && cycleRecovered)
                    cycles.Add(new LimiterCycle { peakRpm = cyclePeak, troughRpm = cycleTrough,
                        coupledPeakRpm = coupledCyclePeak, coupledTroughRpm = coupledCycleTrough, seconds = Time.fixedTime - cycleStarted });
                // A probe can start halfway through a cut. Only a rising edge
                // with a preceding sample starts a complete measurable cycle.
                cycleOpen = hasPrevious; cycleRecovered = false; cycleStarted = Time.fixedTime;
                cyclePeak = Mathf.Max(previousRpm, rpm); cycleTrough = rpm;
                coupledCyclePeak = Mathf.Max(previousCoupledRpm, coupledRpm); coupledCycleTrough = coupledRpm;
            }
            if (!cut && previousCut) { recoveries++; cycleRecovered = true; }
            if (cycleOpen)
            {
                // Include the delayed physical/instrument peak after cut entry.
                // Track a trough only after the latest peak in the whole cycle.
                if (rpm > cyclePeak) { cyclePeak = cycleTrough = rpm; }
                else cycleTrough = Mathf.Min(cycleTrough, rpm);
                if (coupledRpm > coupledCyclePeak) { coupledCyclePeak = coupledCycleTrough = coupledRpm; }
                else coupledCycleTrough = Mathf.Min(coupledCycleTrough, coupledRpm);
            }
            if (hasPrevious)
            {
                float delta = rpm - previousRpm;
                maxRpmStep = Mathf.Max(maxRpmStep, Mathf.Abs(delta));
                if (cut && delta < 0f) cutRpmFall -= delta;
                if (!cut && delta > 0f) recoveryRpmRise += delta;
                float acceleration = (roadSpeed - previousRoadSpeed) / Time.fixedDeltaTime;
                float jerk = (acceleration - previousAcceleration) / Time.fixedDeltaTime;
                finite &= IsFinite(acceleration) && IsFinite(jerk);
                maxLongitudinalAcceleration = Mathf.Max(maxLongitudinalAcceleration, Mathf.Abs(acceleration));
                maxLongitudinalJerk = Mathf.Max(maxLongitudinalJerk, Mathf.Abs(jerk));
                previousAcceleration = acceleration;
            }
            if (cut)
            {
                cutSteps++;
                maxCutEngineTorque = Mathf.Max(maxCutEngineTorque, Mathf.Abs(controller.CurrentEngineTorqueNm));
                // The differential can apply equal/opposite dissipative wheel
                // torques during a cut. Their sum must contain no propulsion.
                maxCutNetWheelTorque = Mathf.Max(maxCutNetWheelTorque, Mathf.Abs(wheelSum));
                minCutEnvelope = Mathf.Min(minCutEnvelope, controller.LimiterCutAmount);
            }
            else if (controller.CurrentEngineTorqueNm > 1f) poweredRecoverySteps++;
            minRpm = Mathf.Min(minRpm, rpm); maxRpm = Mathf.Max(maxRpm, rpm);
            previousRpm = rpm; previousCoupledRpm = coupledRpm; previousRoadSpeed = roadSpeed;
            previousCut = cut; hasPrevious = true; steps++;
        }
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
    private sealed class Result
    {
        public float power, torque, zero100, hundred200, speed, maxTilt, slip, beta;
        public float windowMin, windowMax, windowSeconds;
        public int contacts, windowSamples;
        public bool converged;
    }
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private static string F(float value) => float.IsNaN(value) || float.IsInfinity(value) ? "NA" : value.ToString("F3", C);
    private IEnumerator Start()
    {
        audioOnly = SessionState.GetBool(NeonElitePowerComparison.AudioOnlyScope, false);
        SessionState.SetBool(NeonElitePowerComparison.AudioOnlyScope, false);
        var stack = new Stack<IEnumerator>(); stack.Push(Suite());
        while (stack.Count > 0 && !done)
        {
            object waiting = null; bool advanced = false; Exception failure = null;
            try
            {
                IEnumerator item = stack.Peek(); advanced = item.MoveNext();
                if (advanced) waiting = item.Current; else { (item as IDisposable)?.Dispose(); stack.Pop(); }
            }
            catch (Exception ex) { failure = ex; }
            if (failure != null) { Finish(false, failure.ToString()); yield break; }
            if (!advanced) continue;
            if (waiting is IEnumerator nested) { stack.Push(nested); continue; }
            yield return waiting;
        }
        if (!done) Finish(true, audioOnly ? "four stock-car FMOD output probes completed; no driving or human hearing certification" : "all four measured comparisons met declared checks");
    }
    private IEnumerator Suite()
    {
        yield return null; yield return null;
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preferences not isolated");
        car = FindFirstObjectByType<PrototypeCarController>(); Check(car != null, "controller missing");
        body = car.GetComponent<Rigidbody>(); tuning = car.GetComponent<VehicleTuning>();
        profile = car.GetComponent<NeonTuningProfile>(); selection = car.GetComponent<VillaVehicleSelection>();
        assist = car.GetComponent<VehicleAssistSystem>();
        nitro = car.GetComponent<VehicleNitro>(); streamer = FindFirstObjectByType<NeonBakedWorldStreamer>();
        Check(body != null && tuning != null && profile != null && selection != null && assist != null && nitro != null, "vehicle component missing");
        Check(car.enabled && !body.isKinematic && !NeonPauseMenu.IsPaused && !tuning.ShopOpen, "vehicle unavailable");
        var villa = car.GetComponent<VillaGarageTransition>(); var walker = car.GetComponent<GarageFirstPerson>();
        var lift = car.GetComponent<GarageWorkshopInteractions>();
        Check((villa == null || !villa.InVilla) && (walker == null || !walker.IsOnFoot) && (lift == null || !lift.LiftRaised), "protected garage interaction active");
        selectModel = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Members, null, new[] { typeof(string), typeof(bool) }, null);
        Type type = typeof(PrototypeCarController);
        manualField = type.GetField("manualTransmission", Members); gearField = type.GetField("displayGear", Members);
        reverseField = type.GetField("displayReverse", Members); shiftField = type.GetField("shiftTimeRemaining", Members);
        engineRpmField = type.GetField("engineRpm", Members);
        filteredWheelRpmField = type.GetField("filteredDrivenWheelRpm", Members);
        gearLimitMethod = type.GetMethod("GearLimitKmh", Members, null, new[] { typeof(int) }, null);
        Check(filteredWheelRpmField != null && gearLimitMethod != null, "early drivetrain telemetry unavailable");
        Check(selectModel != null && manualField != null && gearField != null && reverseField != null && shiftField != null && engineRpmField != null, "selection, gearbox or engine setup unavailable");
        Check(profile.Categories.Length > 30, "expected engine component categories 26–30 are missing");
        foreach (int i in EngineParts) Check(profile.MaxLevel(i) > 0, "engine part unavailable: " + i);
        Check(profile.MaxLevel(19) > 0, "transmission upgrade unavailable");
        oldStep = Time.fixedDeltaTime; oldScale = Time.timeScale; oldTarget = Application.targetFrameRate; oldVsync = QualitySettings.vSyncCount;
        settingsCaptured = true; Time.fixedDeltaTime = .01f; Time.timeScale = audioOnly ? 1f : 3f;
        Application.targetFrameRate = audioOnly ? 120 : 360; QualitySettings.vSyncCount = 0;
        CreatePad(); NeonInputBindings.BeginValidationInput();
        if (audioOnly) { yield return CheckLimiterAudio(); yield break; }
        Debug.Log("ELITE COMPARISON CONFIG: actual WheelColliders, isolated preferences, standing start, full throttle, no nitro, Sport/normal assists, 0.01s fixed step, flat road, up to 240 simulated seconds; Vmax is the arithmetic mean of an actual >=10s converged window with <=0.5km/h variation; min/max/sample count are reported");
        for (int i = 0; i < Vehicles.Length; i++)
        {
            currentVehicle = Vehicles[i];
            for (int j = 0; j < 2; j++)
            {
                elite = j == 1; yield return Setup(); yield return Measure();
                results[i, j] = new Result { power = car.SimulatedPeakPowerPS(false), torque = car.RegularPeakTorqueNm,
                    zero100 = t100 < 0f ? float.NaN : t100 - start,
                    hundred200 = t200 < 0f || t100 < 0f ? float.NaN : t200 - t100,
                    speed = converged ? finalSpeed : peakSpeed, maxTilt = maxTilt, slip = maxSlip, beta = maxBeta, contacts = minContacts, converged = converged,
                    windowMin = convergedWindowMin, windowMax = convergedWindowMax, windowSeconds = convergedWindowSeconds, windowSamples = convergedWindowSamples };
                Result r = results[i, j];
                Debug.Log("ELITE COMPARISON RESULT vehicle=" + currentVehicle + " build=" + (elite ? "elite" : "stock") +
                    " ps=" + F(r.power) + " peakNm=" + F(r.torque) + " 0to100_s=" + F(r.zero100) + " 100to200_s=" + F(r.hundred200) +
                    " vmax_observed_kmh=" + F(r.speed) + " peak_transient_kmh=" + F(peakSpeed) + " vmax_converged=" + r.converged +
                    " vmax_window_mean_kmh=" + F(r.converged ? r.speed : float.NaN) + " vmax_window_min_kmh=" + F(r.windowMin) +
                    " vmax_window_max_kmh=" + F(r.windowMax) + " vmax_window_range_kmh=" + F(r.windowMax - r.windowMin) + " vmax_window_samples=" + r.windowSamples + " vmax_window_s=" + F(r.windowSeconds) + " gear=" + car.GearLabel + " rpm=" + F(car.EngineRpm) +
                    " final_ratio=" + F(car.ActiveFinalDriveRatio) + " max_tilt_deg=" + F(r.maxTilt) + " max_beta_deg=" + F(r.beta) + " min_contacts=" + r.contacts + " max_driven_slip=" + F(r.slip) + " travel_m=" + F(body.position.z));
            }
        }
        yield return CheckF82Stages();
        yield return CheckParkedLossRestoration();
        yield return CheckNeutralLimiters();
        yield return CheckManualGearLimiters();
        bool over350 = false;
        for (int i = 0; i < Vehicles.Length; i++)
        {
            Result stock = results[i, 0], tuned = results[i, 1];
            Check(tuned.power >= 899.5f && tuned.power <= 1100.5f, Vehicles[i] + " elite power outside 900–1100 PS: " + F(tuned.power));
            Check(!float.IsNaN(stock.hundred200) && !float.IsNaN(tuned.hundred200) && tuned.hundred200 < stock.hundred200,
                Vehicles[i] + " 100–200 not improved or not reached");
            Check(!float.IsNaN(stock.zero100) && !float.IsNaN(tuned.zero100) && tuned.zero100 < stock.zero100,
                Vehicles[i] + " 0–100 not improved or not reached");
            Check(stock.converged && tuned.converged && tuned.speed > stock.speed, Vehicles[i] + " top speed not converged or not improved");
            Check(stock.maxTilt < 25f && tuned.maxTilt < 25f && stock.contacts >= 3 && tuned.contacts >= 3,
                Vehicles[i] + " stability/contact goal failed");
            over350 |= tuned.speed > 350f && tuned.converged;
        }
        Check(results[0, 0].power >= 421f && results[0, 0].power <= 441f, "F82 stock power is not approximately 431 PS");
        Check(over350, "no Elite build reached a converged >350 km/h");
        // Per-model ceilings supersede the former shared 400 km/h Elite target.
        // Use the measured converged Rigidbody speed, never an estimate or peak.
        for (int i = 0; i < Vehicles.Length; i++)
        {
            Result tuned = results[i, 1];
            float target = car.PreviewPowertrain(new PowertrainSetup(Vehicles[i], 4)).ElectronicLimitKmh;
            Check(tuned.converged && tuned.speed >= target && tuned.speed < target + 1f &&
                tuned.windowMax >= target && tuned.windowMin >= target - .5f && tuned.windowMax - tuned.windowMin <= .5f &&
                tuned.windowSeconds >= 10f && tuned.windowSamples > 1,
                Vehicles[i] + " per-model Elite speed goal failed: " + F(tuned.speed));
            Debug.Log("ELITE SPEED PASS vehicle=" + Vehicles[i] + " converged_mean_kmh=" + F(tuned.speed) +
                " window_min_kmh=" + F(tuned.windowMin) + " window_max_kmh=" + F(tuned.windowMax) + " window_s=" + F(tuned.windowSeconds));
        }
    }
    private IEnumerator Setup()
    {
        active = false; limiterSamples = null; neutralLimiterProbe = manualLimiterProbe = false; speedLimiterProbeStarted = false;
        NeonInputBindings.SetValidationKeys();
        // Reset only between cases, never inject velocity or position in a run.
        // Let the engine and actual wheel colliders spin down under the normal
        // brake input before changing the parked vehicle or its powertrain.
        car.EngineRunning = false; car.ClearDriverInput();
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, PadY + .8f, 0f); body.rotation = Quaternion.identity; Physics.SyncTransforms();
        car.ResetDrivetrainForVehicleSelection();
        assist.SetMode(VehicleAssistSystem.DriveMode.Off); assist.SetMode(VehicleAssistSystem.DriveMode.Normal);
        assist.ResetTractionState();
        manualField.SetValue(car, true); gearField.SetValue(car, 1); reverseField.SetValue(car, false); shiftField.SetValue(car, 0f);
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveReverse));
        float resetStart = Time.fixedTime;
        while (Time.fixedTime - resetStart < 1.5f || (float)engineRpmField.GetValue(car) > 10f || MaxWheelRpm() > 5f)
        {
            Check(Time.fixedTime - resetStart < 9f, "engine or wheels failed to spin down");
            Check(!(streamer != null && streamer.isActiveAndEnabled && streamer.SafetyHeld), "streamer held vehicle during reset");
            yield return new WaitForFixedUpdate();
        }
        NeonInputBindings.SetValidationKeys();
        yield return null; yield return new WaitForFixedUpdate();
        Check(PadContacts() == 4 && car.SpeedKmh < .5f && body.angularVelocity.magnitude < .15f, "vehicle failed to settle on road");
        car.ClearDriverInput(); car.ResetDrivetrainForVehicleSelection();
        Check((bool)selectModel.Invoke(selection, new object[] { currentVehicle, false }), "model selection failed: " + currentVehicle);
        yield return null; yield return null;
        foreach (VehicleTuning.Upgrade item in Enum.GetValues(typeof(VehicleTuning.Upgrade))) tuning.SetUpgradeLevel(item, 0);
        tuning.SetGearCount(currentVehicle == "c63_coupe" ? 9 : currentVehicle == "bmw_m4_g82" ? 8 : 6);
        profile.BeginPreview();
        foreach (int i in EngineParts) Check(profile.Available(i), "engine part not available for " + currentVehicle + ": " + i);
        foreach (int i in EngineParts) profile.SetPreviewLevel(i, elite ? profile.MaxLevel(i) : 0);
        profile.SetPreviewLevel(19, elite ? profile.MaxLevel(19) : 0);
        foreach (int i in EngineParts) Check(profile.GetLevel(i) == (elite ? profile.MaxLevel(i) : 0), "part selection rejected: " + i);
        Check(profile.GetLevel(19) == (elite ? profile.MaxLevel(19) : 0), "transmission selection rejected");
        Check(selection.ActiveVehicleId == currentVehicle && profile.VehicleId == currentVehicle, "profile selection mismatch");
        yield return WaitForInstalledSetup();
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport);
        car.absEnabled = true; car.ClearDriverInput();
        manualField.SetValue(car, false); gearField.SetValue(car, 1); reverseField.SetValue(car, false); shiftField.SetValue(car, 0f);
        car.EngineRunning = true;
        yield return new WaitForSeconds(.5f);
        Check(PadContacts() == 4 && car.SpeedKmh < .5f && MaxWheelRpm() < 5f && car.EngineRpm >= 750f && car.EngineRpm < 1050f,
            "not in a repeatable stationary idle before launch");
        CheckAppliedLosses(elite, currentVehicle + (elite ? " Elite launch setup" : " stock launch setup"));
        car.ClearDriverInput(); start = -1f; commandAt = Time.fixedTime; previousTime = commandAt; previousSpeed = car.SpeedKmh; t100 = t200 = -1f;
        peakSpeed = finalSpeed = 0f; maxTilt = maxSlip = maxBeta = 0f; minContacts = 4; plateauStart = commandAt;
        plateauMin = float.PositiveInfinity; plateauMax = float.NegativeInfinity; converged = false;
        plateauSpeedSum = 0d; plateauSamples = convergedWindowSamples = 0;
        convergedWindowMin = convergedWindowMax = convergedWindowSeconds = float.NaN;
        driveCutSeconds = earlyCutSeconds = earlyCutBeforeGuardSeconds = earlyCutAfterGuardSeconds = 0f;
        earlyGearChanges = 0; hasEarlySample = false;
        limiterSamples = elite ? new LimiterSamples() : null;
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward)); active = true;
    }
    private IEnumerator WaitForInstalledSetup()
    {
        for (int step = 0; step < 200 && car.PowertrainChangePending; step++) yield return new WaitForFixedUpdate();
        Check(!car.PowertrainChangePending, "powertrain request did not reach a safe fixed step");
        PowertrainSetup? applied = car.AppliedPowertrainSetup;
        Check(profile.CurrentPowertrainMigrated
                ? applied.HasValue && applied.Value.Equals(profile.BuildPowertrainSetup(false))
                : !applied.HasValue,
            "applied engine setup does not match selected preview");
    }
    private float MaxWheelRpm()
    {
        float value = 0f;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null) value = Mathf.Max(value, Mathf.Abs(wheel.collider.rpm));
        return value;
    }
    private IEnumerator Measure()
    {
        while (active)
        {
            yield return new WaitForFixedUpdate();
            float now = Time.fixedTime, speed = car.SpeedKmh;
            Check(!float.IsNaN(speed) && !float.IsInfinity(speed), "non-finite speed");
            Check(car.enabled && !body.isKinematic && !NeonPauseMenu.IsPaused && !tuning.ShopOpen && car.EngineRunning,
                "vehicle control was interrupted during measurement");
            Check(!(streamer != null && streamer.isActiveAndEnabled && streamer.SafetyHeld), "streamer held vehicle during measurement");
            Check(!nitro.IsBoosting && !car.BrakeInput && !car.HandbrakeInput, "nitro or brake was active during measurement");
            Check(Mathf.Abs(Time.fixedDeltaTime - .01f) < .000001f && Mathf.Abs(Time.timeScale - 3f) < .000001f,
                "measurement timing changed");
            if (start < 0f)
            {
                Check(now - commandAt < 2f, "gas input was not accepted");
                if (car.ThrottleInput < .95f) continue;
                start = now; previousTime = now; previousSpeed = speed; plateauStart = now;
            }
            if (now - start > .5f) Check(car.ThrottleInput >= .95f, "full throttle not maintained");
            if (t100 < 0f && speed >= 100f) t100 = Mathf.Lerp(previousTime, now, Mathf.InverseLerp(previousSpeed, speed, 100f));
            if (t200 < 0f && speed >= 200f) t200 = Mathf.Lerp(previousTime, now, Mathf.InverseLerp(previousSpeed, speed, 200f));
            previousTime = now; previousSpeed = finalSpeed = speed; peakSpeed = Mathf.Max(peakSpeed, speed);
            maxTilt = Mathf.Max(maxTilt, Vector3.Angle(car.transform.up, Vector3.up)); minContacts = Mathf.Min(minContacts, PadContacts());
            Vector3 horizontal = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            float longitudinal = Vector3.Dot(horizontal, car.transform.forward);
            float lateral = Vector3.Dot(horizontal, car.transform.right);
            float beta = Mathf.Abs(Mathf.Atan2(lateral, longitudinal) * Mathf.Rad2Deg);
            if (speed >= 30f) maxBeta = Mathf.Max(maxBeta, beta);
            foreach (var wheel in car.wheels)
                if (wheel != null && wheel.driven && wheel.collider != null && wheel.collider.GetGroundHit(out WheelHit hit))
                    maxSlip = Mathf.Max(maxSlip, Mathf.Abs(hit.forwardSlip));
            Check(body.position.z < 28500f && body.position.y > PadY - 2f && Mathf.Abs(body.position.x) < 950f, "vehicle left the flat test road");
            plateauMin = Mathf.Min(plateauMin, speed); plateauMax = Mathf.Max(plateauMax, speed);
            plateauSpeedSum += speed; plateauSamples++;
            if (now - plateauStart >= 10f)
            {
                if (now - start > 30f && speed >= 200f && plateauMax - plateauMin <= .5f && longitudinal > 0f && beta < 5f)
                {
                    // A pulsed limiter has no privileged last cycle phase.
                    // Preserve the actual measured window, not its final sample.
                    finalSpeed = (float)(plateauSpeedSum / plateauSamples);
                    convergedWindowMin = plateauMin; convergedWindowMax = plateauMax;
                    convergedWindowSeconds = now - plateauStart; convergedWindowSamples = plateauSamples;
                    converged = true; active = false;
                }
                plateauStart = now; plateauMin = plateauMax = speed;
                plateauSpeedSum = speed; plateauSamples = 1;
            }
            if (now - start >= 240f) active = false;
        }
        NeonInputBindings.SetValidationKeys();
        Debug.Log("ELITE LAUNCH TELEMETRY vehicle=" + currentVehicle + " build=" + (elite ? "elite" : "stock") +
            " early_gear_changes=" + earlyGearChanges + " under100_cut_s=" + F(earlyCutSeconds) +
            " under100_cut_before_65pct_guard_s=" + F(earlyCutBeforeGuardSeconds) +
            " under100_cut_after_65pct_guard_s=" + F(earlyCutAfterGuardSeconds) + " total_drive_cut_s=" + F(driveCutSeconds));
        if (elite)
        {
            Check(speedLimiterProbeStarted, currentVehicle + " never entered the speed limiter");
            CheckLimiterSamples("speed", limiterSamples);
            Check(limiterSamples.poweredRecoverySteps >= 3, currentVehicle + " speed limiter never restored propulsion");
            LogLimiterSamples("SPEED", limiterSamples);
        }
        limiterSamples = null;
    }
    private void FixedUpdate()
    {
        if (car == null) return;
        if (active)
        {
            if (car.IsIgnitionCutActive) driveCutSeconds += Time.fixedDeltaTime;
            RecordEarlyDrivelineTelemetry();
        }
        if (limiterSamples == null) return;
        if (!neutralLimiterProbe && !manualLimiterProbe)
        {
            if (!active || !elite) return;
            if (!speedLimiterProbeStarted && !car.IsSpeedLimiterActive) return;
            speedLimiterProbeStarted = true;
        }
        limiterSamples.Record(car, body);
    }
    private void RecordEarlyDrivelineTelemetry()
    {
        float roadSpeed = Mathf.Abs(Vector3.Dot(body.linearVelocity, car.transform.forward)) * 3.6f;
        if (roadSpeed >= 100f || car.ThrottleInput < .95f) return;
        int gear = (int)gearField.GetValue(car);
        float guard = .65f * (float)gearLimitMethod.Invoke(car, new object[] { Mathf.Max(1, gear) });
        var sample = new EarlyDrivelineSample {
            gear = gear, time = Time.fixedTime - commandAt, roadSpeed = roadSpeed, rpm = car.EngineRpm,
            filteredCoupledRpm = (float)filteredWheelRpmField.GetValue(car) * car.ActiveGearRatio * car.ActiveFinalDriveRatio,
            roadGuard = guard, guardPassed = roadSpeed >= guard, cut = car.IsIgnitionCutActive
        };
        if (sample.cut)
        {
            earlyCutSeconds += Time.fixedDeltaTime;
            if (sample.guardPassed) earlyCutAfterGuardSeconds += Time.fixedDeltaTime;
            else earlyCutBeforeGuardSeconds += Time.fixedDeltaTime;
        }
        if (hasEarlySample && sample.gear != previousEarlySample.gear)
        {
            earlyGearChanges++;
            Debug.Log("ELITE LAUNCH SHIFT vehicle=" + currentVehicle + " build=" + (elite ? "elite" : "stock") +
                " from=" + previousEarlySample.gear + " to=" + sample.gear + " t_s=" + F(sample.time) +
                " before_road_kmh=" + F(previousEarlySample.roadSpeed) + " after_road_kmh=" + F(sample.roadSpeed) +
                " before_engine_rpm=" + F(previousEarlySample.rpm) + " after_engine_rpm=" + F(sample.rpm) +
                " before_filtered_coupled_rpm=" + F(previousEarlySample.filteredCoupledRpm) + " after_filtered_coupled_rpm=" + F(sample.filteredCoupledRpm) +
                " before_65pct_guard_kmh=" + F(previousEarlySample.roadGuard) + " before_guard_passed=" + previousEarlySample.guardPassed +
                " prior_gear_guard_passed_at_shift=" + (sample.roadSpeed >= previousEarlySample.roadGuard) +
                " after_65pct_guard_kmh=" + F(sample.roadGuard) + " after_guard_passed=" + sample.guardPassed +
                " before_cut=" + previousEarlySample.cut + " after_cut=" + sample.cut + " under100_cut_s=" + F(earlyCutSeconds));
        }
        else if (hasEarlySample && !previousEarlySample.guardPassed && sample.guardPassed)
        {
            Debug.Log("ELITE LAUNCH GUARD vehicle=" + currentVehicle + " build=" + (elite ? "elite" : "stock") +
                " gear=" + sample.gear + " t_s=" + F(sample.time) + " road_kmh=" + F(sample.roadSpeed) +
                " guard_65pct_kmh=" + F(sample.roadGuard) + " engine_rpm=" + F(sample.rpm) +
                " filtered_coupled_rpm=" + F(sample.filteredCoupledRpm) + " cut=" + sample.cut + " under100_cut_s=" + F(earlyCutSeconds));
        }
        previousEarlySample = sample; hasEarlySample = true;
    }
    private void CheckLimiterSamples(string context, LimiterSamples sample)
    {
        Check(sample != null && sample.finite && sample.steps > 0, currentVehicle + " " + context + " limiter data missing/non-finite");
        Check(sample.cutEntries >= 3 && sample.recoveries >= 3,
            currentVehicle + " " + context + " limiter did not repeatedly cut/recover: " + sample.cutEntries + "/" + sample.recoveries);
        Check(sample.maxCutEngineTorque <= .001f && sample.maxCutNetWheelTorque <= .05f,
            currentVehicle + " " + context + " ignition cut left propulsion: engineNm=" + F(sample.maxCutEngineTorque) + " netWheelNm=" + F(sample.maxCutNetWheelTorque));
        Check(sample.minCutEnvelope >= .999f && sample.minCutEnvelope <= 1.001f,
            currentVehicle + " " + context + " audio envelope did not follow the real ignition cut");
    }
    private void LogLimiterSamples(string context, LimiterSamples sample)
    {
        Debug.Log("ELITE LIMITER " + context + " RESULT vehicle=" + currentVehicle +
            " build=" + (elite ? "elite" : "stock") + " steps=" + sample.steps +
            " cut_entries=" + sample.cutEntries + " recoveries=" + sample.recoveries + " cut_steps=" + sample.cutSteps +
            " powered_recovery_steps=" + sample.poweredRecoverySteps + " max_cut_engine_Nm=" + F(sample.maxCutEngineTorque) +
            " max_cut_net_wheel_Nm=" + F(sample.maxCutNetWheelTorque) + " max_wheel_propulsion_Nm=" + F(sample.maxWheelPropulsionTorque) + " min_cut_envelope=" + F(sample.minCutEnvelope) +
            " rpm_min=" + F(sample.minRpm) + " rpm_max=" + F(sample.maxRpm) + " rpm_step_max=" + F(sample.maxRpmStep) +
            " cut_rpm_fall=" + F(sample.cutRpmFall) + " recovery_rpm_rise=" + F(sample.recoveryRpmRise) +
            " complete_cycles=" + sample.cycles.Count + " max_coupled_rpm=" + F(sample.maxCoupledRpm) +
            " max_tacho_coupling_error_rpm=" + F(sample.maxTachoCouplingError) +
            " max_longitudinal_accel_mps2=" + F(sample.maxLongitudinalAcceleration) + " max_longitudinal_jerk_mps3=" + F(sample.maxLongitudinalJerk));
        float minIntegratedDrop = float.PositiveInfinity, maxIntegratedDrop = float.NegativeInfinity;
        foreach (float drop in sample.integratedCycleDrops) { minIntegratedDrop = Mathf.Min(minIntegratedDrop, drop); maxIntegratedDrop = Mathf.Max(maxIntegratedDrop, drop); }
        Debug.Log("ELITE LIMITER " + context + " INTEGRATED_CYCLES vehicle=" + currentVehicle +
            " observed_complete=" + sample.integratedCycleDrops.Count + " missed=" + sample.missedIntegratedCycles +
            " actual_drop_min_rpm=" + F(minIntegratedDrop) + " actual_drop_max_rpm=" + F(maxIntegratedDrop));
        float minDrop = float.PositiveInfinity, maxDrop = float.NegativeInfinity;
        foreach (LimiterCycle cycle in sample.cycles) { minDrop = Mathf.Min(minDrop, cycle.RpmDrop); maxDrop = Mathf.Max(maxDrop, cycle.RpmDrop); }
        Debug.Log("ELITE LIMITER " + context + " CYCLES vehicle=" + currentVehicle + " complete=" + sample.cycles.Count +
            " rpm_drop_min=" + F(minDrop) + " rpm_drop_max=" + F(maxDrop) + " detailed_cycles=" + Mathf.Min(6, sample.cycles.Count));
        for (int i = 0; i < Mathf.Min(6, sample.cycles.Count); i++)
        {
            LimiterCycle cycle = sample.cycles[i];
            Debug.Log("ELITE LIMITER " + context + " CYCLE vehicle=" + currentVehicle + " index=" + (i + 1) +
                " peak_rpm=" + F(cycle.peakRpm) + " trough_rpm=" + F(cycle.troughRpm) + " rpm_drop=" + F(cycle.RpmDrop) +
                " coupled_peak_rpm=" + F(cycle.coupledPeakRpm) + " coupled_trough_rpm=" + F(cycle.coupledTroughRpm) +
                " coupled_drop_rpm=" + F(cycle.CoupledRpmDrop) + " duration_s=" + F(cycle.seconds));
        }
    }
    private void CheckNeutralParked(string context)
    {
        Check(car.ManualTransmission && car.GearLabel == "N" && car.ActiveGearRatio == 0f,
            currentVehicle + " " + context + " was not in disconnected neutral");
        Check(car.SpeedKmh < .5f && MaxWheelRpm() < 5f && PadContacts() == 4,
            currentVehicle + " " + context + " moved the parked car");
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null)
                // A neutral axle can still equalize residual wheel rotation.
                Check(Mathf.Abs(wheel.collider.motorTorque - wheel.DifferentialTransferNm) <= .001f,
                    currentVehicle + " " + context + " applied propulsion torque in neutral");
        Check(Mathf.Abs(car.CurrentEngineTorqueNm) <= .001f && !nitro.IsBoosting,
            currentVehicle + " " + context + " produced transmitted torque or nitro");
    }
    private IEnumerator CheckNeutralLimiters()
    {
        Debug.Log("ELITE LIMITER NEUTRAL CONFIG: stock vehicles, actual controller RPM, 8s after natural spin-up, no driven-wheel torque or body/RPM injection");
        foreach (string id in Vehicles)
        {
            currentVehicle = id; elite = false;
            yield return Setup();
            // Setup only schedules input; the coroutine continues in the same
            // frame and disconnects neutral before the next physics boundary.
            active = false; limiterSamples = null; NeonInputBindings.SetValidationKeys(); car.ClearDriverInput();
            manualField.SetValue(car, true); gearField.SetValue(car, 0);
            reverseField.SetValue(car, false); shiftField.SetValue(car, 0f);
            NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
            float spinUpStart = Time.fixedTime;
            while (!car.IsIgnitionCutActive)
            {
                yield return new WaitForFixedUpdate(); CheckNeutralParked("neutral spin-up");
                Check(Time.fixedTime - spinUpStart < 5f, currentVehicle + " neutral did not reach a real ignition cut");
            }
            Check(car.IsRevLimiterActive && !car.IsSpeedLimiterActive, currentVehicle + " neutral cut has the wrong limiter source");
            var measured = new LimiterSamples(); limiterSamples = measured; neutralLimiterProbe = true;
            float measuredAt = Time.fixedTime;
            while (Time.fixedTime - measuredAt < 8f)
            {
                yield return new WaitForFixedUpdate(); CheckNeutralParked("neutral limiter");
                Check(car.EngineRunning && car.ThrottleInput >= .95f, currentVehicle + " neutral full throttle interrupted");
            }
            limiterSamples = null; neutralLimiterProbe = false;
            LogLimiterSamples("NEUTRAL", measured);
            CheckLimiterSamples("neutral", measured);
            Check(measured.integratedCycleDrops.Count >= 3 && measured.missedIntegratedCycles == 0,
                currentVehicle + " neutral did not observe three complete physical cycles or skipped an integrated cycle");
            for (int i = 0; i < measured.integratedCycleDrops.Count; i++)
            {
                // These extrema come from real angular integration substeps.
                // FixedUpdate extrema above remain separate sampled telemetry;
                // aliased peaks must not be invented or used to loosen the goal.
                float drop = measured.integratedCycleDrops[i];
                Check(drop >= 300f && drop <= 500f,
                    currentVehicle + " physical neutral cycle " + (i + 1) + " drop outside 300–500 RPM: " + F(drop));
            }
            Check(measured.minRpm >= car.MaxEngineRpm - 600f && measured.maxRpm <= car.MaxEngineRpm + 100f && measured.maxRpmStep <= 250f,
                currentVehicle + " neutral limiter RPM bounds/jump implausible: maxStep=" + F(measured.maxRpmStep));
            Check(measured.cutRpmFall > 25f && measured.recoveryRpmRise > 25f,
                currentVehicle + " neutral RPM does not fall on cuts and recover between them");
            Check(measured.maxWheelPropulsionTorque <= .001f, currentVehicle + " neutral limiter drove a wheel");

            // Capture in a real cut, then release the throttle through normal
            // input so both cut and its short audio tail must stop naturally.
            float captureAt = Time.fixedTime;
            while (!car.IsIgnitionCutActive)
            {
                yield return new WaitForFixedUpdate(); CheckNeutralParked("snapshot capture");
                Check(Time.fixedTime - captureAt < 1f, currentVehicle + " no subsequent cut for snapshot capture");
            }
            var captured = car.CaptureDrivetrainState();
            bool capturedRev = car.IsRevLimiterActive, capturedSpeed = car.IsSpeedLimiterActive;
            bool capturedActive = car.IsLimiterActive, capturedCut = car.IsIgnitionCutActive;
            float capturedEnvelope = car.LimiterCutAmount, capturedRpm = car.EngineRpm;
            car.enabled = false;
            try
            {
                Check(!car.IsIgnitionCutActive && !car.IsRevLimiterActive && !car.IsSpeedLimiterActive &&
                    !car.IsLimiterActive && car.LimiterCutAmount <= .001f,
                    currentVehicle + " disabling the controller retained a limiter/audio state");
            }
            finally { car.enabled = true; }
            car.RestoreDrivetrainState(captured);
            Check(car.IsRevLimiterActive == capturedRev && car.IsSpeedLimiterActive == capturedSpeed &&
                car.IsLimiterActive == capturedActive && car.IsIgnitionCutActive == capturedCut &&
                Mathf.Abs(car.LimiterCutAmount - capturedEnvelope) < .000001f && Mathf.Abs(car.EngineRpm - capturedRpm) < .001f,
                currentVehicle + " disable/re-enable snapshot did not restore the limiter state");
            NeonInputBindings.SetValidationKeys(); float releaseAt = Time.fixedTime;
            while (Time.fixedTime - releaseAt < .35f) { yield return new WaitForFixedUpdate(); CheckNeutralParked("throttle release"); }
            Check(car.ThrottleInput < .01f && !car.IsIgnitionCutActive && !car.IsLimiterActive && car.LimiterCutAmount <= .001f,
                currentVehicle + " throttle release did not stop ignition cut/audio tail");
            car.RestoreDrivetrainState(captured);
            Check(car.IsRevLimiterActive == capturedRev && car.IsSpeedLimiterActive == capturedSpeed &&
                car.IsLimiterActive == capturedActive && car.IsIgnitionCutActive == capturedCut &&
                Mathf.Abs(car.LimiterCutAmount - capturedEnvelope) < .000001f && Mathf.Abs(car.EngineRpm - capturedRpm) < .001f,
                currentVehicle + " drivetrain snapshot did not restore the limiter state");
            NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
            // Allow the queued drivetrain restore to cross its fixed boundary,
            // then switch off during another real cut with throttle still held.
            yield return null; yield return new WaitForFixedUpdate();
            float offReadyAt = Time.fixedTime;
            while (!car.IsIgnitionCutActive)
            {
                yield return new WaitForFixedUpdate(); CheckNeutralParked("engine-off setup");
                Check(Time.fixedTime - offReadyAt < 5f, currentVehicle + " no real cut for engine-off check");
            }
            car.EngineRunning = false; float offAt = Time.fixedTime;
            while (Time.fixedTime - offAt < .15f) { yield return new WaitForFixedUpdate(); CheckNeutralParked("engine off"); }
            Check(!car.IsIgnitionCutActive && !car.IsLimiterActive && car.LimiterCutAmount <= .001f,
                currentVehicle + " engine-off did not stop ignition cut/audio tail");
            NeonInputBindings.SetValidationKeys(); car.ClearDriverInput();
            Debug.Log("ELITE LIMITER NEUTRAL PASS vehicle=" + currentVehicle + " throttle_release=True engine_off=True snapshot_restore=True disable_enable=True");
            // The next Setup waits for actual engine/wheel spin-down before
            // selecting another vehicle; never carry the limiter state forward.
        }
    }
    private IEnumerator CheckManualGearLimiters()
    {
        Debug.Log("ELITE LIMITER MANUAL CONFIG: Elite cars, manual gears 1/3/5, actual input shifts, 60s maximum per launch, no velocity/RPM injection; coupled RPM amplitude follows the actual wheels");
        foreach (string id in Vehicles)
        foreach (int targetGear in new[] { 1, 3, 5 })
        {
            currentVehicle = id; elite = true;
            yield return Setup();
            active = false; limiterSamples = null;
            // Select manual first gear while parked. Every subsequent gear
            // change uses the existing input backend and real shift timing.
            manualField.SetValue(car, true);
            float launchedAt = Time.fixedTime;
            LimiterSamples measured = null;
            while (Time.fixedTime - launchedAt < 60f && (measured == null || measured.cycles.Count < 3 || measured.steps < 800))
            {
                yield return new WaitForFixedUpdate();
                Check(car.enabled && car.EngineRunning && car.ManualTransmission && !body.isKinematic &&
                    !NeonPauseMenu.IsPaused && !tuning.ShopOpen && !nitro.IsBoosting && !car.BrakeInput && !car.HandbrakeInput,
                    currentVehicle + " manual limiter control interrupted");
                Check(!(streamer != null && streamer.isActiveAndEnabled && streamer.SafetyHeld), "streamer held manual limiter run");
                Check(body.position.z < 28500f && body.position.y > PadY - 2f && Mathf.Abs(body.position.x) < 950f &&
                    PadContacts() >= 3 && Vector3.Angle(car.transform.up, Vector3.up) < 25f, currentVehicle + " manual limiter lost stable road contact");
                int gear = (int)gearField.GetValue(car);
                Check(gear >= 1 && gear <= targetGear, currentVehicle + " manual gear changed unexpectedly");
                float gearLimit = (float)gearLimitMethod.Invoke(car, new object[] { gear });
                float filteredRpm = (float)filteredWheelRpmField.GetValue(car) * car.ActiveGearRatio * car.ActiveFinalDriveRatio;
                if (gear < targetGear && (float)shiftField.GetValue(car) <= 0f && car.SpeedKmh >= .65f * gearLimit && filteredRpm >= car.MaxEngineRpm * .90f)
                {
                    NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward),
                        NeonInputBindings.Key(NeonInputBindings.Action.ShiftUp));
                    // Keep the Down edge through a rendered Update and release
                    // it on the following frame before requesting another shift.
                    yield return null; yield return null;
                    NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
                    yield return null;
                    continue;
                }
                if (gear == targetGear && (float)shiftField.GetValue(car) <= 0f && car.SpeedKmh >= .65f * gearLimit)
                {
                    Check(!car.IsSpeedLimiterActive, currentVehicle + " manual RPM case reached the speed limiter first");
                    if (measured == null && car.IsRevLimiterActive && car.IsIgnitionCutActive)
                    { measured = new LimiterSamples(); limiterSamples = measured; manualLimiterProbe = true; }
                }
                if (measured != null) Check(gear == targetGear && car.ThrottleInput >= .95f, "manual limiter gear/throttle changed during sampling");
            }
            limiterSamples = null; manualLimiterProbe = false; NeonInputBindings.SetValidationKeys();
            Check(measured != null, currentVehicle + " manual gear " + targetGear + " did not reach a real RPM cut within 60s");
            LogLimiterSamples("MANUAL_G" + targetGear, measured);
            CheckLimiterSamples("manual gear " + targetGear, measured);
            Check(measured.integratedCycleDrops.Count >= 3 && measured.missedIntegratedCycles == 0,
                currentVehicle + " manual limiter has no complete actual crank cycles");
            foreach (float actualDrop in measured.integratedCycleDrops)
                Check(actualDrop >= 300f && actualDrop <= 500f,
                    currentVehicle + " manual hard cut did not deliver 300–500 RPM on the actual indicated crank state: " + F(actualDrop));
            Check(measured.maxRpm >= car.MaxEngineRpm - 100f,
                currentVehicle + " manual hard cuts started below actual indicated redline");
            Check(measured.cycles.Count >= 3 && measured.poweredRecoverySteps >= 3 && measured.maxCoupledRpm >= car.MaxEngineRpm * .97f,
                currentVehicle + " manual gear " + targetGear + " lacks complete mechanical cut/recovery cycles");
            bool wheelRotationFell = false;
            foreach (LimiterCycle cycle in measured.cycles)
            {
                Check(cycle.seconds > 0f, currentVehicle + " manual cycle has no elapsed time");
                wheelRotationFell |= cycle.CoupledRpmDrop > .5f;
            }
            // The indicated crank estimate has causal measurement lag. Raw
            // wheel peaks can fall in the adjacent crank-control phase, so do
            // not require every raw wheel drop inside the same phase boundary.
            Check(wheelRotationFell, currentVehicle + " manual run never reduced actual wheel RPM");
            Debug.Log("ELITE LIMITER MANUAL PASS vehicle=" + currentVehicle + " gear=" + targetGear + " complete_cycles=" + measured.cycles.Count +
                " elapsed_s=" + F(Time.fixedTime - launchedAt) + " finite_acceleration=True forced_rpm_amplitude=False");
        }
    }
    private IEnumerator CheckF82Stages()
    {
        currentVehicle = "bmw_m4_f82"; elite = false;
        yield return Setup();
        // Setup schedules the launch input, but this is a stationary curve test.
        active = false; NeonInputBindings.SetValidationKeys(); car.ClearDriverInput();
        float[] expected = { 0f, 550f, 700f, 850f, 1000f };
        for (int level = 1; level <= 4; level++)
        {
            foreach (int i in EngineParts) profile.SetPreviewLevel(i, level);
            profile.SetPreviewLevel(19, level);
            foreach (int i in EngineParts) Check(profile.GetLevel(i) == level, "F82 stage part rejected: " + i);
            Check(profile.GetLevel(19) == level, "F82 stage transmission rejected");
            yield return WaitForInstalledSetup();
            Check(car.SpeedKmh < .5f && !car.PowertrainChangePending, "F82 stage measurement was not parked");
            CheckAppliedLosses(level == 4, "F82 engine/gearbox stage " + level);
            float power = car.SimulatedPeakPowerPS(false);
            Debug.Log("ELITE COMPARISON F82 STAGE level=" + level + " simulated_ps=" + F(power) + " target_ps=" + F(expected[level]));
            Check(Mathf.Abs(power - expected[level]) <= 40.5f, "F82 stage " + level + " differs from target: " + F(power));
        }
    }
    private void CheckNativeWheelDamping(float expected, string context)
    {
        int count = 0;
        foreach (var wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            float actual = wheel.collider.wheelDampingRate;
            Check(!float.IsNaN(actual) && !float.IsInfinity(actual) && Mathf.Abs(actual - expected) < .000001f,
                context + " native wheel damping expected " + F(expected) + ", got " + F(actual));
            count++;
        }
        Check(count == 4, context + " did not check all four WheelColliders");
    }
    private void CheckAppliedLosses(bool expectedElite, string context)
    {
        float efficiency = expectedElite ? .92f : .82f;
        Check(!car.PowertrainChangePending && car.AppliedPowertrain.UsesEliteTransmission == expectedElite,
            context + " wrong applied gearbox tier");
        Check(Mathf.Abs(car.DrivetrainEfficiency - efficiency) < .000001f &&
            Mathf.Abs(car.AppliedPowertrain.DrivetrainEfficiency - car.DrivetrainEfficiency) < .000001f,
            context + " actual and published drivetrain efficiency differ");
        CheckNativeWheelDamping(expectedElite ? .025f : .05f, context);
        Check(Mathf.Abs(car.RegularTyreGripMultiplier - 1f) < .000001f, context + " stock tyre grip changed");
        if (selection.ActiveVehicleId == "bmw_m4_f82")
            Check(car.RegularPeakTorqueNm <= 1000.001f, context + " exceeded the F82 regular torque ceiling");
        Debug.Log("ELITE COMPARISON LOSSES context=" + context + " elite=" + expectedElite +
            " efficiency=" + F(car.DrivetrainEfficiency) + " native_wheel_damping=" + F(expectedElite ? .025f : .05f));
    }
    private IEnumerator CheckParkedLossRestoration()
    {
        Check(!active && currentVehicle == "bmw_m4_f82" && car.SpeedKmh < .5f && MaxWheelRpm() < 5f,
            "loss restoration checks require a parked F82");
        NeonInputBindings.SetValidationKeys(); car.ClearDriverInput();
        CheckAppliedLosses(true, "before preview cancellation");
        profile.Cancel();
        yield return WaitForInstalledSetup();
        yield return new WaitForFixedUpdate();
        CheckAppliedLosses(false, "cancel restores saved stock losses");
        var stockState = car.CaptureDrivetrainState();
        PowertrainSetup? stockSetup = car.AppliedPowertrainSetup;

        profile.BeginPreview();
        foreach (int i in EngineParts) profile.SetPreviewLevel(i, 4);
        profile.SetPreviewLevel(19, 4);
        yield return WaitForInstalledSetup();
        yield return new WaitForFixedUpdate();
        CheckAppliedLosses(true, "repeated Elite preview");
        var eliteState = car.CaptureDrivetrainState();
        PowertrainSetup? eliteSetup = car.AppliedPowertrainSetup;
        Check(eliteSetup.HasValue, "Elite snapshot did not capture its component setup");

        // Borrowed-car restoration is queued at the next fixed boundary. The
        // workshop preview intentionally stays untouched during these snapshots.
        car.RestoreDrivetrainState(stockState);
        yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
        Check(Nullable.Equals(car.AppliedPowertrainSetup, stockSetup), "stock snapshot powertrain not restored");
        CheckAppliedLosses(false, "stock drivetrain snapshot restore");
        car.RestoreDrivetrainState(eliteState);
        yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
        Check(Nullable.Equals(car.AppliedPowertrainSetup, eliteSetup), "Elite snapshot powertrain not restored");
        CheckAppliedLosses(true, "Elite drivetrain snapshot restore");

        for (int cycle = 0; cycle < 2; cycle++)
        {
            car.enabled = false;
            try { CheckNativeWheelDamping(.25f, "disabled controller restores authored wheel damping"); }
            finally { car.enabled = true; }
            yield return new WaitForFixedUpdate();
            CheckAppliedLosses(true, "controller re-enable cycle " + cycle);
            for (int step = 0; step < 3; step++) yield return new WaitForFixedUpdate();
            CheckAppliedLosses(true, "Elite damping does not compound cycle " + cycle);
        }
        profile.Cancel();
        yield return WaitForInstalledSetup(); yield return new WaitForFixedUpdate();
        CheckAppliedLosses(false, "final cancellation restores saved stock losses");
        Check(car.SpeedKmh < .5f && MaxWheelRpm() < 5f, "loss restoration checks moved the parked car");
        Debug.Log("ELITE 400 LOSS RESTORATION PASS: preview/cancel, stock/Elite snapshots and repeated disable/re-enable");
    }
    private static string AudioF(float value) => value.ToString("E6", C);
    private static T AudioField<T>(Component wrapper, string name)
    {
        FieldInfo field = wrapper.GetType().GetField(name, Members);
        Check(field != null && field.FieldType == typeof(T), "LIMITER AUDIO BLOCKED: missing FMOD field " + name);
        return (T)field.GetValue(wrapper);
    }
    private static void AudioOk(FMOD.RESULT result, string operation)
    { Check(result == FMOD.RESULT.OK, "LIMITER AUDIO BLOCKED: " + operation + " returned " + result); }
    private sealed class AudioRmsStats
    {
        public double cutSum, recoverySum;
        public int cutCount, recoveryCount;
        public float cutMin = float.PositiveInfinity;
        public float CutMean => cutCount == 0 ? 0f : (float)(cutSum / cutCount);
        public float RecoveryMean => recoveryCount == 0 ? 0f : (float)(recoverySum / recoveryCount);
        public float Ratio => RecoveryMean > 0f ? CutMean / RecoveryMean : 0f;
        public void Add(float rms, bool cut)
        {
            Check(!float.IsNaN(rms) && !float.IsInfinity(rms) && rms >= 0f, "non-finite/negative FMOD RMS");
            if (cut) { cutSum += rms; cutCount++; cutMin = Mathf.Min(cutMin, rms); }
            else { recoverySum += rms; recoveryCount++; }
        }
        public void Include(AudioRmsStats view)
        { cutSum += view.cutSum; recoverySum += view.recoverySum; cutCount += view.cutCount; recoveryCount += view.recoveryCount; cutMin = Mathf.Min(cutMin, view.cutMin); }
        public void Validate(string context)
        {
            Check(cutCount >= 3 && recoveryCount >= 3, "LIMITER AUDIO BLOCKED: insufficient fresh steady-state DSP samples " + context);
            Check(cutMin > .00001f && RecoveryMean > .00001f && Ratio >= .15f,
                context + " engine output fell silent/too quiet: cut=" + AudioF(CutMean) + " recovery=" + AudioF(RecoveryMean) + " min=" + AudioF(cutMin) + " ratio=" + AudioF(Ratio));
        }
    }
    private sealed class AudioOutputMeter
    {
        public FMOD.ChannelGroup master;
        private FMOD.DSP output;
        private bool priorInput, priorOutput, captured;
        private ulong previousClock;
        public float blockSeconds, warmupSeconds;
        public string outputType;
        public AudioOutputMeter(FMOD.System core)
        {
            AudioOk(core.getOutput(out var type), "get output backend"); outputType = type.ToString();
            Check(!outputType.StartsWith("NOSOUND", StringComparison.Ordinal), "LIMITER AUDIO BLOCKED: no real FMOD output backend (" + outputType + ")");
            AudioOk(core.getSoftwareFormat(out int rate, out _, out _), "get mixer sample rate");
            AudioOk(core.getDSPBufferSize(out uint size, out int buffers), "get mixer buffers");
            Check(rate > 0 && size > 0 && buffers > 0, "LIMITER AUDIO BLOCKED: invalid FMOD buffer configuration");
            blockSeconds = (float)size / rate; warmupSeconds = Mathf.Max(.3f, buffers * blockSeconds + .1f);
            AudioOk(core.getMasterChannelGroup(out master), "get actual core master output");
            AudioOk(master.getDSP(FMOD.CHANNELCONTROL_DSP_INDEX.TAIL, out output), "get core master TAIL DSP");
            AudioOk(output.getMeteringEnabled(out priorInput, out priorOutput), "read prior DSP metering");
            AudioOk(output.setMeteringEnabled(priorInput, true), "enable real output metering"); captured = true;
        }
        public bool TryRead(out float rms)
        {
            rms = 0f;
            AudioOk(master.getDSPClock(out ulong clock, out _), "get mixer clock");
            if (clock == previousClock) return false;
            previousClock = clock;
            AudioOk(output.getMeteringInfo(IntPtr.Zero, out FMOD.DSP_METERING_INFO info), "read actual mixed output RMS");
            if (info.numsamples <= 0 || info.numchannels <= 0) return false;
            Check(info.rmslevel != null && info.numchannels <= info.rmslevel.Length, "LIMITER AUDIO BLOCKED: malformed DSP meter");
            double squared = 0d;
            for (int i = 0; i < info.numchannels; i++)
            {
                float channel = info.rmslevel[i];
                Check(!float.IsNaN(channel) && !float.IsInfinity(channel) && channel >= 0f, "LIMITER AUDIO BLOCKED: invalid real DSP channel RMS");
                squared += channel * channel;
            }
            rms = (float)Math.Sqrt(squared / info.numchannels); return true;
        }
        public void Restore()
        { if (captured && output.hasHandle()) { output.setMeteringEnabled(priorInput, priorOutput); captured = false; } }
    }
    private IEnumerator CheckLimiterAudio()
    {
        Debug.Log("LIMITER AUDIO CONFIG time_scale=1 fixed_step=.01 meter=owned_FMOD_core_master_TAIL_output camera=actual_mode_cycle duration_per_view_s=8 human_hearing_test=False");
        Check(NeonGameSettings.MasterVolume > .01f && NeonGameSettings.EngineVolume > .01f, "LIMITER AUDIO BLOCKED: isolated game mixer is muted");
        PrototypeFollowCamera camera = FindFirstObjectByType<PrototypeFollowCamera>();
        Check(camera != null && camera.isActiveAndEnabled, "LIMITER AUDIO BLOCKED: active driving camera missing");
        MethodInfo toggleView = typeof(PrototypeFollowCamera).GetMethod("ToggleView", Members);
        Check(toggleView != null, "LIMITER AUDIO BLOCKED: real camera mode switch unavailable");
        Type[] wrappers = { typeof(M4F82FmodEngine), typeof(M3E92V22FmodEngine), typeof(C63RVW204FmodEngine), typeof(M4G82KCMIR0FmodEngine) };
        for (int vehicle = 0; vehicle < Vehicles.Length; vehicle++)
        {
            currentVehicle = Vehicles[vehicle]; elite = false; yield return Setup();
            active = false; limiterSamples = null; NeonInputBindings.SetValidationKeys(); car.ClearDriverInput();
            manualField.SetValue(car, true); gearField.SetValue(car, 0); reverseField.SetValue(car, false); shiftField.SetValue(car, 0f);
            Component wrapper = car.GetComponent(wrappers[vehicle]);
            Check(wrapper != null && ((Behaviour)wrapper).isActiveAndEnabled, "LIMITER AUDIO BLOCKED: actual vehicle FMOD wrapper missing/disabled");
            PropertyInfo ready = wrapper.GetType().GetProperty("PlaybackReady", Members);
            Check(ready != null, "LIMITER AUDIO BLOCKED: FMOD readiness API missing");
            float loadingAt = Time.realtimeSinceStartup;
            while (!(bool)ready.GetValue(wrapper))
            { Check(Time.realtimeSinceStartup - loadingAt < 12f, "LIMITER AUDIO BLOCKED: FMOD banks/events never became ready for " + currentVehicle); yield return null; }
            var bank = AudioField<FMOD.Studio.Bank>(wrapper, "carBank");
            var masterBank = AudioField<FMOD.Studio.Bank>(wrapper, "masterBank");
            AudioOk(bank.getLoadingState(out var bankState), "get vehicle bank status");
            AudioOk(masterBank.getLoadingState(out var masterState), "get master bank status");
            Check(bankState == FMOD.Studio.LOADING_STATE.LOADED && masterState == FMOD.Studio.LOADING_STATE.LOADED, "LIMITER AUDIO BLOCKED: sound banks not loaded");
            FMOD.Studio.EventInstance outside = AudioField<FMOD.Studio.EventInstance>(wrapper, "outside");
            FMOD.Studio.EventInstance inside = AudioField<FMOD.Studio.EventInstance>(wrapper, "inside");
            audioMeter = new AudioOutputMeter(AudioField<FMOD.System>(wrapper, "coreSystem"));
            NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
            float revAt = Time.realtimeSinceStartup;
            while (!car.IsIgnitionCutActive)
            { Check(Time.realtimeSinceStartup - revAt < 6f, "audio probe never reached a real ignition cut"); yield return null; CheckNeutralParked("audio spin-up"); }
            AudioRmsStats aggregate = new AudioRmsStats();
            bool insideChecked = false;
            for (int view = 0; view < (camera.ForceChaseView ? 1 : 2); view++)
            {
                bool wantInside = view == 1;
                for (int attempt = 0; camera.IsFirstPerson != wantInside && attempt < 5; attempt++)
                { toggleView.Invoke(camera, null); yield return null; }
                Check(camera.IsFirstPerson == wantInside, "LIMITER AUDIO BLOCKED: real requested camera mode unavailable");
                FMOD.Studio.EventInstance chosen = wantInside ? inside : outside;
                float warmupAt = Time.realtimeSinceStartup;
                // Let actual camera crossfade, FMOD commands and audio buffers
                // settle; an initial asynchronous zero is not a silence verdict.
                while (Time.realtimeSinceStartup - warmupAt < Mathf.Max(.6f, audioMeter.warmupSeconds)) yield return null;
                float readyAt = Time.realtimeSinceStartup;
                while (chosen.getChannelGroup(out _) != FMOD.RESULT.OK)
                { Check(Time.realtimeSinceStartup - readyAt < 3f, "LIMITER AUDIO BLOCKED: active event channel group unavailable"); yield return null; }
                AudioRmsStats measured = new AudioRmsStats();
                float began = Time.realtimeSinceStartup, stateSince = began;
                bool previousCut = car.IsIgnitionCutActive;
                while (Time.realtimeSinceStartup - began < 8f)
                {
                    yield return null;
                    CheckNeutralParked("audio limiter");
                    Check(car.EngineRunning && car.ThrottleInput >= .95f && Mathf.Abs(Time.timeScale - 1f) < .000001f, "audio probe physics/input interrupted");
                    AudioOk(outside.getPlaybackState(out var outsideState), "outside playback state");
                    AudioOk(inside.getPlaybackState(out var insideState), "inside playback state");
                    Check(outsideState == FMOD.Studio.PLAYBACK_STATE.PLAYING && insideState == FMOD.Studio.PLAYBACK_STATE.PLAYING, "engine FMOD playback stopped during limiter");
                    AudioOk(chosen.getVolume(out float gain, out _), "active event mix gain");
                    Check(gain > 0f && !float.IsNaN(gain) && !float.IsInfinity(gain), "active camera engine event was muted");
                    bool cut = car.IsIgnitionCutActive;
                    if (cut != previousCut) { previousCut = cut; stateSince = Time.realtimeSinceStartup; }
                    if (!audioMeter.TryRead(out float rms)) continue;
                    // Ignore mixer transition blocks; sample only fresh blocks
                    // after at least one block of stable cut/recovery state.
                    if (Time.realtimeSinceStartup - stateSince < Mathf.Max(.02f, audioMeter.blockSeconds)) continue;
                    measured.Add(rms, cut);
                }
                Debug.Log("LIMITER AUDIO VIEW vehicle=" + currentVehicle + " camera=" + (wantInside ? "inside" : "outside") +
                    " cut_rms=" + AudioF(measured.CutMean) + " recovery_rms=" + AudioF(measured.RecoveryMean) + " ratio=" + AudioF(measured.Ratio) +
                    " min_cut_rms=" + AudioF(measured.cutMin) + " cut_samples=" + measured.cutCount + " recovery_samples=" + measured.recoveryCount);
                measured.Validate(currentVehicle + (wantInside ? " inside" : " outside"));
                aggregate.Include(measured); insideChecked |= wantInside;
            }
            aggregate.Validate(currentVehicle);
            Debug.Log("LIMITER AUDIO RESULT vehicle=" + currentVehicle + " cut_rms=" + AudioF(aggregate.CutMean) +
                " recovery_rms=" + AudioF(aggregate.RecoveryMean) + " ratio=" + AudioF(aggregate.Ratio) +
                " cut_samples=" + aggregate.cutCount + " recovery_samples=" + aggregate.recoveryCount + " playback_ok=True audible=True" +
                " min_cut_rms=" + AudioF(aggregate.cutMin) + " bank=LOADED master_bank=LOADED inside_checked=" + insideChecked +
                " output=" + audioMeter.outputType + " meter=CORE_MASTER_TAIL human_hearing_test=False");
            audioMeter.Restore(); audioMeter = null; NeonInputBindings.SetValidationKeys(); car.ClearDriverInput();
        }
    }
    private int PadContacts()
    {
        int n = 0;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out WheelHit hit) && hit.collider == padCollider) n++;
        return n;
    }
    private void CreatePad()
    {
        Vector3 center = new Vector3(0f, PadY, 14000f);
        Check(Physics.OverlapBox(center, new Vector3(1005f, 10f, 15005f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Length == 0,
            "flat test road airspace occupied");
        pad = new GameObject("TEMP Elite comparison road"); pad.hideFlags = HideFlags.DontSave;
        pad.transform.position = center + Vector3.down * .5f;
        var box = pad.AddComponent<BoxCollider>(); box.size = new Vector3(2000f, 1f, 30000f); padCollider = box; Physics.SyncTransforms();
    }
    private void Finish(bool success, string detail)
    {
        if (done) return; done = true; Cleanup();
        string message = (audioOnly ? "LIMITER AUDIO " : "ELITE COMPARISON ") + (success ? "PASS " : "FAIL ") + detail + " vehicle=" + currentVehicle + " build=" + (elite ? "elite" : "stock");
        if (success) Debug.Log(message); else Debug.LogError(message);
        EditorApplication.Exit(success ? 0 : 1);
    }
    private void Cleanup()
    {
        if (audioMeter != null) { audioMeter.Restore(); audioMeter = null; }
        active = false; limiterSamples = null; neutralLimiterProbe = manualLimiterProbe = false; NeonInputBindings.EndValidationInput();
        if (settingsCaptured) { Time.fixedDeltaTime = oldStep; Time.timeScale = oldScale; Application.targetFrameRate = oldTarget; QualitySettings.vSyncCount = oldVsync; settingsCaptured = false; }
        if (pad != null) { Destroy(pad); pad = null; }
    }
    private void OnDestroy() { Cleanup(); }
}
#endif
