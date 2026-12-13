"""Analyse a loopback recording of a SoundProbe drive: band levels per phase + spectrogram with phase marks.
py -3.12 fahrt_analyse.py <run dir>"""
import sys, re, datetime as dt, numpy as np, soundfile as sf, pathlib
import matplotlib; matplotlib.use("Agg"); import matplotlib.pyplot as plt
from scipy.signal import butter, sosfiltfilt, spectrogram
d = pathlib.Path(sys.argv[1])
x, sr = sf.read(str(d / "aufnahme.wav")); 
t0 = dt.datetime.strptime((d / "aufnahme.wav.start.txt").read_text().strip(), "%H:%M:%S.%f")
def off(s): return (dt.datetime.strptime(s, "%H:%M:%S.%f") - t0).total_seconds()
phases = []; rows = []
for line in (d / "Player.log").read_text(errors="ignore").splitlines():
    m = re.match(r"SOUNDPROBE (\d\d:\d\d:\d\d\.\d+) ([\d.]+);(\w+);(.*)", line)
    if not m: continue
    o = off(m.group(1)); ph = m.group(3); vals = [float(v) for v in m.group(4).split(";")]
    rows.append((o, ph, vals))
    if not phases or phases[-1][1] != ph: phases.append((o, ph))
win = int(sr * .1)
def level(sig):
    n = len(sig) // win; r = np.sqrt((sig[:n*win].reshape(n, win) ** 2).mean(1)) + 1e-7; return 20 * np.log10(r)
full = level(x)
hi = level(sosfiltfilt(butter(4, [900, 5000], "bandpass", fs=sr, output="sos"), x))
lo = level(sosfiltfilt(butter(4, 300, "lowpass", fs=sr, output="sos"), x))
tt = np.arange(len(full)) * .1
start, end = phases[0][0] - 3, rows[-1][0] + 2
print(f"recording {len(x)/sr:.1f}s, probe {start+3:.1f}..{end-2:.1f}s")
for i, (o, ph) in enumerate(phases):
    e = phases[i + 1][0] if i + 1 < len(phases) else end
    s = (tt >= o) & (tt < e)
    print(f"{ph:>14} {o:6.1f}-{e:6.1f}s full med{np.median(full[s]):6.1f} max{full[s].max():6.1f} | 0.9-5k med{np.median(hi[s]):6.1f} max{hi[s].max():6.1f} | <300 med{np.median(lo[s]):6.1f}")
seg = x[int(start * sr):int(end * sr)]
f, t, S = spectrogram(seg, sr, nperseg=2048, noverlap=1536)
fig, ax = plt.subplots(3, 1, figsize=(15, 10), sharex=True, gridspec_kw=dict(height_ratios=[3, 1.4, 1.4]))
ax[0].pcolormesh(t + start, f, 10 * np.log10(S + 1e-12), vmin=-120, vmax=-40, shading="auto", cmap="magma"); ax[0].set_yscale("symlog", linthresh=200); ax[0].set_ylim(30, 12000)
ax[0].set_ylabel("Hz")
s = (tt >= start) & (tt < end)
ax[1].plot(tt[s], full[s], label="gesamt"); ax[1].plot(tt[s], hi[s], label="0,9-5 kHz (Reifen/Rauschen)"); ax[1].plot(tt[s], lo[s], label="<300 Hz (Motor)")
ax[1].set_ylabel("dBFS"); ax[1].legend(loc="lower right", fontsize=8); ax[1].grid(alpha=.3)
names = ["side", "spin", "lock", "tyreVol", "spinVol", "burnVol", "lockVol", "chirps", "whooshes", "roar", "roarVol", "whooshVol"]
ro = np.array([r[0] for r in rows]); V = np.array([r[2] for r in rows])
for k in ["tyreVol", "spinVol", "burnVol", "lockVol", "roarVol"]:
    ax[2].plot(ro, V[:, names.index(k) + 1], label=k)
ax[2].set_ylabel("Quellen-Lautst."); ax[2].legend(loc="upper right", fontsize=8, ncol=5); ax[2].grid(alpha=.3)
for a in ax:
    for o, ph in phases: a.axvline(o, color="c", lw=.8, alpha=.7)
for o, ph in phases: ax[0].text(o + .1, 9000, ph, color="w", fontsize=8)
ax[2].set_xlabel("Sekunden in der Aufnahme"); fig.tight_layout(); fig.savefig(d / "fahrt-analyse.png", dpi=90)
print("saved", d / "fahrt-analyse.png")
