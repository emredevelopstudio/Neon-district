import math
def jacobi(A, it=60):
    A = [row[:] for row in A]; V = [[1 if i == j else 0 for j in range(3)] for i in range(3)]
    for _ in range(it):
        p, q = max(((i, j) for i in range(3) for j in range(i + 1, 3)), key=lambda ij: abs(A[ij[0]][ij[1]]))
        if abs(A[p][q]) < 1e-15: break
        th = .5 * math.atan2(2 * A[p][q], A[q][q] - A[p][p]); c, s = math.cos(th), math.sin(th)
        for k in range(3):
            akp, akq = A[k][p], A[k][q]; A[k][p] = c * akp - s * akq; A[k][q] = s * akp + c * akq
        for k in range(3):
            apk, aqk = A[p][k], A[q][k]; A[p][k] = c * apk - s * aqk; A[q][k] = s * apk + c * aqk
        for k in range(3):
            vkp, vkq = V[k][p], V[k][q]; V[k][p] = c * vkp - s * vkq; V[k][q] = s * vkp + c * vkq
    return [A[i][i] for i in range(3)], [[V[k][i] for k in range(3)] for i in range(3)]
def plane(pts):
    n = len(pts); c = [sum(p[k] for p in pts) / n for k in range(3)]
    A = [[sum((p[i] - c[i]) * (p[j] - c[j]) for p in pts) / n for j in range(3)] for i in range(3)]
    w, v = jacobi(A); i = min(range(3), key=lambda k: w[k]); return c, v[i]
def norm(a): l = math.sqrt(sum(x * x for x in a)) or 1; return [x / l for x in a]
def cross(a, b): return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]
def dot(a, b): return sum(x * y for x, y in zip(a, b))
def wheel_frame(pts, guess_c, eye, upv, rmin_frac=.8, iters=3):
    """rim plane from the outermost vertices; circle centre by Kasa fit in the plane"""
    c = guess_c
    for _ in range(iters):
        d = [math.dist(p, c) for p in pts]; dm = max(d)
        rim = [p for p, x in zip(pts, d) if x > rmin_frac * dm]
        cc, n = plane(rim)
        if dot(n, [eye[k] - cc[k] for k in range(3)]) < 0: n = [-x for x in n]
        up = norm([upv[k] - dot(upv, n) * n[k] for k in range(3)]); right = cross(up, n)
        # Kasa circle fit in (right, up)
        P = [(dot([p[k] - cc[k] for k in range(3)], right), dot([p[k] - cc[k] for k in range(3)], up)) for p in rim]
        Sx = sum(x for x, y in P); Sy = sum(y for x, y in P); Sxx = sum(x * x for x, y in P); Syy = sum(y * y for x, y in P); Sxy = sum(x * y for x, y in P)
        Sz = sum(x * x + y * y for x, y in P); Sxz = sum(x * (x * x + y * y) for x, y in P); Syz = sum(y * (x * x + y * y) for x, y in P); N = len(P)
        M = [[Sxx, Sxy, Sx], [Sxy, Syy, Sy], [Sx, Sy, N]]; b = [Sxz, Syz, Sz]
        det = lambda m: m[0][0] * (m[1][1] * m[2][2] - m[1][2] * m[2][1]) - m[0][1] * (m[1][0] * m[2][2] - m[1][2] * m[2][0]) + m[0][2] * (m[1][0] * m[2][1] - m[1][1] * m[2][0])
        D = det(M); sol = []
        for k in range(3):
            Mk = [row[:] for row in M]
            for r in range(3): Mk[r][k] = b[r]
            sol.append(det(Mk) / D)
        cx, cy = sol[0] / 2, sol[1] / 2; R = math.sqrt(sol[2] + cx * cx + cy * cy)
        c = [cc[k] + right[k] * cx + up[k] * cy for k in range(3)]
    return dict(C=c, N=n, up=up, right=right, R=R, Rmax=dm, nrim=len(rim))
