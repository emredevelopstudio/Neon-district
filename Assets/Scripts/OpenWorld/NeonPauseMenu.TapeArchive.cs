using UnityEngine;

public sealed partial class NeonPauseMenu
{
    private bool tapeArchiveOpen;
    private NeonFinalEpilogue.Tape selectedTape;

    private void CloseTapeArchive()
    {
        NeonWorldAmbience.StopArchiveTape();
        tapeArchiveOpen = false;
        selectedTape = null;
    }

    private void DrawTapeArchive(NeonFinalEpilogue.Book book, float width)
    {
        var ui = book.ui;
        if (NeonGarageMenuTheme.Button(new Rect(58 + width - 110f, 272, 110f, 36f), ui.back))
        {
            CloseTapeArchive();
            return;
        }
        NeonGarageMenuTheme.Label(new Rect(58, 270, width - 120f, 40f), ui.archive, NeonGarageMenuTheme.Body);
        float y = 321f;
        foreach (var tape in book.tapes)
        {
            bool unlocked = NeonFinalEpilogue.TapeUnlocked(tape.id, NeonMissionJournal.Current);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && unlocked;
            if (NeonGarageMenuTheme.Button(new Rect(58, y, width, 40f), unlocked ? tape.title : ui.locked, selected: tape == selectedTape))
            {
                selectedTape = tape;
                NeonWorldAmbience.PlayArchiveTape(tape.id);
            }
            GUI.enabled = enabled;
            y += 50f;
        }
        if (selectedTape == null || !NeonFinalEpilogue.TapeUnlocked(selectedTape.id, NeonMissionJournal.Current)) return;

        var words = new GUIContent(selectedTape.location + "\n\n" + selectedTape.text);
        float textHeight = phoneWrap.CalcHeight(words, width - 32f);
        NeonGarageMenuTheme.Fill(new Rect(58, y + 4f, width, textHeight + 47f), NeonGarageMenuTheme.Paper);
        NeonGarageMenuTheme.Label(new Rect(74, y + 9f, width - 32f, 24f), selectedTape.speaker,
            NeonGarageMenuTheme.Small, NeonGarageMenuTheme.Accent);
        GUI.Label(new Rect(74, y + 35f, width - 32f, textHeight), words, phoneWrap);
        bool playing = NeonWorldAmbience.ArchiveTapePlaying;
        if (NeonGarageMenuTheme.Button(new Rect(58, y + textHeight + 65f, 146f, 40f), playing ? ui.stop : ui.listen))
        {
            if (playing) NeonWorldAmbience.StopArchiveTape();
            else NeonWorldAmbience.PlayArchiveTape(selectedTape.id);
        }
    }
}
