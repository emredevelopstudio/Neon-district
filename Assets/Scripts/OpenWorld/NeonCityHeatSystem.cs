using UnityEngine;
using NeonDistrict.LivingCity;

[DisallowMultipleComponent]
internal sealed class NeonCityHeatSystem : MonoBehaviour
{
    internal readonly struct Shelter
    {
        internal readonly string Name, Property;
        internal readonly Vector3 Position;
        internal readonly float Radius;

        internal Shelter(string name, string property, Vector3 position, float radius)
        { Name = name; Property = property; Position = position; Radius = radius; }

        internal bool IsOwned => Property != null && NeonVillaGarageStorage.IsOwned(Property);
        internal float Rate => CoolingRate(IsOwned);
    }

    internal static Shelter[] Shelters { get; } = new[] {
        new Shelter("Wohnwagen Fontanelles", NeonPlayerPropertyCatalog.StarterHomeId, NeonFontanellesHouse.GpsEntrance, 37f),
        new Shelter("Midnight Yard", null, new Vector3(NeonDestinations.Meeting.GpsTarget.x, NeonDestinations.RoadY, NeonDestinations.Meeting.GpsTarget.y), 43f),
        new Shelter("Villa Stadtblick", NeonMeditationVilla.PropertyId, NeonPropertyBroker.Position, 39f),
        new Shelter("Sa Cala", NeonVillaGarageStorage.PrimaryHomeId, NeonVillaExterior.EntranceCenter, 39f)
    };

    internal static float CoolingRate(bool owned) => owned ? 6f : 3f;
    private static readonly string[] Labels = { "Ruhig", "Auffällig", "Kontrollen", "Fahndung" };
    private PrototypeCarController car;
    private Rigidbody body;
    private GarageFirstPerson walker;
    private VillaGarageTransition villa;
    private VillaVehicleSelection selection;
    private VehicleTuning tuning;
    private NeonNightRun nightRun;
    private NeonRidgeSession ridge;
    private NeonRingSession ring;
    private NeonWorldMap map;
    private NeonCityLighting lighting;
    private NeonCitySprintController sprint;
    private NeonDestinationDialog dialog;
    private NeonSceneAwakens story;
    private NeonPolicePursuitController pursuit;
    private NeonPoliceWarning warning;
    private PrototypeTimeTrial trial;
    private int firedRadars;
    private float nextSave, retryAt, messageUntil;
    private string message;
    internal bool CanDriveCity => car != null && car.isActiveAndEnabled && body != null &&
        !body.isKinematic && walker?.IsOnFoot != true && villa?.InVilla != true && !Blocked;
    internal NeonPolicePursuitController MapPursuit => NeonSaveSystem.LocalGarage != null && !Interrupted ? pursuit : null;
    internal string PoliceTravelRestriction => NeonSaveSystem.LocalGarage is { } garage &&
        (garage.NightHeat.level >= 2 || garage.NightHeat.hasSearchCenter) ? NeonPolicePursuitData.Current?.ui.travelBlocked : null;
    internal float WarningFill => warning.Fill;

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        body = GetComponent<Rigidbody>();
        walker = GetComponent<GarageFirstPerson>();
        villa = GetComponent<VillaGarageTransition>();
        selection = GetComponent<VillaVehicleSelection>();
        tuning = GetComponent<VehicleTuning>();
        ridge = GetComponent<NeonRidgeSession>();
        ring = GetComponent<NeonRingSession>();
        trial = GetComponent<PrototypeTimeTrial>();
    }

    private void Start()
    {
        sprint = GetComponent<NeonCitySprintController>();
        nightRun = GetComponent<NeonNightRun>();
        story = GetComponent<NeonSceneAwakens>();
        dialog = GetComponent<NeonDestinationDialog>();
        map = FindAnyObjectByType<NeonWorldMap>();
        lighting = FindAnyObjectByType<NeonCityLighting>();
    }

    private bool Night => lighting != null && (lighting.IsNight || (lighting.IsTransitioning && lighting.TargetIsNight));
    private bool Blocked => Interrupted || Covered;
    private bool Covered => NeonPauseMenu.IsPaused || Time.timeScale <= 0f || map?.IsOpen == true || PrototypeDrivingHUD.ControlsOpen;
    private bool Interrupted => car == null || body == null ||
        NeonWorldLoading.IsLoading || NeonWorldMap.TransitionActive || NeonSaveSystem.PositionRestoreActive ||
        NeonDroneMode.IsActive || tuning?.ShopOpen == true || walker?.VehicleMenuOpen == true ||
        (dialog != null && dialog.CurrentPage != NeonDestinationDialog.Page.Closed) ||
        villa?.IsEntrySequencePlaying == true || villa?.IsDirectDrivePending == true ||
        NeonFirstDrive.HidesObjective || NeonSceneAwakens.HidesObjective || nightRun?.Speaking == true ||
        SuppressPursuit(NeonPrologueData.Pending || NeonProloguePickup.Showing, NeonCustomerDeliveryController.Running,
            NeonDealerTestDrive.Running, NeonPolicePursuitController.ProtectedArea(body.position)) ||
        ((story?.Tracking == true || nightRun?.Tracking == true) && AtStoryMeeting(body.position)) ||
        NeonLateShift.CurrentAlert != null || selection?.RaceSelectionActive == true ||
        ridge?.SessionActive == true || ridge?.MenuOpen == true || ring?.SessionActive == true || ring?.MenuOpen == true ||
        ring?.CanResetOnCircuit == true;

    internal static bool SuppressPursuit(bool prologue, bool delivery, bool testDrive, bool protectedArea) =>
        prologue || delivery || testDrive || protectedArea;

    private static bool AtStoryMeeting(Vector3 position) => NeonDestinations.Meeting.Contains(position.x, position.z, 10f);

    private void Update()
    {
        if (NeonSaveSystem.LocalGarage == null || Interrupted || !NeonWorldBounds.Playable(body.position))
        {
            pursuit?.Interrupt();
            warning = default;
        }
        else pursuit?.ShowSignals(!Covered);
    }

    private void OnDisable() { pursuit?.Interrupt(); warning = default; }

    private void OnCollisionEnter(Collision hit)
    {
        var other = hit.rigidbody;
        if (other != null && other.TryGetComponent<CityNpcMotor>(out _) && body != null && body.mass > 0f)
            RegisterTrafficImpact(hit.impulse.magnitude / body.mass, Time.fixedTime);
    }

    private bool FreeDrive => sprint?.IsActive != true && !(trial != null && trial.IsModeActive && !trial.IsFinished) &&
        !NeonThursdayRuns.IsRunning && !NeonLateShift.IsRunning;

    private void RegisterTrafficImpact(float impulsePerKg, float now)
    {
        var garage = NeonSaveSystem.LocalGarage;
        if (garage == null || !CanDriveCity || !FreeDrive || !NeonWorldBounds.Playable(body.position)) return;
        var heat = garage.NightHeat;
        if (heat.level >= 2 || heat.hasSearchCenter || heat.pursuitPeak >= 2) return;
        var police = NeonPolicePursuitData.Current;
        if (police == null || warning.Register(impulsePerKg, now, police.warning) != NeonPoliceWarning.Impact.Dispatch) return;
        while (heat.level < 2) heat.Raise();
        heat.hasSearchCenter = true;
        heat.searchCenter = body.position;
        garage.NightHeat = heat;
        NeonSaveSystem.RequestAutosave();
    }

    private void TickWarning()
    {
        if (warning.Fill <= 0f) return;
        var settings = NeonPolicePursuitData.Current.warning;
        if (!FreeDrive || warning.Fill >= 1f && warning.Flash(Time.fixedTime, settings) <= 0f) warning = default;
        else warning.Cool(Time.fixedDeltaTime, Time.fixedTime, settings);
    }

    private void FixedUpdate()
    {
        var garage = NeonSaveSystem.LocalGarage;
        if (garage == null || Blocked) return;
        TickWarning();
        var book = NeonCitySprintData.Current;
        if (book == null) return;
        var before = garage.NightHeat;
        bool night = Night;
        var next = before;
        Vector3 position = body.position;
        var flat = new Vector2(position.x, position.z);
        float speed = car.SpeedKmh;
        var refuge = ShelterAt(position);
        float shelter = refuge?.Rate ?? 0f;
        if (!NeonWorldBounds.Playable(flat) && shelter == 0) { firedRadars = 0; return; }
        if (before.level == 0) pursuit?.Tick(0, position, speed, Time.fixedDeltaTime, Time.fixedTime, false);
        if (!night && before.level == 0) { firedRadars = 0; return; }
        bool normalRoad = Mathf.Abs(position.y - NeonDestinations.RoadY) < 4f;

        bool inControl = normalRoad && System.Array.Exists(book.controls, zone => zone.Contains(flat));
        bool onAxis = false;
        for (int i = 0; i < book.radars.Length; i++)
        {
            var radar = book.radars[i];
            int bit = 1 << i;
            onAxis |= normalRoad && radar.OnAxis(flat);
            bool inRadar = normalRoad && radar.Contains(flat);
            inControl |= inRadar;
            if (!TryFlash(inRadar, night && shelter == 0 && walker?.IsOnFoot != true, speed, radar.limit, bit, ref firedRadars)) continue;
            next.Raise();
            Show($"{radar.name} · {speed:0} / {radar.limit:0} km/h");
        }

        if (next.level == 0) return;
        if (next.level >= 2 && warning.Fill < 1f) warning = default;
        var police = NeonPolicePursuitData.Current;
        bool activeSprint = sprint?.IsActive == true;
        int pursuitPeak = next.pursuitPeak;
        bool chased = police != null && (next.level >= 2 || next.hasSearchCenter || pursuitPeak >= 2 || pursuit?.Count > 0);
        bool detained = false;
        int payout;
        if (chased)
        {
            pursuit ??= new NeonPolicePursuitController(transform, police);
            bool canRespond = !body.isKinematic && walker?.IsOnFoot != true && villa?.InVilla != true;
            Vector3 searchPosition = villa?.InVilla == true && refuge.HasValue ? refuge.Value.Position : position;
            Vector3? savedCenter = next.hasSearchCenter ? next.searchCenter : pursuitPeak >= 2 ? searchPosition : null;
            pursuit.Tick(next.level, searchPosition, speed, Time.fixedDeltaTime, Time.fixedTime, canRespond, savedCenter);
            if (pursuit.SearchCenter is Vector3 center)
            {
                next.hasSearchCenter = true;
                next.searchCenter = center;
            }
            if (pursuit.HasContact) next.MarkPursued();
            pursuitPeak = next.pursuitPeak;
            detained = pursuit.Detained;
            if (detained)
            {
                payout = -police.ForHeat(Mathf.Max(2, pursuitPeak)).fine;
                next = default;
            }
            else
            {
                float baseRate = shelter > 0 && refuge.Value.Property != NeonPlayerPropertyCatalog.StarterHomeId ? 3f : shelter;
                float rate = police.CoolingRate(baseRate, refuge.HasValue && refuge.Value.IsOwned ? refuge.Value.Property : null);
                payout = next.TickPursuitCooldown(Time.fixedDeltaTime, rate,
                    activeSprint || pursuit.CooldownBlocked || !next.hasSearchCenter);
                if (next.level == 0) payout = EscapeReward(police, pursuitPeak, payout);
            }
        }
        else payout = next.Tick(Time.fixedDeltaTime, speed, shelter, onAxis, inControl, activeSprint);
        if (next.level == 0 && before.level > 0)
        {
            if (Time.unscaledTime < retryAt) return;
            var save = NeonSaveSystem.Instance;
            if (save == null || !save.SettleNightHeat(before, next, payout, out int paid))
            {
                retryAt = Time.unscaledTime + 2f;
                Show(police?.ui.booking ?? "Heat-Buchung wartet auf einen Speicherpunkt");
                return;
            }
            pursuit?.Retire();
            Show(detained ? string.Format(police.ui.busted, Mathf.Abs(paid)) :
                chased && pursuitPeak >= 2 ? string.Format(police.ui.escaped, paid) :
                payout < 0 ? $"Kontrolle · Risiko-Bonus verfallen · {Mathf.Abs(paid):N0} Cr Bußgeld" :
                paid > 0 ? $"Abgekühlt · +{paid:N0} Cr gesichert" : "Abgekühlt");
            return;
        }
        garage.NightHeat = next;
        if (before.level != next.level || before.pursuitPeak != next.pursuitPeak || before.hasSearchCenter != next.hasSearchCenter)
            NeonSaveSystem.RequestAutosave();
    }

    internal static int EscapeReward(NeonPolicePursuitData.Book book, int pursuitPeak, int pending) =>
        pending + (book.ForHeat(pursuitPeak) is { } tier ? NeonPlayerPropertyCatalog.AddEventBonus(tier.escapeBonus) : 0);

    internal static bool TryFlash(bool inside, bool enabled, float speed, float limit, int bit, ref int fired)
    {
        if (!inside) { fired &= ~bit; return false; }
        if (!enabled || (fired & bit) != 0 || speed <= limit) return false;
        fired |= bit;
        return true;
    }

    private Shelter? ShelterAt(Vector3 position)
    {
        if (villa?.InFontanelles == true) return Shelters[0];
        if (villa?.InMeditation == true) return Shelters[2];
        if (villa?.InVilla == true) return Shelters[3];
        foreach (var shelter in Shelters)
        {
            Vector3 offset = position - shelter.Position;
            if (Mathf.Abs(offset.y) < 6f && offset.x * offset.x + offset.z * offset.z <= shelter.Radius * shelter.Radius)
                return shelter;
        }
        return null;
    }

    internal void RaiseForSprint()
    {
        var garage = NeonSaveSystem.LocalGarage;
        if (garage == null) return;
        var heat = garage.NightHeat;
        heat.Raise();
        garage.NightHeat = heat;
        NeonSaveSystem.RequestAutosave();
    }

    internal void AddCityDistance(float metres)
    {
        var garage = NeonSaveSystem.LocalGarage;
        if (garage == null || !CanDriveCity || !NeonWorldBounds.Playable(body.position) ||
            garage.NightHeat.level == 0) return;
        var heat = garage.NightHeat;
        heat.AddDistance(metres);
        garage.NightHeat = heat;
        if (Time.unscaledTime < nextSave) return;
        nextSave = Time.unscaledTime + 12f;
        NeonSaveSystem.RequestAutosave();
    }

    private void Show(string detail)
    {
        message = detail;
        messageUntil = Time.unscaledTime + 4f;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Blocked || villa?.InVilla == true || !NeonWorldBounds.Playable(body.position)) return;
        var layout = NeonCareerHud.For(car, map);
        if (!layout.HeatVisible) return;
        var garage = NeonSaveSystem.LocalGarage;
        if (garage == null) return;
        var heat = garage.NightHeat;
        if (warning.Fill > 0f && FreeDrive)
        {
            DrawWarning(layout, NeonPolicePursuitData.Current);
            return;
        }
        bool recent = Time.unscaledTime < messageUntil;
        if (!Night && heat.level == 0 && !recent || NeonCitySprintData.Current == null) return;
        NeonGarageMenuTheme.Initialize();
        float scale = layout.Scale;
        var panel = layout.Heat;
        string pursuitStatus = PoliceHudText(heat);
        if (!recent && pursuitStatus == null) { panel.width = Mathf.Min(panel.width, 258f * scale); panel.height = 34f * scale; }
        float x = panel.x, top = panel.y, width = panel.width;
        var color = heat.level > 1 ? new Color(1f, .59f, .27f) : NeonGarageMenuTheme.Accent;
        NeonGarageMenuTheme.Fill(panel, new Color(.025f, .066f, .077f, .9f));
        NeonCareerCaption.ActivityLabel(new Rect(x + 9f * scale, top, width - 17f * scale, 25f * scale),
            $"Heat {heat.level} · {Labels[heat.level]}   +{heat.PendingCredits:N0} Cr offen", scale, tint: color);
        if (pursuitStatus != null || recent)
            NeonCareerCaption.ActivityLabel(new Rect(x + 9f * scale, top + 24f * scale, width - 17f * scale, 22f * scale), pursuitStatus ?? message, scale,
                tint: new Color(.86f, .94f, 1f));
        NeonGarageMenuTheme.Fill(new Rect(x + 8f, panel.yMax - 6f, width - 16f, 3f), NeonGarageMenuTheme.Line);
        float progress = pursuit?.State == NeonPolicePursuitController.Status.Arrest ? pursuit.ArrestProgress :
            pursuitStatus != null ? Mathf.Clamp01((heat.level - heat.Cooldown) / Mathf.Max(2, heat.Peak)) : heat.Cooldown;
        NeonGarageMenuTheme.Fill(new Rect(x + 8f, panel.yMax - 6f, (width - 16f) * progress, 3f), color);
    }

    private string PoliceHudText(NeonCityHeatState heat)
    {
        var police = NeonPolicePursuitData.Current;
        if (heat.level == 0 || police == null || pursuit == null) return null;
        return pursuit.State switch
        {
            NeonPolicePursuitController.Status.Arrest => string.Format(police.ui.arrest, police.arrestSeconds * (1f - pursuit.ArrestProgress)),
            NeonPolicePursuitController.Status.Pursued or NeonPolicePursuitController.Status.InRadius => police.ui.inRadius,
            NeonPolicePursuitController.Status.Searching => police.ui.outsideRadius,
            _ => null
        };
    }

    private void DrawWarning(NeonCareerHud.Layout layout, NeonPolicePursuitData.Book police)
    {
        NeonGarageMenuTheme.Initialize();
        float s = layout.Scale;
        var panel = layout.Heat;
        panel.width = Mathf.Min(panel.width, 260f * s);
        panel.height = 49f * s;
        float flash = warning.Flash(Time.time, police.warning);
        var blue = new Color(.16f, .62f, 1f);
        var red = new Color(1f, .25f, .34f);
        NeonGarageMenuTheme.Fill(panel, Color.Lerp(new Color(.035f, .08f, .16f, .96f), new Color(.13f, .24f, .43f, .96f), flash));
        NeonGarageMenuTheme.Fill(new Rect(panel.x, panel.y, panel.width, 1.5f * s), new Color(.24f, .46f, .76f));
        NeonGarageMenuTheme.Fill(new Rect(panel.x + 11f * s, panel.y + 12f * s, 7f * s, 7f * s), blue);
        NeonGarageMenuTheme.Fill(new Rect(panel.x + 19f * s, panel.y + 12f * s, 7f * s, 7f * s), red);
        NeonCareerCaption.ActivityLabel(new Rect(panel.x + 34f * s, panel.y + 3f * s, panel.width - 42f * s, 24f * s), police.ui.warning, s,
            tint: new Color(.86f, .94f, 1f));
        float gap = 3f * s;
        int segments = police.warning.segments;
        float width = (panel.width - 22f * s - gap * (segments - 1)) / segments;
        for (int i = 0; i < segments; i++)
        {
            var slot = new Rect(panel.x + 11f * s + i * (width + gap), panel.yMax - 17f * s, width, 7f * s);
            NeonGarageMenuTheme.Fill(slot, new Color(.09f, .16f, .27f));
            slot.width *= Mathf.Clamp01(warning.Fill * segments - i);
            NeonGarageMenuTheme.Fill(slot, Color.Lerp(Color.Lerp(blue, red, i / (float)(segments - 1)), Color.white, flash * .48f));
        }
    }
}
