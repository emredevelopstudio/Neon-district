using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Work uses unscaled frames: the main menu deliberately keeps timeScale at zero.
// Assets remain resident across the scene reload used to restore the saved game.
public sealed class NeonMenuPreloader : MonoBehaviour
{
    [Serializable] public sealed class Catalog { public string[] materials; }
    static NeonMenuPreloader instance;
    public static bool Ready { get; private set; }
    public static bool Running { get; private set; }
    public static float Progress { get; private set; }
    public static string Error { get; private set; }
    public static string Stage { get; private set; }
    public static bool UsedCache { get; private set; }
    readonly List<UnityEngine.Object> resident = new List<UnityEngine.Object>();
    bool worldPhase, overlapWorld;
    Coroutine parallelWorld;
    bool parallelWorldDone;
    Exception parallelWorldError;
    double nextDiagnostic;
    float resourceProgress, materialProgress;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { instance = null; Ready = Running = UsedCache = false; Progress = 0; Error = null; Stage = null; }

    public static void EnsureStarted(bool retry = false)
    {
        if (Running || Ready || (Error != null && !retry)) return;
        if (instance == null)
        {
            instance = new GameObject("Main menu background preparation").AddComponent<NeonMenuPreloader>();
            DontDestroyOnLoad(instance.gameObject);
        }
        instance.StartCoroutine(instance.Run());
    }

    void Update()
    {
        if (Running)
        {
            // A disk-cache hit still loads textures and warms the real world.
            // Report both operations instead of holding the display at 0%.
            float world = worldPhase || parallelWorld != null || parallelWorldDone ? NeonWorldLoading.Progress : 0;
            float measured = UsedCache ? .55f * resourceProgress + .44f * world :
                .35f * resourceProgress + .35f * materialProgress + .29f * world;
            Progress = Mathf.Max(Progress, Mathf.Min(.99f, measured));
            if (worldPhase) Stage = NeonWorldLoading.Stage ?? "Umgebung wird vorbereitet …";
        }
        if (Running && Time.realtimeSinceStartupAsDouble > nextDiagnostic)
        {
            nextDiagnostic = Time.realtimeSinceStartupAsDouble + 10;
            Debug.Log("MENU PRELOAD: stage=" + Stage + "; progress=" + Progress.ToString("F3") + "; focused=" + Application.isFocused);
        }
    }

    IEnumerator Run()
    {
        Running = true; Ready = UsedCache = false; Error = null; Progress = 0; Stage = "Texturen und Fahrzeuge werden geladen …";
        resourceProgress = materialProgress = 0;
        parallelWorldDone = false; parallelWorldError = null;
        bool previousBackground = Application.runInBackground;
        int previousUploadSlice = QualitySettings.asyncUploadTimeSlice;
        int previousUploadBuffer = QualitySettings.asyncUploadBufferSize;
        ThreadPriority previousLoadingPriority = Application.backgroundLoadingPriority;
        Application.runInBackground = true;
        double start = Time.realtimeSinceStartupAsDouble;
        var stack = new Stack<IEnumerator>(); stack.Push(Work());
        try
        {
            // Flatten nested iterators so exceptions cannot leave a permanent
            // 0% running flag. Wait instructions still go to Unity normally.
            while (stack.Count > 0)
            {
                object next = null; bool moved = false;
                try
                {
                    if (Time.realtimeSinceStartupAsDouble - start > 300) throw new TimeoutException("Vorbereitung: " + Stage);
                    moved = stack.Peek().MoveNext();
                    if (moved) next = stack.Peek().Current;
                }
                catch (Exception ex) { Error = ex.Message; Debug.LogException(ex); break; }
                if (!moved) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                if (next is IEnumerator child) stack.Push(child);
                else yield return next;
            }
            if (Error == null)
            {
                Ready = true; Progress = 1; Stage = "Bereit";
                Debug.Log("MENU PRELOAD READY: resident=" + resident.Count + "; seconds=" + (Time.realtimeSinceStartupAsDouble - start).ToString("F2"));
            }
        }
        finally
        {
            if (parallelWorld != null) { StopCoroutine(parallelWorld); parallelWorld = null; }
            while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
            worldPhase = false; Running = false;
            if (!Ready && Error == null) Error = "Vorbereitung unterbrochen";
            Application.runInBackground = previousBackground;
            QualitySettings.asyncUploadTimeSlice = previousUploadSlice;
            QualitySettings.asyncUploadBufferSize = previousUploadBuffer;
            Application.backgroundLoadingPriority = previousLoadingPriority;
        }
    }

    IEnumerator Work()
    {
        yield return null; // render the menu before the first asset request
        var catalogRequest = Resources.LoadAsync<TextAsset>("NeonMenu/PreloadPaths");
        yield return catalogRequest;
        var text = catalogRequest.asset as TextAsset;
        if (text == null) throw new InvalidOperationException("Texturverzeichnis fehlt");
        var catalog = JsonUtility.FromJson<Catalog>(text.text);
        if (catalog == null || catalog.materials == null || catalog.materials.Length == 0) throw new InvalidOperationException("Texturverzeichnis ist leer");
        string signature = NeonMenuPreloadCache.Signature(text.text), cachePath = NeonMenuPreloadCache.PathForRun();
        UsedCache = NeonMenuPreloadCache.Valid(cachePath, signature);
        // Same-binary measurement control, available only to the isolated
        // startup probe. Normal play always uses the overlapping path.
        string[] args = Environment.GetCommandLineArgs();
        bool serialControl = Array.IndexOf(args, "-neon-menu-preload-check") >= 0 &&
            Array.IndexOf(args, "-neon-preload-serial-control") >= 0;
        overlapWorld = UsedCache || !serialControl;
        Debug.Log("MENU PRELOAD CACHE: " + (UsedCache ? "HIT" : "MISS"));
        Debug.Log("MENU PRELOAD SCHEDULING: " + (overlapWorld ? "overlap" : "serial-control"));
        double resourceStart = Time.realtimeSinceStartupAsDouble;
        var materials = new HashSet<Material>();
        // Material dependencies include their real texture assets. Async loads
        // use Unity's upload queue rather than a fake timer-driven percentage.
        {
            // Gameplay's 2ms/16MB upload limits unnecessarily serialize a
            // paused menu's cached textures. Temporarily enlarge that budget;
            // Run's finally restores the user's gameplay configuration.
            QualitySettings.asyncUploadTimeSlice = Mathf.Max(16, QualitySettings.asyncUploadTimeSlice);
            QualitySettings.asyncUploadBufferSize = Mathf.Max(128, QualitySettings.asyncUploadBufferSize);
            Application.backgroundLoadingPriority = ThreadPriority.High;
            // A disk cache cannot retain RAM textures after exit. Read actual
            // dependencies concurrently and retain the complete world gate.
            var requests = new ResourceRequest[catalog.materials.Length];
            for (int i = 0; i < requests.Length; i++) requests[i] = Resources.LoadAsync<Material>(catalog.materials[i]);
            var collection = FindAnyObjectByType<GarageVehicleCollection>();
            var vehicleRequests = new List<ResourceRequest>();
            if (collection != null) foreach (string id in collection.OwnedVehicleIds)
                vehicleRequests.Add(Resources.LoadAsync<GameObject>(VillaVehicleSelection.ResourcePath(id)));
            // Queue texture/vehicle IO first, then overlap the complete world
            // gate on cold starts as well as cache hits. Each GPU preparation
            // still renders all its materials and waits for its own readback.
            if (overlapWorld) parallelWorld = StartCoroutine(PrepareWorldInBackground());
            bool complete = false;
            while (!complete)
            {
                ThrowIfWorldFailed();
                complete = true;
                float loaded = 0;
                foreach (var request in requests) { complete &= request.isDone; loaded += request.progress; }
                foreach (var request in vehicleRequests) { complete &= request.isDone; loaded += request.progress; }
                resourceProgress = loaded / Mathf.Max(1, requests.Length + vehicleRequests.Count);
                if (!complete) yield return null;
            }
            for (int i = 0; i < requests.Length; i++)
            {
                var material = requests[i].asset as Material;
                if (material == null) throw new InvalidOperationException("Material fehlt: " + catalog.materials[i]);
                materials.Add(material); resident.Add(material);
            }
            foreach (var request in vehicleRequests)
            {
                var prefab = request.asset as GameObject;
                if (prefab == null) continue; // the original BMW may live in the scene
                resident.Add(prefab);
                foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                    foreach (var material in renderer.sharedMaterials) if (material != null) materials.Add(material);
            }
        }
        Debug.Log("MENU PRELOAD RESOURCES: seconds=" + (Time.realtimeSinceStartupAsDouble - resourceStart).ToString("F2"));
        foreach (var material in Resources.FindObjectsOfTypeAll<Material>()) if (material != null) materials.Add(material);
        foreach (var material in materials)
        {
            resident.Add(material);
            foreach (string property in material.GetTexturePropertyNames())
            {
                var texture = material.GetTexture(property);
                if (texture != null) resident.Add(texture);
            }
        }
        if (!UsedCache)
        {
            Stage = "Grafik wird vorbereitet …";
            yield return WarmMaterials(materials);
        }
        Stage = "Umgebung wird vorbereitet …"; worldPhase = true;
        if (overlapWorld)
        {
            while (!parallelWorldDone) yield return null;
            parallelWorld = null;
            ThrowIfWorldFailed();
        }
        else yield return NeonWorldLoading.PrepareForMenu();
        if (!NeonWorldLoading.Succeeded) throw new InvalidOperationException(NeonWorldLoading.Error ?? "Umgebung nicht bereit");
        worldPhase = false;
        // Mark successful preparation only after GPU/world readiness, never
        // after merely starting a request or after a failed/cancelled run.
        if (!UsedCache && signature == NeonMenuPreloadCache.Signature(text.text))
        {
            try { NeonMenuPreloadCache.Write(cachePath, signature); }
            catch (Exception ex) { Debug.LogWarning("Menu preparation cache could not be written: " + ex.Message); }
        }
    }

    void ThrowIfWorldFailed()
    {
        if (parallelWorldError != null)
            throw new InvalidOperationException("Umgebung: " + parallelWorldError.Message, parallelWorldError);
        if (parallelWorldDone && !NeonWorldLoading.Succeeded)
            throw new InvalidOperationException(NeonWorldLoading.Error ?? "Umgebung nicht bereit");
    }

    IEnumerator PrepareWorldInBackground()
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(NeonWorldLoading.PrepareForMenu());
        try
        {
            while (stack.Count > 0)
            {
                object next = null; bool moved = false;
                try
                {
                    moved = stack.Peek().MoveNext();
                    if (moved) next = stack.Peek().Current;
                }
                catch (Exception ex) { parallelWorldError = ex; break; }
                if (!moved) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                if (next is IEnumerator child) stack.Push(child);
                else yield return next;
            }
        }
        finally
        {
            while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
            parallelWorldDone = true;
        }
    }

    IEnumerator WarmMaterials(HashSet<Material> materials)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) throw new InvalidOperationException("Grafikgerät fehlt");
        GameObject cube = null, cameraOwner = null;
        RenderTexture target = null;
        Texture2D fence = null;
        try
        {
            cameraOwner = new GameObject("Hidden material preparation") { hideFlags = HideFlags.HideAndDontSave };
            var camera = cameraOwner.AddComponent<Camera>(); camera.enabled = false;
            camera.transform.position = new Vector3(0, 12000, 0);
            camera.cullingMask = 1 << 31; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.nearClipPlane = .1f; camera.farClipPlane = 10; camera.useOcclusionCulling = false;
            camera.allowHDR = true; camera.allowMSAA = false;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            target = new RenderTexture(64, 64, 24) { hideFlags = HideFlags.HideAndDontSave };
            if (!target.Create()) throw new InvalidOperationException("Shader-Renderziel fehlt");
            camera.targetTexture = target;
            cube = GameObject.CreatePrimitive(PrimitiveType.Cube); cube.name = "Hidden shader sample";
            cube.hideFlags = HideFlags.HideAndDontSave; cube.layer = 31;
            cube.transform.position = camera.transform.position + Vector3.forward * 2.5f;
            Destroy(cube.GetComponent<Collider>());
            var renderer = cube.GetComponent<Renderer>();
            int count = 0;
            var batchClock = System.Diagnostics.Stopwatch.StartNew();
            int batchCount = 0;
            foreach (var material in materials)
            {
                ThrowIfWorldFailed();
                // A vehicle can replace its rain material while this coroutine yields.
                if (material != null && material.shader != null && material.shader.isSupported && !material.shader.name.StartsWith("Hidden/", StringComparison.Ordinal))
                { renderer.sharedMaterial = material; camera.Render(); }
                count++; materialProgress = count / (float)Mathf.Max(1, materials.Count);
                // Keep the menu responsive without spending a whole frame on
                // every single material. Each material is still rendered.
                if (++batchCount >= 12 || batchClock.Elapsed.TotalMilliseconds >= 8)
                {
                    yield return null;
                    batchCount = 0; batchClock.Restart();
                }
            }
            fence = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var oldTarget = RenderTexture.active;
            try { RenderTexture.active = target; fence.ReadPixels(new Rect(32, 32, 1, 1), 0, 0, false); }
            finally { RenderTexture.active = oldTarget; }
            Debug.Log("MENU SHADER PREPARATION PASS: materials=" + materials.Count + "; GPU readback complete");
        }
        finally
        {
            if (cube != null) Destroy(cube);
            if (cameraOwner != null) Destroy(cameraOwner);
            if (target != null) { target.Release(); Destroy(target); }
            if (fence != null) Destroy(fence);
        }
    }
}
