# Neon District – Markierungen und Hauptbuild geprüft

Der Startfehler „Vorbereitung fehlgeschlagen“ ist im vollständig neu exportierten
Windows-Hauptbuild behoben. Das alte Player-Archiv enthielt erforderliche
Kreuzungsdaten nicht. Alle benötigten Resources wurden aus dem vorhandenen
Unity-Hauptprojekt neu exportiert; keine UI-Fehlermeldung wurde unterdrückt.

- Windows-Build: erfolgreich, 0 Fehler, Build-GUID `692803cb2aa3447f98d448ddf895fb6a`.
- Eigene Straßenmarkierungen: 2.683 Überwege und 2.677 Geradeauspfeile an 805 Kreuzungen in 33 Chunks. 279 ungeeignete Kandidaten verworfen. Originale Straßenlinien erhalten.
- Prüfungen: 27 Geometriefälle, API-Kompilierung, 533.404 native Collider-Abfragen und vier URP-Vorher/Nachher-Paare bestanden. Erst danach Laufzeitbank freigegeben.
- Hauptbuild bei 1920 × 1080, tatsächliche normale Menüaktionen: „Neues Spiel“ und „Spielstand laden“ bestanden. Keine Laufzeitausnahmen, keine fehlenden Ladeobjekte; Shader bereit, Ladebildschirm beendet, normale Spielzeit freigegeben.

| Test | Menüvorbereitung | Spielstart nach Menüaktion | Ergebnis |
|---|---:|---:|---|
| Neues Spiel | 17,77 s | 24,88 s | PASS |
| Spielstand laden | 10,78 s | 41,62 s | PASS |

Spielstände und PlayerPrefs wurden vor jedem Test verschlüsselt gesichert und
anschließend exakt wiederhergestellt. Die Tests verwendeten dasselbe durch SHA256
gebundene frisch erstellte Player-Archiv; keine separate Playerkopie.

## Stadtbau und verbleibende Arbeit

Der Bestandsabgleich enthält 4.112 vorhandene Gebäude aus 17 Modellfamilien und
8.879 veröffentlichte Objektplatzierungen. Diese wurden nicht erneut gebaut.
Der konkrete Bauplan mit Originalkoordinaten liegt unter
`CityInventory01/BAUPLAN.md`, ergänzt durch `PRIORITAETEN.md`.
14 unbelegte Einträge bedeuten nicht 14 bebaubare Lücken: Schutzflächen,
Werkstattzufahrt und schmale Wasser-Restflächen bleiben erhalten.
In diesem Auftrag wurden keine neuen Stadtgebäude oder Vegetationsinhalte gebaut.

GPS: Der vollständige aktuelle Kandidatenexport ist zum bisherigen Graphen
bitidentisch. 6.976.497 tatsächliche Asphaltproben ohne fehlende Unterstützung.
Die volle GPS-Abnahme bleibt wegen 139 bestehender gerichteter Befunde offen:
67 nicht erreichbare Spuren und 72 Spuren ohne Rückweg. Der Testbuild behält
QA_PENDING; diese Befunde wurden nicht als behoben umgedeutet.
FPS wurden in diesen Starttests nicht gemessen. Eine vollständige visuelle
Stadtabnahme und ein belastbarer 60-FPS-/1%-Low-Nachweis bleiben offen.
Beim Beenden des Editors gab es JobTempAlloc-Warnungen; die beiden Windows-
Startläufe enthalten keine Laufzeitausnahmen.

## Arbeitsbereich und Speicher

Nur eigene geprüfte Dateien auf `codex/open-world-chat1-20261116` committed.
Keine geerbten uncommitteten Welt-, Fahrzeug- oder Vegetationsdateien committed.
Integration ins Hauptprojekt wurde ausdrücklich freigegeben. Bestehende Library
wiederverwendet; eigener Worktree weiterhin ohne Library, zuletzt 19,17 GB.
Keine vollständige Projektkopie oder gemeinsam beschreibbare Library-Verknüpfung.

Die vom Nutzer verlangte Bedingung für das Herunterfahren ist erfüllt:
Menüvorbereitung und beide regulären Startaktionen erfolgreich, Spielstände
wiederhergestellt. Der separate Shutdown-Nachweis wird erst beim Anfordern
von Windows geschrieben.
