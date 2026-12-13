"""Schnittplan des YouTube-Trailers (Zeiten T in Sekunden im fertigen Video, 30 fps).
Musik: Freesound 672785 "cyberpunk_trailer" (Bertsz, CC0), gekuerzt: 0-49,37 s + 89,34 s-Ende
(Phrasen 5,34 s ab dem ersten Schlag bei 17,33 s; Finale-Schlag 94,68 s -> T 54,71)."""

FPS = 30
MUSIC = "672785.mp3"
MUSIC_CUT = (49.37, 89.34)   # bis hier Teil A, ab hier Teil B
LENGTH = 76.5
LOGO = 71.0

# (T-Beginn, Take, Startsekunde im Take, Optionen); jedes Stueck endet am Beginn des naechsten
SHOTS = [
    (0.00, "ort-luft", 0.6, {"fade_in": 1.4}),
    (4.60, "ort-wohnwagen", 1.2, {}),
    (8.60, "ort-villa", 1.6, {}),
    (12.60, "rennen-start", 0.2, {}),
    (17.33, "rennen-vorbei", 1.0, {"flash": 1, "shake": 1}),
    (19.70, "rennen-drohne", 1.2, {}),
    (22.69, "rennen-spiegel", 0.5, {"flash": 1, "shake": .6}),
    (25.40, "rennen-mitte", 0.1, {}),
    (28.01, "rennen-rad", 0.5, {"flash": 1, "shake": .8}),
    (31.20, "auto-vorbei-lamborghini_svj", 0.9, {"shake": .5}),
    (33.36, "rennen-zeitlupe", 0.0, {"flash": 1}),
    (38.69, "auto-front-porsche_911_gt3_rs_992", 0.6, {}),
    (40.69, "auto-heck-bugatti_chiron", 0.6, {"shake": .5}),
    (42.69, "auto-seite-ferrari_laferrari", 0.4, {}),
    (45.35, "polizei-anflug", 0.0, {"flash": 1}),
    (49.37, "polizei-blaulicht", 0.2, {}),
    (54.71, "auto-hoch-toyota_supra_a80", 0.8, {"flash": 1.3, "shake": .7}),
    (56.05, "auto-vorbei-nissan_gtr_r35_nismo", 1.2, {"shake": .8}),
    (57.38, "rennen-start", 3.0, {"shake": .6}),
    (58.72, "polizei-anflug", 4.0, {"shake": .6}),
    (60.05, "rennen-spiegel", 2.5, {"shake": .8}),
    (61.39, "rennen-drohne", 2.0, {}),
    (62.72, "rennen-rad", 2.5, {"shake": 1}),
    (64.06, "auto-vorbei-lamborghini_svj", 1.6, {"shake": .8}),
    (65.39, "finale-zeitlupe", 3.0, {"flash": .8}),
    (LOGO, None, 0, {}),
]

# (von, bis, Text, Art): "karte" = ruhige Zeile, "wort" = grosses Schlagwort mit Glitch
TITLES = [
    (1.0, 4.1, "EINE STADT. EINE NACHT.", "karte"),
    (5.0, 8.2, "DU FÄNGST GANZ UNTEN AN.", "karte"),
    (9.0, 12.2, "DEIN ZIEL: GANZ OBEN.", "karte"),
    (22.75, 24.55, "STRASSENRENNEN", "wort"),
    (38.75, 40.45, "TRAUMWAGEN", "wort"),
    (45.45, 47.25, "VERFOLGUNGSJAGDEN", "wort"),
    (50.2, 53.9, "UND DIE POLIZEI SCHLÄFT NIE.", "karte"),
]
TAGLINE = "OFFENE WELT  ·  STRASSENRENNEN  ·  POLIZEI"


def music_to_T(t):
    a, b = MUSIC_CUT
    return t if t < a else a + (t - b)


def shot_at(T):
    for i in range(len(SHOTS) - 1):
        if SHOTS[i][0] <= T < SHOTS[i + 1][0]:
            return i
    return None
