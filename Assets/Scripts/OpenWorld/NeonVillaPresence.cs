using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

internal sealed partial class NeonVillaPresence : MonoBehaviour
{
    internal static NeonVillaPresence Active { get; private set; }
    internal static IReadOnlyList<string> Fleet => GarageVehicleCollection.StandardFleetIds;

    private const long LifetimeMs = 15000;
    private const string Room = "/villaStadtblick/v2/players";
    private static DataContractJsonSerializer roomSerializer;
    private static DataContractJsonSerializer poseSerializer;
    private readonly NeonPresenceRoomReader fastRoomReader=new NeonPresenceRoomReader();
    private readonly Plane[] viewPlanes=new Plane[6];
    private Camera viewCamera;

    [Serializable, DataContract]
    internal sealed class Peer
    {
        [DataMember] public string uid, name, vehicle;
        [DataMember] public float x, y, z, yaw;
        [DataMember] public long updatedAt;
        [DataMember(EmitDefaultValue = false)] public DrivePose drive;
        [DataMember(EmitDefaultValue = false)] public bool ghost;
        [DataMember(EmitDefaultValue = false)] public int appearance;
        internal Vector3 WorldPosition => NeonMeditationVilla.Point(new Vector3(x, y, z));
        internal Quaternion WorldRotation => drive == null
            ? Quaternion.Euler(0, yaw, 0) : Quaternion.Euler(drive.pitch, yaw, drive.roll);
    }

    [Serializable, DataContract]
    internal sealed class DrivePose
    {
        [DataMember] public float pitch, roll, vx, vy, vz;
        internal Vector3 Velocity => new Vector3(vx, vy, vz);

        internal static DrivePose FromBody(Rigidbody body)
        {
            Vector3 rotation = body.rotation.eulerAngles;
            Vector3 velocity = Time.timeScale > 0f ? Vector3.ClampMagnitude(body.linearVelocity, 180f) : Vector3.zero;
            return new DrivePose
            {
                pitch = Mathf.DeltaAngle(0, rotation.x), roll = Mathf.DeltaAngle(0, rotation.z),
                vx = velocity.x, vy = velocity.y, vz = velocity.z
            };
        }

        internal bool Valid => InRange(pitch, 180) && InRange(roll, 180) &&
            InRange(vx, 180) && InRange(vy, 180) && InRange(vz, 180);
    }

    private readonly Dictionary<string, NeonVillaRemotePlayer> players = new Dictionary<string, NeonVillaRemotePlayer>();
    private readonly List<string> expired = new List<string>();
    private readonly List<NeonVillaRemotePlayer> details = new List<NeonVillaRemotePlayer>();
    private Dictionary<string, Peer> room = new Dictionary<string, Peer>();
    private NeonFirebaseAuth.Session session;
    private string databaseUrl, apiKey, connectionId, driver;
    private GarageFirstPerson walker;
    private Rigidbody localCar;
    private BoxCollider localChassis;
    private VillaVehicleSelection selection;
    private NeonTuningProfile tuning;
    private VillaGarageTransition transition;
    private UnityWebRequest read, write, refresh, connectingRequest;
    private Peer sentPose, pendingPose;
    private bool published, previousRunInBackground;
    private double nextRead, nextWrite, nextRefresh, lastWrite, lastRead, nextDetail, readStarted, writeStarted, previousFrame;
    private double serverOffset, clockSample;
    private bool hasClock;
    private long lastWriteStatus;
    internal string FpsProbeCertificate { get; set; }
    internal int FpsProbeReads { get; private set; }
    internal int FpsProbeWrites { get; private set; }
    internal long FpsProbeBytes { get; private set; }
    internal double FpsProbeReadCpuMs { get; private set; }
    private GUIStyle nameStyle;
    private string hudText;
    private int hudCount = -1;
    private string hudVehicle;
    private bool hudDriving, hudGhost, hudInterrupted, hudDenied;
    internal string Error { get; private set; }
    internal string SelectedVehicle => selection != null ? selection.ActiveVehicleId : "";
    internal string AccountId => session?.localId;
    internal string DriverName => driver;
    internal bool Ghost { get; private set; }
    internal int RemoteCount => players.Count;
    private double Now => Time.realtimeSinceStartupAsDouble;
    private long ServerNow => (long)(serverOffset + Now * 1000);

    internal IEnumerator Connect(NeonFirebaseAuth.Session account, string key)
    {
        Error = null;
        databaseUrl = FpsProbeCertificate == null ? NeonFirebaseAuth.LoadDatabaseUrl() : NeonMultiplayerFpsProbe.Endpoint;
        if (string.IsNullOrEmpty(databaseUrl))
        {
            Error = "Die Online-Villa ist noch nicht mit der Firebase-Datenbank verbunden.";
            yield break;
        }
        var villa = FindAnyObjectByType<NeonMeditationVilla>();
        if (villa == null)
        {
            Error = "Villa Stadtblick konnte nicht geladen werden.";
            yield break;
        }
        session = account;
        apiKey = key;
        connectionId = Guid.NewGuid().ToString("N");
        driver = NeonRaceLeaderboard.ValidName(account.displayName) ? account.displayName : "Spieler";
        Ghost = false;

        using (var request = Publish(Capture(villa.HouseSpawn, NeonMeditationVilla.Rotation.eulerAngles.y)))
        {
            connectingRequest = request;
            double started = Now;
            yield return request.SendWebRequest();
            connectingRequest = null;
            published = request.result == UnityWebRequest.Result.Success;
            if (!published || !SyncClock(request, started))
            {
                Error = ConnectionError(request);
                yield break;
            }
        }
        using (var request = ReadRoom())
        {
            connectingRequest = request;
            yield return request.SendWebRequest();
            connectingRequest = null;
            if (request.result != UnityWebRequest.Result.Success || !TryReadRoom(request))
                Error = ConnectionError(request);
        }
    }

    internal void Enter(GarageFirstPerson localWalker, NeonMeditationVilla villa, bool restorePose = false, bool ghost = false)
    {
        walker = localWalker;
        localCar = walker.GetComponent<Rigidbody>();
        localChassis = walker.GetComponent<BoxCollider>();
        selection = walker.GetComponent<VillaVehicleSelection>();
        tuning = walker.GetComponent<NeonTuningProfile>();
        transition = walker.GetComponent<VillaGarageTransition>();
        if (!restorePose && transition != null && transition.InMeditation) SpreadSpawn(villa);
        Ghost = ghost;
        if (Active != this)
        {
            previousRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
        }
        Active = this;
        if(FpsProbeCertificate==null)NeonRankedClient.Connect(session);
        lastRead = lastWrite = previousFrame = Now;
        nextRead = nextWrite = nextDetail = 0;
        lastWriteStatus = 0;
        SyncPlayers();
    }

    private void SpreadSpawn(NeonMeditationVilla villa)
    {
        Vector3[] offsets =
        {
            new Vector3(1.2f, 0f, .7f), new Vector3(2.4f, 0f, .7f),
            new Vector3(1.2f, 0f, -.7f), new Vector3(2.4f, 0f, -.7f)
        };
        int start = Convert.ToInt32(connectionId.Substring(0, 1), 16) % offsets.Length;
        for (int i = 0; i < offsets.Length; i++)
        {
            Vector3 point = villa.HouseSpawn + NeonMeditationVilla.Rotation * offsets[(start + i) % offsets.Length];
            bool occupied = false;
            foreach (var entry in room)
            {
                if (entry.Key == connectionId || !IsLive(entry.Value)) continue;
                if ((entry.Value.WorldPosition - point).sqrMagnitude < 1f) { occupied = true; break; }
            }
            if (!occupied && walker.TryRestoreVillaFootPose(point, NeonMeditationVilla.Rotation, villa.transform)) return;
        }
    }

    internal static bool InFleet(string id)
    {
        foreach (string vehicle in Fleet)
            if (vehicle == id) return true;
        return false;
    }

    internal static bool CanSelectVehicle(string id) => InFleet(id) &&
        Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(id)) != null;

    internal void ToggleGhost()
    {
        if (Active != this) return;
        Ghost = !Ghost;
        nextWrite = 0;
    }

    internal int PreferredDepartureSpace(int count)
    {
        int rank = 0;
        foreach (var entry in room)
            if (string.CompareOrdinal(entry.Key, connectionId) < 0 && IsLive(entry.Value) &&
                (entry.Value.WorldPosition - NeonMeditationVilla.Origin).sqrMagnitude < 80 * 80) rank++;
        return rank % count;
    }

    internal bool DepartureSpaceOccupied(Vector3 position)
    {
        Vector3 spot = NeonMeditationVilla.Local(position);
        foreach (var entry in room)
        {
            var peer = entry.Value;
            if (entry.Key == connectionId || Ghost || !IsLive(peer) || peer.ghost || peer.drive == null) continue;
            if (Mathf.Abs(peer.x - spot.x) < 1.85f && Mathf.Abs(peer.y - spot.y) < 2f &&
                Mathf.Abs(peer.z - spot.z) < 4.9f) return true;
        }
        return false;
    }

    private bool Driving => walker != null && !walker.IsOnFoot && localCar != null &&
        transition != null && !transition.InVilla && InFleet(SelectedVehicle);

    private void Update()
    {
        if (Active != this) return;
        double now = Now;
        bool driving = Driving;
        PollRequests(now, driving);
        UpdateTrialBoard();
        PrunePlayers(false);
        Vector3 viewPosition = walker != null && walker.IsOnFoot && walker.PlayerTransform != null
            ? walker.PlayerTransform.position : (localCar != null ? localCar.position : transform.position);
        long serverNow = ServerNow;
        float elapsed = (float)(now - previousFrame);
        previousFrame = now;
        foreach (var player in players.Values) player.Animate(elapsed, serverNow);
        if (now >= nextDetail)
        {
            nextDetail = now + .15;
            if(viewCamera==null)viewCamera=Camera.main;
            if(viewCamera!=null)GeometryUtility.CalculateFrustumPlanes(viewCamera,viewPlanes);
            details.Clear();
            foreach (var player in players.Values)
                if (player.RankDetail(viewPosition,NeonMultiplayerPerformance.Enabled&&viewCamera!=null?viewPlanes:null)) details.Add(player);
            details.Sort((a, b) => a.DetailPriority.CompareTo(b.DetailPriority));
            int quality = QualitySettings.GetQualityLevel();
            int budget = quality <= 2 ? 2 : quality <= 4 ? 3 : 4;
            int cars=0,people=0,peopleBudget=quality<=2?8:12;
            foreach(var player in details)
                if(player.IsDriving?cars++<budget:people++<peopleBudget)player.WantDetail=true;
        }
        foreach (var player in players.Values) player.Present(viewPosition, now);

        if (refresh == null && now >= session.RefreshAt && now >= nextRefresh &&
            !string.IsNullOrEmpty(session.refreshToken))
        {
            refresh = NeonFirebaseAuth.RefreshRequest(apiKey, session);
            refresh.SendWebRequest();
        }
        if (read == null && now >= nextRead)
        {
            read = ReadRoom();
            readStarted = now;
            read.SendWebRequest();
        }
        if (write != null || now < nextWrite || walker == null) return;
        // Sample at the send rate even if the player hasn't moved. This also
        // avoids allocating and comparing a pose every rendered frame at idle.
        nextWrite = now + (driving ? .085 : .18);
        Peer sample;
        if (driving)
        {
            sample = Capture(localCar.position, localCar.rotation.eulerAngles.y, SelectedVehicle);
            sample.drive = DrivePose.FromBody(localCar);
            if (!ValidDrive(sample)) return;
        }
        else
        {
            Transform pose = walker.PlayerTransform;
            if (pose == null) return;
            sample = Capture(pose.position, pose.eulerAngles.y);
            if (!ValidPosition(sample)) return;
        }
        if (sentPose != null && now - lastWrite < (driving ? .34 : 3) && SamePose(sentPose, sample)) return;
        pendingPose = sample;
        write = Publish(sample);
        writeStarted = now;
        write.SendWebRequest();
    }

    private static bool SamePose(Peer previous, Peer current)
    {
        if (previous.vehicle != current.vehicle || previous.ghost != current.ghost || previous.appearance != current.appearance ||
            (previous.drive == null) != (current.drive == null) ||
            (previous.WorldPosition - current.WorldPosition).sqrMagnitude >= .0016f ||
            Quaternion.Angle(previous.WorldRotation, current.WorldRotation) >= 2f) return false;
        return current.drive == null || (previous.drive.Velocity - current.drive.Velocity).sqrMagnitude < .09f;
    }

    private void PollRequests(double now, bool driving)
    {
        if (refresh != null && refresh.isDone)
        {
            using var completed = refresh;
            refresh = null;
            if (!NeonFirebaseAuth.ApplyRefresh(completed, session)) nextRefresh = now + 10;
        }
        if (read != null && read.isDone)
        {
            using var completed = read;
            read = null;
            long profileStart = FpsProbeCertificate != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            bool ok = completed.result == UnityWebRequest.Result.Success && TryReadRoom(completed);
            // Request latency consumes the interval rather than being added
            // on top. A slow request still never overlaps another read.
            nextRead = ok ? Math.Max(now + .02, readStarted + (driving ? .105 : .24)) : now + 1;
            if (ok)
            {
                lastRead = now;
                SyncPlayers();
                if (profileStart != 0)
                {
                    FpsProbeReads++;
                    FpsProbeBytes += (long)completed.downloadedBytes;
                    FpsProbeReadCpuMs += (System.Diagnostics.Stopwatch.GetTimestamp() - profileStart) *
                        (1000.0 / System.Diagnostics.Stopwatch.Frequency);
                }
            }
        }
        if (write != null && write.isDone)
        {
            using var completed = write;
            write = null;
            bool ok = completed.result == UnityWebRequest.Result.Success && SyncClock(completed, writeStarted);
            lastWriteStatus = completed.responseCode;
            if (!ok) nextWrite = now + 1;
            if (ok)
            {
                lastWrite = now;
                sentPose = pendingPose;
                if (FpsProbeCertificate != null) FpsProbeWrites++;
            }
            pendingPose = null;
        }
    }

    internal IEnumerator Leave()
    {
        double deadline = Now + 3;
        while (Active == this && pendingTrialBest != null && Now < deadline) yield return null;
        ClearPlayers();
        Abort(ref trialListRequest);
        Abort(ref trialSubmitRequest);
        Abort(ref read);
        Abort(ref refresh);
        if (write != null)
        {
            while (!write.isDone) yield return null;
            write.Dispose();
            write = null;
        }
        if (!published) yield break;
        published = false;
        using var request = Request(UnityWebRequest.kHttpVerbDELETE, Room + "/" + connectionId);
        request.timeout = 3;
        connectingRequest = request;
        yield return request.SendWebRequest();
        connectingRequest = null;
    }

    private Peer Capture(Vector3 position, float yaw, string vehicle = "")
    {
        Vector3 local = NeonMeditationVilla.Local(position);
        yaw = Mathf.Repeat(yaw, 360f);
        return new Peer { uid = session.localId, name = driver, vehicle = vehicle, ghost = Ghost,
            appearance = vehicle.Length != 0 && tuning != null && tuning.VehicleId == vehicle ? tuning.OnlineAppearance : 0,
            x = local.x, y = local.y, z = local.z, yaw = yaw < 360f ? yaw : 0 };
    }

    private UnityWebRequest Publish(Peer pose)
    {
        // Older clients and the lobby rules accept the same walking packet.
        // Omit the optional drive member entirely until the driver is outside.
        using var stream = new MemoryStream();
        poseSerializer ??= new DataContractJsonSerializer(typeof(Peer));
        poseSerializer.WriteObject(stream, pose);
        string json = Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
        // Firebase replaces this value before validation and returns its server time.
        const string timeField = "\"updatedAt\":0";
        json = json.Replace(timeField, "\"updatedAt\":{\".sv\":\"timestamp\"}");
        return Request(UnityWebRequest.kHttpVerbPUT, Room + "/" + connectionId, json);
    }

    private UnityWebRequest ReadRoom()
    {
        return Request(UnityWebRequest.kHttpVerbGET, Room, query: "&orderBy=%22updatedAt%22&limitToLast=32&startAt=" +
            (ServerNow - LifetimeMs).ToString(CultureInfo.InvariantCulture));
    }

    private UnityWebRequest Request(string method, string path, string body = null, string query = "")
    {
        string url = databaseUrl + path + ".json?auth=" + Uri.EscapeDataString(session.idToken) + query;
        if (NeonFirebaseAuth.UsingEmulator) url += "&ns=demo-neon-district-default-rtdb";
        var request = new UnityWebRequest(url, method) { downloadHandler = new DownloadHandlerBuffer(), timeout = 6, redirectLimit = 0 };
        if (FpsProbeCertificate != null) request.certificateHandler = new NeonMultiplayerFpsProbe.LoopbackCertificate(FpsProbeCertificate);
        if (body != null)
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.SetRequestHeader("Content-Type", "application/json");
        }
        return request;
    }

    private bool SyncClock(UnityWebRequest request, double started)
    {
        try
        {
            var pose = JsonUtility.FromJson<Peer>(request.downloadHandler.text);
            if (pose == null || pose.updatedAt <= 0) return false;
            double now = Now;
            double estimate = pose.updatedAt - (started + now) * 500;
            if (!hasClock) { serverOffset = estimate; hasClock = true; }
            else if (now - started < .8)
            {
                // Estimate one-way time from the round trip. Slew rather
                // than resetting the clock on every HTTP response.
                double limit = (now - clockSample) * 45;
                double correction = (estimate - serverOffset) * .16;
                serverOffset += Math.Max(-limit, Math.Min(limit, correction));
            }
            clockSample = now;
            return true;
        }
        catch (ArgumentException) { return false; }
    }

    private bool TryReadRoom(UnityWebRequest request)
    {
        if(NeonMultiplayerPerformance.Enabled)
        {
            if(!fastRoomReader.TryRead(request.downloadHandler.text,out var next))return false;
            room=next;return true;
        }
        try
        {
            using var stream = new MemoryStream(request.downloadHandler.data, false);
            roomSerializer ??= new DataContractJsonSerializer(typeof(Dictionary<string, Peer>),
                new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
            room = roomSerializer.ReadObject(stream) as Dictionary<string, Peer> ?? new Dictionary<string, Peer>();
            return true;
        }
        catch (SerializationException) { return false; }
    }

    private static string ConnectionError(UnityWebRequest request)
    {
        if (request.responseCode == 401 || request.responseCode == 403)
            return "Firebase verweigert den Zugriff auf die Online-Villa. Prüfe die Datenbankregeln.";
        if (request.responseCode == 404) return "Die konfigurierte Firebase-Datenbank ist nicht verfügbar.";
        return "Verbindung zur Online-Villa fehlgeschlagen. Bitte versuche es erneut.";
    }

    private static bool InRange(float value, float limit) => value >= -limit && value <= limit;

    private static bool ValidPosition(Peer peer) =>
        InRange(peer.x, 12000) && peer.y >= -500 && peer.y <= 2500 && InRange(peer.z, 12000);

    private static bool ValidDrive(Peer peer) => peer.drive != null && peer.drive.Valid &&
        InFleet(peer.vehicle) && ValidPosition(peer);

    private bool IsLive(Peer peer) => peer != null && NeonRaceLeaderboard.ValidName(peer.name) &&
        peer.updatedAt > ServerNow - LifetimeMs && peer.updatedAt < ServerNow + 5000 &&
        peer.yaw >= 0 && peer.yaw < 360 &&
        (peer.drive == null ? ValidPosition(peer) : ValidDrive(peer));

    private void FixedUpdate()
    {
        if (Active != this || Ghost || !Driving || localChassis == null || !localChassis.enabled ||
            localCar.isKinematic || NeonWorldLoading.IsLoading) return;
        long serverNow = ServerNow;
        foreach (var player in players.Values)
            player.ApplyVehicleContact(localCar, localChassis, serverNow);
    }

    private void SyncPlayers()
    {
        long serverNow = ServerNow;
        foreach (var entry in room)
        {
            if (entry.Key == connectionId || !IsLive(entry.Value)) continue;
            if (!players.TryGetValue(entry.Key, out var player))
            {
                player = new NeonVillaRemotePlayer(entry.Value, serverNow);
                players.Add(entry.Key, player);
                nextDetail = 0;
            }
            else player.Receive(entry.Value, serverNow);
        }
        PrunePlayers(true);
    }

    private void PrunePlayers(bool snapshotReceived)
    {
        long cutoff = ServerNow - LifetimeMs;
        foreach (var entry in players)
            if (entry.Value.UpdatedAt <= cutoff ||
                (snapshotReceived && (!room.TryGetValue(entry.Key, out var peer) || !IsLive(peer))))
                expired.Add(entry.Key);
        foreach (string id in expired)
        {
            players[id].Dispose();
            players.Remove(id);
            nextDetail = 0;
        }
        expired.Clear();
    }

    private void ClearPlayers()
    {
        if (Active == this)
        {
            Active = null;
            NeonRankedClient.Disconnect();
            Application.runInBackground = previousRunInBackground;
        }
        foreach (var player in players.Values) player.Dispose();
        players.Clear();
        details.Clear();
    }

    internal bool TryGetFpsProbePeer(string id, out Vector3 position, out bool visible)
    {
        if (FpsProbeCertificate != null && players.TryGetValue(id, out var player))
        {
            position = player.FpsProbePosition;
            visible = player.IsVisible;
            return true;
        }
        position = default;
        visible = false;
        return false;
    }

    internal void CountFpsProbeVisuals(out int visible, out int detailed)
    {
        visible = detailed = 0;
        if (FpsProbeCertificate == null) return;
        foreach (var player in players.Values)
        {
            if (player.IsVisible) visible++;
            if (player.IsDetailed) detailed++;
        }
    }

    private void OnDestroy()
    {
        ClearPlayers();
        Abort(ref trialListRequest);
        Abort(ref trialSubmitRequest);
        Abort(ref read);
        Abort(ref write);
        Abort(ref refresh);
        Abort(ref connectingRequest);
    }

    private static void Abort(ref UnityWebRequest request)
    {
        if (request == null) return;
        request.Abort();
        request.Dispose();
        request = null;
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (Event.current.type != EventType.Repaint || Active != this || walker == null || walker.VehicleMenuOpen ||
            NeonPauseMenu.IsPaused || NeonWorldLoading.IsLoading) return;
        NeonGarageMenuTheme.Initialize();
        double now = Now;
        bool interrupted = now - Math.Min(lastRead, lastWrite) > 6;
        bool driving = Driving;
        string vehicle = SelectedVehicle;
        bool denied = lastWriteStatus == 401 || lastWriteStatus == 403;
        if (hudText == null || hudCount != RemoteCount || hudVehicle != vehicle || hudDriving != driving ||
            hudGhost != Ghost || hudInterrupted != interrupted || hudDenied != denied)
        {
            bool ferrariDenied = denied && driving && vehicle == "ferrari_laferrari";
            string status = ferrariDenied ? "LaFerrari abgelehnt · Fahrzeug wechseln" :
                denied ? "Online-Position wurde abgelehnt" :
                interrupted ? "Verbindung unterbrochen · neuer Versuch …" :
                (RemoteCount + 1) + " online" + (Ghost ? " · Geist" : "");
            string location = driving ? "MULTIPLAYER-FAHRT" : "VILLA STADTBLICK";
            hudText = location + "   ·   " + status +
                (ferrariDenied || string.IsNullOrEmpty(vehicle) ? "" : " · " + VillaVehicleSelection.DisplayName(vehicle));
            hudCount = RemoteCount; hudVehicle = vehicle; hudDriving = driving; hudGhost = Ghost;
            hudInterrupted = interrupted; hudDenied = denied;
        }
        var hud = new Rect(18, 18, 460, 35);
        NeonGarageMenuTheme.Fill(hud, NeonGarageMenuTheme.Paper);
        NeonGarageMenuTheme.Label(new Rect(30, 18, 440, 35), hudText, NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Ink);

        var camera = Camera.main;
        if (camera == null) return;
        if (nameStyle == null)
        {
            nameStyle = new GUIStyle(NeonGarageMenuTheme.Small) { alignment = TextAnchor.MiddleCenter };
            nameStyle.normal.textColor = NeonGarageMenuTheme.Ink;
        }
        foreach (var player in players.Values) player.DrawLabel(camera, nameStyle, now);
    }
}
