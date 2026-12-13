using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Loading owns only its temporary input/time/overlay state. World streaming and
// vegetation continue on unscaled frames behind the opaque screen.
[DefaultExecutionOrder(-11000)]
public sealed class NeonWorldLoading : MonoBehaviour
{
    static NeonWorldLoading instance;
    public static bool IsLoading { get; private set; }
    public static bool Succeeded { get; private set; }
    public static float Progress { get; private set; }
    public static string Stage { get; private set; }
    public static string Error { get; private set; }
    public static int ReleaseCount { get; private set; }
    public static int LastReleaseFrame { get; private set; }
    public static int LastReleaseMissing { get; private set; }
    public static double LastLoadSeconds { get; private set; }
    public static bool MenuPreparation { get; private set; }
    static bool garageLaunchCover;
    public static void UseGarageLaunchCover() { garageLaunchCover = true; }
    public static void ClearGarageLaunchCover() { garageLaunchCover = false; }
    public static void ReleaseStartupHoldForRestore()
    {
        if (instance == null) return;
        instance.restoringStartup = true;
        instance.RestoreState();
    }
    readonly List<Behaviour> suspended = new List<Behaviour>();
    bool preparing, holdsState, restoringStartup, previousAudioPause, previousCursorVisible, previousRunInBackground;
    bool startupIntro;
    float introStarted;
    GUIStyle introMark, introName, introCaption;
    float previousTimeScale;
    CursorLockMode previousCursorLock;
    PrototypeCarController car;
    NeonInstancedGrass grass;
    M4F82FmodEngine fmod;
    Camera suppressedCamera;
    int previousCullingMask;
    bool suppressingCamera;

    // Keep the gameplay camera enabled for readiness/frustum checks. Only its
    // hidden world rendering is skipped; the separate GPU warmup camera is free.
    public static bool SuppressCameraRendering(Camera camera) => instance != null &&
        instance.suppressingCamera && camera != null && camera == instance.suppressedCamera;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState()
    {
        instance = null; IsLoading = Succeeded = false; Progress = 0;
        Stage = Error = null; ReleaseCount = LastReleaseFrame = LastReleaseMissing = 0;
        LastLoadSeconds = 0;
        MenuPreparation = garageLaunchCover = false;
    }
    static NeonWorldLoading Ensure()
    {
        if (instance == null) instance = new GameObject("World loading screen").AddComponent<NeonWorldLoading>();
        return instance;
    }
    public static void ShowStartupCover()
    {
        Ensure(); IsLoading = true; Succeeded = false; Progress = 0;
        Error = null; Stage = "Welt wird vorbereitet …";
    }
    public static void ShowIntro()
    {
        var loading = Ensure();
        loading.startupIntro = true;
        loading.introStarted = Time.realtimeSinceStartup;
        NeonStartIntro.Begin();
    }
    public static void DismissCover()
    {
        if (instance == null || !instance.preparing)
        {
            if (instance != null) instance.restoringStartup = false;
            if (instance != null) instance.startupIntro = false;
            if (instance != null) instance.RestoreState();
            IsLoading = false;
        }
    }
    public static IEnumerator PrepareCurrentArea()
    {
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer != null && streamer.player == null)
        {
            var activeCar = FindFirstObjectByType<PrototypeCarController>();
            if (activeCar != null) streamer.player = activeCar.transform;
        }
        Vector3 position = streamer != null && streamer.player != null ? streamer.player.position : Vector3.zero;
        yield return Ensure().PrepareArea(position);
    }
    public static IEnumerator PrepareForMenu()
    {
        MenuPreparation = true;
        try { yield return PrepareCurrentArea(); }
        finally { MenuPreparation = false; }
    }
    public static IEnumerator Prepare(Vector3 position) { yield return Ensure().PrepareArea(position); }
    // Fast travel: only cells within reach must exist before release.
    public static IEnumerator Prepare(Vector3 position, float reach) { yield return Ensure().PrepareArea(position, null, reach); }
    public static IEnumerator PrepareLocal(NeonInstancedGrass localGrass,Vector3 position)
    {
        if(localGrass==null||!localGrass.IsLocalSurface)throw new System.ArgumentException("An installed local meadow is required",nameof(localGrass));
        yield return Ensure().PrepareArea(position,localGrass);
    }

    IEnumerator PrepareArea(Vector3 position,NeonInstancedGrass localGrass=null,float reach=float.PositiveInfinity)
    {
        while (preparing) yield return null;
        preparing = true; IsLoading = true; Succeeded = false; Error = null; Progress = 0;
        restoringStartup = false;
        Stage = "Umgebung wird geladen …";
        double started = Time.realtimeSinceStartupAsDouble, deadline = started + 180;
        HoldState();
        System.Action<ScriptableRenderContext,Camera> viewRendered = null;
        try
        {
            SuppressWorldRendering(Camera.main);
            // Present the loading screen before requesting expensive preparation.
            yield return null;
            var streamer = FindFirstObjectByType<NeonWorldStreamer>();
            if (localGrass == null && position.x >= -NeonWorldStreamer.WorldMin && NeonSuzukaSite.Contains(position))
            {
                while (!NeonWorldMap.NeighborhoodReady(streamer, position))
                {
                    if (Expired(deadline, "Suzuka circuit")) yield break;
                    yield return null;
                }
                localGrass = NeonSuzukaRuntime.Instance != null ? NeonSuzukaRuntime.Instance.Grass : null;
                if (localGrass == null) { Fail("Suzuka meadow unavailable"); yield break; }
            }
            if(localGrass==null)
            {
                if (streamer == null || !streamer.isActiveAndEnabled)
                { Fail("World streamer unavailable"); yield break; }
                grass = FindWorldGrass(streamer);
                if (grass != null) grass.BeginPreload(position);
                while (!NeonWorldMap.NeighborhoodReady(streamer, position, reach))
                {
                    if (Expired(deadline, "World neighbourhood")) yield break;
                    yield return null;
                }
            }
            Physics.SyncTransforms(); Progress = .2f;
            double neighborhoodSeconds = Time.realtimeSinceStartupAsDouble - started;
            if (localGrass != null)
            {
                grass = localGrass;
                grass.BeginPreload(position);
            }
            if (grass == null) { Fail("Meadow system unavailable"); yield break; }
            // Resolve marker entrances and rasterize their icons under the
            // existing loading screen, before the driver's first minimap repaint.
            if (!MenuPreparation)
            {
                var map = FindAnyObjectByType<NeonWorldMap>();
                if (map != null && map.isActiveAndEnabled)
                {
                    try { map.PrepareDrivingOverlay(); }
                    catch (System.Exception error) { Debug.LogWarning("Driving map preparation: " + error.Message); }
                }
            }
            // The first hidden pedestrian may become eligible only after the
            // player starts driving. Load its large shared model under this
            // opaque cover, rather than synchronously in a population update.
            if (FindAnyObjectByType<NeonDistrict.LivingCity.CitySimulation>() != null)
            {
                Stage = "Bevölkerung wird vorbereitet …";
                yield return NeonDistrict.LivingCity.CityPedestrian.PrepareVisualResources();
            }
            Progress = .23f;
            var roadTraffic=FindAnyObjectByType<NeonDistrict.LivingCity.CityWorldTraffic>();
            if(roadTraffic!=null)
            {
                Stage="Verkehr wird vorbereitet …";
                yield return roadTraffic.PrepareVehicleCache();
            }
            Progress = .25f;
            // Restoring a save/teleport can move the body while its camera is
            // suspended. Prepare that actual view under the opaque cover.
            var follow = FindFirstObjectByType<PrototypeFollowCamera>();
            var walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
            if (follow != null && car != null && (walker == null || !walker.IsOnFoot) &&
                (follow.target == null || Vector3.Distance(follow.target.position, position) > 32f))
                follow.target = car.transform;
            if (follow != null && follow.target != null && (walker == null || !walker.IsOnFoot))
            {
                var body = follow.target.GetComponent<Rigidbody>();
                Vector3 actualPosition = body != null ? body.position : follow.target.position;
                if (Vector3.Distance(actualPosition, position) < 32f)
                {
                    if (body != null && body.isKinematic)
                        follow.target.SetPositionAndRotation(body.position, body.rotation);
                    follow.PrepareAfterWorldLoad();
                }
            }
            Camera view = Camera.main;
            Debug.Log($"WORLD LOADING VIEW: position={position}; camera={(view != null ? view.transform.position : Vector3.zero)}; followTarget={(follow != null && follow.target != null ? follow.target.position : Vector3.zero)}; localGrass={localGrass != null}; localBounds={(localGrass != null ? localGrass.LocalSurfaceBounds.ToString() : "none")}");
            SuppressWorldRendering(view);
            double populationSeconds = Time.realtimeSinceStartupAsDouble - started;
            Stage = "Vegetation wird vorbereitet …";
            double nextDiagnostic = Time.realtimeSinceStartupAsDouble + 5;
            while (!grass.ResourcesReady)
            {
                if (!grass.isActiveAndEnabled || Expired(deadline, "Vegetation resources"))
                { if (Error == null) Fail("Vegetation resources unavailable"); yield break; }
                yield return null;
            }
            while (!grass.AreaReady(position, view, out int required, out int missing) | !NeonWorldLifeRuntime.PrepareAt(position))
            {
                Progress = Mathf.Max(Progress, .25f + .5f * (required > 0 ? 1f - missing / (float)required : 0));
                if (Time.realtimeSinceStartupAsDouble >= nextDiagnostic)
                {
                    Debug.Log("WORLD LOADING VEGETATION: " + grass.LoadingDiagnostic(position, view));
                    nextDiagnostic = Time.realtimeSinceStartupAsDouble + 10;
                }
                if (!grass.isActiveAndEnabled || Expired(deadline, "Vegetation coverage"))
                { if (Error == null) Fail("Vegetation preparation stopped"); yield break; }
                yield return null;
            }
            Progress = .75f; Stage = "Darstellung wird vorbereitet …";
            double vegetationSeconds = Time.realtimeSinceStartupAsDouble - started;
            yield return TrackPreparation(NeonVegetationWarmup.Prepare(), () => NeonVegetationWarmup.Progress, .75f, .82f);
            if (!NeonVegetationWarmup.Ready)
            { Fail("Vegetation graphics preparation: " + NeonVegetationWarmup.Error); yield break; }
            Stage = "Stadt, Fahrzeuge und Wetter …";
            yield return TrackPreparation(NeonWorldShaderWarmup.Prepare(car, streamer), () => NeonWorldShaderWarmup.Progress, .82f, .96f);
            if (!NeonWorldShaderWarmup.Ready)
            { Fail("World shader preparation: " + NeonWorldShaderWarmup.Error); yield break; }
            Progress = .96f; Stage = "Letzte Ansicht wird geprüft …";
            // Restore real rendering before the final checks. Count completed
            // gameplay-camera frames, not warmup draws or stale grass counters.
            RestoreWorldRendering();
            // GPU and material preparation can legitimately take several minutes on
            // the first launch. Give the newly restored camera its own stall timeout.
            deadline = Time.realtimeSinceStartupAsDouble + 45;
            int renderedFrames = 0, lastRenderedFrame = -1;
            viewRendered = (context, rendered) =>
            {
                if (rendered != view || Time.frameCount == lastRenderedFrame) return;
                lastRenderedFrame = Time.frameCount; renderedFrames++;
            };
            RenderPipelineManager.endCameraRendering += viewRendered;
            while (renderedFrames < 2)
            {
                if (view == null || !view.isActiveAndEnabled)
                { Fail("Gameplay camera unavailable before loading release"); yield break; }
                if (Expired(deadline,"Final gameplay rendering")) yield break;
                Progress = .96f + .015f * renderedFrames;
                yield return new WaitForEndOfFrame();
            }
            var weather = NeonWeatherSystem.Instance;
            if (weather != null) yield return weather.PrepareLoadedAreaReflection(view);
            if (!grass.AreaReady(position, view, out int finalRequired, out int finalMissing))
            { Fail("Vegetation coverage changed before release: " + finalMissing + "/" + finalRequired); yield break; }
            LastReleaseMissing = finalMissing; LastReleaseFrame = Time.frameCount;
            LastLoadSeconds = Time.realtimeSinceStartupAsDouble - started;
            Succeeded = true; Progress = 1; Stage = "Bereit"; ReleaseCount++;
            Debug.Log($"WORLD LOADING READY: position={position}; required={finalRequired}; missing={finalMissing}; shaders={NeonVegetationWarmup.Ready}; seconds={LastLoadSeconds:F3}; frame={LastReleaseFrame}");
            Debug.Log($"WORLD LOADING PHASES: neighbourhood={neighborhoodSeconds:F2}s; populationAndMap={populationSeconds - neighborhoodSeconds:F2}s; vegetation={vegetationSeconds - populationSeconds:F2}s; graphics={LastLoadSeconds - vegetationSeconds:F2}s");
        }
        finally
        {
            if (viewRendered != null) RenderPipelineManager.endCameraRendering -= viewRendered;
            RestoreWorldRendering();
            if (grass != null) grass.EndPreload();
            grass = null;
            RestoreState(); preparing = false; IsLoading = false;
            if (!MenuPreparation && garageLaunchCover && Succeeded) { garageLaunchCover = false; NeonLaunchCover.Hide(); }
        }
    }
    static NeonInstancedGrass FindWorldGrass(NeonWorldStreamer streamer)
    {
        foreach (var candidate in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None))
            if (!candidate.IsLocalSurface && candidate.gameObject.scene == streamer.gameObject.scene)
                return candidate;
        return null;
    }
    static IEnumerator TrackPreparation(IEnumerator work, System.Func<float> measured, float from, float to)
    {
        // Observe the existing work, preserving its yields, GPU completion,
        // error handling and disposal. The display never releases the gate.
        try
        {
            while (work.MoveNext())
            {
                Progress = Mathf.Max(Progress, Mathf.Lerp(from, to, Mathf.Clamp01(measured())));
                yield return work.Current;
            }
        }
        finally { (work as System.IDisposable)?.Dispose(); }
    }
    void SuppressWorldRendering(Camera camera)
    {
        if (suppressingCamera && suppressedCamera == camera) return;
        RestoreWorldRendering();
        if (camera == null) return;
        suppressedCamera = camera; previousCullingMask = camera.cullingMask;
        suppressingCamera = true; camera.cullingMask = 0;
    }
    void RestoreWorldRendering()
    {
        if (suppressingCamera && suppressedCamera != null) suppressedCamera.cullingMask = previousCullingMask;
        suppressingCamera = false; suppressedCamera = null;
    }
    static bool Expired(double deadline, string phase)
    {
        if (Time.realtimeSinceStartupAsDouble <= deadline) return false;
        Fail(phase + " exceeded loading deadline"); return true;
    }
    static void Fail(string detail)
    {
        Succeeded = false;
        Error = "Die Umgebung konnte nicht vollständig geladen werden. Bitte erneut versuchen.";
        Debug.LogError("WORLD LOADING FAILED: " + detail);
    }
    void HoldState()
    {
        if (holdsState) return;
        holdsState = true; previousTimeScale = Time.timeScale; previousAudioPause = AudioListener.pause;
        previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        previousCursorLock = Cursor.lockState; previousCursorVisible = Cursor.visible;
        Time.timeScale = 0; AudioListener.pause = true;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null)
        {
            car.ClearDriverInput();
            Suspend(car); Suspend(car.GetComponent<VehicleTuning>()); Suspend(car.GetComponent<VehicleNitro>());
            Suspend(car.GetComponent<PrototypeDrivingHUD>()); Suspend(car.GetComponent<PrototypeTimeTrial>());
            Suspend(car.GetComponent<GarageWorkshopInteractions>()); Suspend(car.GetComponent<GarageVehicleUI>());
            Suspend(car.GetComponent<VillaGarageTransition>()); Suspend(car.GetComponent<VillaVehicleSelection>());
            var walker = car.GetComponent<GarageFirstPerson>();
            // Disabling an on-foot controller would enter the car. Its Update
            // checks IsLoading instead, preserving the selected house/foot state.
            if (walker != null && !walker.IsOnFoot) Suspend(walker);
            fmod = car.GetComponent<M4F82FmodEngine>();
            if (fmod != null) fmod.SetGamePaused(true);
        }
        Suspend(FindFirstObjectByType<PrototypeFollowCamera>());
        Suspend(FindFirstObjectByType<NeonCityLighting>());
    }
    void LateUpdate()
    {
        // Runtime-installed controllers are all available by the first late
        // update. Hide their HUDs before the startup cover's very first render.
        if (IsLoading && !holdsState && !restoringStartup) HoldState();
    }
    void Suspend(Behaviour item)
    { if (item != null && item.enabled) { suspended.Add(item); item.enabled = false; } }
    void RestoreState()
    {
        RestoreWorldRendering();
        if (!holdsState) return;
        holdsState = false;
        if (car != null) car.ClearDriverInput();
        foreach (Behaviour item in suspended) if (item != null) item.enabled = true;
        suspended.Clear();
        if (fmod != null) fmod.SetGamePaused(NeonPauseMenu.IsPaused);
        AudioListener.pause = previousAudioPause; Time.timeScale = previousTimeScale;
        Application.runInBackground = previousRunInBackground;
        Cursor.lockState = previousCursorLock; Cursor.visible = previousCursorVisible;
        Input.ResetInputAxes();
    }
    void OnGUI()
    {
        // This behaviour only draws covers: keep it above every menu.
        GUI.depth = -30000;
        if (!IsLoading || !startupIntro)
        {
            // The intro's last black frame lifts into the main menu.
            Matrix4x4 matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            NeonStartIntro.DrawFadeOut(Screen.width, Screen.height);
            GUI.matrix = matrix;
        }
        if (!IsLoading) return;
        if (MenuPreparation) return;
        if (startupIntro)
        {
            DrawIntro();
            return;
        }
        DrawCover(Stage, Progress, -30000);
    }
    internal static void DrawCover(string stage, float progress, int depth)
    {
        int oldDepth = GUI.depth; Matrix4x4 oldMatrix = GUI.matrix; Color oldColor = GUI.color;
        try
        {
            GUI.depth = depth; GUI.color = Color.white;
            float scale = Mathf.Max(.1f, Mathf.Min(Screen.width / 1600f, Screen.height / 900f));
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            NeonGarageMenuTheme.Initialize();
            NeonGarageMenuTheme.LoadingScreen(Screen.width / scale, Screen.height / scale,
                stage ?? "Welt wird vorbereitet …", progress);
            if (Event.current.isMouse || Event.current.isKey) Event.current.Use();
        }
        finally { GUI.matrix = oldMatrix; GUI.color = oldColor; GUI.depth = oldDepth; }
    }
    void DrawIntro()
    {
        int depth = GUI.depth; Matrix4x4 matrix = GUI.matrix; Color color = GUI.color;
        try
        {
            GUI.depth = -30000; GUI.color = Color.white;
            float scale = Mathf.Max(.1f, Mathf.Min(Screen.width / 1600f, Screen.height / 900f));
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            NeonStartIntro.Draw(Screen.width / scale, Screen.height / scale);
        }
        finally { GUI.color = color; GUI.matrix = matrix; GUI.depth = depth; }
    }
    void OnDestroy()
    {
        RestoreState();
        if (grass != null) grass.EndPreload();
        if (instance == this) { instance = null; IsLoading = false; }
    }
}

// Survives the scene reload and covers every frame, including save restoration.
public sealed class NeonLaunchCover : MonoBehaviour
{
    static NeonLaunchCover instance;
    bool previousBackground, ownsBackground;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCover() { instance = null; }
    public static void Show()
    {
        if (instance != null) { Application.runInBackground = true; return; }
        var owner = new GameObject("Continuous game start cover");
        DontDestroyOnLoad(owner); instance = owner.AddComponent<NeonLaunchCover>();
        instance.previousBackground = Application.runInBackground;
        instance.ownsBackground = true;
        Application.runInBackground = true;
        NeonLoadingBudget.Begin();
    }
    public static void Hide()
    {
        if (instance == null) return;
        var cover = instance; var owner = cover.gameObject; instance = null;
        cover.ReleaseBackground(); Destroy(owner);
    }
    void OnGUI()
    {
        NeonWorldLoading.DrawCover(NeonSaveSystem.PositionRestoreActive ? "Gespeicherter Standort wird geladen …" : NeonWorldLoading.IsLoading ? NeonWorldLoading.Stage : "Spielstand wird geladen …",
            NeonWorldLoading.IsLoading ? NeonWorldLoading.Progress : 0f, -40000);
    }
    void ReleaseBackground()
    {
        if (!ownsBackground) return;
        ownsBackground = false; Application.runInBackground = previousBackground;
        NeonLoadingBudget.End();
    }
    void OnDestroy() { ReleaseBackground(); if (instance == this) instance = null; }
}
