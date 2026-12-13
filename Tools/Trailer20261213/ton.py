"""Tonspur des Trailers (48 kHz Stereo): gekuerzte Musik (plan.MUSIC_CUT) + Motoren, Reifen, Sirene passend zum Schnitt.
python ton.py <musik-ordner> <cc0-ton-ordner> <spiel-Effekte-ordner> <aus.wav>
Quellen: Freesound CC0 (Credits.txt) und die Spiel-Effekte (StreamingAssets/VehicleAudio/Effekte)."""
import sys, pathlib, subprocess
import numpy as np
from scipy.io import wavfile
from scipy.signal import resample_poly
sys.path.insert(0, str(pathlib.Path(__file__).parent))
import plan

RATE = 48000
musik, roh, effekte, out = sys.argv[1:5]


def load(path):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-f", "f32le", "-ac", "2", "-ar", str(RATE), "-"],
                         capture_output=True, check=True).stdout
    x = np.frombuffer(raw, np.float32).reshape(-1, 2).copy()
    return x / (np.max(np.abs(x)) or 1)


def db(v):
    return 10 ** (v / 20)


mix = np.zeros((int((plan.LENGTH + 1) * RATE), 2), np.float32)


def place(clip, at, gain=0.0, fade_in=.01, fade_out=.08, length=None, pan=0.0, offset=0.0):
    clip = clip[int(offset * RATE):].copy()
    if length is not None:
        clip = clip[: int(length * RATE)]
    n = len(clip)
    if n == 0:
        return
    env = np.ones(n, np.float32)
    fi, fo = min(n, max(1, int(fade_in * RATE))), min(n, max(1, int(fade_out * RATE)))
    env[:fi] *= np.linspace(0, 1, fi)
    env[-fo:] *= np.linspace(1, 0, fo)
    clip *= env[:, None] * db(gain)
    clip[:, 0] *= min(1, 1 - pan)
    clip[:, 1] *= min(1, 1 + pan)
    start = int(at * RATE)
    if start < 0:
        clip, start = clip[-start:], 0
    end = min(len(mix), start + len(clip))
    if end > start:
        mix[start:end] += clip[: end - start]


def peak(clip, at, gain=0.0, pan=0.0, **kw):
    """Legt den Clip so, dass seine lauteste Stelle (Vorbeifahrt) genau bei `at` liegt."""
    e = np.convolve(np.abs(clip).max(axis=1), np.ones(int(.05 * RATE)), "same")
    place(clip, at - np.argmax(e) / RATE, gain, pan=pan, **kw)


def slower(clip, factor):
    """Zeitlupe: tiefer und langsamer (wie ein abgespieltes Band)."""
    up = int(round(factor * 20))
    return resample_poly(clip, up, 20, axis=0).astype(np.float32)


def loop_to(clip, seconds, xfade=.4):
    need, x = int(seconds * RATE), int(xfade * RATE)
    result = clip.copy()
    while len(result) < need:
        ramp = np.linspace(0, 1, x)[:, None]
        result = np.concatenate([result[:-x], result[-x:] * (1 - ramp) + clip[:x] * ramp, clip[x:]])
    return result[:need]


# ---------- Musik: Teil A bis zum Phrasenende, Teil B ab der ruhigen Phrase vor dem Finale ----------
m = load(f"{musik}/{plan.MUSIC}") * db(-1.5)
# Der leise Aufbau (bis zum ersten Schlag bei 17,3 s) etwas naeher heran: +6 dB, zum Schlag hin auf 0
lift = np.ones(len(m), np.float32)
k0, k1 = int(15.5 * RATE), int(17.2 * RATE)
lift[:k0] = db(6); lift[k0:k1] = np.linspace(db(6), 1, k1 - k0)
m *= lift[:, None]
a, b = plan.MUSIC_CUT
x = int(.03 * RATE)   # kurzer Gleichleistungs-Uebergang genau auf dem Schlagraster
A, B = m[: int(a * RATE) + x], m[int(b * RATE):]
ramp = np.linspace(0, np.pi / 2, x)[:, None]
music = np.concatenate([A[:-x], A[-x:] * np.cos(ramp) + B[:x] * np.sin(ramp), B[x:]])
mix[: min(len(mix), len(music))] += music[: len(mix)]

flyby = load(f"{roh}/v8_flyby.mp3")
fast = load(f"{roh}/fast_pass.mp3")
accel = load(f"{roh}/v8_accel.mp3")
rev = load(f"{roh}/supercar_rev.mp3")
siren = load(f"{roh}/police_siren.mp3")
aggressive = load(f"{roh}/pass_aggressive.mp3")
drift = load(f"{effekte}/TyreDrift.wav")
chirp = load(f"{effekte}/TyreChirp.wav")
roar = load(f"{effekte}/TrafficRoar.wav")
nitro = load(f"{effekte}/NitroStart.wav")

# ---------- Akt 1: Stadt, Wohnwagen, Villa, Start ----------
place(loop_to(roar, 12.5), 0, -26, fade_in=2.0, fade_out=1.5)          # ferne Stadt
place(rev, 13.2, -13, fade_in=1.6, length=4.3, fade_out=.3)            # Motoren am Start
place(chirp, 16.9, -14, length=.5)
# ---------- Akt 2: Rennen ----------
peak(flyby, 17.73, -2)                                                 # vorbei an der Kamera
place(fast, 17.73 - 2.2, -9, fade_in=.3, length=3.2, fade_out=.4, pan=.3)
place(drift, 20.5, -6, length=2.1, fade_in=.05, fade_out=.5)           # Kurve
place(chirp, 21.2, -10, length=.8)
place(accel, 22.69, -6, length=2.0)                                    # Spiegelkamera
place(nitro, 23.0, -11)
place(accel, 24.2, -8, length=1.3)
peak(flyby, 27.97, -3, pan=-.5)                                        # Mitte: links und rechts vorbei
peak(fast, 28.08, -5, pan=.5)
place(accel, 28.1, -7, length=2.4, fade_out=.4)                        # Rad
place(loop_to(roar, 3.2), 28.0, -16, fade_in=.2, fade_out=.4)
peak(aggressive, 31.97, -3)                                            # Lamborghini vorbei
place(slower(rev, 2.2)[:int(5.6 * RATE)], 33.36, -7, fade_in=.05, fade_out=.8)   # Zeitlupe
place(slower(flyby, 2.6), 34.4, -9)
place(accel, 38.69, -8, length=1.6)                                    # Porsche
place(rev, 40.69, -10, length=1.8, offset=1.0)                         # Bugatti
place(accel, 42.69, -8, length=2.4)                                    # Ferrari
# ---------- Polizei ----------
s = loop_to(siren, 9.6)
t = np.arange(len(s)) / RATE
env = (np.clip(t / 4.5, 0, 1) ** 1.6 * .8 + .12).astype(np.float32)
place(s * env[:, None], 45.35, -9, fade_in=.8, fade_out=.6)
place(accel, 46.2, -9, length=1.8)
place(loop_to(roar, 5.3), 49.37, -20, fade_in=.3, fade_out=.8)
# ---------- Finale: Schnitte auf jedem zweiten Schlag ----------
for T, take, _, _ in plan.SHOTS:
    if 54.7 <= T < 65:
        if take == "auto-vorbei-nissan_gtr_r35_nismo":
            peak(flyby, 56.52, -4, pan=.2)
        elif take == "auto-vorbei-lamborghini_svj":
            peak(aggressive, 64.13, -4)
        elif "hoch" in take:
            place(accel, T, -7, length=1.3, fade_out=.15)
            place(nitro, T + .2, -10)
        elif "polizei" in take:
            place(siren, T, -12, length=1.3, fade_out=.2)
        else:
            place(accel, T, -10, length=1.3, fade_out=.15)
peak(slower(aggressive, 3.0), 68.79, -5, fade_out=1.0)                 # Zeitlupen-Finale: E46, dann Streife
peak(slower(flyby, 3.0), 69.6, -9, pan=-.3)
place(slower(siren[: 3 * RATE], 2.0), 69.3, -12, fade_in=.6, fade_out=1.2)
# ---------- Logo ----------
place(rev, plan.LOGO + .25, -14, length=2.6, fade_in=.05, fade_out=1.2)

peak = np.max(np.abs(mix))
# Lauter fuer YouTube (~-14 LUFS): +5 dB, Spitzen mit weichem Begrenzer (5 ms Vorschau, 80 ms Rueckweg) auf -3 dBFS
from scipy.ndimage import maximum_filter1d, uniform_filter1d
mix *= db(-3.0 + 5.0) / max(peak, 1e-6)
level = maximum_filter1d(np.max(np.abs(mix), axis=1), int(.005 * RATE) * 2 + 1)
gain = np.minimum(1, db(-3.0) / np.maximum(level, 1e-6))   # -3 dBFS: Luft fuer AAC-Ueberschwinger
gain = np.minimum(gain, uniform_filter1d(gain, int(.08 * RATE)))
mix *= uniform_filter1d(gain, int(.005 * RATE))[:, None]
mix = np.clip(mix, -db(-2.5), db(-2.5))
mix = mix[: int(plan.LENGTH * RATE)]
fade = int(1.0 * RATE)
mix[-fade:] *= np.linspace(1, 0, fade)[:, None]
wavfile.write(out, RATE, (mix * 32767).astype(np.int16))
print("geschrieben", out, f"Spitze vorher {20 * np.log10(peak):.1f} dBFS")
