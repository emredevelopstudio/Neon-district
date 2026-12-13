#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
#if UNITY_EDITOR
using System.IO;
#endif
using UnityEngine;

public sealed partial class NeonSaveSystem
{
    internal bool TryPrepareCustomerDeliveryCheckpoint(Pose departure, out Pose checkpoint)
    {
        checkpoint = departure;
        if (LocalGarage == null || IsIsolatedTest() || !SaveReady(out _) || selection.RaceSelectionActive ||
            collection.GetOwnedVehicle(selection.ActiveVehicleId) == null) return false;
        if (TryGetRoadCheckpoint(out Pose parked)) checkpoint = parked;
        return true;
    }

    internal bool AwardCustomerDelivery(NeonCustomerDeliveryController delivery, Pose handoff, out int credits)
    {
        credits = 0;
        if (LocalGarage == null || IsIsolatedTest() || !SaveReady(out _) || delivery == null || !delivery.CanSettle(handoff)) return false;
        try
        {
            var data = Capture();
            var inventory = JsonUtility.FromJson<NeonGarageInventory>(data.ownedVehiclesJson);
            int reward = NeonPlayerPropertyCatalog.AddEventBonus(delivery.Order.BaseReward(delivery.Condition));
            WriteEventSettlement(data, inventory, reward, outside: handoff);
            PlayerPrefs.Save();
            credits = reward;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("Customer delivery: " + error.Message);
            return false;
        }
    }

#if UNITY_EDITOR
    internal static void WriteCustomerDeliveryQaSave(string source, string path, bool market = false)
    {
        if (!IsIsolatedUiTest || !UnityEditor.SessionState.GetBool(NeonCustomerDeliveryData.QaSessionKey, false) ||
            path != UnityEditor.SessionState.GetString("NeonDistrict.MapUi.SavePath", "") ||
            File.Exists(path) || File.Exists(path + ".bak"))
            throw new InvalidOperationException("Customer delivery QA requires an unused isolated save path.");
        if (!TryRead(source, out var data) || data.journal?.prologue is not (null or NeonPrologueData.Phase.None) ||
            NeonCustomerDeliveryData.Current == null)
            throw new InvalidOperationException("Customer delivery QA requires a valid post-prologue fixture and catalogue.");

        var departure = market ? NeonDealerTestDrive.Departure : NeonCustomerDeliveryData.Current.Departure;
        SetOutsidePose(data, departure.position, departure.rotation.eulerAngles.y);
        data.hasWaypoint = false;
        data.poiLayoutRevision = NeonExactPoiLayout.ActiveRevision;
        WriteVerified(path, path + ".bak", JsonUtility.ToJson(data));
    }
#endif
}
