using System;
using UnityEngine;

// The driving overlays share the same safe-area slots and the same modal priority.
internal static class NeonCareerHud
{
    [Flags] internal enum Cover { None = 0, Pause = 1, Map = 2, Workshop = 4, Dealer = 8, Story = 16, Other = 32 }
    internal enum EventLevel { None, Hint, Result, Running }
    internal enum EventPanel { None, Drift, Sprint }
    internal enum TrackClock { None, ShortTrial, Circuit }

    internal readonly struct Layout
    {
        internal readonly Rect Objective, Heat, Event;
        internal readonly float Scale;
        internal readonly bool Visible, Compact, HeatVisible;
        internal readonly EventPanel Panel;

        internal Layout(Rect objective, Rect heat, Rect eventSlot, float scale, bool visible, bool compact, bool heatVisible, EventPanel panel)
        { Objective = objective; Heat = heat; Event = eventSlot; Scale = scale; Visible = visible; Compact = compact; HeatVisible = heatVisible; Panel = panel; }
    }

    private static int lastFrame = -1;
    private static PrototypeCarController lastCar;
    private static Layout lastLayout;
    private static NeonSuzukaLapTimer suzuka;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { lastFrame = -1; lastCar = null; suzuka = null; }

    internal static Layout For(PrototypeCarController car, NeonWorldMap map)
    {
        if (car == null || NeonSaveSystem.SessionGarage == null) return default;
        if (lastCar == car && lastFrame == Time.frameCount) return lastLayout;
        lastCar = car;
        lastFrame = Time.frameCount;
        if (map == null) map = UnityEngine.Object.FindAnyObjectByType<NeonWorldMap>();
        if (suzuka == null) suzuka = UnityEngine.Object.FindAnyObjectByType<NeonSuzukaLapTimer>();
        var walker = car.GetComponent<GarageFirstPerson>();
        var dialog = car.GetComponent<NeonDestinationDialog>();
        var villa = car.GetComponent<VillaGarageTransition>();
        var drift = car.GetComponent<NeonDriftZoneController>();
        var sprint = car.GetComponent<NeonCitySprintController>();
        var ridge = car.GetComponent<NeonRidgeSession>();
        var ring = car.GetComponent<NeonRingSession>();
        var nightRun = car.GetComponent<NeonNightRun>();
        Cover cover = Cover.None;
        if (NeonPauseMenu.IsPaused || Time.timeScale <= 0f) cover |= Cover.Pause;
        if (map?.IsOpen == true || NeonWorldMap.TransitionActive) cover |= Cover.Map;
        if (car.GetComponent<VehicleTuning>()?.ShopOpen == true) cover |= Cover.Workshop;
        if (dialog != null && dialog.CurrentPage != NeonDestinationDialog.Page.Closed) cover |= Cover.Dealer;
        if (NeonProloguePickup.Showing || NeonFirstDrive.HidesObjective || NeonSceneAwakens.HidesObjective || nightRun?.Speaking == true ||
            villa?.IsEntrySequencePlaying == true || NeonLateShift.CurrentTransmission != null) cover |= Cover.Story;
        if (NeonWorldLoading.IsLoading || NeonSaveSystem.PositionRestoreActive || NeonDroneMode.IsActive || PrototypeDrivingHUD.ControlsOpen ||
            walker?.VehicleMenuOpen == true || car.GetComponent<GarageVehicleUI>()?.IsOpen == true || villa?.IsDirectDrivePending == true ||
            ridge?.MenuOpen == true || ring?.MenuOpen == true || suzuka?.RaceMenuOpen == true || drift?.MenuOpen == true) cover |= Cover.Other;

        var selection = car.GetComponent<VillaVehicleSelection>();
        bool circuit = ridge?.SessionActive == true || ring?.SessionActive == true || ring?.CanResetOnCircuit == true ||
            NeonSuzukaSite.Contains(car.transform.position) || selection != null && selection.RaceSelectionActive && !selection.CustomerLoanActive;
        TrackClock clock = circuit ? TrackClock.Circuit : car.GetComponent<PrototypeTimeTrial>()?.IsModeActive == true ? TrackClock.ShortTrial : TrackClock.None;
        float promptInset = cover == Cover.None ? NeonCareerCaption.PromptInset(
            NeonPrologueData.Pending ? NeonPrologue.VisibleCaption ?? NeonPrologueData.Current?.handoffObjective :
            car.GetComponent<NeonCustomerDeliveryController>()?.VisibleNotice ?? NeonSceneAwakens.HudPrompt ?? nightRun?.HudPrompt) : 0f;
        lastLayout = Plan(Screen.safeArea, Screen.height, cover, clock, drift?.HudLevel ?? EventLevel.None, sprint?.HudLevel ?? EventLevel.None, promptInset);
        return lastLayout;
    }

    internal static Layout Plan(Rect safe, float screenHeight, Cover cover, TrackClock clock, EventLevel drift, EventLevel sprint, float promptInset = 0f)
    {
        if (cover != Cover.None || safe.width <= 0 || safe.height <= 0) return default;
        const float normalWidth = 450f, compactWidth = 330f, eventWidth = 434f;
        bool compact = clock != TrackClock.None || drift == EventLevel.Running || sprint == EventLevel.Running;
        bool heatVisible = clock != TrackClock.Circuit;
        EventPanel panel = clock == TrackClock.Circuit || drift == EventLevel.None && sprint == EventLevel.None ? EventPanel.None :
            drift >= sprint ? EventPanel.Drift : EventPanel.Sprint;
        float space = safe.height - promptInset;
        if (space <= 0f) return default;
        float scale = Mathf.Min(Mathf.Clamp(safe.height / 900f, .64f, 1.25f), Mathf.Min(safe.width / 460f, space / 280f));
        float margin = 12f * scale, gap = 8f * scale;
        float left = safe.xMin + margin, right = safe.xMax - margin;
        float top = screenHeight - safe.yMax + margin + promptInset;
        float width = Mathf.Min(right - left, (compact ? compactWidth : normalWidth) * scale);
        var objective = new Rect(left, top, width, (compact ? 31f : 82f) * scale);
        if (clock == TrackClock.ShortTrial && objective.xMax + gap > safe.xMax - 264f * Mathf.Clamp(screenHeight / 720f, .8f, 1.5f))
            objective.y = Mathf.Max(top, 145f * Mathf.Clamp(screenHeight / 720f, .8f, 1.5f) + gap);
        if (clock == TrackClock.Circuit && objective.xMax + gap > safe.center.x - 280f)
            objective.y = Mathf.Max(top, 252f + gap);

        float heatWidth = Mathf.Min(right - left, 350f * scale);
        var heat = new Rect(left, objective.yMax + gap, heatWidth, 56f * scale);
        float runWidth = Mathf.Min(right - left, eventWidth * scale);
        bool sideBySide = clock == TrackClock.None && right - runWidth >= Mathf.Max(objective.xMax, heat.xMax) + gap;
        float runTop = sideBySide ? top : (heatVisible ? heat.yMax : objective.yMax) + gap;
        if (clock == TrackClock.ShortTrial) runTop = Mathf.Max(runTop, 145f * Mathf.Clamp(screenHeight / 720f, .8f, 1.5f) + gap);
        var run = new Rect(right - runWidth, runTop, runWidth, 108f * scale);
        return new Layout(objective, heat, run, scale, true, compact, heatVisible, panel);
    }
}
