"""Compare STEERLAB VMAX results with factory figures.
usage: python vmaxvergleich.py <log> [<log> ...]
Reference: factory data (0-100, Vmax); 0-200 factory where published, else a
magazine test (marked *). Vmax = factory figure incl. the optional limiter
package where the game car uses it."""
import sys, json, re
REF = {  # id: (name, PS, 0-100, 0-200, vmax)
    "bmw": ("BMW M3 GTS (E92)", 450, 4.4, 14.5, 305),
    "bmw_m3_e46": ("BMW M3 (E46)", 343, 5.2, 18.0, 250),
    "bmw_m4_f82": ("BMW M4 (F82)", 431, 4.3, 14.1, 280),
    "bmw_m4_g82": ("BMW M4 Competition (G82)", 510, 3.9, 12.5, 290),
    "bmw_m5_f90": ("BMW M5 (F90)", 600, 3.4, 11.1, 305),
    "bmw_m8_f92": ("BMW M8 (F92)", 600, 3.3, 11.0, 305),
    "c63_coupe": ("Mercedes-AMG C63 S Coupe", 510, 3.9, 12.4, 290),
    "mercedes_amg_gt63s": ("Mercedes-AMG GT 63 S", 639, 3.2, 10.7, 315),
    "toyota_supra_a80": ("Toyota Supra (A80)", 330, 4.9, 16.5, 250),
    "nissan_skyline_rb26": ("Nissan Skyline GT-R (R34)", 330, 4.9, 18.5, 250),
    "nissan_gtr_r35_nismo": ("Nissan GT-R Nismo", 600, 2.8, 10.2, 315),
    "porsche_911_turbo_s": ("Porsche 911 Turbo S (992)", 650, 2.7, 8.9, 330),
    "porsche_911_gt2_rs": ("Porsche 911 GT2 RS (991.2)", 700, 2.8, 8.3, 340),
    "porsche_911_gt3_rs_992": ("Porsche 911 GT3 RS (992)", 525, 3.2, 10.6, 296),
    "audi_r8_v10_gt": ("Audi R8 V10 GT RWD", 620, 3.4, 10.1, 320),
    "lamborghini_svj": ("Lamborghini Aventador SVJ", 770, 2.8, 8.6, 350),
    "ferrari_laferrari": ("Ferrari LaFerrari", 963, 2.9, 6.9, 350),
    "bugatti_chiron": ("Bugatti Chiron", 1500, 2.4, 6.1, 420),
}
rows = []
for path in sys.argv[1:]:
    for line in open(path, encoding="utf-8", errors="replace"):
        m = re.search(r"STEERLAB VMAX (\{.*\})", line)
        if m: rows.append(json.loads(m.group(1)))
def pct(game, ref):
    return "   -  " if game < 0 else "%+5.0f%%" % (100 * (game - ref) / ref)
print("%-28s %-9s | 0-100 Spiel/Werk      | 0-200 Spiel/Werk       | Vmax Spiel/Werk (Grenze) | Ende" % ("Auto", "Modus"))
for r in rows:
    name, ps, a, b, v = REF.get(r["id"], (r["id"], 0, 0, 0, 0))
    print("%-28s %-9s | %5.2f / %4.1f %s | %5.2f / %4.1f %s | %5.1f / %3.0f %s (%3.0f) | %s %s @%4.0f/%4.0f %s" % (
        name[:28], r["mode"][:9], r["t100"], a, pct(r["t100"], a), r["t200"], b, pct(r["t200"], b),
        r["vmaxKmh"], v, pct(r["vmaxKmh"], v), r["limitKmh"], r["stopReason"], r["endGear"], r["endRpm"], r["redlineRpm"],
        "Begrenzer" if r["limiterHit"] else ""))
