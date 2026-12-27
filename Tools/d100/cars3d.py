"""Parked cars of no particular make: a body drawn through cross sections, with wheel arches, windows, lamps, plates without numbers."""
import math

import numpy as np

from shapes import Side, rgb

# length, wheel positions, stations along the car: (x, height of the bonnet / belt line, height of the roof line, half width low, half width at the roof)
KINDS = {
    "sedan": dict(L=4.45, W=0.86, wheels=(0.86, 3.48), r=0.31, belt=[(0, .62), (.12, .70), (.9, .84), (1.35, .92), (3.6, .98), (4.25, 1.00), (4.45, .90)],
                  roof=[(1.18, .90), (1.95, 1.36), (2.35, 1.43), (2.9, 1.42), (3.25, 1.35), (3.95, 1.02)], pillars=(2.06, 2.80, 3.34), ends=(1.18, 3.95)),
    "hatch": dict(L=4.0, W=0.86, wheels=(0.80, 3.28), r=0.31, belt=[(0, .64), (.12, .74), (.8, .90), (1.15, .97), (3.4, 1.03), (3.85, 1.03), (4.0, .92)],
                  roof=[(1.02, .95), (1.75, 1.40), (2.2, 1.48), (3.1, 1.46), (3.55, 1.38), (3.92, 1.05)], pillars=(1.95, 2.72, 3.36), ends=(1.02, 3.92)),
    "wagon": dict(L=4.25, W=0.81, wheels=(0.80, 3.25), r=0.29, belt=[(0, .60), (.08, .72), (.95, .84), (1.3, .90), (3.9, .93), (4.15, .93), (4.25, .85)],
                  roof=[(1.2, .88), (1.75, 1.33), (2.1, 1.38), (3.6, 1.38), (3.9, 1.33), (4.17, .95)], pillars=(1.95, 2.72, 3.36), ends=(1.2, 4.17), square=1),
    "van": dict(L=4.4, W=0.90, wheels=(0.84, 3.55), r=0.32, belt=[(0, .70), (.1, .84), (.7, 1.02), (1.05, 1.10), (4.1, 1.14), (4.32, 1.14), (4.4, 1.0)],
                roof=[(.92, 1.08), (1.55, 1.66), (1.95, 1.80), (3.9, 1.80), (4.2, 1.74), (4.36, 1.16)], pillars=(1.85, 2.75, 3.6), ends=(.92, 4.36), square=1)}


STEPS = [67]                                      # sections along the body; fewer for cars that stand all over the town


def curve(points, x):
    p = np.array(points)
    t = np.interp(x, p[:, 0], p[:, 1])
    k = 0.06                                                           # rounded where the lines meet
    return (np.interp(x - k, p[:, 0], p[:, 1]) + 2 * t + np.interp(x + k, p[:, 0], p[:, 1])) / 4


def car(s, foot, ahead, kind, colour, random, up=(0, 0, 1)):
    c = KINDS[kind]
    L, W, r = c["L"], c["W"], c["r"]
    a = np.array([ahead[0], ahead[1], 0.0]); a /= np.linalg.norm(a)
    left, z = np.array([-a[1], a[0], 0]), np.array([0, 0, 1.0])
    base = np.asarray(foot, float) + a * L / 2
    P = lambda x, y, h: base - a * np.asarray(x)[..., None] + left * np.asarray(y)[..., None] + z * np.asarray(h)[..., None]  # noqa: E731
    paint, dark, black = rgb(colour), rgb("1C1E21"), rgb("111214")
    xs = np.unique(np.round(np.concatenate([np.linspace(0, L, STEPS[0]), [w + e * (r + 0.055) for w in c["wheels"] for e in (-1, 1)], c["ends"], [p + e for p in c["pillars"] for e in (-.035, .035)]]), 4))
    belt = curve(c["belt"], xs)
    plan = W * (1 - 0.16 * np.clip(1 - xs / 0.45, 0, 1) ** 2 - 0.11 * np.clip(1 - (L - xs) / 0.40, 0, 1) ** 2)       # seen from above
    low = np.full(len(xs), 0.20) + 0.05 * np.clip(1 - xs / 0.5, 0, 1) + 0.08 * np.clip(1 - (L - xs) / 0.5, 0, 1)
    arch = low.copy()
    for w in c["wheels"]:
        d = (r + 0.055) ** 2 - (xs - w) ** 2
        arch = np.maximum(arch, np.where(d >= 0, r - 0.01 + np.sqrt(np.maximum(d, 0)), 0))
    def grid(at, tint, mat="carpaint", flip=False):
        """Smooth surface through points [i][j][3]."""
        n, m = at.shape[:2]
        du, dv = np.gradient(at, axis=0), np.gradient(at, axis=1)
        nor = np.cross(du, dv)
        nor /= np.linalg.norm(nor, axis=2)[..., None] + 1e-9
        nor = -nor if flip else nor
        k = np.arange(n * m).reshape(n, m)
        i, j, l, q = k[:-1, :-1].ravel(), k[1:, :-1].ravel(), k[1:, 1:].ravel(), k[:-1, 1:].ravel()
        tri = np.concatenate([np.stack([i, j, l], 1), np.stack([i, l, q], 1)])
        p = at.reshape(-1, 3)
        area = np.linalg.norm(np.cross(p[tri[:, 1]] - p[tri[:, 0]], p[tri[:, 2]] - p[tri[:, 0]]), axis=1)
        tri = tri[area > 1e-7]
        s.add(mat, p, nor.reshape(-1, 3), np.zeros((n * m, 2)), tint if np.ndim(tint) == 1 else tint.reshape(-1, 3), tri[:, ::-1] if flip else tri)
    for sgn in (1, -1):                                                 # flank with a crease below the belt line
        f = np.array([0, .10, .28, .50, .68, .74, .86, .95, 1.0])
        out = np.array([.955, .985, 1.0, 1.0, .995, .985, .975, .955, .915])
        h = arch[:, None] + (belt - 0.0 - arch)[:, None] * f[None]
        g = np.clip((h - low[:, None]) / (belt - low)[:, None], 0, 1)
        y = plan[:, None] * np.interp(g, f, out)
        tint = np.where((h < 0.30)[..., None], dark if kind != "sedan" else paint * 0.85, paint)
        grid(P(np.broadcast_to(xs[:, None], h.shape), sgn * y, h), tint, flip=sgn < 0)
        for w in c["wheels"]:                                           # lip and inner arch
            b = np.linspace(0, np.pi, 19)
            yy = np.interp(w, xs, plan)
            ring = lambda rr, o: P(w - rr * np.cos(b), np.full(19, sgn * o), r - 0.01 + rr * np.sin(b))  # noqa: E731
            grid(np.stack([ring(r + 0.056, yy * 0.985), ring(r + 0.052, yy - 0.22)], 1), black, "paint", flip=sgn < 0)
            grid(np.stack([ring(r + 0.056, yy * 0.985), ring(r + 0.075, yy * 1.004), ring(r + 0.085, yy * 0.99)], 1), paint * 0.9, flip=sgn > 0)
            # tyre and rim
            hub = P(np.array(w), np.array(sgn * (yy - 0.20)), np.array(r - 0.01))
            ax = left * sgn
            s.turned("rubber", hub, [(r - 0.10, 0.0), (r - 0.02, 0.0), (r, 0.03), (r, 0.155), (r - 0.02, 0.185), (r - 0.095, 0.19)], rgb("17181A"), 26, ax)
            rim = ZINC * (0.55 if random.random() < 0.4 else 1.0)
            s.turned("chrome", hub, [(r - 0.095, 0.19), (r - 0.115, 0.165), (r - 0.13, 0.10)], rim, 26, ax)
            s.turned("paint", hub, [(r - 0.10, 0.09), (0.01, 0.09)], black, 20, ax)
            for q in range(5 if random.random() < 0.7 else 7):
                t = q * 2 * math.pi / 5
                d = -a * math.cos(t) + z * math.sin(t)
                e = np.cross(d, ax)
                p0, p1 = hub + ax * 0.155 + d * 0.03, hub + ax * 0.165 + d * (r - 0.11)
                s.quad("chrome", p0 - e * 0.042, p1 - e * 0.026, p1 + e * 0.026, p0 + e * 0.042, rim, normal=ax)
                s.quad("chrome", p0 + e * 0.042, p1 + e * 0.026, p1 - e * 0.026, p0 - e * 0.042, rim, normal=ax)
            s.turned("chrome", hub, [(0.06, 0.15), (0.05, 0.17), (0.005, 0.172)], rim, 14, ax)
    # bonnet and boot: crowned surface between the belt lines
    y = np.linspace(-1, 1, 15)
    crown = 0.055 * (1 - y ** 2) + 0.003 * np.cos(y * 3 * np.pi) * (np.abs(y) < 0.7)
    for lo, hi in ((0, c["ends"][0] + 0.04), (c["ends"][1] - 0.04, L)):
        k = (xs >= lo - 1e-6) & (xs <= hi + 1e-6)
        x = xs[k]
        grid(P(np.broadcast_to(x[:, None], (len(x), 15)), plan[k][:, None] * 0.915 * y[None], belt[k][:, None] + crown[None]), paint, flip=True)
    # nose and tail
    for end, sg in ((0.0, 1), (L, -1)):
        e = 0 if end == 0 else -1
        h = np.linspace(low[e], belt[e], 9)
        bulge = 0.07 * np.sin(np.linspace(0.3, np.pi - 0.2, 9)) + 0.02 * (h < 0.45)
        yy = plan[e] * y[None] * np.interp(np.linspace(0, 1, 9), [0, .3, .8, 1], [.955, 1, .97, .915])[:, None]
        x = end - sg * bulge[:, None] * (1 - 0.75 * y[None] ** 4)
        tint = np.where((np.broadcast_to(h[:, None], x.shape) < 0.33)[..., None], dark, paint)
        grid(P(x, yy, np.broadcast_to(h[:, None], x.shape) + crown[None] * np.linspace(0, 1, 9)[:, None] ** 3), tint, flip=sg > 0)
        face = lambda y0, y1, h0, h1, o: [P(np.array(end - sg * o), np.array(v), np.array(w)) for v, w in ((sg * y0, h0), (sg * y1, h0), (sg * y1, h1), (sg * y0, h1))]  # noqa: E731
        def plate(mat, y0, y1, h0, h1, o, col):
            p = face(y0, y1, h0, h1, o)
            n = a * sg
            s.quad(mat, *(p if np.cross(p[1] - p[0], p[3] - p[0]) @ n > 0 else p[::-1]), col, normal=n)
        plate("paint", -0.275, 0.275, 0.385 if end == 0 else 0.605, 0.525 if end == 0 else 0.745, 0.095, black)
        plate("sign", -0.26, 0.26, 0.40 if end == 0 else 0.62, 0.51 if end == 0 else 0.73, 0.098, rgb("E4E4E0"))
        plate("sign", -0.26, -0.225, 0.40 if end == 0 else 0.62, 0.51 if end == 0 else 0.73, 0.101, rgb("2A4AA0"))
        if end == 0:
            plate("paint", -0.42, 0.42, 0.53, 0.63, 0.094, black)
            plate("chrome", -0.42, 0.42, 0.575, 0.585, 0.099, ZINC)
            plate("paint", -0.55, 0.55, 0.25, 0.36, 0.093, black)
        top = belt[e]
        for sd in (-1, 1):                                              # lamps wrap round the corner
            x = np.array([end - sg * 0.092, end - sg * 0.066, end + sg * 0.03, end + sg * (0.30 if end == 0 else 0.20)])
            yl = np.array([0.52, 0.72, plan[e] * 1.0 + 0.012, np.interp(end + sg * 0.25, xs, plan) + 0.010]) * sd
            h0, h1 = (top - 0.17, top - 0.025) if end == 0 else (top - 0.26, top - 0.04)
            at = np.stack([P(x, yl, np.full(4, h0)), P(x, yl * 0.985, np.full(4, h1))], 1)
            grid(at, rgb("6A747A") if end == 0 else rgb("8E1210"), "lampglass", flip=(sd > 0) != (sg > 0))
    # cabin
    e0, e1 = c["ends"]
    k = (xs >= e0 - 1e-6) & (xs <= e1 + 1e-6)
    x = xs[k]
    roof = np.maximum(curve(c["roof"], x), belt[k] + 0.01)
    roof[[0, -1]] = belt[k][[0, -1]] + 0.01                             # closed at the foot of both windows
    f = np.linspace(0, 1, 6)
    square = c.get("square", 0)
    tuck = (0.13 if square else 0.20) * (roof - belt[k]) / 0.45
    glassy = lambda q: (q > e0 + 0.02) & (q < e1 - 0.02)  # noqa: E731
    side_y = lambda g: plan[k] * 0.915 - tuck * g ** 1.25 - 0.004  # noqa: E731
    H = lambda g: belt[k] + (roof - belt[k]) * g  # noqa: E731
    rail = 0.86
    for sgn in (1, -1):
        rows = np.array([0, .04, .3, .6, rail, 0.94, 1.0])
        at = np.stack([P(x, sgn * (side_y(g) - (0.05 if g == 1 else 0.012 if g > 0.9 else 0)), H(g)) for g in rows], 1)
        first, last = c["roof"][1][0], c["roof"][-2][0]
        open_ = np.zeros(len(x) - 1, bool)
        mid = (x[1:] + x[:-1]) / 2
        open_ |= (mid > e0 + 0.30) & (mid < e1 - 0.22)
        for q in c["pillars"]:
            open_ &= abs(mid - q) > 0.036
        blind = kind == "van" and random.random() < 0.6
        if blind:
            open_ &= mid < c["pillars"][0]
        for i in range(len(x) - 1):
            grid(at[i:i + 2, 4:], paint, flip=sgn < 0)
            grid(at[i:i + 2, :2], black if open_[i] else paint, flip=sgn < 0)
            grid(at[i:i + 2, 1:5], np.array([0.25, 0.3, 0.3]) if open_[i] else (black if any(abs(mid[i] - q) < 0.04 for q in c["pillars"]) and not blind else paint), "carglass" if open_[i] else "carpaint", flip=sgn < 0)
        m = P(np.array(e0 + 0.42), np.array(sgn * (W * 0.93)), np.array(np.interp(e0 + 0.42, xs, belt) + 0.09))       # mirror
        s.turned("carpaint", m - left * sgn * 0.02, [(0.01, -0.01), (0.065, 0.02), (0.075, 0.10), (0.05, 0.17), (0.005, 0.185)], paint, 10, left * sgn)
        for q in (c["pillars"][0] + 0.55, c["pillars"][1] + 0.52):      # door handles
            if q < e1 - 0.3:
                hh = np.interp(q, xs, belt) - 0.13
                s.tube("carpaint", [P(np.array(q - 0.09), np.array(sgn * (W * 0.985 + 0.012)), np.array(hh)), P(np.array(q + 0.09), np.array(sgn * (W * 0.985 + 0.012)), np.array(hh))], 0.013, paint * 0.9, 6)
        for q in c["pillars"][:2]:                                      # gaps between the doors
            hs = np.linspace(0.32, np.interp(q, xs, belt) - 0.01, 8)
            g = np.clip((hs - 0.2) / (np.interp(q, xs, belt) - 0.2), 0, 1)
            yy = W * np.interp(g, [0, .1, .28, .5, .68, .74, .86, .95, 1.0], [.955, .985, 1.0, 1.0, .995, .985, .975, .955, .915]) + 0.0015
            at2 = np.stack([P(np.full(8, q - 0.004), sgn * yy, hs), P(np.full(8, q + 0.004), sgn * yy, hs)], 0)
            grid(at2, black, "paint", flip=sgn < 0)
    top_y = side_y(1.0) - 0.05
    v = np.linspace(-1, 1, 11)
    sheet = P(np.broadcast_to(x[:, None], (len(x), 11)), top_y[:, None] * v[None], roof[:, None] + 0.035 * (1 - v[None] ** 2))
    front, back = c["roof"][1][0] + 0.02, c["roof"][-2][0] - 0.02
    for lo, hi, mat, col in ((e0, front, "carglass", np.array([0.25, 0.3, 0.3])), (front, back, "carpaint", paint), (back, e1, "carglass" if not (kind == "van" and blind) else "carpaint", np.array([0.2, 0.24, 0.24]) if not (kind == "van" and blind) else paint)):
        q = (x >= lo - 0.05) & (x <= hi + 0.05)
        if q.sum() > 1:
            grid(sheet[q], col, mat, flip=True)
    # inside: seats, dashboard, floor
    for sx in (e0 + 0.95, e0 + 1.80):
        for sy in (-0.36, 0.36):
            o = P(np.array(sx), np.array(sy), np.array(0.45))
            sd = Side(s, (o - left * 0.24)[:2], (o + left * 0.24)[:2], foot[2])
            sd.box("curtain", 0, 0.48, -0.10, 0.04, 0.45, 1.05, dark, 0.03)
            sd.box("curtain", 0.12, 0.36, -0.08, 0.02, 1.08, 1.24, dark, 0.03)
    o = P(np.array(e0 + 0.42), np.array(0.0), np.array(0))
    Side(s, (o - left * 0.68)[:2], (o + left * 0.68)[:2], foot[2]).box("curtain", 0, 1.36, -0.2, 0.15, 0.55, 0.90, black, 0.03)
    q = [P(np.array(u), np.array(v), np.array(0.24)) for u, v in ((0.3, -W * .9), (L - 0.3, -W * .9), (L - 0.3, W * .9), (0.3, W * .9))]
    s.quad("paint", *q, black)
    s.quad("paint", *q[::-1], black)


ZINC = rgb("B4B8BB")
COLOURS = ["D2D4D4", "D2D4D4", "CACCCB", "B9BCBE", "8A8E92", "8A8E92", "3A3D42", "1C1D20", "1C1D20", "7A1A1C", "23365A", "C9C3B4", "4A5A50"]
