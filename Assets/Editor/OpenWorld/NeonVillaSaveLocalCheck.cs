#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonVillaSaveLocalCheck
{
    private const string Running = "NeonDistrict.VillaSaveLocalCheck";
    static NeonVillaSaveLocalCheck() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity", OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (SessionState.GetBool(Running, false) && state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Villa save local check").AddComponent<NeonVillaSaveLocalRunner>();
    }
    internal static void Finish(bool passed, string message)
    {
        Debug.Log("VILLA SAVE LOCAL " + (passed ? "PASS: " : "FAIL: ") + message);
        SessionState.SetBool(Running, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory(); EditorApplication.Exit(passed ? 0 : 1);
    }
}
public sealed class NeonVillaSaveLocalRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        for (int i = 0; i < 10; i++) yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>();
        var villa = car != null ? car.GetComponent<VillaGarageTransition>() : null;
        var walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
        var save = FindFirstObjectByType<NeonSaveSystem>();
        if (villa == null || walker == null || save == null || !villa.EnterVilla())
        { NeonVillaSaveLocalCheck.Finish(false, "villa entry unavailable"); yield break; }
        Vector3 foot = VillaInteriorEnvironment.HouseSpawn + Vector3.right;
        if (!walker.TryRestoreVillaFootPose(foot, Quaternion.Euler(0f, 90f, 0f), VillaInteriorEnvironment.EnsureCreated().transform))
        { NeonVillaSaveLocalCheck.Finish(false, "test foot position unavailable"); yield break; }
        var interiorDoor = VillaInteriorEnvironment.EnsureCreated().GetComponent<NeonVillaDoor>();
        var exteriorDoor = NeonExteriorGarageDoor.EnsureCreated();
        if (interiorDoor == null || exteriorDoor == null)
        { NeonVillaSaveLocalCheck.Finish(false, "door test setup unavailable: interior=" + (interiorDoor != null) + ", exterior=" + (exteriorDoor != null)); yield break; }
        float expectedDoorAngle = -90f;
        if (!interiorDoor.RestoreSavedPose(true, expectedDoorAngle))
        {
            expectedDoorAngle = 90f;
            if (!interiorDoor.RestoreSavedPose(true, expectedDoorAngle))
            { NeonVillaSaveLocalCheck.Finish(false, "no collision-free open door pose"); yield break; }
        }
        exteriorDoor.RequestOpen();
        if (!villa.TryCaptureInteriorState(out var original) || !original.onFoot)
        { NeonVillaSaveLocalCheck.Finish(false, "capture failed"); yield break; }
        walker.PlayerTransform.position = foot + Vector3.up * 2f;
        Physics.SyncTransforms();
        if (villa.TryCaptureInteriorState(out _) || !walker.TryRestoreVillaFootPose(foot, Quaternion.Euler(0f, 90f, 0f), VillaInteriorEnvironment.EnsureCreated().transform))
        { NeonVillaSaveLocalCheck.Finish(false, "unsupported foot pose accepted"); yield break; }
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        var type = typeof(NeonSaveSystem);
        var capture = type.GetMethod("Capture", instance); var write = type.GetMethod("WriteVerified", statics);
        var read = type.GetMethod("TryRead", statics); var apply = type.GetMethod("ApplySnapshot", statics);
        var consume = type.GetMethod("TryConsumeInteriorState", statics);
        string path = Path.Combine(Application.dataPath, "..", "Projektmaterial", ".villa-save-check-" + Guid.NewGuid().ToString("N") + ".json");
        bool loaded = false; object[] state = { null };
        try
        {
            object snapshot = capture.Invoke(save, null);
            interiorDoor.RestoreSavedPose(false, 0f); exteriorDoor.Toggle();
            write.Invoke(null, new object[] { path, path + ".bak", JsonUtility.ToJson(snapshot) });
            object[] readArgs = { path, null };
            if ((bool)read.Invoke(null, readArgs))
            {
                object[] applyArgs = { readArgs[1], false, null };
                loaded = (bool)apply.Invoke(null, applyArgs) && (bool)consume.Invoke(null, state);
            }
        }
        finally { if (File.Exists(path)) File.Delete(path); if (File.Exists(path + ".bak")) File.Delete(path + ".bak"); }
        var consumeDoor = type.GetMethod("TryConsumeDoorState", statics);
        object[] doorState = { false };
        if (!loaded || consumeDoor == null || !(bool)consumeDoor.Invoke(null, doorState) || !(bool)doorState[0] ||
            !exteriorDoor.PrepareOpenForLoad() || !exteriorDoor.IsFullyOpen || !(state[0] is VillaGarageTransition.SavedInteriorState restored) ||
            !walker.TryRestoreVillaFootPose(VillaInteriorEnvironment.HouseSpawn, Quaternion.identity, VillaInteriorEnvironment.EnsureCreated().transform) ||
            !villa.TryRestoreInteriorState(restored) || !walker.IsOnFoot || Vector3.Distance(walker.PlayerTransform.position, foot) > .1f ||
            !interiorDoor.IsOpen || Mathf.Abs(interiorDoor.SavedTargetAngle - expectedDoorAngle) > .01f || !exteriorDoor.RequestedOpen)
        { NeonVillaSaveLocalCheck.Finish(false, "on-foot interior save/load failed"); yield break; }
        // Pre-remodel saves in the old central passage or newly partitioned
        // rear space are brought to a supported, accessible lower lobby.
        foreach(var oldLocal in new[]{new Vector3(0f,.12f,14.1f),new Vector3(0f,.12f,27f)})
        {
            restored.playerPosition=VillaInteriorEnvironment.LocalToWorld(oldLocal);
            if (!villa.TryRestoreInteriorState(restored) || !walker.IsOnFoot)
            { NeonVillaSaveLocalCheck.Finish(false, "old lobby foot position failed"); yield break; }
            Vector3 actual=VillaInteriorEnvironment.WorldToLocal(walker.PlayerTransform.position);
            if (oldLocal.z>24f ? actual.z>24f : actual.z<14.5f)
            { NeonVillaSaveLocalCheck.Finish(false, "old lobby foot position not relocated safely"); yield break; }
        }
        // An old tread position is intentionally unsupported after the new
        // measured staircase; it must restore to the safe house spawn.
        restored.playerPosition=VillaInteriorEnvironment.LocalToWorld(new Vector3(4.8f,1.79f,17.56f));
        if (!villa.TryRestoreInteriorState(restored) || !walker.IsOnFoot ||
            Vector3.Distance(walker.PlayerTransform.position,VillaInteriorEnvironment.HouseSpawn)>.2f)
        { NeonVillaSaveLocalCheck.Finish(false,"old staircase position did not use safe spawn"); yield break; }
        restored.onFoot = false;
        if (!villa.TryRestoreInteriorState(restored) || walker.IsOnFoot || !villa.TryCaptureInteriorState(out var driving) || driving.onFoot)
        { NeonVillaSaveLocalCheck.Finish(false, "in-car interior restore failed"); yield break; }
        if (!walker.StartInsideVilla(VillaInteriorEnvironment.HouseSpawn, Quaternion.identity) || !villa.TryRestoreInteriorState(driving) || walker.IsOnFoot)
        { NeonVillaSaveLocalCheck.Finish(false, "in-car restore after exit failed"); yield break; }
        var invalid = new VillaGarageTransition.SavedInteriorState { carPosition = new Vector3(0f, 0f, 0f) };
        if (villa.TryRestoreInteriorState(invalid))
        { NeonVillaSaveLocalCheck.Finish(false, "invalid interior accepted"); yield break; }
        // A v3 save from the former detached villa contains y=1000 coordinates.
        // It must remain readable and restore to the safe new house spawn.
        var legacy = new VillaGarageTransition.SavedInteriorState {
            carPosition = new Vector3(-5f, 1000.8f, -2f), carYaw = 20f,
            onFoot = true, playerPosition = new Vector3(0f, 1000.06f, 20f), playerYaw = 180f };
        if (!walker.StartInsideVilla(VillaInteriorEnvironment.HouseSpawn, Quaternion.identity) ||
            !VillaGarageTransition.IsValidInteriorState(legacy) || !villa.TryRestoreInteriorState(legacy) ||
            !walker.IsOnFoot || Vector3.Distance(walker.PlayerTransform.position, VillaInteriorEnvironment.HouseSpawn) > .2f)
        { NeonVillaSaveLocalCheck.Finish(false, "legacy elevated villa save did not restore to safe house spawn"); yield break; }
        NeonVillaSaveLocalCheck.Finish(true, "v3 interior and door snapshot, on-foot and in-car restore, invalid and unsupported pose rejection, legacy elevated-villa safe fallback; isolated Play Mode");
    }
}
#endif
