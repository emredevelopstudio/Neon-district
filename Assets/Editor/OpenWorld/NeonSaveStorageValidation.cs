#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Isolated storage integrity test: unique temporary files under Projektmaterial,
// never the user's persistentDataPath or registry. Launch via -executeMethod.
public static class NeonSaveStorageValidation
{
    public static void Run()
    {
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Projektmaterial"));
        string stem = Path.Combine(directory, ".neon-save-validation-" + Guid.NewGuid().ToString("N"));
        string primary = stem + ".json", backup = primary + ".bak";
        string legacy = stem + ".legacy.json", waypoint = stem + ".waypoint.json";
        bool previousIsolation = SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        GameObject obj = null;
        bool passed = false;
        var type = typeof(NeonSaveSystem);
        var instanceSetter = type.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetSetMethod(true);
        var sessionFlag = type.GetField("sessionActive", BindingFlags.Static | BindingFlags.NonPublic);
        var pendingFlag = type.GetField("pendingWaypoint", BindingFlags.Static | BindingFlags.NonPublic);
        var pendingHasFlag = type.GetField("pendingHasWaypoint", BindingFlags.Static | BindingFlags.NonPublic);
        var pendingPosition = type.GetField("pendingWaypointPosition", BindingFlags.Static | BindingFlags.NonPublic);
        NeonSaveSystem previousInstance = NeonSaveSystem.Instance;
        object previousSession = sessionFlag?.GetValue(null), previousPending = pendingFlag?.GetValue(null);
        object previousHas = pendingHasFlag?.GetValue(null), previousPosition = pendingPosition?.GetValue(null);
        try
        {
            if (!Directory.Exists(directory)) throw new InvalidOperationException("Projektmaterial is unavailable");
            if (previousIsolation) throw new InvalidOperationException("Another isolated test is already active");
            if (EditorApplication.isPlayingOrWillChangePlaymode || previousInstance != null)
                throw new InvalidOperationException("A live game session is active");
            Check(instanceSetter != null && sessionFlag != null && pendingFlag != null && pendingHasFlag != null && pendingPosition != null,
                "static state fields unavailable");
            var write = type.GetMethod("WriteVerified", BindingFlags.Static | BindingFlags.NonPublic);
            var read = type.GetMethod("TryRead", BindingFlags.Static | BindingFlags.NonPublic);
            if (write == null || read == null) throw new InvalidOperationException("Storage methods unavailable");
            string first = Payload(false);
            string second = Payload(true);
            string nineGears = first.Replace(
                "\"key\":\"NeonDistrict.VehicleTuning.GearCount.bmw\",\"exists\":false,\"value\":0",
                "\"key\":\"NeonDistrict.VehicleTuning.GearCount.bmw\",\"exists\":true,\"value\":" + VehicleTuning.MaxGearCount);
            Check(nineGears != first, "maximum gear-count fixture did not change");
            write.Invoke(null, new object[] { primary, backup, nineGears });
            Check(Read(read, primary), "supported maximum gear count rejected");
            File.Delete(primary);
            // A version-1 file written before time-trial records were added
            // remains valid, and loading it must preserve a newer best time.
            write.Invoke(null, new object[] { legacy, legacy + ".bak", Payload(false, false) });
            Check(Read(read, legacy), "older version-1 snapshot rejected");
            write.Invoke(null, new object[] { waypoint, waypoint + ".bak", second });
            write.Invoke(null, new object[] { primary, backup, first });
            Check(Read(read, primary) && !File.Exists(backup), "first save");
            write.Invoke(null, new object[] { primary, backup, second });
            Check(Read(read, primary) && Read(read, backup), "replace and backup");
            string previousPrimary = File.ReadAllText(primary);
            write.Invoke(null, new object[] { primary, backup, first });
            Check(Read(read, primary) && Read(read, backup) && File.ReadAllText(backup) == previousPrimary,
                "repeated autosave did not update the last valid backup");
            write.Invoke(null, new object[] { primary, backup, second });
            string backupBefore = File.ReadAllText(backup);
            File.WriteAllText(primary, "damaged");
            Check(!Read(read, primary) && Read(read, backup), "corruption and fallback");
            write.Invoke(null, new object[] { primary, backup, first });
            Check(Read(read, primary) && File.ReadAllText(backup) == backupBefore, "corrupt primary did not overwrite valid backup");
            string beforeInvalid = File.ReadAllText(primary);
            bool rejected = false;
            try { write.Invoke(null, new object[] { primary, backup, "{}" }); } catch (TargetInvocationException) { rejected = true; }
            Check(rejected && File.ReadAllText(primary) == beforeInvalid && File.ReadAllText(backup) == backupBefore, "invalid payload preserved previous saves");
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            obj = new GameObject("temporary save isolation check");
            var save = obj.AddComponent<NeonSaveSystem>();
            // Awake is not called for ordinary MonoBehaviours in Edit Mode.
            // Bind only this temporary instance so RequestAutosave exercises
            // the same session path as a running scene.
            instanceSetter.Invoke(null, new object[] { save });
            Check(!save.HasValidSave && !save.TrySave(out _) && !save.TryLoad(out _), "test session blocks real save access");
            var dirtyFlag = type.GetField("dirty", BindingFlags.Instance | BindingFlags.NonPublic);
            Check(sessionFlag != null && dirtyFlag != null, "session test fields unavailable");
            save.BeginSession(); NeonSaveSystem.RequestAutosave();
            Check((bool)sessionFlag.GetValue(null) && (bool)dirtyFlag.GetValue(save), "active session did not queue autosave");
            save.EndSession();
            Check(!(bool)sessionFlag.GetValue(null) && !(bool)dirtyFlag.GetValue(save), "menu transition did not stop autosave");
            UnityEngine.Object.DestroyImmediate(obj);
            obj = new GameObject("temporary reloaded save isolation check");
            save = obj.AddComponent<NeonSaveSystem>();
            instanceSetter.Invoke(null, new object[] { save });
            Check(!(bool)sessionFlag.GetValue(null), "autosave resumed after main menu scene reload");
            var apply = type.GetMethod("ApplySnapshot", BindingFlags.Static | BindingFlags.NonPublic);
            Check(apply != null, "snapshot apply method unavailable");
            object[] readArgs = { primary, null };
            Check((bool)read.Invoke(null, readArgs), "snapshot could not be read back");
            const string legacyEngine = "NeonDistrict.VehicleTuning.Engine";
            NeonEditorTestPlayerPrefs.SetInt(legacyEngine, 3);
            NeonEditorTestPlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", "gtr");
            object[] applyArgs = { readArgs[1], false, null };
            Check((bool)apply.Invoke(null, applyArgs), "snapshot apply failed");
            Check(!NeonEditorTestPlayerPrefs.HasKey(legacyEngine) &&
                NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1") == "bmw", "confirmed state and absent-key restoration");
            Check(NeonSaveSystem.TryConsumeWaypoint(out bool hasWaypoint, out Vector2 p) && !hasWaypoint,
                "saved waypoint state not restored");
            object[] waypointReadArgs = { waypoint, null };
            Check((bool)read.Invoke(null, waypointReadArgs), "waypoint snapshot could not be read");
            object[] waypointApplyArgs = { waypointReadArgs[1], false, null };
            Check((bool)apply.Invoke(null, waypointApplyArgs), "waypoint snapshot restore failed");
            var captureWaypoint = type.GetMethod("CaptureWaypoint", BindingFlags.Static | BindingFlags.NonPublic);
            Type snapshotType = type.GetNestedType("Snapshot", BindingFlags.NonPublic);
            Check(captureWaypoint != null && snapshotType != null, "waypoint capture unavailable");
            object nextSnapshot = Activator.CreateInstance(snapshotType, true);
            captureWaypoint.Invoke(null, new[] { nextSnapshot });
            Check((bool)snapshotType.GetField("hasWaypoint").GetValue(nextSnapshot) &&
                (float)snapshotType.GetField("waypointX").GetValue(nextSnapshot) == 45f &&
                (float)snapshotType.GetField("waypointZ").GetValue(nextSnapshot) == 12f,
                "pending waypoint lost before map initialization");
            NeonEditorTestPlayerPrefs.SetInt(NeonSaveSystem.TrialBestKey, 54321);
            string ringRecord = NeonRingSession.RecordPrefix + "bmw.lap";
            NeonEditorTestPlayerPrefs.SetInt(ringRecord, 67890);
            object[] legacyReadArgs = { legacy, null };
            Check((bool)read.Invoke(null, legacyReadArgs), "older version-1 snapshot could not be read");
            var lockablePoint = Array.Find(NeonFastTravelPoints.All, point => !point.AlwaysUnlocked);
            Check(lockablePoint != null, "no lockable fast-travel destination available for save test");
            string travelKey = lockablePoint.Key;
            NeonEditorTestPlayerPrefs.SetInt(travelKey, 1);
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1.bmw.25", 1);
            NeonEditorTestPlayerPrefs.SetInt(GarageVehicleCollection.Gt3RsGrantKey, 1);
            object[] legacyApplyArgs = { legacyReadArgs[1], false, null };
            Check((bool)apply.Invoke(null, legacyApplyArgs) && NeonEditorTestPlayerPrefs.GetInt(NeonSaveSystem.TrialBestKey) == 54321,
                "older snapshot did not preserve existing time-trial best");
            Check(NeonEditorTestPlayerPrefs.GetInt(ringRecord) == 67890, "older save erased the later Ring record");
            Check(!NeonEditorTestPlayerPrefs.HasKey(travelKey), "older save inherited a later fast-travel unlock");
            Check(!NeonEditorTestPlayerPrefs.HasKey("NeonDistrict.Workshop.Profile.v1.bmw.25"), "older save inherited a later drivetrain");
            if (Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(GarageVehicleCollection.Gt3RsId)) != null)
            {
                Check(NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.OwnedVehicles.v1").Contains(GarageVehicleCollection.Gt3RsId),
                    "old checkpoint did not receive the GT3 after its prior grant");
                string soldPayload = Payload(false).Replace("\"version\":1,", "\"version\":1,\"porscheGt3Rs992GrantApplied\":true,");
                write.Invoke(null, new object[] { waypoint, waypoint + ".bak", soldPayload });
                object[] soldRead = { waypoint, null };
                Check((bool)read.Invoke(null, soldRead), "post-grant checkpoint rejected");
                object[] soldApply = { soldRead[1], false, null };
                NeonEditorTestPlayerPrefs.DeleteKey(GarageVehicleCollection.Gt3RsGrantKey);
                Check((bool)apply.Invoke(null, soldApply) &&
                    !NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.OwnedVehicles.v1").Contains(GarageVehicleCollection.Gt3RsId) &&
                    NeonEditorTestPlayerPrefs.GetInt(GarageVehicleCollection.Gt3RsGrantKey, 0) == 1,
                    "post-grant checkpoint unexpectedly restored a sold GT3");
            }
            string withTravel = Payload(false).Replace("\"integers\":[", "\"integers\":[{\"key\":\"" + travelKey + "\",\"exists\":true,\"value\":1},");
            write.Invoke(null, new object[] { waypoint, waypoint + ".bak", withTravel });
            object[] travelRead = { waypoint, null };
            Check((bool)read.Invoke(null, travelRead), "fast-travel snapshot rejected");
            object[] travelApply = { travelRead[1], false, null };
            Check((bool)apply.Invoke(null, travelApply) && NeonEditorTestPlayerPrefs.GetInt(travelKey, 0) == 1,
                "fast-travel unlock was not restored");
            string extendedEntries = "{\"key\":\"NeonDistrict.Workshop.Profile.v1.bmw.25\",\"exists\":true,\"value\":1}," +
                "{\"key\":\"NeonDistrict.Workshop.Profile.v1.bmw.powertrainBaseline\",\"exists\":true,\"value\":12600}," +
                "{\"key\":\"NeonDistrict.VehicleTuning.TurboWhistle.bmw\",\"exists\":true,\"value\":1}," +
                "{\"key\":\"NeonDistrict.NeonRidge.v1.bmw.lap\",\"exists\":true,\"value\":1234},";
            string extendedV1 = Payload(false).Replace("\"integers\":[", "\"integers\":[" + extendedEntries);
            write.Invoke(null, new object[] { waypoint, waypoint + ".bak", extendedV1 });
            object[] extendedRead = { waypoint, null };
            Check((bool)read.Invoke(null, extendedRead), "extended version-1 snapshot rejected");
            object[] extendedApply = { extendedRead[1], false, null };
            Check((bool)apply.Invoke(null, extendedApply) &&
                NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.Workshop.Profile.v1.bmw.25") == 1 &&
                NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.Workshop.Profile.v1.bmw.powertrainBaseline") == 12600 &&
                NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.VehicleTuning.TurboWhistle.bmw") == 1 &&
                NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.NeonRidge.v1.bmw.lap") == 1234,
                "extended version-1 vehicle data not restored");
            // The released catalogue retires F22; old save files must still load,
            // and existing preferences for the removed car must not be erased.
            string retired = Payload(false).Replace("bmw", "bmw_m240i_f22");
            write.Invoke(null, new object[] { waypoint, waypoint + ".bak", retired });
            object[] retiredRead = { waypoint, null };
            Check((bool)read.Invoke(null, retiredRead), "retired F22 save rejected");
            const string retiredPaint = "NeonDistrict.Workshop.Profile.v1.bmw_m240i_f22.0";
            NeonEditorTestPlayerPrefs.SetInt(retiredPaint, 6);
            object[] retiredApply = { retiredRead[1], false, null };
            Check((bool)apply.Invoke(null, retiredApply) &&
                NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1") == "bmw" &&
                !NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.OwnedVehicles.v1").Contains("bmw_m240i_f22") &&
                NeonEditorTestPlayerPrefs.GetInt(retiredPaint) == 6,
                "retired F22 migration or preference preservation failed");
            string version2 = Payload(false).Replace("\"version\":1", "\"version\":2");
            version2 = version2.Substring(0, version2.Length - 1) + ",\"hasVehiclePosition\":true,\"vehicleX\":250,\"vehicleY\":0.8,\"vehicleZ\":100,\"vehicleYaw\":90}";
            write.Invoke(null, new object[] { waypoint, waypoint + ".bak", version2 });
            object[] positionRead = { waypoint, null };
            Check((bool)read.Invoke(null, positionRead), "version-2 checkpoint rejected");
            object[] positionApply = { positionRead[1], false, null };
            Check((bool)apply.Invoke(null, positionApply), "version-2 apply failed");
            var consumePosition = type.GetMethod("TryConsumeVehiclePosition", BindingFlags.Static | BindingFlags.NonPublic);
            Check(consumePosition != null, "position consume method unavailable");
            object[] pose = { Vector3.zero, Quaternion.identity };
            Check((bool)consumePosition.Invoke(null, pose) &&
                Vector3.Distance((Vector3)pose[0], new Vector3(250f, .8f, 100f)) < .01f &&
                Mathf.Abs(Mathf.DeltaAngle(((Quaternion)pose[1]).eulerAngles.y, 90f)) < .01f,
                "version-2 position not restored");
            string invalidPosition = version2.Replace("\"vehicleX\":250", "\"vehicleX\":6000");
            bool invalidPositionRejected = false;
            try { write.Invoke(null, new object[] { waypoint, waypoint + ".bak", invalidPosition }); }
            catch (TargetInvocationException) { invalidPositionRejected = true; }
            Check(invalidPositionRejected && Read(read, waypoint), "invalid position damaged the valid save");
            string version3 = Payload(false).Replace("\"version\":1", "\"version\":3");
            version3 = version3.Replace("\"integers\":[", "\"integers\":[{\"key\":\"" + ringRecord + "\",\"exists\":true,\"value\":45678},");
            version3 = version3.Substring(0, version3.Length - 1) + ",\"insideVilla\":true,\"waypointLevel\":2,\"interior\":{\"carPosition\":{\"x\":-8,\"y\":1000.8,\"z\":-7},\"carYaw\":0,\"onFoot\":true,\"playerPosition\":{\"x\":0,\"y\":1000.06,\"z\":20},\"playerYaw\":180}}";
            write.Invoke(null, new object[] { waypoint, waypoint + ".bak", version3 });
            object[] interiorRead = { waypoint, null };
            Check((bool)read.Invoke(null, interiorRead), "version-3 interior rejected");
            object[] interiorApply = { interiorRead[1], false, null };
            Check((bool)apply.Invoke(null, interiorApply), "version-3 interior apply failed");
            Check(NeonEditorTestPlayerPrefs.GetInt(ringRecord) == 45678, "Ring record was not restored");
            var consumeInterior = type.GetMethod("TryConsumeInteriorState", BindingFlags.Static | BindingFlags.NonPublic);
            object[] interiorArgs = { null };
            Check(consumeInterior != null && (bool)consumeInterior.Invoke(null, interiorArgs), "interior state not restored");
            var restoredInterior = interiorArgs[0] as VillaGarageTransition.SavedInteriorState;
            Check(restoredInterior != null && restoredInterior.onFoot && Mathf.Abs(restoredInterior.playerPosition.z - 20f) < .01f,
                "interior values changed");
            Check(NeonSaveSystem.TryConsumeWaypoint(out _, out _, out int savedLevel) && savedLevel == 2, "waypoint level lost");
            string badInterior = version3.Replace("\"y\":1000.8", "\"y\":500");
            bool badInteriorRejected = false;
            try { write.Invoke(null, new object[] { waypoint, waypoint + ".bak", badInterior }); }
            catch (TargetInvocationException) { badInteriorRejected = true; }
            Check(badInteriorRejected && Read(read, waypoint), "invalid interior damaged a valid save");
            const int height = NeonTuningProfile.RideHeightCategory;
            string heightKey = NeonTuningProfile.LevelKey("bmw", height);
            string oldHeightKey = "NeonDistrict.Workshop.Profile.v1.bmw.9";
            NeonEditorTestPlayerPrefs.SetInt(oldHeightKey, 2);
            Check(NeonTuningProfile.ReadSavedLevels("bmw")[height] == NeonTuningProfile.DefaultRideHeightLevel,
                "legacy workshop height overrode the new default");
            string customHeight = version3.Replace("\"version\":3", "\"version\":5").Replace(
                "\"" + oldHeightKey + "\",\"exists\":false,\"value\":0",
                "\"" + heightKey + "\",\"exists\":true,\"value\":5");
            write.Invoke(null, new object[] { waypoint, waypoint + ".bak", customHeight });
            object[] heightRead = { waypoint, null };
            Check((bool)read.Invoke(null, heightRead) &&
                (bool)apply.Invoke(null, new[] { heightRead[1], (object)false, null }) &&
                NeonTuningProfile.ReadSavedLevels("bmw")[height] == 5, "saved new ride height was not restored");
            Check((bool)apply.Invoke(null, interiorApply) && NeonTuningProfile.ReadSavedLevels("bmw")[height] == 5,
                "loading an older save erased the user's new adjustment");
            Debug.Log("SAVE STORAGE PASS: roundtrip, atomic replacement/backup, corrupt-primary fallback, invalid-write protection, older v1 compatibility, menu session/scene reload autosave guard, isolated-session guard and confirmed-state restore in memory; no real user files or PlayerPrefs touched");
            passed = true;
        }
        catch (Exception ex) { Debug.LogError("SAVE STORAGE FAIL: " + ex); }
        finally
        {
            if (obj != null) UnityEngine.Object.DestroyImmediate(obj);
            if (instanceSetter != null) instanceSetter.Invoke(null, new object[] { previousInstance });
            if (sessionFlag != null && previousSession != null) sessionFlag.SetValue(null, previousSession);
            if (pendingFlag != null && previousPending != null) pendingFlag.SetValue(null, previousPending);
            if (pendingHasFlag != null && previousHas != null) pendingHasFlag.SetValue(null, previousHas);
            if (pendingPosition != null && previousPosition != null) pendingPosition.SetValue(null, previousPosition);
            if (!previousIsolation) NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, previousIsolation);
            try
            {
                if (File.Exists(primary)) File.Delete(primary);
                if (File.Exists(backup)) File.Delete(backup);
                if (File.Exists(legacy)) File.Delete(legacy);
                if (File.Exists(legacy + ".bak")) File.Delete(legacy + ".bak");
                if (File.Exists(waypoint)) File.Delete(waypoint);
                if (File.Exists(waypoint + ".bak")) File.Delete(waypoint + ".bak");
            }
            catch (Exception ex) { passed = false; Debug.LogError("SAVE STORAGE cleanup failed: " + ex.Message); }
        }
        Finish(passed);
    }
    private static string Payload(bool waypoint, bool includeTrial = true)
    {
        var entries = new StringBuilder();
        Action<string> add = key => { if (entries.Length > 0) entries.Append(','); entries.Append("{\"key\":\"").Append(key).Append("\",\"exists\":false,\"value\":0}"); };
        for (int i = 0; i < 25; i++) add("NeonDistrict.Workshop.Profile.v1.bmw." + i);
        foreach (string key in new[] { "Nitro.bmw", "GearCount.bmw", "PopAndBang.bmw", "Engine", "Transmission", "Tires", "Nitro" })
            add("NeonDistrict.VehicleTuning." + key);
        if (includeTrial) add(NeonSaveSystem.TrialBestKey);
        return "{\"version\":1,\"ownedVehiclesJson\":\"{\\\"vehicleIds\\\":[\\\"bmw\\\"]}\",\"activeVehicle\":\"bmw\",\"integers\":[" + entries + "],\"hasWaypoint\":" + (waypoint ? "true" : "false") + ",\"waypointX\":45,\"waypointZ\":12}";
    }
    private static bool Read(MethodInfo read, string path)
    { object[] args = { path, null }; return (bool)read.Invoke(null, args); }
    private static void Check(bool ok, string detail) { if (!ok) throw new InvalidOperationException(detail); }
    private static void Finish(bool pass) { EditorApplication.Exit(pass ? 0 : 1); }
}
#endif
