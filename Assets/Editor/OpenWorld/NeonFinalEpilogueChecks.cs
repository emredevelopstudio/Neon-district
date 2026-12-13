using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class NeonFinalEpilogueChecks
{
    public static void Run()
    {
        if (!Application.isBatchMode || !NeonSaveSystem.IsIsolatedUiTest)
            throw new InvalidOperationException("Run with -batchmode -neon-ui-isolated.");
        CheckData();
        CheckAudio();
        CheckSave();
        Debug.Log("NEON FINALE PASS");
    }

    private static void CheckData()
    {
        var data = NeonFinalEpilogue.Current;
        var asset = Resources.Load<TextAsset>(NeonFinalEpilogue.Resource);
        Check(data != null && data.tapes.Length == 4 && data.ui.badge == "Midnight Yard · Seite D", "finale JSON and archive");
        Check(NeonMeetingPresentation.TitleFor(NeonDestinations.Meeting) == "Midnight Yard" &&
            NeonDestinations.Meeting.Id == "motortreff", "map title changes while the legacy destination key stays valid");
        const string archivedMessage = "Am Gleis 7 ist noch ein Platz. Ich fahre später ans Gleis.";
        Check(NeonMeetingPresentation.DisplayText(archivedMessage) ==
            "Am Midnight Yard ist noch ein Platz. Ich fahre später zum Midnight Yard.", "pre-rename inbox text displays the new name with correct case");
        var sign = new GameObject("Isolated saved sign test").AddComponent<TextMesh>();
        try
        {
            sign.text = NeonDestinations.Meeting.Sign;
            var renderer = sign.GetComponent<MeshRenderer>();
            float previousWidth = renderer.localBounds.size.x;
            NeonMeetingPresentation.UpdateFixedSign(sign);
            Check(sign.text.StartsWith("MIDNIGHT YARD", StringComparison.Ordinal) && renderer.localBounds.size.x <= previousWidth + .01f,
                "late presentation keeps the renamed sign within the old frame");
        }
        finally { UnityEngine.Object.DestroyImmediate(sign.gameObject); }
        Check(!NeonFinalEpilogue.TryParse("{", out _) &&
            !NeonFinalEpilogue.TryParse(asset.text.Replace(NeonFinalEpilogue.FinalTape, NeonFinalEpilogue.Lookout), out _) &&
            !NeonFinalEpilogue.TryParse(asset.text.Replace(data.completion.id, data.invite.id), out _) &&
            !NeonFinalEpilogue.TryParse(asset.text.Replace(GarageVehicleCollection.E46Id, NeonFinalEpilogue.BMW), out _) &&
            !NeonFinalEpilogue.TryParse(asset.text.Replace(data.starterArrival.id, data.invite.id), out _) &&
            data.perfect != null && !NeonFinalEpilogue.TryParse(asset.text.Replace(data.perfect.id, data.completion.id), out _),
            "invalid JSON and duplicate tape, message, car and optional starter/100 % IDs rejected");
        string[] vehicles =
        {
            GarageVehicleCollection.E46Id, "nissan_skyline_rb26", GarageVehicleCollection.SupraId,
            NeonFinalEpilogue.BMW, NeonFinalEpilogue.Porsche, NeonFinalEpilogue.FallbackVehicle
        };
        var texts = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in vehicles)
        {
            var arrival = NeonFinalEpilogue.Arrival(data, id);
            Check(arrival.id == id && texts.Add(arrival.text), "unique arrival line " + id);
        }
        foreach (string id in new[] { "lamborghini_svj", "porsche_911_gt2_rs", "ferrari_laferrari", "bugatti_chiron", null })
            Check(NeonFinalEpilogue.Arrival(data, id).id == NeonFinalEpilogue.FallbackVehicle, "generic arrival for " + (id ?? "missing vehicle"));

        var journal = new NeonMissionJournal.State();
        Check(data.starterArrival != null && NeonFinalEpilogue.StarterArrival(data, "bmw", journal) == null,
            "legacy E92 is not mistaken for a recorded prologue purchase");
        foreach (string id in vehicles)
        {
            journal.introVehicleId = id;
            Check(NeonFinalEpilogue.StarterArrival(data, id, journal) == data.starterArrival &&
                NeonFinalEpilogue.StarterArrival(data, "bmw_m5_f90", journal) == null, "starter line only on matching recorded purchase " + id);
        }
        string optionalJson = System.Text.RegularExpressions.Regex.Replace(asset.text,
            "\"starterArrival\"\\s*:\\s*\\{[^}]*\\},", "");
        Check(NeonFinalEpilogue.TryParse(optionalJson, out var optional) &&
            NeonFinalEpilogue.StarterArrival(optional, journal.introVehicleId, journal) == null,
            "optional starter line may be absent");
        foreach (var tape in data.tapes)
            if (tape.id != NeonFinalEpilogue.SideA) Check(!NeonFinalEpilogue.TapeUnlocked(tape.id, journal), tape.id + " starts locked");
        var fresh = new NeonMissionJournal.State();
        Check(!NeonFinalEpilogue.TapeUnlocked(NeonFinalEpilogue.SideA, fresh), "Side A stays locked before the first own car");
        fresh.introVehicleId = "bmw_m3_e46"; fresh.prologue = NeonPrologueData.Phase.Shopping;
        Check(!NeonFinalEpilogue.TapeUnlocked(NeonFinalEpilogue.SideA, fresh), "Side A stays locked while the prologue runs");
        fresh.prologue = NeonPrologueData.Phase.None;
        Check(NeonFinalEpilogue.TapeUnlocked(NeonFinalEpilogue.SideA, fresh), "Side A opens with the finished prologue");
        journal.missions.Add(new NeonMissionJournal.Entry { id = NeonSceneAwakens.EastGateMissionId, step = 1 });
        Check(!NeonFinalEpilogue.TapeUnlocked(NeonFinalEpilogue.EastGate, journal), "setting up Side B leaves it hidden");
        journal.missions[0].step = 2;
        Check(NeonFinalEpilogue.TapeUnlocked(NeonFinalEpilogue.EastGate, journal), "hearing Side B unlocks it");
        journal.missions.Add(new NeonMissionJournal.Entry { id = "night-tape", step = 1 });
        Check(NeonFinalEpilogue.TapeUnlocked(NeonFinalEpilogue.Lookout, journal) &&
            !NeonFinalEpilogue.TapeUnlocked(NeonFinalEpilogue.FinalTape, journal), "lookout unlock does not reveal Side D");
    }

    private static void CheckAudio()
    {
        var fallback = Resources.Load<AudioClip>("FirstDriveAudio/NikosKassette");
        Check(fallback != null && NeonWorldAmbience.ResolveTapeDialogue("missing_finale_clip", out bool recorded) == fallback &&
            !recorded, "missing voice uses existing cassette sound");
        var imported = Resources.Load<AudioClip>("StoryDialogue/de/" + NeonFinalEpilogue.FinalTape);
        Check(NeonWorldAmbience.ResolveTapeDialogue(NeonFinalEpilogue.FinalTape, out recorded) == (imported ?? fallback) &&
            recorded == (imported != null), "recorded Side D takes priority when available");
        var owner = new GameObject("Isolated archive audio check");
        var active = typeof(NeonWorldAmbience).GetField("active", BindingFlags.Static | BindingFlags.NonPublic);
        object previous = active.GetValue(null);
        try
        {
            var ambience = owner.AddComponent<NeonWorldAmbience>();
            active.SetValue(null, ambience);
            typeof(NeonWorldAmbience).GetField("storyVoice", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(ambience, owner.AddComponent<AudioSource>());
            Check(NeonWorldAmbience.PlayTapeVoice("missing_finale_clip") == 0f &&
                CassetteSource(ambience, "storyVoice", fallback), "meeting falls back to filtered cassette sound without a recording");
            NeonWorldAmbience.StopTapeVoice();
            NeonWorldAmbience.PlayArchiveTape("missing_finale_clip");
            var audio = (AudioSource)typeof(NeonWorldAmbience).GetField("archiveTape", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(ambience);
            Check(CassetteSource(ambience, "archiveTape", fallback) && audio.ignoreListenerPause,
                "archive uses independent cassette playback while paused");
            NeonWorldAmbience.StopArchiveTape();
        }
        finally
        {
            active.SetValue(null, previous);
            Object.DestroyImmediate(owner);
        }
    }

    private static bool CassetteSource(NeonWorldAmbience ambience, string name, AudioClip clip)
    {
        var audio = (AudioSource)typeof(NeonWorldAmbience).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ambience);
        return audio != null && audio.clip == clip && !audio.loop &&
            audio.GetComponent<AudioHighPassFilter>()?.cutoffFrequency == 105f &&
            audio.GetComponent<AudioLowPassFilter>()?.cutoffFrequency == 4900f;
    }

    private static void CheckSave()
    {
        const string key = NeonMapUiIsolation.SavePathKey;
        string previousPath = SessionState.GetString(key, "");
        string path = Path.GetFullPath(Path.Combine("Temp", "Finale", Guid.NewGuid().ToString("N"), "save.json"));
        var journal = NeonMissionJournal.Current;
        var board = NeonRaceLeaderboard.Capture();
        var homes = NeonVillaGarageStorage.Capture();
        GameObject owner = null;
        NeonSaveSystem save = null;
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetString(key, path);
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            owner = new GameObject("Isolated finale save check");
            owner.AddComponent<PrototypeCarController>();
            owner.AddComponent<VillaVehicleSelection>();
            owner.GetComponent<Rigidbody>().isKinematic = true;
            var garage = owner.AddComponent<GarageVehicleCollection>();
            save = owner.AddComponent<NeonSaveSystem>();
            Invoke(save, "Awake");
            Invoke(save, "CacheReferences");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Copy(NeonFinalEpilogueQa.Martin, path);
            Check(save.TryLoad(out string reason), "old Martin save loads " + reason);
            Invoke(garage, "LoadOwnership");
            save.BeginSession();
            var legacy = NeonCareerOverview.Capture();
            Check(legacy.Chapter == 3 && legacy.Percent == 20 &&
                string.IsNullOrEmpty(NeonMissionJournal.Current.introVehicleId) && garage.GetOwnedVehicle(NeonFinalEpilogue.BMW) != null &&
                !NeonFinalEpilogue.Invited && !NeonFinalEpilogue.Completed &&
                !save.CommitFinalEpilogue(false) && !save.CommitFinalEpilogue(true),
                $"Martin keeps his chapter three entry and 20% progress (read chapter {legacy.Chapter}, {legacy.Percent}%)");
            File.Delete(path);
            NeonSaveSystem.WriteFinaleQaSave(NeonFinalEpilogueQa.Martin, path, NeonSceneAwakens.FinaleQaPosition);
            Check(save.TryLoad(out reason), "isolated Midnight Yard save loads " + reason);
            Invoke(garage, "LoadOwnership");
            Check(NeonCareerOverview.Capture().Percent == 100 && !NeonFinalEpilogue.Completed, "QA seed has genuine 100% career progress");
            const string e46 = GarageVehicleCollection.E46Id;
            Check(NeonSaveSystem.TryConsumeVehiclePosition(out var spawn, out _) && spawn == NeonSceneAwakens.FinaleQaPosition &&
                NeonSceneAwakens.AtFinaleMeeting(spawn) && NeonSceneAwakens.AtFinaleMeeting(NeonSceneAwakens.FinaleWaypoint) &&
                NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "") == e46 &&
                garage.GetOwnedVehicle(e46) != null && NeonMissionJournal.Current.introVehicleId == e46,
                "QA resumes in the recorded E46 starter at the Midnight Yard meeting and GPS target");
            NeonVillaGarageStorage.SetOwned(NeonVillaGarageStorage.PrimaryHomeId, false);
            var beforeInvite = NeonMissionJournal.Current;
            var decisions = string.Join("\n", NeonMissionJournal.DecisionResults(beforeInvite));
            Check(decisions.Contains("Martin") && decisions.Contains("Mira") && decisions.Contains("Jona hält") &&
                decisions.Split('\n').Length == 6, "chapter 2/4/5 choices and both vehicle roles are visible from the legacy save");
            Check(NeonCareerOverview.Capture().Percent == 93 && !NeonLateShift.HanaKeysPending(beforeInvite.lateShift) &&
                !save.CommitFinalEpilogue(true) && save.CommitFinalEpilogue(false) && !save.CommitFinalEpilogue(false) &&
                NeonFinalEpilogue.Invited && NeonLateShift.UnreadCount == 1,
                "the finished story opens Side D at 93 % without the late shift: one invitation and no premature completion");
            Check(save.TryLoad(out reason) && NeonFinalEpilogue.Invited && !NeonFinalEpilogue.Completed &&
                string.Join("\n", NeonMissionJournal.DecisionResults(NeonMissionJournal.Current)) == decisions,
                "invite and story roles survive reload " + reason);
            NeonVillaGarageStorage.SetOwned(NeonVillaGarageStorage.PrimaryHomeId, true);
            Check(save.CommitFinalEpilogue(true) && save.CommitFinalEpilogue(true) && NeonLateShift.UnreadCount == 2,
                "completion and crew message are committed once");
            Check(save.TryLoad(out reason) && NeonFinalEpilogue.Completed && NeonCareerOverview.Capture().Percent == 100 &&
                NeonLateShift.Saved.messages.Count == 2 && NeonLateShift.Saved.reactionIds.Count == 2 &&
                NeonFinalEpilogue.TapeUnlocked(NeonFinalEpilogue.FinalTape, NeonMissionJournal.Current) &&
                NeonFinalEpilogue.PerfectPending(NeonCareerOverview.Capture()),
                "badge, Side D, receipts and the pending 100 % message survive reload " + reason);
        }
        finally
        {
            save?.EndSession();
            if (owner != null) Object.DestroyImmediate(owner);
            NeonMissionJournal.Restore(journal);
            NeonRaceLeaderboard.Restore(board);
            NeonVillaGarageStorage.Restore(homes, null);
            SessionState.SetString(key, previousPath);
            NeonEditorTestPlayerPrefs.ClearMemory();
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }

    private static void Invoke(MonoBehaviour instance, string method) =>
        instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(instance, null);

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Debug.Log("NEON FINALE PASS · " + description);
    }
}
