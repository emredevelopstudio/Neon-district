using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

// Opt-in benchmark of the Windows player with a pinned, loopback-only test room.
internal sealed class NeonMultiplayerFpsProbe : MonoBehaviour
{
    internal const string Endpoint = "https://127.0.0.1:19451";
    const string Flag = "-neon-multiplayer-fps";
    const string Lead = "00000000000000000000000000000001";
    const float Speed = 20f;
    static readonly Vector3 Origin = new Vector3(3.5f, NeonOpenWorldRoads.RoadHeight + .82f, 99);
    static readonly WaitForEndOfFrame End = new WaitForEndOfFrame();
    string output, pin;
    NeonVillaPresence presence;

    [Serializable] sealed class Report
    {
        public string build, gpu, api, quality, error;
        public int width, height, latencyMs;
        public bool passed;
        public List<Phase> phases = new List<Phase>();
    }
    [Serializable] sealed class Phase
    {
        public string name;
        public int expectedPeers, minPeers, maxPeers, visibleLeadFrames, allVisibleFrames, maxDetailed, frames, over33, over50, over100, reads, writes;
        public long downloadedBytes;
        public double seconds, fps, medianMs, p95Ms, p99Ms, worstMs, readCpuMs, jitterP95Meters, maxLeadFrameStepMeters;
        public bool focused;
    }
    [Serializable] sealed class StartTime { public long started; public int latencyMs; }
    readonly Report report = new Report();

    internal sealed class LoopbackCertificate : CertificateHandler
    {
        readonly string expected;
        internal LoopbackCertificate(string pin) => expected = pin;
        protected override bool ValidateCertificate(byte[] data)
        {
            using var sha = SHA256.Create();
            return string.Equals(BitConverter.ToString(sha.ComputeHash(data)).Replace("-", ""), expected,
                StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static IEnumerator JoinConvoy(MonoBehaviour owner, GarageFirstPerson walker, string pin,
        int peers, Action<NeonVillaPresence> connected)
    {
        Require(NeonSaveSystem.IsDiagnosticRun && pin.Length == 64 &&
            Array.TrueForAll(pin.ToCharArray(), Uri.IsHexDigit), "Invalid loopback diagnostic certificate.");
        using (var request = UnityWebRequest.Get(Endpoint + "/qa/" + peers + "/90?convoy=1"))
        {
            request.certificateHandler = new LoopbackCertificate(pin);
            request.timeout = 4;
            yield return request.SendWebRequest();
            Require(request.result == UnityWebRequest.Result.Success, "Convoy fixture: " + request.error);
        }
        var villa = FindFirstObjectByType<NeonMeditationVilla>();
        Require(walker != null && villa != null, "Missing multiplayer driving components.");
        var client = owner.gameObject.AddComponent<NeonVillaPresence>();
        client.FpsProbeCertificate = pin;
        yield return client.Connect(new NeonFirebaseAuth.Session
            { localId = "fps-observer", idToken = "fps-local-only", displayName = "FPS Probe" }, "");
        Require(client.Error == null, "Convoy connection: " + client.Error);
        client.Enter(walker, villa, true);
        connected(client);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, Flag);
        if (index < 0 || index + 2 >= args.Length || Application.isEditor || !NeonSaveSystem.IsDiagnosticRun) return;
        string fingerprint = args[index + 2];
        if (fingerprint.Length != 64 || !Array.TrueForAll(fingerprint.ToCharArray(), Uri.IsHexDigit)) return;
        var probe = new GameObject("Multiplayer FPS probe").AddComponent<NeonMultiplayerFpsProbe>();
        probe.output = Path.GetFullPath(args[index + 1]);
        probe.pin = fingerprint;
    }

    IEnumerator Start()
    {
        Directory.CreateDirectory(output);
        var stack = new Stack<IEnumerator>();
        stack.Push(Run());
        while (stack.Count > 0)
        {
            object current = null;
            bool next = false;
            try { next = stack.Peek().MoveNext(); if (next) current = stack.Peek().Current; }
            catch (Exception ex) { report.error = ex.ToString(); break; }
            if (!next) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
            if (current is IEnumerator nested) stack.Push(nested);
            else yield return current;
        }
        while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
        report.passed = report.error == null;
        File.WriteAllText(Path.Combine(output, "Multiplayer-FPS.json"), JsonUtility.ToJson(report, true));
        Debug.Log("MULTIPLAYER FPS " + (report.passed ? "PASS" : report.error));
        Application.Quit(report.passed ? 0 : 2);
    }

    IEnumerator Run()
    {
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && NeonAudioOutput.TestMuted, "Use the rendered Windows player with -neon-mute-audio.");
        Require(Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-skip-menu") >= 0, "Use -neon-skip-menu.");
        Application.runInBackground = true;
        for (int i = 0; i < 45; i++) yield return null;
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        QualitySettings.SetQualityLevel(2, true);
        NeonGraphicsQuality.Apply(2);
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        var car = FindFirstObjectByType<PrototypeCarController>();
        var walker = car.GetComponent<GarageFirstPerson>();
        var villa = FindFirstObjectByType<NeonMeditationVilla>();
        var transition = car.GetComponent<VillaGarageTransition>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        var body = car.GetComponent<Rigidbody>();
        var camera = Camera.main;
        Require(walker != null && villa != null && transition != null && follow != null && camera != null, "Scene components missing.");
        if (walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(walker, null);
        if (transition.InVilla) Require(transition.LeaveVilla(), "Cannot leave villa for FPS probe.");
        car.ClearDriverInput();
        car.enabled = false;
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.None;
        body.position = Origin;
        body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(Origin, Quaternion.identity);
        FindFirstObjectByType<NeonWorldStreamer>().player = car.transform;
        yield return NeonWorldLoading.Prepare(Origin);
        Require(NeonWorldLoading.Succeeded, "City warmup failed: " + NeonWorldLoading.Error);
        follow.enabled = false;
        camera.transform.SetPositionAndRotation(Origin + new Vector3(0, 2.2f, -6), Quaternion.LookRotation(new Vector3(0, -1.7f, 15)));
        report.build = Application.buildGUID;
        report.gpu = SystemInfo.graphicsDeviceName;
        report.api = SystemInfo.graphicsDeviceType.ToString();
        report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
        report.width = Screen.width;
        report.height = Screen.height;
        Require(report.width == 1920 && report.height == 1080, "Expected 1920x1080.");
        yield return Measure("Offline", -1, 0);

        presence = gameObject.AddComponent<NeonVillaPresence>();
        presence.FpsProbeCertificate = pin;
        yield return presence.Connect(new NeonFirebaseAuth.Session { localId = "fps-observer", idToken = "fps-local-only", displayName = "FPS Probe" }, "");
        Require(presence.Error == null, "Test room connection: " + presence.Error);
        presence.Enter(walker, villa, true);
        yield return Measure("Online-0", 0, 0);
        yield return Measure("Online-1", 1, 0);
        yield return Measure("Online-7", 7, 0);
        yield return Measure("Online-15", 15, 0);
        yield return Measure("Online-7-Latenz", 7, 90);
        yield return Measure("Online-7-Fuss", 7, 90, true);
        yield return presence.Leave();
    }

    IEnumerator Measure(string name, int peers, int latencyMs, bool walking = false)
    {
        // No model or network warmup is hidden: record those frames separately
        // from the steady sample without writing files during measurement.
        var steady = new List<double>(2048);
        var jitter = new List<double>(2048);
        var warm = new List<double>(1024);
        var phase = new Phase { name = name, expectedPeers = Math.Max(0, peers), minPeers = int.MaxValue, focused = true };
        long startEpoch = 0;
        if (peers >= 0)
        {
            using var request = UnityWebRequest.Get(Endpoint + "/qa/" + peers + "/" + latencyMs + (walking ? "?walk=1" : ""));
            request.certificateHandler = new LoopbackCertificate(pin);
            request.timeout = 4;
            yield return request.SendWebRequest();
            Require(request.result == UnityWebRequest.Result.Success, "Test fixture control: " + request.error);
            startEpoch = JsonUtility.FromJson<StartTime>(request.downloadHandler.text).started;
            report.latencyMs = Math.Max(report.latencyMs, latencyMs);
        }
        yield return End;
        double now = Time.realtimeSinceStartupAsDouble, previous = now, start = now;
        while (now - start < 5)
        {
            yield return End;
            now = Time.realtimeSinceStartupAsDouble;
            warm.Add((now - previous) * 1000);
            previous = now;
        }
        start = now;
        Vector3 prior = default;
        bool priorVisible = false;
        int readBefore = presence?.FpsProbeReads ?? 0, writeBefore = presence?.FpsProbeWrites ?? 0;
        long bytesBefore = presence?.FpsProbeBytes ?? 0;
        double cpuBefore = presence?.FpsProbeReadCpuMs ?? 0;
        while (now - start < 12)
        {
            yield return End;
            now = Time.realtimeSinceStartupAsDouble;
            double dt = now - previous;
            previous = now;
            steady.Add(dt * 1000);
            phase.focused &= Application.isFocused;
            int count = presence?.RemoteCount ?? 0;
            phase.minPeers = Math.Min(phase.minPeers, count);
            phase.maxPeers = Math.Max(phase.maxPeers, count);
            if (presence != null)
            {
                presence.CountFpsProbeVisuals(out int visibleCount, out int detailed);
                if (visibleCount == phase.expectedPeers) phase.allVisibleFrames++;
                phase.maxDetailed = Math.Max(phase.maxDetailed, detailed);
            }
            if (presence != null && presence.TryGetFpsProbePeer(Lead, out Vector3 position, out bool visible) && visible)
            {
                phase.visibleLeadFrames++;
                if (priorVisible && startEpoch > 0)
                {
                    double step = position.z - prior.z;
                    jitter.Add(Math.Abs(step - (walking ? 2f : Speed) * dt));
                    phase.maxLeadFrameStepMeters = Math.Max(phase.maxLeadFrameStepMeters, Math.Abs(step));
                }
                prior = position;
                priorVisible = true;
            }
            else priorVisible = false;
        }
        phase.reads = (presence?.FpsProbeReads ?? 0) - readBefore;
        phase.writes = (presence?.FpsProbeWrites ?? 0) - writeBefore;
        phase.downloadedBytes = (presence?.FpsProbeBytes ?? 0) - bytesBefore;
        phase.readCpuMs = (presence?.FpsProbeReadCpuMs ?? 0) - cpuBefore;
        Summarize(phase, steady, now - start);
        if (jitter.Count > 0)
        {
            jitter.Sort();
            phase.jitterP95Meters = Percentile(jitter, .95);
        }
        var warmPhase = new Phase { name = name + "-Warmup", expectedPeers = phase.expectedPeers };
        double warmSeconds = 0;
        foreach (double ms in warm) warmSeconds += ms / 1000;
        Summarize(warmPhase, warm, warmSeconds);
        report.phases.Add(warmPhase);
        report.phases.Add(phase);
        Debug.Log(string.Format(CultureInfo.InvariantCulture, "MULTIPLAYER FPS {0}: {1:F1} fps, p95 {2:F1} ms, players {3}-{4}, jitter p95 {5:F3} m",
            name, phase.fps, phase.p95Ms, phase.minPeers, phase.maxPeers, phase.jitterP95Meters));
        Require(phase.minPeers == phase.expectedPeers && phase.maxPeers == phase.expectedPeers, "Unexpected peer count in " + name);
        Require(peers < 1 || phase.visibleLeadFrames >= phase.frames * .9, "Lead not consistently visible in " + name);
        Require(peers < 1 || phase.allVisibleFrames >= phase.frames * .9, "Not all peer visuals were presented in " + name);
        Require(peers < 1 || phase.jitterP95Meters < .35, "Remote movement jitter exceeded .35 m p95 in " + name);
        Require(peers < 7 || walking || phase.maxDetailed == 2, "Detailed vehicle budget not exercised in " + name);
        Require(peers < 0 || (phase.reads > 0 && phase.writes > 0), "Presence traffic stopped in " + name);
    }

    static void Summarize(Phase phase, List<double> samples, double seconds)
    {
        phase.seconds = seconds;
        phase.frames = samples.Count;
        phase.fps = samples.Count / seconds;
        foreach (double sample in samples)
        {
            if (sample > 33.3333) phase.over33++;
            if (sample > 50) phase.over50++;
            if (sample > 100) phase.over100++;
        }
        samples.Sort();
        phase.medianMs = Percentile(samples, .50);
        phase.p95Ms = Percentile(samples, .95);
        phase.p99Ms = Percentile(samples, .99);
        phase.worstMs = samples[samples.Count - 1];
    }

    static double Percentile(List<double> sorted, double fraction) => sorted[(int)Math.Ceiling(fraction * sorted.Count) - 1];
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
