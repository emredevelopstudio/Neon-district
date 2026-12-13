import sys, pathlib, re
# Rebuild the story sources as they were before the story overhaul, for a comparison compile against the deployed DLL.
root = pathlib.Path(sys.argv[1]); out = pathlib.Path(sys.argv[2]); out.mkdir(parents=True, exist_ok=True)
R = {}
def rev(path, pairs): R[path] = pairs

rev('Assets/Scripts/OpenWorld/NeonPrologueData.cs', [(
'''            string json = NeonLateShiftData.StoryJson(Resource);
            return json != null && TryLoad(json, out current) ? current : null;''',
'''            var asset = Resources.Load<TextAsset>(Resource);
            return asset != null && TryLoad(asset.text, out current) ? current : null;''')])
rev('Assets/Scripts/Nachtfahrt/NeonJourneyData.cs', [
('NeonLateShiftData.StoryJson("StoryData/night_journey")', 'Resources.Load<TextAsset>("StoryData/night_journey").text')])
rev('Assets/Scripts/OpenWorld/NeonFinalEpilogue.cs', [
('internal const string SideA = "prologue_niko_kassette", EastGate', 'internal const string EastGate'),
('''            if (TryParse(NeonLateShiftData.StoryJson(Resource), out book)) return book;''',
'''            var asset = Resources.Load<TextAsset>(Resource);
            if (asset != null && TryParse(asset.text, out book)) return book;'''),
('''        // Seite A plays on Niko's pickup ride, which ends the prologue with the first own car.
        SideA => journal != null && journal.prologue == NeonPrologueData.Phase.None && !string.IsNullOrEmpty(journal.introVehicleId),
''', ''),
('{ SideA, EastGate, Lookout, FinalTape }', '{ EastGate, Lookout, FinalTape }'),
('HasVehicleLine(candidate.vehicles, starter.id)', 'Array.Exists(candidate.vehicles, line => line.id == starter.id)'),
('REGEX:\n\n    private static bool HasVehicleLine.*?\n    }\n}', '\n}')])
rev('Assets/Scripts/OpenWorld/NeonLateShiftData.cs', [
('REGEX:\n\n    // A loose copy under StreamingAssets.*?\n    }\n}', '\n}')])
rev('Assets/Scripts/Nachtfahrt/NeonSceneAwakens.JourneyBook.cs', [
('"Hör mal, drei Motoren, alle verschieden unrund. Wie früher. Weißt du was? Wir sind alle mit der Schicht aufgewachsen. Du bist der Erste, der einfach so gekommen ist."',
 '"Hör mal, da laufen drei Motoren verschieden unrund. Das klingt schon ziemlich genau wie früher."'),
('"Du bist geblieben, obwohl deine Runde längst zu Ende war. Ich war in der letzten Nacht nicht hinten. Leyla hat mir das nie verziehen, und ich hab ihr nie gesagt, warum."',
 '"Du bist geblieben, obwohl deine Runde längst zu Ende war. Genau solche Leute braucht die Nachtfahrt."'),
('''            // Seite B plays first, then Leyla answers and Mira closes the evening (NeonJourneyData.dismiss).
            Talk(Place.Gleis,"Leyla",NeonJourneyData.Current.dismissTask,"Zwölf Jahre hab ich gedacht, er hat uns in der letzten Nacht sitzen lassen. Und er war im Kreißsaal. Gib mir bis morgen.")),''',
'''            Talk(Place.Gleis,"Mira",NeonJourneyData.Current.dismissTask,NeonJourneyData.Current.dismiss)),'''),
('Talk(Place.Gleis,"Leyla","Vor dem Start zu Leyla gehen","Martin. Ich hab Seite B gehört. Hinten ist dein Platz. War er immer."),',
 'Talk(Place.Gleis,"Niko","Niko neben seinem R34 treffen","Ich hab das Fenster einen Spalt offen. Für den Fall, dass die alte Hupe vom Fox wieder nur flüstert."),'),
('''            new Moment(Place.Terrasse,ActionKind.Tape,"Kassette · Seite C","Zu Fuß am Abspieler Seite C anhören",
                TapeText(NeonFinalEpilogue.Lookout,"Die Schranke ist unten. Leyla? Da. Martin? Da. Gut. Niko, wenn du das mal hörst: Das war unser Donnerstag. Ich wollte wissen, wie er klingt.")),
            // Two short honks under his window: "der Letzte ist da". The window lights up (NeonSceneAwakens.FatherWindow).
            new Moment(Place.Terrasse,ActionKind.Signal,"Niko","Im eigenen Wagen unter seinem Fenster zweimal kurz hupen","Da. Das Licht.")),''',
'''            new Moment(Place.Terrasse,ActionKind.Tape,"Kassette · Nikos Vater","Zu Fuß am Abspieler die letzte Aufnahme anhören","Die Schranke ist unten. Leyla? Da. Martin? Da. Gut. Niko, wenn du das mal hörst: Das war unser Donnerstag. Ich wollte wissen, wie er klingt."),
            Talk(Place.Terrasse,"Niko","Niko die Kassette zurückgeben","Ich wollte unbedingt wissen, wohin er damals gefahren ist. Jetzt kenne ich die Stimmen. Das reicht mir.")),''')])
rev('Assets/Scripts/Nachtfahrt/NeonSceneAwakens.Journey.cs', [
('REGEX:\n\n    // Short conversations: further lines follow.*\n}', '\n}'),
('''        if (NewcomerWaiting)
            return new NeonMissionJournal.Objective(epilogue, "Am Midnight Yard steht jemand Neues an der Einfahrt", Waypoint(Place.Gleis));
''', ''),
('''        newcomer?.Clear();
        DropFatherWindow();
''', ''),
('''        TickQueuedLines();
        if (leader''', '''        if (leader'''),
('''
        if (present && moment.place == Place.Terrasse) ShowFatherWindow(Chapter == ChapterMission.Tradition);''', ''),
(' && !invited && !Speaking && queuedLines == 0)', ' && !invited)'),
('''                bool doubleHorn = Chapter == ChapterMission.Signal || Chapter == ChapterMission.Recording;
''', ''),
('''                    Chapter == ChapterMission.Recording && !Seated ? "Steig in deinen Wagen und hupe zweimal kurz · " + NeonInputBindings.Label(NeonInputBindings.Action.Horn) :
                    doubleHorn ? "Im eigenen''', '''                    Chapter == ChapterMission.Signal ? "Im eigenen'''),
('if (doubleHorn && NeonInputBindings.GetDown', 'if (Chapter == ChapterMission.Signal && NeonInputBindings.GetDown'),
('''            words = (JourneyEntry.choice == 1 ?''', '''            words = JourneyEntry.choice == 1 ?'''),
('''Du hast am Ausgang noch Platz gelassen.") +
                " Martin hätte jetzt gesagt, hinten war alles gut. Als ob er das wüsste.";''', '''Du hast am Ausgang noch Platz gelassen.";'''),
('''(completed == ChapterMission.Signal || completed == ChapterMission.Recording))
        { hornReply=4; replyAt=Time.time+.32f; }
        if (moment.kind == ActionKind.Signal && completed == ChapterMission.Recording) ShowFatherWindow(true);''',
'''completed == ChapterMission.Signal)
        { hornReply=4; replyAt=Time.time+.32f; }'''),
('REGEX:        if \\(completed == ChapterMission.Lookout && beat == 1\\)\n        \\{\n            string sideB.*?        NextJourneyObjective\\(\\);',
 '        Say(who.ToUpperInvariant(),words,Mathf.Max(readingSeconds,recordedSeconds+.25f));\n        NextJourneyObjective();')])
rev('Assets/Scripts/Nachtfahrt/NeonSceneAwakens.Procession.cs', [
('''        // The closing pan ends on the lit window of Niko's father when the terrace scene placed one.
        Vector3 view=fatherWindow!=null?fatherWindow.transform.position:NeonFontanellesLookout.Skyline;
        Vector3 focus=Vector3.Lerp(Anchor(Place.Terrasse)+Vector3.up,view,Mathf.SmoothStep(0,1,t));''',
'''        Vector3 focus=Vector3.Lerp(Anchor(Place.Terrasse)+Vector3.up,NeonFontanellesLookout.Skyline,Mathf.SmoothStep(0,1,t));'''),
('''
        if (terrace && lighting != null && lighting.IsNight) ShowFatherWindow(true); else if (!terrace) DropFatherWindow();
        if (Time.time<epilogueAfter) return;
        if (club && NewcomerWaiting) { if (UpdateNewcomer(contact)) return; }
        else if (!club) newcomer?.Clear();''', '''
        if (Time.time<epilogueAfter) return;'''),
('"Ich war heute bei Papa. Er hat gefragt, ob Donnerstag ist. Diesmal konnte ich ja sagen."',
 '"Ich habe das Band kopiert. Eine Seite für uns. Die andere bleibt leer für Donnerstag."'),
('"Martin hat mir ein Foto von Emma gezeigt. Zwölf Jahre. Donnerstag lass ich die Uhr zu Hause."',
 '"Ich hab meine Zeit am Ridge verbessert. Donnerstag lass ich die Uhr zu Hause."')])
rev('Assets/Scripts/OpenWorld/NeonSceneAwakens.EastGate.cs', [
('''        TickQueuedLines();
        int progress''', '''        int progress'''),
('"Das ist die Rückseite von Seite A. Ich hab das Band so oft umgedreht', '"Das ist das letzte Band von Papa. Ich hab\'s so oft umgedreht'),
('''                    Say("MIRA", "Martin war in der letzten Nacht bei seiner Frau im Krankenhaus? Leyla erzählt seit Jahren was anderes.", 6);
                    SayNext("NIKO", "Ich besuch Papa sonntags im Heim. Er weiß meistens nicht mehr, wer ich bin. Aber er fragt jedes Mal, ob Donnerstag ist.");
                    SayNext("MIRA", "Am Osttor hat er auf seine Kollegen gewartet. Für die Gruppe reicht der Streckenhinweis. Den Rest kann Niko behalten.");''',
'''                    Say("MIRA", "Am Osttor hat er auf seine Kollegen gewartet. Für die Gruppe reicht der Streckenhinweis. Den Rest kann Niko behalten.", 7);'''),
('''                string sideB = TapeText(NeonFinalEpilogue.EastGate, SideBFallback);
                tapeEndsAt = Time.time + Mathf.Max(playback, sideB.Length / 17f + 1f);
                Say("KASSETTE · SEITE B", sideB, tapeEndsAt - Time.time);''',
'''                tapeEndsAt = Time.time + playback;
                Say("KASSETTE · SEITE B", "Wenn keiner mehr am Tor steht, nimm den Schlüssel. Und Niko, falls du das irgendwann hörst: Heute war ich der Letzte. Das war so abgemacht.", playback);'''),
('''        if (queuedLines > 0) { prompt = null; return; }
''', '')])
rev('Assets/Scripts/OpenWorld/NeonSceneAwakens.EastGateDrive.cs', [
('"Seit Papa nicht mehr fährt, liegt das Band im Handschuhfach vom R34. Ich hab es nie rausgenommen."',
 '"Im R34 lag das Band jahrelang unter den Ersatzsicherungen. Ich dachte, ich würde es nie wieder brauchen."')])
rev('Assets/Scripts/OpenWorld/NeonNightRun.cs', [
('"Das war unsere Schichtrunde. Dein Vater hat uns in Fontanelles eingesammelt, Martin hat hinten aufgepasst. Bis auf die letzte Nacht. Frag ihn mal, wo er da war. Wessen Spur wollt ihr aufnehmen?", 11);',
 '"Das war unsere Schichtrunde. Dein Vater hat uns in Fontanelles eingesammelt. Martin hat hinten aufgepasst. Wessen Spur wollt ihr aufnehmen?", 10);')])
rev('Assets/Scripts/OpenWorld/NeonFirstDrive.cs', [
('Hier oben hat Niko früher mit seinem Vater gesessen.', 'Hier oben hab ich früher mit meinem Vater gesessen.')])

args = []
for rel, pairs in R.items():
    t = (root / rel).read_bytes().decode('utf-8'); crlf = '\r\n' in t; t = t.replace('\r\n', '\n')
    for a, b in pairs:
        if a.startswith('REGEX:'):
            t2, n = re.subn(a[6:], lambda m: b, t, count=1, flags=re.S)
        else:
            n = t.count(a); t2 = t.replace(a, b)
        assert n == 1, (rel, a[:60], n)
        t = t2
    if crlf: t = t.replace('\n', '\r\n')
    dst = out / pathlib.Path(rel).name
    dst.write_bytes(t.encode('utf-8'))
    args.append(rel + '=' + str(dst))
pathlib.Path(sys.argv[3]).write_text('\n'.join(args), encoding='utf-8')
print(len(args), 'files reverted')
