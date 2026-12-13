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
public static class NeonGarageLoadValidation
{
    const string Flag = "NeonGarageLoadValidation.Running";
    const string CopyPath = "NeonGarageLoadValidation.Copy";
    static NeonGarageLoadValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            string source = Path.Combine(Application.persistentDataPath, "neon-district-save-v1.json");
            if (!File.Exists(source)) throw new InvalidOperationException("No existing save available for compatibility check");
            Directory.CreateDirectory("Projektmaterial/NeonGarageMenu");
            string copy = Path.GetFullPath("Projektmaterial/NeonGarageMenu/load-fixture-" + Guid.NewGuid().ToString("N") + ".json");
            File.Copy(source, copy);
            string vehicle = "porsche_911_gt2_rs";
            var saveType = typeof(NeonSaveSystem);
            var envelopeType = saveType.GetNestedType("Envelope", BindingFlags.NonPublic);
            object envelope = JsonUtility.FromJson(File.ReadAllText(copy), envelopeType);
            var payloadField = envelopeType.GetField("payload");
            string payload = (string)payloadField.GetValue(envelope);
            var snapshotType = saveType.GetNestedType("Snapshot", BindingFlags.NonPublic);
            object snapshot = JsonUtility.FromJson(payload, snapshotType);
            var ownerField = snapshotType.GetField("ownedVehiclesJson");
            var ownerType = saveType.GetNestedType("OwnedData", BindingFlags.NonPublic);
            object owned = JsonUtility.FromJson((string)ownerField.GetValue(snapshot), ownerType);
            var ids = (System.Collections.IList)ownerType.GetField("vehicleIds").GetValue(owned);
            string original = (string)snapshotType.GetField("activeVehicle").GetValue(snapshot);
            if (!ids.Contains(vehicle))
            {
                ids.Add(vehicle);
                var entries = (System.Collections.IList)snapshotType.GetField("integers").GetValue(snapshot);
                int count = entries.Count;
                for (int i = 0; i < count; i++)
                {
                    object entry = entries[i];
                    var key = entry.GetType().GetField("key");
                    string name = (string)key.GetValue(entry);
                    if (!name.Contains(original)) continue;
                    object duplicate = JsonUtility.FromJson(JsonUtility.ToJson(entry), entry.GetType());
                    key.SetValue(duplicate, name.Replace(original, vehicle));
                    entries.Add(duplicate);
                }
                ownerField.SetValue(snapshot, JsonUtility.ToJson(owned));
            }
            snapshotType.GetField("activeVehicle").SetValue(snapshot, vehicle);
            payload = JsonUtility.ToJson(snapshot);
            payloadField.SetValue(envelope, payload);
            envelopeType.GetField("sha256").SetValue(envelope, saveType.GetMethod("Hash", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { payload }));
            File.WriteAllText(copy, JsonUtility.ToJson(envelope));
            SessionState.SetString(CopyPath, copy);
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
    static void Changed(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        var go = new GameObject("Saved garage load compatibility check");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<Runner>();
    }
    sealed class Runner : MonoBehaviour
    {
        PrototypeCarController driveCar;
        void LateUpdate()
        {
            if (driveCar == null) return;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(PrototypeCarController).GetField("throttle", flags).SetValue(driveCar, 1f);
            typeof(PrototypeCarController).GetField("braking", flags).SetValue(driveCar, false);
            typeof(PrototypeCarController).GetField("handbraking", flags).SetValue(driveCar, false);
        }
        IEnumerator Start()
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 120;
            NeonPauseMenu menu = null;
            while (Time.realtimeSinceStartupAsDouble < deadline)
            {
                menu = FindAnyObjectByType<NeonPauseMenu>();
                if (menu != null && menu.MainMenuOpen) break;
                yield return null;
            }
            if (menu == null || !menu.MainMenuOpen) { Finish(false, "Startup menu did not appear"); yield break; }
            if (NeonSaveSystem.Instance == null || !NeonSaveSystem.Instance.TryGetMenuSummary(out var summary))
            { Finish(false, "Copied save was not recognized"); yield break; }
            var oldHandle = SceneManager.GetActiveScene().handle;
            typeof(NeonPauseMenu).GetMethod("LoadGarageSave", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, null);
            yield return null;
            while (Time.realtimeSinceStartupAsDouble < deadline)
            {
                var current = FindAnyObjectByType<NeonPauseMenu>();
                if (SceneManager.GetActiveScene().handle != oldHandle && current != null)
                {
                    if (current.MainMenuOpen)
                    {
                        string notice = (string)typeof(NeonPauseMenu).GetField("notice", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(current);
                        Finish(false, "Returned to menu: " + notice); yield break;
                    }
                    var car = FindAnyObjectByType<PrototypeCarController>();
                    var villa = car != null ? car.GetComponent<VillaGarageTransition>() : null;
                    if (villa != null && villa.InVilla && !NeonWorldLoading.IsLoading && !NeonPauseMenu.IsPaused)
                    {
                        var selection = car.GetComponent<VillaVehicleSelection>();
                        var walker = car.GetComponent<GarageFirstPerson>();
                        var follow = FindAnyObjectByType<PrototypeFollowCamera>();
                        var body = car.GetComponent<Rigidbody>();
                        string state = "vehicle=" + selection?.ActiveVehicleId + "; seated=" + (walker != null && !walker.IsOnFoot) +
                            "; timeScale=" + Time.timeScale + "; car=" + car.enabled + "; walker=" + (walker != null && walker.enabled) +
                            "; villa=" + villa.enabled + "; camera=" + (follow != null && follow.enabled) +
                            "; physics=" + Physics.simulationMode + "; constraints=" + body.constraints + "; progress=" + summary.Percent;
                        bool ok = selection != null && selection.ActiveVehicleId == "porsche_911_gt2_rs" && walker != null && !walker.IsOnFoot &&
                            Time.timeScale > 0 && car.enabled && walker.enabled && villa.enabled && follow != null && follow.enabled &&
                            Physics.simulationMode == SimulationMode.FixedUpdate;
                        if (ok)
                        {
                            ok = villa.TryStartSeatedDeparture(out string reason);
                            state += "; departure=" + (ok ? "started" : reason);
                            if (ok)
                            {
                                double exitDeadline = Time.realtimeSinceStartupAsDouble + 25;
                                while (villa.IsDirectDrivePending && Time.realtimeSinceStartupAsDouble < exitDeadline) yield return null;
                                ok = !villa.IsDirectDrivePending && !villa.InVilla && Time.timeScale > 0 &&
                                    car.enabled && walker.enabled && !body.isKinematic && body.constraints != RigidbodyConstraints.FreezeAll;
                                state += "; outside=" + !villa.InVilla + "; pending=" + villa.IsDirectDrivePending +
                                    "; afterCar=" + car.enabled + "; afterWalker=" + walker.enabled + "; afterConstraints=" + body.constraints;
                                if (ok)
                                {
                                    Vector3 start = body.position;
                                    driveCar = car;
                                    float until = Time.time + 5f;
                                    while (Time.time < until && Time.realtimeSinceStartupAsDouble < exitDeadline + 15) yield return null;
                                    driveCar = null;
                                    float distance = Vector3.ProjectOnPlane(body.position - start, Vector3.up).magnitude;
                                    ok = distance > 2f;
                                    state += "; drivenMetres=" + distance.ToString("F2") + "; speed=" + car.SpeedKmh.ToString("F1");
                                }
                            }
                        }
                        Finish(ok, state);
                        yield break;
                    }
                }
                yield return null;
            }
            Finish(false, "Save restoration exceeded deadline");
        }
        void Finish(bool success, string detail)
        {
            NeonSaveSystem.Instance?.EndSession();
            string report = (success ? "PASS: " : "FAIL: ") + detail;
            File.WriteAllText("Projektmaterial/NeonGarageMenu/Spielstand-Ladepruefung.txt", report + "\n");
            if (success) Debug.Log("NEON GARAGE LOAD VALIDATION " + report); else Debug.LogError("NEON GARAGE LOAD VALIDATION " + report);
            SessionState.SetBool(Flag, false);
            string copy = SessionState.GetString(CopyPath, "");
            if (File.Exists(copy)) File.Delete(copy);
            if (File.Exists(copy + ".bak")) File.Delete(copy + ".bak");
            EditorApplication.Exit(success ? 0 : 1);
        }
    }
}
#endif
