using System;
using UnityEngine;

internal sealed partial class NeonSceneAwakens
{
    enum Place { Osttor, Gleis, Aushang, Westbogen, Fontanelles, Ridge, Terrasse, Garage }
    enum ActionKind { Speak, Ride, Decide, Race, Car, ReadRoute, Signal, Tape, Toast }
    enum Road { None, Archive, Fox, Help, Parade }
    enum ChapterMission { Names, Tail, Invite, Race, Help, Home, Map, Rehearsal, Lookout, Evening, Selection, Signal, Night, Recording, Tradition }
    sealed class Moment
    {
        internal readonly Place place;
        internal readonly ActionKind kind;
        internal readonly string who, instruction, words;
        internal readonly Road road;
        internal Moment(Place place, ActionKind kind, string who, string instruction, string words, Road road = Road.None)
        { this.place = place; this.kind = kind; this.who = who; this.instruction = instruction; this.words = words; this.road = road; }
    }
    sealed class Episode
    {
        internal readonly string id, title;
        internal readonly Moment[] moments;
        internal Episode(string id, string title, params Moment[] moments)
        { this.id = id; this.title = title; this.moments = moments; }
    }
    static Moment Talk(Place p, string who, string task, string words) => new Moment(p, ActionKind.Speak, who, task, words);
    static Moment Ride(Place p, Road road, string who, string task) => new Moment(p, ActionKind.Ride, who, task, null, road);
    static Episode[] book => episodes ??= CreateEpisodes();
    static Episode[] episodes;
    static Episode[] CreateEpisodes() => new Episode[] {
        new Episode("night-names", "5.1 · Alte Bekannte",
            Talk(Place.Osttor,"Begleitung","Nach der letzten Schicht fragen",""),
            Ride(Place.Osttor,Road.Archive,"Begleitung","Mit der alten Schicht zum Midnight Yard fahren"),
            Talk(Place.Gleis,"Jona","Den Fahrer vom Paketdienst treffen","Auf euren Fotos ist meine Mutter. Nachts hat sie hier die Tourenzettel geholt. Auf einen hat sie eure Treffzeit geschrieben."),
            Talk(Place.Aushang,"Martin","Martin am alten Aushang besuchen","Den Zettel erkenne ich. Mein Fox durfte nie vorne stehen. Komm morgen am Westbogen vorbei, dann zeige ich dir, warum.")),
        new Episode("night-tail","5.2 · Martins Erinnerung",
            Talk(Place.Westbogen,"Martin","Martin am Fox besuchen","Im Spiegel hab ich immer die leere Straße gesucht. Solange ich noch ein Licht sah, war jemand hinter mir."),
            Ride(Place.Westbogen,Road.Fox,"Martin","Martin und Jona bis Fontanelles begleiten"),
            Talk(Place.Fontanelles,"Jona","Bei Jonas Wagen nachsehen","Beim Abbiegen war ich kurz allein. Dann hab ich den Fox gesehen. Jetzt verstehe ich, wozu der letzte Wagen da ist.")),
        new Episode("night-invites","5.3 · Die Einladung",
            new Moment(Place.Fontanelles,ActionKind.Decide,"Mira","Persönlich einladen oder Jona die Einladung weitergeben",""),
            Talk(Place.Gleis,"Niko","Die ersten Ankömmlinge begrüßen","Hör mal, drei Motoren, alle verschieden unrund. Wie früher. Weißt du was? Wir sind alle mit der Schicht aufgewachsen. Du bist der Erste, der einfach so gekommen ist.")),
        new Episode("night-ridge","6.1 · Leylas Herausforderung",
            Talk(Place.Ridge,"Leyla","Leylas Richtzeit annehmen","Eine saubere Runde, dein eigenes Auto. Unter drei Minuten schuld ich dir einen Kaffee. Wenn es länger dauert, trinken wir ihn trotzdem."),
            new Moment(Place.Ridge,ActionKind.Race,"Leyla","Eine gezeitete Runde auf Neon Ridge fahren",""),
            Talk(Place.Ridge,"Leyla","Zurück im Fahrerlager mit Leyla sprechen","")),
        new Episode("night-help","6.2 · Mehr als Geschwindigkeit",
            Talk(Place.Ridge,"Jona","Jona vor dem Fahrerlager treffen","Mein Telefon lädt nicht. Wenn wir uns verlieren, hab ich nur den Zettel mit Martins Adresse. Fährst du mit?"),
            Ride(Place.Ridge,Road.Help,"Jona","Mit Jona zu Martins Stellplatz fahren"),
            Talk(Place.Westbogen,"Jona","Zu Fuß am Yaris den Anschluss prüfen","Da ist die Sicherung. Halt mal die Lampe. Ja, das Ladesymbol ist zurück!"),
            Talk(Place.Westbogen,"Martin","Martin den Wagenschlüssel zurückgeben","Du bist geblieben, obwohl deine Runde längst zu Ende war. Ich war in der letzten Nacht nicht hinten. Leyla hat mir das nie verziehen, und ich hab ihr nie gesagt, warum.")),
        new Episode("night-home","6.3 · Dein eigener Weg",
            new Moment(Place.Garage,ActionKind.Car,"Mira","In der eigenen Garage den Lieblingswagen vormerken","")),
        new Episode("night-map","7.1 · Die Route zusammenstellen",
            Talk(Place.Gleis,"Mira","Die Gruppe am Midnight Yard treffen","Ich habe den alten Plan mitgebracht. Niko hat die Kurven eingezeichnet. Rate mal, wer vergessen hat, einen Endpunkt zu setzen."),
            new Moment(Place.Gleis,ActionKind.ReadRoute,"Niko","Hinweg und Rückweg auf der Streckenkarte prüfen","Oben ist Platz. Diesmal schreiben wir auch die Rückfahrt hin. Ich weiß noch, wie das allein im Dunkeln war.")),
        new Episode("night-rehearsal","7.2 · Die Funkprobe",
            Talk(Place.Gleis,"Martin","Die Reihenfolge für die Probe absprechen","Mira hält Funkkontakt, Niko kennt den Weg. Ganz hinten bin ich. Steig ein und prüf kurz, ob du mich hörst."),
            new Moment(Place.Gleis,ActionKind.Signal,"Martin","Im eigenen Wagen am Südplatz die Funkprobe bestätigen",
                NeonJourneyData.Current.soundcheck)),
        new Episode("night-lookout",NeonJourneyData.Current.briefingTitle,
            Talk(Place.Gleis,"Niko",NeonJourneyData.Current.briefingTask,NeonJourneyData.Current.briefing),
            // Seite B plays first, then Leyla answers and Mira closes the evening (NeonJourneyData.dismiss).
            Talk(Place.Gleis,"Leyla",NeonJourneyData.Current.dismissTask,"Zwölf Jahre hab ich gedacht, er hat uns in der letzten Nacht sitzen lassen. Und er war im Kreißsaal. Gib mir bis morgen.")),
        new Episode("night-evening","8.1 · Der große Abend",
            Talk(Place.Gleis,"Mira","Am Midnight Yard den Abend eröffnen","Heute ist es so weit. Wir warten am Midnight Yard."),
            Talk(Place.Gleis,"Martin","Die zurückgekehrten Fahrer begrüßen","Der Fox hat heute frisch geputzte Spiegel. Der Rest durfte so bleiben.")),
        new Episode("night-car","8.2 · Die Fahrzeugwahl",
            new Moment(Place.Gleis,ActionKind.Car,"Mira","Im eigenen Wagen die Fahrzeugwahl bestätigen","")),
        new Episode("night-signal","8.3 · Der Start",
            Talk(Place.Gleis,"Leyla","Vor dem Start zu Leyla gehen","Martin. Ich hab Seite B gehört. Hinten ist dein Platz. War er immer."),
            new Moment(Place.Gleis,ActionKind.Signal,"Martin","Im eigenen Wagen zweimal kurz hupen","Hinten ist vollständig. Fahr los, Niko.")),
        new Episode("night-drive","8.4 · Die große gemeinsame Ausfahrt",
            new Moment(Place.Gleis,ActionKind.Signal,"Mira","Dem Konvoi die Abfahrt bestätigen","Alle hören dich."),
            Ride(Place.Gleis,Road.Parade,"Niko","Die Nachtfahrt gemeinsam zu Ende fahren")),
        new Episode("night-tape","8.5 · Der letzte Halt",
            new Moment(Place.Terrasse,ActionKind.Tape,"Kassette · Seite C","Zu Fuß am Abspieler Seite C anhören",
                TapeText(NeonFinalEpilogue.Lookout,"Die Schranke ist unten. Leyla? Da. Martin? Da. Gut. Niko, wenn du das mal hörst: Das war unser Donnerstag. Ich wollte wissen, wie er klingt.")),
            // Two short honks under his window: "der Letzte ist da". The window lights up (NeonSceneAwakens.FatherWindow).
            new Moment(Place.Terrasse,ActionKind.Signal,"Niko","Im eigenen Wagen unter seinem Fenster zweimal kurz hupen","Da. Das Licht.")),
        new Episode("night-tradition","8.6 · Eine neue Tradition",
            new Moment(Place.Terrasse,ActionKind.Toast,"Mira","Den nächsten gemeinsamen Abend vereinbaren","Donnerstag wieder? Diesmal schreibst du die Einladung. Ich halte dir deinen Platz frei."))
    };
    internal const string RepeatJourneyId = "night-thursday";
    internal static bool LegacyJourneyUnlocked => SideCEntry?.step == Done;
    internal static bool ChapterNineComplete => LegacyJourneyUnlocked && JourneyIndex() == book.Length;
    static int JourneyIndex() => JourneyIndex(NeonMissionJournal.Current);
    static int JourneyIndex(NeonMissionJournal.State journal)
    {
        for (int i = 0; i < book.Length; ++i)
            if ((NeonMissionJournal.Find(journal, book[i].id)?.step ?? 0) < book[i].moments.Length) return i;
        return book.Length;
    }

    internal static int StoryChapter(NeonMissionJournal.State journal)
    {
        if (NeonMissionJournal.Find(journal, SideCMissionId)?.step != Done)
            return CurrentMission(journal) <= Ids.Length ? 3 : 4;
        int index = JourneyIndex(journal);
        if (index < (int)ChapterMission.Race) return 5;
        if (index < (int)ChapterMission.Map) return 6;
        if (index < (int)ChapterMission.Evening) return 7;
        return index < book.Length ? 8 : 9;
    }
    static string JourneyJournalTitle => Key + "   " + JourneyTitle;
    static string JourneyTitle { get { int index = JourneyIndex(); return index == book.Length ? "9 · Deine Stadt" : book[index].title; } }
    static bool ValidVehicleKey(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
        foreach (char c in id) if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_')) return false;
        return true;
    }
    static bool IsLegacyRehearsalDrive(NeonMissionJournal.Entry entry) =>
        entry?.id == "night-rehearsal" && entry.step == 1 && entry.metres > 0;

    internal static bool ValidJourneyEntry(NeonMissionJournal.Entry e)
    {
        if (e.id == RepeatJourneyId) return e.routeVersion == 1 && e.choice == 0 && (e.step == 1 || e.step == 2 && e.metres == 0);
        int i = Array.FindIndex(book, b => b.id == e.id);
        if (i < 0) return true;
        var ep = book[i];
        if (e.routeVersion != 1 || e.step < 1 || e.step > ep.moments.Length) return false;
        if (e.metres != 0 && !IsLegacyRehearsalDrive(e) &&
            (e.step >= ep.moments.Length || ep.moments[e.step].kind != ActionKind.Ride)) return false;
        bool choice = i == (int)ChapterMission.Invite || i == (int)ChapterMission.Race && e.step >= 2;
        bool vehicle = i == (int)ChapterMission.Home || i == (int)ChapterMission.Selection || i == (int)ChapterMission.Night;
        return (choice ? e.choice == 1 || e.choice == 2 : e.choice == 0) &&
               (vehicle ? ValidVehicleKey(e.vehicle) : string.IsNullOrEmpty(e.vehicle));
    }
}
