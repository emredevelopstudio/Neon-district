"""Grobe Analyse eines Musikstuecks fuer den Schnitt: Lautheit je halbe Sekunde, Tempo, Schlag-Raster.
python musik_analyse.py <datei>"""
import sys, subprocess, numpy as np

RATE = 22050
raw = subprocess.run(["ffmpeg", "-v", "error", "-i", sys.argv[1], "-f", "f32le", "-ac", "1", "-ar", str(RATE), "-"],
                     capture_output=True, check=True).stdout
x = np.frombuffer(raw, np.float32)
print(f"Laenge {len(x) / RATE:.1f} s")
# Lautheit (RMS dB) und Tiefen-Energie (Kick) je 0,5 s
hop = RATE // 2
rms = [20 * np.log10(np.sqrt(np.mean(x[i:i + hop] ** 2)) + 1e-9) for i in range(0, len(x) - hop, hop)]
line = ""
for i, v in enumerate(rms):
    line += f"{i * .5:5.1f}s {v:6.1f} {'#' * max(0, int((v + 40) / 1.5))}\n"
print(line)
# Tempo aus der Onset-Huellkurve (Spektralfluss), Autokorrelation 70-180 BPM
n, h = 1024, 256
frames = np.lib.stride_tricks.sliding_window_view(x, n)[::h] * np.hanning(n)
spec = np.abs(np.fft.rfft(frames, axis=1))
flux = np.maximum(0, np.diff(np.log1p(spec), axis=0)).sum(axis=1)
flux = (flux - flux.mean()) / (flux.std() + 1e-9)
fr = RATE / h
ac = np.correlate(flux, flux, "full")[len(flux) - 1:]
lags = np.arange(len(ac)) / fr
ok = (lags > 60 / 180) & (lags < 60 / 70)
lag = lags[ok][np.argmax(ac[ok])]
bpm = 60 / lag
# Phase: Schlag-Raster mit maximaler Onset-Summe
period = lag * fr
best = max(range(int(period)), key=lambda p: flux[np.round(np.arange(p, len(flux), period)).astype(int)].sum())
print(f"Tempo ~{bpm:.1f} BPM, erster Schlag bei {best / fr:.3f} s, Takt (4 Schlaege) {4 * lag:.3f} s")
