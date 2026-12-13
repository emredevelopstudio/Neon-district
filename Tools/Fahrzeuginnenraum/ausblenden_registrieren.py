"""ausblenden_registrieren.py <..._Data> - registers NeonHiddenVehicles.Install (BeforeSceneLoad) in the player."""
import json, sys
p = sys.argv[1] + '/RuntimeInitializeOnLoads.json'
d = json.load(open(p, encoding='utf-8'))
if not any(r['className'] == 'NeonHiddenVehicles' for r in d['root']):
    d['root'].append({'assemblyName': 'NeonCabinDonors', 'nameSpace': '', 'className': 'NeonHiddenVehicles', 'methodName': 'Install', 'loadTypes': 1, 'isUnityClass': False})
    json.dump(d, open(p, 'w', encoding='utf-8'), separators=(',', ':'))
    print('eingetragen')
else: print('schon da')
