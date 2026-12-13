"""NeonCabinDonors.dll aus Tools/Fahrzeuginnenraum/stage/donorlib kompilieren (wie spender_bauen.sh, Pfade dieses PCs).
py -3.12 spender_kompilieren.py <out.dll> [Managed-Ordner]
Referenzen: Assembly-CSharp.dll und die Engine-DLLs aus dem Managed-Ordner (Standard: Hauptbuild)."""
import subprocess, sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
tools = root / "Tools/Fahrzeuginnenraum"
managed = Path(sys.argv[2]) if len(sys.argv) > 2 else root / "Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data/Managed"
files = ["NeonCabinDonorLibrary", "NeonCabinOverhaul", "NeonCabinAoBake", "NeonCabinC63", "NeonCabinSupra", "NeonVehicleFixes",
         "NeonCabinScreens", "NeonCabinGt3", "NeonGt3Stance", "NeonCabinR8", "NeonCabinM8", "NeonCabinNamed", "NeonHiddenVehicles",
         "NeonRearLamps", "NeonE46", "NeonE46Engine", "NeonCabinSvj", "NeonWheelArch", "NeonDoorShells", "NeonE92Lamps", "NeonR34Lamps",
         "NeonR34Cabin", "NeonR34Engine", "NeonStartClearing", "NeonTreadFix", "NeonR34WheelSpokes", "NeonBeadGhostFix", "NeonR34Body", "NeonPlates", "NeonR34Parked", "NeonNoBadges"]
out = Path(sys.argv[1]).resolve()
out.parent.mkdir(parents=True, exist_ok=True)
srcs = [str(tools / "stage/donorlib" / (f + ".cs")) for f in files]
sys.exit(subprocess.run([sys.executable, str(tools / "qa_compile.py"), str(out), str(managed / "Assembly-CSharp.dll"), str(managed), *srcs]).returncode)
