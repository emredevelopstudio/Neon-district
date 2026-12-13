"""Alle String-Literale der genannten Dateien, die noch nicht in en.tsv stehen (Zeilennummern egal).
python luecken.py <datei.cs>... > luecken.tsv"""
import re, sys, os
sys.path.insert(0, os.path.dirname(__file__))
H = os.path.dirname(os.path.abspath(__file__))
have = set()
for l in open(os.path.join(H, '..', '..', 'Assets', 'StreamingAssets', 'Lang', 'en.tsv'), encoding='utf-8'):
    if l.startswith('#') or '\t' not in l: continue
    k = l.split('\t')[0].lstrip('~'); have.add(k); have.add(k.strip())
src = open(os.path.join(H, 'extract.py'), encoding='utf-8').read()
ns = {}; exec(src.split('found = ')[0], ns)   # template(), lit
seen = set()
sys.stdout.reconfigure(encoding='utf-8')
for f in sys.argv[1:]:
    for line in open(f, encoding='utf-8-sig'):
        s = line.strip()
        if s.startswith('//') or 'Debug.Log' in s or 'PlayerPrefs' in s or 'Resources.Load' in s or 'new GameObject(' in s: continue
        for m in ns['lit'].finditer(line):
            try: t = ns['template'](m.group(1), m.group(2))
            except Exception: continue
            if not re.search(r'[A-Za-zÄÖÜäöüß]{3}', t) or t in have or t.strip() in have or t in seen: continue
            if re.fullmatch(r'[A-Za-z0-9_./\-]+', t) and not re.search('[äöüÄÖÜß]', t) and not re.fullmatch(r'[A-ZÄÖÜ][a-zäöüß]+', t): continue
            seen.add(t); print(t.replace('\n', '\\n') + '\t' + os.path.basename(f))
