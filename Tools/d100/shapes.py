"""Shapes for the modelled buildings: faces with normals, metres as texture coordinates, a colour and a material. Local frames: t to the right as seen
from the street, out towards the street, y up. World: x east, y north, z up (as in Blender)."""
import math

import numpy as np

MATERIALS = ["plaster", "stone", "pvc", "paint", "zinc", "glass", "tile", "wood", "concrete", "curtain", "sign", "goods", "chrome", "floor", "lamp", "asphalt", "paving", "carpaint", "carglass", "lampglass", "rubber"]


def rgb(h):
    """RRGGBB as linear colour, a little greyer than the note, which was taken from bright pictures."""
    c = np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])
    c = c * 0.86 + 0.14 * c.mean()
    return np.where(c < 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


class Shapes:
    def __init__(self):
        self.parts = {m: [] for m in MATERIALS}
        self.count = {m: 0 for m in MATERIALS}

    def add(self, mat, at, normal, uv, colour, tri):
        at = np.asarray(at, float).reshape(-1, 3)
        n = len(at)
        normal = np.broadcast_to(np.asarray(normal, float), (n, 3))
        colour = np.broadcast_to(np.asarray(colour, float), (n, 3))
        self.parts[mat].append((at, normal, np.asarray(uv, float).reshape(-1, 2), colour, np.asarray(tri, int).reshape(-1, 3) + self.count[mat]))
        self.count[mat] += n

    def mesh(self, mat):
        p = self.parts[mat]
        return tuple(np.concatenate([q[k] for q in p]) for k in range(5)) if p else None

    def quad(self, mat, a, b, c, d, colour, uv=None, div=0.0, normal=None):
        """a b c d anticlockwise seen from outside; div: longest edge of a piece (for the light kept at the corners)."""
        a, b, c, d = (np.asarray(p, float) for p in (a, b, c, d))
        w, h = max(np.linalg.norm(b - a), np.linalg.norm(c - d)), max(np.linalg.norm(d - a), np.linalg.norm(c - b))
        if w < 1e-5 or h < 1e-5:
            return
        n = np.cross(b - a, d - a) if normal is None else np.asarray(normal, float)
        if normal is None and np.linalg.norm(n) < 1e-12:
            n = np.cross(c - b, a - b)
        n = n / max(np.linalg.norm(n), 1e-12)
        nu, nv = (max(1, math.ceil(w / div)), max(1, math.ceil(h / div))) if div else (1, 1)
        s, t = np.meshgrid(np.linspace(0, 1, nu + 1), np.linspace(0, 1, nv + 1))
        s, t = s.ravel()[:, None], t.ravel()[:, None]
        at = (a * (1 - s) + b * s) * (1 - t) + (d * (1 - s) + c * s) * t
        if uv is None:
            e = (b - a) / w if np.linalg.norm(b - a) > 1e-9 else (c - d) / w
            up = np.cross(n, e)
            coords = np.stack([at @ e, at @ up], 1)
        else:
            q = np.asarray(uv, float)
            coords = (q[0] * (1 - s) + q[1] * s) * (1 - t) + (q[3] * (1 - s) + q[2] * s) * t
        k = np.arange((nu + 1) * (nv + 1)).reshape(nv + 1, nu + 1)
        i, j, l, m = k[:-1, :-1].ravel(), k[:-1, 1:].ravel(), k[1:, 1:].ravel(), k[1:, :-1].ravel()
        self.add(mat, at, n, coords, colour, np.concatenate([np.stack([i, j, l], 1), np.stack([i, l, m], 1)]))

    def fan(self, mat, points, colour, normal):
        p = np.asarray(points, float)
        n = np.asarray(normal, float) / np.linalg.norm(normal)
        p = p[np.concatenate([[True], np.linalg.norm(np.diff(p, axis=0), axis=1) > 1e-6])]
        e = np.cross([0, 0, 1], n) if abs(n[2]) < 0.9 else np.array([1.0, 0, 0])
        e = e / np.linalg.norm(e)
        up = np.cross(n, e)
        tri = np.array([[0, k, k + 1] for k in range(1, len(p) - 1)])
        if np.cross(p[1] - p[0], p[2] - p[0]) @ n < 0:
            tri = tri[:, ::-1]
        self.add(mat, p, n, np.stack([p @ e, p @ up], 1), colour, tri)

    def tube(self, mat, points, r, colour, n=8, r2=None):
        """Pipe or cable through points."""
        p = np.asarray(points, float)
        way = np.gradient(p, axis=0)
        way /= np.linalg.norm(way, axis=1)[:, None] + 1e-12
        ref = np.array([0, 0, 1.0]) if abs(way[:, 2]).max() < 0.95 else np.array([0.31, 0.95, 0.05])
        s = np.cross(way, ref)
        s /= np.linalg.norm(s, axis=1)[:, None] + 1e-12
        u = np.cross(s, way)
        a = np.linspace(0, 2 * np.pi, n + 1)
        nor = s[:, None] * np.cos(a)[None, :, None] + u[:, None] * np.sin(a)[None, :, None]
        rr = np.linspace(r, r if r2 is None else r2, len(p))[:, None, None]
        run = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])
        uv = np.stack(np.broadcast_arrays(a[None] * r, run[:, None]), -1)
        k = np.arange(len(p) * (n + 1)).reshape(len(p), n + 1)
        i, j, l, m = k[:-1, :-1].ravel(), k[:-1, 1:].ravel(), k[1:, 1:].ravel(), k[1:, :-1].ravel()
        self.add(mat, (p[:, None] + nor * rr).reshape(-1, 3), nor.reshape(-1, 3), uv.reshape(-1, 2), colour, np.concatenate([np.stack([i, l, j], 1), np.stack([i, m, l], 1)]))

    def turned(self, mat, foot, line, colour, n=16, axis=(0, 0, 1)):
        """Surface of revolution; line: (radius, height)."""
        z = np.asarray(axis, float) / np.linalg.norm(axis)
        x = np.cross(z, [0.3, 0.9, 0.1])
        x /= np.linalg.norm(x)
        y = np.cross(z, x)
        a = np.linspace(0, 2 * np.pi, n + 1)
        ring = np.cos(a)[:, None] * x + np.sin(a)[:, None] * y
        for (r0, h0), (r1, h1) in zip(line, line[1:]):
            d = np.array([h1 - h0, r0 - r1])
            d /= np.linalg.norm(d) + 1e-12
            nor = ring * d[0] + z * d[1]
            at = np.concatenate([np.asarray(foot) + ring * r0 + z * h0, np.asarray(foot) + ring * r1 + z * h1])
            i = np.arange(n)
            self.add(mat, at, np.concatenate([nor, nor]), np.concatenate([np.stack([a * r0, a * 0 + h0], 1), np.stack([a * r0, a * 0 + h1], 1)]), colour,
                     np.concatenate([np.stack([i, i + 1, i + n + 2], 1), np.stack([i, i + n + 2, i + n + 1], 1)]))


class Side:
    """One side of a building: foot of the wall at t = 0, y = 0."""

    def __init__(self, shapes, start, end, y):
        self.s = shapes
        a, b = np.asarray(start, float), np.asarray(end, float)
        self.length = float(np.linalg.norm(b - a))
        r = (b - a) / self.length
        self.o, self.r, self.n = np.array([a[0], a[1], y]), np.array([r[0], r[1], 0]), np.array([r[1], -r[0], 0])
        self.holes = []

    def p(self, t, out, y):
        return self.o + self.r * t + self.n * out + np.array([0, 0, y])

    def box(self, mat, t0, t1, out0, out1, y0, y1, colour, edge=0.0, div=0.0, faces="fblrtu"):
        """f front, b back, l left, r right, t top, u underside; edge: width of the rounded edge."""
        if t1 <= t0 or out1 <= out0 or y1 <= y0:
            return
        e = min(edge, 0.45 * (t1 - t0), 0.45 * (out1 - out0), 0.45 * (y1 - y0))
        P, r, n, z = self.p, self.r, self.n, np.array([0, 0, 1.0])
        lo, hi = np.array([t0, out0, y0]), np.array([t1, out1, y1])
        axes = {"f": (1, 1), "b": (1, 0), "l": (0, 0), "r": (0, 1), "t": (2, 1), "u": (2, 0)}
        world = (r, n, z)

        def corner(ax, top, i, j, inner):
            q = [0.0, 0.0, 0.0]
            others = [k for k in range(3) if k != ax]
            q[ax] = hi[ax] if top else lo[ax]
            for k, v in zip(others, (i, j)):
                q[k] = hi[k] - inner if v else lo[k] + inner
            return P(*q)
        for f in faces:
            ax, top = axes[f]
            normal = world[ax] * (1 if top else -1)
            c = [corner(ax, top, i, j, e) for i, j in ((0, 0), (1, 0), (1, 1), (0, 1))]
            if np.cross(c[1] - c[0], c[3] - c[0]) @ normal < 0:
                c = [c[1], c[0], c[3], c[2]]
            self.s.quad(mat, *c, colour, div=div)
        if e <= 0:
            return
        have = set(faces)
        for f, g in (("f", "l"), ("f", "r"), ("f", "t"), ("f", "u"), ("b", "l"), ("b", "r"), ("b", "t"), ("b", "u"), ("t", "l"), ("t", "r"), ("u", "l"), ("u", "r")):
            if f not in have or g not in have:
                continue
            (a, i), (b, j) = axes[f], axes[g]
            k = 3 - a - b
            pts, nor = [], []
            for end in (0, 1):
                for first in (True, False):
                    q = [0.0, 0.0, 0.0]
                    q[k] = hi[k] - e if end else lo[k] + e
                    q[a] = (hi[a] if i else lo[a]) - (0 if first else (e if i else -e))
                    q[b] = (hi[b] if j else lo[b]) - ((e if j else -e) if first else 0)
                    pts.append(P(*q))
                    nor.append(world[a] * (1 if i else -1) if first else world[b] * (1 if j else -1))
            tri = np.array([[0, 1, 3], [0, 3, 2]])
            if np.cross(pts[1] - pts[0], pts[3] - pts[0]) @ (nor[0] + nor[1]) < 0:
                tri = tri[:, ::-1]
            self.s.add(mat, pts, nor, np.zeros((4, 2)), colour, tri)

    def sweep(self, mat, outline, y0, y1, thick, colour, div=0.4, cap=True):
        """Wall of a thickness along points (t, out), its outer face on the points; smooth where the outline bends little."""
        q = np.asarray(outline, float)
        d = np.diff(q, axis=0)
        d /= np.linalg.norm(d, axis=1)[:, None]
        nn = np.stack([d[:, 1], -d[:, 0]], 1) * -1                     # outside: to the street for a line from left to right
        at = [nn[0]] + [(a + b) / np.linalg.norm(a + b) for a, b in zip(nn, nn[1:])] + [nn[-1]]
        inner = q - np.array([m * thick / max(0.5, m @ nn[min(k, len(nn) - 1)]) for k, m in enumerate(at)])
        for k in range(len(q) - 1):
            soft = [at[j] if 0 < j < len(q) - 1 and nn[j - 1] @ nn[j] > 0.8 else nn[k] for j in (k, k + 1)]
            for line, sign in ((q, 1), (inner, -1)):
                a, b = line[k], line[k + 1]
                v = [self.p(*a, y0), self.p(*b, y0), self.p(*b, y1), self.p(*a, y1)]
                nor = [self.r * m[0] * sign + self.n * m[1] * sign for m in (soft[0], soft[1], soft[1], soft[0])]
                tri = np.array([[0, 1, 2], [0, 2, 3]])
                run = np.linalg.norm(b - a)
                self.s.add(mat, v, nor, [(k, y0), (k + run, y0), (k + run, y1), (k, y1)], colour, tri if sign > 0 else tri[:, ::-1])
            if cap:
                self.s.quad(mat, self.p(*q[k], y1), self.p(*q[k + 1], y1), self.p(*inner[k + 1], y1), self.p(*inner[k], y1), colour)
                self.s.quad(mat, self.p(*inner[k], y0), self.p(*inner[k + 1], y0), self.p(*q[k + 1], y0), self.p(*q[k], y0), colour)

    def slab(self, mat, outline, y0, y1, colour, under=None):
        """Floor of a balcony: outline (t, out) from left to right, closed by the wall."""
        self.sweep(mat, outline, y0, y1, 0.05, colour, cap=False)
        full = list(outline)
        self.s.fan(mat, [self.p(t, o, y1) for t, o in full], colour, (0, 0, 1))
        self.s.fan(mat, [self.p(t, o, y0) for t, o in full], colour if under is None else under, (0, 0, -1))

    def wall(self, mat, y0, y1, colour, div=0.45, t0=0.0, t1=None, reveal=None):
        """Wall with the holes noted so far between two heights, their reveals included. Lines beside the holes keep the shade in the corners."""
        t1 = self.length if t1 is None else t1
        holes = [h for h in self.holes if h[2] < y1 - 1e-6 and h[3] > y0 + 1e-6 and h[0] < t1 and h[1] > t0]
        def lines(lo, hi, marks):
            g = {round(lo, 4), round(hi, 4)}
            for m in marks:
                for e in (-0.14, 0, 0.14):
                    if lo < m + e < hi:
                        g.add(round(m + e, 4))
            g = sorted(g)
            keep = {round(m, 4) for m in marks} | {round(lo, 4), round(hi, 4)}
            out = [g[0]]
            for v in g[1:]:
                if v - out[-1] < 0.05 and v not in keep:
                    continue
                k = max(1, math.ceil((v - out[-1]) / div))
                out += list(np.linspace(out[-1], v, k + 1)[1:])
            return np.array(out)
        ts, ys = lines(t0, t1, [m for h in holes for m in h[:2]]), lines(y0, y1, [m for h in holes for m in h[2:4]] + [y0 + 0.001])
        T, Y = np.meshgrid(ts, ys)
        at = self.o + T.ravel()[:, None] * self.r + Y.ravel()[:, None] * np.array([0, 0, 1.0])
        k = np.arange(T.size).reshape(T.shape)
        ct, cy = np.meshgrid((ts[1:] + ts[:-1]) / 2, (ys[1:] + ys[:-1]) / 2)
        solid = np.ones(ct.shape, bool)
        for h in holes:
            solid &= ~((ct > h[0]) & (ct < h[1]) & (cy > h[2]) & (cy < h[3]))
        i, j, l, m = (q[solid] for q in (k[:-1, :-1], k[:-1, 1:], k[1:, 1:], k[1:, :-1]))
        self.s.add(mat, at, self.n, np.stack([T.ravel(), Y.ravel()], 1), colour, np.concatenate([np.stack([i, j, l], 1), np.stack([i, l, m], 1)]))
        for a, b, c, d, deep in holes:
            c, d, col = max(c, y0), min(d, y1), colour if reveal is None else reveal
            P = self.p
            for q in ((P(a, 0, c), P(a, -deep, c), P(a, -deep, d), P(a, 0, d)), (P(b, -deep, c), P(b, 0, c), P(b, 0, d), P(b, -deep, d)),
                      (P(a, -deep, d), P(b, -deep, d), P(b, 0, d), P(a, 0, d)), (P(a, 0, c), P(b, 0, c), P(b, -deep, c), P(a, -deep, c))):
                self.s.quad(mat, *q, col, div=0.5)


ROOFS = [1]                                       # 2: larger pieces of tile, for houses seen from the main road only


def roof_slope(s, mat, e0, e1, r0, r1, colour, random, old, thick=0.02, coarse=False):
    """Clay tiles on a slope between the eave e0..e1 and the ridge r0..r1 (left to right seen from below the eave)."""
    e0, e1, r0, r1 = (np.asarray(p, float) for p in (e0, e1, r0, r1))
    u = (e1 - e0) / np.linalg.norm(e1 - e0)
    n = np.cross(u, r0 - e0)
    n /= np.linalg.norm(n)
    v = np.cross(n, u)
    L, H, a, b = np.linalg.norm(e1 - e0), (r0 - e0) @ v, (r0 - e0) @ u, (r1 - e0) @ u
    wide, high = (0.48, 0.72) if coarse else (0.24, 0.36)
    if ROOFS[0] == 2:
        wide, high = (0.72, 1.08) if coarse else (0.48, 0.72)
    nx, ny = max(1, round(L / wide)), max(1, round(H / high))
    wide, high = L / nx, H / ny
    f = np.array([0, 0.28, 0.56, 0.84, 1.0])
    wave = np.array([0.0, 0.040, 0.040, 0.0, 0.0])
    K = len(f)
    slope = np.gradient(wave, f * wide)
    P, N, U, C, T = [], [], [], [], []
    count = 0
    base = np.asarray(colour)
    patch = random.normal(size=(ny // 5 + 2, nx // 5 + 2))
    for j in range(ny):
        for i in range(nx):
            x = (i + f) * wide
            lo, hi = j * high, (j + 1) * high
            top = np.minimum(np.where(x < a, x / max(a, 1e-6) * H, np.where(x > b, (L - x) / max(L - b, 1e-6) * H, H)), hi)
            if top.max() <= lo + 1e-4:
                continue
            top = np.maximum(top, lo)
            lift = 0.028 + 0.006 * random.normal() * old
            tone = 1 + 0.10 * random.normal() * (0.6 + old) + 0.10 * patch[j // 5, i // 5] * (0.4 + old)
            c = np.clip(base * tone * (1 + 0.05 * random.normal(size=3)), 0.01, 1)
            if old and random.random() < 0.10:
                c = c * 0.45 + 0.10
            rows = [(np.full(K, lo), wave - 0.012), (np.full(K, lo), wave + lift), (top, wave + lift * (1 - (top - lo) / high) + 0.004)]
            for row, (y, z) in enumerate(rows):
                P.append(e0 + x[:, None] * u + y[:, None] * v + (z + thick)[:, None] * n)
                N.append(np.broadcast_to((-v if row == 0 else n)[None] - (slope[:, None] * u if row else 0), (K, 3)))
                U.append(np.stack([x, y], 1))
                C.append(np.broadcast_to(c * (0.6 if row == 0 else 1), (K, 3)))
            for row in (0, 1):
                k = count + K * row + np.arange(K - 1)
                T.append(np.concatenate([np.stack([k, k + 1, k + K + 1], 1), np.stack([k, k + K + 1, k + K], 1)]))
            count += 3 * K
    if P:
        N = np.concatenate(N)
        s.add(mat, np.concatenate(P), N / np.linalg.norm(N, axis=1)[:, None], np.concatenate(U), np.concatenate(C), np.concatenate(T))
