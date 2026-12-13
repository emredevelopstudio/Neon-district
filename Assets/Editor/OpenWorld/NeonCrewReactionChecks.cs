#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonCrewReactionChecks
{
    public static void Run()
    {
        if (!Application.isBatchMode || !NeonSaveSystem.IsIsolatedUiTest)
            throw new InvalidOperationException("Run with -batchmode -neon-ui-isolated.");
        CheckCatalog();
        CheckAudio();
        CheckSave();
        Debug.Log("NEON CREW PASS");
    }

    private static void CheckCatalog()
    {
        var asset = Resources.Load<TextAsset>(NeonCrewReactionData.ResourcePath);
        Check(asset != null && NeonCrewReactionData.TryLoad(asset.text, out _) &&
            NeonCrewReactionData.Current.reactions.Length == 12, "crew JSON loads");
        var reactions = NeonCrewReactionData.Current.reactions;
        Check(reactions.Select(item => item.speaker).Distinct().Count() == 6 &&
            reactions.Count(item => item.trigger == NeonCrewReactionData.RivalWin) == 5 &&
            reactions.Count(item => item.trigger == NeonCrewReactionData.PropertyPurchase) == 4 &&
            reactions.Count(item => item.trigger == NeonCrewReactionData.EventGold) == 2 &&
            reactions.Count(item => item.trigger == NeonCrewReactionData.HeatCooldown) == 1, "six speakers and all milestone groups");
        Check(!NeonCrewReactionData.TryLoad(asset.text.Replace("crew_cems_richtzeit", "crew_selins_kai"), out _) &&
            !NeonCrewReactionData.TryLoad(asset.text.Replace("heat_cooldown", "unrecognised"), out _) &&
            !NeonCrewReactionData.TryLoad(asset.text.Replace("\"minimumHeat\":2", "\"minimumHeat\":1"), out _) &&
            !NeonCrewReactionData.TryLoad(asset.text.Replace("\"subject\":\"selin\"", "\"subject\":\"unknown\""), out _),
            "reject duplicate ID, unknown trigger or rival and invalid Heat threshold");
        var state = new NeonLateShift.State();
        Check(NeonLateShift.AddReactions(state, NeonCrewReactionData.PropertyPurchase, "meditation", 0)?.Count == 2 &&
            NeonLateShift.AddReactions(state, NeonCrewReactionData.PropertyPurchase, "sa_cala", 0)?.Count == 2 &&
            NeonLateShift.AddReactions(state, NeonCrewReactionData.PropertyPurchase, "meditation", 0) == null &&
            NeonLateShift.AddReactions(state, NeonCrewReactionData.HeatCooldown, null, 1) == null,
            "both keys add Lea and crew once, Heat 1 does not qualify");
        state.messages.Clear();
        Check(NeonLateShift.AddReactions(state, NeonCrewReactionData.PropertyPurchase, "sa_cala", 0) == null &&
            NeonLateShift.Valid(state), "reaction IDs stay consumed after inbox eviction");
        var checkpoint = new NeonMissionJournal.State();
        var withInbox = NeonMissionJournal.WithLateShift(checkpoint, state);
        Check(NeonMissionJournal.SameProgress(checkpoint, withInbox), "mailbox does not invalidate a story checkpoint");
        state.defeated.Add("selin");
        Check(!NeonMissionJournal.SameProgress(checkpoint, withInbox), "story checkpoint still detects different rival progress");
    }

    private static void CheckAudio()
    {
        var signal = Resources.Load<AudioClip>("FirstDriveAudio/Phone");
        Check(signal != null && NeonWorldAmbience.ResolveDialogue("crew_missing_test_clip", signal, out bool recorded) == signal &&
            !recorded && NeonWorldAmbience.ResolveDialogue("crew_missing_test_clip", null, out recorded) == null && !recorded,
            "missing voice uses actual signal and tolerates no fallback asset");
        Check(NeonLateShift.RivalClip("ada", "einladung") == "late_shift_ada_einladung", "documented rival clip ID");
        var owner = new GameObject("Temporary dialogue test source");
        try
        {
            var source = owner.AddComponent<AudioSource>();
            NeonWorldAmbience.ConfigureDialogue(source, NeonWorldAmbience.DialoguePreset.Radio);
            var high = owner.GetComponent<AudioHighPassFilter>();
            var low = owner.GetComponent<AudioLowPassFilter>();
            Check(high.enabled && low.enabled && high.cutoffFrequency == 330 && low.cutoffFrequency == 3000, "radio bandpass");
            NeonWorldAmbience.ConfigureDialogue(source, NeonWorldAmbience.DialoguePreset.Cassette);
            Check(high.enabled && low.enabled && high.cutoffFrequency == 105 && low.cutoffFrequency == 4900, "cassette bandpass");
            NeonWorldAmbience.ConfigureDialogue(source, NeonWorldAmbience.DialoguePreset.Dry);
            Check(!high.enabled && !low.enabled, "dry narration resets both filters");
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }

    private static void CheckSave()
    {
        const string key = NeonMapUiIsolation.SavePathKey;
        string previousPath = SessionState.GetString(key, "");
        string path = Path.GetFullPath(Path.Combine("Temp", "CrewReactions", Guid.NewGuid().ToString("N"), "save.json"));
        var journal = NeonMissionJournal.Current;
        var board = NeonRaceLeaderboard.Capture();
        var homes = NeonVillaGarageStorage.Capture();
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetString(key, path);
        GameObject owner = null;
        NeonSaveSystem save = null;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            owner = new GameObject("Isolated crew test driver");
            owner.AddComponent<PrototypeCarController>();
            owner.AddComponent<VillaVehicleSelection>();
            var body = owner.GetComponent<Rigidbody>();
            body.isKinematic = true;
            var garage = owner.AddComponent<GarageVehicleCollection>();
            garage.AcceptPurchase(NeonGarageInventory.Starter());
            save = owner.AddComponent<NeonSaveSystem>();
            typeof(NeonSaveSystem).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(save, null);
            Check(save.TryStartLegacyQaGame(out string reason), "fresh save " + reason);
            garage.SendMessage("LoadOwnership");
            save.BeginSession();

            var route = NeonCitySprintData.Current.routes[0];
            string run = RunId();
            SessionState.SetString(key, Path.Combine(path, "blocked.json"));
            try { Check(!save.AwardCitySprint(run, route, 63000, out _, out _) && NeonLateShift.UnreadCount == 0 &&
                !NeonLateShift.HasTransmissions, "failed settlement publishes no reaction"); }
            finally { SessionState.SetString(key, path); }
            Check(save.AwardCitySprint(run, route, 63000, out _, out _) && NeonLateShift.UnreadCount == 1 &&
                NeonLateShift.HasTransmissions, "first sprint gold is stored and queues a transmission");
            NeonLateShift.TickTransmissions(true);
            Check(NeonLateShift.CurrentTransmission?.reactionId == "crew_sprint_gold", "queued signal uses the persisted reaction ID");
            Check(save.AwardCitySprint(RunId(), route, 62000, out _, out _) && NeonLateShift.UnreadCount == 1,
                "faster sprint gold remains one reaction");

            var drift = NeonDestinations.Drift.GpsTarget;
            body.position = new Vector3(drift.x, NeonDestinations.RoadY + .8f, drift.y);
            Check(save.AwardHarborDrift(RunId(), 16000, true, out _) && NeonLateShift.UnreadCount == 2,
                "drift gold queues its own reaction");

            var heat = new NeonCityHeatState { level = 3, pending = 120 };
            garage.NightHeat = heat;
            var stopped = heat;
            int fine = stopped.Tick(2.1f, 0, 0, true, true, false);
            Check(fine < 0 && save.SettleNightHeat(heat, stopped, fine, out _) && NeonLateShift.UnreadCount == 2,
                "police fine does not qualify as cooldown");
            heat = new NeonCityHeatState { level = 2, pending = 120 };
            heat.Tick(18f, 30f, 0, true, false, false);
            Check(heat.level == 1 && heat.Peak == 2, "starting Heat survives an intermediate stage");
            garage.NightHeat = heat;
            Check(save.SettleNightHeat(heat, default, 120, out _) && NeonLateShift.UnreadCount == 3,
                "successful cooldown recognizes the saved Heat peak");

            NeonLateShift.QaUnlocked = true;
            var rival = NeonLateShiftData.Find("selin");
            Check(save.AwardLateShift(rival) && NeonLateShift.UnreadCount == 5 && save.AwardLateShift(rival) &&
                NeonLateShift.UnreadCount == 5, "rival win and crew reaction appear once each");
            Check(save.TryLoad(out reason) && NeonLateShift.UnreadCount == 5 && !NeonLateShift.HasTransmissions &&
                NeonLateShift.Saved.reactionIds.Count == 4, "load preserves unread IDs without replaying notices " + reason);
            garage.SendMessage("LoadOwnership");
            Check(NeonLateShift.MarkRead(NeonLateShift.Saved) && NeonLateShift.UnreadCount == 0 &&
                !NeonLateShift.MarkRead(NeonLateShift.Saved), "opening inbox clears the counter exactly once");
            Check(save.AwardCitySprint(RunId(), route, 61000, out _, out _) && save.TryLoad(out reason) &&
                NeonLateShift.UnreadCount == 0 && NeonLateShift.Saved.reactionIds.Count == 4,
                "read status and deduplication survive a second load " + reason);

            var oldMailbox = JsonUtility.FromJson<NeonLateShift.State>("{\"invited\":[],\"defeated\":[],\"messages\":[{\"speaker\":\"Mira\",\"text\":\"Schon gelesen\"}]}");
            Check(NeonLateShift.Valid(oldMailbox) && !oldMailbox.messages[0].unread, "legacy mailbox messages start read");
            File.Copy("Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json", path, true);
            Check(save.TryLoad(out reason) && NeonLateShift.UnreadCount == 0 &&
                (NeonLateShift.Saved?.reactionIds?.Count ?? 0) == 0 &&
                NeonMissionJournal.ActiveObjective(null, null).Title.StartsWith("Kapitel 3"), "Martin fixture keeps chapter three " + reason);
        }
        finally
        {
            save?.EndSession();
            NeonLateShift.QaUnlocked = false;
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            NeonMissionJournal.Restore(journal);
            NeonRaceLeaderboard.Restore(board);
            NeonVillaGarageStorage.Restore(homes, null);
            SessionState.SetString(key, previousPath);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
    }

    private static string RunId() => Guid.NewGuid().ToString("N");

    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
        Debug.Log("NEON CREW PASS · " + detail);
    }
}
#endif
