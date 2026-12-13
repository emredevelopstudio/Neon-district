"""Baut Assets/StreamingAssets/Lang/en.tsv aus kandidaten.tsv + uebersetzung-*.txt (Zeilennummer<TAB>Englisch)
und nachtrag.tsv (Deutsch<TAB>Englisch, direkt, z. B. aus der Laufzeit-Erfassung)."""
import re, glob, os
H = os.path.dirname(os.path.abspath(__file__))
de = [l.rstrip('\n').split('\t')[0] for l in open(os.path.join(H, 'kandidaten.tsv'), encoding='utf-8')]
PH = re.compile(r'\{[A-Za-z0-9_]+(?::[^}]*)?\}')
def tmpl(d, e):
    names = []
    for m in PH.finditer(d):
        if m.group(0) not in names: names.append(m.group(0))
    if names:
        d = PH.sub('{}', d)
        e = PH.sub(lambda m: '{%d}' % names.index(m.group(0)) if m.group(0) in names else m.group(0), e)
    return d, e
rows = {}
def add(d, e):
    d, e = tmpl(d, e)
    forced = d.startswith('~')
    if forced: d = d[1:]
    frag = forced or d != d.strip() and d.strip() != ''
    if frag and d.strip():
        # Stueck eines laengeren Textes: die Leerzeichen am Rand gehoeren zum Satzbau, Englisch uebernimmt die deutschen.
        e = d[:len(d) - len(d.lstrip())] + e.strip() + d[len(d.rstrip()):]
    key = ('~' if frag else '') + d
    if d and e and key not in rows: rows[key] = e
for f in sorted(glob.glob(os.path.join(H, 'uebersetzung-*.txt'))):
    for l in open(f, encoding='utf-8'):
        l = l.rstrip('\n')
        if not l or l.startswith('#'): continue
        n, e = l.split('\t', 1)
        add(de[int(n) - 1], e)
nt = os.path.join(H, 'nachtrag.tsv')
if os.path.exists(nt):
    for l in open(nt, encoding='utf-8'):
        l = l.rstrip('\n')
        if l and not l.startswith('#') and '\t' in l:
            d, e = l.split('\t', 1); add(d.replace('\\n', '\n'), e)
out = os.path.join(H, '..', '..', 'Assets', 'StreamingAssets', 'Lang')
os.makedirs(out, exist_ok=True)
with open(os.path.join(out, 'en.tsv'), 'w', encoding='utf-8', newline='\n') as w:
    w.write('# Neon District English. German<TAB>English. {} = any text, ~ = piece of a longer text. Built by Tools/Sprache20261213/zusammenbauen.py\n')
    for k, e in rows.items(): w.write(k.replace('\n', '\\n') + '\t' + e.replace('\n', '\\n') + '\n')
print(len(rows), 'Eintraege')
