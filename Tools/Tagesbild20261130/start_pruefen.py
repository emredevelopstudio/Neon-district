"""Built-in city camera check of the uninstrumented player (as Tools/Kerngrafik/verify_player.py,
but borderless on the laptop panel: a framed 1920x1080 window no longer fits the primary display).

start_pruefen.py <player folder> <result folder>
"""
import hashlib
import json
from pathlib import Path
import subprocess
import sys

import numpy as np
from PIL import Image

build = Path(sys.argv[1]).resolve()
output = Path(sys.argv[2]).resolve()
output.mkdir(parents=True, exist_ok=True)
managed = build / "NeonDistrictOpenWorld_Data/Managed"
if any((managed / name).exists() for name in ("DayProbe.dll", "FacadeCapture.dll", "LandscapeCapture.dll")):
    raise ValueError("Startpruefung verlangt den unveraenderten Release-Player.")
for old in output.glob("*.png"):
    old.unlink()
exe = build / "NeonDistrictOpenWorld.exe"
log = output / "Player.log"
startup = subprocess.STARTUPINFO()
startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
startup.wShowWindow = 4
subprocess.run([exe, "-force-d3d11", "-popupwindow", "-monitor", __import__("os").environ.get("NEON_PROBE_MONITOR", "2"), "-screen-fullscreen", "0", "-screen-width", "1920",
                "-screen-height", "1080", "-neon-mute-audio", "-neon-city-visual-check", output,
                "-neon-spawn-profile", "-logFile", log], cwd=build, startupinfo=startup, timeout=1250, check=True)
text = log.read_text(encoding="utf8", errors="replace")
if "CITY VISUAL: player screenshots completed" not in text or "Exception:" in text:
    raise RuntimeError(f"Startpruefung fehlgeschlagen. Siehe {log}")
shots = sorted(output.glob("*.png"))
if len(shots) < 5:
    raise ValueError("Die fuenf Ansichten des Spielers fehlen.")
magenta = 0
for path in shots:
    pixels = np.array(Image.open(path).convert("RGB"))
    pink = (pixels[:, :, 0] >= 245) & (pixels[:, :, 1] <= 12) & (pixels[:, :, 2] >= 245)
    magenta += int(pink.sum())
    if pixels.shape != (1080, 1920, 3) or pixels.std() <= 5:
        raise ValueError(f"Fehler bei der Bildpruefung von {path}")
with (managed / "Assembly-CSharp.dll").open("rb") as stream:
    assembly = hashlib.file_digest(stream, "sha256").hexdigest()
receipt = dict(exe=str(exe), assemblySha256=assembly, screenshots=len(shots), renderer="D3D11", size=[1920, 1080],
               errorMagentaPixels=magenta, missingReferenceExceptions=text.count("MissingReferenceException"),
               exceptions=text.count("Exception:"))
(output / "Startpruefung.json").write_text(json.dumps(receipt, ensure_ascii=False, indent=2), encoding="utf8")
print("Windows-Startpruefung:", receipt)
if magenta:
    raise ValueError("Fehler-Magenta im Startbild")
