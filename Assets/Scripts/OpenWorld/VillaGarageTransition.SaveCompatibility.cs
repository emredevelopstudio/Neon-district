using UnityEngine;

public sealed partial class VillaGarageTransition
{
    // Garage bay geometry has changed since older version-3 snapshots. A
    // valid checkpoint must not become unloadable because its previous bay
    // is now occupied. Reuse the safe assigned bay created by EnterVilla.
    public bool TryRestoreChangedGarageLayout(SavedInteriorState saved)
    {
        saved=NeonExactPoiLayout.MigrateInterior(saved);
        if (!IsValidInteriorState(saved) || InMeditation || !InVilla || walker == null || !walker.IsOnFoot ||
            body == null || ActiveInteriorRoot == null || ActiveInteriorFloor == null) return false;
        var selection = GetComponent<VillaVehicleSelection>();
        if (selection == null || !selection.TryGetActiveParkingPose(out Vector3 position, out Quaternion rotation)) return false;
        if (saved.hasPassageDoorState)
        {
            var door = interior != null ? interior.GetComponent<NeonVillaDoor>() : null;
            if (door == null || !door.RestoreSavedPose(saved.passageDoorOpen, saved.passageDoorAngle)) return false;
        }
        MoveCar(position, rotation);
        if (saved.onFoot)
        {
            Vector3 foot = VillaInteriorEnvironment.ResolvePreviousLobbyFootPosition(saved.playerPosition);
            if (!walker.TryRestoreVillaFootPose(foot, Quaternion.Euler(0, saved.playerYaw, 0), ActiveInteriorRoot) &&
                !walker.TryRestoreVillaFootPose(VillaInteriorEnvironment.HouseSpawn, VillaInteriorEnvironment.WorldRotation, ActiveInteriorRoot)) return false;
        }
        else if (!walker.TryRestoreSeatedInGarage()) return false;
        if (!TryCaptureInteriorState(out _)) return false;
        Debug.LogWarning("SAVE RESTORE: previous garage pose no longer available; restored the saved vehicle at its current assigned safe bay.");
        return true;
    }
}
