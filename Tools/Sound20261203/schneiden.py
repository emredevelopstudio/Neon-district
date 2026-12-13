import sys, json, numpy as np, soundfile as sf, pathlib
from scipy.signal import butter, sosfiltfilt, resample_poly
SRC = pathlib.Path(sys.argv[1]); OUT = pathlib.Path(sys.argv[2]); OUT.mkdir(parents=True, exist_ok=True)
SR = 44100
ref, rsr = sf.read(sys.argv[3], always_2d=True); ref = ref.mean(1)
REF_RMS = float(np.sqrt(np.mean(ref ** 2)))
print("Referenz TyreSkidRecorded:", len(ref) / rsr, "s, RMS dBFS", 20 * np.log10(REF_RMS))

def load(i):
    x, sr = sf.read(str(SRC / f"{i}.ogg"), always_2d=True); x = x.mean(1)
    if sr != SR:
        from math import gcd
        g = gcd(SR, sr); x = resample_poly(x, SR // g, sr // g)
    return x

def filt(x, hp=None, lp=None):
    if hp: x = sosfiltfilt(butter(4, hp, "highpass", fs=SR, output="sos"), x)
    if lp: x = sosfiltfilt(butter(4, lp, "lowpass", fs=SR, output="sos"), x)
    return x

def loop(x, a, b, xf):
    n = int(round((b - a) * SR)); k = int(round(xf * SR)); a0 = int(round(a * SR))
    s = x[a0:a0 + n + k]
    out = s[:n].copy(); t = np.linspace(0, 1, k)
    out[:k] = s[n:n + k] * np.cos(t * np.pi / 2) + s[:k] * np.sin(t * np.pi / 2)
    return out

def oneshot(x, a, b, fin, fout):
    s = x[int(a * SR):int(b * SR)].copy()
    i = int(fin * SR); o = int(fout * SR)
    s[:i] *= np.linspace(0, 1, i) ** 2; s[-o:] *= np.linspace(1, 0, o) ** 2
    return s

def rms(x): return float(np.sqrt(np.mean(x ** 2)))
def peak_window_rms(x, w=.25):
    n = int(w * SR); return max(rms(x[i:i + n]) for i in range(0, len(x) - n, n // 2))

def peak_time(x, w=.1):
    n = int(w * SR); e = [rms(x[i:i + n]) for i in range(0, len(x) - n, n // 4)]
    return (int(np.argmax(e)) * (n // 4) + n / 2) / SR

meta = {}
def save(name, y, gain_db_vs_ref=0.0, mode="rms", **info):
    level = rms(y) if mode == "rms" else peak_window_rms(y)
    y = y * (REF_RMS * 10 ** (gain_db_vs_ref / 20) / level)
    pk = np.abs(y).max()
    if pk > .97: y *= .97 / pk
    sf.write(str(OUT / f"{name}.wav"), y.astype(np.float32), SR, subtype="PCM_16")
    meta[name] = dict(seconds=round(len(y) / SR, 3), rms_dbfs=round(20 * np.log10(rms(y)), 1), **info)
    print(f"{name:16} {len(y)/SR:5.2f}s RMS {20*np.log10(rms(y)):6.1f} dBFS  {info}")

x = filt(load("71739"), hp=280); save("TyreDrift", loop(x, 3.0, 12.0, .45), src=71739)
x = filt(load("71740"), hp=250); save("TyreSpin", loop(x, 3.15, 5.40, .25), src=71740)
x = filt(load("628044"), hp=220); save("TyreBurnout", loop(x, 5.0, 11.0, .45), src=628044)
x = filt(load("71741"), hp=300); t = peak_time(x)
save("TyreChirp", oneshot(x, t - .12, t + .38, .01, .18), mode="peak", src=71741)
x = filt(load("772248"), hp=110); save("TrafficRoar", loop(x, .2, 5.0, .45), src=772248)
for name, i in (("PassByA", "465397"), ("PassByB", "22598")):
    x = filt(load(i), hp=70); t = peak_time(x)
    # +5 dB (03.12. abends): the pass-by peaks were 14 dB under the engine in the loopback test.
    save(name, oneshot(x, t - 1.6, t + 2.2, .5, .9), 5.0, mode="peak", src=int(i), peak_at=1.6)
x = filt(load("457294"), hp=350, lp=9000)
save("NitroStart", oneshot(x, 0.0, 2.6, .004, 1.4), mode="peak", src=457294)
save("NitroFlow", loop(x, 10.0, 14.0, .5), src=457294)
(OUT / "meta.json").write_text(json.dumps(meta, indent=1))
