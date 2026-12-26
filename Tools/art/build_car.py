"""Make the mesh of a coupe with the size of a Mercedes-AMG C 63 S (C205) from formulas and outlines.

    py build_car.py <output file>

The body is an implicit surface F(s, y, h) = 0: s = metres behind the front bumper, y = sideways, h = height.
Windows, lamps, grille and panel gaps are cut out of its mesh along outlines. Length, width, wheelbase, track and
tyre sizes are the car's published figures; every other line was drawn by eye and is not factory data. No badges.
The file holds meshes for Unity: x right, y up, z forward, centre of gravity above the origin."""
import struct
import sys

import numpy as np
from scipy.interpolate import CubicSpline, PchipInterpolator
from scipy.ndimage import gaussian_filter1d

LENGTH, FRONT_AXLE, WHEELBASE, FRONT_Z = 4.751, 0.855, 2.84, 1.29
ORIGIN = FRONT_AXLE + FRONT_Z                       # s of the centre of gravity
AXLES = ((FRONT_AXLE, 0.326, 0.368, 0.245), (FRONT_AXLE + WHEELBASE, 0.335, 0.374, 0.272))   # s, radius, arch, tyre width


def curve(points, soft=0.03):
    x, y = np.array(points, float).T
    dense = np.arange(x[0] - 0.5, x[-1] + 0.5, 0.005)
    v = PchipInterpolator(x, y)(np.clip(dense, x[0], x[-1]))
    f = CubicSpline(dense, gaussian_filter1d(v, soft / 0.005))
    return lambda q: f(np.clip(q, dense[0], dense[-1]))


def smax(a, b, k):
    t = np.clip(0.5 + 0.5 * (a - b) / k, 0, 1)
    return b + (a - b) * t + k * t * (1 - t)


def smin(a, b, k):
    return -smax(-a, -b, k)


def step(x):
    t = np.clip(x, 0, 1)
    return t * t * (3 - 2 * t)


def inside(poly, u, v, soft=0.0):
    """Signed distance to a closed outline, negative inside; soft = corner radius."""
    p = np.array(poly, float)
    if soft:
        centre = p.mean(axis=0)
        p = centre + (p - centre) * (1 - soft / np.abs(p - centre).max(axis=0))
    d, odd = np.full(u.shape, 1e9), np.zeros(u.shape, bool)
    for (ax, ay), (bx, by) in zip(p, np.roll(p, -1, axis=0)):
        ex, ey = bx - ax, by - ay
        t = np.clip(((u - ax) * ex + (v - ay) * ey) / (ex * ex + ey * ey), 0, 1)
        d = np.minimum(d, np.hypot(u - ax - t * ex, v - ay - t * ey))
        cross = (ay > v) != (by > v)
        odd ^= cross & (u < ex * (v - ay) / (ey if ey else 1e-9) + ax)
    return np.where(odd, -d, d) - soft


def along(line, u, v):
    d = np.full(u.shape, 1e9)
    for (ax, ay), (bx, by) in zip(line[:-1], line[1:]):
        ex, ey = bx - ax, by - ay
        t = np.clip(((u - ax) * ex + (v - ay) * ey) / (ex * ex + ey * ey), 0, 1)
        d = np.minimum(d, np.hypot(u - ax - t * ex, v - ay - t * ey))
    return d


# --- lines of the car -------------------------------------------------------------------------------------------
DECK = curve([(0, .70), (.10, .755), (.30, .835), (.60, .895), (1.0, .950), (1.45, 1.005), (2.2, 1.0), (3.2, 1.01), (3.9, 1.03), (4.3, 1.025), (4.62, 1.005), (4.75, .985)], .05)
ROOF = curve([(.9, .70), (1.30, .935), (1.46, 1.02), (1.75, 1.165), (2.02, 1.29), (2.25, 1.362), (2.55, 1.397), (2.8, 1.399), (3.1, 1.372), (3.45, 1.295), (3.8, 1.175), (4.12, 1.055), (4.35, .97), (4.7, .80)], .06)
PLAN = curve([(0, .84), (.25, .895), (.60, .925), (.86, .935), (1.25, .915), (1.7, .902), (2.5, .902), (3.0, .912), (3.45, .934), (3.75, .9385), (4.1, .925), (4.45, .89), (4.75, .85)], .08)
SECTION = curve([(.10, -.075), (.20, -.045), (.30, -.028), (.42, -.018), (.55, -.006), (.66, 0), (.735, -.001), (.775, -.012), (.85, -.030), (.93, -.052), (1.05, -.10), (1.2, -.18)], .016)
NOSE = curve([(.10, .05), (.20, .010), (.32, .0), (.48, .012), (.62, .035), (.72, .075), (.80, .15), (.95, .32)], .025)
TAIL = curve([(.12, .16), (.25, .07), (.38, .015), (.52, .0), (.62, .012), (.68, .040), (.80, .058), (.92, .056), (.985, .030), (1.02, .035), (1.1, .1)], .012)

GRILLE = [(-.33, .69), (.33, .69), (.415, .60), (.44, .525), (.385, .465), (-.385, .465), (-.44, .525), (-.415, .60)]
LOW = [(-.40, .355), (.40, .355), (.46, .225), (-.46, .225)]
SIDE_INTAKE = [(.53, .43), (.80, .47), (.845, .42), (.80, .26), (.56, .235), (.50, .30)]
HEADLIGHT = [(.485, .665), (.56, .625), (.72, .628), (.86, .665), (.905, .72), (.90, .765), (.80, .772), (.65, .745), (.53, .705)]
TAILLIGHT = [(.46, .815), (.58, .850), (.80, .862), (.95, .858), (.95, .765), (.86, .735), (.66, .735), (.49, .765)]
DIFFUSER = [(-.72, .345), (.72, .345), (.80, .10), (-.80, .10)]


def nose(y, h):
    return NOSE(h) + .34 * np.abs(y / .93) ** 3.4 + .05 * (y / .93) ** 2


def tail(y, h):
    return LENGTH - TAIL(h) - .20 * np.abs(y / .93) ** 3.6 - .04 * (y / .93) ** 2


def cabin(s, y, h):
    t = np.maximum(h - .93, -.2)
    wide = .775 - .27 * t - .62 * t * np.abs(t) - .13 * np.maximum(s - 2.85, 0) ** 2 / 1.2 - .10 * np.maximum(1.9 - s, 0) ** 2
    side = (y - wide) * .87
    back = step((s - 2.2) / .9)
    at = s - (1 - back) * .26 * (y / .7) ** 2 + back * .20 * (y / .7) ** 2
    slope = (ROOF(at + .01) - ROOF(at - .01)) / .02
    over = (h - ROOF(at) + .035 * (y / .6) ** 2) / np.sqrt(1 + slope ** 2)
    return side, over


def shell(s, y, h, carved=True):
    y = np.abs(y)
    dome = .012 * np.exp(-((y - .36) / .07) ** 2) * step((s - .25) / .3) * step((1.5 - s) / .3)
    flare = sum(.012 * np.exp(-((np.hypot(s - a, h - .33) - arch - .02) / .055) ** 2) for a, _, arch, _ in AXLES)
    crease = -.007 * np.exp(-((h - (.33 + .055 * (s - 1.3))) / .035) ** 2) * step((s - 1.25) / .3) * step((3.25 - s) / .3)
    side = y - PLAN(s) - SECTION(h) - flare - crease
    top = (h - DECK(s) + .050 * (y / .9) ** 2 + .05 * np.maximum(y / .9, 0) ** 6 - dome) * .97
    ahead, behind = nose(y, h) - s, s - tail(y, h)
    if carved:
        front, rear = s < 1, s > 4
        depth = .055 * np.maximum.reduce([step(-inside(p, y, h) / .012) for p in (GRILLE, LOW, SIDE_INTAKE)]) if np.any(front) else 0
        ahead = ahead + np.where(front, depth, 0)
        behind = behind + np.where(rear, .045 * step(-inside(DIFFUSER, y, h) / .015), 0)
    lower = smax(side, top, .055)
    lower = smax(lower, smax(ahead * .93, behind * .95, .02), .035)
    floor = .135 + .10 * step((s - 4.1) / .6) - .01 * step((.3 - s) / .2) - h
    lower = smax(lower, floor, .018)
    a, b = cabin(s, y, h)
    return smin(lower, smax(smax(a, b, .055), .88 - h, .02), .022)


def body(s, y, h):
    f = shell(s, y, h)
    for a, _, arch, _ in AXLES:
        hole = np.maximum(np.hypot(s - a, h - .335) - arch, .56 - np.abs(y))
        f = np.maximum(f, -hole)
    return f


def mirror(s, y, h):
    y = np.abs(y)
    q = np.sqrt(((s - 1.86 - .10 * (y - .98)) / .105) ** 2 + ((y - 1.0) / .115) ** 2 + ((h - 1.035) / .072) ** 2)
    pod = np.maximum((q - 1) * .07, s - 1.90)
    arm = np.maximum(np.hypot((s - 1.86) / 1.8, h - .985 + .15 * (.95 - y)) - .014, np.maximum(y - 1.0, .80 - y))
    return smin(pod, arm, .02)


# --- meshing ----------------------------------------------------------------------------------------------------
def gradient(f, p, e=8e-4):
    g = np.empty_like(p)
    for k in range(3):
        d = np.zeros(3)
        d[k] = e
        g[:, k] = (f(*(p + d).T) - f(*(p - d).T)) / (2 * e)
    return g


def surface(f, low, high, cell):
    """Surface nets, then every vertex is moved onto the exact surface. Triangles face outwards."""
    axes = [np.arange(a, b + cell, cell) for a, b in zip(low, high)]
    grid = f(*np.meshgrid(*axes, indexing="ij"))
    neg = grid < 0
    n = np.array(grid.shape)
    total, hits = np.zeros((*(n - 1), 3)), np.zeros(n - 1)
    corner = lambda c: tuple(slice(c[k], n[k] - 1 + c[k]) for k in range(3))
    for k in range(3):
        for i in (0, 1):
            for j in (0, 1):
                a = [0, 0, 0]
                a[(k + 1) % 3], a[(k + 2) % 3] = i, j
                b = list(a)
                b[k] = 1
                va, vb = grid[corner(a)], grid[corner(b)]
                cut = (va < 0) != (vb < 0)
                t = np.where(cut, va / np.where(cut, va - vb, 1), 0)
                hits += cut
                for m in range(3):
                    total[..., m] += np.where(cut, t if m == k else a[m], 0)
    used = hits > 0
    number = np.full(used.shape, -1)
    number[used] = np.arange(used.sum())
    cells = np.argwhere(used)
    p = np.array(low) + cell * (cells + total[used] / hits[used][:, None])
    quads = []
    for k in range(3):
        u, v = (k + 1) % 3, (k + 2) % 3
        lo, hi = [slice(1, m - 1) for m in n], [slice(1, m - 1) for m in n]
        lo[k], hi[k] = slice(0, n[k] - 1), slice(1, n[k])
        cut = neg[tuple(lo)] != neg[tuple(hi)]
        at = np.argwhere(cut)
        at[:, u] += 1
        at[:, v] += 1
        def cell_at(du, dv):
            c = at.copy()
            c[:, u] += du
            c[:, v] += dv
            return number[tuple(c.T)]
        q = np.c_[cell_at(-1, -1), cell_at(0, -1), cell_at(0, 0), cell_at(-1, 0)]
        out = neg[tuple(at.T)]
        quads.append(np.where(out[:, None], q, q[:, ::-1]))
    q = np.concatenate(quads)
    home = p.copy()
    for _ in range(4):
        g = gradient(f, p)
        p = p - np.clip(f(*p.T), -cell / 2, cell / 2)[:, None] * g / np.maximum((g * g).sum(axis=1), .2)[:, None]
    p = home + np.clip(p - home, -cell, cell)
    return p, np.r_[q[:, [0, 1, 2]], q[:, [0, 2, 3]]]


def split(mesh, value):
    """Cut a mesh where value = 0. Returns (value < 0, value >= 0)."""
    p, normal, tri = mesh
    if len(tri) == 0:
        return mesh, mesh
    v = np.where(np.abs(value) < 1e-7, 1e-7, value)
    low = v[tri] < 0
    count = low.sum(axis=1)
    points, normals, sides = [p], [normal], {True: [tri[count == 3]], False: [tri[count == 0]]}
    base = len(p)
    for one, side in ((1, True), (2, False)):
        t = tri[count == one]
        if not len(t):
            continue
        alone = np.argmax(low[count == one] == side, axis=1)
        r = np.arange(len(t))
        a, b, c = t[r, alone], t[r, (alone + 1) % 3], t[r, (alone + 2) % 3]
        ab, ac = v[a] / (v[a] - v[b]), v[a] / (v[a] - v[c])
        for w, e in ((ab, b), (ac, c)):
            points.append(p[a] + w[:, None] * (p[e] - p[a]))
            normals.append(normal[a] + w[:, None] * (normal[e] - normal[a]))
        i, j = base + r, base + len(t) + r
        base += 2 * len(t)
        sides[side].append(np.c_[a, i, j])
        sides[not side] += [np.c_[i, b, c], np.c_[i, c, j]]
    p, normal = np.concatenate(points), np.concatenate(normals)
    normal /= np.maximum(np.linalg.norm(normal, axis=1), 1e-9)[:, None]

    def pack(t):
        t = np.concatenate(t)
        ids, back = np.unique(t, return_inverse=True)
        return p[ids], normal[ids], back.reshape(-1, 3)
    return pack(sides[True]), pack(sides[False])


def refine(mesh, near):
    """Cut the triangles at the marked points into four, for outlines finer than the mesh."""
    p, n, tri = mesh
    pick = near(*p.T)[tri].any(axis=1)
    t, base = tri[pick], len(p)
    mids = [(p[t[:, a]] + p[t[:, b]]) / 2 for a, b in ((0, 1), (1, 2), (2, 0))]
    turns = [n[t[:, a]] + n[t[:, b]] for a, b in ((0, 1), (1, 2), (2, 0))]
    turns = [v / np.maximum(np.linalg.norm(v, axis=1), 1e-9)[:, None] for v in turns]
    i, j, k = (base + m * len(t) + np.arange(len(t)) for m in range(3))
    a, b, c = t.T
    small = np.concatenate([np.c_[a, i, k], np.c_[i, b, j], np.c_[k, j, c], np.c_[i, j, k]])
    return np.concatenate([p, *mids]), np.concatenate([n, *turns]), np.concatenate([tri[~pick], small])


def with_normals(f, p, tri):
    g = gradient(f, p)
    return p, g / np.maximum(np.linalg.norm(g, axis=1), 1e-9)[:, None], tri


# --- parts ------------------------------------------------------------------------------------------------------
parts = {}


def add(name, mesh):
    parts.setdefault(name, []).append(mesh)


def body_parts(cell=.018):
    mesh = with_normals(body, *surface(body, (-.05, -1.0, .06), (4.82, 1.0, 1.46), cell))

    lamps = lambda s, y, h: np.minimum(np.where(s < .9, inside(HEADLIGHT, np.abs(y), h), 1), np.where(s > 4, inside(TAILLIGHT, np.abs(y), h), 1)) < .015
    mesh = refine(refine(mesh, lamps), lamps)

    def cut(name, value):
        nonlocal mesh
        piece, mesh = split(mesh, value(*mesh[0].T, mesh[1]))
        add(name, piece)

    for a, _, arch, _ in AXLES:
        cut("Black", lambda s, y, h, n: np.maximum(np.hypot(s - a, h - .335) - arch - .004, .55 - np.abs(y)))
    cut("Black", lambda s, y, h, n: h - .150 - .10 * step((s - 4.1) / .6) + .01 * step((.3 - s) / .2))
    # Glass: where the side or the roof line of the cabin forms the surface, minus a margin that is left as pillar
    def edge(s, y, h):
        a, b = cabin(s, np.abs(y), h)
        return a - b
    WINDOW = [(1.60, 1.012), (2.02, 1.225), (2.30, 1.318), (2.62, 1.350), (2.95, 1.338), (3.25, 1.285), (3.52, 1.19), (3.66, 1.095), (3.62, 1.045), (2.6, 1.020)]
    frame = lambda s, y, h: np.maximum(inside(WINDOW, s, h, .02), .028 - edge(s, y, h))
    cut("Glass", lambda s, y, h, n: np.maximum(frame(s, y, h) + .014, .006 - np.abs(s - 3.02 - .35 * (h - 1.0))))
    cut("Gloss", lambda s, y, h, n: frame(s, y, h))
    front = lambda s, y, h: np.maximum.reduce([edge(s, y, h) + .030, s - 2.17 - .20 * y ** 2, 1.012 - h + .02 * y ** 2])
    cut("Glass", lambda s, y, h, n: front(s, y, h) + .012)
    cut("Gloss", lambda s, y, h, n: front(s, y, h))
    rear = lambda s, y, h: np.maximum.reduce([edge(s, y, h) + .036, 3.38 + .10 * y ** 2 - s, 1.072 - h])
    cut("Glass", lambda s, y, h, n: rear(s, y, h) + .012)
    cut("Gloss", lambda s, y, h, n: rear(s, y, h))
    at_front, at_rear = lambda s: s - .9, lambda s: 4.05 - s
    # Lamps
    lamp = lambda s, y, h: np.maximum(inside(HEADLIGHT, np.abs(y), h, .008), at_front(s))
    brow = lambda s, y, h: np.maximum(lamp(s, y, h) + .012, along([(.53, .690), (.66, .728), (.80, .752), (.885, .748)], np.abs(y), h) - .0065)
    cut("DayLight", lambda s, y, h, n: brow(s, y, h))
    for u, v in ((.625, .680), (.735, .692)):
        cut("Lens", lambda s, y, h, n: np.maximum(np.hypot(np.abs(y) - u, h - v) - .027, at_front(s)))
        cut("Chrome", lambda s, y, h, n: np.maximum(np.hypot(np.abs(y) - u, h - v) - .032, at_front(s)))
    cut("LampGlass", lambda s, y, h, n: lamp(s, y, h) + .003)
    cut("Gap", lambda s, y, h, n: lamp(s, y, h))
    back = lambda s, y, h: np.maximum(inside(TAILLIGHT, np.abs(y), h, .012), at_rear(s))
    cut("BrakeLight", lambda s, y, h, n: np.maximum(back(s, y, h) + .010,
        along([(.95, .800), (.86, .768), (.66, .764), (.525, .787), (.50, .806), (.59, .826), (.80, .838), (.95, .836)], np.abs(y), h) - .0075))
    cut("TailGlass", lambda s, y, h, n: back(s, y, h) + .003)
    cut("Gap", lambda s, y, h, n: back(s, y, h))
    # Openings
    for poly in (GRILLE, LOW, SIDE_INTAKE):
        cut("Black", lambda s, y, h, n: np.maximum(inside(poly, np.abs(y) if poly is SIDE_INTAKE else y, h) - .001, at_front(s)))
    cut("Chrome", lambda s, y, h, n: np.maximum(inside(GRILLE, y, h) - .012, at_front(s)))
    cut("Gloss", lambda s, y, h, n: np.maximum(inside(DIFFUSER, y, h) - .004, at_rear(s)))
    cut("Black", lambda s, y, h, n: np.maximum(h - .175, at_front(s)))
    # Panel gaps, 5 mm
    side = lambda y: .70 - np.abs(y)
    DOOR = [(1.47, .90), (1.50, 1.03), (3.03, 1.03), (3.10, .93), (3.05, .70), (2.86, .42), (2.78, .285), (1.52, .285), (1.45, .50)]
    lines = [
        lambda s, y, h, n: np.maximum.reduce([np.abs(inside(DOOR, s, h, .03)), side(y), h - 1.018]),
        lambda s, y, h, n: np.maximum(np.abs(inside([(.24, -.56), (.24, .56), (.44, .74), (1.42, .775), (1.42, -.775), (.44, -.74)], s, y, .04)), .72 - h),
        lambda s, y, h, n: np.maximum(np.abs(inside([(4.09, -.63), (4.09, .63), (4.9, .56), (4.9, -.56)], s, y, .03)), .87 - h),
        lambda s, y, h, n: np.maximum(np.abs(inside([(-.54, .87), (.54, .87), (.455, .66), (-.455, .66)], y, h, .02)), np.maximum(at_rear(s), h - .872)),
        lambda s, y, h, n: np.maximum(np.abs(np.hypot(s - 3.93, h - .83) - .075), .5 - y),
        lambda s, y, h, n: np.maximum(along([(.44, .66), (.60, .665), (.72, .70)], s, h), side(y)),
        lambda s, y, h, n: np.maximum(along([(3.98, .60), (4.20, .655), (4.62, .70)], s, h), side(y))]
    for line in lines:
        cut("Gap", lambda s, y, h, n: line(s, y, h, n) - .0026)
    add("Paint", mesh)


def mirrors():
    for sign in (1, -1):
        low, high = (1.70, .74, .92), (2.02, 1.16, 1.14)
        f = mirror
        p, tri = surface(f, low, high, .008)
        if sign < 0:
            p, tri = p * (1, -1, 1), tri[:, ::-1]
        m = with_normals(f, p, tri)
        glass, m = split(m, 1.8985 - m[0][:, 0])
        add("Mirror", glass)
        black, m = split(m, m[0][:, 2] - 1.005)
        add("Gloss", black)
        add("Paint", m)


def lathe(profile, turns=72, crease=35):
    """Turn (radius, along axle) points round the axle; axle = y direction. Sharp profile corners stay sharp."""
    r = np.array(profile, float)
    d = np.diff(r, axis=0)
    n = np.c_[d[:, 1], -d[:, 0]] / np.maximum(np.linalg.norm(d, axis=1), 1e-9)[:, None]
    rows, rn, pairs = [], [], []
    for k in range(len(d)):
        def blend(o):
            if 0 <= o < len(d) and n[k] @ n[o] > np.cos(np.radians(crease)):
                m = n[k] + n[o]
                return m / np.linalg.norm(m)
            return n[k]
        rows += [r[k], r[k + 1]]
        rn += [blend(k - 1), blend(k + 1)]
        pairs.append((2 * k, 2 * k + 1))
    rows, rn = np.array(rows), np.array(rn)
    a = np.linspace(0, 2 * np.pi, turns + 1)
    c, s = np.cos(a), np.sin(a)
    p = np.stack([rows[:, 0, None] * c, np.repeat(rows[:, 1, None], turns + 1, 1), rows[:, 0, None] * s], -1).reshape(-1, 3)
    q = np.stack([rn[:, 0, None] * c, np.repeat(rn[:, 1, None], turns + 1, 1), rn[:, 0, None] * s], -1).reshape(-1, 3)
    tri, w = [], turns + 1
    for i, j in pairs:
        k = np.arange(turns)
        tri += [np.c_[i * w + k, i * w + k + 1, j * w + k], np.c_[i * w + k + 1, j * w + k + 1, j * w + k]]
    return outward(p, q, np.concatenate(tri))


def outward(p, n, tri):
    a, b, c = (p[tri[:, k]] for k in range(3))
    wrong = (np.cross(b - a, c - a) * n[tri].sum(axis=1)).sum(axis=1) < 0
    tri = tri.copy()
    tri[wrong] = tri[wrong][:, ::-1]
    return p, n, tri


def move(mesh, matrix, shift=(0, 0, 0)):
    m = np.array(matrix, float)
    return outward(mesh[0] @ m.T + np.array(shift), mesh[1] @ m.T, mesh[2])


def loft(rings, caps=True):
    """Flat-shaded solid through rings of points."""
    rings = np.array(rings, float)
    k, m = rings.shape[:2]
    tri = [(i * m + j, i * m + (j + 1) % m, (i + 1) * m + j) for i in range(k - 1) for j in range(m)]
    tri += [(i * m + (j + 1) % m, (i + 1) * m + (j + 1) % m, (i + 1) * m + j) for i in range(k - 1) for j in range(m)]
    if caps:
        tri += [(b, j, j + 1) for b in (0,) for j in range(1, m - 1)] + [((k - 1) * m, (k - 1) * m + j, (k - 1) * m + j + 1) for j in range(1, m - 1)]
    p = rings.reshape(-1, 3)[np.array(tri)]
    n = np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0])
    n /= np.maximum(np.linalg.norm(n, axis=1), 1e-12)[:, None]
    n *= np.sign(((p.mean(axis=1) - rings.reshape(-1, 3).mean(axis=0)) * n).sum(axis=1) + 1e-12)[:, None]
    return outward(p.reshape(-1, 3), np.repeat(n, 3, axis=0), np.arange(len(p) * 3).reshape(-1, 3))


def details():
    # Upright bars of the grille, following the uncarved front
    for y in np.linspace(-.385, .385, 15):
        hs = np.linspace(.46, .70, 25)
        hs = hs[inside(GRILLE, np.full(25, y), hs) < .003]
        s = nose(np.full(len(hs), y), hs) + .010
        add("Chrome", loft([[(a, y - .006, h), (a - .004, y, h), (a, y + .006, h), (a + .035, y + .004, h), (a + .035, y - .004, h)] for a, h in zip(s, hs)]))
    for h, half in ((.325, .41), (.290, .43), (.255, .445)):
        ys = np.linspace(-half, half, 15)
        add("Black", loft([[(a, y, h - .005), (a, y, h + .005), (a + .04, y, h + .005), (a + .04, y, h - .005)] for a, y in zip(nose(ys, np.full(15, h)) + .02, ys)]))
    # Boot lip, exhaust tips, number plates
    ys = np.linspace(-.60, .60, 31)
    top = DECK(np.full(31, 4.63)) - .05 * (ys / .9) ** 2
    rise = .020 * np.sqrt(np.clip(1 - (ys / .605) ** 4, 0, 1))
    edge = tail(ys, np.full(31, .985)) - .012
    add("Paint", loft([[(e - .13, y, t - .012), (e - .03, y, t + .004 + r), (e + .008, y, t + .008 + r), (e + .006, y, t - .004 + r), (e - .01, y, t - .03)] for e, y, t, r in zip(edge, ys, top, rise)]))
    for y in (-.655, -.535, .535, .655):
        pipe = lathe([(.038, .0), (.038, .10), (.041, .104), (.045, .10), (.046, .0)], 32)
        add("Chrome", move(pipe, [[0, 1, 0], [1.25, 0, 0], [0, 0, .95]], (4.612, y, .292)))
        add("Black", move(lathe([(.0001, .02), (.0385, .02)], 32), [[0, 1, 0], [1.25, 0, 0], [0, 0, .95]], (4.612, y, .292)))
    for s, h, name, d in ((float(nose(0, .41)) - .012, .41, "Plate", .02), (float(tail(0, .50)) + .010, .50, "Plate", -.02)):
        add("Black", loft([[(s + d * k, sy * .266, h + sh * .061) for sy, sh in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for k in (.2, 1)]))
        add(name, loft([[(s + d * k, sy * .26, h + sh * .055) for sy, sh in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for k in (0, .3)]))
    # Door handles
    for sign in (1, -1):
        rings = []
        for t in np.linspace(-1, 1, 13):
            s, r = 2.80 + .115 * t, .013 * np.sqrt(max(1 - t ** 6, .02))
            y = float(PLAN(s) + SECTION(.845)) + .016 * (1 - t ** 6)
            rings.append([(s, sign * (y + .8 * r * np.cos(a)), .845 + r * np.sin(a)) for a in np.linspace(0, 2 * np.pi, 9)[:-1]])
        add("Paint", loft(rings))


def wheel(which, radius, width):
    """Axle along y, outer side at +y."""
    w, rim = width / 2, .2475 if which == "Front" else .2600      # 19 and 20 inch
    side = radius - rim
    tread = [(radius - .012, -w + .012), (radius - .003, -w + .032)]
    for g in (-.055, -.018, .018, .055):
        tread += [(radius, g - .006), (radius - .007, g - .004), (radius - .007, g + .004), (radius, g + .006)]
    tread += [(radius - .003, w - .032), (radius - .012, w - .012)]
    bulge = [(rim + side * t, w - .012 + .012 * np.sin(np.pi * t)) for t in np.linspace(.85, 0, 8)]
    name = f"Wheel{which}/"
    add(name + "Rubber", lathe([(a, -b) for a, b in bulge[::-1]] + tread + bulge + [(rim - .006, w - .022)], 96, 50))
    lip = w - .010
    add(name + "Rim", lathe([(rim - .004, lip - .012), (rim + .004, lip), (rim - .006, lip + .001), (rim - .014, lip - .008), (rim - .020, lip - .05), (rim - .026, -w + .03), (rim, -w + .012)], 96, 40))
    outer = rim - .012
    for k in range(5):                                            # five double spokes
        for twin in (-1, 1):
            rings = []
            for t in np.linspace(0, 1, 9):
                r = .045 + (outer - .045) * t
                a = 2 * np.pi * k / 5 + twin * (.20 + .02 * t) * (1 if t > .05 else 1)
                half = .017 - .006 * t + .010 * max(0, t - .85) / .15
                face = lip - .028 + .020 * t - .02 * (1 - t) ** 2 * 0
                c, s = np.cos(a), np.sin(a)
                rings.append([(r * c - u * s, face + v, r * s + u * c) for u, v in ((-half, -.012), (-half * .75, 0), (half * .75, 0), (half, -.012), (half * .6, -.045), (-half * .6, -.045))])
            add(name + "Rim", loft(rings))
    add(name + "Rim", lathe([(.0001, lip - .022), (.030, lip - .022), (.034, lip - .026), (.070, lip - .030), (.078, lip - .038), (.080, lip - .09)], 48, 30))
    for k in range(5):
        a = 2 * np.pi * (k + .5) / 5
        bolt = lathe([(.0001, .010), (.009, .010), (.011, .0)], 12)
        add(name + "Black", move(bolt, np.eye(3), (.054 * np.cos(a), lip - .030, .054 * np.sin(a))))
    disc = .195 if which == "Front" else .180
    at = w - .125
    add(name + "Disc", lathe([(.085, at - .034), (disc, at - .034), (disc, at), (.085, at), (.080, at + .02), (.0001, at + .02)], 72, 30))
    arc = np.linspace(-.52, .52, 11) + (np.pi if which == "Front" else 0)
    rings = []
    for a in arc:
        end = 1 - .25 * abs((a - arc.mean()) / .52) ** 6
        rings.append([(r * np.cos(a), y, r * np.sin(a)) for r, y in ((.120, at + .008), (.125, at + .008 + .030 * end), (disc + .010, at + .008 + .030 * end), (disc + .022, at + .018), (disc + .022, at - .06), (.120, at - .06))])
    add(f"Caliper{which}/Caliper", loft(rings))


def to_unity(name, p, n):
    """Car: s, y, h -> right, up, forward. Wheels: x forward, y outwards, z up."""
    if "/" in name:
        return p[:, [1, 2, 0]], n[:, [1, 2, 0]]
    return np.c_[p[:, 1], p[:, 2], ORIGIN - p[:, 0]], np.c_[n[:, 1], n[:, 2], -n[:, 0]]


def write(path):
    groups = {}
    for name, meshes in parts.items():
        group, _, material = name.rpartition("/")
        ps, ns, ts, base = [], [], [], 0
        for p, n, t in meshes:
            if len(t) == 0:
                continue
            ps.append(p); ns.append(n); ts.append(t + base)
            base += len(p)
        p, n = to_unity(name, np.concatenate(ps), np.concatenate(ns))
        t = np.concatenate(ts)
        a, b, c = (p[t[:, k]] for k in range(3))
        facing = (np.cross(b - a, c - a) * n[t].sum(axis=1)).sum(axis=1)
        t = np.where((facing < 0)[:, None], t[:, ::-1], t)        # clockwise seen from outside in Unity's left-handed axes
        groups.setdefault(group or "Body", []).append((material, p, n, t))
    text = lambda f, v: f.write(struct.pack("<i", len(v)) + v.encode("ascii"))
    with open(path, "wb") as f:
        f.write(struct.pack("<i", len(groups)))
        for group, subs in groups.items():
            text(f, group)
            f.write(struct.pack("<i", len(subs)))
            for material, p, n, t in subs:
                text(f, material)
                f.write(struct.pack("<ii", len(p), t.size))
                f.write(p.astype("<f4").tobytes() + n.astype("<f4").tobytes() + t.astype("<i4").tobytes())
            print(f"{group}: " + ", ".join(f"{m} {len(t)}" for m, _, _, t in subs))
    p = np.concatenate([p for m, p, n, t in groups["Body"] if m != "Mirror"])
    print("size of the body with mirrors (m):", np.round(np.ptp(p, axis=0), 3))


if __name__ == "__main__":
    body_parts()
    mirrors()
    details()
    wheel("Front", AXLES[0][1], AXLES[0][3])
    wheel("Rear", AXLES[1][1], AXLES[1][3])
    write(sys.argv[1])
