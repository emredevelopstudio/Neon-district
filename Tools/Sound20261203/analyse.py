import sys, numpy as np, soundfile as sf, pathlib
d = pathlib.Path(sys.argv[1])
for f in sorted(d.glob("*.ogg")):
    x, sr = sf.read(str(f), always_2d=True); x = x.mean(1)
    dur = len(x) / sr
    win = int(sr * .25); n = len(x) // win
    rms = np.array([np.sqrt(np.mean(x[i*win:(i+1)*win] ** 2)) + 1e-9 for i in range(n)])
    db = 20 * np.log10(rms)
    peak = db.max()
    loud = db > peak - 10
    # longest run of steady loud segments (for loops)
    best = cur = 0
    for v in loud:
        cur = cur + 1 if v else 0; best = max(best, cur)
    # spectral info of loudest second
    i0 = int(np.argmax(rms)) * win; seg = x[i0:i0 + sr] if i0 + sr < len(x) else x[-sr:]
    spec = np.abs(np.fft.rfft(seg * np.hanning(len(seg)))); fr = np.fft.rfftfreq(len(seg), 1 / sr)
    cen = (spec * fr).sum() / spec.sum()
    band = (fr > 300) & (fr < 6000)
    pk = fr[band][np.argmax(spec[band])]
    tonal = spec[band].max() / np.median(spec[band])
    env = "".join(" .:-=+*#%@"[min(9, max(0, int((v - peak + 40) / 4)))] for v in db[:: max(1, n // 60)])
    print(f"{f.stem:>7} {dur:6.1f}s sr{sr} peak{peak:6.1f}dB steady{best*.25:5.1f}s cen{cen:6.0f}Hz pk{pk:6.0f}Hz tonal{tonal:6.1f} |{env}|")
