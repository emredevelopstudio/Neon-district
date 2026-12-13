using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Showroom overlay for the shared garage chassis. No scene setup is required.
[RequireComponent(typeof(PrototypeCarController))]
public sealed class GarageVehicleUI : MonoBehaviour
{
    private PrototypeCarController car;
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private GarageWorkshopInteractions workshop;
    private VehicleTuning tuning;
    private VillaGarageTransition transition;
    private NeonWorldMap map;
    private string vehicleId;
    private string notice;
    private float noticeUntil;
    private bool open;
    private bool releaseWalkingAfterUpdate;
    public bool IsOpen => open;
    public string SelectedVehicleId => open ? vehicleId : null;
    private int selectedAction;
    private GUIStyle title, subtitle, label, value, footnote, button, selectedButton, disabledButton;
    private GUIStyle glass, key, smallRight, section, caption;
    private Texture2D pixel;
    private readonly List<Texture2D> textures = new List<Texture2D>();
    private static readonly Color Orange = new Color(1f, .43f, .13f, 1f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null && car.GetComponent<GarageVehicleUI>() == null)
            car.gameObject.AddComponent<GarageVehicleUI>();
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
    }

    private void RefreshDependencies()
    {
        if (car == null) car = GetComponent<PrototypeCarController>();
        if (walker == null) walker = GetComponent<GarageFirstPerson>();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (workshop == null) workshop = GetComponent<GarageWorkshopInteractions>();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        if (transition == null) transition = GetComponent<VillaGarageTransition>();
        if (map == null) map = FindFirstObjectByType<NeonWorldMap>();
    }

    private void Update()
    {
        RefreshDependencies();
        bool usable = walker != null && walker.IsOnFoot && selection != null && selection.IsInside &&
                      !NeonPauseMenu.IsPaused && (map == null || !map.IsOpen) &&
                      (tuning == null || !tuning.ShopOpen);
        if (!usable)
        {
            if (open) Close();
            return;
        }

        if (open)
        {
            if (!walker.VehicleMenuOpen || !selection.IsVehicleReachable(vehicleId))
            {
                Close();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                // Keep the walking/menu lock until every Update has run: the
                // global pause menu also reads Escape in this same frame.
                open = false;
                vehicleId = null;
                releaseWalkingAfterUpdate = true;
                return;
            }
            if (!ActionAvailable(selectedAction)) MoveSelection(1);
            if (Input.GetKeyDown(KeyCode.UpArrow)) MoveSelection(-1);
            if (Input.GetKeyDown(KeyCode.DownArrow)) MoveSelection(1);
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) PerformAction(selectedAction);
            return;
        }

        if (Input.GetKeyDown(KeyCode.Tab)) walker.TryOpenAimedVehicle();
    }

    public bool TryOpen()
    {
        RefreshDependencies();
        if (selection == null || !selection.TryGetNearbyVehicle(out string id)) return false;
        return TryOpenTarget(id);
    }

    public bool TryOpenTarget(string id)
    {
        RefreshDependencies();
        if (open || walker == null || !walker.IsOnFoot || selection == null || !selection.IsInside ||
            NeonPauseMenu.IsPaused || (map != null && map.IsOpen) ||
            (transition != null && transition.IsDirectDrivePending) ||
            (tuning != null && tuning.ShopOpen) || !selection.IsVehicleReachable(id)) return false;
        // Opening a menu is only a preview; preserve the active vehicle and
        // saved selection until the player actually chooses an action.
        vehicleId = id;
        selectedAction = 0;
        open = true;
        walker.SetVehicleMenuOpen(true);
        if (!ActionAvailable(selectedAction)) MoveSelection(1);
        return true;
    }

    private bool ActionAvailable(int action)
    {
        // Keep direct drive selectable when the lift blocks it so its safety
        // check can explain the reason; entering remains disabled on the lift.
        if (action == 1) return true;
        if (action == 0) return workshop == null || (!workshop.LiftRaised && !workshop.LiftMoving);
        if (action == 2) return selection != null && vehicleId == selection.ActiveVehicleId &&
            workshop != null && workshop.DoorsAvailable;
        if(action==5||action==6)return selection!=null&&vehicleId==selection.ActiveVehicleId&&workshop!=null&&(action==5?workshop.HoodAvailable:workshop.BootAvailable);
        return action == 3 || (action == 4 && NeonVillaPresence.Active == null);
    }

    private void MoveSelection(int direction)
    {
        // Back is always available, so this loop always finds an action.
        int[] actions={0,1,2,5,6,4,3};
        for (int i = 0; i < actions.Length; i++)
        {
            int visible=System.Array.IndexOf(actions,selectedAction);
            selectedAction=actions[(Mathf.Max(0,visible)+direction+actions.Length)%actions.Length];
            if (ActionAvailable(selectedAction)) return;
        }
    }

    private void LateUpdate()
    {
        if (!releaseWalkingAfterUpdate) return;
        releaseWalkingAfterUpdate = false;
        if (walker != null && walker.VehicleMenuOpen) walker.SetVehicleMenuOpen(false);
    }

    public void Close()
    {
        releaseWalkingAfterUpdate = false;
        open = false;
        vehicleId = null;
        if (walker != null && walker.VehicleMenuOpen) walker.SetVehicleMenuOpen(false);
    }

    public void PerformAction(int action)
    {
        if (!open || (transition != null && transition.IsDirectDrivePending)) return;
        string selectedId = vehicleId;
        // A blocked exit must not switch the active car or persist the preview.
        if (action == 1)
        {
            string reason = null;
            if (transition == null || !transition.CanPrepareDirectDrive(selectedId, out reason))
            {
                notice = string.IsNullOrEmpty(reason) ? "Direktausfahrt nicht verfügbar" : reason;
                noticeUntil = Time.unscaledTime + 5f;
                return;
            }
        }
        if (!ActionAvailable(action)) return;
        if ((action == 0 || action == 1) &&
            (selection == null || !selection.IsVehicleReachable(selectedId) ||
             (selectedId != selection.ActiveVehicleId && !selection.TrySelect(selectedId))))
        {
            notice = "Fahrzeugauswahl nicht möglich · Fahrzeugbereich prüfen";
            noticeUntil = Time.unscaledTime + 5f;
            return;
        }
        if (action == 0)
        {
            // Closing releases the walking/menu lock before the normal entry API.
            Close();
            if (!walker.TryEnterNearbyVehicle(false))
                ReopenWithNotice("Einsteigen nicht möglich · Fahrzeugbereich prüfen", selectedId);
        }
        else if (action == 1)
        {
            Close();
            string reason = null;
            if (transition == null || !transition.TryStartDirectDrive(out reason))
                ReopenWithNotice(string.IsNullOrEmpty(reason) ? "Direktausfahrt nicht verfügbar" : reason, selectedId);
        }
        else if (action == 2)
        {
            if (workshop != null && workshop.DoorsAvailable) workshop.TryToggleDoors();
        }
        else if(action==5)workshop.TryToggleHood();
        else if(action==6)workshop.TryToggleBoot();
        else if (action == 4)
        {
            Close();
            var trade = GetComponent<NeonDestinationDialog>();
            if (trade == null || !trade.TryOpenSale(selectedId))
                ReopenWithNotice("Verkaufsdialog für dieses Fahrzeug nicht verfügbar", selectedId);
        }
        else Close();
    }

    private void ReopenWithNotice(string message, string selectedId)
    {
        notice = message;
        noticeUntil = Time.unscaledTime + 5f;
        if (walker != null && walker.IsOnFoot) TryOpenTarget(selectedId);
    }

    private void OnDisable() { if (open || releaseWalkingAfterUpdate) Close(); }
    private void OnDestroy()
    {
        if (pixel != null) Destroy(pixel);
        foreach (Texture2D texture in textures) if (texture != null) Destroy(texture);
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (walker == null || selection == null || !walker.IsOnFoot || !selection.IsInside ||
            (tuning != null && tuning.ShopOpen)) return;
        InitStyles();
        Matrix4x4 previous = GUI.matrix;
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1280f * scale) * .5f,
            (Screen.height - 720f * scale) * .5f, 0), Quaternion.identity, Vector3.one * scale);
        if (Time.unscaledTime < noticeUntil)
        {
            Glass(new Rect(423, 398, 434, 32));
            GUI.Label(new Rect(435, 402, 410, 24), notice, caption);
        }
        if (!open)
        {
            // The walking reticle supplies the contextual vehicle prompt.
            GUI.matrix = previous;
            return;
        }

        // A quiet, high-contrast glass panel leaves the vehicle visible while
        // keeping the game's real tuning and physics values easy to read.
        Glass(new Rect(913, 64, 337, 450));
        Panel(new Rect(936, 84, 26, 2), Orange);
        GUI.Label(new Rect(970, 74, 242, 22), "MEINE GARAGE  /  FAHRZEUG", subtitle);
        GUI.Label(new Rect(936, 101, 290, 34), DisplayName(vehicleId), title);
        bool selectedIsActive = vehicleId == selection.ActiveVehicleId;
        GUI.Label(new Rect(936, 134, 95, 19), "KLASSE / PI", subtitle);
        if (NeonVehiclePerformance.TrySaved(vehicleId, out var rating))
            NeonVehiclePiBadge.Draw(new Rect(1032, 132, 96, 21), rating);
        var odometer = car.GetComponent<NeonVehicleOdometer>();
        GUI.Label(new Rect(936, 152, 290, 16), "KILOMETERSTAND  ·  " + NeonVehicleOdometer.FormatKilometres(odometer != null ? odometer.KilometresFor(vehicleId) : 0d), caption);
        if (selectedIsActive)
        {
        Rule(936, 170, 290);
        GUI.Label(new Rect(936, 174, 290, 21), "TUNINGSTUFEN", section);
        TuningRow(202, "MOTOR", tuning != null ? tuning.EngineLevel : 0);
        TuningRow(235, "GETRIEBE", tuning != null ? tuning.TransmissionLevel : 0);
        TuningRow(268, "REIFEN", tuning != null ? tuning.TireLevel : 0);
        Rule(936, 303, 290);
        GUI.Label(new Rect(936, 312, 290, 21), "FAHRWERTE", section);
        float top = tuning != null ? tuning.MaxSpeedKmh : PrototypeCarController.BaseTopSpeedForVehicle(vehicleId);
        float torque = car.motorTorque * 1.2f * (tuning != null ? tuning.EngineMultiplier : 1f);
        Stat(338, "TEMPO-LIMIT", Mathf.RoundToInt(top) + " km/h");
        Stat(369, "ANTRIEBSMOMENT*", Mathf.RoundToInt(torque) + " Nm");
        Stat(400, "BREMSMOMENT*", Mathf.RoundToInt(car.brakeTorque) + " Nm");
        Rule(936, 434, 290);
        GUI.Label(new Rect(936, 446, 290, 52), "* Basiswerte je Rad. Übersetzung und Tempo-Limit variieren je Modell.", footnote);
        }
        else
        {
            Rule(936, 163, 290);
            GUI.Label(new Rect(936, 180, 280, 95), "Fahrzeugdaten werden beim Einsteigen oder bei der Direktausfahrt geladen.", footnote);
        }

        Glass(new Rect(423, 408, 434, 290));
        Panel(new Rect(445, 428, 26, 2), Orange);
        GUI.Label(new Rect(480, 417, 330, 23), "FAHRZEUGAKTIONEN", section);
        bool canEnter = workshop == null || (!workshop.LiftRaised && !workshop.LiftMoving);
        ActionButton(0, 446, "EINSTEIGEN", canEnter);
        ActionButton(1, 486, "DIREKT FAHREN", ActionAvailable(1));
        bool doors = selectedIsActive && workshop != null && workshop.DoorsAvailable;
        BodyActionButton(2,new Rect(445,526,125,34),doors?(workshop.DoorsOpen?"TÜREN ZU":"TÜREN AUF"):"TÜREN –",doors);
        bool hood=selectedIsActive&&workshop!=null&&workshop.HoodAvailable,boot=selectedIsActive&&workshop!=null&&workshop.BootAvailable;
        BodyActionButton(5,new Rect(577,526,125,34),hood?(workshop.HoodOpen?"HAUBE ZU":"HAUBE AUF"):"HAUBE –",hood);
        BodyActionButton(6,new Rect(709,526,126,34),boot?(workshop.BootOpen?"KOFFERRAUM ZU":"KOFFERRAUM AUF"):"KOFFERRAUM –",boot);
        ActionButton(4, 566, "VERKAUFEN", ActionAvailable(4));
        ActionButton(3, 606, "ZURÜCK", true);
        GUI.Label(new Rect(446, 661, 388, 25), canEnter ? "PFEILE  AUSWÄHLEN    ENTER  BESTÄTIGEN    ESC  ZURÜCK" : "HEBEBÜHNE ZUERST MIT " + NeonInputBindings.Label(NeonInputBindings.Action.Lift) + " ABSENKEN", caption);
        GUI.matrix = previous;
    }

    private void Stat(float y, string name, string number)
    {
        GUI.Label(new Rect(936, y + 2, 170, 23), name, caption);
        GUI.Label(new Rect(1095, y, 131, 25), number, value);
    }

    private void TuningRow(float y, string name, int level)
    {
        GUI.Label(new Rect(936, y, 102, 24), name, caption);
        // Segments are actual upgrade levels, not invented performance ratings.
        for (int i = 0; i < 3; i++)
        {
            float x = 1055 + i * 35;
            Panel(new Rect(x, y + 9, 30, 7), new Color(.7f, .75f, .76f, .16f));
            if (i < level)
            {
                Panel(new Rect(x, y + 9, 30, 7), Orange);
                Panel(new Rect(x, y + 9, 30, 1), new Color(1f, .75f, .49f, .8f));
            }
        }
        GUI.Label(new Rect(1170, y, 56, 24), level + " / 3", smallRight);
    }

    private void ActionButton(int index, float y, string text, bool enabled)
    {
        Rect rect = new Rect(445, y, 390, 34);
        if (!enabled) { GUI.Label(rect, text, disabledButton); return; }
        if (GUI.Button(rect, text, index == selectedAction ? selectedButton : button)) PerformAction(index);
    }
    private void BodyActionButton(int index,Rect rect,string text,bool enabled)
    {
        if(!enabled){GUI.Label(rect,text,disabledButton);return;}
        if(GUI.Button(rect,text,index==selectedAction?selectedButton:button))PerformAction(index);
    }

    private void InitStyles()
    {
        if (pixel != null) return;
        pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        pixel.SetPixel(0, 0, Color.white); pixel.Apply();
        title = Style(24, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
        subtitle = Style(12, FontStyle.Bold, TextAnchor.MiddleLeft, Orange);
        section = Style(12, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(.98f, .65f, .40f));
        caption = Style(12, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(.82f, .86f, .87f));
        label = Style(18, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
        value = Style(17, FontStyle.Bold, TextAnchor.MiddleRight, Color.white);
        footnote = Style(12, FontStyle.Normal, TextAnchor.UpperLeft, new Color(.82f, .86f, .87f));
        footnote.wordWrap = true;
        smallRight = Style(12, FontStyle.Bold, TextAnchor.MiddleRight, new Color(.9f, .92f, .92f));
        glass = Style(1, FontStyle.Normal, TextAnchor.MiddleCenter, Color.white);
        glass.normal.background = MakeRounded(new Color(.105f, .12f, .13f, .94f), new Color(.025f, .035f, .04f, .92f), new Color(.65f, .71f, .71f, .42f));
        glass.border = new RectOffset(12, 12, 12, 12);
        key = Style(10, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        key.normal.background = MakeRounded(new Color(.31f, .19f, .12f, .95f), new Color(.19f, .12f, .08f, .95f), new Color(1f, .52f, .25f, .72f));
        key.border = new RectOffset(12, 12, 12, 12);
        button = Style(14, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        selectedButton = Style(14, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        button.normal.background = MakeRounded(new Color(.16f, .18f, .19f, .94f), new Color(.055f, .07f, .075f, .96f), new Color(.64f, .69f, .69f, .38f));
        button.hover.background = MakeRounded(new Color(.4f, .24f, .14f, .95f), new Color(.20f, .11f, .07f, .95f), new Color(1f, .57f, .28f, .85f));
        button.active.background = button.hover.background;
        button.border = new RectOffset(12, 12, 12, 12);
        disabledButton = Style(14, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(.42f, .44f, .45f, 1f));
        disabledButton.normal.background = button.normal.background;
        disabledButton.border = button.border;
        selectedButton.normal.background = MakeRounded(new Color(.76f, .35f, .13f, 1f), new Color(.34f, .12f, .05f, .98f), new Color(1f, .70f, .40f, .92f));
        selectedButton.hover.background = MakeRounded(new Color(.95f, .48f, .18f, 1f), new Color(.55f, .21f, .08f, .98f), new Color(1f, .83f, .57f, 1f));
        selectedButton.active.background = selectedButton.hover.background;
        selectedButton.border = button.border;
    }

    private static GUIStyle Style(int size, FontStyle font, TextAnchor alignment, Color color)
    {
        var style = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = font, alignment = alignment };
        style.normal.textColor = color;
        return style;
    }
    // Small, nine-sliced textures keep the panel corners crisp at all screen
    // sizes and give the glass and buttons a subtle material-like gradient.
    private Texture2D MakeRounded(Color top, Color bottom, Color edge)
    {
        const int size = 32;
        const float radius = 10f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float dx = Mathf.Max(Mathf.Abs(x + .5f - size * .5f) - (size * .5f - radius), 0f);
            float dy = Mathf.Max(Mathf.Abs(y + .5f - size * .5f) - (size * .5f - radius), 0f);
            float distance = Mathf.Sqrt(dx * dx + dy * dy);
            float coverage = Mathf.Clamp01(radius + .5f - distance);
            Color fill = Color.Lerp(bottom, top, y / (float)(size - 1));
            float outline = Mathf.Clamp01(distance - radius + 1.5f);
            // Straight edges are inside the rounded-rectangle corner distance.
            float straight = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
            outline = Mathf.Max(outline, Mathf.Clamp01(1.1f - straight));
            Color c = Color.Lerp(fill, edge, outline);
            c.a *= coverage;
            texture.SetPixel(x, y, c);
        }
        texture.Apply();
        textures.Add(texture);
        return texture;
    }
    private void Panel(Rect rect, Color color)
    {
        Color previous = GUI.color; GUI.color = color; GUI.DrawTexture(rect, pixel); GUI.color = previous;
    }
    private void Glass(Rect rect)
    {
        // Offset shadow gives separation without hiding the car behind a solid block.
        Panel(new Rect(rect.x + 3, rect.y + 4, rect.width - 6, rect.height - 4), new Color(0, 0, 0, .17f));
        GUI.Box(rect, GUIContent.none, glass);
    }
    private void Rule(float x, float y, float width) { Panel(new Rect(x, y, width, 1), new Color(.75f, .8f, .8f, .22f)); }
    // One name list for the whole game; the old copy here lacked the BMW M3 E46.
    private static string DisplayName(string id) => VillaVehicleSelection.DisplayName(id);
}
