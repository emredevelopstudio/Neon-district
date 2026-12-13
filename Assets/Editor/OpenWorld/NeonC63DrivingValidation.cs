#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Run in batch mode with -executeMethod NeonC63DrivingValidation.Run (no -quit).
[InitializeOnLoad]
public static class NeonC63DrivingValidation
{
    private const string Running = "NeonC63DrivingValidation.Running";
    private static readonly string[] Keys = { "NeonDistrict.Garage.OwnedVehicles.v1", "NeonDistrict.Garage.ActiveVehicle.v1" };
    static NeonC63DrivingValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        for (int i = 0; i < Keys.Length; i++)
        {
            SessionState.SetBool(Running + ".had" + i, PlayerPrefs.HasKey(Keys[i]));
            SessionState.SetString(Running + ".old" + i, PlayerPrefs.GetString(Keys[i], ""));
        }
        SessionState.SetBool(Running, true);
        PlayerPrefs.SetString(Keys[0], "{\"vehicleIds\":[\"bmw\",\"c63_coupe\"]}");
        PlayerPrefs.SetString(Keys[1], "bmw");
        PlayerPrefs.Save();
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP C63 driving validation").AddComponent<NeonC63DrivingValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
    public static void Restore()
    {
        for (int i = 0; i < Keys.Length; i++)
        {
            if (SessionState.GetBool(Running + ".had" + i, false)) PlayerPrefs.SetString(Keys[i], SessionState.GetString(Running + ".old" + i, ""));
            else PlayerPrefs.DeleteKey(Keys[i]);
            SessionState.EraseString(Running + ".old" + i);
        }
        PlayerPrefs.Save();
        SessionState.SetBool(Running, false);
    }
}

public sealed class NeonC63DrivingValidationRunner : MonoBehaviour
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static bool Invoke(object obj, string name)
    {
        var method = obj.GetType().GetMethod(name, PrivateInstance);
        if (method == null) return false;
        method.Invoke(obj, null);
        return true;
    }
    private static bool SetField(object obj, string name, object value)
    {
        var field = obj.GetType().GetField(name, PrivateInstance);
        if (field == null) return false;
        field.SetValue(obj, value);
        return true;
    }
    private static bool WheelsVisible(Transform root, bool expected)
    {
        for (int i = 1; i <= 4; i++)
        {
            Transform pivot = root.Find("BMW steering pivot " + i);
            if (pivot == null || pivot.gameObject.activeInHierarchy != expected) return false;
        }
        return true;
    }
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        if (car == null || collection == null || selection == null) { Finish(false, "car, collection or selection missing"); yield break; }
        var walker = car.GetComponent<GarageFirstPerson>();
        var body = car.GetComponent<Rigidbody>();
        if (walker == null || body == null || selection.ActiveVehicleId != "bmw" || !WheelsVisible(car.transform, true))
        { Finish(false, "initial BMW, walker or BMW wheel pivots missing"); yield break; }
        // Use a plain floor far from the streamed world; no authored scene objects are modified.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "TEMP validation floor";
        floor.transform.position = new Vector3(0f, 999.5f, 0f);
        floor.transform.localScale = new Vector3(80f, 1f, 80f);
        walker.SetGarageFloor(floor.GetComponent<Collider>());
        body.position = new Vector3(0f, 1000.8f, -20f);
        body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
        Vector3[] places = { new Vector3(-8f,1000.04f,0f), new Vector3(8f,1000.04f,0f), new Vector3(0f,1000.04f,8f) };
        selection.EnterInterior(collection, places);
        if (selection.TrySelect("c63_coupe")) { Finish(false, "switch while seated should be rejected"); yield break; }
        if (!Invoke(walker, "ExitCar") || !walker.IsOnFoot || car.enabled)
        { Finish(false, "walking mode failed"); yield break; }
        if (!selection.TrySelect("c63_coupe")) { Finish(false, "BMW to C63 switch failed"); yield break; }
        yield return null;
        Transform bmw = car.transform.Find("Imported BMW (visual)");
        Transform chosen = car.transform.Find("Selected car - c63_coupe");
        if (selection.ActiveVehicleId != "c63_coupe" || bmw == null || bmw.gameObject.activeInHierarchy || chosen == null ||
            chosen.GetComponentsInChildren<Renderer>(false).Length == 0 || !WheelsVisible(car.transform, false))
        { Finish(false, "C63 or BMW visual visibility incorrect"); yield break; }
        for (int i = 1; i <= 4; i++)
            if (chosen.Find("C63 steering pivot " + i) == null || chosen.Find("C63 steering pivot " + i + "/C63 rolling pivot " + i) == null)
            { Finish(false, "C63 animated wheel pivot missing: " + i); yield break; }
        if (PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "") != "c63_coupe")
        { Finish(false, "C63 selection was not saved"); yield break; }
        if (!Invoke(walker, "EnterCar") || walker.IsOnFoot || !car.enabled)
        { Finish(false, "entry to C63 did not restore driving"); yield break; }
        // Exercise the controller's real FixedUpdate with throttle and brake inputs.
        if (!SetField(car, "throttle", 1f) || !SetField(car, "driveInput", 1f) || !SetField(car, "braking", false) || !Invoke(car, "FixedUpdate"))
        { Finish(false, "could not exercise throttle"); yield break; }
        bool drove = false;
        foreach (var w in car.wheels) if (w != null && w.driven && w.collider != null && w.collider.motorTorque > 0f) drove = true;
        if (!drove || !SetField(car, "braking", true) || !Invoke(car, "FixedUpdate"))
        { Finish(false, "no motor torque or brake invocation failed"); yield break; }
        bool braked = false;
        foreach (var w in car.wheels) if (w != null && w.collider != null && w.collider.brakeTorque > 0f) braked = true;
        if (!braked) { Finish(false, "no wheel brake torque"); yield break; }
        SetField(car, "braking", false); SetField(car, "throttle", 0f); SetField(car, "driveInput", 0f);
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
        if (!Invoke(walker, "ExitCar") || !walker.IsOnFoot) { Finish(false, "exit from C63 failed"); yield break; }
        if (!selection.TrySelect("bmw")) { Finish(false, "C63 to BMW switch failed"); yield break; }
        yield return null;
        if (selection.ActiveVehicleId != "bmw" || !bmw.gameObject.activeInHierarchy || !WheelsVisible(car.transform, true) ||
            car.transform.Find("Selected car - c63_coupe") != null)
        { Finish(false, "BMW visual or wheel restoration failed"); yield break; }
        if (!selection.TrySelect("c63_coupe")) { Finish(false, "second C63 selection failed"); yield break; }
        DontDestroyOnLoad(gameObject);
        var load = SceneManager.LoadSceneAsync(NeonOpenWorldEditor.ScenePath, LoadSceneMode.Single);
        if (load == null) { Finish(false, "scene reload could not start"); yield break; }
        while (!load.isDone) yield return null;
        yield return null;
        selection = FindFirstObjectByType<VillaVehicleSelection>();
        // RuntimeInitializeOnLoadMethod runs once per app startup, not on an
        // ordinary in-process scene reload. A new car and component here
        // reproduce the selection component's fresh-start Awake and saved load.
        if (selection == null)
        {
            var reloadedCar = FindFirstObjectByType<PrototypeCarController>();
            if (reloadedCar != null) selection = reloadedCar.gameObject.AddComponent<VillaVehicleSelection>();
        }
        yield return null;
        if (selection == null || selection.ActiveVehicleId != "c63_coupe" ||
            selection.transform.Find("Selected car - c63_coupe") == null || WheelsVisible(selection.transform, true) ||
            PlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "") != "c63_coupe")
        { Finish(false, "selection reload failed"); yield break; }
        Finish(true, "BMW/C63 switching, wheel visibility, walking, throttle/brake and saved selection");
    }
    private static void Finish(bool success, string detail)
    {
        NeonC63DrivingValidation.Restore();
        Debug.Log("NEON C63 DRIVING VALIDATION " + (success ? "PASS: " : "FAIL: ") + detail + "; visual quality and road handling require manual checks");
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
