#if UNITY_EDITOR || NEON_CAREER_QA
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using A = NeonInputBindings.Action;

internal static partial class NeonEastGateProbe
{
    static NeonMissionJournal.Entry Entry => NeonMissionJournal.Find(NeonSceneAwakens.EastGateMissionId);
    static NeonSceneAwakens Story => UnityEngine.Object.FindFirstObjectByType<NeonSceneAwakens>();
    static NeonWorldMap Map => UnityEngine.Object.FindFirstObjectByType<NeonWorldMap>();
    static bool Ready() => Story != null && NeonSaveSystem.LocalGarage != null && NeonWorldLoading.Succeeded &&
        !NeonWorldLoading.IsLoading && !NeonSaveSystem.PositionRestoreActive && !NeonPauseMenu.IsPaused;

    internal static IEnumerator Run(NeonPauseMenu menu = null)
    {
        if (menu == null)
            yield return NeonStarterHomeWalkProbe.Wait(() => (menu = UnityEngine.Object.FindFirstObjectByType<NeonPauseMenu>()) != null &&
                menu.MainMenuOpen && NeonStartupFlow.MenuCanStart, 410, "Isoliertes Hauptmenü");
        string[] args = Environment.GetCommandLineArgs();
        int option = Array.IndexOf(args, "-east-gate-fixture");
        if (option + 1 >= args.Length || !Path.IsPathFullyQualified(args[option + 1]) || NeonSaveSystem.Instance.HasValidSave)
            throw new InvalidOperationException("Kapitel 4 benötigt einen isolierten Kapitel-3-Anschlussstand.");
        int decision = Array.IndexOf(args, "-east-gate-keep-private") >= 0 ? 2 : 1;
        string savePath = NeonCareerTestFiles.SavePath;
        Directory.CreateDirectory(Path.GetDirectoryName(savePath));
        File.Copy(args[option + 1], savePath, false);
        Check(NeonSaveSystem.Instance.HasValidSave, "Vorhandener Kapitel-3-Spielstand ist gültig");
        menu.SendMessage("RefreshSavePreview");
        menu.SendMessage("LoadGarageSave");
        yield return NeonStarterHomeWalkProbe.Wait(Ready, 410, "Spielstand am Midnight Yard laden");
        Check(Story.Mission == 4 && Entry == null && !Story.Tracking && !Map.MissionWaypoint, "Kapitel 4 bleibt freiwillig");
        Check(NeonMissionJournal.Find(NeonNightRun.MissionId)?.step == 5 &&
            NeonMissionJournal.Find("scene-respect")?.step == 3, "Beide bisherigen Kapitel sind abgeschlossen");

        NeonInputBindings.BeginValidationInput();
        try
        {
            yield return Press(A.Story);
            Check(Entry?.step == 1 && Story.Tracking && Map.MissionWaypoint, "Kassettentreffen über regulären Story-Knopf begonnen");
            var personal = new Vector2(1600, -1900);
            Map.SetWaypoint(personal);
            yield return null; yield return null;
            Check(!Story.Tracking && Map.HasWaypoint && Map.Waypoint == personal && Entry?.step == 1,
                "Eigenes GPS unterbricht den Auftrag und erhält den Fortschritt");
            yield return Press(A.Story);
            Check(Story.Tracking, "Treffen wiederaufgenommen");
            var walker = Story.GetComponent<GarageFirstPerson>();
            yield return LeaveCar(walker);
            yield return WalkToTape(walker);
            yield return Press(A.Story);
            yield return NeonStarterHomeWalkProbe.Wait(() => Entry?.step == 2, 12, "Band abspielen und speichern");
            Check(Entry.choice == 0 && NeonSaveSystem.Instance.HasValidSave, "Seite B angehört und als eigener Zwischenstand gespeichert");
            File.Copy(savePath, Path.Combine(NeonCareerTestFiles.DirectoryPath, "Seite-B-Zwischenstand.json"));
        }
        finally { NeonInputBindings.EndValidationInput(); }

        yield return Reload("Zwischenstand regulär laden");
        Check(Entry?.step == 2 && Entry.choice == 0 && !Story.Tracking, "Offene Entscheidung nach Szenenwechsel wiederhergestellt");
        NeonInputBindings.BeginValidationInput();
        try
        {
            yield return Press(A.Story);
            var walker = Story.GetComponent<GarageFirstPerson>();
            yield return LeaveCar(walker);
            if (decision == 2) yield return WalkToTape(walker);
            else
            {
                yield return NeonStarterHomeWalkProbe.Walk(walker, new Vector3(1625f, .03f, -1963.7f), "Vor dem R34 zum anderen Stellplatz");
                yield return NeonStarterHomeWalkProbe.Walk(walker, NeonSceneAwakens.MiraAtGleis + Vector3.forward * 1.05f, "Mit Mira sprechen");
            }
            yield return Press(A.Story);
            Check(Entry?.step == 3 && Entry.choice == decision && !Map.MissionWaypoint && !Story.Tracking,
                decision == 1 ? "Mira erhält den Streckenhinweis" : "Niko behält das Band");
        }
        finally { NeonInputBindings.EndValidationInput(); }

        yield return Reload("Abschluss regulär laden");
        Check(Entry?.step == 3 && Entry.choice == decision && NeonSaveSystem.Instance.HasValidSave &&
            NeonSceneAwakens.JournalLine.Contains(decision == 1 ? "Mira" : "Niko"), "Abschluss, Wahl und zuständiger Kontakt überstehen Neustart");
    }

    static IEnumerator Reload(string label)
    {
        Check(NeonSaveSystem.Instance.TryLoad(out var message), label + " · " + message);
        NeonStartMenu.ContinueAfterReload = true;
        yield return SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
        yield return NeonStarterHomeWalkProbe.Wait(Ready, 410, label);
        Check(Vector3.Distance(Story.transform.position, NeonSceneAwakens.FinishBay) < 23,
            "Gespeicherten BMW am Südplatz am Midnight Yard wiedergefunden");
    }

    static IEnumerator LeaveCar(GarageFirstPerson walker)
    {
        if (!walker.IsOnFoot) yield return Press(A.Interact);
        Check(walker.IsOnFoot, "Mit regulärer Interaktion am Midnight Yard ausgestiegen");
    }

    static IEnumerator WalkToTape(GarageFirstPerson walker)
    {
        yield return NeonStarterHomeWalkProbe.Walk(walker, new Vector3(1632.8f, .03f, -1965.8f), "Seitlich am R34 vorbei");
        yield return NeonStarterHomeWalkProbe.Walk(walker, new Vector3(1628.1f, .03f, -1976f), "Vor dem R34 herum");
        yield return NeonStarterHomeWalkProbe.Walk(walker, NeonSceneAwakens.TapeTablePoint - Vector3.forward * 1.10f, "Nikos Kassettenrekorder");
    }

    static IEnumerator Press(A action)
    {
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(action));
        yield return null; yield return null;
        NeonInputBindings.SetValidationKeys();
        yield return null; yield return null;
    }

    static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
        Debug.Log("KAPITEL 4 PASS · " + label);
    }
}
#endif
