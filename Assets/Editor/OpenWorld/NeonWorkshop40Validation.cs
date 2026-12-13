#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Real play-mode checks with isolated preferences. Camera renders are not UI screenshots.
[InitializeOnLoad]
public static class NeonWorkshop40Validation
{
    const string Running = "NeonWorkshop40Validation.Running";
    const string Graphics = "NeonWorkshop40Validation.Graphics";
    const string Ui = "NeonWorkshop40Validation.UI";
    const string SizeActive = "NeonWorkshop40Validation.SizeActive";
    const string OldSize = "NeonWorkshop40Validation.OldSize";
    const string CustomSize = "NeonWorkshop40Validation.CustomSize";
    const string SizeGroup = "NeonWorkshop40Validation.SizeGroup";
    static NeonWorkshop40Validation()
    {
        EditorApplication.playModeStateChanged += StateChanged;
        EditorApplication.quitting += Cleanup;
    }
    public static void RunLogic() { Run(false); }
    public static void RunGraphics() { Run(true); }
    public static void RunUiScreenshots() { Run(false, true); }
    static void Run(bool graphics, bool ui = false)
    {
        if (SessionState.GetBool(Running, false)) Cleanup();
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new System.InvalidOperationException("A preference-isolated validation is already active.");
        if (graphics && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new System.InvalidOperationException("Graphics validation requires a graphics device.");
        if (ui && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new System.InvalidOperationException("UI screenshots require graphics and an existing Game view.");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        SessionState.SetBool(Graphics, graphics);
        SessionState.SetBool(Ui, ui);
        try
        {
            if (ui) SetGameViewResolution();
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    static void StateChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Workshop 4.0 validation").AddComponent<NeonWorkshop40ValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        if (!SessionState.GetBool(Running, false)) return;
        try { RestoreGameViewResolution(); }
        catch (System.Exception ex) { Debug.LogError("Could not restore Game view size: " + ex); }
        SessionState.SetBool(Running, false);
        SessionState.SetBool(Graphics, false);
        SessionState.SetBool(Ui, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
    public static bool Capture => SessionState.GetBool(Graphics, false);
    public static bool CaptureUI => SessionState.GetBool(Ui, false);

    // Unity exposes Game view size management only through Editor internals.
    static readonly Assembly EditorAssembly = typeof(EditorWindow).Assembly;
    static readonly BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    static EditorWindow ExistingGameView()
    {
        var type = EditorAssembly.GetType("UnityEditor.GameView", true);
        var views = Resources.FindObjectsOfTypeAll(type);
        if (views.Length == 0) return EditorWindow.GetWindow(type);
        return (EditorWindow)views[0];
    }
    static object SizeCollection()
    {
        var sizesType = EditorAssembly.GetType("UnityEditor.GameViewSizes", true);
        var singleton = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
        return singleton.GetProperty("instance", BindingFlags.Public | BindingFlags.Static).GetValue(null);
    }
    static object Group(object sizes, int groupId)
    {
        var groupType = EditorAssembly.GetType("UnityEditor.GameViewSizeGroupType", true);
        return sizes.GetType().GetMethod("GetGroup", Instance).Invoke(sizes, new[] { System.Enum.ToObject(groupType, groupId) });
    }
    static void SetGameViewResolution()
    {
        if(SessionState.GetBool(SizeActive,false)) RestoreGameViewResolution();
        var view = ExistingGameView();
        var selected = view.GetType().GetProperty("selectedSizeIndex", Instance);
        var sizes = SizeCollection();
        var groupType = EditorAssembly.GetType("UnityEditor.GameViewSizeGroupType", true);
        int groupId = System.Convert.ToInt32(System.Enum.Parse(groupType, "Standalone"));
        var group = Group(sizes, groupId);
        int builtins = (int)group.GetType().GetMethod("GetBuiltinCount", Instance).Invoke(group, null);
        int total = (int)group.GetType().GetMethod("GetTotalCount", Instance).Invoke(group, null);
        var sizeType = EditorAssembly.GetType("UnityEditor.GameViewSize", true);
        var sizeKind = EditorAssembly.GetType("UnityEditor.GameViewSizeType", true);
        var fixedKind = System.Enum.Parse(sizeKind, "FixedResolution");
        var size = System.Activator.CreateInstance(sizeType, Instance, null,
            new object[] { fixedKind, 1920, 1080, "Workshop40 temporary 1080p" }, null);
        SessionState.SetInt(OldSize, (int)selected.GetValue(view));
        SessionState.SetInt(CustomSize, total);
        SessionState.SetInt(SizeGroup, groupId);
        group.GetType().GetMethod("AddCustomSize", Instance).Invoke(group, new[] { size });
        SessionState.SetBool(SizeActive, true);
        selected.SetValue(view, total);
        view.Repaint();
    }
    static void RestoreGameViewResolution()
    {
        if (!SessionState.GetBool(SizeActive, false)) return;
        var group = Group(SizeCollection(), SessionState.GetInt(SizeGroup, 0));
        try
        {
            var view = ExistingGameView();
            view.GetType().GetProperty("selectedSizeIndex", Instance).SetValue(view, SessionState.GetInt(OldSize, 0));
            view.Repaint();
        }
        finally
        {
            int index=SessionState.GetInt(CustomSize,-1);
            int builtins=(int)group.GetType().GetMethod("GetBuiltinCount",Instance).Invoke(group,null);
            int total=(int)group.GetType().GetMethod("GetTotalCount",Instance).Invoke(group,null);
            if(index>=builtins && index<total)
                group.GetType().GetMethod("RemoveCustomSize", Instance).Invoke(group, new object[] { index });
            SessionState.SetBool(SizeActive, false);
        }
    }
}

public sealed class NeonWorkshop40ValidationRunner : MonoBehaviour
{
    static readonly string[] Ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    static readonly string[] Names = { "Optik", "Leistung", "Fahrwerk", "Lack" };
    const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
    bool done;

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
        var swap = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", PrivateInstance);
        var close = typeof(VehicleTuning).GetMethod("CloseShop", PrivateInstance);
        var compare = typeof(VehicleTuning).GetMethod("SetComparison", PrivateInstance);
        if (body == null || selection == null || profile == null || shop == null || stations == null ||
            swap == null || close == null || compare == null || !stations.StationsReady)
        { Finish(false, "Required vehicle, workshop stations or methods missing"); yield break; }
        // Exercise the existing gate and automatic entry, using explicit positions.
        body.isKinematic = true;
        body.position = new Vector3(25f,.85f,-75f); body.transform.position = body.position; Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(1.6f);
        if (workshop.GateOpenFraction > .01f || shop.ShopOpen) { Finish(false, "Gate did not close away from workshop"); yield break; }
        body.position = new Vector3(-3f,.85f,-75f); body.transform.position = body.position; Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(1.6f);
        if (workshop.GateOpenFraction < .99f) { Finish(false, "Gate did not open on approach"); yield break; }
        body.position = NeonTuningWorkshop.BayCenter + Vector3.up*.75f; body.transform.position = body.position; Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(1f);
        if (!shop.ShopOpen) { Finish(false, "Automatic stationary workshop entry failed"); yield break; }
        close.Invoke(shop, new object[] { false });
        Debug.Log("WORKSHOP40 ENTRANCE PASS: positioned approach, gate and automatic shop entry; no driven approach");
        if (NeonWorkshop40Validation.Capture)
        {
            var overview = new GameObject("Workshop overview camera").AddComponent<Camera>();
            overview.CopyFrom(Camera.main);
            overview.transform.position = new Vector3(-16f, 4f, -75f);
            overview.transform.LookAt(new Vector3(-26f, 1.5f, -75f));
            yield return null;
            if (!SaveCamera(overview, "Gesamt")) { Finish(false, "Overview camera render failed"); yield break; }
            Destroy(overview.gameObject);
        }
        foreach (string id in Ids)
        {
            if (!(bool)swap.Invoke(selection, new object[] { id, false }))
            { Finish(false, id + ": vehicle switch failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if (profile.VehicleId != id) { Finish(false, id + ": profile mismatch"); yield break; }
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            body.position = NeonTuningWorkshop.BayCenter + Vector3.up * .75f;
            body.rotation = Quaternion.identity;
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            Physics.SyncTransforms();
            Vector3 entry = body.position;
            Quaternion entryRotation = body.rotation;
            if (!shop.TryOpenShop() || !shop.ShopOpen || !body.isKinematic)
            { Finish(false, id + ": shop failed to open"); yield break; }
            for (int category = 0; category < Names.Length; category++)
            {
                shop.PreviewWorkshopCategory(category);
                if (category == 3 && NeonWorkshop40Validation.CaptureUI)
                {
                    if (!profile.Available(10)) { Finish(false, id + ": body paint unavailable"); yield break; }
                    profile.SetPreviewLevel(10, 1);
                    if (profile.GetLevel(10) != 1) { Finish(false, id + ": paint preview failed"); yield break; }
                }
                yield return null; yield return null;
                Vector3 station = NeonWorkshopStations.CenterForCategory(category);
                Vector2 displacement = new Vector2(body.position.x - station.x, body.position.z - station.z);
                if (shop.ShopCategoryIndex != category || stations.ActiveCategory != category ||
                    !body.isKinematic || displacement.magnitude > .25f)
                { Finish(false, id + ": wrong station/category " + category + " offset " + displacement.magnitude); yield break; }
                // Allow the existing camera interpolation to settle before testing or capturing.
                yield return new WaitForSecondsRealtime(1.5f);
                Camera camera = Camera.main;
                if (camera == null) { Finish(false, id + ": camera missing"); yield break; }
                Vector3 viewport = camera.WorldToViewportPoint(car.transform.TransformPoint(new Vector3(0f, .3f, 0f)));
                if (viewport.z <= 0f || viewport.x < -.35f || viewport.x > 1.35f || viewport.y < -.35f || viewport.y > 1.35f)
                { Finish(false, id + ": car centre outside approximate camera frame: " + viewport); yield break; }
                if (NeonWorkshop40Validation.Capture && !SaveCamera(camera, id + "-" + Names[category]))
                { Finish(false, id + ": camera render failed for " + Names[category]); yield break; }
                if (NeonWorkshop40Validation.CaptureUI)
                {
                    string path = Path.GetFullPath("Projektmaterial/Vorschauen/Werkstatt40-Abnahme-UI-" + id + "-" + Names[category] + ".png");
                    if (File.Exists(path)) { Finish(false, "Refusing to overwrite UI screenshot " + path); yield break; }
                    if (Screen.width != 1920 || Screen.height != 1080)
                    { Finish(false, "Game view is " + Screen.width + "x" + Screen.height + ", expected 1920x1080"); yield break; }
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    yield return null;
                    ScreenCapture.CaptureScreenshot(path);
                    for (int frame = 0; frame < 500 && !File.Exists(path); frame++) yield return null;
                    yield return null; yield return null;
                    if (!Is1080Png(path)) { Finish(false, "UI capture missing, invalid or not 1920x1080: " + path); yield break; }
                    Debug.Log("WORKSHOP40 UI SCREENSHOT " + path);
                }
            }
            shop.PreviewWorkshopCategory(2);
            yield return null; yield return null;
            float baseY = body.position.y;
            int savedLevel = profile.GetSavedLevel(9);
            profile.SetPreviewLevel(9, (savedLevel + 1) % (profile.MaxLevel(9) + 1));
            yield return null; yield return null;
            float previewY = body.position.y;
            shop.PreviewWorkshopCategory(1);
            yield return null; yield return null;
            float loweredDynoY = body.position.y;
            profile.SetPreviewLevel(9, savedLevel);
            yield return null; yield return null;
            float baseDynoY = body.position.y;
            if (Mathf.Abs((baseDynoY - loweredDynoY) - (baseY - previewY)) > .003f) { Finish(false, id + ": ride height lost after station change"); yield break; }
            profile.SetPreviewLevel(9, (savedLevel + 1) % (profile.MaxLevel(9) + 1));
            yield return null; yield return null;
            compare.Invoke(shop, new object[] { true });
            if (profile.GetLevel(9) != savedLevel) { Finish(false, id + ": comparison failed"); yield break; }
            compare.Invoke(shop, new object[] { false });
            close.Invoke(shop, new object[] { false });
            if (shop.ShopOpen || Vector3.Distance(body.position, entry) > .1f || Quaternion.Angle(body.rotation, entryRotation) > 1f || profile.GetLevel(9) != savedLevel || profile.GetLevel(10) != profile.GetSavedLevel(10))
            { Finish(false, id + ": cancel or entry pose restore failed"); yield break; }
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            if (!shop.TryOpenShop()) { Finish(false, id + ": reopening failed"); yield break; }
            close.Invoke(shop, new object[] { false });
            Debug.Log("WORKSHOP40 VEHICLE PASS " + id + ": four stations, camera, comparison, cancel, entry pose and reopening");
        }
        Finish(true, "four vehicles and four stations; " + (NeonWorkshop40Validation.CaptureUI ? "IMGUI screenshots captured" : "camera renders exclude IMGUI") + "; no interactive keyboard/mouse test");
    }

    IEnumerator Watchdog()
    {
        yield return new WaitForSecondsRealtime(180f);
        if (!done) Finish(false, "Validation timeout");
    }

    static bool Is1080Png(string path)
    {
        try
        {
            byte[] header = new byte[24];
            using (var file = File.OpenRead(path)) if (file.Read(header, 0, header.Length) != header.Length) return false;
            byte[] signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
            for (int i = 0; i < signature.Length; i++) if (header[i] != signature[i]) return false;
            int width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
            int height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
            return width == 1920 && height == 1080;
        }
        catch (System.Exception ex) { Debug.LogError("Cannot read UI screenshot: " + ex.Message); return false; }
    }

    static bool SaveCamera(Camera camera, string name)
    {
        string path = Path.GetFullPath("Projektmaterial/Vorschauen/Werkstatt40-Final-" + name + ".png");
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
            Debug.Log("WORKSHOP40 CAMERA RENDER (NO UI) " + path);
            return true;
        }
        catch (System.Exception ex) { Debug.LogException(ex); return false; }
        finally
        {
            camera.targetTexture = previousTarget; RenderTexture.active = previousActive;
            Destroy(image); target.Release(); Destroy(target);
        }
    }
    void Finish(bool success, string detail)
    {
        if (done) return;
        done = true;
        Debug.Log("WORKSHOP40 " + (success ? "PASS: " : "FAIL: ") + detail);
        NeonWorkshop40Validation.Cleanup();
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
