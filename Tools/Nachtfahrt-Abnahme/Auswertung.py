"""Collect Windows acceptance results and wall-clock frame measurements."""

import argparse
import csv
from math import ceil
from pathlib import Path
import re
from statistics import fmean


def quantile(sorted_samples, fraction):
    position = (len(sorted_samples) - 1) * fraction
    left = int(position)
    right = min(left + 1, len(sorted_samples) - 1)
    return sorted_samples[left] + (sorted_samples[right] - sorted_samples[left]) * (position - left)


def report_measurement(samples):
    values = sorted(value for value in samples if value > 0)
    if len(values) < 2:
        return None
    slowest = max(1, ceil(len(values) / 100))
    return (
        len(values),
        1000 / fmean(values),
        1000 / fmean(values[-slowest:]),
        quantile(values, .95),
        quantile(values, .99),
        values[-1],
    )


def text_file(path):
    return path.read_text(encoding="utf-8-sig", errors="replace")


def read_samples(path):
    if path.suffix == ".csv":
        with path.open(encoding="utf-8-sig", newline="") as stream:
            return [float(row["wallMs"]) for row in csv.DictReader(stream)]
    return [float(line) for line in text_file(path).splitlines() if line.strip()]


def show_results(base, folders):
    print("| Lauf | Ergebnis | Spielprotokoll | Bilder |")
    print("|---|---|---|---|")
    for folder in folders:
        result = folder / "Ergebnis.txt"
        launcher = folder / "Pruefablauf.txt"
        status = "Offen"
        if result.exists():
            first = text_file(result).splitlines()[0]
            status = "Bestanden" if first == "PASS" else "Fehlgeschlagen"
        elif launcher.exists():
            status = "Start oder Prüfablauf fehlgeschlagen"
        relative = folder.relative_to(base).as_posix()
        log = f"[Protokoll]({relative}/Player.log)" if (folder / "Player.log").exists() else "–"
        images = [p for p in sorted(folder.glob("*.png")) if not p.name.startswith("Rangieren-")]
        image_links = ", ".join(f"[{p.stem}]({relative}/{p.name})" for p in images)
        print(f"| {relative} | {status} | {log} | {image_links or '–'} |")
        if result.exists() and status == "Fehlgeschlagen":
            print(f"| Fehler | {first.replace('|', '/')} | | |")


def show_measurements(base, folders):
    print("\n## Gemessene Bildzeiten\n")
    print("FPS = Bilder pro gemessener Sekunde. 1%-Low = Kehrwert der mittleren Bildzeit des langsamsten Prozents.")
    print("Die Spielprotokolle enthalten Angaben zur Auflösung, Qualitätsstufe und zum Fensterfokus.\n")
    print("| Lauf und Messfenster | Bilder | FPS Ø | 1%-Low FPS | p95 ms | p99 ms | Max. ms |")
    print("|---|---:|---:|---:|---:|---:|---:|")
    for folder in folders:
        paths = sorted(folder.glob("*-Frametimes-ms.txt")) + sorted(folder.glob("*-frames.csv"))
        for path in paths:
            measurement = report_measurement(read_samples(path))
            if measurement:
                count, *metrics = measurement
                formatted = " | ".join(f"{value:.2f}".replace(".", ",") for value in metrics)
                print(f"| [{path.parent.relative_to(base).as_posix()} · {path.stem}]({path.relative_to(base).as_posix()}) | {count} | {formatted} |")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("evidence", type=Path)
    root = parser.parse_args().evidence.resolve(strict=True)
    folders = []
    versions = sorted(
        (p.name for p in root.iterdir() if p.is_dir() and re.fullmatch(r"Windows-R\d+", p.name)),
        key=lambda name: int(name.split("-R")[1]),
    )
    for phase in ("Vorher", "Windows", *versions, "Durchgehend"):
        phase_dir = root / phase
        if phase_dir.is_dir():
            folders.extend(folder for folder in sorted(phase_dir.iterdir()) if folder.is_dir())
    print("# Windows-Prüfläufe der Nachtfahrt\n")
    print("Die Läufe mit Anschlussstand belegen jeweils den Abschnitt ab diesem Speicherpunkt.\n")
    show_results(root, folders)
    show_measurements(root, folders)


if __name__ == "__main__":
    main()
