using System;
using System.IO;
using System.Text;
using UnityEngine;

public sealed partial class NeonSaveSystem
{
    private const int OnlineCheckpointVersion = 1;

    [Serializable]
    internal sealed class OnlineCheckpoint
    {
        public string vehicle;
        public bool ghost, onRoad, hasWaypoint;
        public Vector3 roadPosition;
        public float roadYaw;
        public Vector2 waypoint;
        public int waypointLevel;
        public VillaGarageTransition.SavedInteriorState interior;
    }

    private string OnlineCheckpointPath(string accountId)
    {
        if (string.IsNullOrEmpty(accountId)) throw new IOException("Online-Konto fehlt");
        return Path.Combine(Path.GetDirectoryName(PrimaryPath), "online-spielstaende", Hash(accountId) + ".json");
    }

    private void WriteOnlineCheckpoint(NeonVillaPresence online, Snapshot location)
    {
        CaptureWaypoint(location);
        var checkpoint = new OnlineCheckpoint
        {
            vehicle = location.activeVehicle,
            ghost = online.Ghost,
            onRoad = location.hasVehiclePosition,
            roadPosition = new Vector3(location.vehicleX, location.vehicleY, location.vehicleZ),
            roadYaw = location.vehicleYaw,
            interior = location.interior,
            hasWaypoint = location.hasWaypoint,
            waypoint = new Vector2(location.waypointX, location.waypointZ),
            waypointLevel = location.waypointLevel
        };
        if (!ValidOnlineCheckpoint(checkpoint)) throw new IOException("Ungültiger Online-Spielstand");
        string payload = JsonUtility.ToJson(checkpoint);
        var envelope = new Envelope { version = OnlineCheckpointVersion, payload = payload, sha256 = Hash(payload) };
        string path = OnlineCheckpointPath(online.AccountId);
        WriteCheckedFile(path, path + ".bak", JsonUtility.ToJson(envelope), file => ReadOnlineCheckpoint(file, out _));
    }

    internal bool TryReadOnlineCheckpoint(string accountId, out OnlineCheckpoint checkpoint)
    {
        checkpoint = null;
        if (IsDiagnosticRun || IsIsolatedTest() || string.IsNullOrEmpty(accountId)) return false;
        string path = OnlineCheckpointPath(accountId);
        return ReadOnlineCheckpoint(path, out checkpoint) || ReadOnlineCheckpoint(path + ".bak", out checkpoint);
    }

    private static bool ReadOnlineCheckpoint(string path, out OnlineCheckpoint checkpoint)
    {
        checkpoint = null;
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 32 * 1024) return false;
            var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(path, Encoding.UTF8));
            if (envelope == null || envelope.version != OnlineCheckpointVersion || string.IsNullOrEmpty(envelope.payload) ||
                envelope.sha256 != Hash(envelope.payload)) return false;
            var candidate = JsonUtility.FromJson<OnlineCheckpoint>(envelope.payload);
            if (!ValidOnlineCheckpoint(candidate)) return false;
            checkpoint = candidate;
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (ArgumentException) { return false; }
    }

    private static bool ValidOnlineCheckpoint(OnlineCheckpoint checkpoint)
    {
        if (checkpoint == null || !NeonVillaPresence.InFleet(checkpoint.vehicle) ||
            checkpoint.waypointLevel < 0 || checkpoint.waypointLevel > 2 ||
            (checkpoint.hasWaypoint && !SupportedWaypoint(checkpoint.waypoint.x, checkpoint.waypoint.y))) return false;
        if (!checkpoint.onRoad) return VillaGarageTransition.IsValidInteriorState(checkpoint.interior);
        Vector3 position = checkpoint.roadPosition;
        return SupportedOutsidePosition(position.x, position.z) && position.y >= -100f && position.y <= 2000f &&
            checkpoint.roadYaw >= 0f && checkpoint.roadYaw <= 360f;
    }
}
