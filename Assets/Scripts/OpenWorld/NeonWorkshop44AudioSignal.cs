// Optional test-build pre-master signal observation; never an acoustic/listening proof.
// This is a pre-master signal meter, NOT PCM capture and NOT a listening test.
// It never unmutes, changes gains/output type, starts an event or injects input.
// No audio-thread callback or owned DSP is created. The borrowed event DSP must
// only have its prior metering flags restored; it must NEVER be removed/released.
// Exclude this allocating diagnostic from performance measurement segments.
#if NEON_WORKSHOP44_QA
using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

[DefaultExecutionOrder(32720)]
public sealed class NeonWorkshop44AudioSignal : MonoBehaviour
{
    const BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Instance;
    const double DurationSeconds = 4.0;
    static readonly FieldInfo CoreField = typeof(M4F82FmodEngine).GetField("coreSystem", Fields);
    static readonly FieldInfo OutsideField = typeof(M4F82FmodEngine).GetField("outside", Fields);
    static readonly FieldInfo RpmField = typeof(M4F82FmodEngine).GetField("outsideRpm", Fields);
    static readonly FieldInfo ThrottleField = typeof(M4F82FmodEngine).GetField("outsideThrottle", Fields);
    string output;
    VehicleTuning tuning;
    VillaVehicleSelection selection;
    M4F82FmodEngine engine;
    FMOD.System core;
    FMOD.Studio.EventInstance outside;
    FMOD.Studio.PARAMETER_ID rpmId, throttleId;
    FMOD.DSP meter;
    FMOD.ChannelGroup eventGroup;
    bool attempted, measuring, finished, meterChanged, priorInput, priorOutput;
    ulong previousClock;
    double started;
    int samples, nonzeroSignalSamples, virtualSamples;
    bool masterMuteObserved, lastMasterMute;
    int masterMuteCheckFrame = -1;
    float maxRms, maxPeak, minRpm = float.PositiveInfinity, maxRpm;
    StreamWriter file;

    [Serializable] sealed class Record
    {
        public string kind, status, scope = "F82 event FADER input before muted core master", note, clock;
        public int frame, sampleCount, signalSamples, virtualSamples, channelCount, blockSamples, masterMuteCheckFrame;
        public double seconds;
        public bool nativeWDown, nativeWHeld, outputMuted, testMuted, masterMuted, masterMuteObserved, eventVirtual, humanListening = false, pcmCaptured = false;
        public float listenerVolume, rms, peak, maxRms, maxPeak, modelRpm, modelThrottle, eventRpm, eventThrottle, minRpm, maxRpm;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-neon-workshop44-audio-capture") < 0) return;
        int model = Array.IndexOf(args, "-neon-workshop44-model");
        int outputArg = Array.IndexOf(args, "-neon-workshop44-output");
        if (model < 0 || model + 1 >= args.Length || args[model + 1] != "bmw_m4_f82" ||
            outputArg < 0 || outputArg + 1 >= args.Length ||
            Array.IndexOf(args, "-muteaudio") < 0 || Array.IndexOf(args, "-neon-mute-audio") < 0 ||
            Application.companyName != "NeonDistrictQA" || Application.productName != "NeonDistrictWorkshop44QA")
        { Debug.LogError("WORKSHOP44 AUDIO SIGNAL blocked: missing F82 QA identity/output/explicit mute flags"); return; }
        // Match NeonWorkshop44Qa's owned test-build layout and output boundary.
        string project = Directory.GetParent(Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).FullName).FullName;
        string root = Path.GetFullPath(Path.Combine(project, "Projektmaterial", "Vorschauen"))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string target = Path.GetFullPath(args[outputArg + 1]).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!Path.IsPathRooted(args[outputArg + 1]) || !target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        { Debug.LogError("WORKSHOP44 AUDIO SIGNAL blocked: output outside QA session boundary"); return; }
        var observer = new GameObject("Workshop44 opt-in silent pre-master audio meter").AddComponent<NeonWorkshop44AudioSignal>();
        observer.output = target;
    }

    void Start()
    {
        try
        {
            Directory.CreateDirectory(output);
            string path = Path.Combine(output, "audio-prefader-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".jsonl");
            file = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
            file.AutoFlush = true;
            // One lookup at startup; retrying scene-wide searches every frame is unnecessary.
            var car = FindFirstObjectByType<PrototypeCarController>();
            if (car == null) { Finish("BLOCKED_NO_VEHICLE", "Scene setup must precede audio observer startup"); return; }
            tuning = car.GetComponent<VehicleTuning>(); selection = car.GetComponent<VillaVehicleSelection>(); engine = car.GetComponent<M4F82FmodEngine>();
            if (tuning == null || selection == null || engine == null || CoreField == null || OutsideField == null || RpmField == null || ThrottleField == null)
            { Finish("BLOCKED_ADAPTER_CONTRACT", "F82 private fields or components changed"); return; }
            if (!SilentUnityGate()) { Finish("FAILED_SILENCE_GATE", "Test-muted output and zero Unity listener are mandatory"); Application.Quit(1); return; }
            Write(new Record { kind = "armed", status = "WAITING_FOR_NATIVE_W", note = "Select active F82 dyno, release W, then press W. Four seconds of pre-master metering only; no hearing test." });
        }
        catch (Exception ex) { Finish("BLOCKED_SETUP", ex.GetType().Name + ": " + ex.Message); }
    }

    void LateUpdate()
    {
        if (finished || file == null) return;
        if (!SilentUnityGate()) { Finish("FAILED_SILENCE_GATE", "Output mute/listener gate changed"); Application.Quit(1); return; }
        if (!attempted)
        {
            if (selection == null || tuning == null || selection.ActiveVehicleId != "bmw_m4_f82" ||
                !tuning.ShopOpen || tuning.WorkshopStationIndex != 1 || tuning.Dyno == null || tuning.Dyno.State != NeonWorkshopDyno.RunState.Running ||
                !Application.isFocused || !Input.GetKeyDown(KeyCode.W)) return;
            attempted = true;
            try
            {
                if (!engine.PlaybackReady) { Finish("BLOCKED_FMOD_NOT_READY", "PlaybackReady is false; no signal proof available"); return; }
                core = (FMOD.System)CoreField.GetValue(engine);
                outside = (FMOD.Studio.EventInstance)OutsideField.GetValue(engine);
                if (!core.hasHandle() || !outside.isValid()) { Finish("BLOCKED_FMOD_HANDLES", "F82 event/core unavailable"); return; }
                if (!SilentCoreGate()) { Finish("FAILED_MASTER_NOT_MUTED", "Core master is not explicitly muted"); Application.Quit(1); return; }
                Ok(outside.getChannelGroup(out eventGroup), "get event group");
                Ok(eventGroup.getDSP(FMOD.CHANNELCONTROL_DSP_INDEX.FADER, out meter), "get borrowed event FADER");
                Ok(meter.getMeteringEnabled(out priorInput, out priorOutput), "read previous meter flags");
                Ok(meter.setMeteringEnabled(true, priorOutput), "enable input meter"); meterChanged = true;
                rpmId = ((FMOD.Studio.PARAMETER_DESCRIPTION)RpmField.GetValue(engine)).id;
                throttleId = ((FMOD.Studio.PARAMETER_DESCRIPTION)ThrottleField.GetValue(engine)).id;
                started = Time.realtimeSinceStartupAsDouble; measuring = true;
                Write(new Record { kind = "trigger", status = "NATIVE_W_DOWN", nativeWDown = true, nativeWHeld = true, masterMuted = true });
            }
            catch (Exception ex) { Finish("BLOCKED_METER_BIND", ex.GetType().Name + ": " + ex.Message); }
        }
        if (!measuring || finished) return;
        try
        {
            if (engine == null || !engine.PlaybackReady || !SameLiveCore()) { Finish("BLOCKED_ADAPTER_RELEASED", "F82 audio system was released/replaced"); return; }
            if (!SilentCoreGate()) { Finish("FAILED_MASTER_NOT_MUTED", "Core mute changed during capture"); Application.Quit(1); return; }
            Ok(outside.isVirtual(out bool isVirtual), "query event virtual state");
            if (isVirtual) { virtualSamples++; Finish("BLOCKED_VIRTUAL_EVENT", "Muted event was virtualized; no usable signal proof"); return; }
            Ok(outside.getPlaybackState(out FMOD.Studio.PLAYBACK_STATE playback), "query playback state");
            if (playback != FMOD.Studio.PLAYBACK_STATE.PLAYING) { Finish("BLOCKED_EVENT_NOT_PLAYING", playback.ToString()); return; }
            Ok(eventGroup.getDSPClock(out ulong clock, out _), "read DSP clock");
            if (clock != previousClock)
            {
                previousClock = clock;
                Ok(meter.getMeteringInfo(out FMOD.DSP_METERING_INFO input, IntPtr.Zero), "read pre-master input meter");
                if (input.numsamples > 0 && input.numchannels > 0 && input.numchannels <= 32 &&
                    input.rmslevel != null && input.peaklevel != null && input.rmslevel.Length >= input.numchannels && input.peaklevel.Length >= input.numchannels)
                {
                    double square = 0; float peak = 0;
                    for (int c = 0; c < input.numchannels; c++)
                    {
                        float rms = input.rmslevel[c], channelPeak = input.peaklevel[c];
                        if (float.IsNaN(rms) || float.IsInfinity(rms) || rms < 0 || float.IsNaN(channelPeak) || float.IsInfinity(channelPeak) || channelPeak < 0)
                            throw new InvalidOperationException("Invalid pre-master DSP levels");
                        square += rms * rms; peak = Mathf.Max(peak, channelPeak);
                    }
                    float value = (float)Math.Sqrt(square / input.numchannels);
                    Ok(outside.getParameterByID(rpmId, out float eventRpm), "read event RPM parameter");
                    Ok(outside.getParameterByID(throttleId, out float eventThrottle), "read event throttle parameter");
                    samples++; if (value > .000001f) nonzeroSignalSamples++;
                    maxRms = Mathf.Max(maxRms, value); maxPeak = Mathf.Max(maxPeak, peak);
                    minRpm = Mathf.Min(minRpm, tuning.AudioRpm); maxRpm = Mathf.Max(maxRpm, tuning.AudioRpm);
                    Write(new Record { kind = "sample", status = "PREMASTER_ONLY", clock = clock.ToString(CultureInfo.InvariantCulture),
                        nativeWHeld = Input.GetKey(KeyCode.W), masterMuted = true, eventVirtual = false,
                        channelCount = input.numchannels, blockSamples = input.numsamples, rms = value, peak = peak,
                        modelRpm = tuning.AudioRpm, modelThrottle = tuning.AudioThrottle, eventRpm = eventRpm, eventThrottle = eventThrottle });
                }
            }
            if (Time.realtimeSinceStartupAsDouble - started >= DurationSeconds)
                Finish(samples >= 3 && nonzeroSignalSamples >= 3 ? "SIGNAL_PRESENT_PREFADER_NOT_LISTENED" : "BLOCKED_NO_USABLE_PREFADER_SIGNAL",
                    "Pre-master numerical signal only. No PCM file, speaker-output proof, spectral analysis or listening/quality verdict.");
        }
        catch (Exception ex) { Finish("BLOCKED_METER_READ", ex.GetType().Name + ": " + ex.Message); }
    }

    bool SilentUnityGate() => NeonAudioOutput.TestMuted && NeonAudioOutput.OutputMuted && AudioListener.volume <= .000001f;
    bool SameLiveCore() => engine != null && core.hasHandle() &&
        ((FMOD.System)CoreField.GetValue(engine)).handle == core.handle;
    bool SilentCoreGate()
    {
        Ok(core.getMasterChannelGroup(out FMOD.ChannelGroup master), "get muted core master");
        Ok(master.getMute(out bool muted), "read core master mute");
        masterMuteObserved = true; lastMasterMute = muted; masterMuteCheckFrame = Time.frameCount; return muted;
    }
    static void Ok(FMOD.RESULT result, string action)
    { if (result != FMOD.RESULT.OK) throw new InvalidOperationException(action + ": " + result); }

    void Write(Record record)
    {
        if (file == null) return;
        record.frame = Time.frameCount; record.seconds = Time.realtimeSinceStartupAsDouble;
        record.testMuted = NeonAudioOutput.TestMuted; record.outputMuted = NeonAudioOutput.OutputMuted; record.listenerVolume = AudioListener.volume;
        record.masterMuteObserved = masterMuteObserved; record.masterMuted = masterMuteObserved && lastMasterMute; record.masterMuteCheckFrame = masterMuteCheckFrame;
        file.WriteLine(JsonUtility.ToJson(record));
    }
    void Finish(string status, string note)
    {
        if (finished) return; finished = true; measuring = false;
        // Borrowed DSP: restore flags only while its owning private system is
        // still live. The engine owns and destroys both event and DSP. If that
        // system has already been released, there is nothing left to restore.
        try { if (meterChanged && SameLiveCore() && meter.hasHandle()) Ok(meter.setMeteringEnabled(priorInput, priorOutput), "restore borrowed meter flags"); }
        catch (Exception ex) { note += "; meter flag cleanup unavailable: " + ex.Message; }
        meterChanged = false;
        try { Write(new Record { kind = "summary", status = status, note = note, sampleCount = samples, signalSamples = nonzeroSignalSamples,
            virtualSamples = virtualSamples, maxRms = maxRms, maxPeak = maxPeak, minRpm = float.IsInfinity(minRpm) ? 0 : minRpm, maxRpm = maxRpm }); }
        catch (Exception ex) { Debug.LogError("WORKSHOP44 AUDIO SIGNAL summary file failed: " + ex.Message); }
        finally { if (file != null) { try { file.Dispose(); } catch (Exception) { } file = null; } }
        Debug.Log("WORKSHOP44 AUDIO SIGNAL " + status + ": " + note);
    }
    void OnApplicationQuit() => Finish("INCOMPLETE_QUIT", "Capture did not complete before quit");
    void OnDisable() => Finish("INCOMPLETE_DISABLED", "Observer disabled");
    void OnDestroy() => Finish("INCOMPLETE_DESTROYED", "Observer destroyed");
}
#endif
