using UnityEngine;

// Readable driving instruments, kept clear of the BMW's own cockpit gauges.
[RequireComponent(typeof(Rigidbody), typeof(PrototypeCarController))]
public sealed class PrototypeDrivingHUD : MonoBehaviour
{
    internal static bool ProfileDashboard { get; set; }
    internal static long DashboardTicks { get; private set; }
    internal static long DashboardCalls { get; private set; }
    internal static long DashboardRepaintCalls { get; private set; }
    static bool legacyDashboardEvents;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetDashboardProbe()
    {
        ProfileDashboard=legacyDashboardEvents=false;
        DashboardTicks=DashboardCalls=DashboardRepaintCalls=0;
    }
    internal static void SetLegacyDashboardForDiagnostic(bool value)
    {
        if(!NeonSaveSystem.IsDiagnosticRun)throw new System.InvalidOperationException("HUD reference requires a protected diagnostic");
        legacyDashboardEvents=value;
    }
    internal static bool ControlsOpen {get;private set;}
    void OnDisable(){ControlsOpen=false;}
    private Rigidbody body;
    private PrototypeCarController car;
    private VehicleAssistSystem assists;
    private VehicleNitro nitro;
    private VehicleDamageController vehicleDamage;
    private VehicleTuning tuning;
    private NeonVehicleOdometer odometer;
    private float displayedBoost;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private GUIStyle speedStyle;
    private GUIStyle textStyle;
    private GUIStyle numberStyle;
    private GUIStyle buttonStyle;
    private GUIStyle odometerStyle;

    private static readonly Color MutedColor = new Color(0.56f, 0.64f, 0.70f);
    private static readonly Color AccentColor = new Color(0.27f, 0.84f, 0.94f);
    private static readonly Color WhiteColor = new Color(0.94f, 0.97f, 1f);

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        car = GetComponent<PrototypeCarController>();
        vehicleDamage = GetComponent<VehicleDamageController>();
        nitro = GetComponent<VehicleNitro>();
        tuning = GetComponent<VehicleTuning>();
        odometer = GetComponent<NeonVehicleOdometer>();
        startPosition = transform.position;
        startRotation = transform.rotation;
    }

    private void Update()
    {
        if (nitro == null) nitro = GetComponent<VehicleNitro>();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        bool shopOpen = tuning != null && tuning.ShopOpen;
        if (!shopOpen && NeonInputBindings.GetDown(NeonInputBindings.Action.Reset)) ResetCar();
        // A responsive visual estimate of turbo load, falling when the throttle is released.
        float targetBoost = car.EngineRunning ? Mathf.Clamp01(car.ThrottleInput) * Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(1000f, 5000f, car.EngineRpm)) : 0f;
        displayedBoost = Mathf.MoveTowards(displayedBoost, targetBoost, (targetBoost > displayedBoost ? 1.2f : 2.2f) * Time.deltaTime);
        if (assists == null) assists = GetComponent<VehicleAssistSystem>();
        if (!shopOpen && !NeonPauseMenu.IsPaused && assists != null && NeonInputBindings.GetDown(NeonInputBindings.Action.Assist)) assists.CycleMode();
    }

    private void ResetCar()
    {
        if (odometer != null) odometer.ResetTracking();
        var suzuka = FindFirstObjectByType<NeonSuzukaLapTimer>();
        if (suzuka != null && NeonSuzukaLapTimer.OwnsTimeTrialAt(body.position)) { suzuka.RestartAttempt(); RepairWreck(); return; }
        var race = GetComponent<NeonRidgeSession>();
        if (race != null && race.SessionActive) { race.ResetToTrack(); RepairWreck(); return; }
        var ring = GetComponent<NeonRingSession>();
        if (ring != null && (ring.MenuOpen || ring.CanResetOnCircuit)) { ring.ResetToTrack(); RepairWreck(); return; }
        var villa = GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) return;
        var lift = GetComponent<GarageWorkshopInteractions>();
        if (lift != null && lift.LiftRaised) return;
        if (!(vehicleDamage && vehicleDamage.isDestroyed) && NeonVillaDrivewayReset.TryReset(car, body, villa)) return;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = startPosition;
        body.rotation = startRotation;
        body.WakeUp();
        RepairWreck();
        PrototypeTimeTrial trial = GetComponent<PrototypeTimeTrial>();
        if (trial != null) trial.ResetTrial();
    }

    // Die Pannenhilfe nutzt den vorhandenen Rücksetzpunkt. Fahrfähige Autos
    // behalten beim Zurücksetzen ihre Dellen und werden in der Garage repariert.
    private void RepairWreck()
    {
        if (vehicleDamage && vehicleDamage.isDestroyed) vehicleDamage.RepairAll();
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive || NeonPauseMenu.IsPaused || NeonWorldLoading.IsLoading) return;
        if (car == null || (tuning != null && tuning.ShopOpen)) return;
        EnsureStyles();
        if (!NeonFirstDrive.ShowingOpening)
        {
            float scale=Mathf.Clamp(Screen.height/900f,.8f,1.25f);
            var control=new Rect(Screen.safeArea.xMax-124*scale,Screen.height-Screen.safeArea.yMax+12*scale,112*scale,24*scale);
            buttonStyle.fontSize=Mathf.RoundToInt(11*scale);
            DrawRounded(control,new Color(.05f,.10f,.11f,.78f),4*scale);
            string status=assists!=null&&(assists.EspActive||assists.TcsActive)?"Fahrhilfe aktiv":"Fahrhilfen";
            if(GUI.Button(control,ControlsOpen?"Schließen  ×":status+"  ›",buttonStyle))ControlsOpen=!ControlsOpen;
            if (ControlsOpen) { DrawResetButton(); DrawDriveAssists(); }
        }
        DrawDigitalDashboard();
    }

    private void EnsureStyles()
    {
        if (textStyle != null) return;
        textStyle = MakeStyle(FontStyle.Normal);
        numberStyle = MakeStyle(FontStyle.Bold);
        speedStyle = MakeStyle(FontStyle.Bold);
        buttonStyle = MakeStyle(FontStyle.Normal);
        odometerStyle = MakeStyle(FontStyle.Bold);
        buttonStyle.alignment = TextAnchor.MiddleCenter;
        buttonStyle.normal.background = null;
        buttonStyle.hover.background = null;
        buttonStyle.active.background = null;
        buttonStyle.focused.background = null;
        buttonStyle.normal.textColor = new Color(0.82f, 0.87f, 0.91f);
        buttonStyle.hover.textColor = Color.white;
        buttonStyle.active.textColor = AccentColor;
    }

    private static GUIStyle MakeStyle(FontStyle weight)
    {
        return new GUIStyle(GUI.skin.label) {
            fontStyle = weight,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(),
            margin = new RectOffset(),
            wordWrap = false,
            clipping = TextClipping.Clip
        };
    }

    private void DrawResetButton()
    {
        var race = GetComponent<NeonRidgeSession>();
        if (race != null && race.MenuOpen) return;
        var ring = GetComponent<NeonRingSession>();
        if (ring != null && ring.MenuOpen) return;
        var villa = GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) return;
        float scale = Mathf.Clamp(Screen.height / 720f, 0.8f, 1.5f);
        Rect bounds = new Rect(22f * scale, 22f * scale, 164f * scale, 32f * scale);
        bool hovering = bounds.Contains(Event.current.mousePosition);
        DrawRounded(bounds, hovering ? new Color(0.10f, 0.14f, 0.18f, 0.96f) : new Color(0.059f, 0.078f, 0.106f, 0.9f), 6f * scale);
        buttonStyle.fontSize = Mathf.RoundToInt(12f * scale);
        string label = Input.touchSupported ? "Zurücksetzen" : "Reset  [" + NeonInputBindings.Label(NeonInputBindings.Action.Reset) + "]";
        if (vehicleDamage && vehicleDamage.isDestroyed) label = "Pannenhilfe";
        if (GUI.Button(bounds, label, buttonStyle)) ResetCar();
    }

    private void DrawDriveAssists()
    {
        // The assists may be added by the car controller after this HUD's Awake.
        if (assists == null) assists = GetComponent<VehicleAssistSystem>();
        if (assists == null) return;

        float scale = Mathf.Clamp(Screen.height / 720f, 0.8f, 1.5f);
        float x = 22f * scale;
        float y = 102f * scale;
        float width = 164f * scale;
        bool previousEnabled = GUI.enabled;
        var race = GetComponent<NeonRidgeSession>();
        var ring = GetComponent<NeonRingSession>();
        GUI.enabled = previousEnabled && !NeonPauseMenu.IsPaused && (race == null || !race.MenuOpen) && (ring == null || !ring.MenuOpen);
        Rect both = new Rect(x, y, width, 28f * scale);
        if (DrawAssistButton(both, "Fahrhilfen [" + NeonInputBindings.Label(NeonInputBindings.Action.Assist) + "]",
            assists.EspEnabled || assists.TcsEnabled, false, scale)) assists.CycleMode();

        float half = 80f * scale;
        if (DrawAssistButton(new Rect(x, y + 34f * scale, half, 32f * scale),
            "ESP " + AssistState(assists.EspEnabled, assists.EspActive), assists.EspEnabled, assists.EspActive, scale))
            assists.SetEspEnabled(!assists.EspEnabled);
        if (DrawAssistButton(new Rect(x + 84f * scale, y + 34f * scale, half, 32f * scale),
            "TCS " + AssistState(assists.TcsEnabled, assists.TcsActive), assists.TcsEnabled, assists.TcsActive, scale))
            assists.SetTcsEnabled(!assists.TcsEnabled);
        if (DrawAssistButton(new Rect(x, y + 72f * scale, width, 28f * scale),
            "ABS " + (car.absEnabled ? "AN" : "AUS"), car.absEnabled, false, scale))
            car.absEnabled = !car.absEnabled;
        GUI.enabled = previousEnabled;

        if (!Input.touchSupported)
            Text(new Rect(x, y + 107f * scale, width, 22f * scale), "Handbremse [" + NeonInputBindings.Label(NeonInputBindings.Action.Handbrake) + "]", textStyle, 10f * scale, WhiteColor, TextAnchor.MiddleCenter);
    }

    private static string AssistState(bool enabled, bool intervening)
    {
        return !enabled ? "AUS" : intervening ? "REGELT" : "AN";
    }

    private bool DrawAssistButton(Rect bounds, string label, bool enabled, bool intervening, float scale)
    {
        bool hovering = bounds.Contains(Event.current.mousePosition);
        DrawRounded(bounds, hovering ? new Color(0.10f, 0.14f, 0.18f, 0.96f) : new Color(0.059f, 0.078f, 0.106f, 0.9f), 6f * scale);
        Color previous = buttonStyle.normal.textColor;
        buttonStyle.normal.textColor = !enabled ? MutedColor : intervening ? new Color(1f, .72f, .27f) : AccentColor;
        buttonStyle.fontSize = Mathf.RoundToInt(10f * scale);
        bool pressed = GUI.Button(bounds, label, buttonStyle);
        buttonStyle.normal.textColor = previous;
        return pressed;
    }

    private void DrawDigitalDashboard()
    {
        // These instruments have no IMGUI controls. Layout/input events must
        // still reach the reset/assist buttons above, but need no dial math,
        // matrix changes or temporary text for pixels that are not painted.
        if(Event.current.type!=EventType.Repaint&&!legacyDashboardEvents)return;
        if(!ProfileDashboard){DrawDigitalDashboardCore();return;}
        long started=System.Diagnostics.Stopwatch.GetTimestamp();
        try{DrawDigitalDashboardCore();}
        finally
        {
            DashboardTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-started;
            DashboardCalls++;
            if(Event.current.type==EventType.Repaint)DashboardRepaintCalls++;
        }
    }

    private void DrawDigitalDashboardCore()
    {
        Rect bounds = DashboardRect(car);
        if (bounds.width <= 0f) return;
        float scale = bounds.width / 340f;
        Vector2 center = new Vector2(bounds.x + 228f * scale, bounds.y + 112f * scale);
        Color cyan = new Color(0.18f, 0.92f, 0.98f);
        Color white = new Color(0.92f, 0.97f, 1f);
        Color red = new Color(0.94f, 0.12f, 0.16f);

        // Tachometer arc and redline follow the reference while reflecting real engine RPM.
        int maximum = Mathf.Max(10, Mathf.CeilToInt(car.MaxEngineRpm / 1000f));
        for (int step = 0; step <= maximum * 2; step++)
        {
            float value = step * 0.5f;
            Vector2 direction = DialDirection(value / maximum);
            bool major = step % 2 == 0;
            Color color = value * 1000f >= car.MaxEngineRpm ? red : cyan;
            DrawInstrumentLine(center + direction * (major ? 84f : 90f) * scale,
                center + direction * 101f * scale, (major ? 2.5f : 1.5f) * scale, color);
            if (major)
            {
                Vector2 label = center + direction * 70f * scale;
                InstrumentText(new Rect(label.x - 13f * scale, label.y - 9f * scale, 26f * scale, 18f * scale),
                    (step / 2).ToString(), numberStyle, 14f * scale, color);
            }
        }
        InstrumentText(new Rect(center.x - 26f * scale, center.y - 44f * scale, 52f * scale, 25f * scale),
            "RPM\nx1000", numberStyle, 10f * scale, cyan);
        DrawNeedle(center, 94f * scale, car.EngineRpm / (maximum * 1000f), red, scale);
        InstrumentText(new Rect(center.x - 22f * scale, center.y + 15f * scale, 44f * scale, 26f * scale),
            car.GearLabel, numberStyle, 22f * scale, red);
        InstrumentText(new Rect(center.x - 30f * scale, center.y + 38f * scale, 60f * scale, 16f * scale),
            (car.ManualTransmission ? "MANUELL [" : "AUTO [") + NeonInputBindings.Label(NeonInputBindings.Action.Transmission) + "]", textStyle, 9f * scale, white);

        Rect speed = new Rect(center.x - 52f * scale, bounds.y + 190f * scale, 104f * scale, 39f * scale);
        DrawRounded(speed, new Color(0.9f, 0.94f, 0.96f, 0.95f), 5f * scale);
        InstrumentText(speed, Mathf.RoundToInt(car.SpeedKmh).ToString("000"), speedStyle, 29f * scale, new Color(0.08f, 0.14f, 0.19f));
        InstrumentText(new Rect(speed.x, speed.yMax, speed.width, 17f * scale), "KM/H", numberStyle, 12f * scale, cyan);
        if (odometer == null) odometer = GetComponent<NeonVehicleOdometer>();
        DrawOdometer(new Rect(center.x - 54f * scale, speed.yMax + 22f * scale, 108f * scale, 22f * scale), scale);

        Vector2 nitroCenter = new Vector2(bounds.x + 54f * scale, bounds.y + 78f * scale);
        DrawSmallGauge(nitroCenter, 42f * scale, nitro != null ? nitro.Charge01 : 0f, "N₂O", cyan, white, red, scale);
        InstrumentText(new Rect(nitroCenter.x - 50f * scale, nitroCenter.y + 24f * scale, 100f * scale, 16f * scale),
            nitro != null && nitro.IsBoosting ? "AKTIV" : Mathf.RoundToInt((nitro != null ? nitro.Charge01 : 0f) * 100f) + "%", textStyle, 8f * scale, white);
        Vector2 boostCenter = new Vector2(bounds.x + 54f * scale, bounds.y + 184f * scale);
        DrawSmallGauge(boostCenter, 39f * scale, displayedBoost, "BOOST", cyan, white, red, scale);
    }

    private void DrawOdometer(Rect bounds, float scale)
    {
        // TDU-style mechanical counter: one narrow, framed row of digit drums
        // directly below KM/H. The lighter final drum reads tenths of a km.
        DrawRounded(new Rect(bounds.x + scale, bounds.y + 2f * scale, bounds.width, bounds.height), new Color(0f, 0f, 0f, .7f), 4f * scale);
        DrawRounded(bounds, new Color(.10f, .29f, .35f, .98f), 3f * scale);
        Rect inset = new Rect(bounds.x + 2f * scale, bounds.y + 2f * scale, bounds.width - 4f * scale, bounds.height - 4f * scale);
        DrawRounded(inset, new Color(.02f, .05f, .075f, 1f), 2f * scale);
        double kilometres = odometer != null ? odometer.TotalKilometres : 0d;
        string digits = System.Math.Floor(System.Math.Max(0d, kilometres) * 10d).ToString("0000000", System.Globalization.CultureInfo.InvariantCulture);
        float gap = scale, decimalGap = 2f * scale;
        float cellWidth = (inset.width - 4f * scale - gap * (digits.Length - 1) - decimalGap) / digits.Length;
        float x = inset.x + 2f * scale;
        for (int i = 0; i < digits.Length; i++)
        {
            bool tenths = i == digits.Length - 1;
            if (tenths) x += decimalGap;
            Rect cell = new Rect(x, inset.y + scale, cellWidth, inset.height - 2f * scale);
            Color face = tenths ? new Color(.90f, .94f, .96f) : new Color(.055f, .10f, .13f);
            DrawRounded(cell, face, scale);
            // Top and bottom shading suggest the curve of the little drums.
            DrawRounded(new Rect(cell.x, cell.y, cell.width, 3f * scale), tenths ? new Color(.73f, .83f, .88f) : new Color(.03f, .065f, .085f), scale);
            DrawRounded(new Rect(cell.x, cell.yMax - 2f * scale, cell.width, 2f * scale), tenths ? new Color(.80f, .88f, .92f) : new Color(.07f, .13f, .17f), scale);
            Text(cell, digits[i].ToString(), odometerStyle, 15f * scale, tenths ? new Color(.08f, .14f, .19f) : new Color(.92f, .97f, 1f), TextAnchor.MiddleCenter);
            x += cellWidth + gap;
        }
        // A fine highlight on the rim keeps the counter readable over roads.
        DrawRounded(new Rect(bounds.x + 3f * scale, bounds.y, bounds.width - 6f * scale, scale), new Color(.18f, .92f, .98f, .85f), scale);
    }

    private static Vector2 DialDirection(float value)
    {
        float angle = Mathf.Lerp(210f, -30f, Mathf.Clamp01(value)) * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle));
    }

    private static void DrawNeedle(Vector2 center, float length, float value, Color color, float scale)
    {
        Vector2 direction = DialDirection(value);
        DrawInstrumentLine(center - direction * 7f * scale, center + direction * length, 3f * scale, color);
    }

    private void DrawSmallGauge(Vector2 center, float radius, float value, string label, Color accent, Color white, Color red, float scale)
    {
        // Segmented arc stays visible against both dark and bright scenery.
        const int segments = 24;
        for (int i = 0; i < segments; i++)
        {
            Vector2 a = center + DialDirection((float)i / segments) * radius;
            Vector2 b = center + DialDirection((float)(i + 0.86f) / segments) * radius;
            DrawInstrumentLine(a, b, 3f * scale, i < segments * Mathf.Clamp01(value) ? accent : white);
        }
        DrawNeedle(center, radius * 0.82f, value, red, scale);
        InstrumentText(new Rect(center.x - 36f * scale, center.y + 7f * scale, 72f * scale, 19f * scale), label, numberStyle, 12f * scale, accent);
    }

    // Reserve the lower left for the open-world map; preserve other scene layouts.
    public static Rect DashboardRect(PrototypeCarController controller)
    {
        Rect safe = Screen.safeArea;
        const float margin = 18f;
        const float gap = 12f;
        float bottomReserve = 0f;
        if (controller != null && controller.showTouchControls && Input.touchSupported)
        {
            float touchSize = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * 0.14f, 48f, 110f);
            bottomReserve = touchSize * 2f + touchSize * 0.16f * 3f;
        }
        bool leftMinimap = controller != null && controller.gameObject.scene.path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity" && NeonWorldMap.MinimapVisibleFor(controller);
        float left = safe.xMin + margin;
        float bottom = Screen.height - safe.yMin - margin - bottomReserve;
        float controlsScale = Mathf.Clamp(Screen.height / 720f, 0.8f, 1.5f);
        float controlsBottom = (leftMinimap ? 231f : 199f) * controlsScale;
        float topLimit = Mathf.Max(Screen.height - safe.yMax + margin, controlsBottom + gap);
        float minimapSize = leftMinimap ? Mathf.Clamp(Screen.height * .23f, 150f, 220f) : Mathf.Clamp(Screen.height * .22f, 135f, 190f);
        float availableWidth = leftMinimap
            ? Mathf.Max(0f, safe.xMax - margin - left - minimapSize - gap)
            : Mathf.Min(safe.xMax - margin - left, Screen.width - minimapSize - 18f - gap - left);
        float availableHeight = bottom - topLimit;
        float scale = Mathf.Min(Mathf.Clamp(Screen.height / 1050f, 0.55f, 1.10f),
            Mathf.Min(Mathf.Max(0f, availableWidth) / 340f, Mathf.Max(0f, availableHeight) / 280f));
        float width = 340f * scale;
        float height = 280f * scale;
        return new Rect(leftMinimap ? safe.xMax - margin - width : left, bottom - height, width, height);
    }

    // The small N2O gauge doubles as the touch control on mobile devices.
    public static Rect NitroTouchRect(PrototypeCarController controller)
    {
        Rect bounds = DashboardRect(controller);
        float scale = bounds.width / 340f;
        return new Rect(bounds.x + 6f * scale, bounds.y + 30f * scale, 96f * scale, 96f * scale);
    }

    private static void InstrumentText(Rect bounds, string value, GUIStyle style, float size, Color color)
    {
        // A subtle shadow keeps the transparent dial legible over bright roads.
        Rect shadow = new Rect(bounds.x + 1f, bounds.y + 1f, bounds.width, bounds.height);
        Text(shadow, value, style, size, new Color(0f, 0f, 0f, 0.8f), TextAnchor.MiddleCenter);
        Text(bounds, value, style, size, color, TextAnchor.MiddleCenter);
    }

    private static void DrawInstrumentLine(Vector2 from, Vector2 to, float width, Color color)
    {
        Matrix4x4 originalMatrix = GUI.matrix;
        Color originalColor = GUI.color;
        Vector2 delta = to - from;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, from);
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(from.x, from.y - width * 0.5f + 1f, delta.magnitude, width + 1f), Texture2D.whiteTexture);
        GUI.color = color;
        GUI.DrawTexture(new Rect(from.x, from.y - width * 0.5f, delta.magnitude, width), Texture2D.whiteTexture);
        GUI.color = originalColor;
        GUI.matrix = originalMatrix;
    }

    private static void Text(Rect bounds, string value, GUIStyle style, float size, Color color, TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        style.fontSize = Mathf.Max(8, Mathf.RoundToInt(size));
        style.normal.textColor = color;
        style.alignment = alignment;
        GUI.Label(bounds, value, style);
    }

    private static void DrawRounded(Rect bounds, Color color, float radius)
    {
        GUI.DrawTexture(bounds, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);
    }
}
