"""Run the release's built-in city camera check on the uninstrumented Windows player."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess

import numpy as np
from PIL import Image


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player", type=Path)
    parser.add_argument("result", choices=("Kandidatenstart", "Hauptbuildstart"))
    parser.add_argument("--output-root", type=Path, default=Path(__file__).resolve().parents[2] / "Projektmaterial/Kerngrafik")
    args = parser.parse_args()
    build = args.player.resolve()
    managed = build / "NeonDistrictOpenWorld_Data/Managed"
    if any((managed / name).exists() for name in ("FacadeCapture.dll", "LandscapeCapture.dll")):
        raise ValueError("Startprüfung verlangt den unveränderten Release-Player.")
    output = args.output_root.resolve() / args.result
    output.mkdir(parents=True, exist_ok=True)
    exe = build / "NeonDistrictOpenWorld.exe"
    log = output / "Player.log"
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = 4
    subprocess.run([exe, "-force-d3d11", "-screen-fullscreen", "0", "-screen-width", "1920",
                    "-screen-height", "1080", "-neon-mute-audio", "-neon-city-visual-check", output,
                    "-neon-spawn-profile", "-logFile", log], cwd=build,
                   startupinfo=startup, timeout=1250, check=True)
    text = log.read_text(encoding="utf8", errors="replace")
    if "CITY VISUAL: player screenshots completed" not in text or "Exception:" in text:
        raise RuntimeError(f"Startprüfung fehlgeschlagen. Siehe {log}")
    shots = sorted(output.glob("*.png"))
    if len(shots) < 5:
        raise ValueError("Die fünf Ansichten des Spielers fehlen.")
    for path in shots:
        pixels = np.array(Image.open(path).convert("RGB"))
        pink = (pixels[:, :, 0] >= 245) & (pixels[:, :, 1] <= 12) & (pixels[:, :, 2] >= 245)
        if pixels.shape != (1080, 1920, 3) or pixels.std() <= 5 or pink.any():
            raise ValueError(f"Fehler bei der Bildprüfung von {path}")
    with (managed / "Assembly-CSharp.dll").open("rb") as stream:
        assembly = hashlib.file_digest(stream, "sha256").hexdigest()
    receipt = dict(exe=str(exe), assemblySha256=assembly, screenshots=len(shots),
                   renderer="D3D11", size=[1920, 1080])
    (output / "Startpruefung.json").write_text(json.dumps(receipt, ensure_ascii=False, indent=2),
                                              encoding="utf8")
    print("Windows-Startprüfung erfolgreich.", receipt)


if __name__ == "__main__":
    main()
