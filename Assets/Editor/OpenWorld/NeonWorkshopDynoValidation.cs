#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

[InitializeOnLoad]
public static class NeonWorkshopDynoValidation
{
    const string Running = "NeonWorkshopDynoValidation.Running";
    const string Graphics = "NeonWorkshopDynoValidation.Graphics";
    static NeonWorkshopDynoValidation()
    {
        EditorApplication.playModeStateChanged += StateChanged;
        EditorApplication.quitting += Cleanup;
    }
    public static void RunLogic() { Run(false); }
    public static void RunGraphics() { Run(true); }
    static void Run(bool graphics)
    {
        if (SessionState.GetBool(Running, false)) Cleanup();
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new System.InvalidOperationException("Another isolated validation is active.");
        if (graphics && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new System.InvalidOperationException("Graphics validation requires a graphics device.");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        SessionState.SetBool(Graphics, graphics);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    static void StateChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Workshop dyno validation").AddComponent<NeonWorkshopDynoValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        if (!SessionState.GetBool(Running, false)) return;
        SessionState.SetBool(Running, false);
        SessionState.SetBool(Graphics, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
    public static bool Capture => SessionState.GetBool(Graphics, false);
}

[DefaultExecutionOrder(32700)]
public sealed class NeonWorkshopDynoValidationRunner : MonoBehaviour
{
    static readonly string[] Ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    static readonly string[] Prefixes = { "BMW", "C63", "F82", "G82" };
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    bool done;
    Transform[] sampleRolls;
    readonly Vector3[] visibleCentres=new Vector3[4];
    readonly float[] visibleBottoms=new float[4];
    void LateUpdate()
    {
        if(sampleRolls==null) return;
        for(int i=0;i<4;i++) {
            if(sampleRolls[i]==null) continue;
            visibleCentres[i]=sampleRolls[i].parent.position;
            visibleBottoms[i]=float.PositiveInfinity;
            foreach(var renderer in sampleRolls[i].parent.GetComponentsInChildren<Renderer>())
                if(renderer.enabled && renderer.gameObject.activeInHierarchy) visibleBottoms[i]=Mathf.Min(visibleBottoms[i],renderer.bounds.min.y);
        }
    }


    IEnumerator Start()
    {
        StartCoroutine(Watchdog());
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var workshop = FindFirstObjectByType<NeonTuningWorkshop>();
        var stations = workshop != null ? workshop.GetComponent<NeonWorkshopStations>() : null;
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var profile = car != null ? car.GetComponent<NeonTuningProfile>() : null;
        var shop = car != null ? car.GetComponent<VehicleTuning>() : null;
        var swap = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        var close = typeof(VehicleTuning).GetMethod("CloseShop", Private);
        var step = typeof(VehicleTuning).GetMethod("StepDynoPresentation", Private);
        if (body == null || stations == null || !stations.StationsReady || selection == null || profile == null ||
            shop == null || swap == null || close == null || step == null || car.wheels == null || car.wheels.Length != 4)
        { Finish(false, "Missing vehicle, stations, four wheels or dyno methods"); yield break; }
        for (int model = 0; model < Ids.Length; model++)
        {
            string id = Ids[model];
            if (!(bool)swap.Invoke(selection, new object[] { id, false }))
            { Finish(false, id + ": vehicle switch failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if (profile.VehicleId != id) { Finish(false, id + ": wrong tuning profile"); yield break; }
            Transform[] rolls = new Transform[4];
            foreach (Transform t in car.GetComponentsInChildren<Transform>(true))
                if (t.gameObject.activeInHierarchy)
                    for (int i = 0; i < 4; i++)
                        if (t.name == Prefixes[model] + " rolling pivot " + (i + 1))
                        {
                            if (rolls[i] != null) { Finish(false, id + ": duplicate rolling pivot " + i); yield break; }
                            rolls[i] = t;
                        }
            for (int i = 0; i < 4; i++)
                if (rolls[i] == null) { Finish(false, id + ": missing rolling pivot " + i); yield break; }
            sampleRolls=rolls;
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            body.position = NeonTuningWorkshop.BayCenter + Vector3.up * .75f;
            body.rotation = Quaternion.identity;
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            Physics.SyncTransforms();
            Vector3 entry = body.position;
            Quaternion entryRotation = body.rotation;
            if (!shop.TryOpenShop() || !body.isKinematic) { Finish(false, id + ": shop opening failed"); yield break; }
            Quaternion[] preDyno = null;
            for (int category = 0; category < 4; category++)
            {
                if (category == 1) preDyno = Rotations(rolls);
                shop.PreviewWorkshopCategory(category);
                yield return null; yield return null;
                if (shop.ShopCategoryIndex != category || !body.isKinematic)
                { Finish(false, id + ": wrong category or body unfrozen"); yield break; }
                for (int wheel = 0; wheel < 4; wheel++)
                {
                    float radius = shop.WorkshopWheelRadius(wheel);
                    Vector3 centre = visibleCentres[wheel];
                    if(Vector3.Distance(centre,shop.WorkshopWheelCenter(wheel))>.005f) { Finish(false,id+": category "+category+" wheel "+wheel+" left support position, visible="+centre+" target="+shop.WorkshopWheelCenter(wheel)); yield break; }
                    float visibleBottom=visibleBottoms[wheel];
                    float floor=category==1 ? .15f : category==3 ? .13f : .11f;
                    if(visibleBottom<floor-.015f || (category!=1 && visibleBottom>floor+.015f)) { Finish(false,id+": visible tire does not meet surface, bottom="+visibleBottom); yield break; }
                    if (radius <= 0f) { Finish(false, id + ": invalid visual radius " + wheel); yield break; }
                    if (category == 1)
                    {
                        for (int pair = 0; pair < 2; pair++)
                        {
                            Vector3 roller = stations.RollerCenter(wheel, pair);
                            float distance = Vector3.Distance(centre, roller);
                            if (Mathf.Abs(distance - (radius + NeonWorkshopStations.DynoRollerRadius)) > .02f ||
                                Mathf.Abs(centre.z - roller.z) > .01f)
                            { Finish(false, id + ": wheel " + wheel + " roller " + pair + " distance=" + distance + " lateral=" + Mathf.Abs(centre.z - roller.z)); yield break; }
                        }
                        if (centre.y - radius < .15f - .02f)
                        { Finish(false, id + ": wheel intersects dyno deck"); yield break; }
                    }
                    else
                    {
                        float support = category == 3 ? .13f : .11f;
                        if (Mathf.Abs(centre.y - radius - support) > .02f)
                        { Finish(false, id + ": category " + category + " wheel " + wheel + " bottom=" + (centre.y - radius)); yield break; }
                    }
                }
                if (category != 1)
                {
                    Quaternion[] beforeIdle = Rotations(rolls);
                    Step(step, shop, 1f, 4000f, .1f, 4);
                    if (Mathf.Abs(shop.WorkshopDynoSpeed) > .001f || ChangedCount(rolls, beforeIdle, car, true) != 0 || ChangedCount(rolls, beforeIdle, car, false) != 0)
                    { Finish(false, id + ": motion outside dyno"); yield break; }
                    continue;
                }
                if (NeonWorkshopDynoValidation.Capture)
                {
                    yield return new WaitForSecondsRealtime(1.5f);
                    if (!Capture(Camera.main, id)) { Finish(false, id + ": dyno camera render failed"); yield break; }
                }
                profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory, 0);
                Quaternion[] before = Rotations(rolls);
                float rollerBefore = stations.RollerTravelDegrees;
                var manualField=typeof(PrototypeCarController).GetField("manualTransmission",Private);
                var gearField=typeof(PrototypeCarController).GetField("displayGear",Private);
                object oldManual=manualField.GetValue(car), oldGear=gearField.GetValue(car);
                try {
                    manualField.SetValue(car,true); gearField.SetValue(car,0);
                    Step(step, shop, 1f, 4000f, .1f, 8);
                    if ((int)gearField.GetValue(car)!=0) { Finish(false,id+": presentation changed real neutral gear"); yield break; }
                }
                finally { manualField.SetValue(car,oldManual); gearField.SetValue(car,oldGear); }
                if (shop.WorkshopDynoSpeed <= 0f || ChangedCount(rolls, before, car, true) != 0 ||
                    ChangedCount(rolls, before, car, false) != 2 || Mathf.Abs(stations.RollerTravelDegrees - rollerBefore) < .01f)
                { Finish(false, id + ": rear-drive wheels, rollers or speed failed"); yield break; }
                float fast = shop.WorkshopDynoSpeed;
                Step(step, shop, 0f, 1000f, .1f, 8);
                if (shop.WorkshopDynoSpeed < 0f || shop.WorkshopDynoSpeed >= fast)
                { Finish(false, id + ": dyno coastdown failed"); yield break; }
                profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory, 1);
                before = Rotations(rolls);
                Step(step, shop, 1f, 4000f, .1f, 8);
                if (ChangedCount(rolls, before, car, true) != 2 || ChangedCount(rolls, before, car, false) != 2)
                { Finish(false, id + ": AWD should rotate both axles"); yield break; }
                shop.PreviewWorkshopCategory(2);
                Quaternion[] restored = Rotations(rolls);
                for (int i = 0; i < 4; i++)
                    if (Quaternion.Angle(restored[i], preDyno[i]) > .5f)
                    { Finish(false, id + ": wheel rotation not restored on exit " + i); yield break; }
                Step(step, shop, 1f, 4000f, .1f, 4);
                if (shop.WorkshopDynoSpeed > .001f || ChangedCount(rolls, restored, car, true) != 0 || ChangedCount(rolls, restored, car, false) != 0)
                { Finish(false, id + ": dyno did not stop on exit"); yield break; }
            }
            close.Invoke(shop, new object[] { false });
            if (shop.ShopOpen || Vector3.Distance(body.position, entry) > .1f || Quaternion.Angle(body.rotation, entryRotation) > 1f)
            { Finish(false, id + ": entry pose not restored"); yield break; }
            Debug.Log("WORKSHOP DYNO VEHICLE PASS " + id + ": wheel support, RWD, AWD, coastdown, exit and pose");
        }
        Finish(true, "four vehicles; geometric roller contact and presentation animation; camera renders exclude UI; no actual dynamometer or driving test");
    }
    static Quaternion[] Rotations(Transform[] wheels)
    {
        var result = new Quaternion[wheels.Length];
        for (int i = 0; i < wheels.Length; i++) result[i] = wheels[i].localRotation;
        return result;
    }
    static int ChangedCount(Transform[] wheels, Quaternion[] before, PrototypeCarController car, bool front)
    {
        int count = 0;
        for (int i = 0; i < wheels.Length; i++)
            if (car.wheels[i].steering == front && Quaternion.Angle(wheels[i].localRotation, before[i]) > .1f) count++;
        return count;
    }
    static void Step(MethodInfo method, VehicleTuning shop, float throttle, float rpm, float dt, int count)
    {
        for (int i = 0; i < count; i++) method.Invoke(shop, new object[] { throttle, rpm, dt });
    }
    IEnumerator Watchdog()
    {
        yield return new WaitForSecondsRealtime(180f);
        if (!done) Finish(false, "validation timed out");
    }
    static bool Capture(Camera camera, string id)
    {
        if (camera == null) return false;
        string path = Path.GetFullPath("Projektmaterial/Vorschauen/Werkstatt-Dyno41-Pruefung-" + id + ".png");
        if (File.Exists(path)) { Debug.LogError("Refusing to overwrite " + path); return false; }
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        RenderTexture previousTarget = camera.targetTexture, previousActive = RenderTexture.active;
        var target = new RenderTexture(1920, 1080, 24);
        var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            Debug.Log("WORKSHOP DYNO CAMERA RENDER (NO UI) " + path);
            return true;
        }
        catch (System.Exception ex) { Debug.LogException(ex); return false; }
        finally { camera.targetTexture = previousTarget; RenderTexture.active = previousActive; Destroy(image); target.Release(); Destroy(target); }
    }
    void Finish(bool success, string detail)
    {
        if (done) return;
        done = true;
        Debug.Log("WORKSHOP DYNO " + (success ? "PASS: " : "FAIL: ") + detail);
        NeonWorkshopDynoValidation.Cleanup();
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
