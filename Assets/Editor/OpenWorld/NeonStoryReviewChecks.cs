using System;
using System.IO;
using System.Linq;
using UnityEngine;

public static class NeonStoryReviewChecks
{
    public static void Run()
    {
        NeonPrologueChecks.RunStoryPacing();
        var bake = Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        NeonSceneAwakens.CheckStoryPacing(NeonEuropeanRoadNetwork.RestoreExactBake(bake));
        CheckArchiveAndRivals();
        NeonCareerChecks.Run();
        NeonLateShiftChecks.Run();
        NeonUsedCarChecks.Run();
        NeonPolicePursuitChecks.Run();
        Debug.Log("NEON STORY REVIEW PASS");
    }

    private static void CheckArchiveAndRivals()
    {
        var finale = NeonFinalEpilogue.Current;
        var sideB = finale.tapes.Single(t => t.id == NeonFinalEpilogue.EastGate);
        var terrace = finale.tapes.Single(t => t.id == NeonFinalEpilogue.Lookout);
        Check(sideB.title == "Seite B · Der Schlüssel" && sideB.location.Contains("Handschuhfach") &&
            sideB.location.Contains("Aufnahme am Osttor") && sideB.location.Contains("Abgespielt am Midnight Yard") &&
            sideB.text.Contains("Martins Kleine") && terrace.title == "Seite C · Der letzte Halt der Nachtfahrt" &&
            finale.tapes[0].id == NeonFinalEpilogue.SideA && finale.tapes[0].title == "Seite A · Donnerstag" &&
            finale.tapes[0].text == NeonPrologueData.Current.pickup.cassette.text, "archive labels and recording provenance");

        string readme = File.ReadAllText("Assets/Resources/StoryDialogue/README_CLIPS.md");
        string priority = readme.Split("## Priorität 1 – Erste deutsche Sprachclips")[1].Split("## ")[0];
        string[] clips = { NeonJourneyData.Current.invitation.id, sideB.id, terrace.id, NeonFinalEpilogue.FinalTape };
        Check(priority.Contains("`Assets/Resources/StoryDialogue/de/`") && priority.Split('\n').Count(l => l.TrimEnd().EndsWith(".wav` |")) == 4 &&
            clips.All(id => priority.Contains($"`{id}` | `{id}.wav`")), "four priority clips resolve to their actual runtime IDs");

        var rivals = NeonLateShiftData.Current;
        Check(rivals.kreidestrich.Contains("Selin Aydin") && rivals.kreidestrich.Contains("Kreide vom Driftkai") &&
            rivals.fahrerlager.Contains("Cem Vogt") && NeonCharacterRegistry.Load("cem").Asset != null &&
            NeonCharacterRegistry.Load("hana").Asset != null && rivals.schluessel.ziel.Contains("Midnight Yard"),
            "early rival dialogue, imported characters and Hana's arrival data");
    }

    private static void Check(bool condition, string details)
    {
        if (!condition) throw new InvalidOperationException(details);
        Debug.Log("STORY REVIEW PASS · " + details);
    }
}
