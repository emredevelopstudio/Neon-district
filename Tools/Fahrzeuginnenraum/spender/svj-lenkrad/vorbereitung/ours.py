import sys, os, pickle, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from frame import wheel_frame, dot
from render import render
parts = pickle.load(open(sys.argv[1], 'rb'))   # our movsteer parts (glTF mesh-local = movsteer_0 frame)
pts = list({tuple(v) for nm, p in parts.items() for v in p['pos']})
F = wheel_frame(pts, [0, -0.08, 0.04], [0, -1.0, 0.05], [0, 0, 1])
print({k: ([round(x, 4) for x in v] if isinstance(v, list) else round(v, 4) if isinstance(v, float) else v) for k, v in F.items()})
pickle.dump(F, open(sys.argv[2], 'wb'))
cols = {'movsteer_0_SUB3': (120, 90, 60), 'movsteer_0_SUB4': (90, 120, 160), 'movsteer_0_SUB5': (150, 150, 150), 'movsteer_0_SUB6': (200, 200, 60), 'movsteer_0_SUB0': (220, 160, 40), 'movsteer_0_SUB2': (200, 60, 200), 'movsteer_0_SUB1': (240, 240, 240)}
L = [dict(p, name=nm, tris=list(range(len(p['idx']) // 3))) for nm, p in parts.items()]
eye = [F['C'][k] + F['N'][k] * .8 for k in range(3)]
render(L, eye, F['C'], sys.argv[3], W=800, H=800, fov=32 * 0.146 / 0.146, colour_by=lambda p: cols[p['name']])
