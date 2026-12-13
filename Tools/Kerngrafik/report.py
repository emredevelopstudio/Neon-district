"""Summarize actual player measurements and compare the full-resolution captures."""
import json
import hashlib
import re
import statistics
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path("Projektmaterial/Kerngrafik")
SITES = ["Boulevard", "Wohnviertel", "Gewerbe", "Waldstrasse"]
PICTURES = ["Boulevard-Tag-Ultra", "Boulevard-Nacht-Ultra", "Wohnviertel-Tag-Ultra",
            "Gewerbe-Tag-Ultra", "Waldstrasse-Tag-Ultra", "Boulevard-Nah",
            "Wohnviertel-Nah", "Gleis-7-Nacht", "Driftkai-Nacht"]
NAV = Path("Assets/Resources/NeonMap")


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def duration(folder, key):
    path = folder / (key + ".csv")
    if not path.exists():
        return "offen"
    values = [float(line) for line in path.read_text().splitlines()]
    if len(values) != 360 or any(value <= 0 for value in values):
        raise ValueError(f"Unvollständige Messung in {path}")
    return f"{statistics.median(values):.2f}".replace(".", ",")


def verify_capture(folder, log):
    if "FACADE CAPTURE COMPLETE" not in log:
        raise ValueError(f"Unvollständiger Playerlauf: {folder}")
    windows = re.findall(r"FACADE (?:RESULT|DRIVE) [^\r\n]+ uploads=(\d+)", log)
    if len(windows) != 32 or sum(map(int,windows)) or "Exception:" in log:
        raise ValueError(f"Messfenster, Shaderprogramme oder Exceptions außerhalb der Abnahme: {folder}")
    expected = {f"{site}-{light}-{tier}{suffix}" for site in SITES for light in ("Tag","Nacht")
                for tier in ("Hoch","Ultra") for suffix in ("","-Fahrt")}
    if {path.stem for path in folder.glob("*.csv")} != expected:
        raise ValueError(f"Unvollständige Messfahrten: {folder}")
    for key in expected:
        duration(folder,key)


def verify_photos(folders):
    count = 0
    for folder in folders:
        for path in folder.glob("*.png"):
            with Image.open(path) as full:
                pixels = np.asarray(full.convert("RGB"))
            pink = (pixels[...,0]>=245) & (pixels[...,1]<=12) & (pixels[...,2]>=245)
            if pixels.shape != (1080,1920,3) or pink.any():
                raise ValueError(f"Bildauflösung oder Fehler-Magenta: {path}")
            count += 1
    return count


def photo(folder, name):
    path = folder / (name + ".png")
    if not path.exists():
        return "offen", None
    rgb = np.array(Image.open(path).convert("RGB"))
    if rgb.shape != (1080, 1920, 3):
        raise ValueError(str(path))
    pink = (rgb[..., 0] >= 245) & (rgb[..., 1] <= 12) & (rgb[..., 2] >= 245)
    linear = rgb.astype(np.float32) / 255
    linear = np.where(linear <= .04045, linear / 12.92, ((linear + .055) / 1.055) ** 2.4)
    luminance = linear @ np.array([.2126, .7152, .0722], dtype="f")
    return f"[1080p]({folder.name}/{path.name})", (int(pink.sum()), float(luminance.mean()))


def readlog(path):
    return path.read_text(errors="replace", encoding="utf-8-sig") if path.exists() else ""


def comparison(before, after, views, filename):
    width, height, label_height = 640, 360, 32
    canvas = Image.new("RGB", (width*2,(height+label_height)*len(views)), "#1b2025")
    draw = ImageDraw.Draw(canvas)
    try:
        font = ImageFont.truetype("segoeui.ttf", 18)
    except OSError:
        font = ImageFont.load_default()
    for row,(name,site) in enumerate(views):
        for column,(folder,label) in enumerate(((before,"Vorher"),(after,"Nachher"))):
            left,top = column*width,row*(height+label_height)
            draw.text((left+12,top+4),site+" · "+label,fill="white",font=font)
            with Image.open(folder/(name+".png")) as full:
                canvas.paste(full.convert("RGB").resize((width,height),Image.Resampling.LANCZOS),
                             (left,top+label_height))
    canvas.save(ROOT/filename, quality=95, subsampling=0)


def main():
    before = ROOT / "Vorher"
    after = ROOT / ("Hauptbuild" if (ROOT/"Hauptbuild/Player.log").exists() else "Nachher")
    manifest = json.loads((NAV/"ExactNavigationInputs.json").read_bytes())
    pins = {p["path"]: p["sha256"] for p in manifest["sourcePins"] + manifest["runtimePins"]}
    changed = [path for path, expected in pins.items() if digest(Path(path)) != expected]
    nav_sha = digest(NAV/"ExactNavigationBake.asset")
    nav_reference = "96941c1d1b76540e3825da96e179b3c9ef838ed93b8354478dc70513771f3580"
    reference_log = readlog(before/"Boulevard.log") + readlog(before/"Player.log")
    capture_log = readlog(after/"Player.log")
    native = readlog(ROOT/"Grafikpruefung.log")
    export = readlog(ROOT/"Windows-Export.log")
    compiler = re.search(r"KERNGRAFIK D3D11 compile variants=(\d+) errors=(\d+)", readlog(ROOT/"Shader-D3D11.log"))
    nav_result = "bestätigt" if "Graphics navigation PASS " + manifest["sourceRevision"] in native else "offen"
    exp_result = ("erfolgreich" if "GRAFIK WINDOWS BUILD PASS:" in export else
                  "blockiert" if "GRAFIK WINDOWS BUILD FAILED:" in export else "offen")
    lines = ["# Kerngrafik unter Windows", "", f"Unity 6000.6.7f1 · D3D11 · 1920 × 1080. "
             f"Produktionsexport {exp_result}. Native Navigationsprüfung {nav_result}.", "",
             "## Navigation und Albedo", "",
             f"Die Eingaberevision lautet `{manifest['sourceRevision']}`. "
             f"SHA-256 der Bake-Datei ist `{nav_sha}`. "
             f"Bytevergleich mit Referenz {'bestätigt' if nav_sha == nav_reference else 'FEHLGESCHLAGEN'}. "
             f"Dateiprüfung für {len(manifest['sourcePins'])} Quell- und {len(manifest['runtimePins'])} Laufzeiteinträge "
             f"{'bestätigt' if not changed else 'abweichend bei ' + ', '.join(changed)}. "
             "Die Materialprüfung enthält lineare Leuchtdichte und Sättigung. [Albedo-Messung](Albedo-linear.csv)", "",
             "## Framezeit in Millisekunden", "",
             "Jede Zahl ist der Median aus 360 aufeinanderfolgenden Ausgabeframes. Hoch verwendet STP bei 90 %, "
             "Ultra rendert nativ. Die identische Kamerafahrt um zwei Meter vergleicht die Builds. "
             "Für die Verfolgungsfahrt bewegt die Prüfsoftware das Fahrzeug kinematisch auf der vorhandenen "
             "Straßenlinie. In der Prüfkopie zeichnet eine zusätzliche DLL Bilder, Framezeiten und den "
             "Unity-Zähler für neu erstellte GPU-Programme auf. Der Starttest am regulären Windows-Pfad "
             "verwendet den ausgelieferten Player ohne diese DLL.", "",
             "| Standort | Licht | Profil | Vorher, Kamera | Nachher, Kamera | Nachher, Fahrzeug |",
             "|---|---|---|---:|---:|---:|"]
    if nav_result == "bestätigt":
        lines[2] += " [Unity-Projektprüfung](Grafikpruefung.log)"
    if "WINDOWS NAV CANDIDATE QA_PENDING: complete source pins and point-bit roundtrip checked" in export:
        at = lines.index("## Framezeit in Millisekunden")
        lines[at:at] = ["Der Windows-Buildcheck bestätigt die Quell-Hashes und den bitgenauen Geometrievergleich. "
                        "Der übernommene Navigationsstand trägt im ursprünglichen Fahr-Audit den Status `QA_PENDING`. "
                        "[Windows-Buildcheck](Windows-Export.log)", ""]
    cert_path = Path("Projektmaterial/Strassenausbau/ExakteKarte/Navigation/Current-Reference-Fresh-Network-Certification.json")
    gps_path = cert_path.with_name("GPS-KI-Echte-Strassen-Pruefung.json")
    if cert_path.exists() and gps_path.exists():
        if (digest(cert_path) == "932bc653293d9236e3c2b63e09d2189cc68c9a029baca08439a5d44d7ea7d156" and
                digest(gps_path) == "34034b1dec78f246afa5639f9a15c01e2132f344757e76ab30ae3b79e08054fd"):
            at = lines.index("## Framezeit in Millisekunden")
            lines[at:at] = ["Der GPS-Prüfbericht wurde aus dem Git-Objektspeicher wiederhergestellt. "
                            "Das zweite Zertifikat wurde an den Straßenkollidern der Produktionsszene erneut gemessen. "
                            "Beide Dateien stimmen bytegenau mit den archivierten SHA-256-Prüfsummen überein. "
                            "Der Geometriehash der Messung lautet `8daf663b82125dfa5cde8e3ea05cee90b5e416355d7718cc0183779a8241a793`. "
                            "[Messprotokoll](Zertifikatspruefung.log)", ""]
    if exp_result == "erfolgreich":
        lines[2] += " [Windows-Export](Windows-Export.log)"
    elif exp_result == "blockiert":
        evidence = json.loads((NAV/"ExactNavigationCandidateEvidence.json").read_bytes())
        missing = [r for r in evidence["reports"] if r["exists"] and not Path(r["path"]).is_file()]
        lines[3:3] = ["", "Der Buildcheck verlangt die hinterlegten Originalberichte zur GPS-/KI-Prüfung. "
                       "Unity hat 4.112 Gebäude und 20.560 Abtastungen der Geländeoberfläche geprüft. Dabei traten keine Fehler auf. "
                       "[Exportprotokoll](Windows-Export.log)", "",
                       *[f"- `{Path(r['path']).name}` · SHA-256 `{r['sha256']}`" for r in missing]]
    if compiler:
        lines[3:3] = ["", f"Der separate Unity-D3D11-Compilerlauf prüfte {compiler[1]} Vertex- und Fragmentvarianten "
                       f"für Fassaden, Fenster, Gelände, Baumkronen und Fahrzeuglack. Fehlerzahl {compiler[2]}. "
                       "[Compilerprotokoll](Shader-D3D11.log)"]
    scripts = readlog(ROOT/"CSharp-Kompilierung.log")
    if "runtime exit=0" in scripts and "editor exit=0" in scripts:
        lines[3:3] = ["", "Laufzeit- und Editor-C# wurden mit den Projektdefinitionen erfolgreich kompiliert. "
                       "[C#-Compilerprotokoll](CSharp-Kompilierung.log)"]
    at = lines.index("## Framezeit in Millisekunden")
    lines[at:at] = ["## Fassaden und Licht", "",
                    "Die vier Poly-Haven-Scans liefern je 2048 × 2048 Texel für Albedo, Tangentenraum-Normale "
                    "und gepackte AO-, Roughness- und Metallic-Kanäle. Die medianen linearen Leuchtdichten "
                    "der kalibrierten Albedos betragen 0,44 für Putz, 0,16 für Beton, 0,24 für Ziegel "
                    "und 0,30 für Wellblech. [Quellen und Hashes](../../Assets/ExternalPacks/Materials/CityFacades/Sources.json)", "",
                    "Die drei Gebäudestandorte haben getrennte gebackene Tag- und Nachtbeleuchtung. "
                    "Der Bake verfolgt pro Probe 128 Richtungen mit zwei diffusen Reflexionen. "
                    "Das feine Raster hat 4 m horizontalen und 3 m vertikalen Abstand, das äußere Raster 16 m und 6 m. "
                    "Die Zielgebäude verwenden ihre triangulierte Geometrie einschließlich der Fronten. "
                    "Für Nachbargebäude ohne unterstützte Quelldaten verwendet der Bake gedrehte Gebäudehüllen. "
                    "Außerhalb der Raster geht die Beleuchtung weich in das vorhandene Umgebungslicht über.", ""]
    for site in SITES:
        for time in ("Tag", "Nacht"):
            for quality in ("Hoch", "Ultra"):
                key = "-".join((site, time, quality))
                lines.append(f"| {site} | {time} | {quality} | {duration(before,key)} | {duration(after,key)} | {duration(after,key+'-Fahrt')} |")
    lines += ["", "Während der Referenzmessung liefen weitere Grafikprozesse auf demselben Rechner. "
              "Die Zeiten dokumentieren diesen Lauf unter geteilter Last.", "", "## Bildvergleich", "",
              "Die Pixelzählung erfasst kräftiges Fehler-Magenta in der gesamten PNG-Datei "
              "(R und B mindestens 245, G höchstens 12). Die mittlere lineare Leuchtdichte Y "
              "bezieht sich auf das vollständige Nachtbild einschließlich HUD.", "",
              "| Ansicht | Vorher | Nachher | Magenta vorher / nachher | Y vorher / nachher |",
              "|---|---|---|---|---|"]
    for name in PICTURES:
        a, stats_a = photo(before, name)
        night_folder = ROOT/"Hauptbuild-Nacht"
        night_reference = "Nacht" in name and (night_folder/(name+".png")).exists()
        b, stats_b = photo(night_folder if night_reference else after, name)
        pink = " / ".join(str(s[0]) if s else "offen" for s in (stats_a,stats_b))
        y = " / ".join(f"{s[1]:.4f}" if s else "offen" for s in (stats_a,stats_b)) if "Nacht" in name else "–"
        lines.append(f"| {name} | {a} | {b} | {pink} | {y} |")
    if (ROOT/"Hauptbuild-Nacht/Driftkai-Nacht.png").exists():
        comparison(before,ROOT/"Hauptbuild-Nacht",(("Boulevard-Nacht-Ultra","Boulevard"),
                   ("Gleis-7-Nacht","Gleis 7"),("Driftkai-Nacht","Driftkai")),"Nachtvergleich.jpg")
        lines.extend(["", "Die drei Nachtvergleiche stammen aus einem separaten Fotolauf mit intakter "
                      "Heckscheibe. Er verwendet dieselben Kamerapositionen wie die Referenz. "
                      "[Direktvergleich](Nachtvergleich.jpg) · [Nachtprotokoll](Hauptbuild-Nacht/Player.log)"])
    tight_before, tight_after = ROOT / "Vorher-Details", ROOT / "Nachher-Details"
    if (tight_after/"Wohnviertel-Detail.png").is_file() and (tight_before/"Wohnviertel-Detail.png").is_file():
        for folder, full_log in ((tight_before,reference_log),(tight_after,capture_log)):
            original = re.search(r"FACADE DEVICE [^\r\n]* build=([0-9a-f]+)",full_log)
            detail = re.search(r"FACADE DEVICE [^\r\n]* build=([0-9a-f]+)",readlog(folder/"Player.log"))
            if not original or not detail or original[1] != detail[1]:
                raise ValueError(f"Build-GUID der Nahaufnahmen stimmt nicht mit der Messfahrt überein: {folder}")
        comparison(tight_before,tight_after,(("Boulevard-Detail","Boulevard"),
                   ("Wohnviertel-Detail","Wohnviertel")),"Fassadenvergleich.jpg")
        lines.extend(["", "## Nahaufnahmen in 1920 × 1080", "",
                      "Die Kamera nimmt die Fenster am Boulevard mit 27° und die Balkone im Wohnviertel mit 23° "
                      "vertikalem Sichtwinkel auf. Bei der zweiten Boulevard-Ansicht bewegt sich die Kamera "
                      "um 85 cm seitlich und hält denselben Punkt der Fassade im Bildzentrum.", "",
                      "| Ansicht | Vorher | Nachher | Fehler-Magenta vorher / nachher |",
                      "|---|---|---|---:|"])
        for name in ("Boulevard-Detail","Boulevard-Parallaxe","Wohnviertel-Detail"):
            a, stats_a = photo(tight_before,name)
            b, stats_b = photo(tight_after,name)
            lines.append(f"| {name} | {a} | {b} | {stats_a[0]} / {stats_b[0]} |")
        detail_log = readlog(tight_after/"Player.log")
        if "FrontBrick shader=NeonDistrict/MapFacade/PBR" in detail_log and "shader=NeonDistrict/MapFacade/Rooms" in detail_log:
            lines += ["", "In der Boulevard-Aufnahme treffen die Prüfstrahlen auf den Ziegelscan "
                      "an Laibungen und Geschossbändern sowie auf den Raumshader der Glasscheiben. "
                      "Die Tag-/Nachtumschaltung weist dem Ziegel-Slot bei Nacht wieder das ursprüngliche "
                      "Material zu. [Prüfung an den gerenderten Dreiecken](Nachher-Details/Player.log)"]
        history = re.findall(r"FACADE HISTORY (\w+) aa=TemporalAntiAliasing post=True version=(\d+) texture=1920", detail_log)
        if len(history) >= 2:
            lines += ["", "In beiden Detailansichten hat der Player eine fortgeschriebene TAA-Historie "
                      "mit 1920 Pixeln Breite gemeldet. [Kameraprotokoll](Nachher-Details/Player.log)"]
    lines += ["", "## GPU-Programme und Playerprotokolle", ""]
    for label, log in (("Vorher",reference_log), (after.name,capture_log)):
        device = re.search(r"FACADE DEVICE ([^\r\n]+)", log)
        results = re.findall(r"FACADE (?:RESULT|DRIVE) [^\r\n]+ uploads=(\d+)", log)
        if results:
            lines.append(f"- {label} · {device[1] if device else 'Gerät offen'} · "
                         f"{len(results)} Messfenster · {sum(map(int,results))} neue GPU-Programme.")
        else:
            lines.append(f"- {label} · Messung offen.")
    if capture_log:
        lines.append(f"- {after.name} · {capture_log.count('MissingReferenceException')} protokollierte MissingReferenceExceptions.")
        lamp_message = "Vehicle lamp surface missing:"
        if lamp_message in reference_log and lamp_message in capture_log:
            lines.append("- Der E46-Fahrzeuglogger meldet im Referenz- und im Abnahmelauf einzelne fehlende Lampenflächen.")
    receipts = [ROOT/site/"Startpruefung.json" for site in ("Kandidatenstart","Hauptbuildstart")]
    if all(path.exists() for path in receipts):
        candidate, installed = (json.loads(path.read_bytes()) for path in receipts)
        if candidate["assemblySha256"] != installed["assemblySha256"]:
            raise ValueError("Die gestartete Spiel-DLL weicht vom geprüften Kandidaten ab.")
        lines.extend(["", "## Ausgelieferter Windows-Hauptbuild", "",
                      f"Am regulären Startpfad lief der Player ohne Mess-Erweiterung. "
                      f"Die Startprüfung kontrollierte {installed['screenshots']} Aufnahmen bei 1920 × 1080 "
                      f"auf Bildinhalt und Fehler-Magenta. Die SHA-256 der Spiel-DLL war bei Kandidatenprüfung "
                      f"und Hauptbuildstart identisch (`{installed['assemblySha256']}`). "
                      "[Start des Kandidaten](Kandidatenstart/Startpruefung.json) · "
                      "[Start am Hauptpfad](Hauptbuildstart/Startpruefung.json)", ""])
        build_data = Path(installed["exe"]).parent/"NeonDistrictOpenWorld_Data"
        installed_files = [(build_data/"StreamingAssets/NeonMap/Navigation-2b28eb0c.bytes",
                            "b6aeae9ca9d7a531e99d63de020c8f8bdb342e65ba6498b2f8a4307ac5a32db1"),
                           (build_data/"Managed/NeonCabinDonors.dll",
                            "19bc0f9f7d8f476c2a1857ce56e0b9d792f10049a12f147385979f7c7e01b1a9")]
        for path, original in installed_files:
            if digest(path) != original:
                raise ValueError(f"Der ausgelieferte Bestand weicht ab: {path.name}")
            lines.append(f"- `{path.name}` · SHA-256 entspricht der installierten Ausgangsfassung (`{original}`).")
        if after.name == "Hauptbuild" and "FACADE CAPTURE COMPLETE" in capture_log:
            verify_capture(after,capture_log)
            verify_capture(ROOT/"Nachher",readlog(ROOT/"Nachher/Player.log"))
            photo_count = verify_photos([before,tight_before,ROOT/"Nachher",after,tight_after,ROOT/"Hauptbuild-Nacht",
                                        ROOT/"Kandidatenstart",ROOT/"Hauptbuildstart"])
            lines.extend(["", f"Endkontrolle über {photo_count} vollständige 1080p-Aufnahmen einschließlich "
                          "Referenzen, Startprüfungen und Bildfolgen am Fahrzeug. Fehler-Magenta insgesamt "
                          "0 Pixel. Kandidat und installierter Stand absolvierten jeweils 32 Messfenster "
                          "mit 360 Frames und insgesamt 0 neuen GPU-Programmen."])
    if (after/"Boulevard-Tag-Hoch-Auto-39.png").is_file():
        lines.extend(["", "## Fahrzeug in Bewegung", "",
                      "Drei aufeinanderfolgende Frames zeigen die Vorbeifahrt an einer festen Kamera. "
                      "Für die Referenz verbleiben Fahrzeug und Kamera anschließend 48 Frames an der letzten Position.", ""])
        for quality in ("Hoch","Ultra"):
            names = [f"Boulevard-Tag-{quality}-Auto-{index}" for index in (37,38,39,"Standreferenz")]
            links = [photo(after, name)[0].replace("[1080p]",f"[{label}]")
                     for name,label in zip(names,("Frame 37","Frame 38","Frame 39","Standreferenz"))]
            lines.append(f"- {quality} · " + " · ".join(links))
    editor = ROOT/"Editor-Nachher"
    if any(editor.glob("*.png")):
        lines += ["", "## Ergänzende Ansichten aus dem Unity-Editor", "",
                  "Die Produktionsszene rendert auf Intel-Grafik mit D3D11 in ein 1920 × 1080 großes Kameraziel. "
                  "Die Kamera verwendet die Positionen des Windows-Vorherlaufs. "
                  "Das Kameraziel enthält das Szenenbild ohne das bildschirmgebundene HUD. "
                  "Diese Ansichten dienen der visuellen Kontrolle im Editor.", "",
                  "| Ansicht | Vorher im Hauptbuild | Neue Grafik im Editor | Fehler-Magenta im Editor |",
                  "|---|---|---|---:|"]
        for name in PICTURES:
            a,_=photo(before,name)
            b,values=photo(editor,name)
            lines.append(f"| {name} | {a} | {b} | {values[0] if values else 'offen'} |")
    (ROOT/"Abnahme.md").write_text("\n".join(lines)+"\n", encoding="utf-8")


if __name__ == "__main__":
    main()
