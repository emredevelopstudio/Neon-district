import sys
# near.py <texturen.txt> x0 x1 y0 y1 z0 z1 [maxsize]: drawn renderers whose centre lies in the box
f = sys.argv[1]; b = [float(v) for v in sys.argv[2:8]]; mx = float(sys.argv[8]) if len(sys.argv) > 8 else 99
for line in open(f, encoding='utf-8'):
    if not line.startswith('+'): continue
    head = line.split('|')[0].replace(',', '.').split()
    x, y, z, s = float(head[1]), float(head[2]), float(head[3]), float(head[5])
    if b[0] <= x <= b[1] and b[2] <= y <= b[3] and b[4] <= z <= b[5] and s <= mx: print(line.rstrip()[:260])
