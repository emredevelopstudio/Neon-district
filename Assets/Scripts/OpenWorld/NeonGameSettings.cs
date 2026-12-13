#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Only options that are actually applied are exposed. Preferences remain
// independent of game saves; old saves need not contain these keys.
public sealed partial class NeonGameSettings : MonoBehaviour
{
    private const string Prefix = "NeonDistrict.Settings.v1.";
    public static NeonGameSettings Instance { get; private set; }
    public static float MasterVolume { get; private set; } = 1f;
    public static float LookSensitivity { get; private set; } = 1f;
    public static bool MinimapEnabled { get; private set; } = true;
    public static float EngineVolume { get; private set; } = 1f;
    public static float HornExhaustVolume { get; private set; } = 1f;
    public static float TrafficAudioVolume { get; private set; } = .55f;
    public static float WorldAudioVolume { get; private set; } = .45f;
    public static float HornVolume { get; private set; } = .65f;
    public static float NitroVolume { get; private set; } = .70f;
    public static bool Muted { get; private set; }
    public static int TrafficDensity { get; private set; } = 1;
    public static int TrafficStyle { get; private set; } = 1;
    public static float TrafficSpeedFactor => TrafficStyle == 0 ? .75f : TrafficStyle == 2 ? 1.3f : 1f;
    private bool muted, audioOpen;
    // Keep existing setting IDs stable for saved behavior and validation tools.
    private static readonly int[] GeneralRows = { 0, 39, 40, 1, 2, 3, 4, 30, 31, 6, 7, 8, 11, 18, 19, 20, 21, 22, 23, 24, 25 };
    private static readonly int[] AudioRows = { 17, 5, 12, 26, 27, 16, 28, 29, 15, 13 };
    private int[] VisibleRows => garagePresentation ? GarageGroups[garageCategory == 3 ? 0 : garageCategory] : audioOpen ? AudioRows : GeneralRows;
    private int quality, fullscreen, width, height, fps, vsync, volume, speedFx, driveMode, lookSensitivity, shadows, viewDistance, minimap, engineVolume, hornExhaustVolume, motionBlur, tyreVolume, environmentVolume, trafficDensity, trafficStyle, trafficAudioVolume, worldAudioVolume, hornVolume, nitroVolume;
    private PrototypeFollowCamera follow;
    private PrototypeCarController car;
    private Volume blurVolume;
    private VolumeProfile blurProfile;
    private MotionBlur blurOverride;
    private int selected;
    private Vector2 scroll;
    private bool bindingsOpen;
    private int bindingSelection;
    private int waitingForBinding = -1;
    private int bindingStartFrame = -1;
    private int bindingConsumedFrame = -1;
    private Vector2 bindingScroll;
    private string bindingMessage;
    private float lastViewportHeight = 300f;
    private const float RowHeight = 34f;
    private GUIStyle title, body, button, explanation;
    private readonly int[] frameRates = { 30, 60, 120, 0, 144 };
    private static readonly int[] frameRateCycle = { 0, 1, 2, 4, 3 };
    private readonly int[] viewDistances = { 400, 800, 1000, 1600 };
    private readonly string[] labels = { "Grafikmodus", "Fenstermodus", "Auflösung", "FPS-Limit", "VSync", "Gesamtlautstärke", "Geschwindigkeitseffekte", "Fahrphysik", "Kameraempfindlichkeit", "Schattenart", "Sichtweite", "Minimap", "Eigenes Fahrzeug / Motor", "Auspuff", "Bewegungsunschärfe", "Reifengeräusche", "Wind", "Ton", "Verkehrs- und Fußgängerdichte", "Verkehrsstil", "Regen", "Regenstärke", "Nebel", "Nebeldichte", "Scheibenwischer", "Tag / Nacht [F10]", "Verkehr", "Umgebung", "Hupen", "Nitro", "Helligkeit", "Gamma", "Texturqualität", "Reflexionsqualität", "Kantenglättung (AA)", "Vegetationsqualität", "Bloom", "Renderauflösung / Upscaling", "Schattenqualität", "Rendering ab Sehr hoch", "Bodenspiegelung (nasse Straße)" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SubscribeSceneLoads()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install() => InstallForScene(SceneManager.GetActiveScene());
    private static void SceneLoaded(Scene scene, LoadSceneMode mode) => InstallForScene(scene);
    private static void InstallForScene(Scene scene)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity" || Instance != null) return;
        var owner = new GameObject("Neon game settings");
        SceneManager.MoveGameObjectToScene(owner, scene);
        owner.AddComponent<NeonGameSettings>();
    }
    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        quality = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Quality", QualitySettings.GetQualityLevel()), 0, Mathf.Max(0, QualitySettings.names.Length - 1));
        fullscreen = PlayerPrefs.GetInt(Prefix + "Fullscreen", Screen.fullScreen ? 1 : 0) != 0 ? 1 : 0;
        width = Mathf.Max(320, PlayerPrefs.GetInt(Prefix + "Width", Screen.width));
        height = Mathf.Max(240, PlayerPrefs.GetInt(Prefix + "Height", Screen.height));
        fps = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "FPS", 3), 0, frameRates.Length - 1);
        vsync = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "VSync", QualitySettings.vSyncCount), 0, 1);
        volume = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Volume", 100), 0, 100);
        muted = PlayerPrefs.GetInt(Prefix + "Muted", 0) != 0;
        speedFx = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "SpeedFX", 100), 0, 100);
        driveMode = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "DriveMode", 1), 0, 3);
        lookSensitivity = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "LookSensitivity", 100), 50, 200);
        shadows = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Shadows", 2), 0, 2);
        viewDistance = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "ViewDistance", 2), 0, viewDistances.Length - 1);
        minimap = PlayerPrefs.GetInt(Prefix + "Minimap", 1) != 0 ? 1 : 0;
        engineVolume = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "EngineVolume", 100), 0, 100);
        hornExhaustVolume = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "HornExhaustVolume", 100), 0, 100);
        motionBlur = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "MotionBlur", 0), 0, 3);
        tyreVolume = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "TyreVolume", 100), 0, 100);
        environmentVolume = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "EnvironmentVolume", 100), 0, 100);
        trafficAudioVolume = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "TrafficAudioVolume", 55), 0, 100);
        worldAudioVolume = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "WorldAudioVolume", 45), 0, 100);
        hornVolume = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "HornVolume", 65), 0, 100);
        nitroVolume = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "NitroVolume", 70), 0, 100);
        // Keep the old values (0 low, 1 normal, 2 high) valid for existing saves.
        // The new off value is stored as 3 and displayed first in the menu.
        trafficDensity = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "TrafficDensity", 1), 0, 3);
        trafficStyle = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "TrafficStyle", 1), 0, 2);
        // One-time tuning for the integrated GPU this game ships on. Subsequent
        // manual choices persist, including Ultra. Diagnostics never write prefs.
        if (!Application.isEditor && !NeonSaveSystem.IsDiagnosticRun &&
            PlayerPrefs.GetInt(Prefix + "GraphicsProfileVersion", 0) < 1)
        {
            if (NeonGraphicsQuality.IsIntegratedIntel)
            {
                quality = Mathf.Min(quality, NeonGraphicsQuality.RecommendedQuality);
                if (fps == 3) fps = 1;
                PlayerPrefs.SetInt(Prefix + "Quality", quality);
                PlayerPrefs.SetInt(Prefix + "FPS", fps);
            }
            PlayerPrefs.SetInt(Prefix + "GraphicsProfileVersion", 1);
            PlayerPrefs.Save();
        }
        // 13.12.2026: Hoch adapts its resolution to the GPU (NeonGraphicsPresentation.Adaptive), so every
        // device starts on Hoch once; higher choices stay, later manual choices persist.
        if (!Application.isEditor && !NeonSaveSystem.IsDiagnosticRun &&
            PlayerPrefs.GetInt(Prefix + "GraphicsProfileVersion", 0) < 2)
        {
            if (quality < 3) { quality = 3; PlayerPrefs.SetInt(Prefix + "Quality", quality); }
            PlayerPrefs.SetInt(Prefix + "GraphicsProfileVersion", 2);
            PlayerPrefs.Save();
        }
        LoadGraphicsOptions();
        // One visible graphics mode owns every detail setting, including
        // shadows. Old hidden per-option preferences must not weaken Ultra.
        if (!NeonSaveSystem.IsDiagnosticRun) SetPresetGraphicsDefaults();
        // Native QA owns its requested framebuffer. Restoring a saved exclusive
        // mode here can race that setup and fail the DX12 swapchain on focus.
        Apply(PlayerPrefs.GetInt(Prefix + "Initialized", 0) != 0 && !Application.isEditor && !NeonSaveSystem.IsDiagnosticRun);
    }
    private void Start() { Apply(false); }
    private void Apply(bool changeResolution)
    {
        if (QualitySettings.names.Length > 0) QualitySettings.SetQualityLevel(quality, true);
        NeonGraphicsQuality.PerformanceMode = adaptiveUltra;
        NeonGraphicsQuality.Apply(quality);
        NeonGraphicsQuality.ApplyFrameLimit(frameRates[fps], vsync != 0);
        LookSensitivity = lookSensitivity / 100f;
        MinimapEnabled = minimap != 0;
        TrafficDensity = trafficDensity; TrafficStyle = trafficStyle;
        ApplyAudio();
        if (follow == null) follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (follow != null)
        {
            follow.speedEffectStrength = speedFx / 100f;
            var camera = follow.GetComponent<Camera>();
            if (camera != null) camera.farClipPlane = viewDistances[viewDistance];
        }
        ApplySunShadows();
        ApplyMotionBlur();
        if (car == null) car = FindFirstObjectByType<PrototypeCarController>();
        ApplyGraphicsOptions();
        if (car != null) car.SetHandlingMode((PrototypeCarController.HandlingMode)driveMode);
        if (changeResolution) Screen.SetResolution(width, height, fullscreen == 0 ? FullScreenMode.Windowed : fullscreen == 1 ? FullScreenMode.ExclusiveFullScreen : FullScreenMode.FullScreenWindow);
    }
    private void Save()
    {
        if (NeonSaveSystem.IsDiagnosticRun) return;
        SaveGraphicsOptions();
        PlayerPrefs.SetInt(Prefix + "Initialized", 1); PlayerPrefs.SetInt(Prefix + "Quality", quality);
        PlayerPrefs.SetInt(Prefix + "Fullscreen", fullscreen); PlayerPrefs.SetInt(Prefix + "Width", width);
        PlayerPrefs.SetInt(Prefix + "Height", height); PlayerPrefs.SetInt(Prefix + "FPS", fps);
        PlayerPrefs.SetInt(Prefix + "VSync", vsync); PlayerPrefs.SetInt(Prefix + "Volume", volume);
        PlayerPrefs.SetInt(Prefix + "Muted", muted ? 1 : 0);
        PlayerPrefs.SetInt(Prefix + "SpeedFX", speedFx); PlayerPrefs.SetInt(Prefix + "DriveMode", driveMode);
        PlayerPrefs.SetInt(Prefix + "LookSensitivity", lookSensitivity);
        PlayerPrefs.SetInt(Prefix + "Shadows", shadows); PlayerPrefs.SetInt(Prefix + "ViewDistance", viewDistance);
        PlayerPrefs.SetInt(Prefix + "Minimap", minimap);
        PlayerPrefs.SetInt(Prefix + "EngineVolume", engineVolume); PlayerPrefs.SetInt(Prefix + "HornExhaustVolume", hornExhaustVolume);
        PlayerPrefs.SetInt(Prefix + "MotionBlur", motionBlur);
        PlayerPrefs.SetInt(Prefix + "TrafficDensity", trafficDensity); PlayerPrefs.SetInt(Prefix + "TrafficStyle", trafficStyle);
        PlayerPrefs.SetInt(Prefix + "TyreVolume", tyreVolume); PlayerPrefs.SetInt(Prefix + "EnvironmentVolume", environmentVolume);
        PlayerPrefs.SetInt(Prefix + "TrafficAudioVolume", trafficAudioVolume); PlayerPrefs.SetInt(Prefix + "WorldAudioVolume", worldAudioVolume); PlayerPrefs.SetInt(Prefix + "HornVolume", hornVolume); PlayerPrefs.SetInt(Prefix + "NitroVolume", nitroVolume); PlayerPrefs.Save();
    }
    private void Change(int row, int delta)
    {
        switch (row)
        {
            case 20: NeonWeatherSettings.SetRain(!NeonWeatherSettings.RainEnabled); return;
            case 21: NeonWeatherSettings.SetRainPercent(NeonWeatherSettings.RainPercent + delta * 5); return;
            case 22: NeonWeatherSettings.SetFog(!NeonWeatherSettings.FogEnabled); return;
            case 23: NeonWeatherSettings.SetFogPercent(NeonWeatherSettings.FogPercent + delta * 5); return;
            case 24: NeonWeatherSettings.SetWipers((NeonWeatherSettings.WiperMode)(((int)NeonWeatherSettings.Wipers + delta + 3) % 3)); return;
            case 25: ToggleNightMode(); return;
        }
        bool resolution = false;
        switch (row)
        {
            case 0: ChangePreset(delta); break;
            case 1: fullscreen = (fullscreen + delta + 3) % 3; resolution = true; break;
            case 2:
                var modes = Screen.resolutions;
                if (modes.Length > 0)
                {
                    var uniqueModes = new List<Vector2Int>();
                    foreach (Resolution mode in modes)
                    {
                        var size = new Vector2Int(mode.width, mode.height);
                        if (!uniqueModes.Contains(size)) uniqueModes.Add(size);
                    }
                    int nearest = 0;
                    for (int i = 0; i < uniqueModes.Count; i++)
                        if (uniqueModes[i].x == width && uniqueModes[i].y == height) { nearest = i; break; }
                    int next = (nearest + delta + uniqueModes.Count) % uniqueModes.Count;
                    width = uniqueModes[next].x; height = uniqueModes[next].y; resolution = true;
                }
                break;
            case 3:
                int rateIndex = System.Array.IndexOf(frameRateCycle, fps);
                fps = frameRateCycle[(rateIndex + delta + frameRateCycle.Length) % frameRateCycle.Length];
                break;
            case 4: vsync = 1 - vsync; break;
            case 5: volume = Mathf.Clamp(volume + delta * 10, 0, 100); break;
            case 6: speedFx = Mathf.Clamp(speedFx + delta * 10, 0, 100); break;
            case 7: driveMode = (driveMode + delta + 4) % 4; break;
            case 8: lookSensitivity = Mathf.Clamp(lookSensitivity + delta * 10, 50, 200); break;
            case 9: shadows = (shadows + delta + 3) % 3; break;
            case 10: viewDistance = (viewDistance + delta + viewDistances.Length) % viewDistances.Length; break;
            case 11: minimap = 1 - minimap; break;
            case 12: engineVolume = Mathf.Clamp(engineVolume + delta * 10, 0, 100); break;
            case 13: hornExhaustVolume = Mathf.Clamp(hornExhaustVolume + delta * 10, 0, 100); break;
            case 14: motionBlur = (motionBlur + delta + 4) % 4; break;
            case 15: tyreVolume = Mathf.Clamp(tyreVolume + delta * 10, 0, 100); break;
            case 16: environmentVolume = Mathf.Clamp(environmentVolume + delta * 10, 0, 100); break;
            case 17: muted = !muted; break;
            case 26: trafficAudioVolume = Mathf.Clamp(trafficAudioVolume + delta * 10, 0, 100); break;
            case 27: worldAudioVolume = Mathf.Clamp(worldAudioVolume + delta * 10, 0, 100); break;
            case 28: hornVolume = Mathf.Clamp(hornVolume + delta * 10, 0, 100); break;
            case 29: nitroVolume = Mathf.Clamp(nitroVolume + delta * 10, 0, 100); break;
            case 18: trafficDensity = (trafficDensity + delta + 4) % 4; break;
            case 19: trafficStyle = (trafficStyle + delta + 3) % 3; break;
            default: if (!ChangeGraphicsOption(row, delta)) return; break;
        }
        Apply(resolution); Save();
    }
    private string Value(int row)
    {
        switch (row)
        {
            case 0: return PresetNames[Mathf.Max(0, System.Array.IndexOf(PresetLevels, quality))];
            case 1: return fullscreen == 0 ? "Fenster" : fullscreen == 1 ? "Vollbild" : "Randlos";
            case 2: return width + " × " + height;
            case 3: return frameRates[fps] == 0 ? "Unbegrenzt" : frameRates[fps].ToString();
            case 4: return vsync != 0 ? "An" : "Aus";
            case 5: return volume + " %";
            case 6: return speedFx + " %";
            case 7: return driveMode == 0 ? "Arcade" : driveMode == 1 ? "Standard" : driveMode == 2 ? nameof(PrototypeCarController.HandlingMode.Simulation) : "Drag";
            case 8: return lookSensitivity + " %";
            case 9: return shadows == 0 ? "Aus" : shadows == 1 ? "Hart" : "Weich";
            case 10: return viewDistances[viewDistance] + " m";
            case 11: return minimap != 0 ? "An" : "Aus";
            case 12: return engineVolume + " %";
            case 13: return hornExhaustVolume + " %";
            case 14: return motionBlur == 0 ? "Aus" : motionBlur == 1 ? "Niedrig" : motionBlur == 2 ? "Mittel" : "Hoch";
            case 15: return tyreVolume + " %";
            case 16: return environmentVolume + " %";
            case 17: return muted ? "Aus" : "An";
            case 18: return trafficDensity == 3 ? "Aus" : trafficDensity == 0 ? "Niedrig" : trafficDensity == 1 ? "Normal" : "Hoch";
            case 19: return trafficStyle == 0 ? "Ruhig" : trafficStyle == 1 ? "Normal" : "Aggressiv";
            case 20: return NeonWeatherSettings.RainEnabled ? "An" : "Aus";
            case 21: return NeonWeatherSettings.RainPercent + " %";
            case 22: return NeonWeatherSettings.FogEnabled ? "An" : "Aus";
            case 23: return NeonWeatherSettings.FogPercent + " %";
            case 24: return NeonWeatherSettings.WiperLabel;
            case 26: return trafficAudioVolume + " %";
            case 27: return worldAudioVolume + " %";
            case 28: return hornVolume + " %";
            case 29: return nitroVolume + " %";
            case 25: var lighting = FindFirstObjectByType<NeonCityLighting>(); return lighting == null ? "Nicht verfügbar" : lighting.IsEvening ? "Abend" : lighting.IsNight ? "Nacht" : "Tag";
            default: return GraphicsValue(row);
        }
    }
    private void ApplyAudio()
    {
        MasterVolume = volume / 100f;
        Muted = muted;
        EngineVolume = engineVolume / 100f;
        HornExhaustVolume = hornExhaustVolume / 100f;
        TrafficAudioVolume = trafficAudioVolume / 100f;
        WorldAudioVolume = worldAudioVolume / 100f;
        HornVolume = hornVolume / 100f;
        NitroVolume = nitroVolume / 100f;
        NeonDrivingSound.TyreGain = tyreVolume / 100f;
        NeonDrivingSound.EnvironmentGain = environmentVolume / 100f;
        NeonAudioOutput.Configure(MasterVolume, muted);
    }

    private int AudioValue(int row)
    {
        switch (row)
        {
            case 5: return volume;
            case 12: return engineVolume;
            case 13: return hornExhaustVolume;
            case 15: return tyreVolume;
            case 26: return trafficAudioVolume;
            case 27: return worldAudioVolume;
            case 28: return hornVolume;
            case 29: return nitroVolume;
            default: return environmentVolume;
        }
    }

    private void SetAudioValue(int row, int value)
    {
        value = Mathf.Clamp(value, 0, 100);
        switch (row)
        {
            case 5: volume = value; break;
            case 12: engineVolume = value; break;
            case 13: hornExhaustVolume = value; break;
            case 15: tyreVolume = value; break;
            case 16: environmentVolume = value; break;
            case 26: trafficAudioVolume = value; break;
            case 27: worldAudioVolume = value; break;
            case 28: hornVolume = value; break;
            case 29: nitroVolume = value; break;
            default: return;
        }
        ApplyAudio();
        Save();
    }

    private void OpenCategory(bool audio)
    {
        audioOpen = audio;
        if (garagePresentation) garageCategory = audio ? 1 : 0;
        selected = 0;
        scroll = Vector2.zero;
    }
    // Change the active sun only, without mutating the shared URP asset.
    public void ApplySunShadows()
    {
        Light sun = RenderSettings.sun;
        if (sun == null) { var obj = GameObject.Find("Sun"); if (obj != null) sun = obj.GetComponent<Light>(); }
        if (sun != null) sun.shadows = shadows == 0 ? LightShadows.None : shadows == 1 ? LightShadows.Hard : LightShadows.Soft;
    }
    // Camera-only URP blur is optional and off by default. A private runtime
    // profile overrides no other post-processing and never modifies assets.
    private void ApplyMotionBlur()
    {
        if (motionBlur == 0 || follow == null || NeonGraphicsQuality.DetailedNight(quality))
        {
            if (blurVolume != null) blurVolume.weight = 0f;
            return;
        }
        var camera = follow.GetComponent<Camera>();
        if (camera == null) return;
        if (blurVolume == null)
        {
            var go = new GameObject("Optional camera motion blur");
            go.transform.SetParent(transform, false);
            blurVolume = go.AddComponent<Volume>();
            blurVolume.isGlobal = true;
            blurVolume.priority = 1000f;
            blurProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            blurOverride = blurProfile.Add<MotionBlur>(true);
            blurOverride.mode.Override(MotionBlurMode.CameraOnly);
            blurOverride.quality.Override(MotionBlurQuality.Low);
            blurVolume.sharedProfile = blurProfile;
        }
        blurOverride.intensity.Override(motionBlur * .1f);
        blurVolume.weight = 1f;
    }
    public void HandleKeys()
    {
        if (bindingConsumedFrame == Time.frameCount) return;
        if (waitingForBinding < 0 && Input.GetKeyDown(KeyCode.F10)) { ToggleNightMode(); return; }
        if (bindingsOpen)
        {
            if (waitingForBinding >= 0) return;
            if (Input.GetKeyDown(KeyCode.Tab)) { HandleBack(); return; }
            int count = NeonInputBindings.Actions.Length + 1; // final row restores defaults
            int previousBinding = bindingSelection;
            if (Input.GetKeyDown(KeyCode.UpArrow)) bindingSelection = (bindingSelection + count - 1) % count;
            if (Input.GetKeyDown(KeyCode.DownArrow)) bindingSelection = (bindingSelection + 1) % count;
            if (bindingSelection != previousBinding)
            {
                float top = bindingSelection * RowHeight, bottom = top + RowHeight;
                if (top < bindingScroll.y) bindingScroll.y = top;
                else if (bottom > bindingScroll.y + lastViewportHeight) bindingScroll.y = bottom - lastViewportHeight;
                bindingScroll.y = Mathf.Clamp(bindingScroll.y, 0f, Mathf.Max(0f, count * RowHeight - lastViewportHeight));
            }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                if (bindingSelection < NeonInputBindings.Actions.Length) BeginBinding(bindingSelection);
                else RestoreBindings();
            }
            return;
        }
        if (Input.GetKeyDown(KeyCode.Tab)) { OpenBindings(); return; }
        if (Input.GetKeyDown(KeyCode.F1)) { OpenCategory(false); return; }
        if (Input.GetKeyDown(KeyCode.F2)) { OpenCategory(true); return; }
        int[] rows = VisibleRows;
        int previous = selected;
        if (Input.GetKeyDown(KeyCode.UpArrow)) selected = (selected + rows.Length - 1) % rows.Length;
        if (Input.GetKeyDown(KeyCode.DownArrow)) selected = (selected + 1) % rows.Length;
        if (selected != previous)
        {
            float optionRowHeight = garagePresentation ? 50f : RowHeight;
            float top = selected * optionRowHeight, bottom = top + optionRowHeight;
            if (top < scroll.y) scroll.y = top;
            else if (bottom > scroll.y + lastViewportHeight) scroll.y = bottom - lastViewportHeight;
            scroll.y = Mathf.Clamp(scroll.y, 0f, Mathf.Max(0f, rows.Length * optionRowHeight - lastViewportHeight));
        }
        if (Input.GetKeyDown(KeyCode.LeftArrow)) Change(rows[selected], -1);
        if (Input.GetKeyDown(KeyCode.RightArrow)) Change(rows[selected], 1);
    }
    public void Draw(Rect panel)
    {
        if (title == null)
        {
            title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 21, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = Color.white;
            body = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleLeft };
            body.normal.textColor = new Color(.83f, .92f, .95f);
            button = new GUIStyle(GUI.skin.button) { fontSize = 13, alignment = TextAnchor.MiddleCenter };
            explanation = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
            explanation.normal.textColor = new Color(.65f, .80f, .85f);
        }
        if (bindingsOpen) { DrawBindings(panel); return; }
        GUI.Label(new Rect(panel.x, panel.y + 14, panel.width, 30), "EINSTELLUNGEN", title);
        float tabWidth = (panel.width - 40f) / 3f;
        if (GUI.Toggle(new Rect(panel.x + 16f, panel.y + 48f, tabWidth, 27f), !audioOpen, "Allgemein [F1]", button) && audioOpen) OpenCategory(false);
        if (GUI.Toggle(new Rect(panel.x + 20f + tabWidth, panel.y + 48f, tabWidth, 27f), audioOpen, "Audio [F2]", button) && !audioOpen) OpenCategory(true);
        if (GUI.Button(new Rect(panel.x + 24f + tabWidth * 2f, panel.y + 48f, tabWidth, 27f), "Steuerung [TAB]", button)) OpenBindings();
        GUI.Label(new Rect(panel.x + 16f, panel.y + 78f, panel.width - 32f, 18f), audioOpen
            ? (NeonAudioOutput.TestMuted ? "Testlauf: Audioausgabe stumm · Lautstärke bleibt gespeichert." : "Änderungen werden sofort übernommen und gespeichert.")
            : "Der Grafikmodus steuert auch Schatten und Details.", explanation);
        Rect viewport = new Rect(panel.x + 16f, panel.y + 100f, panel.width - 32f, Mathf.Max(30f, panel.height - 147f));
        lastViewportHeight = viewport.height;
        float contentWidth = Mathf.Max(1f, viewport.width - 18f);
        int[] rows = VisibleRows;
        scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0f, 0f, contentWidth, rows.Length * RowHeight), false, true);
        for (int i = 0; i < rows.Length; i++)
        {
            int row = rows[i];
            float y = i * RowHeight;
            float right = contentWidth - 4f;
            GUI.Label(new Rect(0f, y, Mathf.Max(0f, right - 172f), RowHeight), (selected == i ? "›  " : "   ") + labels[row], body);
            if (IsGraphicsSlider(row))
            {
                int current = GraphicsSliderValue(row);
                int next = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(right - 166f, y + 11f, 105f, 18f), current, row == 30 ? 50 : 80, row == 30 ? 150 : 120));
                if (next != current) { selected = i; SetGraphicsSlider(row, next); }
                GUI.Label(new Rect(right - 54f, y, 54f, RowHeight), Value(row), body);
            }
            else if (audioOpen && row != 17)
            {
                int current = AudioValue(row);
                int next = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(right - 166f, y + 11f, 105f, 18f), current, 0f, 100f));
                if (next != current) { selected = i; SetAudioValue(row, next); }
                GUI.Label(new Rect(right - 54f, y, 54f, RowHeight), Value(row), body);
            }
            else
            {
                if (GUI.Button(new Rect(right - 166f, y + 2f, 30f, RowHeight - 4f), "‹", button)) { selected = i; Change(row, -1); }
                GUI.Label(new Rect(right - 132f, y, 98f, RowHeight), Value(row), body);
                if (GUI.Button(new Rect(right - 30f, y + 2f, 30f, RowHeight - 4f), "›", button)) { selected = i; Change(row, 1); }
            }
        }
        GUI.EndScrollView();
    }

    // Return true when Escape/Back was consumed by the key-capture page.
    // The pause menu only closes the settings when this returns false.
    public bool HandleBack()
    {
        if (waitingForBinding >= 0)
        {
            waitingForBinding = -1;
            bindingConsumedFrame = Time.frameCount;
            bindingMessage = "Tastenänderung abgebrochen.";
            return true;
        }
        if (!bindingsOpen) return false;
        if (garagePresentation) { bindingsOpen = false; garageCategory = 0; return false; }
        bindingsOpen = false;
        bindingConsumedFrame = Time.frameCount;
        bindingMessage = null;
        return true;
    }

    private void OpenBindings()
    {
        bindingsOpen = true;
        if (garagePresentation) garageCategory = 3;
        bindingSelection = 0;
        bindingScroll = Vector2.zero;
        bindingMessage = null;
        bindingConsumedFrame = Time.frameCount;
    }

    // The lighting component is suspended by the pause menu, but its state can
    // still be changed from settings while the game is paused.
    public bool ToggleNightMode()
    {
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        if (lighting == null) return false;
        lighting.CycleTime();
        return true;
    }

    private void BeginBinding(int index)
    {
        if (index < 0 || index >= NeonInputBindings.Actions.Length) return;
        bindingSelection = index;
        waitingForBinding = index;
        bindingStartFrame = Time.frameCount;
        bindingMessage = "Neue Taste drücken · ESC bricht ab";
    }

    private void RestoreBindings()
    {
        NeonInputBindings.ResetDefaults();
        waitingForBinding = -1;
        bindingConsumedFrame = Time.frameCount;
        bindingMessage = "Standardbelegung wiederhergestellt.";
    }

    private void CaptureBinding(KeyCode key)
    {
        var actions = NeonInputBindings.Actions;
        if (waitingForBinding < 0 || waitingForBinding >= actions.Length || key == KeyCode.None) return;
        if (key == KeyCode.Escape) HandleBack();
        else if (NeonInputBindings.TryRebind(actions[waitingForBinding], key, out string reason))
        {
            waitingForBinding = -1;
            bindingConsumedFrame = Time.frameCount;
            bindingMessage = "Taste gespeichert.";
        }
        else bindingMessage = reason;
    }

    private void DrawBindings(Rect panel)
    {
        var actions = NeonInputBindings.Actions;
        Event current = Event.current;
        if (waitingForBinding >= 0 && waitingForBinding < actions.Length && current.type == EventType.KeyDown &&
            current.keyCode != KeyCode.None && Time.frameCount > bindingStartFrame)
        {
            CaptureBinding(current.keyCode);
            current.Use();
        }
        GUI.Label(new Rect(panel.x, panel.y + 14f, panel.width, 30f), "TASTENBELEGUNG", title);
        GUI.Label(new Rect(panel.x + 15f, panel.y + 43f, panel.width - 30f, 18f),
            "Aktion auswählen und neue Taste drücken", explanation);
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        GUI.Label(new Rect(panel.x + 16f, panel.y + 63f, panel.width - 180f, 28f),
            "Tag / Abend / Nacht [F10]", body);
        bool previousEnabled = GUI.enabled;
        GUI.enabled = previousEnabled && lighting != null;
        if (GUI.Button(new Rect(panel.xMax - 158f, panel.y + 64f, 142f, 26f),
            lighting == null ? "Nicht verfügbar" : lighting.IsEvening ? "Abend → Nacht" : lighting.IsNight ? "Nacht → Tag" : "Tag → Abend", button))
            ToggleNightMode();
        GUI.enabled = previousEnabled;
        Rect viewport = new Rect(panel.x + 16f, panel.y + 96f, panel.width - 32f, Mathf.Max(30f, panel.height - 166f));
        lastViewportHeight = viewport.height;
        float contentWidth = Mathf.Max(1f, viewport.width - 18f);
        bindingScroll = GUI.BeginScrollView(viewport, bindingScroll,
            new Rect(0f, 0f, contentWidth, (actions.Length + 1) * RowHeight), false, true);
        for (int i = 0; i < actions.Length; i++)
        {
            float y = i * RowHeight;
            GUI.Label(new Rect(0f, y, Mathf.Max(0f, contentWidth - 150f), RowHeight),
                (bindingSelection == i ? "›  " : "   ") + NeonInputBindings.DisplayName(actions[i]), body);
            string key = waitingForBinding == i ? "Taste drücken …" : NeonInputBindings.Label(actions[i]);
            if (GUI.Button(new Rect(contentWidth - 142f, y + 2f, 138f, RowHeight - 4f), key, button)) BeginBinding(i);
        }
        if (GUI.Button(new Rect(0f, actions.Length * RowHeight + 2f, contentWidth - 4f, RowHeight - 4f),
            (bindingSelection == actions.Length ? "›  " : "") + "Standardbelegung wiederherstellen", button))
        { bindingSelection = actions.Length; RestoreBindings(); }
        GUI.EndScrollView();
        GUI.Label(new Rect(panel.x + 16f, panel.yMax - 69f, panel.width - 32f, 24f),
            bindingMessage ?? "Menüs: Pfeile / ENTER · Werkstattkamera: Bewegungstasten", explanation);
    }
    private void OnDestroy()
    {
        if (blurProfile != null) Destroy(blurProfile);
        if (Instance == this) Instance = null;
    }
}
