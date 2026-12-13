#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using UnityEngine;

public sealed partial class NeonSaveSystem
{
    private static void SetOutsidePose(Snapshot data, Vector3 position, float yaw)
    {
        data.insideVilla = false;
        data.interior = null;
        data.hasVehiclePosition = true;
        data.vehicleX = position.x;
        data.vehicleY = position.y;
        data.vehicleZ = position.z;
        data.vehicleYaw = yaw;
    }

    private static NeonMissionJournal.State CopyPrologueJournal()
    {
        var current = NeonMissionJournal.Current;
        return JsonUtility.FromJson<NeonMissionJournal.State>(JsonUtility.ToJson(current));
    }

#if UNITY_EDITOR
    internal bool TryPreparePickupQa()
    {
        if (!IsIsolatedUiTest || !UnityEditor.SessionState.GetBool(NeonPrologueData.QaKey, false) ||
            !TryStartNewGame(out _) || !TryRead(PrimaryPath, out var data)) return false;
        data.journal.prologue = NeonPrologueData.Phase.Handoff;
        data.journal.prologuePlace = 1;
        SetOutsidePose(data, NeonPrologueData.WestSpawn, NeonPrologueData.WestYaw);
        WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data));
        return true;
    }
#endif

    private static bool ValidPrologueCredits(NeonPrologueData.Phase phase, int credits) =>
        phase == NeonPrologueData.Phase.Shopping ? credits == NeonPrologueData.Fee || credits == NeonPrologueData.LegacyFee : credits == 0;

    private static void MigratePrologueFee(Snapshot data, NeonGarageInventory inventory)
    {
        if (data.journal?.prologue != NeonPrologueData.Phase.Shopping || inventory.credits != NeonPrologueData.LegacyFee ||
            inventory.credits == NeonPrologueData.Fee) return;
        inventory.Earn(NeonPrologueData.Fee - inventory.credits);
        data.ownedVehiclesJson = JsonUtility.ToJson(inventory);
        var handoff = NeonPrologueData.Current?.handoff;
        if (handoff == null) return;
        var receipt = data.journal.lateShift?.messages?.Find(message => message.reactionId == handoff.id);
        if (receipt != null) receipt.text = handoff.text;
    }

    internal bool CommitPrologueAdvance(NeonPrologueData.Phase next, int place = 0)
    {
        var phase = NeonPrologueData.Stage;
        if (SessionGarage == null || IsIsolatedTest() || !SaveReady(out _) ||
            !NeonPrologueData.IsLoan(selection.ActiveVehicleId) || !NeonPrologueData.CanAdvance(phase, next) ||
            (next == NeonPrologueData.Phase.Handoff ? place is < 1 or > 2 : place != 0)) return false;
        try
        {
            var data = Capture();
            data.journal = CopyPrologueJournal();
            data.journal.prologue = next;
            data.journal.prologuePlace = place;
            var book = NeonPrologueData.Current;
            if (next == NeonPrologueData.Phase.Meeting) NeonPrologueData.Archive(data.journal, book.meeting);
            if (next == NeonPrologueData.Phase.Handoff) NeonPrologueData.Archive(data.journal, place == 1 ? book.win : book.second);
            var pose = NeonPrologueData.RestartPose(next);
            SetOutsidePose(data, pose.position, pose.rotation.eulerAngles.y);
            WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data));
            NeonMissionJournal.Restore(data.journal);
            return true;
        }
        catch (Exception error) { Debug.LogWarning(error.Message); return false; }
    }

    internal bool CommitPrologueHandoff()
    {
        if (SessionGarage == null || IsIsolatedTest() || !SaveReady(out _)) return false;
        if (NeonPrologueData.Stage == NeonPrologueData.Phase.Shopping) return true;
        if (NeonPrologueData.Stage is not (NeonPrologueData.Phase.Delivery or NeonPrologueData.Phase.Handoff) || selection.RaceSelectionActive ||
            !NeonPrologueData.IsLoan(selection.ActiveVehicleId) || !NeonPrologueData.AtHandoff(body.position, car.SpeedKmh) ||
            NeonPrologueData.Current == null) return false;
        try
        {
            var data = Capture();
            var inventory = JsonUtility.FromJson<NeonGarageInventory>(data.ownedVehiclesJson);
            if (inventory.vehicleIds.Count != 0 || inventory.credits != 0) return false;
            inventory.Earn(NeonPrologueData.Fee);
            data.ownedVehiclesJson = JsonUtility.ToJson(inventory);
            data.journal = CopyPrologueJournal();
            data.journal.prologue = NeonPrologueData.Phase.Shopping;
            NeonPrologueData.Archive(data.journal, NeonPrologueData.Current.handoff);
            SetOutsidePose(data, NeonUsedCarMarket.Lot.Exit.position, NeonUsedCarMarket.Lot.Exit.rotation.eulerAngles.y);
            WriteVerified(PrimaryPath, BackupPath, JsonUtility.ToJson(data));
            collection.AcceptPurchase(inventory);
            PlayerPrefs.SetString(OwnershipKey, data.ownedVehiclesJson);
            PlayerPrefs.Save();
            NeonMissionJournal.Restore(data.journal);
            return true;
        }
        catch (Exception error) { Debug.LogWarning(error.Message); return false; }
    }

    private static void FinishPrologueSnapshot(Snapshot data, string model)
    {
        data.activeVehicle = model;
        data.journal = CopyPrologueJournal();
        data.journal.prologue = NeonPrologueData.Phase.None;
        data.journal.prologueTutorial = data.journal.prologuePlace = 0;
        data.journal.introVehicleId = model;
        data.journal.introBmwStartMetres = PlayerPrefs.GetInt(NeonVehicleOdometer.KeyPrefix + model, 0);
        NeonPrologueData.Archive(data.journal, NeonPrologueData.Current.garage);
        SetOutsidePose(data, NeonUsedCarMarket.Lot.Exit.position, NeonUsedCarMarket.Lot.Exit.rotation.eulerAngles.y);
        var target = NeonFirstDrive.GarageDoor;
        data.hasWaypoint = true;
        data.waypointX = target.x;
        data.waypointZ = target.z;
        data.waypointLevel = 0;
    }
}
