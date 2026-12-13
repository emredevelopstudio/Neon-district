using System;

internal static class NeonWorkshopCatalog
{
    internal const int First = 38;
    internal const int Air = First, Cooling = 39, Intake = 40, Fuel = 41, Induction = 42, Electric = 43,
        Ignition = 44, Ecu = 45, Block = 46, Cam = 47, Head = 48, Headers = 49, Exhaust = 50,
        Clutch = 51, Nitro = 52, Suspension = 53, Differential = 54, Tires = 55, Brakes = 56,
        Handbrake = 57, Sway = 58, End = 59;

    internal readonly struct Variant
    {
        internal readonly string Name, Grade;
        internal readonly int Stage;
        internal readonly float Calibration;
        internal Variant(string name, string grade, int stage, float calibration = 0f)
        { Name = name; Grade = grade; Stage = stage; Calibration = calibration; }
    }

    internal sealed class Part
    {
        internal readonly string Name, Description;
        internal readonly int LegacyCategory;
        internal readonly Variant[] Variants;
        internal Part(string name, int legacyCategory, string description, params Variant[] variants)
        { Name = name; LegacyCategory = legacyCategory; Description = description; Variants = variants; }
    }

    private static readonly Variant Stock = new Variant("Serie", "", 0);
    private static Variant V(string name, string grade, int stage, float calibration = 0f) => new Variant(name, grade, stage, calibration);

    internal static readonly int[] Power = { Air, Cooling, Intake, Fuel, Induction, Electric, Ignition, Ecu, Block, Cam, Head, Headers, Exhaust, Clutch, Nitro,
        Suspension, Differential, Tires, Brakes, Handbrake, Sway };
    private static readonly int[] SuspensionParts = { Suspension, Sway };
    private static readonly int[] BrakeParts = { Tires, Brakes, Handbrake };
    private static readonly int[] DriveParts = { Differential };

    internal static int[] Group(int section) => section == 2 ? SuspensionParts : section == 4 ? BrakeParts : section == 5 ? DriveParts : Power;

    private static readonly Part[] Parts = {
        new Part("Luftfilter", 26, "Filter und Luftführung bestimmen den Durchsatz vor der Ansaugbrücke.", Stock,
            V("Austauschfilter", "Sport", 1), V("Kurze Ansaugführung", "Racing", 2), V("Kaltluftansaugung", "Elite", 4)),
        new Part("Kühlsystem", 28, "Der Ladeluftkühler schafft Reserven für verdichtete Ansaugluft.", Stock,
            V("Ladeluftkühler 26 × 6", "Sport", 1), V("Ladeluftkühler 31 × 8", "Performance", 2),
            V("Ladeluftkühler 31 × 10", "Racing", 3), V("Ladeluftkühler 34 × 10", "Elite", 4)),
        new Part("Ansaugbrücke", -1, "Die Ansaugbrücke verteilt Luft auf die Zylinder. Größere Drosselklappen ändern den Durchsatz.", Stock,
            V("Nachrüst-Ansaugbrücke", "Sport", 1), V("Große Drosselklappe", "Racing", 2), V("Extragroße Drosselklappe", "Elite", 3)),
        new Part("Kraftstoffsystem", 27, "Pumpe, Einspritzung und Kraftstoffleiste versorgen den Motor bei höherer Last.", Stock,
            V("Nachrüst-Kraftstoffpumpe", "Sport", 1), V("Hochleistungs-Kraftstoffpumpe", "Performance", 2),
            V("Kraftstoffleisten-Kit", "Racing", 3), V("Eigenständiges Kraftstoffsystem", "Elite", 4)),
        new Part("Motoraufladung", 17, "Turbo und Kompressor sind alternative Einbauten. Die Auswahl verändert den Drehmomentaufbau.", Stock,
            V("Turbo TC1-A-TUNER", "Sport", 1, 0), V("Kompressor SC-V1-TUNER", "Sport", 1, -1),
            V("Turbo TC2-A-PRO", "Performance", 2, 0), V("Turbo TC2-B-PRO", "Performance", 2, 1), V("Turbo TC2-C-PRO", "Performance", 2, 2),
            V("Kompressor SC-V2-PRO", "Performance", 2, -1),
            V("Turbo TC3-A-HYBRID", "Racing", 3, 0), V("Turbo TC3-B-HYBRID", "Racing", 3, 1), V("Turbo TC3-C-HYBRID", "Racing", 3, 2),
            V("Turbo TC3-D-HYBRID", "Racing", 3, 3), V("Turbo TC3-E-HYBRID", "Racing", 3, 4), V("Kompressor SC-V3-HYBRID", "Racing", 3, -1),
            V("Turbo TC4-A-RACE", "Elite", 4, 0), V("Turbo TC4-B-RACE", "Elite", 4, 1), V("Turbo TC4-C-RACE", "Elite", 4, 2),
            V("Turbo TC4-D-RACE", "Elite", 4, 3), V("Turbo TC4-E-RACE", "Elite", 4, 4), V("Turbo TC4-F-RACE", "Elite", 4, 5),
            V("Turbo TC4-G-RACE", "Elite", 4, 6), V("Kompressor SC-V4-RACE", "Elite", 4, -1)),
        new Part("Elektriksystem", -1, "Kabel und Masseverbindungen stabilisieren die elektrische Versorgung unter Last.", Stock,
            V("Nachrüst-Verkabelung", "Sport", 1), V("Verlegter Kabelbaum", "Elite", 2)),
        new Part("Zündung", 36, "Mehrfachfunken ändern den Drehmomentaufbau, besonders bei niedriger Drehzahl.", Stock,
            V("Mehrfachfunken-Zündanlage", "Sport", 1), V("Hochleistungs-Mehrfachfunkenzündung", "Racing", 3),
            V("Renn-Mehrfachfunkenzündung", "Elite", 4)),
        new Part("Steuergerät", 18, "Die Motorsteuerung stimmt Einspritzung und Zündzeitpunkt auf die Einbauten ab.", Stock,
            V("ECU-Flash", "Sport", 1), V("Plug-and-Play-Steuergerät", "Racing", 2), V("Eigenständiges Steuergerät", "Elite", 4)),
        new Part("Motorblock", 16, "Die Blockabstimmung erhöht das nutzbare Drehmoment über das Drehzahlband innerhalb der fahrzeugspezifischen Ausbaugrenze.", Stock,
            V("Gehonter Block v1", "Sport", 1, .55f), V("Gehonter Block v2", "Sport+", 1, 1.1f), V("Block mit Laufbuchsen v3", "Performance", 2, 1.65f),
            V("Bearbeiteter Block mit Laufbuchsen v4", "Performance+", 2, 2.2f), V("Vormontierter Block v5", "Racing", 3, 2.8f),
            V("Elite-vorbereiteter Block v6", "Racing+", 3, 3.4f), V("Rennvorbereiteter Block v7", "Elite", 4, 4f)),
        new Part("Nockenwelle", 35, "Ventilöffnungszeiten und Hub verändern den Verlauf der Leistung bei höheren Drehzahlen.", Stock,
            // Neon District display grades requested for consistent tier colours;
            // concrete reference names, saved order and physical calibration stay intact.
            V("Elite.5 · 240 Ein / 211 Aus", "Sport", 1, .8f), V("Elite.4 · 243 Ein / 283 Aus", "Sport+", 2, 1.6f),
            V("Elite.3 · 263 Ein / 310 Aus", "Performance", 2, 2.4f), V("Elite.2 · 308 Ein / 277 Aus", "Racing", 3, 3.2f),
            V("Elite.1 · 312 Ein / 283 Aus", "Elite", 4, 4f)),
        new Part("Zylinderkopf", 34, "Bearbeitete Kanäle verbessern den Gaswechsel und erweitern das nutzbare Drehmomentband.", Stock,
            V("Polierter Zylinderkopf", "Sport", 1), V("Gehonter Zylinderkopf", "Racing", 2), V("Kanalbearbeiteter Zylinderkopf", "Elite", 4)),
        new Part("Auspuffkrümmer", -1, "Rohrführung und Sammler verändern die Abgasströmung direkt am Motor.", Stock,
            V("Gleichlanger Krümmer · EL", "Sport", 1), V("Ungleichlanger Krümmer · UEL", "Performance", 2),
            V("Rennkrümmer", "Racing", 3), V("Titankrümmer", "Elite", 4)),
        new Part("Auspuffsystem", 24, "Die Abgasanlage hinter dem Krümmer verändert den Durchsatz bei hoher Last.", Stock,
            V("Rennabgasanlage mit Kat", "Sport", 1), V("Rennabgasanlage ohne Kat", "Performance", 2),
            V("Ohne Kat und Resonator", "Racing", 3), V("Komplette Rennabgasanlage", "Elite", 4)),
        new Part("Kupplung", 19, "Die Kupplung bestimmt die Schaltpause. Die Getriebeabstimmung von Neon District ist separat einstellbar.", Stock,
            V("Kupplung · 0,40 s", "Sport", 1, .4f), V("Kupplung · 0,30 s", "Sport+", 2, .3f),
            V("Kupplung · 0,20 s", "Performance", 3, .2f), V("Kupplung · 0,10 s", "Racing", 4, .1f),
            V("Kupplung · 0,05 s", "Elite", 5, .05f)),
        new Part("Nitrosystem", -1, "Zeit-Nitro füllt sich mit der Zeit. Aktions-Nitro gewinnt Ladung durch Driften zurück.", V("Ohne Nitrosystem", "", 0),
            V("Zeit-Nitro · 5 lb", "Sport", 1, 1), V("Aktions-Nitro · 5 lb", "Sport", 1, -1),
            V("Zeit-Nitro · 10 lb", "Racing", 2, 1), V("Aktions-Nitro · 10 lb", "Racing", 2, -1),
            V("Zeit-Nitro · 15 lb", "Elite", 3, 1), V("Aktions-Nitro · 15 lb", "Elite", 3, -1)),
        new Part("Fahrwerk", -1, "Das verbaute Fahrwerk verändert Federung und Dämpfung. Die Feinabstimmung wirkt auf dem gewählten Kit.", Stock,
            V("Halb einstellbares Fahrwerk", "Sport", 1), V("Einstellbares Fahrwerk", "Racing", 2), V("Voll einstellbares Fahrwerk", "Elite", 3)),
        new Part("Differenzial", -1, "Das Sperrdifferenzial verteilt Drehmoment zwischen den angetriebenen Rädern.", Stock,
            V("Halb einstellbares Differenzial", "Sport", 1), V("Einstellbares Differenzial", "Racing", 2),
            V("Voll einstellbares Differenzial", "Elite", 3)),
        new Part("Reifen", 22, "Grip-Reifen erhöhen die Seitenhaftung. Drift-Reifen lassen sich leichter quer stellen.", Stock,
            V("E/T-G1-BLNCD-GRP", "Sport", 1, 1), V("E/T-D1-BLNCD-DRFT", "Sport", 1, -1),
            V("E/T-G2-MID-GRP", "Sport+", 2, 1), V("E/T-D2-MID-DRFT", "Sport+", 2, -1),
            V("E/T-G3-PLUS-GRP", "Performance", 3, 1), V("E/T-D3-PLUS-DRFT", "Performance", 3, -1),
            V("E/T-G4-EXESS-GRP", "Racing", 4, 1), V("E/T-D4-EXESS-DRFT", "Racing", 4, -1),
            V("E/T-G5-XTREME-GRP", "Elite", 5, 1), V("E/T-D5-XTREME-DRFT", "Elite", 5, -1)),
        new Part("Bremsen", -1, "Scheiben und Beläge erhöhen die Bremskraft. Die Stärke lässt sich separat feinabstimmen.", Stock,
            V("Halb einstellbare Bremsen", "Sport", 1), V("Voll einstellbare Bremsen", "Elite", 2)),
        new Part("Handbremse", -1, "Das Handbrems-Kit bestimmt das verfügbare Bremsmoment an der Hinterachse.", Stock,
            V("Halb einstellbare Handbremse", "Sport", 1), V("Voll einstellbare Handbremse", "Elite", 2)),
        new Part("Stabilisatoren", -1, "Ein steiferes Kit senkt die Wankneigung. Der vorhandene Regler bestimmt die Feinabstimmung.", Stock,
            V("Halb einstellbare Stabilisatoren", "Sport", 1), V("Einstellbare Stabilisatoren", "Racing", 2),
            V("Voll einstellbare Stabilisatoren", "Elite", 3))
    };

    internal static bool Contains(int item) => item >= First && item < End;
    internal static Part Get(int item) => Parts[item - First];
    internal static Variant Selection(int item, int stored) => Get(item).Variants[Math.Max(0, stored - 1)];
    internal static int ClubRank(int item, int variant) =>
        (item is Suspension or Differential or Sway or Headers) && Get(item).Variants[variant].Stage >= 3
            ? NeonClubUnlocks.ShiftLead : 0;
    internal static int Stage(int[] levels, int item, int fallback = 0) =>
        levels[item] > 0 ? Selection(item, levels[item]).Stage : fallback;

    internal static int Price(int item, int variant)
    {
        var variants = Get(item).Variants;
        int stage = variants[variant].Stage;
        if (stage == 0) return 0;
        int option = 0, options = 0;
        for (int i = 1; i < variants.Length; i++)
        {
            if (variants[i].Stage != stage) continue;
            if (i < variant) option++;
            options++;
        }
        return StagePrice(stage, item == Induction || item == Block || item == Tires, option, options);
    }

    internal static int StagePrice(int stage, bool major = false, int option = 0, int options = 1)
    {
        (int low, int high) = stage switch
        {
            1 => (2500, 4500),
            2 => (6000, 10000),
            3 => (12000, 18000),
            4 => (20000, 28000),
            5 => (29000, 35000),
            _ => (0, 0)
        };
        int step = (high - low) / 4;
        return low + step * (major ? 2 : 0) + step * 2 * option / Math.Max(1, options - 1);
    }

    internal static int LegacyVariant(int item, int stage, bool compressor = false)
    {
        if (stage == 0) return 0;
        var variants = Get(item).Variants;
        int nearest = 0, distance = int.MaxValue;
        for (int i = 1; i < variants.Length; i++)
        {
            if (item == Induction && (variants[i].Calibration < 0f) != compressor) continue;
            if (item == Tires && variants[i].Calibration < 0f) continue;
            int delta = Math.Abs(variants[i].Stage - stage);
            if (delta >= distance) continue;
            nearest = i;
            distance = delta;
        }
        return nearest;
    }
}
