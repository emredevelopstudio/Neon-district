# Five Districts – Die Stadt gehört den Schnellsten

*Open-world street racing in a neon city at night. Made with Unity 6. German language.*

**Fünf Bezirke. Fünf Bosse. Eine Kommissarin, die dich jagt.**
Du fängst mit einem Wohnwagen und einem Auto an – und fährst dich Bezirk für Bezirk an die Spitze der Stadt.
Straßenrennen bei Nacht, Regen auf dem Asphalt, Polizei im Rückspiegel.

<!-- Hier ein Titelbild oder GIF einfügen, z. B.: ![Five Districts](docs/titelbild.jpg) -->
<!-- Trailer-Link, sobald er auf YouTube ist: [▶ Trailer ansehen](https://youtube.com/...) -->

> **Status:** in Entwicklung. Prolog und Kapitel 1 sind spielbar, weitere Kapitel folgen.
> Ein Download kommt, sobald alle Inhalte frei weitergegeben werden dürfen.

---

## Worum geht es?

Die Stadt ist in fünf Bezirke aufgeteilt, und jeder Bezirk hat einen Boss mit eigener Crew.
Wer die Rennen gewinnt, bekommt den Bezirk. Kommissarin Hana sieht sich das nicht lange an:
Je weiter du kommst, desto härter wird die Polizei. Wird ein Rennen zu wild, hängt sie sich an dich –
und das Preisgeld gibt es erst, wenn du sie abgehängt hast.

## Was du im Spiel machst

- **Offene Stadt** mit Innenstadt, Boulevards, Wohnvierteln, Hafen, Autobahn, Bergstraßen und einer eigenen Rennstrecke
- **Story-Rennen** gegen Bezirksbosse und ihre Crews, dazu Sprints und Zeitfahren
- **Polizei** mit Fahndungsstufe – abhängen oder im Versteck abtauchen
- **Garage und Tuningwerkstatt**: Leistungsstufen, Tieferlegung, Lackierkabine, Prüfstand, Reparatur
- **Zuhause**: Start im Wohnwagen mit kleiner Garage, später Villen mit Blick über die Stadt
- **Tag, Nacht und Wetter**: Regen, Pfützen, die in der Sonne wieder trocknen, nasse Straßen mit Gischt
- **Lebende Stadt** mit Verkehr, Fußgängern und Ampeln
- **Fahrgefühl nach Wahl**: Arcade zum Driften oder Simulation, Nitro, Handbremse, Schaltung
- **Schaden**: Blech verformt sich, Teile fallen ab, Scheiben und Lichter gehen kaputt
- **Cockpit-Ansicht** mit funktionierenden Instrumenten
- **Sound**: Motoren, Reifen, Nitro, Bremsen und Hall zwischen den Häusern
- **3D-Navi** mit Wegweisern und eine Weltkarte

## Steuerung (Standard)

| Taste | Aktion | | Taste | Aktion |
|---|---|---|---|---|
| W / S | Gas / Bremse | | Leertaste | Handbremse |
| A / D | Lenken | | Alt | Nitro |
| Shift / Strg | Hoch- / Runterschalten | | C | Kamera |
| E | Aussteigen / Benutzen | | M | Karte |
| L | Licht | | H | Hupe |
| Rücktaste | Auto zurücksetzen | | Y | Story |

Alle Tasten lassen sich im Menü ändern. Gamepad wird unterstützt.

## Technik

- Unity 6 (6000.6) mit Universal Render Pipeline (URP)
- C#, FMOD für Motorsound
- Welt wird beim Fahren nachgeladen (Streaming), damit die Stadt ohne Ladebildschirm durchfahrbar ist
- Plattform: Windows

## Was in diesem Repo ist

Nur der eigene Quellcode (C#-Skripte, Shader, Editor-Werkzeuge, Projekteinstellungen, Server unter `Firebase/`).
Modelle, Texturen, Sounds und Szenen sind nicht enthalten, weil sie zu groß sind und teils fremden Lizenzen unterliegen.
Das spielbare Spiel gibt es als Download.

## Mitwirkende und Lizenzen

Code und Spieldesign: *(dein Name)*

Fremde Modelle, Texturen und Sounds stehen mit Quelle und Lizenz in [CREDITS.md](CREDITS.md).
Code: Alle Rechte vorbehalten, nur zum Ansehen (siehe [LICENSE](LICENSE)).

Dieses Spiel steht in keiner Verbindung zu Autoherstellern oder anderen Rennspielen.
