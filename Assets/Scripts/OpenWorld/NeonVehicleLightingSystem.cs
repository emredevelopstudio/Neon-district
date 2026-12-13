using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// One lighting rig follows the currently selected visual on the shared chassis.
// Emissive overlays use actual lamp surfaces; imported materials are not mutated.
[DisallowMultipleComponent]
[RequireComponent(typeof(PrototypeCarController))]
public sealed partial class NeonVehicleLightingSystem : MonoBehaviour
{
    // Shared soft-edged optics; visible signatures remain model-specific.
    private static readonly bool RefinedBeam = true;
    private PrototypeCarController car;
    private VillaVehicleSelection selection;
    private GarageFirstPerson walker;
    private VehicleTuning tuning;
    private Transform rig;
    private NeonG82OriginalLightGuides g82OriginalLights;
    private E92TailMaterials e92TailMaterials;
    private F82TailMaterials f82TailMaterials;
    private NeonFrontLampOptics frontOptics;
    private bool e92BrakeTextured;
    private bool e92GtsVisual;
    private bool m8BlendkitVisual;
    private string modelId;
    private Renderer[] heads = new Renderer[2], tails = new Renderer[2], brakes = new Renderer[2], reverses = new Renderer[2];
    private Renderer[] dippedProjectors = new Renderer[2], highProjectors = new Renderer[2];
    private Renderer[] frontIndicators = new Renderer[2], rearIndicators = new Renderer[2];
    private Renderer centerBrake;
    private Light[] beams = new Light[2];
    private readonly BreakableLightOrGlass[] beamDamage = new BreakableLightOrGlass[2];
    private readonly NeonLampGlare.Source[] headGlare = new NeonLampGlare.Source[2];
    private readonly NeonLampGlare.Group[] frontShape = new NeonLampGlare.Group[2], highShape = new NeonLampGlare.Group[2],
        tailShape = new NeonLampGlare.Group[2], brakeShape = new NeonLampGlare.Group[2], parkShape = new NeonLampGlare.Group[2];
    private Texture2D lowBeamCookie, highBeamCookie;
    private Material darkWhite, darkRed, darkAmber, white, daytimeWhite, ledWhite, ledDaylight, ledHigh, red, tailRed, brakeRed, softBrakeRed, amber, e92Amber, newCarAmber, newCarHigh, newCarTail, newCarBrake, skylineProjector;
    private readonly List<Mesh> generatedMeshes = new List<Mesh>();
    private bool left, right, hazard, headlights, highBeam, daytimeEligible, flashHeld;
    public bool HeadlightsOn => headlights;
    public bool DaytimeRunningLightsOn => daytimeEligible && !headlights && !parking && (profile == null || profile.HasDrl);
    public bool HighBeamOn => (headlights && highBeam) || flashHeld;
    public bool FrontLightsOn => headlights || flashHeld;
    public bool LeftIndicatorOn => left || hazard;
    public bool RightIndicatorOn => right || hazard;
    public bool HazardOn => hazard;
    private bool brakeBeforePause;
    public bool BrakeLightsOn => NeonPauseMenu.IsPaused ? brakeBeforePause : car != null && car.enabled && car.DriverBrakeLightInput;
    public bool ReverseLightsOn => car != null && car.GearLabel == "R";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void InstallOnSceneLoad()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }
    private static void Install(Scene scene, LoadSceneMode mode)
    {
        foreach (PrototypeCarController item in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (item.gameObject.scene == scene && item.GetComponent<NeonVehicleLightingSystem>() == null)
                item.gameObject.AddComponent<NeonVehicleLightingSystem>();
    }
    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        selection = GetComponent<VillaVehicleSelection>();
        walker = GetComponent<GarageFirstPerson>();
        tuning = GetComponent<VehicleTuning>();
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        darkWhite = MakeMaterial(shader, new Color(.34f, .34f, .3f), 0f);
        darkRed = MakeMaterial(shader, new Color(.22f, .008f, .008f), 0f);
        darkAmber = MakeMaterial(shader, new Color(.24f, .08f, .005f), 0f);
        white = MakeMaterial(shader, new Color(1f, .99f, .97f), 3.2f);
        daytimeWhite = MakeMaterial(shader, new Color(.92f, .92f, .90f), .65f);
        // Neutral LED optics and independently calibrated reversing chambers.
        ledWhite = MakeMaterial(shader, new Color(.95f, .97f, 1f), 1.6f);
        ledDaylight = MakeMaterial(shader, new Color(.95f, .97f, 1f), .85f);
        ledHigh = MakeMaterial(shader, new Color(.95f, .97f, 1f), 1.2f);
        red = MakeMaterial(shader, new Color(1f, .015f, .01f), 2f);
        // Tail and brake share source geometry, but normal tail light must
        // remain below saturation so a driver-applied brake stays visible.
        tailRed = MakeMaterial(shader, new Color(.36f, .006f, .004f), 1f);
        brakeRed = MakeMaterial(shader, new Color(1f, .015f, .01f), 4.2f);
        // The C63/G82 overlays otherwise saturate large rear lamp regions.
        // Keep the brake brighter than the normal tail without clipping red.
        softBrakeRed = MakeMaterial(shader, new Color(.36f, .006f, .004f), 3.2f);
        amber = MakeMaterial(shader, new Color(.8f, .14f, .003f), 1.2f);
        e92Amber = MakeMaterial(shader, new Color(.8f, .14f, .003f), 1.2f);
        newCarAmber = MakeMaterial(shader, new Color(.8f, .16f, .003f), 1.2f);
        newCarHigh = MakeMaterial(shader, new Color(.90f, .90f, .88f), 1.2f);
        newCarTail = MakeMaterial(shader, new Color(.55f, .012f, .006f), 1.2f);
        newCarBrake = MakeMaterial(shader, new Color(.55f, .015f, .006f), 4f);
        // Keep the R34's actual reflector face visible instead of washing it
        // out into a uniformly white disc.
        skylineProjector = MakeMaterial(shader, new Color(.58f, .58f, .56f), 1.25f);
        lowBeamCookie = MakeBeamCookie(false);
        highBeamCookie = MakeBeamCookie(true);
    }

    // Fahrzeuge 03.12.2026: light per direction for the road below a lamp. A ground point seen
    // 'depression' degrees below the horizon is close (lamp height / tan) and catches the light
    // almost head-on, so a flat pattern burns the first metres of road out (white patch in rain).
    // Full light from 'fullBelow' degrees up (the far road), then (sin fullBelow / sin depression)^power.
    internal static float NearFieldFade(float depression, float fullBelow, float power)
    {
        if (depression <= fullBelow) return 1f;
        return Mathf.Pow(Mathf.Sin(fullBelow * Mathf.Deg2Rad) / Mathf.Sin(Mathf.Min(depression, 89f) * Mathf.Deg2Rad), power);
    }

    // Both front spots share one modest, soft-edged cookie. RGB and alpha
    // carry the same mask so different URP cookie atlas formats agree.
    internal static Texture2D MakeBeamCookie(bool highBeam)
    {
        int size = RefinedBeam ? 256 : 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        texture.name = highBeam ? "Vehicle high beam cookie" : "Vehicle low beam cookie";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size;
            float v = (y + .5f) / size;
            // A broad horizontal pattern with a soft upper cutoff.  The
            // lower portion limits the intense near-ground hotspot while the
            // centre retains energy for the road farther ahead.
            float horizontal = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(u, 1f - u) / .12f));
            float nearAttenuation = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((v - .28f) / .19f));
            float cutoff = highBeam ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((.86f - v) / .15f)) :
                Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((.57f - v) / .06f));
            float mask = horizontal * nearAttenuation * cutoff;
            if (RefinedBeam)
            {
                float across = u * 2f - 1f, vertical = v * 2f - 1f;
                float shoulder = Mathf.Exp(-Mathf.Pow(Mathf.Abs(across) / .72f, 4f));
                float lower = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.96f, -.48f, vertical));
                float step = .035f + .06f * Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.0f,.55f,across));
                float upper = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(highBeam ? .65f : step, highBeam ? .95f : step+.07f, vertical));
                float hotspot = Mathf.Exp(-(across * across / .35f + (vertical + .12f) * (vertical + .12f) / .19f));
                mask = shoulder * lower * upper * (.28f + .72f * hotspot);
                // Typical profile: low beam 52 degrees wide, aimed 2 degrees down; high beam 28 degrees, .5 down.
                float tanHalf = Mathf.Tan((highBeam ? 14f : 26f) * Mathf.Deg2Rad);
                float depression = (highBeam ? .5f : 2f) - Mathf.Atan(vertical * tanHalf) * Mathf.Rad2Deg;
                mask *= NearFieldFade(depression, highBeam ? 3f : 4.5f, 1.6f);
            }
            byte value = (byte)Mathf.RoundToInt(255f * mask);
            pixels[y * size + x] = new Color32(value, value, value, value);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }
    private static Material MakeMaterial(Shader shader, Color color, float emission)
    {
        var material = new Material(shader);
        material.color = color;
        if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
        if (emission > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * emission);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        return material;
    }
    private void Update()
    {
        if (walker == null) walker = GetComponent<GarageFirstPerson>();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        bool driver = car.enabled && (walker == null || (!walker.IsOnFoot && !walker.VehicleMenuOpen)) && (tuning == null || !tuning.ShopOpen);
        flashHeld = driver && !NeonPauseMenu.IsPaused && Time.timeScale > 0f &&
            (Application.isFocused || Application.isBatchMode) && NeonInputBindings.Get(NeonInputBindings.Action.FlashHighBeam);
        if (driver && !NeonPauseMenu.IsPaused && Time.timeScale > 0f && (Application.isFocused || Application.isBatchMode))
        {
            if(NeonInputBindings.GetDown(NeonInputBindings.Action.ParkingLights)) SetParkingLights(!ParkingLightsOn);
            if(NeonInputBindings.GetDown(NeonInputBindings.Action.RearFog)) SetRearFog(!RearFogOn);
            if (NeonInputBindings.GetDown(NeonInputBindings.Action.Headlights)) StepLightSwitch();
            SetControls(NeonInputBindings.GetDown(NeonInputBindings.Action.IndicatorLeft),
                NeonInputBindings.GetDown(NeonInputBindings.Action.IndicatorRight),
                NeonInputBindings.GetDown(NeonInputBindings.Action.Hazard),
                false,
                NeonInputBindings.GetDown(NeonInputBindings.Action.HighBeam));
        }
    }
    // The light key turns like a real rotary switch: off -> parking/position
    // lights -> low beam -> off. Scripts keep using SetControls (on/off).
    public void StepLightSwitch()
    {
        if (headlights) SetControls(false, false, false, true, false);
        else if (parking) { parking = false; SetControls(false, false, false, true, false); }
        else SetParkingLights(true);
    }
    // Arguments are button presses, not latched states.
    public void SetControls(bool leftPressed, bool rightPressed, bool hazardPressed, bool lightPressed, bool highPressed)
    {
        if (leftPressed) { bool next = !left || hazard; left = next; right = hazard = false; }
        if (rightPressed) { bool next = !right || hazard; right = next; left = hazard = false; }
        if (hazardPressed) { hazard = !hazard; if (hazard) left = right = false; }
        if (lightPressed) { headlights = !headlights; parking = false; if(!headlights){highBeam=false;rearFog=false;} }
        if (highPressed) { highBeam = !highBeam; if (highBeam) { headlights = true; parking=false; } }
    }
    public struct LightingState { internal bool left, right, hazard, headlights, highBeam, parking, rearFog; }
    public LightingState CaptureState() => new LightingState { left=left, right=right, hazard=hazard, headlights=headlights, highBeam=highBeam, parking=parking, rearFog=rearFog };
    public void RestoreState(LightingState state)
    {
        flashHeld=false; left=state.left; right=state.right; hazard=state.hazard; headlights=state.headlights; highBeam=state.highBeam; parking=state.parking; rearFog=state.rearFog;
        RefreshLights();
    }
    public void ResetForVehicleSelection()
    {
        brakeBeforePause = false;
        flashHeld = false; left = right = hazard = headlights = highBeam = parking = rearFog = false;
        RefreshLights();
    }
    public void NotifyVehicleVisualChanged()
    {
        modelId = null;
        RefreshLights();
    }
    // LED projectors read cool white next to warm street lighting; the A80's
    // halogen reflectors stay warm and the R34 keeps its neutral xenon tint.
    // (Kept here: the profile table is pinned by the urban cache.)
    private Color BeamColour => modelId == "toyota_supra_a80" ? new Color(1f, .93f, .82f) :
        modelId == "nissan_skyline_rb26" ? profile.BeamColour : new Color(.93f, .965f, 1f);
    private NeonVehicleContactShadow.Driving chassisContact;
    private Vector2 chassisSize;
    private float chassisCentreZ;
    private void LateUpdate()
    {
        RefreshLights();
        chassisContact.Update(transform,chassisSize,chassisCentreZ,rig && NeonGraphicsQuality.PremiumSurfacesActive &&
            !NeonGraphicsQuality.InteriorShadowsActive, false);
    }
    private void OnDisable() => chassisContact.Hide();
    public void RefreshLights()
    {
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        string id = selection != null ? selection.ActiveVehicleId : "bmw";
        if (rig == null || modelId != id) BuildRig(id);
        if (rig == null) return;
        ScanLitLampsWhenReady();
        // Pause temporarily disables the controller; keep the last actual
        // occupied/engine state until gameplay resumes rather than flickering.
        if (!NeonPauseMenu.IsPaused)
        {
            brakeBeforePause = car != null && car.isActiveAndEnabled && car.DriverBrakeLightInput;
            daytimeEligible = car != null && car.isActiveAndEnabled && car.EngineRunning &&
                (walker == null || !walker.IsOnFoot);
        }
        if (e92TailMaterials != null && !e92TailMaterials.Apply(PositionLightsOn))
        {
            e92TailMaterials.Dispose();
            e92TailMaterials = null;
            // A tuning system may replace a renderer's material. Rebind to
            // its new texture instead of restoring over the user's change.
            if (E92TailMaterials.TryCreate(transform.Find("Imported BMW (visual)"), out e92TailMaterials))
            {
                if (!e92BrakeTextured) e92TailMaterials.DisableTexturedBrake();
                e92TailMaterials.Apply(PositionLightsOn);
            }
            else
                Debug.LogWarning("E92 original tail-light materials changed; using existing light geometry.");
        }
        if (f82TailMaterials != null && !f82TailMaterials.Apply(PositionLightsOn, BrakeLightsOn))
        {
            f82TailMaterials.Dispose();
            f82TailMaterials = null;
            Debug.LogWarning("F82 tail-light material changed externally; keeping the current renderer.");
        }
        int shadowSize = FrontLightsOn && NeonGraphicsQuality.PremiumSurfacesActive ?
            NeonGraphicsQuality.LocalShadowResolution(QualitySettings.GetQualityLevel()) : 0;
        float beamPower = HighBeamOn ? profile.HighPower : profile.LowPower;
        if (shadowSize > 0 && !NeonCityLighting.NightActive && !NeonGraphicsQuality.InteriorShadowsActive &&
            !NeonDestinationPresentation.ShowroomVisitor)
        {
            var weather = NeonWeatherSystem.Instance;
            if (!weather || !weather.CameraSheltered)
                beamPower *= Mathf.Lerp(.07f,.30f,weather ? weather.CurrentRain : 0f);
        }
        bool blink = NeonVehicleLightProfile.BlinkOn;
        for (int i = 0; i < 2; i++)
        {
            bool newCar = modelId == "bmw_m8_f92" || modelId == "porsche_911_gt2_rs" || modelId == "porsche_911_gt3_rs_992" || modelId == "audi_r8_v10_gt";
            bool audi = modelId == "audi_r8_v10_gt";
            heads[i].sharedMaterial = FrontLightsOn ? ledDaylight : (DaytimeRunningLightsOn ? ledWhite : darkWhite);
            dippedProjectors[i].sharedMaterial = modelId == "porsche_911_gt2_rs" ? (HighBeamOn ? ledHigh : ledDaylight) : modelId == "nissan_skyline_rb26" ? skylineProjector : ledWhite;
            highProjectors[i].sharedMaterial = modelId == "porsche_911_gt2_rs" ? ledDaylight : modelId == "nissan_skyline_rb26" ? skylineProjector : ledWhite;
            if (audi) { dippedProjectors[i].sharedMaterial = ledHigh; highProjectors[i].sharedMaterial = ledWhite; }
            if (frontOptics != null)
            {
                heads[i].sharedMaterial = frontOptics.Running;
                dippedProjectors[i].sharedMaterial = HighBeamOn && modelId == "porsche_911_gt2_rs" ? frontOptics.High : frontOptics.Low;
                highProjectors[i].sharedMaterial = frontOptics.High;
            }
            tails[i].sharedMaterial = PositionLightsOn ? (newCar ? newCarTail : tailRed) : darkRed;
            brakes[i].sharedMaterial = BrakeLightsOn ?
                (modelId == "bmw" && e92TailMaterials != null && e92TailMaterials.BrakeMaterial != null ? e92TailMaterials.BrakeMaterial :
                 newCar ? newCarBrake : (modelId == "c63_coupe" || modelId == "bmw_m4_g82" || modelId == "nissan_skyline_rb26" || e92GtsVisual) ? softBrakeRed : brakeRed) : (PositionLightsOn ? tailRed : darkRed);
            reverses[i].sharedMaterial = ReverseLightsOn ? (newCar ? daytimeWhite : white) : darkWhite;
            bool signal = blink && (i == 0 ? LeftIndicatorOn : RightIndicatorOn);
            frontIndicators[i].sharedMaterial = signal ? (modelId == "bmw" ? e92Amber : newCar ? newCarAmber : amber) : darkAmber;
            rearIndicators[i].sharedMaterial = signal ? (modelId == "bmw" ? e92Amber : newCar ? newCarAmber : amber) : darkAmber;
            heads[i].enabled = (FrontLightsOn || (DaytimeRunningLightsOn && modelId != "nissan_skyline_rb26")) && modelId != "bmw_m4_g82";
            dippedProjectors[i].enabled = headlights || (flashHeld && modelId == "porsche_911_gt2_rs");
            highProjectors[i].enabled = HighBeamOn && modelId != "porsche_911_gt2_rs";
            tails[i].enabled = modelId != "bmw_m8_f92" && PositionLightsOn && (!sharedTailBrake[i] || !BrakeLightsOn) && e92TailMaterials == null && f82TailMaterials == null && !e92GtsVisual && !replacementG82;
            brakes[i].enabled = BrakeLightsOn && (modelId != "bmw_m8_f92" || m8BlendkitVisual) && f82TailMaterials == null && !replacementG82;
            // Real F92: the L guides glow as tail lamps whenever lights are on.
            if (modelId == "bmw_m8_f92" && m8BlendkitVisual && PositionLightsOn && !BrakeLightsOn) { brakes[i].sharedMaterial = newCarTail; brakes[i].enabled = true; }
            reverses[i].enabled = ReverseLightsOn;
            frontIndicators[i].enabled = rearIndicators[i].enabled = signal;
            beams[i].enabled = FrontLightsOn && (!beamDamage[i] || !beamDamage[i].IsBroken);
            NeonGraphicsQuality.ConfigureLocalShadow(beams[i], shadowSize);
            beams[i].cookie = HighBeamOn ? highBeamCookie : lowBeamCookie;
            beams[i].range = HighBeamOn ? profile.HighRange : profile.LowRange;
            beams[i].spotAngle = HighBeamOn ? profile.HighAngle : profile.LowAngle;
            beams[i].innerSpotAngle = HighBeamOn ? 8f : 14f;
            beams[i].intensity = beamPower;
            beams[i].color = BeamColour;
            float yaw = HighBeamOn ? (i == 0 ? -1f : 1f) : 0f;
            beams[i].transform.localRotation = Quaternion.Euler(HighBeamOn ? .5f : RefinedBeam ? 2f : 1.5f, yaw, 0f);
            if (headGlare[i] != null)
            {
                // Dazzle only when looking (almost) straight into the beam.
                headGlare[i].Colour = BeamColour;
                headGlare[i].Power = HighBeamOn ? 1.25f : FrontLightsOn ? .8f : 0f;
                // Only when looking almost straight into the beam.
                headGlare[i].ConeStart = HighBeamOn ? .72f : .82f;
            }
            if (frontShape[i] != null) { frontShape[i].SetColour(BeamColour); frontShape[i].Set(FrontLightsOn ? .6f : 0f); }
            // Parking/position light: only the model's own position emitters
            // (rings, guides, eyebrows) glow, softly, without the projector.
            if (parkShape[i] != null) { parkShape[i].SetColour(BeamColour); parkShape[i].Set(ParkingLightsOn ? .32f : 0f); }
            if (highShape[i] != null) { highShape[i].SetColour(BeamColour); highShape[i].Set(HighBeamOn ? .7f : 0f); }
            if (tailShape[i] != null)
            {
                if (brakeShape[i] == null || brakeShape[i] == tailShape[i]) tailShape[i].Set(BrakeLightsOn ? 1f : PositionLightsOn ? .35f : 0f);
                // A scanned brake group already holds every lamp lit while
                // braking; the tail group then rests to avoid double glow.
                else if (brakeScanned) { tailShape[i].Set(PositionLightsOn && !BrakeLightsOn ? .35f : 0f); brakeShape[i].Set(BrakeLightsOn ? 1f : 0f); }
                else { tailShape[i].Set(PositionLightsOn ? .35f : 0f); brakeShape[i].Set(BrakeLightsOn ? 1f : 0f); }
            }
        }
        RefreshExtraOptics();
        if (centerBrake != null)
        {
            centerBrake.sharedMaterial = modelId == "nissan_skyline_rb26" ? softBrakeRed : newCarBrake;
            centerBrake.enabled = BrakeLightsOn;
        }
        if (g82OriginalLights != null)
        {
            var state = HighBeamOn ? NeonG82OriginalLightGuides.State.HighBeam :
                HeadlightsOn ? NeonG82OriginalLightGuides.State.LowBeam :
                ParkingLightsOn ? NeonG82OriginalLightGuides.State.Parking :
                DaytimeRunningLightsOn ? NeonG82OriginalLightGuides.State.Daytime : NeonG82OriginalLightGuides.State.Off;
            if (!g82OriginalLights.Apply(state))
            {
                Debug.LogWarning("G82 original light surfaces changed externally; preserving the current renderer without synthetic guides.");
                g82OriginalLights.Dispose();
                g82OriginalLights = null;
            }
        }
    }
    // The Vorsteiner export assigns bright white reflector material to the
    // original red light-guide geometry. Keep the authored surfaces and
    // tint only the two rear-guide renderers, not the clear reverse segment.
    private sealed class F82TailMaterials
    {
        private sealed class Slot { public Renderer renderer; public int index; public Material original, copy; public bool guide, bumperReflector; }
        private readonly List<Slot> slots = new List<Slot>();
        private int lastState = -1;
        public static bool TryCreate(Transform model, out F82TailMaterials result)
        {
            result = null;
            if (model == null) return false;
            var candidate = new F82TailMaterials();
            int guides = 0, lamps = 0, bumperReflectors = 0;
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool guide = renderer.name == "Mesh.300" || renderer.name == "Mesh.302";
                bool lamp = renderer.name == "Mesh.083" || renderer.name == "Mesh.086";
                bool bumperReflector = renderer.name == "Mesh.082";
                if (!guide && !lamp && !bumperReflector) continue;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var mat = materials[i];
                    if (mat == null || ((guide || bumperReflector) && !mat.name.Equals("REFLECTOR - White", System.StringComparison.OrdinalIgnoreCase)) ||
                        (lamp && !mat.name.Equals("Tail lights", System.StringComparison.OrdinalIgnoreCase))) continue;
                    if (!mat.HasProperty("baseColorFactor") || !mat.HasProperty("emissiveFactor")) continue;
                    var copy = new Material(mat) { name = mat.name + " F82 rear controlled" };
                    copy.EnableKeyword("_EMISSIVE");
                    candidate.slots.Add(new Slot { renderer = renderer, index = i, original = mat, copy = copy, guide = guide, bumperReflector = bumperReflector });
                    if (guide) guides++; else if (lamp) lamps++; else bumperReflectors++;
                }
            }
            if (guides != 2 || lamps != 2 || bumperReflectors != 1) { candidate.Dispose(); return false; }
            foreach (var slot in candidate.slots)
            {
                var materials = slot.renderer.sharedMaterials; materials[slot.index] = slot.copy; slot.renderer.sharedMaterials = materials;
            }
            result = candidate; return true;
        }
        public bool Apply(bool tail, bool brake)
        {
            foreach (var slot in slots)
            {
                if (slot.renderer == null) return false;
                var materials = slot.renderer.sharedMaterials;
                if (slot.index >= materials.Length || materials[slot.index] != slot.copy) return false;
            }
            int state = (tail ? 1 : 0) | (brake ? 2 : 0);
            if (state == lastState) return true;
            lastState = state;
            foreach (var slot in slots)
            {
                slot.copy.SetColor("baseColorFactor", slot.guide || slot.bumperReflector ? new Color(.24f, .006f, .004f, 1f) : new Color(.30f, .006f, .004f, 1f));
                float strength = slot.bumperReflector ? 0f : brake ? 1.4f : tail ? .35f : 0f;
                slot.copy.SetColor("emissiveFactor", new Color(strength, .012f * strength, .004f * strength, 1f));
            }
            return true;
        }
        public void Dispose()
        {
            foreach (var slot in slots)
            {
                if (slot.renderer != null)
                {
                    var materials = slot.renderer.sharedMaterials;
                    if (slot.index < materials.Length && materials[slot.index] == slot.copy) { materials[slot.index] = slot.original; slot.renderer.sharedMaterials = materials; }
                }
                if (slot.copy != null) Object.Destroy(slot.copy);
            }
            slots.Clear();
        }
    }

    // The E92 includes a detailed original tail-light texture. Illuminate
    // that texture in the original lamp renderers instead of covering it
    // with solid strips which erase its individual lenses and light guides.
    private sealed class E92TailMaterials
    {
        private sealed class Slot
        {
            public Renderer renderer;
            public int index;
            public Material original, copy;
            public Color unlitEmission;
        }
        private readonly List<Slot> slots = new List<Slot>();
        private bool applied, lastOn;
        private float nextValidation;
        public Material BrakeMaterial { get; private set; }

        public static bool TryCreate(Transform model, out E92TailMaterials result)
        {
            result = null;
            if (model == null) return false;
            var state = new E92TailMaterials();
            int found = 0;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
            {
                string name = renderer.name.ToLowerInvariant();
                int bit = name.Contains("e92_taillight_l_") ? 1 : name.Contains("e92_taillight_r_") ? 2 :
                    name.Contains("e92_trunklight_l_") ? 4 : name.Contains("e92_trunklight_r_") ? 8 : 0;
                if (bit == 0 || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                Material[] materials = renderer.sharedMaterials;
                for (int index = 0; index < materials.Length; index++)
                {
                    Material original = materials[index];
                    if (original == null || !original.name.ToLowerInvariant().Contains("e92_signal_r_alt") ||
                        !original.HasProperty("baseColorTexture") || !original.HasProperty("emissiveTexture") ||
                        !original.HasProperty("emissiveFactor")) continue;
                    Texture texture = original.GetTexture("baseColorTexture");
                    if (texture == null) continue;
                    var copy = new Material(original) { name = original.name + " E92 rear illumination" };
                    copy.SetTexture("emissiveTexture", texture);
                    if (copy.HasProperty("emissiveTexture_ST") && original.HasProperty("baseColorTexture_ST"))
                        copy.SetVector("emissiveTexture_ST", original.GetVector("baseColorTexture_ST"));
                    if (copy.HasProperty("emissiveTexture_texCoord") && original.HasProperty("baseColorTexture_texCoord"))
                        copy.SetFloat("emissiveTexture_texCoord", original.GetFloat("baseColorTexture_texCoord"));
                    copy.EnableKeyword("_EMISSIVE");
                    state.slots.Add(new Slot { renderer = renderer, index = index, original = original, copy = copy,
                        unlitEmission = original.GetColor("emissiveFactor") });
                    found |= bit;
                }
            }
            if (found != 15) { state.Dispose(); return false; }
            foreach (Slot slot in state.slots)
            {
                Material[] materials = slot.renderer.sharedMaterials;
                materials[slot.index] = slot.copy;
                slot.renderer.sharedMaterials = materials;
            }
            state.BrakeMaterial = new Material(state.slots[0].copy) { name = "E92 textured brake light" };
            state.BrakeMaterial.SetColor("emissiveFactor", new Color(4f, .45f, .25f, 1f));
            result = state;
            return true;
        }
        public bool Apply(bool on)
        {
            if (applied && on == lastOn && Time.unscaledTime < nextValidation) return true;
            foreach (Slot slot in slots)
            {
                if (slot.renderer == null) return false;
                Material[] current = slot.renderer.sharedMaterials;
                if (slot.index >= current.Length || current[slot.index] != slot.copy) return false;
            }
            if (!applied || on != lastOn)
                foreach (Slot slot in slots)
                    slot.copy.SetColor("emissiveFactor", on ? new Color(2f, .35f, .20f, 1f) : slot.unlitEmission);
            lastOn = on;
            applied = true;
            nextValidation = Time.unscaledTime + .5f;
            return true;
        }
        public void DisableTexturedBrake()
        {
            if (BrakeMaterial != null) Object.Destroy(BrakeMaterial);
            BrakeMaterial = null;
        }
        public void Dispose()
        {
            foreach (Slot slot in slots)
            {
                if (slot.renderer != null)
                {
                    Material[] current = slot.renderer.sharedMaterials;
                    if (slot.index < current.Length && current[slot.index] == slot.copy)
                    { current[slot.index] = slot.original; slot.renderer.sharedMaterials = current; }
                }
                if (slot.copy != null) Object.Destroy(slot.copy);
            }
            slots.Clear();
            if (BrakeMaterial != null) Object.Destroy(BrakeMaterial);
            BrakeMaterial = null;
        }
    }

    // Overlay meshes copy only triangles from the imported lamp surfaces. This
    // keeps the original lens silhouettes and never paints the entire tail
    // assembly white when reverse is selected. All generated meshes are owned
    // by this component and are rebuilt only when the selected model changes.
    private sealed class Surface
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly List<int> triangles = new List<int>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public bool textured;

        // This surface has already been transformed to chassis space. Derive
        // the beam position after model normalization, rather than guessing a
        // single mounting point for every vehicle. Use the front-most point to
        // keep the light source outside the selected lens geometry.
        public bool TryGetFrontAnchor(out Vector3 anchor)
        {
            anchor = Vector3.zero;
            if (vertices.Count == 0) return false;
            Vector3 min = vertices[0], max = vertices[0];
            foreach (Vector3 vertex in vertices)
            {
                min = Vector3.Min(min, vertex);
                max = Vector3.Max(max, vertex);
            }
            anchor = new Vector3((min.x + max.x) * .5f, (min.y + max.y) * .5f, max.z + .04f);
            return true;
        }

        public void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 n, float depth)
        {
            int start = vertices.Count;
            Vector3 offset = new Vector3(0f, 0f, depth);
            vertices.Add(a + offset); vertices.Add(b + offset); vertices.Add(c + offset);
            normals.Add(n); normals.Add(n); normals.Add(n);
            if (textured) { uv.Add(Vector2.zero); uv.Add(Vector2.zero); uv.Add(Vector2.zero); }
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
        }

        // Preserve the imported UVs and smooth optical normals. Flat triangle
        // normals made the Porsche projector look like a faceted white cap.
        public void AddOptical(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc,
            float depth, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            AddTextured(a,b,c,na,depth,ua,ub,uc);
            int end=normals.Count;normals[end-3]=na;normals[end-2]=nb;normals[end-1]=nc;
        }

        private void AddTextured(Vector3 a, Vector3 b, Vector3 c, Vector3 n, float depth, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            if (!textured)
            {
                for (int i = 0; i < vertices.Count; i++) uv.Add(Vector2.zero);
                textured = true;
            }
            Add(a, b, c, n, depth);
            int end = uv.Count;
            uv[end - 3] = ua; uv[end - 2] = ub; uv[end - 1] = uc;
        }

        public Surface ForwardOffset(float depth)
        {
            var result = new Surface();
            foreach (Vector3 vertex in vertices) result.vertices.Add(vertex + Vector3.forward * depth);
            result.normals.AddRange(normals);
            result.triangles.AddRange(triangles);
            result.uv.AddRange(uv);
            result.textured = textured;
            return result;
        }

        // Clip the source triangle itself, rather than choosing a whole
        // triangle by its centre. Some imported cars use huge triangles that
        // otherwise illuminate an entire lamp or even bumper reflector.
        public void AddClipped(Vector3 a, Vector3 b, Vector3 c, Vector3 n, float depth,
            float sign, float minX, float maxX, float minY, float maxY)
        {
            float ax = a.x * sign, bx = b.x * sign, cx = c.x * sign;
            if (Mathf.Max(ax, Mathf.Max(bx, cx)) < minX || Mathf.Min(ax, Mathf.Min(bx, cx)) > maxX ||
                Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < minY || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > maxY) return;
            var polygon = new List<Vector3>(8) { a, b, c };
            Clip(polygon, v => v.x * sign - minX);
            Clip(polygon, v => maxX - v.x * sign);
            Clip(polygon, v => v.y - minY);
            Clip(polygon, v => maxY - v.y);
            for (int i = 1; i + 1 < polygon.Count; i++) Add(polygon[0], polygon[i], polygon[i + 1], n, depth);
        }

        // Restrict the original lens triangles to a thin, sloped light guide.
        // The resulting vertices remain on the imported lamp geometry.
        public void AddGuideSegment(Vector3 a, Vector3 b, Vector3 c, Vector3 n, float depth,
            float sign, Vector2 start, Vector2 end, float width)
        {
            Vector2 direction = end - start;
            if (direction.sqrMagnitude < 1e-10f) return;
            float radius=width*.5f;
            float minX=Mathf.Min(start.x,end.x)-radius,maxX=Mathf.Max(start.x,end.x)+radius;
            float minY=Mathf.Min(start.y,end.y)-radius,maxY=Mathf.Max(start.y,end.y)+radius;
            if(Mathf.Max(a.x*sign,Mathf.Max(b.x*sign,c.x*sign))<minX ||
               Mathf.Min(a.x*sign,Mathf.Min(b.x*sign,c.x*sign))>maxX ||
               Mathf.Max(a.y,Mathf.Max(b.y,c.y))<minY || Mathf.Min(a.y,Mathf.Min(b.y,c.y))>maxY)return;
            Vector2 edge = new Vector2(-direction.y, direction.x).normalized * (width * .5f);
            Vector2[] corners = { start-edge, end-edge, end+edge, start+edge };
            var polygon=new List<Vector3>(8){a,b,c};
            for(int i=0;i<4&&polygon.Count>=3;i++)
            {
                Vector2 p=corners[i], d=corners[(i+1)%4]-p;
                Clip(polygon,v=>d.x*(v.y-p.y)-d.y*(v.x*sign-p.x));
            }
            for(int i=1;i+1<polygon.Count;i++)Add(polygon[0],polygon[i],polygon[i+1],n,depth);
        }

        // Keep the source UVs when trimming the E92's brake section so its
        // real LED texture remains visible even when that section brightens.
        public void AddClippedTextured(Vector3 a, Vector3 b, Vector3 c, Vector3 n, float depth,
            float sign, float minX, float maxX, float minY, float maxY, Vector2 ua, Vector2 ub, Vector2 uc,bool clearIndicator=false)
        {
            float ax = a.x * sign, bx = b.x * sign, cx = c.x * sign;
            if (Mathf.Max(ax, Mathf.Max(bx, cx)) < minX || Mathf.Min(ax, Mathf.Min(bx, cx)) > maxX ||
                Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < minY || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > maxY) return;
            Vector3 e0 = b - a, e1 = c - a;
            float d00 = Vector3.Dot(e0, e0), d01 = Vector3.Dot(e0, e1), d11 = Vector3.Dot(e1, e1);
            float denominator = d00 * d11 - d01 * d01;
            if (Mathf.Abs(denominator) < 1e-18f) return;
            var polygon = new List<Vector3>(8) { a, b, c };
            Clip(polygon, v => v.x * sign - minX); Clip(polygon, v => maxX - v.x * sign);
            Clip(polygon, v => v.y - minY); Clip(polygon, v => maxY - v.y);
            Vector2 Map(Vector3 p)
            {
                Vector3 v = p - a;
                float d20 = Vector3.Dot(v, e0), d21 = Vector3.Dot(v, e1);
                float s = (d11 * d20 - d01 * d21) / denominator, t = (d00 * d21 - d01 * d20) / denominator;
                return ua + (ub - ua) * s + (uc - ua) * t;
            }
            void Emit(List<Vector3> points)
            {
                for(int i=1;i+1<points.Count;i++)AddTextured(points[0],points[i],points[i+1],n,depth,Map(points[0]),Map(points[i]),Map(points[i+1]));
            }
            if(!clearIndicator){Emit(polygon);return;}
            // The R34's inner red ring surrounds a separate amber indicator.
            // Subtract that original chamber from the tail emission while
            // retaining the source's curved geometry and interpolated UVs.
            for(int edge=0;edge<16&&polygon.Count>=3;edge++)
            {
                float angle=2*Mathf.PI*edge/16,nx=Mathf.Cos(angle),ny=Mathf.Sin(angle);
                float Inside(Vector3 point)=>1-nx*(point.x*sign-.435f)/.034f-ny*(point.y-.12f)/.034f;
                var outside=new List<Vector3>(polygon);Clip(outside,point=>-Inside(point));Emit(outside);Clip(polygon,Inside);
            }
        }

        // Clip the real lens triangles to a sixteen-sided elliptical aperture.
        // This preserves the source lens curvature instead of placing a flat
        // replacement surface or a rectangular patch over the light guide.
        public void AddClippedEllipse(Vector3 a, Vector3 b, Vector3 c, Vector3 n, float depth,
            float sign, float centerX, float centerY, float radiusX, float radiusY)
        {
            float ax = a.x * sign, bx = b.x * sign, cx = c.x * sign;
            if (Mathf.Max(ax, Mathf.Max(bx, cx)) < centerX - radiusX || Mathf.Min(ax, Mathf.Min(bx, cx)) > centerX + radiusX ||
                Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < centerY - radiusY || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > centerY + radiusY) return;
            var polygon = new List<Vector3>(20) { a, b, c };
            const int segments = 16;
            for (int i = 0; i < segments && polygon.Count >= 3; i++)
            {
                float angle = (2f * Mathf.PI * i) / segments;
                float nx = Mathf.Cos(angle), ny = Mathf.Sin(angle);
                Clip(polygon, v => 1f - nx * (v.x * sign - centerX) / radiusX - ny * (v.y - centerY) / radiusY);
            }
            for (int i = 1; i + 1 < polygon.Count; i++) Add(polygon[0], polygon[i], polygon[i + 1], n, depth);
        }

        // Intersect the original lamp glass with narrow convex ring segments.
        // Whole-triangle selection would fill large parts of the headlamp.
        public void AddClippedAnnulus(Vector3 a, Vector3 b, Vector3 c, Vector3 n, float depth,
            float sign, float centerX, float centerY, float radiusX, float radiusY, float innerScale)
        {
            float ax=a.x*sign,bx=b.x*sign,cx=c.x*sign;
            float triMinX=Mathf.Min(ax,Mathf.Min(bx,cx)),triMaxX=Mathf.Max(ax,Mathf.Max(bx,cx));
            float triMinY=Mathf.Min(a.y,Mathf.Min(b.y,c.y)),triMaxY=Mathf.Max(a.y,Mathf.Max(b.y,c.y));
            if (triMaxX<centerX-radiusX || triMinX>centerX+radiusX || triMaxY<centerY-radiusY || triMinY>centerY+radiusY) return;
            const int segments=24;
            for(int i=0;i<segments;i++)
            {
                float a0=2f*Mathf.PI*i/segments,a1=2f*Mathf.PI*(i+1)/segments;
                Vector2 u0=new Vector2(Mathf.Cos(a0)*radiusX,Mathf.Sin(a0)*radiusY);
                Vector2 u1=new Vector2(Mathf.Cos(a1)*radiusX,Mathf.Sin(a1)*radiusY);
                Vector2 origin=new Vector2(centerX,centerY);
                Vector2[] corners={origin+u0*innerScale,origin+u0,origin+u1,origin+u1*innerScale};
                float minX=Mathf.Min(Mathf.Min(corners[0].x,corners[1].x),Mathf.Min(corners[2].x,corners[3].x));
                float maxX=Mathf.Max(Mathf.Max(corners[0].x,corners[1].x),Mathf.Max(corners[2].x,corners[3].x));
                float minY=Mathf.Min(Mathf.Min(corners[0].y,corners[1].y),Mathf.Min(corners[2].y,corners[3].y));
                float maxY=Mathf.Max(Mathf.Max(corners[0].y,corners[1].y),Mathf.Max(corners[2].y,corners[3].y));
                if(triMaxX<minX||triMinX>maxX||triMaxY<minY||triMinY>maxY)continue;
                var polygon=new List<Vector3>(8){a,b,c};
                for(int edge=0;edge<4&&polygon.Count>=3;edge++)
                {
                    Vector2 p=corners[edge], q=corners[(edge+1)%4], d=q-p;
                    Clip(polygon,v=>d.x*(v.y-p.y)-d.y*(v.x*sign-p.x));
                }
                for(int k=1;k+1<polygon.Count;k++)Add(polygon[0],polygon[k],polygon[k+1],n,depth);
            }
        }
        private static void Clip(List<Vector3> polygon, System.Func<Vector3, float> plane)
        {
            if (polygon.Count == 0) return;
            var output = new List<Vector3>(polygon.Count + 2);
            Vector3 previous = polygon[polygon.Count - 1];
            float prevDistance = plane(previous);
            foreach (Vector3 current in polygon)
            {
                float distance = plane(current);
                if ((distance >= 0f) != (prevDistance >= 0f))
                    output.Add(Vector3.Lerp(previous, current, prevDistance / (prevDistance - distance)));
                if (distance >= 0f) output.Add(current);
                previous = current; prevDistance = distance;
            }
            polygon.Clear(); polygon.AddRange(output);
        }
    }

    // The G82 and C63 guides were calibrated against their imported clear
    // lenses. Each edge is projected onto the lens so the overlay follows its
    // curvature. A complete pair is required before either side is replaced.
    private struct GuideTriangle { public Vector3 a, b, c; }
    private sealed class GuideGlass
    {
        public readonly List<GuideTriangle> triangles = new List<GuideTriangle>();
        public Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        public Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
    }

    private static readonly Vector2[][] G82GuidePaths =
    {
        new[] { new Vector2(.505f, -.030f), new Vector2(.510f, -.066f), new Vector2(.525f, -.081f), new Vector2(.550f, -.085f), new Vector2(.578f, -.077f), new Vector2(.598f, -.057f), new Vector2(.601f, -.022f) },
        new[] { new Vector2(.653f, .004f), new Vector2(.653f, -.035f), new Vector2(.664f, -.060f), new Vector2(.690f, -.068f), new Vector2(.720f, -.060f), new Vector2(.745f, -.045f), new Vector2(.750f, -.010f) }
    };

    private static readonly Vector2[][] C63GuidePaths =
    {
        new[] { new Vector2(.520f, -.111f), new Vector2(.560f, -.051f), new Vector2(.620f, -.019f), new Vector2(.690f, .002f), new Vector2(.750f, .014f), new Vector2(.780f, .017f) }
    };

    private bool TryBuildGuides(Transform model, string id, out Surface[] result)
    {
        result = null;
        var glass = new[] { new GuideGlass(), new GuideGlass() };
        foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>())
        {
            if (id == "c63_coupe"
                ? filter.name.IndexOf("frontkit", System.StringComparison.OrdinalIgnoreCase) < 0
                : !string.Equals(filter.name, "Object_21", System.StringComparison.OrdinalIgnoreCase)) continue;
            Mesh mesh = filter.sharedMesh;
            Renderer renderer = filter.GetComponent<Renderer>();
            if (mesh == null || !mesh.isReadable || renderer == null || !renderer.enabled || !filter.gameObject.activeInHierarchy) continue;
            Material[] materials = renderer.sharedMaterials;
            Vector3[] local = mesh.vertices;
            Matrix4x4 toCar = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var vertices = new Vector3[local.Length];
            for (int i = 0; i < local.Length; i++) vertices[i] = toCar.MultiplyPoint3x4(local[i]);
            for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
            {
                Material material = materials[sub];
                if (material == null || material.name.IndexOf(id == "c63_coupe" ? "light_glass" : "glassclear", System.StringComparison.OrdinalIgnoreCase) < 0 ||
                    mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                int[] indices = mesh.GetTriangles(sub);
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    var triangle = new GuideTriangle { a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]] };
                    Vector3 center = (triangle.a + triangle.b + triangle.c) / 3f;
                    if (center.z < 1.55f || center.z > 2.5f || Mathf.Abs(center.x) < .2f ||
                        Mathf.Abs(center.x) > 1.02f || center.y < -.38f || center.y > .48f) continue;
                    GuideGlass side = glass[center.x < 0f ? 0 : 1];
                    side.triangles.Add(triangle);
                    Vector2 xyA = new Vector2(Mathf.Abs(triangle.a.x), triangle.a.y);
                    Vector2 xyB = new Vector2(Mathf.Abs(triangle.b.x), triangle.b.y);
                    Vector2 xyC = new Vector2(Mathf.Abs(triangle.c.x), triangle.c.y);
                    side.min = Vector2.Min(Vector2.Min(Vector2.Min(side.min, xyA), xyB), xyC);
                    side.max = Vector2.Max(Vector2.Max(Vector2.Max(side.max, xyA), xyB), xyC);
                }
            }
        }

        var guides = new[] { new Surface(), new Surface() };
        Vector2 nominalMin = id == "c63_coupe" ? new Vector2(.446182489f, -.168137133f) : new Vector2(.383f, -.118f);
        Vector2 nominalMax = id == "c63_coupe" ? new Vector2(.799199760f, .049725477f) : new Vector2(.832f, .031f);
        Vector2 nominalSize = nominalMax - nominalMin;
        for (int side = 0; side < 2; side++)
        {
            GuideGlass lens = glass[side];
            Vector2 size = lens.max - lens.min;
            if (lens.triangles.Count == 0 || size.x < nominalSize.x * .7f || size.x > nominalSize.x * 1.3f ||
                size.y < nominalSize.y * .7f || size.y > nominalSize.y * 1.3f) return false;
            int sign = side == 0 ? -1 : 1;
            foreach (Vector2[] source in id == "c63_coupe" ? C63GuidePaths : G82GuidePaths)
            {
                var path = new List<Vector2>();
                for (int i = 0; i + 1 < source.Length; i++)
                {
                    int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(source[i], source[i + 1]) / .006f));
                    for (int step = 0; step < steps; step++)
                        path.Add(Vector2.Lerp(source[i], source[i + 1], step / (float)steps));
                }
                path.Add(source[source.Length - 1]);
                Surface guide = guides[side];
                int first = guide.vertices.Count;
                for (int i = 0; i < path.Count; i++)
                {
                    Vector2 tangent = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                    Vector2 perpendicular = new Vector2(-tangent.y, tangent.x);
                    for (int edge = -1; edge <= 1; edge += 2)
                    {
                        Vector2 raw = path[i] + perpendicular * (edge * .004f);
                        Vector2 mapped = lens.min + Vector2.Scale(raw - nominalMin,
                            new Vector2(size.x / nominalSize.x, size.y / nominalSize.y));
                        mapped.x *= sign;
                        if (!TryProjectGuide(lens.triangles, mapped, out Vector3 point, out Vector3 normal)) return false;
                        guide.vertices.Add(point + normal * .0015f);
                        guide.normals.Add(normal);
                    }
                    if (i == 0) continue;
                    int a = first + (i - 1) * 2, b = first + i * 2;
                    guide.triangles.Add(a); guide.triangles.Add(a + 1); guide.triangles.Add(b);
                    guide.triangles.Add(b); guide.triangles.Add(a + 1); guide.triangles.Add(b + 1);
                }
            }
        }
        result = guides;
        return true;
    }

    private static bool TryProjectGuide(List<GuideTriangle> triangles, Vector2 p, out Vector3 point, out Vector3 normal)
    {
        float maxZ = float.NegativeInfinity, minZ = float.PositiveInfinity;
        Vector3 chosenNormal = Vector3.zero;
        int count = 0;
        foreach (GuideTriangle triangle in triangles)
        {
            Vector2 a = new Vector2(triangle.a.x, triangle.a.y);
            Vector2 u = new Vector2(triangle.b.x - triangle.a.x, triangle.b.y - triangle.a.y);
            Vector2 v = new Vector2(triangle.c.x - triangle.a.x, triangle.c.y - triangle.a.y);
            Vector2 w = p - a;
            float den = u.x * v.y - u.y * v.x;
            if (Mathf.Abs(den) < 1e-8f) continue;
            float l1 = (w.x * v.y - w.y * v.x) / den, l2 = (u.x * w.y - u.y * w.x) / den;
            if (l1 < -.0001f || l2 < -.0001f || l1 + l2 > 1.0001f) continue;
            float z = triangle.a.z + l1 * (triangle.b.z - triangle.a.z) + l2 * (triangle.c.z - triangle.a.z);
            Vector3 n = Vector3.Cross(triangle.b - triangle.a, triangle.c - triangle.a).normalized;
            if (Mathf.Abs(n.z) < .1f) continue;
            if (n.z < 0f) n = -n;
            count++;
            minZ = Mathf.Min(minZ, z);
            if (z > maxZ) { maxZ = z; chosenNormal = n; }
        }
        point = new Vector3(p.x, p.y, maxZ);
        normal = chosenNormal;
        return count > 0 && maxZ - minZ <= .01f && !float.IsNaN(maxZ) && chosenNormal.sqrMagnitude > .5f;
    }

    private void BuildRig(string id)
    {
        var geometry = PrototypeCarController.ProfileForVehicle(id);
        chassisSize = new Vector2(Mathf.Clamp(geometry.frontTrack + .22f,1.5f,2.2f),
            Mathf.Clamp(geometry.wheelbase + 1.45f,3.6f,5.3f));
        chassisCentreZ = geometry.axleCenterZ;
        DisposeExtraSourceMaterials();
        if (f82TailMaterials != null) { f82TailMaterials.Dispose(); f82TailMaterials = null; }
        if (frontOptics != null) { frontOptics.Dispose(); frontOptics = null; }
        if (g82OriginalLights != null) { g82OriginalLights.Dispose(); g82OriginalLights = null; }
        if (e92TailMaterials != null) { e92TailMaterials.Dispose(); e92TailMaterials = null; }
        e92BrakeTextured = false;
        e92GtsVisual = false;
        if (rig != null) { rig.gameObject.SetActive(false); Destroy(rig.gameObject); }
        for (int i = 0; i < 2; i++)
        {
            NeonLampGlare.Unregister(headGlare[i]); NeonLampGlare.Unregister(frontShape[i]); NeonLampGlare.Unregister(highShape[i]);
            NeonLampGlare.Unregister(tailShape[i]); NeonLampGlare.Unregister(brakeShape[i]); NeonLampGlare.Unregister(parkShape[i]);
            headGlare[i] = null; frontShape[i] = highShape[i] = tailShape[i] = brakeShape[i] = parkShape[i] = null;
        }
        for (int k = 0; k < 4; k++) { scanPending[k] = true; litFrames[k] = 0; }
        brakeScanned = false;
        centerBrake = null;
        foreach (Mesh mesh in generatedMeshes) if (mesh != null) Destroy(mesh);
        generatedMeshes.Clear();
        modelId = id;
        profile = NeonVehicleLightProfile.For(id);
        var damageController = GetComponent<VehicleDamageController>();
        rig = new GameObject("Vehicle lights").transform;
        rig.SetParent(transform, false);
        Transform model = null;
        string selectedName = "Selected car - " + id;
        foreach (Transform child in transform)
            if (child.name == selectedName && child.gameObject.activeInHierarchy) { model = child; break; }
        if (model == null && id == "bmw") model = transform.Find("Imported BMW (visual)");
        m8BlendkitVisual = id == "bmw_m8_f92" && model != null && model.Find("M8 F92 donor interior") != null;
        CalibrateSourceOpticSpace(model);
        e92GtsVisual = id == "bmw" && model != null && model.GetComponent<E92GtsLightVisuals>() != null && model.GetComponent<E92GtsLightVisuals>().Ready;
        // Six and seven hold optional low/high projectors, eight to ten the
        // model-specific indicator/reverse candidates, and eleven the E92
        // brake sections, which are distinct from its tail-light guides.
        Surface[,] surfaces = new Surface[12, 2];
        Surface centerBrakeSurface = new Surface();
        for (int kind = 0; kind < 12; kind++)
            for (int side = 0; side < 2; side++) surfaces[kind, side] = new Surface();
        if (model != null)
        {
            ExtractLampSurfaces(model, id, surfaces, centerBrakeSurface);
            ExtractCurrentOptics(model, surfaces, centerBrakeSurface);
            if (id == "bmw_m4_f82" && !F82TailMaterials.TryCreate(model, out f82TailMaterials))
                Debug.LogWarning("F82 original rear guides unavailable; retaining the existing light rig.");
            if (e92GtsVisual || id == "porsche_911_gt2_rs")
                frontOptics = new NeonFrontLampOptics(transform, model, e92GtsVisual);
        }
        if(centerBrakeSurface.triangles.Count > 0)
            centerBrake = Lens("Center brake", centerBrakeSurface, newCarBrake);
        if (id == "bmw" && model != null && model.name == "Imported BMW (visual)" && !E92TailMaterials.TryCreate(model, out e92TailMaterials))
            Debug.LogWarning("E92 original tail-light texture unavailable; using the existing light geometry.");
        e92BrakeTextured = surfaces[11, 0].textured && surfaces[11, 1].textured;
        if (e92TailMaterials != null && !e92BrakeTextured)
            e92TailMaterials.DisableTexturedBrake();
        if (id == "bmw_m4_g82" && !replacementG82)
        {
            if (model == null)
                Debug.LogWarning("G82 original light surfaces unavailable: selected model missing; retaining original optics.");
            else if (!NeonG82OriginalLightGuides.TryCreate(transform, model, out g82OriginalLights, out string guideError))
                Debug.LogWarning("G82 original light surfaces unavailable: " + guideError + "; retaining original optics.");
            else if (!string.IsNullOrEmpty(g82OriginalLights.InstallationNotice))
                Debug.LogWarning("G82 original light surfaces: " + g82OriginalLights.InstallationNotice);
        }
        Surface[] guides = null;
        if (id == "c63_coupe" && model != null && !TryBuildGuides(model, id, out guides))
            Debug.LogWarning(id + " light guides unavailable; using original front overlays on both sides.");
        Surface[] g82SignalGuides = null;
        if (id == "bmw_m4_g82" && !replacementG82 && model != null && !TryBuildGuides(model, id, out g82SignalGuides))
            Debug.LogWarning(id + " indicator guides unavailable; using original front overlays on both sides.");
        for (int i = 0; i < 2; i++)
        {
            float sign = i == 0 ? -1f : 1f;
            string side = i == 0 ? "Left " : "Right ";
            // Keep the former geometry as a safe fallback if the original
            // optional source meshes are unavailable in a different import.
            if (surfaces[8, i].triangles.Count > 0) surfaces[3, i] = surfaces[8, i];
            if (surfaces[9, i].triangles.Count > 0) surfaces[2, i] = surfaces[9, i];
            if (surfaces[10, i].triangles.Count > 0) surfaces[4, i] = surfaces[10, i];
            if (id == "c63_coupe" && guides != null && guides[i].triangles.Count > 0)
                // The indicator follows the actual swept LED guide, just in
                // front of its white overlay rather than covering the lens.
                surfaces[3, i] = guides[i].ForwardOffset(.008f);
            if (id == "bmw_m4_g82" && g82SignalGuides != null && g82SignalGuides[i].triangles.Count > 0)
                surfaces[3, i] = g82SignalGuides[i].ForwardOffset(.008f);
            if (id == "bmw_m4_f82" && surfaces[0, i].triangles.Count == 0 && surfaces[6, i].triangles.Count > 0)
                surfaces[0, i] = surfaces[6, i];
            heads[i] = Lens(side + "headlamp", guides != null ? guides[i] : surfaces[0, i], darkWhite);
            dippedProjectors[i] = Lens(side + "low beam projector", surfaces[6, i], white);
            highProjectors[i] = Lens(side + "high beam projector", surfaces[7, i], white);
            tails[i] = Lens(side + "tail", surfaces[1, i], darkRed);
            brakes[i] = Lens(side + "brake", (id == MercedesAmgGt63Visuals.Id || id == "bmw" || id == "bmw_m8_f92" || id == "porsche_911_turbo_s" || id == "porsche_911_gt2_rs" || id == "porsche_911_gt3_rs_992" || id == "nissan_skyline_rb26" || id == "nissan_gtr_r35_nismo" || id == "toyota_supra_a80" || id == "audi_r8_v10_gt") && surfaces[11, i].triangles.Count > 0 ? surfaces[11, i] : surfaces[1, i], darkRed);
            sharedTailBrake[i] = !((id == MercedesAmgGt63Visuals.Id || id == "bmw" || id == "bmw_m8_f92" || id == "porsche_911_turbo_s" || id == "porsche_911_gt2_rs" || id == "porsche_911_gt3_rs_992" || id == "nissan_skyline_rb26" || id == "nissan_gtr_r35_nismo" || id == "toyota_supra_a80" || id == "audi_r8_v10_gt") && surfaces[11, i].triangles.Count > 0);
            reverses[i] = Lens(side + "reverse", surfaces[2, i], darkWhite);
            frontIndicators[i] = Lens(side + "front indicator", surfaces[3, i], darkAmber);
            rearIndicators[i] = Lens(side + "rear indicator", surfaces[4, i], darkAmber);
            // Actual lamps may be absent or bundled into an inaccessible mesh;
            // log this rather than placing a free-floating substitute.
            for (int kind = 0; kind < 5; kind++)
                if (surfaces[kind, i].triangles.Count == 0 && id != "bugatti_chiron" && !(e92GtsVisual && (kind == 0 || kind == 1)))
                    Debug.LogWarning("Vehicle lamp surface missing: " + id + " " + side + "kind=" + kind);
            GameObject spot = new GameObject(side + "headlight beam");
            spot.transform.SetParent(rig, false);
            Vector3 beamAnchor;
            // Prefer the actual projector or the custom lens guide when one
            // exists: these are closer to the visible optical center than the
            // bounds of an entire DRL strip (especially on the C63).
            if (surfaces[6, i].TryGetFrontAnchor(out beamAnchor) ||
                surfaces[5, i].TryGetFrontAnchor(out beamAnchor) ||
                (guides != null && guides[i].TryGetFrontAnchor(out beamAnchor)) ||
                surfaces[0, i].TryGetFrontAnchor(out beamAnchor) ||
                TrySourceBeamAnchor(model, i, out beamAnchor))
                spot.transform.localPosition = beamAnchor;
            else
            {
                // Keep the existing fallback for models with no usable lamp
                // geometry. A warning above identifies those for inspection.
                spot.transform.localPosition = id == "bugatti_chiron" ? new Vector3(sign * .77f, -.10f, 1.88f) : new Vector3(sign * .58f, -.08f, 2.15f);
            }
            beams[i] = spot.AddComponent<Light>();
            if (damageController)
            {
                beamDamage[i] = spot.AddComponent<BreakableLightOrGlass>();
                beamDamage[i].Configure(beams[i]);
            }
            beams[i].type = LightType.Spot;
            beams[i].color = new Color(.98f, .99f, 1f);
            beams[i].shadows = LightShadows.None;
            // Dazzle sits at the beam origin (projector); the signature glow
            // follows the model's own lit guide and projector faces.
            var dazzle = NeonLampGlare.Register(rig, spot.transform.localPosition + Vector3.forward * .02f, Vector3.forward,
                BeamColour, .34f);
            dazzle.ConeFull = .97f;
            headGlare[i] = dazzle;
            Color tailColour = new Color(1f, .035f, .02f);
            frontShape[i] = ShapeGlow(new[] { guides != null ? guides[i] : surfaces[0, i], surfaces[6, i] }, 1f, BeamColour, -.15f, .45f);
            if (frontShape[i].Count == 0) frontShape[i] = PointGlow(spot.transform.localPosition, 1f, BeamColour, -.15f, .45f);
            // Dazzle on the lit optic nearest the beam origin, never on bumper
            // or body below a lamp whose projector sits low (R8).
            else if (OpticCentre(surfaces[6, i], out Vector3 projector)) dazzle.local = projector + Vector3.forward * .02f;
            else if (frontShape[i].TryNearest(spot.transform.localPosition, out Vector3 litOptic)) dazzle.local = litOptic + Vector3.forward * .02f;
            highShape[i] = ShapeGlow(new[] { surfaces[7, i] }, 1f, BeamColour, -.15f, .45f);
            // F92 tail and brake share the L-shaped guides (brake section).
            Surface tailSurface = id == "bmw_m8_f92" && surfaces[11, i].triangles.Count > 0 ? surfaces[11, i] :
                surfaces[1, i].triangles.Count > 0 ? surfaces[1, i] : surfaces[11, i];
            Surface brakeSurface = sharedTailBrake[i] || surfaces[11, i].triangles.Count == 0 ? tailSurface : surfaces[11, i];
            tailShape[i] = ShapeGlow(new[] { tailSurface }, -1f, tailColour, -.35f, .35f);
            if (tailShape[i].Count == 0)
            {
                if (TrySourceRearAnchor(model, i, false, out Vector3 sourceRear)) tailShape[i] = PointGlow(sourceRear, -1f, tailColour, -.35f, .35f);
            }
            brakeShape[i] = brakeSurface == tailSurface ? tailShape[i] : ShapeGlow(new[] { brakeSurface }, -1f, tailColour, -.35f, .35f);
        }
        ConfigureExtraOptics(model, surfaces);
        if (damageController) damageController.RefreshModules();
    }

    // Glow points over the lens faces that look along the car axis, in rig
    // space. Faces turned sideways (wrap-around corners) are left out.
    private NeonLampGlare.Group ShapeGlow(Surface[] parts, float direction, Color colour, float coneStart, float coneFull)
    {
        var centres = new List<Vector3>(); var areas = new List<float>(); var faceList = new List<Vector3>();
        foreach (Surface surface in parts)
            for (int t = 0; t + 2 < surface.triangles.Count; t += 3)
            {
                Vector3 a = surface.vertices[surface.triangles[t]], b = surface.vertices[surface.triangles[t + 1]], c = surface.vertices[surface.triangles[t + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                float area = n.magnitude * .5f;
                if (area < 1e-8f || Mathf.Abs(n.z) / (2f * area) < .3f) continue;
                NeonLampGlare.AddTriangleSamples(centres, areas, a, b, c, area);
                faceList.Add(a); faceList.Add(b); faceList.Add(c);
            }
        var group = NeonLampGlare.RegisterShape(rig, centres, areas, new Vector3(0f, 0f, direction), colour, GuideSpacing, GuidePoints, coneStart, coneFull);
        group.SetEmitter(rig, faceList, new Vector3(0f, 0f, direction));
        return group;
    }
    // The glow follows exactly what emits light in each state: every
    // renderer of the car (rig overlays and original model lamps alike) whose
    // material is lit is read once the lamps have been on for a few frames.
    // Housings, chrome bowls and clear glass are never lit and stay dark.
    // Results are cached per model, so each lamp state is read once a session.
    private const int ScanFront = 0, ScanTail = 1, ScanBrake = 2, ScanParking = 3;
    private readonly bool[] scanPending = new bool[4];
    private readonly int[] litFrames = new int[4];
    private bool brakeScanned;
    private sealed class LitFaces
    {
        public readonly List<Vector3>[] centres = { new List<Vector3>(), new List<Vector3>() };
        public readonly List<float>[] areas = { new List<float>(), new List<float>() };
        public readonly List<int>[] owners = { new List<int>(), new List<int>() };
        public readonly List<Vector3>[] tris = { new List<Vector3>(), new List<Vector3>() };
        // Centre of the brightest emitter per side (the projector lens).
        public readonly Vector3[] hottest = new Vector3[2]; public readonly bool[] hasHottest = new bool[2];
    }
    private static readonly Dictionary<string, LitFaces> litFaceCache = new Dictionary<string, LitFaces>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetLitFaceCache() { litFaceCache.Clear(); }
    private void ScanLitLampsWhenReady()
    {
        for (int kind = 0; kind < 4; kind++)
        {
            if (!scanPending[kind]) continue;
            // The E92's original rear lamp lights its whole glass through an
            // emission map; its prepared L-guide faces are the true emitters.
            if ((kind == ScanTail || kind == ScanBrake) && modelId == "bmw") { scanPending[kind] = false; continue; }
            bool lit = kind == ScanFront ? FrontLightsOn && !HighBeamOn : kind == ScanTail ? PositionLightsOn && !BrakeLightsOn :
                kind == ScanBrake ? BrakeLightsOn : ParkingLightsOn && !BrakeLightsOn;
            // Count lit frames cumulatively; read only while the state is lit.
            if (lit) litFrames[kind]++;
            bool cached = litFaceCache.ContainsKey(modelId + "/" + kind);
            if (!cached && (!lit || litFrames[kind] <= 3)) continue;
            scanPending[kind] = false;
            ApplyLitFaces(kind, cached ? litFaceCache[modelId + "/" + kind] : ScanLitFaces(kind));
        }
    }
    private static Color MaterialEmission(Material material)
    {
        if (material == null) return Color.black;
        if (material.HasProperty("_EmissionColor") && material.IsKeywordEnabled("_EMISSION")) return material.GetColor("_EmissionColor");
        if (material.HasProperty("emissiveFactor")) return material.GetColor("emissiveFactor");
        return Color.black;
    }
    private LitFaces ScanLitFaces(int kind)
    {
        bool rear = kind == ScanTail || kind == ScanBrake;
        var centres = new List<Vector3>(); var areas = new List<float>(); var peaks = new List<float>();
        var faceList = new List<Vector3>(); var owner = new List<int>();
        foreach (var renderer in GetComponentsInChildren<MeshRenderer>())
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            var filter = renderer.GetComponent<MeshFilter>(); var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) continue;
            Material[] materials = renderer.sharedMaterials; Vector3[] vertices = null;
            Matrix4x4 matrix = rig.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            for (int sub = 0; sub < materials.Length && sub < mesh.subMeshCount; sub++)
            {
                Color e = MaterialEmission(materials[sub]);
                float peak = Mathf.Max(e.r, Mathf.Max(e.g, e.b));
                if (peak < .08f) continue;
                // Front: white emitters only (amber side markers stay out).
                // Rear: in tail/brake state only the red lamps emit; some
                // original lamps use a white factor over a red emission map.
                bool white = e.g > .55f * e.r && e.b > .55f * e.r;
                if (!rear && !white) continue;
                if (vertices == null) vertices = mesh.vertices;
                int[] tris = mesh.GetTriangles(sub);
                for (int k = 0; k + 2 < tris.Length; k += 3)
                {
                    Vector3 a = matrix.MultiplyPoint3x4(vertices[tris[k]]), b = matrix.MultiplyPoint3x4(vertices[tris[k + 1]]), c = matrix.MultiplyPoint3x4(vertices[tris[k + 2]]);
                    Vector3 n = Vector3.Cross(b - a, c - a); float area = n.magnitude * .5f;
                    if (area < 1e-8f || Mathf.Abs(n.z) / (2f * area) < .3f) continue;
                    Vector3 centre = (a + b + c) / 3f;
                    if (rear ? centre.z > 0f : centre.z < 0f) continue;
                    int added = NeonLampGlare.AddTriangleSamples(centres, areas, a, b, c, area);
                    int face = faceList.Count / 3; faceList.Add(a); faceList.Add(b); faceList.Add(c);
                    for (int q = 0; q < added; q++) { peaks.Add(peak); owner.Add(face); }
                }
            }
        }
        var result = new LitFaces();
        if (centres.Count > 0)
        {
            // Lamps sit at the car's ends: drop emitters (displays) farther in,
            // and the centre (badges, third brake light, plate lamp).
            float extreme = rear ? float.MaxValue : float.MinValue;
            foreach (Vector3 p in centres) extreme = rear ? Mathf.Min(extreme, p.z) : Mathf.Max(extreme, p.z);
            // Faintly self-lit housing parts are not light sources. Keep real
            // emitters even beside a much brighter projector (E92 rings).
            var brightest = new float[2];
            for (int i = 0; i < centres.Count; i++)
                if (Mathf.Abs(centres[i].z - extreme) <= .9f && Mathf.Abs(centres[i].x) >= .25f)
                    brightest[centres[i].x < 0f ? 0 : 1] = Mathf.Max(brightest[centres[i].x < 0f ? 0 : 1], peaks[i]);
            var hotSum = new Vector3[2]; var hotArea = new float[2];
            for (int i = 0; i < centres.Count; i++)
            {
                if (Mathf.Abs(centres[i].z - extreme) > .9f || Mathf.Abs(centres[i].x) < .25f) continue;
                int hs = centres[i].x < 0f ? 0 : 1;
                if (peaks[i] >= .8f * brightest[hs]) { hotSum[hs] += centres[i] * areas[i]; hotArea[hs] += areas[i]; }
                if (peaks[i] < Mathf.Min(.3f, .25f * brightest[centres[i].x < 0f ? 0 : 1])) continue;
                int s = centres[i].x < 0f ? 0 : 1; result.centres[s].Add(centres[i]); result.areas[s].Add(areas[i]); result.owners[s].Add(owner[i]);
            }
            for (int hs = 0; hs < 2; hs++)
                if (hotArea[hs] > 0f)
                {
                    result.hottest[hs] = hotSum[hs] / hotArea[hs]; result.hasHottest[hs] = true;
                    // onto the outermost lit face at that spot
                    foreach (Vector3 q in result.centres[hs])
                        if (new Vector2(q.x - result.hottest[hs].x, q.y - result.hottest[hs].y).sqrMagnitude < .0016f)
                            result.hottest[hs].z = rear ? Mathf.Min(result.hottest[hs].z, q.z) : Mathf.Max(result.hottest[hs].z, q.z);
                }
            // Rear: keep the height band with most lit area (the lamp), not a
            // lit bumper reflector strip below it.
            for (int s = 0; rear && s < 2; s++)
            {
                if (result.centres[s].Count == 0) continue;
                var bins = new Dictionary<int, float>();
                for (int i = 0; i < result.centres[s].Count; i++) { int bin = Mathf.FloorToInt(result.centres[s][i].y / .1f); bins.TryGetValue(bin, out float sum); bins[bin] = sum + result.areas[s][i]; }
                int bestBin = 0; float bestArea = -1f;
                foreach (var pair in bins) if (pair.Value > bestArea) { bestArea = pair.Value; bestBin = pair.Key; }
                float centreY = (bestBin + .5f) * .1f;
                for (int i = result.centres[s].Count - 1; i >= 0; i--)
                    if (Mathf.Abs(result.centres[s][i].y - centreY) > .17f) { result.centres[s].RemoveAt(i); result.areas[s].RemoveAt(i); result.owners[s].RemoveAt(i); }
            }
            for (int s = 0; s < 2; s++)
                foreach (int face in new HashSet<int>(result.owners[s]))
                { result.tris[s].Add(faceList[face * 3]); result.tris[s].Add(faceList[face * 3 + 1]); result.tris[s].Add(faceList[face * 3 + 2]); }
        }
        litFaceCache[modelId + "/" + kind] = result;
        Debug.Log("Lamp glare scan " + modelId + " kind=" + kind + " " + result.centres[0].Count + "/" + result.centres[1].Count + " lit faces");
        return result;
    }
    private void ApplyLitFaces(int kind, LitFaces faces)
    {
        Color tailColour = new Color(1f, .035f, .02f);
        for (int i = 0; i < 2; i++)
        {
            if (faces.centres[i].Count == 0) continue;
            if (kind == ScanParking)
            {
                NeonLampGlare.Unregister(parkShape[i]);
                parkShape[i] = NeonLampGlare.RegisterShape(rig, faces.centres[i], faces.areas[i], Vector3.forward, BeamColour, GuideSpacing, GuidePoints, -.25f, .4f);
                parkShape[i].SetEmitter(rig, faces.tris[i], Vector3.forward);
            }
            else if (kind == ScanFront)
            {
                NeonLampGlare.Unregister(frontShape[i]);
                frontShape[i] = NeonLampGlare.RegisterShape(rig, faces.centres[i], faces.areas[i], Vector3.forward, BeamColour, GuideSpacing, GuidePoints, -.15f, .45f);
                frontShape[i].SetEmitter(rig, faces.tris[i], Vector3.forward);
                // The dazzle core belongs on the brightest emitter: the lens.
                // Only within the headlamp itself, never a bumper light bar.
                if (faces.hasHottest[i] && headGlare[i] != null && (beams[i] == null ||
                    Vector3.Distance(faces.hottest[i], beams[i].transform.localPosition) < .25f))
                    headGlare[i].local = faces.hottest[i] + Vector3.forward * .02f;
            }
            else if (kind == ScanTail)
            {
                if (tailShape[i] != brakeShape[i]) NeonLampGlare.Unregister(tailShape[i]);
                tailShape[i] = NeonLampGlare.RegisterShape(rig, faces.centres[i], faces.areas[i], Vector3.back, tailColour, GuideSpacing, GuidePoints, -.35f, .35f);
                tailShape[i].SetEmitter(rig, faces.tris[i], Vector3.back);
            }
            else
            {
                if (brakeShape[i] != tailShape[i]) NeonLampGlare.Unregister(brakeShape[i]);
                brakeShape[i] = NeonLampGlare.RegisterShape(rig, faces.centres[i], faces.areas[i], Vector3.back, tailColour, GuideSpacing, GuidePoints, -.35f, .35f);
                brakeShape[i].SetEmitter(rig, faces.tris[i], Vector3.back);
                brakeScanned = true;
            }
        }
    }
    // Light guides glow continuously: soft blobs every 3 cm overlap into one
    // even bloom along rings, bands and Y shapes.
    private const float GuideSpacing = .02f;
    private const int GuidePoints = 160;
    // Area-weighted centre of a lamp part's axial faces, moved onto its
    // outermost lens face (the low-beam projector for the dazzle).
    private static bool OpticCentre(Surface surface, out Vector3 centre)
    {
        centre = default; Vector3 sum = Vector3.zero; float total = 0f; float front = float.MinValue;
        for (int t = 0; t + 2 < surface.triangles.Count; t += 3)
        {
            Vector3 a = surface.vertices[surface.triangles[t]], b = surface.vertices[surface.triangles[t + 1]], c = surface.vertices[surface.triangles[t + 2]];
            Vector3 n = Vector3.Cross(b - a, c - a); float area = n.magnitude * .5f;
            if (area < 1e-8f || Mathf.Abs(n.z) / (2f * area) < .3f) continue;
            sum += (a + b + c) / 3f * area; total += area;
        }
        if (total <= 0f) return false;
        centre = sum / total;
        foreach (Vector3 v in surface.vertices)
            if (new Vector2(v.x - centre.x, v.y - centre.y).sqrMagnitude < .0036f) front = Mathf.Max(front, v.z);
        if (front > float.MinValue) centre.z = front;
        return true;
    }
    private NeonLampGlare.Group PointGlow(Vector3 point, float direction, Color colour, float coneStart, float coneFull) =>
        NeonLampGlare.RegisterShape(rig, new[] { point }, new[] { .004f }, new Vector3(0f, 0f, direction), colour, .085f, 1, coneStart, coneFull);

    // The four models use different naming conventions. Only named lighting
    // meshes/materials are eligible; a spatial guard excludes windows and body.
    private static bool LampSource(MeshFilter filter, Material material, string id, out bool front, out bool rear)
    {
        front = rear = false;
        if (material == null) return false;
        string meshName = filter.name.ToLowerInvariant();
        string materialName = material.name.ToLowerInvariant();
        // On a multi-material mesh the node name may include the name of one
        // particular material. Do not use it to qualify all its submeshes.
        string label = materialName;
        if (filter.sharedMesh.subMeshCount == 1) label = meshName + " " + materialName;
        switch (id)
        {
            case "bmw":
                if (meshName.Contains("car_bmw_m3e92gts_2012_mesh"))
                {
                    front = (meshName.Contains("m_lightcluster_high_") && materialName.Contains("ligth")) ||
                        (meshName.Contains("m_glass_window_high_") && materialName.Contains("glass_light")) ||
                        (meshName.Contains("m_lightrefracted_high_") && materialName.Contains("light_r"));
                    rear = (meshName.Contains("m_lightrefracted_high_") && materialName.Contains("light_r")) ||
                        (meshName.Contains("m_lightcluster_high_") && materialName.Contains("ligth"));
                }
                else
                {
                    front = meshName.Contains("headlight") && (materialName.Contains("runninglight") || materialName.Contains("e92_lights") ||
                        materialName.Contains("e92_highbeam") || materialName.Contains("e92_signal_r") ||
                        (meshName.Contains("headlightglass") && materialName.Contains("e92_glass")));
                    rear = (meshName.Contains("taillight") || meshName.Contains("trunklight")) && materialName.Contains("signal_r_alt");
                }
                break;
            case "bmw_m4_f82":
                front = label.Contains("front drl") || label.Contains("headlight glass") ||
                    (meshName == "mesh.303" && materialName.Contains("orange glass"));
                rear = label.Contains("tail lights") || label.Contains("tail glass");
                break;
            case "bmw_m4_g82":
                front = label.Contains("csr2_light") || label.Contains("glassclear");
                rear = label.Contains("csr2_light") || label.Contains("glassred");
                break;
            case "c63_coupe":
                // The same materials also occur in the cabin and doors.
                front = meshName.Contains("frontkit") && (label.Contains("c63mat_lights1") || label.Contains("light_glass"));
                rear = meshName.Contains("rearkit") && (label.Contains("c63mat_lights1") || label.Contains("light_glass"));
                break;
            case "ferrari_laferrari":
                front = materialName == "front_headlights.001";
                rear = materialName == "tail_lights" || materialName == "run_lights" || materialName == "break_lights.001";
                break;
            case "lamborghini_svj":
                // The mod contains separate front optics, rear lamps and rear
                // indicators. Check exact mesh names, never the whole body.
                front = meshName == "lights_f" && materialName.Contains("ext_lightsfront");
                rear = (meshName == "brakelight" || meshName == "blinkers" || meshName == "blinkersbb" || meshName == "light_rearside") && materialName.Contains("lights");
                break;
            case "porsche_911_turbo_s":
                // Use the actual imported light-guide and lens materials;
                // the similarly named dashboard material is not a lamp.
                front = materialName.Contains("front drl") ||
                    (meshName == "mesh.228" && materialName.Contains("headlight glass"));
                rear = materialName.Contains("tail lights") || materialName.Contains("tail glass");
                break;
            case "nissan_skyline_rb26":
                // The R34 export merges all glass, including four original
                // circular tail lamps, into this one surface.
                front = meshName == "object_16" || meshName == "object_17" || (meshName == "main_tranparent_0" && materialName.Contains("tranparent"));
                rear = meshName == "object_7" || meshName == "object_13" || meshName == "object_14" || meshName == "object_19" || meshName == "object_20" || meshName == "object_21" || (meshName == "main_tranparent_0" && materialName.Contains("tranparent"));
                break;
            case "nissan_gtr_r35_nismo":
                front = meshName == "headlights_glass_0" || meshName == "ledstript_light_0" || meshName == "ledstript.001_light_0";
                rear = meshName == "taillights.001_red light_0" || meshName == "taillights.002_light_0" || meshName == "taillights.003_light.001_0";
                break;
            case "toyota_supra_a80":
                front = meshName == "object_117" || meshName == "object_179" || meshName == "object_142" || meshName == "object_58";
                rear = meshName == "object_145" || meshName == "object_131" || meshName == "object_139" || meshName == "object_222";
                break;
            case "audi_r8_v10_gt":
                front = rear = materialName.Contains("2023lighta_material");
                break;
            case "bmw_m8_f92":
                front = materialName.Contains("2020lighta_material") || materialName.StartsWith("head light led tube");
                rear = materialName.Contains("2020lighta_material") || materialName.StartsWith("tailight led tube");
                break;
            case "porsche_911_gt2_rs":
                front = materialName == "lights";
                rear = materialName == "lights" || materialName == "red_glass";
                break;
            case MercedesAmgGt63Visuals.Id:
                // Named lamp meshes of the prepared GLB (Tools/AmgGt63S20261115).
                front = meshName == "amg_lamp_headdrl" || meshName == "amg_lamp_headprojector";
                rear = meshName == "amg_lamp_tailguide" || meshName == "amg_lamp_tailchamber" || meshName == "amg_lamp_tailsignal";
                break;
            case "porsche_911_gt3_rs_992":
                // Restrict light generation to the optical meshes in this GLB.
                front = (meshName.Contains("headlight_") &&
                    (materialName.Contains("led_lights") || materialName.Contains("headlight_1") || materialName.Contains("headlight_high"))) || meshName.Contains("signal_l_bumper");
                rear = materialName.Contains("taillight_running") || materialName.Contains("brakelight_1");
                break;
        }
        return front || rear;
    }

    private void ExtractLampSurfaces(Transform model, string id, Surface[,] surfaces, Surface centerBrakeSurface)
    {
        // These heights refer to the actual lamp areas of the normalized car
        // meshes. They bound segments only; all generated triangles still come
        // from the named source lamp geometry.
        // VillaVehicleSelection lowers the C63 body only after wheel pivots
        // have been detached; follow that same condition for lamp windows.
        float visualYOffset = id == "c63_coupe" && model.Find("C63 steering pivot 1") != null && model.childCount > 0 ? -.06f : 0f;
        float rearY = (id == "bmw" ? .10f : id == "c63_coupe" ? .16f : id == "bmw_m4_f82" ? .01f : .21f) + visualYOffset;
        float reverseY = id == "bmw_m4_f82" ? rearY - .035f : id == "bmw_m4_g82" ? rearY - .055f : rearY;
        float frontY = (id == "bmw" ? -.08f : id == "c63_coupe" ? -.02f : id == "bmw_m4_f82" ? -.16f : id == "ferrari_laferrari" ? -.13f : -.06f) + visualYOffset;
        foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>())
        {
            Renderer renderer = filter.GetComponent<Renderer>();
            if (renderer == null || !renderer.enabled || !filter.gameObject.activeInHierarchy) continue;
            Mesh mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue;
            Material[] materials = renderer.sharedMaterials;
            Vector3[] localVertices = mesh.vertices;
            Vector3[] opticalNormals = e92GtsVisual || id == "porsche_911_gt2_rs" ? mesh.normals : null;
            Vector2[] localUv = id == "bmw" || id == "porsche_911_gt2_rs" || id == "porsche_911_gt3_rs_992" || id == "nissan_skyline_rb26" ? mesh.uv : null;
            Matrix4x4 toCar = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int submesh = 0; submesh < mesh.subMeshCount && submesh < materials.Length; submesh++)
            {
                if (!LampSource(filter, materials[submesh], id, out bool front, out bool rear)) continue;
                if (mesh.GetTopology(submesh) != MeshTopology.Triangles) continue;
                int[] indices = mesh.GetTriangles(submesh);
                for (int t = 0; t + 2 < indices.Length; t += 3)
                {
                Vector3 a = toCar.MultiplyPoint3x4(localVertices[indices[t]]);
                Vector3 b = toCar.MultiplyPoint3x4(localVertices[indices[t + 1]]);
                Vector3 c = toCar.MultiplyPoint3x4(localVertices[indices[t + 2]]);
                Vector3 center = (a + b + c) / 3f;
                float x = Mathf.Abs(center.x);
                if (id == "nissan_skyline_rb26" && rear && filter.name == "Object_7")
                {
                    Vector3 v=Vector3.Cross(b-a,c-a); float sq=v.sqrMagnitude;
                    if(sq>1e-18f) centerBrakeSurface.Add(a,b,c,v/Mathf.Sqrt(sq),-.003f);
                    continue;
                }
                if (id == "toyota_supra_a80" && rear && filter.name == "Object_222")
                {
                    Vector3 middleCross=Vector3.Cross(b-a,c-a);float area=middleCross.sqrMagnitude;
                    if(area>1e-18f){Vector3 middleNormal=middleCross/Mathf.Sqrt(area);if(Mathf.Abs(middleNormal.z)>=.20f)centerBrakeSurface.Add(a,b,c,middleNormal,-.003f);}
                    continue;
                }
                // The GT2 has a separate narrow center brake light above the
                // engine cover. It is outside the paired tail-light x range.
                if (id == "porsche_911_gt2_rs" && rear && materials[submesh].name.ToLowerInvariant() == "lights" &&
                    x < .158f && center.y >= .271f && center.y <= .291f && center.z >= -1.780f && center.z <= -1.760f)
                {
                    Vector3 middleCross=Vector3.Cross(b-a,c-a);float area=middleCross.sqrMagnitude;
                    if(area>1e-18f)
                    {
                        Vector3 middleNormal=middleCross/Mathf.Sqrt(area);
                        if(Mathf.Abs(middleNormal.z)>=.20f)centerBrakeSurface.Add(a,b,c,middleNormal,-.015f);
                    }
                    continue;
                }
                // The R34 model includes a narrow center stop lamp on the
                // trunk, separately from its round combination lamps.
                if (id == "nissan_skyline_rb26" && rear && x < .074f && center.y > .236f && center.y < .264f && center.z > -2.205f && center.z < -2.178f)
                {
                    Vector3 middleCross = Vector3.Cross(b-a,c-a); float area = middleCross.sqrMagnitude;
                    if (area > 1e-18f)
                    {
                        Vector3 middleNormal = middleCross / Mathf.Sqrt(area);
                        if (Mathf.Abs(middleNormal.z) >= .20f) centerBrakeSurface.Add(a,b,c,middleNormal,-.003f);
                    }
                    continue;
                }
                // The F82 has separate tail-light meshes extending inward on
                // the trunk. Keep those source triangles rather than applying
                // the generic outer-lamp cutoff to the entire rear assembly.
                float minX = id == MercedesAmgGt63Visuals.Id && rear ? .30f : (id == "porsche_911_turbo_s" || id == "porsche_911_gt3_rs_992") && rear ? .01f : id == "bmw_m4_f82" && rear && center.z < -1.55f ? .12f : id == "toyota_supra_a80" && rear ? .15f : id == "nissan_skyline_rb26" && rear ? .18f : (id == "audi_r8_v10_gt") && rear ? .28f : .34f;
                if (x < minX || x > 1.02f || center.y < (id == "porsche_911_turbo_s" ? -.48f : -.38f) || center.y > .48f) continue;
                int side = center.x < 0f ? 0 : 1;
                Vector3 cross = Vector3.Cross(b - a, c - a);
                // The Porsche's imported light guides are finely tessellated;
                // Unity's Vector3.normalized treats their tiny triangle areas
                // as zero even when the triangles are valid.
                float areaSquared = cross.sqrMagnitude;
                Vector3 normal = (id == "porsche_911_turbo_s" || id == "porsche_911_gt2_rs" || id == "porsche_911_gt3_rs_992" || id == "nissan_gtr_r35_nismo" || id == "toyota_supra_a80" || id == "audi_r8_v10_gt" || e92GtsVisual) && areaSquared > 1e-18f
                    ? cross / Mathf.Sqrt(areaSquared) : cross.normalized;
                if (normal.sqrMagnitude < .5f) continue;
                // Reject horizontal interior surfaces; both front and rear
                // retain the outward-facing lens polygons regardless of winding.
                if (Mathf.Abs(normal.z) < (id == MercedesAmgGt63Visuals.Id && rear ? .0f : .20f)) continue;
                float sideSign = side == 0 ? -1f : 1f;
                void OriginalRound(Surface surface,float x0,float x1,float y0,float y1,float depth,bool clearIndicator=false)
                {
                    if(localUv!=null&&localUv.Length==localVertices.Length)
                        surface.AddClippedTextured(a,b,c,normal,depth,sideSign,x0,x1,y0,y1,localUv[indices[t]],localUv[indices[t+1]],localUv[indices[t+2]],clearIndicator);
                    else surface.AddClipped(a,b,c,normal,depth,sideSign,x0,x1,y0,y1);
                }
                if (front && center.z > 1.55f && center.z < 2.5f)
                {
                    if (id == "bmw" && e92GtsVisual)
                    {
                        string sourceName = filter.name.ToLowerInvariant();
                        string materialName = materials[submesh].name.ToLowerInvariant();
                        if (localUv != null && localUv.Length == localVertices.Length && opticalNormals != null && opticalNormals.Length == localVertices.Length)
                        {
                            int ia=indices[t],ib=indices[t+1],ic=indices[t+2];
                            Vector2 tex=(localUv[ia]+localUv[ib]+localUv[ic])/3f;
                            Vector3 na=toCar.MultiplyVector(opticalNormals[ia]).normalized, nb=toCar.MultiplyVector(opticalNormals[ib]).normalized, nc=toCar.MultiplyVector(opticalNormals[ic]).normalized;
                            if (sourceName.Contains("m_lightcluster_high_") && materialName.Contains("ligth"))
                            {
                                // UV strips isolate the two real corona mouldings.
                                // E92GtsVisuals lowers the assembled body by 9 cm.
                                bool outer=x>.562f&&x<.681f&&center.y>-.239f&&center.y<-.115f&&center.z>1.895f&&center.z<1.925f&&tex.y>.025f&&tex.y<.031f;
                                bool inner=x>.451f&&x<.551f&&center.y>-.240f&&center.y<-.133f&&center.z>1.96f&&center.z<1.985f&&tex.y>.007f&&tex.y<.018f;
                                if(outer||inner)surfaces[0,side].AddOptical(a,b,c,na,nb,nc,.0008f,localUv[ia],localUv[ib],localUv[ic]);
                                // Original convex outer lens face, behind the
                                // clear cover, rather than a dot on that cover.
                                if(x>.585f&&x<.658f&&center.y>-.217f&&center.y<-.137f&&center.z>1.910f&&tex.x>.86f&&tex.y>.60f&&tex.y<.71f)
                                    surfaces[6,side].AddOptical(a,b,c,na,nb,nc,.001f,localUv[ia],localUv[ib],localUv[ic]);
                            }
                            if(sourceName.Contains("m_lightrefracted_high_")&&materialName.Contains("light_r")&&x>.47f&&x<.531f&&center.y>-.218f&&center.y<-.155f&&center.z>1.958f&&center.z<1.975f)
                                surfaces[7,side].AddOptical(a,b,c,na,nb,nc,.001f,localUv[ia],localUv[ib],localUv[ic]);
                        }
                        if (sourceName.Contains("m_lightrefracted_high_") && materialName.Contains("light_r"))
                            surfaces[8, side].AddClipped(a, b, c, normal, .025f, sideSign, .68f, .79f, -.23f, -.115f);
                    }
                    else if (id == "bmw")
                    {
                        // Use only the actual E92 running-light submesh, not
                        // the surrounding headlamp housing. Keep its source
                        // shape; the shared height strip would cut it apart.
                        string sourceName = filter.name.ToLowerInvariant();
                        string materialName = materials[submesh].name.ToLowerInvariant();
                        // The indicator cover shares the running-light material;
                        // it is not part of either circular angel eye.
                        if (materialName.Contains("runninglight") && !sourceName.Contains("signalglass"))
                            surfaces[0, side].Add(a, b, c, normal, .012f);
                        if (sourceName.Contains("headlightglass") && materialName.Contains("e92_glass"))
                        {
                            // Round projector faces sit within the original
                            // rings and follow the model's curved outer cover.
                            surfaces[6, side].AddClippedEllipse(a, b, c, normal, .010f, sideSign, .62f, -.13f, .025f, .025f);
                            surfaces[7, side].AddClippedEllipse(a, b, c, normal, .011f, sideSign, .51f, -.13f, .025f, .025f);
                        }
                        if (materialName.Contains("e92_signal_r") && !sourceName.Contains("lod"))
                            surfaces[8, side].AddClipped(a, b, c, normal, .026f, sideSign, .55f, 1.02f, -.30f, .06f);
                        if (sourceName.Contains("headlightglass") && materialName.Contains("e92_glass"))
                            surfaces[8, side].AddClipped(a, b, c, normal, .030f, sideSign, .73f, .79f, -.16f, -.135f);
                    }
                    else if (id == "nissan_skyline_rb26")
                    {
                        if(filter.name=="Object_17")
                        {
                            surfaces[6,side].AddClippedEllipse(a,b,c,normal,.003f,sideSign,.60f,-.075f,.034f,.032f);
                            surfaces[7,side].AddClippedEllipse(a,b,c,normal,.003f,sideSign,.47f,-.075f,.034f,.032f);
                            surfaces[0,side].AddClipped(a,b,c,normal,.003f,sideSign,.66f,.71f,-.10f,-.05f);
                            continue;
                        }
                        if(filter.name=="Object_16") { surfaces[8,side].Add(a,b,c,normal,.003f);continue; }
                        // Source reflector faces, not a new ring or rectangle.
                        // The small outer parking lamp is part of the actual
                        // original headlight cluster, not a daytime LED ring.
                        if (center.z > 1.895f && center.z < 1.935f && x > .699f && x < .730f && center.y > -.090f && center.y < -.055f)
                            surfaces[0,side].Add(a,b,c,normal,.001f);
                        if (center.z > 1.975f && center.z < 2.02f)
                            surfaces[6,side].AddClippedEllipse(a,b,c,normal,.004f,sideSign,.602f,-.080f,.033f,.038f);
                        if (center.z > 2.075f && center.z < 2.11f)
                            surfaces[7,side].AddClippedEllipse(a,b,c,normal,.004f,sideSign,.471f,-.086f,.032f,.035f);
                        if (center.z > 2.00f && center.y < -.32f)
                            surfaces[8,side].AddClipped(a,b,c,normal,.004f,sideSign,.45f,.72f,-.43f,-.32f);
                    }
                    else if (id == "toyota_supra_a80")
                    {
                        if(filter.name=="Object_117" || filter.name=="Object_179") surfaces[6,side].Add(a,b,c,normal,.002f);
                        if(filter.name=="Object_142") surfaces[7,side].Add(a,b,c,normal,.002f);
                        if(filter.name=="Object_58") surfaces[8,side].Add(a,b,c,normal,.003f);
                    }
                    else if (id == MercedesAmgGt63Visuals.Id)
                    {
                        // LED torch guide (also the amber indicator); the
                        // outer projector is the dipped beam, the inner the main.
                        string amgLamp = filter.name.ToLowerInvariant();
                        if (amgLamp == "amg_lamp_headdrl")
                        {
                            surfaces[0, side].Add(a, b, c, normal, .004f);
                            surfaces[8, side].Add(a, b, c, normal, .006f);
                        }
                        if (amgLamp == "amg_lamp_headprojector")
                        {
                            if (x > .70f) surfaces[6, side].Add(a, b, c, normal, .003f);
                            else surfaces[7, side].Add(a, b, c, normal, .003f);
                        }
                    }
                    else if (id == "nissan_gtr_r35_nismo")
                    {
                        if (filter.name == "LedStript_Light_0" || filter.name == "LedStript.001_Light_0")
                        {
                            surfaces[0,side].Add(a,b,c,normal,.002f);
                            if (filter.name == "LedStript.001_Light_0") surfaces[8,side].Add(a,b,c,normal,.003f);
                        }
                        if (filter.name == "Headlights_Glass_0")
                        {
                            surfaces[6,side].AddClippedEllipse(a,b,c,normal,.003f,sideSign,.69f,.035f,.035f,.035f);
                            surfaces[7,side].AddClippedEllipse(a,b,c,normal,.003f,sideSign,.62f,.025f,.030f,.030f);
                        }
                    }
                    else if (id == "bmw_m4_f82")
                    {
                        // The F82 asset has a separate DRL submesh. Preserve
                        // its actual light guides, not the surrounding glass
                        // or a narrow horizontal strip through the assembly.
                        if (materials[submesh].name.ToLowerInvariant().Contains("front drl"))
                        {
                            surfaces[0, side].AddClipped(a, b, c, normal, .012f, sideSign, .34f, 1.02f, -.38f, .48f);
                        }
                        // The source already contains the F82 LED rings.
                        // Do not draw opaque round caps on the outer glass;
                        // they obscure the original reflector optics.
                        if (filter.name == "Mesh.303" && materials[submesh].name.ToLowerInvariant().Contains("orange glass"))
                            surfaces[8, side].AddClipped(a, b, c, normal, .025f, sideSign, .45f, 1.02f, -.42f, -.15f);
                        if (filter.name == "Mesh.113" && materials[submesh].name.ToLowerInvariant().Contains("headlight glass"))
                            // The slim outer eyebrow remains inside the lens;
                            // do not cover the whole outer corner in amber.
                            surfaces[8, side].AddClipped(a, b, c, normal, .030f, sideSign, .68f, .80f, -.112f, -.092f);
                    }
                    else if (id == "c63_coupe" && materials[submesh].name.ToLowerInvariant().Contains("light_glass"))
                    {
                        // Project onto the visible curved cover: the inner
                        // light mesh is behind the cover and disappears.
                        surfaces[6, side].AddClippedEllipse(a, b, c, normal, .006f, sideSign, .65f, -.117f, .026f, .022f);
                        surfaces[7, side].AddClippedEllipse(a, b, c, normal, .007f, sideSign, .72f, -.105f, .023f, .020f);
                    }
                    else if (id == "porsche_911_gt3_rs_992")
                    {
                        string material = materials[submesh].name.ToLowerInvariant();
                        bool bumperSignal = filter.name.ToLowerInvariant().Contains("signal_l_bumper");
                        if (bumperSignal) surfaces[3,side].Add(a,b,c,normal,.002f);
                        else if (material.Contains("led_lights"))
                        {
                            // Four small illuminated zones, clipped to the
                            // supplied lens polygons rather than a white disc.
                            surfaces[0,side].AddClippedEllipse(a,b,c,normal,.002f,sideSign,.65f,.11f,.022f,.023f);
                            surfaces[0,side].AddClippedEllipse(a,b,c,normal,.002f,sideSign,.75f,.11f,.022f,.023f);
                            surfaces[0,side].AddClippedEllipse(a,b,c,normal,.002f,sideSign,.65f,.01f,.022f,.023f);
                            surfaces[0,side].AddClippedEllipse(a,b,c,normal,.002f,sideSign,.75f,.01f,.022f,.023f);
                        }
                        if (!bumperSignal && material.Contains("headlight_1"))
                            surfaces[6,side].AddClippedEllipse(a,b,c,normal,.002f,sideSign,.70f,.06f,.032f,.027f);
                        if (material.Contains("headlight_high")) surfaces[7,side].Add(a,b,c,normal,.002f);
                    }
                    else if (id == "ferrari_laferrari")
                    {
                        surfaces[0,side].Add(a,b,c,normal,.002f);
                        surfaces[6,side].Add(a,b,c,normal,.003f);
                        surfaces[7,side].Add(a,b,c,normal,.004f);
                    }
                    else if (id == "audi_r8_v10_gt")
                    {
                        // Existing optical polygons only. Narrow strips follow the
                        // respective lamp, keeping the dark reflector visible.
                        surfaces[0,side].AddClipped(a,b,c,normal,.003f,sideSign,.40f,.85f,-.190f,-.168f);
                        surfaces[6,side].AddClipped(a,b,c,normal,.004f,sideSign,.53f,.73f,-.218f,-.194f);
                        surfaces[7,side].AddClipped(a,b,c,normal,.004f,sideSign,.43f,.53f,-.216f,-.194f);
                    }
                    else if (id == "bmw_m8_f92" || id == "porsche_911_gt2_rs")
                    {
                        // Use only the imported optics, clipped to their
                        // actual headlamp area; do not add free-floating rings.
                        bool m8Front = id == "bmw_m8_f92";
                        if (m8Front)
                            surfaces[0, side].AddClipped(a,b,c,normal,.012f,sideSign,.48f,.94f,-.15f,.10f);
                        else if(localUv!=null && localUv.Length==localVertices.Length && opticalNormals!=null && opticalNormals.Length==localVertices.Length &&
                            center.y>=-.250f && center.y<=-.214f && center.z>1.90f && x>=.485f && x<=.776f)
                        {
                            // Complete imported lower DRL: its sweep is not a
                            // horizontal rectangle. Keep the ribbed lens UVs.
                            int ia=indices[t],ib=indices[t+1],ic=indices[t+2];
                            surfaces[0,side].AddOptical(a,b,c,toCar.MultiplyVector(opticalNormals[ia]).normalized,toCar.MultiplyVector(opticalNormals[ib]).normalized,toCar.MultiplyVector(opticalNormals[ic]).normalized,
                                .001f,localUv[ia],localUv[ib],localUv[ic]);
                        }
                        if(m8Front)
                        {
                            if(filter.name=="Cube.058")
                            {
                                if(M8LowFace(M8OpticPoint(center)))surfaces[6,side].Add(a,b,c,normal,.003f);
                                if(M8HighFace(M8OpticPoint(center)))surfaces[7,side].Add(a,b,c,normal,.003f);
                            }
                            else
                            {
                                surfaces[6,side].AddClipped(a,b,c,normal,.014f,sideSign,.57f,.78f,-.13f,.07f);
                                surfaces[7,side].AddClipped(a,b,c,normal,.015f,sideSign,.48f,.60f,-.13f,.07f);
                            }
                        }
                        else if(localUv!=null && localUv.Length==localVertices.Length)
                        {
                            // This UV island and depth identify the original
                            // circular projector, not its enclosing lens.
                            Vector2 uvCenter=(localUv[indices[t]]+localUv[indices[t+1]]+localUv[indices[t+2]])/3f;
                            if(x>=.659f && x<=.730f && center.y>=-.026f && center.y<=.046f &&
                               center.z>=1.667f && center.z<=1.692f && uvCenter.x>=.714f && uvCenter.x<=.982f && uvCenter.y>=.330f && uvCenter.y<=.592f)
                            {
                                int ia=indices[t],ib=indices[t+1],ic=indices[t+2];
                                surfaces[6,side].AddOptical(a,b,c,toCar.MultiplyVector(opticalNormals[ia]).normalized,toCar.MultiplyVector(opticalNormals[ib]).normalized,toCar.MultiplyVector(opticalNormals[ic]).normalized,
                                    .001f,localUv[ia],localUv[ib],localUv[ic]);
                            }
                        }
                    }
                    else if (id == "porsche_911_turbo_s")
                    {
                        // The outer glass is not itself a luminous element.
                        // Keep the imported light-guide shapes instead of
                        // painting invented dots onto that cover.
                        if (filter.name != "Mesh.228")
                        {
                            surfaces[0, side].AddClipped(a, b, c, normal, .012f, sideSign, .34f, 1.02f, -.38f, .48f);
                            if (center.y > -.25f)
                                surfaces[5, side].AddClipped(a, b, c, normal, .012f, sideSign, .34f, 1.02f, -.25f, .48f);
                        }
                    }
                    else if (id == "lamborghini_svj")
                        surfaces[0, side].AddClipped(a, b, c, normal, .012f, sideSign, .30f, .90f, -.25f, .00f);
                    else
                        surfaces[0, side].AddClipped(a, b, c, normal, .012f, sideSign, .39f, .72f, frontY - .024f, frontY + .024f);
                    if (id == "audi_r8_v10_gt")
                    {
                        float y0=-.182f;
                        surfaces[3,side].AddClipped(a,b,c,normal,.005f,sideSign,.48f,.85f,y0-.011f,y0+.011f);
                    }
                    else if (id == "bmw_m8_f92")
                    {
                        // Keep the signal on an existing part of each lamp.
                        // The Blendkit guide lies lower than the former M8's.
                        if (materials[submesh].name.StartsWith("Head Light Led Tube",System.StringComparison.OrdinalIgnoreCase))
                        {
                            if(filter.name!="Cube.058"||(!M8LowFace(M8OpticPoint(center))&&!M8HighFace(M8OpticPoint(center))))
                            {float offset=filter.name=="Cube.058"?m8OpticalYOffset:0;surfaces[3,side].AddClipped(a,b,c,normal,.035f,sideSign,.66f,.86f,-.095f+offset,-.035f+offset);}
                        }
                        else
                        {
                            surfaces[3,side].AddGuideSegment(a,b,c,normal,.024f,sideSign,new Vector2(.48f,-.030f),new Vector2(.62f,-.018f),.016f);
                            surfaces[3,side].AddGuideSegment(a,b,c,normal,.024f,sideSign,new Vector2(.62f,-.018f),new Vector2(.72f,.005f),.016f);
                            surfaces[3,side].AddGuideSegment(a,b,c,normal,.024f,sideSign,new Vector2(.72f,.005f),new Vector2(.82f,.030f),.016f);
                            surfaces[3,side].AddGuideSegment(a,b,c,normal,.024f,sideSign,new Vector2(.82f,.030f),new Vector2(.89f,.040f),.016f);
                        }
                    }
                    else if (id == "porsche_911_gt2_rs")
                        surfaces[3, side].AddClipped(a,b,c,normal,.024f,sideSign,.49f,.77f,-.265f,-.231f);
                    else if (id == "porsche_911_turbo_s" && filter.name != "Mesh.228")
                        // The indicator belongs to the lower horizontal lamp,
                        // not to one of the four headlamp projector elements.
                        surfaces[3, side].AddClipped(a, b, c, normal, .06f, sideSign, .40f, .90f, -.43f, -.33f);
                    else if (id == "porsche_911_turbo_s" || id == "porsche_911_gt3_rs_992") { }
                    else if (id == "lamborghini_svj")
                        surfaces[3, side].AddClipped(a, b, c, normal, .024f, sideSign, .72f, .86f, -.21f, -.06f);
                    else
                        surfaces[3, side].AddClipped(a, b, c, normal, .024f, sideSign, .64f, .81f, frontY - .05f, frontY + .05f);
                }
                if (rear && center.z < -1.55f && center.z > -2.5f)
                {
                    if (id == "bmw" && e92GtsVisual)
                    {
                        if (filter.name.ToLowerInvariant().Contains("m_lightrefracted_high_"))
                        {
                            surfaces[9, side].AddClipped(a,b,c,normal,-.025f,sideSign,.52f,.76f,.040f,.075f);
                            surfaces[10, side].AddClipped(a,b,c,normal,-.025f,sideSign,.52f,.76f,.005f,.040f);
                        }
                        if (filter.name.ToLowerInvariant().Contains("m_lightcluster_high_"))
                            surfaces[11, side].AddClipped(a,b,c,normal,-.018f,sideSign,.57f,.80f,.075f,.145f);
                    }
                    else if (id == "bmw")
                    {
                        string originalPart = filter.name.ToLowerInvariant();
                        if (originalPart.Contains("e92_trunklight_"))
                        {
                            // Tail and brake occupy separate sections of the
                            // trunk lamp; it is not the reversing lamp.
                            surfaces[1, side].AddClipped(a, b, c, normal, -.012f, sideSign, .35f, .56f, .045f, .060f);
                            surfaces[1, side].AddClipped(a, b, c, normal, -.012f, sideSign, .35f, .56f, .080f, .095f);
                            if (localUv != null && localUv.Length == localVertices.Length)
                                surfaces[11, side].AddClippedTextured(a, b, c, normal, -.022f, sideSign, .35f, .56f, .100f, .135f,
                                    localUv[indices[t]], localUv[indices[t + 1]], localUv[indices[t + 2]]);
                            else
                                surfaces[11, side].AddClipped(a, b, c, normal, -.022f, sideSign, .35f, .56f, .100f, .135f);
                        }
                        if (originalPart.Contains("e92_taillight_"))
                        {
                            // BMW places the reversing lamp in the outer unit,
                            // with the indicator below it and the brake above.
                            surfaces[1, side].AddClipped(a, b, c, normal, -.012f, sideSign, .50f, .77f, .010f, .025f);
                            surfaces[1, side].AddClipped(a, b, c, normal, -.012f, sideSign, .50f, .77f, .080f, .095f);
                            surfaces[9, side].AddClipped(a, b, c, normal, -.026f, sideSign, .54f, .70f, .045f, .070f);
                            surfaces[10, side].AddClipped(a, b, c, normal, -.026f, sideSign, .52f, .76f, -.025f, -.005f);
                            if (localUv != null && localUv.Length == localVertices.Length)
                                surfaces[11, side].AddClippedTextured(a, b, c, normal, -.022f, sideSign, .50f, .77f, .105f, .140f,
                                    localUv[indices[t]], localUv[indices[t + 1]], localUv[indices[t + 2]]);
                            else
                                surfaces[11, side].AddClipped(a, b, c, normal, -.022f, sideSign, .50f, .77f, .105f, .140f);
                        }
                    }
                    if (id == "bmw_m4_f82")
                    {
                        // Preserve the dedicated rear and trunk light meshes;
                        // Tail glass also contains covers and reflectors.
                        if (materials[submesh].name.ToLowerInvariant().Contains("tail lights"))
                            surfaces[1, side].AddClipped(a, b, c, normal, -.012f, sideSign, .12f, 1.02f, -.38f, .48f);
                        if (filter.name == "Mesh.229" && materials[submesh].name.ToLowerInvariant().Contains("tail glass"))
                            surfaces[9, side].AddClipped(a, b, c, normal, -.026f, sideSign, .43f, .49f, -.015f, .015f);
                        if (filter.name == "Mesh.083" && materials[submesh].name.ToLowerInvariant().Contains("tail lights"))
                            surfaces[10, side].AddClipped(a, b, c, normal, -.026f, sideSign, .60f, .82f, -.06f, .08f);
                    }
                    else if (id == "c63_coupe")
                    {
                        // Narrow segments on the real rear lamp, rather than
                        // coloring a large rectangular part of the lens.
                        if (materials[submesh].name.ToLowerInvariant().Contains("c63mat_lights1") ||
                            materials[submesh].name.ToLowerInvariant().Contains("light_glass"))
                        {
                            // Preserve the dark detail between the two light
                            // guides instead of painting the whole lens red.
                            surfaces[1, side].AddClipped(a, b, c, normal, -.012f, sideSign, .34f, .84f, rearY - .04f, rearY - .02f);
                            surfaces[1, side].AddClipped(a, b, c, normal, -.012f, sideSign, .34f, .84f, rearY + .005f, rearY + .025f);
                        }
                        surfaces[2, side].AddClipped(a, b, c, normal, -.025f, sideSign, .42f, .52f, reverseY - .026f, reverseY + .026f);
                        surfaces[4, side].AddClipped(a, b, c, normal, -.025f, sideSign, .64f, .82f, rearY - .045f, rearY + .045f);
                        if (materials[submesh].name.ToLowerInvariant().Contains("light_glass"))
                            surfaces[9, side].AddClipped(a, b, c, normal, -.026f, sideSign, .41f, .53f, .075f, .095f);
                        surfaces[10, side].AddClipped(a, b, c, normal, -.026f, sideSign, .56f, .80f, .080f, .098f);
                    }
                    else if (id == "nissan_skyline_rb26")
                    {
                        if(filter.name=="Object_19")
                        {
                            if(center.y<-.09f)surfaces[9,side].AddClipped(a,b,c,normal,-.004f,sideSign,.18f,.36f,-.23f,-.09f);
                            continue;
                        }
                        if(filter.name=="Object_13")
                        {
                            if(center.y>.02f){surfaces[1,side].Add(a,b,c,normal,-.003f);surfaces[11,side].Add(a,b,c,normal,-.004f);}
                            continue;
                        }
                        if(filter.name=="Object_14" || filter.name=="Object_21") { surfaces[10,side].Add(a,b,c,normal,-.004f);continue; }
                        if(filter.name=="Object_20") { surfaces[1,side].Add(a,b,c,normal,-.003f);continue; }
                        // The R34's existing outer and smaller inner circular
                        // lenses are two separate original polygon islands.
                        if (center.z < -2.10f && center.y > .035f && center.y < .25f)
                        {
                            if (x > .52f && x < .73f)
                            {
                                OriginalRound(surfaces[1,side],.52f,.73f,.035f,.25f,-.003f);
                                OriginalRound(surfaces[11,side],.52f,.73f,.035f,.25f,-.004f);
                            }
                            if (x > .36f && x < .51f)
                            {
                                OriginalRound(surfaces[1,side],.36f,.51f,.05f,.19f,-.003f,true);
                                // Centre of the inner lens is the indicator.
                                surfaces[10,side].AddClippedEllipse(a,b,c,normal,-.005f,sideSign,.435f,.12f,.032f,.032f);
                            }
                        }
                        // Left clear lamp is reverse; the matching red lens
                        // on the other side is the rear fog lamp.
                        if (side == 0 && center.z < -2.21f && center.y < -.10f)
                            surfaces[9,side].AddClipped(a,b,c,normal,-.003f,sideSign,.20f,.33f,-.20f,-.11f);
                    }
                    else if (id == "ferrari_laferrari")
                    {
                        string lamp=materials[submesh].name.ToLowerInvariant();
                        // Source circular ring and central lens: the glTF places
                        // them behind its clear cover, so bring only their own
                        // triangles onto the visible face of that cover.
                        if(lamp=="tail_lights") surfaces[1,side].Add(a,b,c,normal,-.040f);
                        if(lamp=="break_lights.001")
                        {
                            surfaces[9,side].Add(a,b,c,normal,-.040f);
                            surfaces[10,side].Add(a,b,c,normal,-.041f);
                        }
                    }
                    else if (id == "audi_r8_v10_gt")
                    {
                        // Restrict emission to the original rear optical meshes.
                        // Tail, brake, direction and reverse use separate strips.
                        float tail=.035f;
                        float brake=.005f;
                        surfaces[1,side].AddClipped(a,b,c,normal,-.003f,sideSign,.30f,.88f,tail-.010f,tail+.010f);
                        surfaces[11,side].AddClipped(a,b,c,normal,-.004f,sideSign,.45f,.84f,brake-.012f,brake+.012f);
                        surfaces[9,side].AddClipped(a,b,c,normal,-.005f,sideSign,.34f,.46f,brake-.010f,brake+.010f);
                        surfaces[10,side].AddClipped(a,b,c,normal,-.005f,sideSign,.58f,.84f,tail-.010f,tail+.010f);
                    }
                    else if (id == "bmw_m8_f92")
                    {
                        // Running/brake illumination is handled by the
                        // original red cover on M8Gt2VehicleVisuals.
                        surfaces[11,side].AddClipped(a,b,c,normal,-.018f,sideSign,.70f,.88f,.14f,.215f);
                        surfaces[11,side].AddClipped(a,b,c,normal,-.018f,sideSign,.36f,.53f,.125f,.145f);
                        surfaces[9,side].AddClipped(a,b,c,normal,-.055f,sideSign,.37f,.49f,.120f,.130f);
                        if (materials[submesh].name.StartsWith("Tailight Led Tube",System.StringComparison.OrdinalIgnoreCase))
                            surfaces[10,side].AddClipped(a,b,c,normal,-.040f,sideSign,.60f,.84f,.105f,.165f);
                        else
                        {
                            surfaces[10,side].AddGuideSegment(a,b,c,normal,-.025f,sideSign,new Vector2(.37f,.190f),new Vector2(.58f,.195f),.016f);
                            surfaces[10,side].AddGuideSegment(a,b,c,normal,-.025f,sideSign,new Vector2(.58f,.195f),new Vector2(.80f,.210f),.016f);
                        }
                    }
                    else if (id == "porsche_911_gt2_rs")
                    {
                        string lampMaterial=materials[submesh].name.ToLowerInvariant();
                        if(lampMaterial=="lights")
                        {
                            if(localUv!=null && localUv.Length==localVertices.Length)
                            {
                                // Four existing thin lens components share a
                                // small UV island; retain their actual curves.
                                Vector2 uvCenter=(localUv[indices[t]]+localUv[indices[t+1]]+localUv[indices[t+2]])/3f;
                                if(uvCenter.x>=.023f && uvCenter.x<=.047f && uvCenter.y>=.3975f && uvCenter.y<=.400f && center.y>=.036f && center.y<=.060f)
                                    surfaces[1,side].Add(a,b,c,normal,-.012f);
                            }
                            // Clear middle channel: split inner reverse from
                            // the outer amber direction indicator.
                            surfaces[9,side].AddClipped(a,b,c,normal,-.025f,sideSign,.47f,.60f,.058f,.078f);
                            surfaces[10,side].AddClipped(a,b,c,normal,-.025f,sideSign,.60f,.80f,.058f,.078f);
                        }
                        else if(lampMaterial=="red_glass")
                            surfaces[11,side].AddClipped(a,b,c,normal,-.018f,sideSign,.44f,.83f,.080f,.115f);
                    }
                    else if (id == MercedesAmgGt63Visuals.Id)
                    {
                        // Contour guide and upper chamber: tail and brake;
                        // lower ribbed band: indicator outside, reverse inside.
                        string amgLamp = filter.name.ToLowerInvariant();
                        // The guides sit behind the lens and face partly upward:
                        // keep the overlays clear of the source faces (no z-fighting).
                        if (amgLamp == "amg_lamp_tailguide" || amgLamp == "amg_lamp_tailchamber")
                        {
                            surfaces[1, side].Add(a, b, c, normal, -.007f);
                            surfaces[11, side].Add(a, b, c, normal, -.011f);
                        }
                        if (amgLamp == "amg_lamp_tailsignal")
                        {
                            if (x > .52f) surfaces[10, side].Add(a, b, c, normal, -.008f);
                            else surfaces[9, side].Add(a, b, c, normal, -.008f);
                        }
                    }
                    else if (id == "porsche_911_gt3_rs_992")
                    {
                        string material=materials[submesh].name.ToLowerInvariant();
                        if(material.Contains("taillight_running"))surfaces[1,side].Add(a,b,c,normal,-.002f);
                        if(material.Contains("brakelight_1"))
                        {
                            surfaces[11,side].Add(a,b,c,normal,-.002f);
                            surfaces[4,side].AddClipped(a,b,c,normal,-.004f,sideSign,.66f,.79f,.105f,.14f);
                            surfaces[2,side].AddClipped(a,b,c,normal,-.005f,sideSign,.38f,.55f,.09f,.108f);
                        }
                    }
                    else if (id == "toyota_supra_a80")
                    {
                        if(filter.name=="Object_145")
                        {
                            surfaces[1,side].Add(a,b,c,normal,-.002f);
                            surfaces[11,side].AddClipped(a,b,c,normal,-.003f,sideSign,.32f,.55f,.035f,.17f);
                        }
                        if(filter.name=="Object_131") surfaces[10,side].Add(a,b,c,normal,-.002f);
                        if(filter.name=="Object_139") surfaces[9,side].Add(a,b,c,normal,-.002f);
                    }
                    else if (id == "nissan_gtr_r35_nismo")
                    {
                        if (filter.name == "Taillights.001_Red Light_0")
                        {
                            surfaces[1,side].Add(a,b,c,normal,-.002f);
                            surfaces[11,side].AddClipped(a,b,c,normal,-.003f,sideSign,.58f,.79f,.02f,.27f);
                        }
                        if (filter.name == "Taillights.002_Light_0") surfaces[9,side].Add(a,b,c,normal,-.002f);
                        if (filter.name == "Taillights.003_Light.001_0") surfaces[10,side].Add(a,b,c,normal,-.002f);
                    }
                    else if (id == "porsche_911_turbo_s")
                    {
                        string lamp = materials[submesh].name.ToLowerInvariant();
                        if (lamp.Contains("tail lights"))
                        {
                            surfaces[1, side].AddClipped(a, b, c, normal, -.012f, sideSign, .01f, 1.02f, -.055f, .02f);
                            surfaces[4, side].AddClipped(a, b, c, normal, -.025f, sideSign, .48f, .85f, -.055f, .02f);
                        }
                        if (lamp.Contains("tail glass"))
                            surfaces[2, side].AddClipped(a, b, c, normal, -.025f, sideSign, .30f, .90f, -.42f, -.33f);
                    }
                    else if (id == "lamborghini_svj")
                    {
                        string source = filter.name.ToLowerInvariant();
                        if (source == "brakelight")
                            surfaces[1, side].AddClipped(a, b, c, normal, -.012f, sideSign, .30f, .90f, .00f, .18f);
                        if (source == "light_rearside")
                            surfaces[2, side].AddClipped(a, b, c, normal, -.025f, sideSign, .30f, .58f, .04f, .15f);
                        if (source == "blinkers" || source == "blinkersbb")
                            surfaces[4, side].AddClipped(a, b, c, normal, -.025f, sideSign, .45f, .90f, .04f, .16f);
                    }
                    else if (id != "bmw")
                        surfaces[1, side].AddClipped(a, b, c, normal, -.012f, sideSign, .34f, .84f, rearY - .085f, rearY + .085f);
                    if (id != MercedesAmgGt63Visuals.Id && id != "ferrari_laferrari" && id != "lamborghini_svj" && id != "porsche_911_turbo_s" && id != "c63_coupe" && id != "bmw_m8_f92" && id != "porsche_911_gt2_rs" && id != "porsche_911_gt3_rs_992" && id != "nissan_skyline_rb26" && id != "nissan_gtr_r35_nismo" && id != "toyota_supra_a80" && id != "audi_r8_v10_gt")
                    {
                        if (id == "bmw_m4_g82")
                            surfaces[2, side].AddClipped(a, b, c, normal, -.065f, sideSign, .43f, .49f, reverseY - .014f, reverseY + .014f);
                        else
                            surfaces[2, side].AddClipped(a, b, c, normal, -.025f, sideSign, .42f, .52f, reverseY - .026f, reverseY + .026f);
                        surfaces[4, side].AddClipped(a, b, c, normal, -.025f, sideSign, .64f, .82f, rearY - .045f, rearY + .045f);
                    }
                }
                }
            }
        }
    }
    private Renderer Lens(string name, Surface surface, Material material)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(rig, false);
        var filter = obj.AddComponent<MeshFilter>();
        var renderer = obj.AddComponent<MeshRenderer>();
        var mesh = new Mesh { name = name + " surface" };
        if (surface.vertices.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(surface.vertices);
        mesh.SetNormals(surface.normals);
        if (surface.textured) mesh.SetUVs(0, surface.uv);
        mesh.SetTriangles(surface.triangles, 0);
        if(surface.textured)mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        filter.sharedMesh = mesh;
        generatedMeshes.Add(mesh);
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }
    private void OnDestroy()
    {
        DisposeExtraSourceMaterials();
        if (f82TailMaterials != null) { f82TailMaterials.Dispose(); f82TailMaterials = null; }
        if (frontOptics != null) { frontOptics.Dispose(); frontOptics = null; }
        if (g82OriginalLights != null) { g82OriginalLights.Dispose(); g82OriginalLights = null; }
        if (e92TailMaterials != null) { e92TailMaterials.Dispose(); e92TailMaterials = null; }
        if (lowBeamCookie != null) Destroy(lowBeamCookie);
        if (highBeamCookie != null) Destroy(highBeamCookie);
        foreach (Mesh mesh in generatedMeshes) if (mesh != null) Destroy(mesh);
        foreach (Material mat in new[] { g82LowOptic, g82HighOptic, positionWhite, fogRed, darkWhite, darkRed, darkAmber, white, daytimeWhite, ledWhite, ledDaylight, ledHigh, red, tailRed, brakeRed, softBrakeRed, amber, e92Amber, newCarAmber, newCarHigh, newCarTail, newCarBrake, skylineProjector })
            if (mat != null) Destroy(mat);
    }
}
