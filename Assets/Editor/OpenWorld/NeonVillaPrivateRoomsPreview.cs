#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Geometry-only review in an empty scene. This is not a gameplay or lighting test.
[InitializeOnLoad]
public static class NeonVillaPrivateRoomsPreview
{
    private const string Running = "NeonVillaPrivateRoomsPreview.Running";
    static NeonVillaPrivateRoomsPreview() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode ||
            SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("A play session or isolated test is already active.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("A scene has unsaved changes; preview cancelled.");
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string p = path.Replace(Path.DirectorySeparatorChar, '/');
            if (p.Contains("/Editor/") || p.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source = File.ReadAllText(path);
            if (Regex.IsMatch(source, @"\bPlayerPrefs\s*\.") &&
                (!source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") || source.Contains("UnityEngine.PlayerPrefs")))
                throw new InvalidOperationException("Unisolated PlayerPrefs: " + p);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Running, true);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP isolated villa preview").AddComponent<NeonVillaPrivateRoomsPreviewRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }

    public static void Cleanup()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonVillaPrivateRoomsPreviewRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
        { Finish(false, "Graphics device unavailable"); yield break; }
        if (SceneManager.GetActiveScene().path != "" || FindFirstObjectByType<NeonSaveSystem>() != null)
        { Finish(false, "Preview scene is not isolated"); yield break; }
        var villa = VillaInteriorEnvironment.EnsureCreated();
        if (villa == null || villa.GarageFloor == null)
        { Finish(false, "Villa interior could not be created"); yield break; }
        var cameraObject = new GameObject("TEMP villa preview camera");
        var cam = cameraObject.AddComponent<Camera>();
        cam.fieldOfView = 65f;
        cam.nearClipPlane = .08f;
        cam.farClipPlane = 80f;
        // Create the exterior in this isolated empty scene and allow its
        // one-frame startup coroutine to finish before the capture.
        new GameObject("TEMP villa exterior preview").AddComponent<NeonVillaExterior>();
        yield return null;
        yield return null;
        yield return null;
        yield return null;
        yield return null;
        string folder = Path.Combine("Projektmaterial", "Vorschauen", "VillaIsoliert_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            Capture(cam, folder, "schlafzimmer.png", new Vector3(-3.1f, 1001.65f, 36.1f), new Vector3(-7f, 1001.2f, 40f));
            Capture(cam, folder, "bad.png", new Vector3(3.2f, 1001.65f, 36.1f), new Vector3(8f, 1001.4f, 40f));
            Capture(cam, folder, "garage.png", new Vector3(0f, 1001.65f, 11f), new Vector3(0f, 1001.5f, -3f));
            Transform support = FindChild(villa.transform, "Sa Cala freestanding structural support");
            if (support == null) throw new InvalidOperationException("Freestanding structural support missing from preview.");
            Capture(cam, folder, "garage-boegen-und-stuetze.png", new Vector3(-1.4f, 1002.1f, 4f), support.position + Vector3.up * 2.1f);
            CaptureHouseGarageConnection(cam, folder, villa.transform);
            CaptureAllBaysDiagnostic(cam, folder, villa, "sechs-stellplaetze-diagnostik-dach-ausgeblendet.png");
            Capture(cam, folder, "garage-einfahrt-detail.png", new Vector3(0f, 1002.1f, -7.8f), new Vector3(0f, 1000.1f, -13f));
            Capture(cam, folder, "garage-panorama.png", new Vector3(-1f, 1001.65f, -2f), new Vector3(-7.5f, 1002.65f, 13.5f));
            Capture(cam, folder, "sofa.png", new Vector3(-3.8f, 1001.65f, 23.5f), new Vector3(-7.2f, 1000.85f, 27f));
            Capture(cam, folder, "wohnzimmer.png", new Vector3(0f, 1001.65f, 20f), new Vector3(-5f, 1001.4f, 30f));
            Capture(cam, folder, "terrasse.png", new Vector3(13.5f, 1001.7f, 30.4f), new Vector3(20f, 1000.8f, 26f));
            Capture(cam, folder, "terrassenliegen.png", new Vector3(17f, 1001.6f, 26f), new Vector3(14.65f, 1000.5f, 22.8f));
            Capture(cam, folder, "essbereich.png", new Vector3(3f, 1001.7f, 25f), new Vector3(18f, 1001f, 26f));
            if (GameObject.Find("Villa garage west wall") == null)
                throw new InvalidOperationException("Exterior startup did not complete.");
            var sunObject = new GameObject("TEMP preview sun");
            var sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1f;
            sunObject.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
            Capture(cam, folder, "aussen.png", new Vector3(2f, 13f, -14f), new Vector3(-18f, 5f, 3f));
            Capture(cam, folder, "haupteingang.png", new Vector3(-7f, 1.7f, 10.45f), new Vector3(-13f, 1.65f, 10.45f));
            Capture(cam, folder, "dachterrasse.png", new Vector3(-6f, 18f, -12f), new Vector3(-19f, 7.3f, .6f));
            Capture(cam, folder, "eingang-begruenung.png", new Vector3(-7f, 2f, -10f), new Vector3(-13.35f, 1.3f, -7.1f));
            CaptureFourTemporaryModels(cam, folder, villa);
        }
        catch (Exception ex) { Finish(false, ex.ToString()); yield break; }
        Finish(true, "Isolated geometry preview; four temporary display meshes only in explicitly named images, no ownership or gameplay: " + Path.GetFullPath(folder));
    }

    private static Transform FindChild(Transform root, string label)
    {
        foreach (Transform item in root.GetComponentsInChildren<Transform>(true))
            if (item.name == label) return item;
        return null;
    }

    private static void CaptureHouseGarageConnection(Camera cam, string folder, Transform root)
    {
        Transform left = FindChild(root, "House passage left hinge");
        if (left == null) throw new InvalidOperationException("House-garage single door hinge missing.");
        Quaternion leftBefore = left.localRotation;
        try
        {
            // Diagnostic isolated scene only: expose the actual doorway, then restore.
            left.localRotation = Quaternion.Euler(0f, 90f, 0f);
            Capture(cam, folder, "verbindung-wohnraum-garage-offene-tuer.png",
                new Vector3(0f, 1001.7f, 19.7f), new Vector3(0f, 1001.6f, 11.5f));
        }
        finally { left.localRotation = leftBefore; }
    }

    // Diagnostic overhead cutaway, not an unmodified in-game view: hide only
    // overhead renderers while shooting and draw six temporary bay outlines.
    private static void CaptureAllBaysDiagnostic(Camera cam, string folder, VillaInteriorEnvironment villa, string filename)
    {
        var hidden = new List<Renderer>();
        GameObject outlines = null;
        Mesh outlineMesh = null;
        Material outlineMaterial = null;
        bool wasOrthographic = cam.orthographic;
        float previousSize = cam.orthographicSize;
        try
        {
            foreach (Renderer item in villa.GetComponentsInChildren<Renderer>(true))
            {
                if (!item.enabled || item.bounds.min.y < VillaInteriorEnvironment.Level + 4f) continue;
                item.enabled = false;
                hidden.Add(item);
            }
            outlines = MakeBayOutlines(villa.transform, out outlineMesh, out outlineMaterial);
            cam.orthographic = true;
            cam.orthographicSize = 20f;
            Capture(cam, folder, filename, new Vector3(0f, 1026f, 0f), new Vector3(0f, 1000f, 0f));
        }
        finally
        {
            cam.orthographic = wasOrthographic;
            cam.orthographicSize = previousSize;
            foreach (Renderer item in hidden) if (item != null) item.enabled = true;
            if (outlines != null) { outlines.SetActive(false); Destroy(outlines); }
            if (outlineMesh != null) Destroy(outlineMesh);
            if (outlineMaterial != null) Destroy(outlineMaterial);
        }
    }

    private static GameObject MakeBayOutlines(Transform root, out Mesh mesh, out Material material)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) throw new InvalidOperationException("Diagnostic marker shader unavailable.");
        material = new Material(shader) { name = "TEMP diagnostic six-bay outlines", color = new Color(1f, .65f, .05f) };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", new Color(1f, .65f, .05f));
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        foreach (Vector3 world in VillaInteriorEnvironment.ParkingPlaces)
        {
            Vector3 p = root.InverseTransformPoint(world);
            float left = p.x - 1.9f, right = p.x + 1.9f, near = p.z - 2.8f, far = p.z + 2.8f;
            AddFlatRect(vertices, triangles, left, right, near, near + .09f);
            AddFlatRect(vertices, triangles, left, right, far - .09f, far);
            AddFlatRect(vertices, triangles, left, left + .09f, near, far);
            AddFlatRect(vertices, triangles, right - .09f, right, near, far);
        }
        mesh = new Mesh { name = "TEMP diagnostic six-bay outline mesh" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var go = new GameObject("TEMP six-bay diagnostic overlays (not gameplay)");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    private static void AddFlatRect(List<Vector3> vertices, List<int> triangles, float x0, float x1, float z0, float z1)
    {
        int i = vertices.Count;
        const float y = .09f;
        vertices.Add(new Vector3(x0, y, z0)); vertices.Add(new Vector3(x1, y, z0));
        vertices.Add(new Vector3(x0, y, z1)); vertices.Add(new Vector3(x1, y, z1));
        triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 1);
        triangles.Add(i + 1); triangles.Add(i + 2); triangles.Add(i + 3);
    }

    private static void CaptureFourTemporaryModels(Camera cam, string folder, VillaInteriorEnvironment villa)
    {
        MethodInfo create = typeof(VillaVehicleSelection).GetMethod("CreateModel", BindingFlags.NonPublic | BindingFlags.Static);
        if (create == null) throw new InvalidOperationException("Existing vehicle model normalization is unavailable.");
        string[] ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
        var temporary = new List<GameObject>();
        try
        {
            for (int i = 0; i < ids.Length; i++)
            {
                string resource = "GarageVehicles/" + (ids[i] == "bmw_m4_f82" ? "bmw_m4_f82_vorsteiner" : ids[i]);
                GameObject source = Resources.Load<GameObject>(resource);
                if (source == null) throw new InvalidOperationException("Display resource missing: " + resource);
                if (source.GetComponentInChildren<PrototypeCarController>(true) != null)
                    throw new InvalidOperationException("Display resource contains a vehicle controller: " + resource);
                var instance = create.Invoke(null, new object[] { source, 0f, "TEMP isolated display model " + ids[i], ids[i] }) as GameObject;
                if (instance == null) throw new InvalidOperationException("Display model could not be created: " + ids[i]);
                temporary.Add(instance);
                foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (MonoBehaviour behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
                foreach (Rigidbody body in instance.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
                instance.transform.position = VillaInteriorEnvironment.ParkingPlaces[i];
            }
            Capture(cam, folder, "garage-vier-temporaere-ausstellungsmodelle.png",
                new Vector3(0f, 1001.8f, 11.7f), new Vector3(0f, 1001.4f, -2f));
            CaptureAllBaysDiagnostic(cam, folder, villa, "vier-ausstellungsmodelle-sechs-plaetze-diagnostik-dach-ausgeblendet.png");
        }
        finally
        {
            foreach (GameObject item in temporary) if (item != null) { item.SetActive(false); Destroy(item); }
        }
    }

    private static void Capture(Camera cam, string folder, string filename, Vector3 position, Vector3 target)
    {
        Vector3 direction = target - position;
        Vector3 up = Mathf.Abs(Vector3.Dot(direction.normalized, Vector3.up)) > .999f ? Vector3.forward : Vector3.up;
        cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction, up));
        var previous = RenderTexture.active;
        var texture = new RenderTexture(1280, 720, 24);
        Texture2D image = null;
        try
        {
            cam.targetTexture = texture;
            cam.Render();
            RenderTexture.active = texture;
            image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            image.Apply();
            using (var stream = new FileStream(Path.Combine(folder, filename), FileMode.CreateNew, FileAccess.Write))
            {
                byte[] data = image.EncodeToPNG();
                stream.Write(data, 0, data.Length);
            }
        }
        finally
        {
            cam.targetTexture = null;
            RenderTexture.active = previous;
            if (image != null) Destroy(image);
            Destroy(texture);
        }
    }

    private static void Finish(bool success, string message)
    {
        if (success) Debug.Log("VILLA ISOLATED PREVIEW: " + message);
        else Debug.LogError("VILLA ISOLATED PREVIEW FAILED: " + message);
        NeonVillaPrivateRoomsPreview.Cleanup();
        if (Application.isBatchMode) EditorApplication.Exit(success ? 0 : 1);
        else EditorApplication.isPlaying = false;
    }
}
#endif
