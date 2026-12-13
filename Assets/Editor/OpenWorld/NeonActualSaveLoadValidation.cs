#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class NeonActualSaveLoadValidation
{
    const string Flag = "NeonActualSaveLoadValidation.Running";
    const string Copy = "NeonActualSaveLoadValidation.Copy";
    static NeonActualSaveLoadValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            string original = Path.Combine(Application.persistentDataPath, "neon-district-save-v1.json");
            string copy = Path.GetFullPath("Projektmaterial/NeonGarageMenu/actual-save-test-" + Guid.NewGuid().ToString("N") + ".json");
            File.Copy(original, copy);
            SessionState.SetString(Copy, copy);
            SessionState.SetBool("NeonDistrict.MapUi.Isolated", true);
            SessionState.SetString("NeonDistrict.MapUi.SavePath", copy);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(Flag, true);
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity", OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        var go = new GameObject("Copied actual save load check");
        UnityEngine.Object.DontDestroyOnLoad(go); go.AddComponent<Runner>();
    }
    sealed class Runner : MonoBehaviour
    {
        [Serializable] sealed class TestEnvelope { public string payload; }
        [Serializable] sealed class TestSnapshot
        {
            public string activeVehicle;
            public bool insideVilla, hasVehiclePosition;
            public float vehicleX, vehicleY, vehicleZ;
            public VillaGarageTransition.SavedInteriorState interior;
        }
        IEnumerator Start()
        {
            string copy = SessionState.GetString(Copy, "");
            var envelope = JsonUtility.FromJson<TestEnvelope>(File.ReadAllText(copy));
            var expected = JsonUtility.FromJson<TestSnapshot>(envelope.payload);
            double end = Time.realtimeSinceStartupAsDouble + 90;
            NeonPauseMenu menu = null;
            while (Time.realtimeSinceStartupAsDouble < end)
            {
                menu = FindAnyObjectByType<NeonPauseMenu>();
                if (menu != null && menu.MainMenuOpen) break;
                yield return null;
            }
            if (menu == null || !menu.MainMenuOpen) { Finish(false, "No startup menu"); yield break; }
            if (NeonMenuPreloader.Running || NeonMenuPreloader.Ready) { Finish(false, "Preload started before choosing Play"); yield break; }
            typeof(NeonPauseMenu).GetMethod("ActivateGarageItem", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, new object[] { 0 });
            var oldScene = SceneManager.GetActiveScene().handle;
            typeof(NeonPauseMenu).GetMethod("LoadGarageSave", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, null);
            if (FindAnyObjectByType<NeonLaunchCover>() == null) { Finish(false, "Start cover did not appear immediately"); yield break; }
            yield return null;
            while (Time.realtimeSinceStartupAsDouble < end)
            {
                var current = FindAnyObjectByType<NeonPauseMenu>();
                if (SceneManager.GetActiveScene().handle != oldScene && current != null)
                {
                    if (current.MainMenuOpen)
                    {
                        string notice = (string)typeof(NeonPauseMenu).GetField("notice", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(current);
                        Finish(false, "Returned to main menu: " + notice); yield break;
                    }
                    var car = FindAnyObjectByType<PrototypeCarController>();
                    var villa = car != null ? car.GetComponent<VillaGarageTransition>() : null;
                    var walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
                    if (villa != null && walker != null && !NeonWorldLoading.IsLoading && !NeonPauseMenu.IsPaused &&
                        villa.InVilla == expected.insideVilla && (!expected.insideVilla || expected.interior != null && walker.IsOnFoot == expected.interior.onFoot))
                    {
                        // Unity destroys the completed cover at the end of the frame.
                        yield return null;
                        var select = car.GetComponent<VillaVehicleSelection>();
                        var body = car.GetComponent<Rigidbody>();
                        Vector3 target = expected.insideVilla ? expected.interior.carPosition : new Vector3(expected.vehicleX, expected.vehicleY, expected.vehicleZ);
                        bool ok = Time.timeScale > 0 && car.enabled && select != null && select.ActiveVehicleId == expected.activeVehicle &&
                            body != null && (!expected.hasVehiclePosition && !expected.insideVilla || Vector3.Distance(body.position, target) < 8f) &&
                            FindAnyObjectByType<NeonLaunchCover>() == null;
                        Finish(ok, "villa=" + villa.InVilla + "; onFoot=" + walker.IsOnFoot + "; vehicle=" + select?.ActiveVehicleId +
                            "; position=" + body?.position + "; timeScale=" + Time.timeScale); yield break;
                    }
                }
                yield return null;
            }
            Finish(false, "Timed out waiting for saved state");
        }
        void Finish(bool ok, string detail)
        {
            NeonSaveSystem.Instance?.EndSession();
            string report = (ok ? "PASS " : "FAIL ") + detail;
            File.WriteAllText("Projektmaterial/NeonGarageMenu/ActualSaveLoad.txt", report + "\n");
            if (ok) Debug.Log("ACTUAL SAVE LOAD " + report); else Debug.LogError("ACTUAL SAVE LOAD " + report);
            SessionState.SetBool(Flag, false);
            string copy = SessionState.GetString(Copy, "");
            if (File.Exists(copy)) File.Delete(copy);
            if (File.Exists(copy + ".bak")) File.Delete(copy + ".bak");
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
#endif
