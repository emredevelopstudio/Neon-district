"""Navigation acceptance without Unity: every pinned source and runtime file still has its
recorded SHA-256, and the navigation cache of the main build has the expected hash.

navigation_pruefen.py [expected cache sha256 prefix]
"""
import hashlib
import json
from pathlib import Path
import sys

root = Path(__file__).resolve().parents[2]
inputs = json.loads((root / "Assets/Resources/NeonMap/ExactNavigationInputs.json").read_text(encoding="utf-8-sig"))
bad = 0
for pin in inputs["sourcePins"] + inputs["runtimePins"]:
    if hashlib.sha256((root / pin["path"]).read_bytes()).hexdigest() != pin["sha256"]:
        bad += 1
        print("MISMATCH", pin["path"])
print("Navigation", inputs["sourceRevision"][:8], "Quellpins", len(inputs["sourcePins"]), "Laufzeitpins", len(inputs["runtimePins"]),
      "Abweichungen", bad)
folder = root / "Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data/StreamingAssets/NeonMap"
for cache in sorted(folder.glob("Navigation-*.bytes")):
    digest = hashlib.sha256(cache.read_bytes()).hexdigest()
    expected = sys.argv[1] if len(sys.argv) > 1 else ""
    print(cache.name, digest[:16], cache.stat().st_size, "Bytes", ("wie erwartet" if digest.startswith(expected) else "WEICHT AB") if expected else "")
    if expected and not digest.startswith(expected):
        bad += 1
sys.exit(1 if bad else 0)
