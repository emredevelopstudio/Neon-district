#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Automated screenshot from the existing on-foot gameplay camera in the real
// OpenWorld scene. The player is deliberately transferred to a checked test
// position; the screenshot is not a keyboard or real driving test.
[InitializeOnLoad]
public static class NeonVillaGalleryGameCameraCapture
{
    private const string Flag = "NeonVillaGalleryGameCameraCapture.Running";
    static NeonVillaGalleryGameCameraCapture() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Graphics device is required for game camera capture.");
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            Debug.LogError("VILLA GAME CAMERA NOT STARTED: " + e);
            if (SessionState.GetBool(Flag, false))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                { NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
                NeonPhase5AIsolatedPrefs.End(Flag);
            }
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP villa game camera capture").AddComponent<NeonVillaGalleryGameCameraCaptureRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool success) { NeonPhase5AIsolatedPrefs.Complete(Flag, success); }
}

public sealed class NeonVillaGalleryGameCameraCaptureRunner : MonoBehaviour
{
    private static readonly string[] Models = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    private IEnumerator Start()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        GarageFirstPerson walker = null;
        try
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) || !NeonSaveSystem.IsDiagnosticRun)
                throw new InvalidOperationException("Test save isolation missing.");
            var pause = FindFirstObjectByType<NeonPauseMenu>();
            var transition = FindFirstObjectByType<VillaGarageTransition>();
            walker = FindFirstObjectByType<GarageFirstPerson>();
            if (pause == null || transition == null || walker == null || !pause.StartInHouse() ||
                !transition.InVilla || !walker.IsOnFoot || walker.PlayerTransform == null)
                throw new InvalidOperationException("Existing villa entry did not start the on-foot session.");
        }
        catch (Exception e)
        { Debug.LogError("VILLA GAME CAMERA FAIL: " + e); NeonVillaGalleryGameCameraCapture.Finish(false); yield break; }
        yield return null; yield return new WaitForFixedUpdate();
        try
        {
            Vector3 position = new Vector3(0f, VillaInteriorEnvironment.Level + .06f, 13.3f);
            if (!walker.TryTransferFoot(position, Quaternion.Euler(0f, 180f, 0f)))
                throw new InvalidOperationException("Collision-checked on-foot test position at z=13.3 is blocked.");
        }
        catch (Exception e)
        { Debug.LogError("VILLA GAME CAMERA FAIL: " + e); NeonVillaGalleryGameCameraCapture.Finish(false); yield break; }
        // Allow the actual foot controller and any automatic passage door to
        // update normally after the deliberately reported test repositioning.
        for (int i = 0; i < 8; i++) yield return null;
        yield return new WaitForFixedUpdate();
        try
        {
            Capture(walker);
            NeonVillaGalleryGameCameraCapture.Finish(true);
        }
        catch (Exception e)
        { Debug.LogError("VILLA GAME CAMERA FAIL: " + e); NeonVillaGalleryGameCameraCapture.Finish(false); }
    }

    private static void Capture(GarageFirstPerson walker)
    {
        if (!walker.IsOnFoot || walker.PlayerTransform == null) throw new InvalidOperationException("On-foot session ended.");
        Camera camera = walker.PlayerTransform.GetComponentInChildren<Camera>(true);
        var car = FindFirstObjectByType<PrototypeCarController>();
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var owned = FindFirstObjectByType<GarageVehicleCollection>();
        if (camera == null || !camera.isActiveAndEnabled || camera != Camera.main || selection == null || owned == null)
            throw new InvalidOperationException("Existing active main walking camera or selection is missing.");
        int ownedCount = 0;
        foreach (string id in Models)
        {
            bool has = false;
            foreach (string actual in owned.OwnedVehicleIds) if (actual == id) has = true;
            if (!has) throw new InvalidOperationException("Diagnostic ownership is missing " + id);
            ownedCount++;
        }
        if (ownedCount != 4 || selection.ParkedCount != 3 || VillaInteriorEnvironment.ParkingPlaces.Length != 6)
            throw new InvalidOperationException("Expected four owned cars, three parked displays and six actual bays.");
        float oldAspect = camera.aspect;
        RenderTexture oldTarget = camera.targetTexture;
        RenderTexture oldActive = RenderTexture.active;
        var texture = new RenderTexture(1920, 1080, 24);
        Texture2D image = null;
        try
        {
            // The game camera is reused, without moving it or changing its
            // FOV. Only the temporary output target/aspect uses 16:9.
            camera.targetTexture = texture;
            camera.aspect = 16f / 9f;
            Physics.SyncTransforms();
            Debug.Log("VILLA GAME CAMERA: pos=" + camera.transform.position.ToString("F3") +
                " rotation=" + camera.transform.eulerAngles.ToString("F2") + " verticalFov=" + camera.fieldOfView.ToString("F2") +
                "; aspect=16:9; player was transferred to a collision-checked on-foot position; actual four owned models, two empty bays.");
            for (int i = 0; i < VillaInteriorEnvironment.ParkingPlaces.Length; i++)
            {
                Vector3 bay = VillaInteriorEnvironment.ParkingPlaces[i];
                // All four corners of the real 3.3 x 5.8 m floor inlay must be
                // visible, not just an artificially chosen anchor point.
                foreach (float dx in new[] { -1.65f, 1.65f })
                    foreach (float dz in new[] { -2.9f, 2.9f })
                    {
                        Vector3 p = camera.WorldToViewportPoint(bay + new Vector3(dx, .025f, dz));
                        if (p.z <= 0f || p.x < .005f || p.x > .995f || p.y < .005f || p.y > .995f)
                            throw new InvalidOperationException("Bay " + (i + 1) + " inlay corner is outside actual game camera: " + p);
                    }
                Vector3 target = bay + Vector3.up * .55f;
                Vector3 direction = target - camera.transform.position;
                RaycastHit[] hits = Physics.RaycastAll(camera.transform.position, direction.normalized, direction.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                string obstruction = "none";
                foreach (RaycastHit hit in hits)
                {
                    if (hit.collider == null || hit.collider.transform.IsChildOf(walker.PlayerTransform)) continue;
                    obstruction = hit.collider.name;
                    break;
                }
                Debug.Log("VILLA GAME CAMERA BAY " + (i + 1) + ": inlay corners within view; first line-of-sight hit=" + obstruction);
            }
            // A camera framing check also includes visible vehicle bounds,
            // rather than accepting only six theoretical anchor points.
            foreach (string id in Models)
            {
                Transform model = id == selection.ActiveVehicleId ? car.transform : GameObject.Find("Villa parked - " + id)?.transform;
                if (model == null) throw new InvalidOperationException("Actual visible model missing: " + id);
                bool any = false;
                Bounds bounds = new Bounds();
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
                {
                    if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.bounds.size.sqrMagnitude < .0001f) continue;
                    if (!any) { bounds = renderer.bounds; any = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
                if (!any) throw new InvalidOperationException("No visible renderer for " + id);
                Vector3 min = bounds.min, max = bounds.max;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 world = new Vector3((corner & 1) == 0 ? min.x : max.x,
                        (corner & 2) == 0 ? min.y : max.y, (corner & 4) == 0 ? min.z : max.z);
                    Vector3 p = camera.WorldToViewportPoint(world);
                    if (p.z <= 0f || p.x < 0f || p.x > 1f || p.y < 0f || p.y > 1f)
                        throw new InvalidOperationException("Visible model bounds clipped: " + id + " viewport=" + p + " bounds=" + bounds);
                }
                Debug.Log("VILLA GAME CAMERA MODEL " + id + ": visible renderer bounds within image: " + bounds);
            }
            camera.Render();
            RenderTexture.active = texture;
            image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            image.Apply();
            string folder = Path.Combine("Projektmaterial", "Vorschauen");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "Villa31_Spielkamera_" + Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllBytes(path, image.EncodeToPNG());
            Debug.Log("VILLA GAME CAMERA PASS: " + Path.GetFullPath(path) + "; actual gameplay camera rendered offscreen in isolated playmode, no IMGUI HUD, no keyboard or physical driving test.");
        }
        finally
        {
            camera.targetTexture = oldTarget;
            camera.aspect = oldAspect;
            RenderTexture.active = oldActive;
            if (image != null) Destroy(image);
            Destroy(texture);
        }
    }
}
#endif
