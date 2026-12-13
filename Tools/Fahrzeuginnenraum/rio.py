"""rio.py <Data-Ordner> Klasse:Methode:loadType ... - traegt RuntimeInitializeOnLoad-Eintraege ein (Hardlink wird vorher aufgeloest)."""
import json, sys, os, shutil
p = os.path.join(sys.argv[1], 'RuntimeInitializeOnLoads.json')
d = json.load(open(p, encoding='utf-8-sig'))
tmp = p + '.tmp'; shutil.copyfile(p, tmp); os.remove(p); os.rename(tmp, p)
have = {(x['className'], x['methodName']) for x in d['root']}
for a in sys.argv[2:]:
    c, m, t = a.split(':')
    if (c, m) in have: continue
    d['root'].append({'assemblyName': 'Assembly-CSharp', 'nameSpace': '', 'className': c, 'methodName': m, 'loadTypes': int(t), 'isUnityClass': False})
    print('neu', c, m)
json.dump(d, open(p, 'w', encoding='utf-8'), indent=4)
