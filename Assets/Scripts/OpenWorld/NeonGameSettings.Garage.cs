using UnityEngine;

public sealed partial class NeonGameSettings
{
    private bool garagePresentation;
    private int garageCategory;
    private static readonly string[] GarageTabs = { "Grafik", "Audio", "Fahrgefühl", "Steuerung", "Spielwelt", "Wetter" };
    private static readonly int[][] GarageGroups = {
        new[] { 0, 39, 40, 1, 2, 3, 4, 30, 31 }, new[] { 17, 5, 12, 26, 27, 16, 28, 29, 15, 13 },
        new[] { 7, 6, 8 }, new int[0], new[] { 11, 18, 19, 25 }, new[] { 20, 21, 22, 23, 24 }
    };

    public void OpenGaragePresentation()
    {
        garagePresentation = true;
        garageCategory = 0;
        bindingsOpen = false;
        waitingForBinding = -1;
        selected = 0;
        scroll = bindingScroll = Vector2.zero;
        bindingMessage = null;
    }

    public void UseLegacyPresentation()
    {
        garagePresentation = false;
        bindingsOpen = false;
        waitingForBinding = -1;
        selected = 0;
        audioOpen = false;
        scroll = Vector2.zero;
    }

    public bool DrawGarage(Rect panel)
    {
        NeonGarageMenuTheme.Fill(panel, NeonGarageMenuTheme.Paper);
        float tabWidth = Mathf.Min(170, (panel.width - 48) / GarageTabs.Length);
        for (int i = 0; i < GarageTabs.Length; i++)
        {
            Rect tab = new Rect(panel.x + 24 + i * tabWidth, panel.y + 6, tabWidth - 8, 52);
            bool clicked = GUI.Button(tab, GUIContent.none, GUIStyle.none);
            NeonGarageMenuTheme.Label(tab, GarageTabs[i], NeonGarageMenuTheme.Body,
                garageCategory == i ? NeonGarageMenuTheme.Ink : NeonGarageMenuTheme.Muted);
            if (garageCategory == i) NeonGarageMenuTheme.Fill(new Rect(tab.x, tab.yMax, tab.width - 12, 3), NeonGarageMenuTheme.Accent);
            if (clicked)
            {
                garageCategory = i; audioOpen = i == 1; selected = 0; scroll = bindingScroll = Vector2.zero;
                waitingForBinding = -1; bindingMessage = null; bindingsOpen = i == 3;
                if (bindingsOpen) OpenBindings();
            }
        }
        NeonGarageMenuTheme.Rule(panel.x, panel.y + 65, panel.width);
        if (bindingsOpen) DrawGarageBindings(panel);
        else
        {
            int[] rows = VisibleRows;
            Rect listView = new Rect(panel.x + 28, panel.y + 76, panel.width - 56, Mathf.Max(50, panel.height - 145));
            lastViewportHeight = listView.height;
            scroll = GUI.BeginScrollView(listView, scroll, new Rect(0, 0, listView.width - 18, rows.Length * 50), false, true);
            for (int i = 0; i < rows.Length; i++)
            {
                int row = rows[i];
                Rect lineRect = new Rect(0, i * 50, listView.width - 18, 50);
                if (i > 0) NeonGarageMenuTheme.Rule(lineRect.x, lineRect.y, lineRect.width);
                NeonGarageMenuTheme.Label(new Rect(lineRect.x, lineRect.y, lineRect.width - 370, 50), labels[row]);
                if (IsGraphicsSlider(row))
                {
                    int current = GraphicsSliderValue(row);
                    int next = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(lineRect.xMax - 332, lineRect.y + 20, 235, 24), current, row == 30 ? 50 : 80, row == 30 ? 150 : 120));
                    if (next != current) { selected = i; SetGraphicsSlider(row, next); }
                    NeonGarageMenuTheme.Label(new Rect(lineRect.xMax - 72, lineRect.y, 72, 50), Value(row), NeonGarageMenuTheme.Small);
                }
                else if (garageCategory == 1 && row != 17)
                {
                    int current = AudioValue(row);
                    Color previous = GUI.color; GUI.color = NeonGarageMenuTheme.Accent;
                    int next = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(lineRect.xMax - 332, lineRect.y + 20, 235, 24), current, 0, 100));
                    GUI.color = previous;
                    if (next != current) { selected = i; SetAudioValue(row, next); }
                    NeonGarageMenuTheme.Label(new Rect(lineRect.xMax - 72, lineRect.y, 72, 50), Value(row), NeonGarageMenuTheme.Small);
                }
                else
                {
                    if (NeonGarageMenuTheme.Button(new Rect(lineRect.xMax - 342, lineRect.y + 7, 42, 36), "‹", false, selected == i)) { selected = i; Change(row, -1); }
                    NeonGarageMenuTheme.Label(new Rect(lineRect.xMax - 289, lineRect.y, 236, 50), Value(row), NeonGarageMenuTheme.Center);
                    if (NeonGarageMenuTheme.Button(new Rect(lineRect.xMax - 42, lineRect.y + 7, 42, 36), "›", false, selected == i)) { selected = i; Change(row, 1); }
                }
            }
            GUI.EndScrollView();
        }
        NeonGarageMenuTheme.Rule(panel.x, panel.yMax - 68, panel.width);
        NeonGarageMenuTheme.Label(new Rect(panel.x + 28, panel.yMax - 55, panel.width - 270, 40),
            bindingMessage ?? (bindingsOpen ? "Aktion auswählen und neue Taste drücken" : "Änderungen werden sofort übernommen und gespeichert."), NeonGarageMenuTheme.Small);
        if (NeonGarageMenuTheme.Button(new Rect(panel.xMax - 210, panel.yMax - 55, 182, 42), "Übernehmen", true))
        {
            try { Save(); waitingForBinding = -1; return true; }
            catch (System.Exception ex)
            {
                Debug.LogError("Einstellungen konnten nicht gespeichert werden: " + ex.Message);
                bindingMessage = "Einstellungen konnten nicht gespeichert werden.";
            }
        }
        return false;
    }

    private void DrawGarageBindings(Rect panel)
    {
        var actions = NeonInputBindings.Actions;
        Event current = Event.current;
        if (waitingForBinding >= 0 && current.type == EventType.KeyDown && current.keyCode != KeyCode.None && Time.frameCount > bindingStartFrame)
        { CaptureBinding(current.keyCode); current.Use(); }
        Rect viewport = new Rect(panel.x + 28, panel.y + 82, panel.width - 56, panel.height - 165);
        lastViewportHeight = viewport.height;
        float contentWidth = viewport.width - 24;
        bindingScroll = GUI.BeginScrollView(viewport, bindingScroll, new Rect(0, 0, contentWidth, (actions.Length + 1) * RowHeight), false, true);
        for (int i = 0; i < actions.Length; i++)
        {
            float y = i * RowHeight;
            NeonGarageMenuTheme.Label(new Rect(0, y, contentWidth - 230, RowHeight), NeonInputBindings.DisplayName(actions[i]), NeonGarageMenuTheme.Small);
            if (NeonGarageMenuTheme.Button(new Rect(contentWidth - 222, y + 2, 220, RowHeight - 4),
                waitingForBinding == i ? "Taste drücken …" : NeonInputBindings.Label(actions[i]), false, bindingSelection == i)) BeginBinding(i);
        }
        if (NeonGarageMenuTheme.Button(new Rect(0, actions.Length * RowHeight + 2, contentWidth, RowHeight - 4), "Standardbelegung wiederherstellen")) RestoreBindings();
        GUI.EndScrollView();
    }
}
