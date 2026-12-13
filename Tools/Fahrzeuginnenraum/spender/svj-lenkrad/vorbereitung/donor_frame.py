import sys, os, pickle, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from frame import wheel_frame, dot
near = pickle.load(open(sys.argv[1], 'rb'))
c1 = [c for c in near if c['cid'] == 1][0]
pts = list({tuple(c1['pos'][i]) for ti in c1['tris'] for i in c1['idx'][3 * ti:3 * ti + 3]})
F = wheel_frame(pts, [0.303, -0.31, 0.6], [0.30, 0.1, 0.86], [0, 0, 1])
print({k: ([round(x, 4) for x in v] if isinstance(v, list) else round(v, 4) if isinstance(v, float) else v) for k, v in F.items()})
pickle.dump(F, open(sys.argv[2], 'wb'))
