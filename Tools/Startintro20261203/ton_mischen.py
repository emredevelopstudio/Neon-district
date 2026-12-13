"""Mischt die Tonspur fuer den Intro-Film (40 s, 48 kHz Stereo).
python ton_mischen.py <cc0-roh-Ordner> <Effekte-Ordner> <ausgabe.wav>
Quellen: Freesound CC0 (siehe Intro-Credits.txt) und die Spiel-Effekte (StreamingAssets/VehicleAudio/Effekte).
Zeitplan passt zu NeonIntroFilmDirector (Schnitte 4,8 / 7 / 11 / 15 / 19,5 / 24 / 29 / 34,5 s; Streife ab 23,5 s)."""
import sys, subprocess, numpy as np
from scipy.io import wavfile

RATE = 48000
LENGTH = 40.0
roh, effekte, out = sys.argv[1], sys.argv[2], sys.argv[3]


def load(path):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-f", "f32le", "-ac", "2", "-ar", str(RATE), "-"],
                         capture_output=True, check=True).stdout
    return np.frombuffer(raw, dtype=np.float32).reshape(-1, 2).copy()


def db(x):
    return 10 ** (x / 20)


mix = np.zeros((int(LENGTH * RATE), 2), np.float32)


def place(clip, at, gain_db=0.0, fade_in=0.01, fade_out=0.05, length=None, pan=0.0):
    clip = clip.copy()
    if length is not None:
        clip = clip[: int(length * RATE)]
    n = len(clip)
    if n == 0:
        return
    env = np.ones(n, np.float32)
    fi, fo = max(1, int(fade_in * RATE)), max(1, int(fade_out * RATE))
    env[:fi] *= np.linspace(0, 1, min(fi, n))[: min(fi, n)] if fi <= n else 1
    env[-fo:] *= np.linspace(1, 0, min(fo, n))
    clip *= env[:, None] * db(gain_db)
    if pan:
        clip[:, 0] *= min(1, 1 - pan)
        clip[:, 1] *= min(1, 1 + pan)
    start = int(at * RATE)
    if start < 0:
        clip = clip[-start:]
        start = 0
    end = min(len(mix), start + len(clip))
    if end > start:
        mix[start:end] += clip[: end - start]


def loop_to(clip, seconds, xfade=0.4):
    need = int(seconds * RATE)
    x = int(xfade * RATE)
    result = clip.copy()
    while len(result) < need:
        ramp = np.linspace(0, 1, x)[:, None]
        tail = result[-x:] * (1 - ramp) + clip[:x] * ramp
        result = np.concatenate([result[:-x], tail, clip[x:]])
    return result[:need]


def norm(clip):
    peak = np.max(np.abs(clip)) or 1
    return clip / peak


music = norm(load(f"{roh}/cyberpunk_beat.ogg"))
siren = norm(load(f"{roh}/police_siren.ogg"))
flyby = norm(load(f"{roh}/v8_flyby.ogg"))
fast = norm(load(f"{roh}/fast_pass.ogg"))
aggressive = norm(load(f"{roh}/pass_aggressive.ogg"))
accel = norm(load(f"{roh}/v8_accel.ogg"))
rev = norm(load(f"{roh}/supercar_rev.ogg"))
drift = norm(load(f"{effekte}/TyreDrift.wav"))
chirp = norm(load(f"{effekte}/TyreChirp.wav"))
roar = norm(load(f"{effekte}/TrafficRoar.wav"))
nitro = norm(load(f"{effekte}/NitroStart.wav"))

# Musik: unter der ganzen Szene, am Ende ausblenden.
bed = loop_to(music, LENGTH)
env = np.ones(len(bed), np.float32)
env[: int(1.5 * RATE)] = np.linspace(0, 1, int(1.5 * RATE))
fade = int(3.5 * RATE)
env[-fade:] = np.linspace(1, 0, fade)
place(bed * env[:, None], 0, -9)

# 0-4,8 s Kran hinter E46 und R34: Stadt, beide Motoren.
place(loop_to(roar, 5.0), 0, -20, fade_in=1.0, fade_out=0.6)
place(rev, 0.6, -15, fade_in=1.2, length=4.0, fade_out=0.5)
# 4,8-7 s Strassenkamera: die beiden Wagen rasen bei ~5,7 s vorbei.
place(fast, 5.7 - 2.4, -3, fade_in=0.4, length=3.6, fade_out=0.4)
place(flyby, 5.7 - 0.55, -1)
place(flyby, 6.0 - 0.55, -6, pan=0.3)
# 7-11 s Kurve: Anbremsen, Reifen quietschen ~8,6 s, raus mit Nitro.
place(accel[::-1].copy(), 6.6, -14, length=1.2, fade_out=0.4)
place(drift, 8.4, -5, length=2.0, fade_in=0.05, fade_out=0.5)
place(chirp, 9.0, -8, length=1.0, fade_out=0.3)
place(accel, 9.4, -4, length=2.0)
place(nitro, 9.7, -9)
# 11-15 s Verfolgerkamera: hochschalten.
place(accel, 11.0, -5, length=2.0, fade_out=0.2)
place(accel, 13.0, -6, length=2.0, fade_out=0.3)
# 15-19,5 s Seitenkamera: Motor nah.
place(rev, 15.0, -9, length=4.5, fade_in=0.2, fade_out=0.3)
place(aggressive, 17.6, -6)
# 19,5-24 s Frontkamera: Tuer an Tuer.
place(accel, 19.6, -6, length=2.0)
place(accel, 21.8, -6, length=2.0)
# Sirene erst ab 23,5 s: weit hinten, kommt bis 29 s heran, laut hinter der Streife.
siren_bed = loop_to(siren, 16.5)
t = np.arange(len(siren_bed)) / RATE
s_env = np.clip(t / 5.5, 0, 1) ** 1.5 * 0.85 + 0.08
tail = int(4 * RATE)
s_env[-tail:] *= np.linspace(1, 0.2, tail)
place(siren_bed * s_env[:, None].astype(np.float32), 23.5, -7, fade_in=1.5, fade_out=1.5)
# 24-29 s: die Racer weiter vorn, Gas.
place(accel, 24.5, -7, length=2.0)
place(aggressive, 27.2, -8)
# 29-34,5 s hinter der Streife.
place(rev, 29.2, -11, length=5.0, fade_in=0.4, fade_out=0.5)
# 34,5-40 s Kran hoch: alles entfernt sich in die Stadt.
place(loop_to(roar, 5.5), 34.5, -18, fade_in=0.4, fade_out=3.0)

peak = np.max(np.abs(mix))
mix *= db(-1.0) / max(peak, 1e-6)
wavfile.write(out, RATE, (mix * 32767).astype(np.int16))
print("geschrieben", out, f"Spitze vorher {20*np.log10(peak):.1f} dBFS")
