using System.Collections.Generic;
using UnityEngine;

// IMGUI presentation in the layout of a classic open-world garage menu:
// glossy single pill buttons bottom left with a round back control, a slim
// translucent data panel with a curved edge on the right, a name ribbon with
// class badge, orange-red rating bars with small number fields and small
// line icons. Authored on a 1920x1080 canvas and drawn in real screen pixels
// (sharp at 1440p/4K). All graphics come from NeonShowroomArt.
public sealed partial class NeonGarageShowroom
{
    private static readonly Color Ink = new Color(.97f, .97f, .97f);
    private static readonly Color Soft = new Color(.80f, .82f, .85f);
    private static readonly Color Faint = new Color(.52f, .54f, .57f);
    private static readonly Color Warm = new Color(1f, .52f, .18f);
    private static readonly Color Good = new Color(.36f, .86f, .32f);
    private static readonly Color Bad = new Color(.92f, .20f, .16f);

    private float s = 1f, vw = 1920f, alpha = 1f;
    private Font fontRegular, fontLight, fontBold;
    private GUIStyle text;
    private readonly List<Rect> panels = new List<Rect>();
    private readonly float[] barShown = new float[3];
    private Vector2 lastMouse, lastMouseVirtual;
    private string drawnId;
    private float drawnSwitch;

    private bool PointerOverPanel(Vector3 mouse)
    {
        Vector2 gui = new Vector2(mouse.x, Screen.height - mouse.y);
        foreach (Rect r in panels) if (r.Contains(gui)) return true;
        return false;
    }

    private void OnGUI()
    {
        bool fading = !open && !near && Time.unscaledTime - closedAt < .3f && vehicleId != null;
        if (!open && !near && !fading) { panels.Clear(); return; }
        if (NeonDroneMode.IsActive || NeonPauseMenu.IsPaused || selection == null) return;
        if (HidesGarageHud) QuietSkinFromGui();
        Init();
        s = Mathf.Min(Screen.height / 1080f, Screen.width / 1500f);
        vw = Screen.width / s;
        float now = Time.unscaledTime;
        alpha = Interactive ? Ease((now - openedAt) / .3f) : 1f - Ease((now - closedAt) / .25f);
        bool wasEnabled = GUI.enabled;
        GUI.enabled = Interactive;
        if (Event.current.type == EventType.Repaint) panels.Clear();
        if (drawnId != vehicleId || drawnSwitch != switchedAt)
        {
            drawnId = vehicleId; drawnSwitch = switchedAt;
            for (int i = 0; i < barShown.Length; i++) barShown[i] = 0f;
        }
        Vector2 mouse = Event.current.mousePosition;
        lastMouseVirtual = mouse / s;
        var snap = Data(vehicleId);
        bool interiorView = open && rig != null && rig.CurrentView == NeonGarageShowroomCamera.View.Interior;
        Ribbon(snap, now);
        if (!interiorView)
        {
            if (comparing && compareId != null) ComparePanel(snap, Data(compareId));
            else if (detail) DetailPanel(snap);
            else SummaryPanel(snap, now);
        }
        Menu(mouse);
        if (open) ViewChips();
        Toast(now);
        if (Event.current.type == EventType.Repaint) lastMouse = mouse;
        GUI.enabled = wasEnabled;
    }

    // ---------------- name ribbon + class badge (top right) ----------------
    private void Ribbon(NeonVehicleSpecSheet.Snapshot snap, float now)
    {
        var series = snap != null ? snap.Series : NeonVehicleSpecSheet.SeriesFor(vehicleId);
        float slide = (1f - Ease((now - switchedAt) / .35f)) * 40f + (1f - alpha) * 60f;
        Rect ribbon = new Rect(vw - 900 + slide, 74, 900, 72);
        Tex(ribbon, NeonShowroomArt.Get("ribbon"), Color.white);
        string name = string.IsNullOrEmpty(series.Maker) ? series.Model : series.Maker + " " + series.Model;
        Label(new Rect(ribbon.x + 60, ribbon.y, ribbon.width - 290, ribbon.height), name, fontBold, 30, Ink, TextAnchor.MiddleRight);
        // Class badge: letter large, performance index small.
        Rect badge = new Rect(vw - 214 + slide, 80, 90, 60);
        Gloss(badge, "badge", 8f);
        string cls = snap != null && snap.Valid ? NeonVehiclePerformance.ClassForPI(snap.PI) : "–";
        Label(new Rect(badge.x + 6, badge.y, 46, badge.height), cls, fontBold, 34, Ink, TextAnchor.MiddleCenter);
        Label(new Rect(badge.x + 46, badge.y + 22, 40, 32), snap != null && snap.Valid ? snap.PI.ToString() : "", fontBold, 17, Ink, TextAnchor.MiddleCenter);
        // Small vehicle symbol next to the badge (orange = active car).
        bool active = vehicleId == selection.ActiveVehicleId;
        Rect icon = new Rect(vw - 112 + slide, 84, 52, 52);
        Gloss(icon, "pill", 8f);
        Icon(new Rect(icon.x + 8, icon.y + 8, 36, 36), "body", active ? Warm : Soft);
    }

    // ---------------- slim data panel (right) ----------------
    private Rect PanelRect(float width, float height) => new Rect(vw - 110 - width + (1f - alpha) * 70f, 170, width, height);

    private void Panel(Rect r)
    {
        if (Event.current.type == EventType.Repaint) panels.Add(ToScreen(r));
        Tex(r, NeonShowroomArt.Get("panel"), Color.white);
    }

    private void SummaryPanel(NeonVehicleSpecSheet.Snapshot snap, float now)
    {
        Rect p = PanelRect(470, 740);
        Panel(p);
        if (snap == null || !snap.Valid) { Label(new Rect(p.x + 70, p.y + 40, 380, 40), "Fahrzeugdaten nicht verfügbar", fontRegular, 20, Soft, TextAnchor.MiddleLeft); return; }
        float fade = Ease((now - switchedAt) / .35f);
        float x = p.x + 64, w = p.width - 100;
        RatingBar(0, x, p.y + 30, w, "Beschleunigung", snap.Acceleration01, fade);
        RatingBar(1, x, p.y + 118, w, "Geschwindigkeit", snap.Speed01, fade);
        RatingBar(2, x, p.y + 206, w, "Bremsleistung", snap.Braking01, fade);
        Label(new Rect(x, p.y + 290, w, 26), snap.Tuned ? "Getunt  ·  Serie " + snap.StockClassLabel : "Serienzustand", fontRegular, 17, Faint, TextAnchor.MiddleCenter);
        Divider(p.x + 40, p.y + 330, p.width - 60);
        Figure(x + 10, p.y + 350, "speed", NeonVehicleSpecSheet.Number(snap.TopSpeedKmh, "0") + " km/h", "Höchstgeschw.");
        Figure(x + 10, p.y + 420, "time", NeonVehicleSpecSheet.Number(snap.ZeroTo100, "0.00") + " s", "0–100 km/h");
        Figure(x + 10, p.y + 490, "power", NeonVehicleSpecSheet.Number(snap.PowerPS, "0") + " PS", "Leistung");
        Divider(p.x + 40, p.y + 568, p.width - 60);
        // Small function symbols with availability marks.
        bool bodyOk = IsAvailable(Item.Doors, out _) || IsAvailable(Item.Hood, out _) || IsAvailable(Item.Boot, out _);
        Symbol(new Rect(x + 40, p.y + 590, 72, 72), "body", bodyOk, Item.BodyMenu);
        Symbol(new Rect(x + 140, p.y + 590, 72, 72), "wrench", IsAvailable(Item.TuningShop, out _), Item.TuningShop);
        Symbol(new Rect(x + 240, p.y + 590, 72, 72), "coin", IsAvailable(Item.Sell, out _), Item.Sell);
        Label(new Rect(x + 240, p.y + 590, 72, 72), "€", fontBold, 26, Ink, TextAnchor.MiddleCenter);
        var odometer = car != null ? car.GetComponent<NeonVehicleOdometer>() : null;
        string km = NeonVehicleOdometer.FormatKilometres(odometer != null ? odometer.KilometresFor(vehicleId) : 0d);
        Rect odo = new Rect(x + 70, p.y + 682, 220, 36);
        Round(odo, new Color(.03f, .03f, .035f), .85f, 5f);
        Border(odo, new Color(.6f, .62f, .65f, .55f), 5f);
        Label(odo, km, fontBold, 20, new Color(.92f, .93f, .95f), TextAnchor.MiddleCenter, 1.5f);
    }

    private void RatingBar(int index, float x, float y, float w, string name, float value, float fade)
    {
        if (Event.current.type == EventType.Repaint)
            barShown[index] = Mathf.Lerp(barShown[index], value * fade, 1f - Mathf.Exp(-7f * Time.unscaledDeltaTime));
        Label(new Rect(x + 90, y, w - 90, 30), name, fontRegular, 21, Ink, TextAnchor.MiddleRight);
        Rect track = new Rect(x + 70, y + 42, w - 70, 20);
        Tex(track, NeonShowroomArt.Get("bar-track"), Color.white, 4f);
        float fill = Mathf.Max(.03f, barShown[index]);
        Rect filled = new Rect(track.x + 2, track.y + 2, (track.width - 4) * fill, track.height - 4);
        Tex(filled, NeonShowroomArt.Get("bar-fill"), Color.white, 3f);
        Fill(new Rect(filled.x + 3, filled.y + 1, Mathf.Max(0f, filled.width - 6), 2), new Color(1f, .85f, .6f, .55f));
        Border(track, new Color(.65f, .66f, .70f, .45f), 4f);
        // Small number field overlapping the bar start.
        Rect number = new Rect(x, y + 36, 80, 32);
        Gloss(number, "number", 7f);
        Label(number, Mathf.RoundToInt(value * 100f).ToString(), fontBold, 21, Ink, TextAnchor.MiddleCenter);
    }

    private void Figure(float x, float y, string icon, string value, string caption)
    {
        Icon(new Rect(x, y + 4, 46, 46), icon, Soft);
        Label(new Rect(x + 66, y, 220, 54), value, fontBold, 29, Ink, TextAnchor.MiddleLeft);
        Label(new Rect(x + 196, y, 170, 54), caption, fontRegular, 16, Faint, TextAnchor.MiddleRight);
    }

    private void Symbol(Rect r, string icon, bool ok, Item target)
    {
        bool over = r.Contains(lastMouseVirtual);
        Gloss(r, over ? "pill-hover" : "pill", 9f);
        Icon(new Rect(r.x + 14, r.y + 14, r.width - 28, r.height - 28), icon, Ink);
        Rect mark = new Rect(r.xMax - 22, r.y - 8, 30, 30);
        Icon(mark, "dot", ok ? Good : Bad);
        Icon(new Rect(mark.x + 5, mark.y + 5, 20, 20), ok ? "check" : "minus", Ink);
        if (Interactive && GUI.Button(ToScreen(r), GUIContent.none, GUIStyle.none)) Activate(target);
    }

    // ---------------- detail data page ----------------
    private void DetailPanel(NeonVehicleSpecSheet.Snapshot snap)
    {
        Rect p = PanelRect(780, 700);
        Panel(p);
        if (snap == null || !snap.Valid) { Label(new Rect(p.x + 90, p.y + 40, 500, 40), "Fahrzeugdaten nicht verfügbar", fontRegular, 20, Soft, TextAnchor.MiddleLeft); return; }
        var series = snap.Series;
        float x = p.x + 110, w = p.width - 150;

        Section(x, p.y + 26, w, "Fahrwerk");
        Icon(new Rect(x + 150, p.y + 92, 56, 56), "tyre", Soft);
        Label(new Rect(x - 10, p.y + 74, 150, 30), NeonVehicleSpecSheet.OrUnknown(series.TyresFront), fontRegular, 19, Ink, TextAnchor.MiddleRight);
        Label(new Rect(x - 10, p.y + 136, 150, 30), NeonVehicleSpecSheet.OrUnknown(series.TyresRear), fontRegular, 19, Ink, TextAnchor.MiddleRight);
        Drivetrain(new Rect(x + 238, p.y + 62, 70, 120), snap.Awd);
        Icon(new Rect(x + 340, p.y + 92, 56, 56), "brake", Soft);
        Label(new Rect(x + 410, p.y + 74, 260, 30), series.Brakes ?? "Innenbelüftete Scheiben", fontRegular, 19, Ink, TextAnchor.MiddleLeft);
        Label(new Rect(x + 410, p.y + 106, 260, 30), NeonVehicleSpecSheet.Drivetrain(snap.Awd), fontRegular, 19, Ink, TextAnchor.MiddleLeft);
        Label(new Rect(x + 410, p.y + 138, 260, 30), NeonVehicleSpecSheet.Number(snap.BrakingG, "0.00") + " g Verzögerung", fontRegular, 17, Faint, TextAnchor.MiddleLeft);

        float half = (w - 30) / 2f, sy = p.y + 220;
        Section(x, sy, half, "Motor");
        Icon(new Rect(x, sy + 58, 54, 54), "engine", Soft);
        Label(new Rect(x + 70, sy + 50, half - 70, 30), NeonVehicleSpecSheet.Displacement(series), fontRegular, 20, Ink, TextAnchor.MiddleLeft);
        Label(new Rect(x + 70, sy + 80, half - 70, 30), NeonVehicleSpecSheet.Engine(series, snap), fontRegular, 20, Ink, TextAnchor.MiddleLeft);
        Label(new Rect(x, sy + 140, half, 26), "Max. Drehmoment", fontRegular, 17, Faint, TextAnchor.MiddleLeft);
        Label(new Rect(x, sy + 164, half, 30), NeonVehicleSpecSheet.Number(snap.TorqueNm, "0") + " Nm" + Rpm(snap.TorqueRpm), fontRegular, 20, Ink, TextAnchor.MiddleLeft);
        Label(new Rect(x, sy + 204, half, 26), "Max. Leistung", fontRegular, 17, Faint, TextAnchor.MiddleLeft);
        Label(new Rect(x, sy + 228, half, 30), NeonVehicleSpecSheet.Number(snap.PowerPS, "0") + " PS" + Rpm(snap.PowerRpm), fontRegular, 20, Ink, TextAnchor.MiddleLeft);

        float rx = x + half + 30;
        Section(rx, sy, half, "Leistung");
        Icon(new Rect(rx, sy + 58, 54, 54), "gearbox", Soft);
        Label(new Rect(rx + 70, sy + 50, half - 70, 30), NeonVehicleSpecSheet.OrUnknown(Short(series.Gearbox)), fontRegular, 20, Ink, TextAnchor.MiddleLeft);
        Label(new Rect(rx + 70, sy + 80, half - 70, 30), snap.Gears + " Gänge", fontRegular, 20, Ink, TextAnchor.MiddleLeft);
        Icon(new Rect(rx, sy + 140, 48, 48), "speed", Soft);
        Label(new Rect(rx + 70, sy + 140, half - 70, 48), NeonVehicleSpecSheet.Number(snap.TopSpeedKmh, "0") + " km/h", fontRegular, 22, Ink, TextAnchor.MiddleLeft);
        Icon(new Rect(rx, sy + 202, 48, 48), "time", Soft);
        Label(new Rect(rx + 70, sy + 202, half - 70, 48), NeonVehicleSpecSheet.Number(snap.ZeroTo100, "0.00") + " s (0–100)", fontRegular, 22, Ink, TextAnchor.MiddleLeft);

        float by = p.y + 540;
        Divider(p.x + 70, by, p.width - 100);
        float third = w / 3f;
        Bottom(x, by + 26, "weight", NeonVehicleSpecSheet.Number(snap.MassKg, "#,0") + " kg");
        Bottom(x + third, by + 26, "power", NeonVehicleSpecSheet.Number(snap.PowerPS, "0") + " PS");
        Bottom(x + third * 2, by + 26, "ratio", NeonVehicleSpecSheet.Number(snap.KgPerPS, "0.00") + " kg/PS");
        Label(new Rect(x, by + 110, w, 30), snap.Tuned ? "Werte inkl. Tuning  ·  Serie " + snap.StockClassLabel + "  ·  " + snap.InstalledParts + " Teile verbaut" : "Serienzustand", fontRegular, 16, Faint, TextAnchor.MiddleLeft);
    }

    private void Section(float x, float y, float w, string title)
    {
        Label(new Rect(x, y, w, 34), title, fontBold, 23, Ink, TextAnchor.MiddleLeft);
        Fill(new Rect(x, y + 36, w, 1), new Color(1f, 1f, 1f, .18f));
    }

    private void Bottom(float x, float y, string icon, string value)
    {
        Icon(new Rect(x, y, 42, 42), icon, Soft);
        Label(new Rect(x + 54, y - 2, 200, 46), value, fontRegular, 22, Ink, TextAnchor.MiddleLeft);
    }

    // Top-view drivetrain schematic: the driven wheels are highlighted.
    private void Drivetrain(Rect r, bool awd)
    {
        Round(new Rect(r.x + 14, r.y, r.width - 28, r.height), new Color(.85f, .87f, .9f), .85f, 14f);
        Round(new Rect(r.x + 22, r.y + 30, r.width - 44, r.height - 64), new Color(.25f, .27f, .30f), .9f, 6f);
        Color free = new Color(.55f, .57f, .6f);
        foreach (float wx in new[] { r.x, r.xMax - 14 })
        {
            Round(new Rect(wx, r.y + 14, 14, 28), awd ? Warm : free, 1f, 3f);
            Round(new Rect(wx, r.yMax - 42, 14, 28), Warm, 1f, 3f);
        }
        Fill(new Rect(r.center.x - 2, r.y + 40, 4, r.height - 66), new Color(1f, .55f, .2f, .9f));
    }

    // ---------------- comparison ----------------
    private void ComparePanel(NeonVehicleSpecSheet.Snapshot a, NeonVehicleSpecSheet.Snapshot b)
    {
        Rect p = PanelRect(640, 740);
        Panel(p);
        if (a == null || b == null || !a.Valid || !b.Valid) { Label(new Rect(p.x + 90, p.y + 40, 460, 40), "Vergleich nicht verfügbar", fontRegular, 20, Soft, TextAnchor.MiddleLeft); return; }
        float x = p.x + 90, w = p.width - 120, col = (w - 190) / 2f;
        Section(x, p.y + 24, w, "Vergleich");
        Label(new Rect(x + 190, p.y + 70, col, 50), NeonVehicleSpecSheet.SeriesFor(a.Id).Model, fontBold, 19, Ink, TextAnchor.MiddleLeft, 0f, true);
        Rect partner = new Rect(x + 190 + col, p.y + 70, col, 50);
        Label(partner, "‹ " + NeonVehicleSpecSheet.SeriesFor(b.Id).Model + " ›", fontBold, 19, Warm, TextAnchor.MiddleLeft, 0f, true);
        if (Interactive && GUI.Button(ToScreen(partner), GUIContent.none, GUIStyle.none)) CycleCompare(1);
        float y = p.y + 130;
        Row(x, ref y, col, "Klasse", a.ClassLabel, b.ClassLabel, a.PI, b.PI, true);
        Row(x, ref y, col, "Beschleunigung", Mathf.RoundToInt(a.Acceleration01 * 100) + "", Mathf.RoundToInt(b.Acceleration01 * 100) + "", a.Acceleration01, b.Acceleration01, true);
        Row(x, ref y, col, "Geschwindigkeit", Mathf.RoundToInt(a.Speed01 * 100) + "", Mathf.RoundToInt(b.Speed01 * 100) + "", a.Speed01, b.Speed01, true);
        Row(x, ref y, col, "Bremsleistung", Mathf.RoundToInt(a.Braking01 * 100) + "", Mathf.RoundToInt(b.Braking01 * 100) + "", a.Braking01, b.Braking01, true);
        Row(x, ref y, col, "Leistung", NeonVehicleSpecSheet.Number(a.PowerPS, "0") + " PS", NeonVehicleSpecSheet.Number(b.PowerPS, "0") + " PS", a.PowerPS, b.PowerPS, true);
        Row(x, ref y, col, "Höchstgeschw.", NeonVehicleSpecSheet.Number(a.TopSpeedKmh, "0") + " km/h", NeonVehicleSpecSheet.Number(b.TopSpeedKmh, "0") + " km/h", a.TopSpeedKmh, b.TopSpeedKmh, true);
        Row(x, ref y, col, "0–100 km/h", NeonVehicleSpecSheet.Number(a.ZeroTo100, "0.00") + " s", NeonVehicleSpecSheet.Number(b.ZeroTo100, "0.00") + " s", a.ZeroTo100, b.ZeroTo100, false);
        Row(x, ref y, col, "Gewicht", NeonVehicleSpecSheet.Number(a.MassKg, "#,0") + " kg", NeonVehicleSpecSheet.Number(b.MassKg, "#,0") + " kg", a.MassKg, b.MassKg, false);
        Row(x, ref y, col, "Antrieb", a.Awd ? "Allrad" : "Hinterrad", b.Awd ? "Allrad" : "Hinterrad", 0, 0, true);
    }

    private void Row(float x, ref float y, float col, string name, string av, string bv, float a, float b, bool higherBetter)
    {
        Label(new Rect(x, y, 185, 40), name, fontRegular, 18, Soft, TextAnchor.MiddleLeft);
        Color ac = Ink;
        if (Mathf.Abs(a - b) > .0001f) ac = (a > b) == higherBetter ? Good : Bad;
        Label(new Rect(x + 190, y, col, 40), av, fontBold, 20, ac, TextAnchor.MiddleLeft);
        Label(new Rect(x + 190 + col, y, col, 40), bv, fontRegular, 20, Ink, TextAnchor.MiddleLeft);
        Fill(new Rect(x, y + 44, col * 2 + 190, 1), new Color(1f, 1f, 1f, .08f));
        y += 56;
    }

    // ---------------- menu (bottom left) ----------------
    private void Menu(Vector2 mouse)
    {
        Item[] items = Items;
        int buttons = items.Length - 1; // the last entry is the round back control
        float bw = 400, bh = 46, gap = 11;
        // Centred under the car, as in the reference layout.
        float x = (vw - bw) * .5f;
        float back = 1080 - 120 + (1f - alpha) * 40f;
        float top = back - 40 - buttons * (bh + gap);
        Rect box = new Rect(x - 22, top - 22, bw + 44, buttons * (bh + gap) + 33);
        Round(box, new Color(.06f, .065f, .075f), .50f, 12f);
        Border(box, new Color(.75f, .78f, .82f, .30f), 12f);
        if (Event.current.type == EventType.Repaint) panels.Add(ToScreen(box));
        bool moved = (mouse - lastMouse).sqrMagnitude > .5f;
        if (menu != 0) Label(new Rect(x, top - 64, bw, 34), "Karosserie", fontBold, 21, Soft, TextAnchor.MiddleLeft);

        for (int i = 0; i < buttons; i++)
        {
            Item item = items[i];
            Rect r = new Rect(x, top + i * (bh + gap), bw, bh);
            bool ok = IsAvailable(item, out _);
            bool isSelected = i == selected;
            bool over = ToScreen(r).Contains(mouse);
            if (open && moved && over) selected = i;
            string art = isSelected ? "pill-active" : !ok ? "pill-disabled" : over ? "pill-hover" : "pill";
            Gloss(r, art, 10f);
            Label(r, Title(item), isSelected ? fontBold : fontRegular, 22, ok ? Ink : Faint, TextAnchor.MiddleCenter);
            if (Interactive && GUI.Button(ToScreen(r), GUIContent.none, GUIStyle.none)) { selected = i; Activate(item); }
        }

        // Round back control under the buttons, selectable like an entry.
        int backIndex = items.Length - 1;
        Rect circle = new Rect(x + bw * .5f - 23, back - 16, 46, 46);
        Rect backHit = new Rect(circle.x - 40, circle.y, 126, 80);
        bool backSelected = selected == backIndex;
        bool backOver = ToScreen(backHit).Contains(mouse);
        if (open && moved && backOver) selected = backIndex;
        Gloss(circle, backSelected ? "pill-active" : backOver ? "pill-hover" : "pill", 23f);
        Icon(new Rect(circle.x + 9, circle.y + 9, 28, 28), "back", Ink);
        Label(new Rect(circle.x - 60, circle.yMax + 2, 166, 28), menu == 0 ? "Zurück" : "Hauptmenü", fontRegular, 19, backSelected ? Warm : Ink, TextAnchor.MiddleCenter);
        if (Interactive && GUI.Button(ToScreen(backHit), GUIContent.none, GUIStyle.none)) Back();

        // Honest reason for an unavailable entry, only while it is selected.
        if (selected < items.Length && !IsAvailable(items[selected], out string reason) && !string.IsNullOrEmpty(reason))
        {
            float width = Mathf.Min(560f, Measure(reason, fontRegular, 17) + 30f);
            Rect tip = new Rect(x - 22, box.y - 46 - (menu != 0 ? 44 : 0), width, 34);
            Round(tip, new Color(.06f, .065f, .075f), .70f, 8f);
            Label(tip, reason, fontRegular, 17, new Color(1f, .78f, .55f), TextAnchor.MiddleCenter);
        }
    }

    // ---------------- small camera chips (bottom right) ----------------
    private void ViewChips()
    {
        var views = new[] { NeonGarageShowroomCamera.View.Front, NeonGarageShowroomCamera.View.Rear, NeonGarageShowroomCamera.View.ThreeQuarter, NeonGarageShowroomCamera.View.Side, NeonGarageShowroomCamera.View.Interior };
        string[] names = { "Front", "Heck", "3/4", "Seite", "Innen" };
        float cw = 66, gap = 6, x = vw - 110 - (cw + gap) * views.Length, y = 1080 - 66;
        Icon(new Rect(x - 40, y + 3, 28, 28), "camera", Faint);
        for (int i = 0; i < views.Length; i++)
        {
            Rect c = new Rect(x + i * (cw + gap), y, cw, 34);
            bool on = rig != null && rig.CurrentView == views[i];
            bool ok = views[i] != NeonGarageShowroomCamera.View.Interior || IsAvailable(Item.Interior, out _);
            Gloss(c, on ? "pill-active" : "pill", 7f, on ? 1f : .6f);
            Label(c, (i + 1) + " " + names[i], fontRegular, 15, ok ? Ink : Faint, TextAnchor.MiddleCenter);
            if (Interactive && ok && GUI.Button(ToScreen(c), GUIContent.none, GUIStyle.none)) SetView(views[i]);
        }
    }

    private void Toast(float now)
    {
        if (notice == null || now > noticeUntil) return;
        float a = Mathf.Clamp01((noticeUntil - now) / .4f) * Mathf.Clamp01((now - (noticeUntil - 4.5f)) / .2f);
        float width = Mathf.Min(900f, Measure(notice, fontRegular, 20) + 60f);
        Rect r = new Rect((vw - width) * .5f, 30, width, 44);
        float saved = alpha; alpha *= a;
        Gloss(r, "pill", 10f, .95f);
        Label(r, notice, fontRegular, 20, Ink, TextAnchor.MiddleCenter);
        alpha = saved;
    }

    private string Title(Item item)
    {
        switch (item)
        {
            case Item.Drive: return "Fahren";
            case Item.Data: return detail ? "Übersicht" : "Fahrzeugdaten";
            case Item.Compare: return comparing ? "Vergleich beenden" : "Vergleichen";
            case Item.BodyMenu: return "Karosserie";
            case Item.Enter: return "Einsteigen";
            case Item.Interior: return rig != null && rig.CurrentView == NeonGarageShowroomCamera.View.Interior ? "Außenansicht" : "Innenraum ansehen";
            case Item.Doors: return workshop != null && workshop.DoorsOpen ? "Türen schließen" : "Türen öffnen";
            case Item.Hood: return workshop != null && workshop.HoodOpen ? "Motorhaube schließen" : "Motorhaube öffnen";
            case Item.Boot: return workshop != null && workshop.BootOpen ? "Kofferraum schließen" : "Kofferraum öffnen";
            case Item.TuningShop: return "Tuning & Anpassung";
            case Item.Sell: return "Fahrzeug verkaufen";
            default: return "Zurück";
        }
    }

    private static string Short(string gearbox)
    {
        if (string.IsNullOrEmpty(gearbox)) return null;
        int paren = gearbox.IndexOf('(');
        return paren > 0 ? gearbox.Substring(0, paren).Trim() : gearbox;
    }

    private static string Rpm(float rpm) => rpm > 0f ? " bei " + NeonVehicleSpecSheet.Number(rpm, "#,0") + "/min" : "";

    // ---------------- primitives ----------------
    private Rect ToScreen(Rect v) => new Rect(v.x * s, v.y * s, v.width * s, v.height * s);

    private void Gloss(Rect v, string art, float radius, float opacity = 1f)
    {
        Rect r = ToScreen(v);
        GUI.DrawTexture(r, NeonShowroomArt.Get(art), ScaleMode.StretchToFill, true, 0, new Color(1, 1, 1, alpha * opacity), 0, radius * s);
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(1, 1, 1, .26f * alpha * opacity), Mathf.Max(1f, s), radius * s);
    }

    private void Round(Rect v, Color c, float a, float radius)
    {
        GUI.DrawTexture(ToScreen(v), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(c.r, c.g, c.b, a * alpha), 0, radius * s);
    }

    private void Border(Rect v, Color c, float radius)
    {
        GUI.DrawTexture(ToScreen(v), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(c.r, c.g, c.b, c.a * alpha), Mathf.Max(1f, s), radius * s);
    }

    private void Fill(Rect v, Color c)
    {
        GUI.DrawTexture(ToScreen(v), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(c.r, c.g, c.b, c.a * alpha), 0, 0);
    }

    private void Divider(float x, float y, float w)
    {
        Fill(new Rect(x, y, w, 1), new Color(0f, 0f, 0f, .35f));
        Fill(new Rect(x, y + 1, w, 1), new Color(1f, 1f, 1f, .12f));
    }

    private void Tex(Rect v, Texture2D t, Color c, float radius = 0f)
    {
        if (t == null) return;
        GUI.DrawTexture(ToScreen(v), t, ScaleMode.StretchToFill, true, 0, new Color(c.r, c.g, c.b, c.a * alpha), 0, radius * s);
    }

    private void Icon(Rect v, string name, Color c) => Tex(v, NeonShowroomArt.Get(name), c);

    private void Label(Rect v, string value, Font font, int size, Color color, TextAnchor anchor, float tracking = 0f, bool wrap = false)
    {
        if (string.IsNullOrEmpty(value)) return;
        text.font = font; text.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * s)); text.alignment = anchor;
        text.wordWrap = wrap; text.clipping = wrap ? TextClipping.Clip : TextClipping.Overflow;
        Rect r = ToScreen(v);
        if (tracking <= 0f || wrap)
        {
            // Soft drop shadow keeps text legible on the glossy surfaces.
            text.normal.textColor = new Color(0f, 0f, 0f, .55f * alpha * color.a);
            GUI.Label(new Rect(r.x + 1.2f * s, r.y + 1.2f * s, r.width, r.height), value, text);
            text.normal.textColor = new Color(color.r, color.g, color.b, color.a * alpha);
            GUI.Label(r, value, text);
            return;
        }
        float spacing = tracking * s, total = 0f;
        var widths = new float[value.Length];
        for (int i = 0; i < value.Length; i++) { widths[i] = text.CalcSize(new GUIContent(value[i].ToString())).x; total += widths[i] + spacing; }
        total -= spacing;
        float px = anchor == TextAnchor.MiddleCenter ? r.center.x - total * .5f : anchor == TextAnchor.MiddleRight ? r.xMax - total : r.x;
        text.alignment = TextAnchor.MiddleLeft;
        text.normal.textColor = new Color(color.r, color.g, color.b, color.a * alpha);
        for (int i = 0; i < value.Length; i++) { GUI.Label(new Rect(px, r.y, widths[i] + 2f, r.height), value[i].ToString(), text); px += widths[i] + spacing; }
    }

    private float Measure(string value, Font font, int size)
    {
        text.font = font; text.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * s)); text.wordWrap = false;
        return text.CalcSize(new GUIContent(value)).x / s;
    }

    private static float Ease(float t) { t = Mathf.Clamp01(t); return 1f - Mathf.Pow(1f - t, 3f); }

    private void Init()
    {
        if (text != null) return;
        Font fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        fontRegular = Resources.Load<Font>("NeonWorkshopBarlowRegular") ?? fallback;
        fontLight = Resources.Load<Font>("NeonWorkshopBarlowLight") ?? fontRegular;
        fontBold = Resources.Load<Font>("NeonWorkshopBarlowSemiBold") ?? fontRegular;
        text = new GUIStyle { richText = false, padding = new RectOffset(0, 0, 0, 0) };
    }
}
