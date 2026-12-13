"""Sammelt deutsche Anzeigetexte aus Laufzeit-Skripten und StoryData-JSON.
python extract.py > kandidaten.tsv   (Text<TAB>Quelle); interpolierte Strings als Vorlage mit {}."""
import re, os, json, sys, collections
ROOT = sys.argv[1] if len(sys.argv) > 1 else '.'
SKIPFILE = re.compile(r'(Qa|QA|Probe|Check|Validation|Audit|Proof|Test|Windows|Diagnostic|Capture|Benchmark|Bootstrap|Architecture|Architectural|Geometry|Exterior|Interior|Environment|Finish|Decor|Furniture|Materials|Scenery)[A-Za-z0-9]*\.cs$|/Editor/|Plugins/')
SKIPLINE = re.compile(r'Debug\.Log|new GameObject\(|\.name\b|Find\(|Resources\.Load|Shader\.|PlayerPrefs|AddComponent|"Assets/|CompareTag|LayerMask|SetFloat|SetColor|SetTexture|GetFloat|Animator|throw new|Exception\(|^\s*//|^\s*\*|\[Header|\[Tooltip|NeonLog|Console\.|WriteLine|AppendLine\(\$?"\[|Shader\.PropertyToID|ProfilerMarker|StartsWith|EndsWith|Contains\(|Path\.Combine|GetCommandLine')
GERMAN = re.compile(r'[äöüÄÖÜß]|\b(der|die|das|und|ist|nicht|mit|für|auf|zu|zum|zur|ein|eine|einen|dem|den|des|im|ins|vom|von|bei|noch|jetzt|wird|werden|kein|keine|Taste|drücken|Drücke|Weiter|Zurück|Abbrechen|Speichern|Laden|Einstellungen|Spiel|Rennen|Fahrzeug|Fahrzeuge|Wagen|Auto|Ziel|Runde|Runden|Zeit|Strecke|Karte|Weltkarte|Stadt|Polizei|Geld|Werkstatt|Haus|Kaufen|Verkaufen|Preis|Leistung|Gewicht|Gang|Bremse|Reifen|Getriebe|Aus|Ein|Hoch|Niedrig|Mittel|Ja|Nein|Wähle|wählen|Bestätigen|Auswählen|Fortsetzen|Beenden|Neu|Bereit|Lädt|läuft|Fahre|fahre|Folge|folge|Steig|Steige|steigen|Gib|gib|Hier|hier|Du|du|dein|Dein|deine|Deine|dich|dir|wir|Wir|uns|sie|Sie|er|Er|wie|Wie|wo|Wo|wenn|aber|oder|auch|schon|nur|mal|doch|sich|kann|kannst|musst|soll|hat|hast|habe|bin|bist|sind|war|Uhr|Nacht|Abend|Morgen|Wetter|Regen|Sonne|Nebel|Schnee|Grafik|Ton|Lautstärke|Musik|Steuerung|Kamera|Anzeige|Qualität|Auflösung|Vollbild|Fenster|Kantenglättung|Schatten|Sichtweite|Bewegungsunschärfe|Fahrer|Kapitel|Auftrag|Kunde|Lieferung|Belohnung|Bestzeit|Platz|Gegner|Ziellinie|Abschnitt|Strafe|Schaden|Kilometer|Gänge|Kupplung|Lenkung|Fahrhilfe|Fahrhilfen|Handbremse|Hupe|Licht|Blinker|Tür|Türen|Motorhaube|Kofferraum|Wohnung|Schlafzimmer|Küche|Terrasse|Einfahrt|Tor|Straße|Brücke|Hafen|Viertel|Bezirk|Innenstadt|Autobahn|Ausfahrt|Abfahrt|Kreuzung|Kreisel|Ampel|Verkehr|Fußgänger|Händler|Gebrauchtwagen|Handy|Nachricht|Nachrichten|Anruf|Kontakte|Fahrtenbuch|Lackierung|Felgen|Folierung|Kaufpreis|Kontostand|Guthaben|gekauft|verkauft|freigeschaltet|gesperrt|verfügbar|Erfolg|geschafft|verloren|gewonnen|Sieg|Niederlage)\b')
lit = re.compile(r'(\$@|@\$|\$|@)?"((?:[^"\\\n]|\\.|"")*)"')

def template(kind, body):
    if kind and '$' in kind:
        out, depth, i = [], 0, 0
        while i < len(body):
            c = body[i]
            if c == '{' and body[i:i+2] == '{{': out.append('{'); i += 2; continue
            if c == '}' and body[i:i+2] == '}}': out.append('}'); i += 2; continue
            if c == '{':
                d = 1; j = i + 1
                while j < len(body) and d:
                    if body[j] == '{': d += 1
                    elif body[j] == '}': d -= 1
                    elif body[j] == '"':
                        j += 1
                        while j < len(body) and body[j] != '"': j += 1
                    j += 1
                out.append('\x00'); i = j; continue
            out.append(c); i += 1
        body = ''.join(out)
    if kind and '@' in kind: body = body.replace('""', '"')
    else: body = body.encode('latin-1', 'backslashreplace').decode('unicode_escape', 'replace') if '\\' in body else body
    return body.replace('\x00', '{}')

found = collections.OrderedDict()
def add(t, src):
    t = t.strip('\r')
    if len(t) < 2 or not re.search(r'[A-Za-zÄÖÜäöüß]{2}', t): return
    if not GERMAN.search(t): return
    if re.fullmatch(r'[\w.\-/{}]+', t) and not re.search('[äöüÄÖÜß]', t) and not re.fullmatch(r'[A-ZÄÖÜ][a-zäöüß]+', t): return
    found.setdefault(t, src)

for dp, dn, fn in os.walk(os.path.join(ROOT, 'Assets')):
    for f in sorted(fn):
        p = os.path.join(dp, f).replace('\\', '/')
        if not f.endswith('.cs') or SKIPFILE.search(p): continue
        if 'ThirdParty' in p or 'ExternalPacks' in p: continue
        for line in open(p, encoding='utf-8-sig', errors='replace'):
            if SKIPLINE.search(line): continue
            for m in lit.finditer(line):
                try: add(template(m.group(1), m.group(2)), p)
                except Exception: pass

def walk(v, src):
    if isinstance(v, str): add(v, src)
    elif isinstance(v, list): [walk(x, src) for x in v]
    elif isinstance(v, dict): [walk(x, src) for x in v.values()]
sd = os.path.join(ROOT, 'Assets/Resources/StoryData')
for f in sorted(os.listdir(sd)):
    if f.endswith('.json'): walk(json.load(open(os.path.join(sd, f), encoding='utf-8-sig')), 'StoryData/' + f)

sys.stdout.reconfigure(encoding='utf-8')
for t, s in found.items(): print(t.replace('\n', '\\n').replace('\t', '\\t') + '\t' + s.split('Assets/')[-1])
