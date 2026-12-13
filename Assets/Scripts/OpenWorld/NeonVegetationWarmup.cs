using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Called by the loading gate. Warm the resident meadow and original tree banks
// through the current URP configuration, separately from vegetation tiles.
public static class NeonVegetationWarmup
{
    const int PlantCount = 8, GrassMeshCount = PlantCount + 4, GrassMaterialCount = PlantCount + 2;
    const int TreeLods = 3, MeshCount = GrassMeshCount + 9, MaterialCount = GrassMaterialCount + 3, WarmLayer = 31, Frames = 3;
    static readonly string[] TreeParts = { "Bark", "Branches", "Leaves" };
    const double TimeoutSeconds = 45;
    static bool preparing;
    // Keep the loaded bank resident across later location changes.
    static Mesh[] residentMeshes;
    static Material[] residentMaterials;
    static RenderPipelineAsset preparedPipeline;
    public static bool Ready { get; private set; }
    public static string Error { get; private set; }
    public static float Progress { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        Ready = preparing = false; Error = null; Progress = 0;
        preparedPipeline = null;
        residentMeshes = null; residentMaterials = null;
    }

    public static IEnumerator Prepare()
    {
        // A quality change creates a different URP/MSAA configuration. Its GPU
        // variants must be prepared before the next loading gate releases it.
        if (Ready && preparedPipeline == GraphicsSettings.currentRenderPipeline) yield break;
        Ready = false;
        if (preparing)
        {
            while (preparing) yield return null;
            yield break;
        }
        // A later explicit loading attempt may retry a cancelled/failed run.
        Error = null; Progress = 0; preparing = true;
        IEnumerator work = PrepareCore();
        try
        {
            while (true)
            {
                bool next = false;
                // Catch iterator failures here so the gate receives an error
                // instead of an unhandled coroutine with readiness stuck false.
                try { next = work.MoveNext(); }
                catch (Exception exception) { Fail(exception); }
                if (Error != null || !next) break;
                yield return work.Current;
            }
            if (Error == null) { Ready = true; Progress = 1; }
        }
        finally
        {
            try { (work as IDisposable)?.Dispose(); }
            finally
            {
                preparing = false;
                if (!Ready && Error == null) Error = "Die Grasvorbereitung wurde unterbrochen.";
                if (!Ready) { residentMeshes = null; residentMaterials = null; }
            }
        }
    }

    static void Fail(Exception exception)
    {
        Error = "Die Grasgrafik konnte nicht vorbereitet werden: " + exception.Message;
        Debug.LogException(exception);
    }

    static void CheckDeadline(double start)
    {
        if (Time.realtimeSinceStartupAsDouble - start > TimeoutSeconds)
            throw new TimeoutException("Zeitlimit beim Vorladen der Grasgrafik.");
    }

    static IEnumerator PrepareCore()
    {
        double start = Time.realtimeSinceStartupAsDouble;
        if (!SystemInfo.supportsInstancing || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("GPU-Instancing ist nicht verfügbar.");
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline == null) throw new InvalidOperationException("Die erwartete URP-Pipeline ist nicht aktiv.");

        var requests = new ResourceRequest[MeshCount + MaterialCount];
        for (int i = 0; i < MeshCount; i++)
        {
            string name = i >= GrassMeshCount ? TreeParts[(i - GrassMeshCount) / TreeLods] + (i - GrassMeshCount) % TreeLods :
                i < PlantCount ? "Plant" + i : i < PlantCount + 2 ? "Medium" + (i - PlantCount) : i == PlantCount + 2 ? "DistantGrass" : "SwardCanopy";
            requests[i] = Resources.LoadAsync<Mesh>("NeonNature/" + name);
        }
        for (int i = 0; i < MaterialCount; i++)
            requests[MeshCount + i] = Resources.LoadAsync<Material>("NeonNature/" + (i >= GrassMaterialCount ? TreeParts[i - GrassMaterialCount] :
                i < PlantCount ? "Plant" + i : i == PlantCount ? "DistantGrass" : "SwardCanopy"));
        while (true)
        {
            CheckDeadline(start);
            bool complete = true; float progress = 0;
            foreach (var request in requests) { complete &= request.isDone; progress += request.progress; }
            Progress = .7f * progress / requests.Length;
            if (complete) break;
            yield return null;
        }
        var meshes = new Mesh[MeshCount]; var materials = new Material[MaterialCount];
        for (int i = 0; i < MeshCount; i++)
        {
            meshes[i] = requests[i].asset as Mesh;
            if (meshes[i] == null || meshes[i].vertexCount == 0)
                throw new InvalidOperationException("Grasmesh fehlt: Bankindex " + i);
        }
        for (int i = 0; i < MaterialCount; i++)
        {
            var material = requests[MeshCount + i].asset as Material;
            if (material == null || material.shader == null || !material.shader.isSupported ||
                !material.enableInstancing || material.GetTexture("_BaseMap") == null)
                throw new InvalidOperationException("Grasmaterial oder Instancing fehlt: Bankindex " + i);
            materials[i] = material;
        }

        GameObject owner = null; Camera camera = null; RenderTexture target = null; Texture2D completion = null;
        Action<ScriptableRenderContext, Camera> draw = null;
        int submitted = 0, callbacks = 0;
        Exception drawFailure = null;
        try
        {
            owner = new GameObject("Vegetation GPU preparation") { hideFlags = HideFlags.HideAndDontSave };
            camera = owner.AddComponent<Camera>(); camera.enabled = false;
            camera.cullingMask = 1 << WarmLayer; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black; camera.nearClipPlane = .05f; camera.farClipPlane = 20;
            camera.fieldOfView = 55; camera.aspect = 256f / 144f;
            camera.allowHDR = pipeline.supportsHDR; camera.allowMSAA = true;
            camera.useOcclusionCulling = false;
            // Above all world geometry, untagged, and drawn only into its own RT.
            // Neither lights nor the production cameras/materials are changed.
            camera.transform.SetPositionAndRotation(new Vector3(0, 10001, 0), Quaternion.LookRotation(new Vector3(0, -.12f, 1)));
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderShadows = true; data.renderPostProcessing = false;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.requiresDepthOption = CameraOverrideOption.Off;
            target = new RenderTexture(256, 144, 24, pipeline.supportsHDR ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default)
            { name = "Vegetation preparation target", hideFlags = HideFlags.HideAndDontSave, antiAliasing = pipeline.msaaSampleCount };
            if (!target.Create()) throw new InvalidOperationException("Renderziel für Grasvorbereitung konnte nicht erstellt werden.");
            camera.targetTexture = target;
            var matrices = new Matrix4x4[MeshCount][];
            for (int i = 0; i < MeshCount; i++)
            {
                matrices[i] = new Matrix4x4[2];
                for (int instance = 0; instance < 2; instance++)
                    matrices[i][instance] = Matrix4x4.TRS(new Vector3((i % 3 - 1) * 1.5f + instance * .3f, 10000, 4.5f + i / 3 * 1.4f),
                        Quaternion.Euler(0, instance * 43, 0), Vector3.one * (i < GrassMeshCount ? .85f : .45f));
            }
            var block = new MaterialPropertyBlock(); block.SetVector("_Fade", new Vector4(0, 0, 100, 120));
            draw = (context, current) =>
            {
                if (current != camera) return;
                callbacks++;
                try
                {
                    for (int i = 0; i < MeshCount; i++)
                    {
                        int material = i >= GrassMeshCount ? GrassMaterialCount + (i - GrassMeshCount) / TreeLods :
                            i < PlantCount ? i : i < PlantCount + 2 ? i - PlantCount : i == PlantCount + 2 ? PlantCount : PlantCount + 1;
                        bool castsShadows = i < PlantCount || (i >= GrassMeshCount && (i - GrassMeshCount) % TreeLods < 2);
                        Graphics.DrawMeshInstanced(meshes[i], 0, materials[material], matrices[i], 2, block,
                            castsShadows ? ShadowCastingMode.On : ShadowCastingMode.Off, true, WarmLayer, camera, LightProbeUsage.Off);
                        submitted++;
                    }
                }
                catch (Exception exception) { drawFailure = exception; }
            };
            RenderPipelineManager.beginCameraRendering += draw;
            for (int frame = 0; frame < Frames; frame++)
            {
                CheckDeadline(start);
                int before = callbacks;
                // Existing Windows nature QA uses this same URP Camera.Render
                // path; the callback submits the real instanced production bank.
                camera.Render();
                if (drawFailure != null) throw drawFailure;
                if (callbacks == before) throw new InvalidOperationException("URP hat den Grasvorbereitungs-Render nicht ausgeführt.");
                Progress = .7f + .25f * (frame + 1) / Frames;
                yield return null;
            }
            CheckDeadline(start);
            // A tiny synchronous readback waits for the submitted GPU work;
            // merely queuing draw calls is not enough to declare readiness.
            completion = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var previous = RenderTexture.active;
            try { RenderTexture.active = target; completion.ReadPixels(new Rect(128, 72, 1, 1), 0, 0, false); }
            finally { RenderTexture.active = previous; }
            residentMeshes = meshes; residentMaterials = materials; preparedPipeline = pipeline;
            Debug.Log($"VEGETATION WARMUP PASS: meshes={MeshCount}; materials={MaterialCount}; instancedDraws={submitted}; frames={Frames}; GPU readback complete; current URP settings; elapsedMs={(Time.realtimeSinceStartupAsDouble - start) * 1000:F1}");
        }
        finally
        {
            if (draw != null) RenderPipelineManager.beginCameraRendering -= draw;
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
            if (completion != null) UnityEngine.Object.Destroy(completion);
            if (owner != null) UnityEngine.Object.Destroy(owner);
        }
    }
}
