"""Which streets of Yeniçağa can be driven. The map draws every street; the town is only a backdrop here, so most of them are closed by barriers.
Open: the way through the gate of the municipality, the street behind the mosque (Reşat Caddesi), the street before the mosque and the way to the lake.
The map also has a road along the lake. Somebody who knows the place says that it is not there: only short branches at the end of the way to the lake stay.

py streets.py <sideroads.bytes>   changes the file; a second run changes nothing"""
import struct, sys
import numpy as np

TOWN = (-6750.0, -1500.0, -4700.0, -400.0)       # x, z from; x, z until; HillRoad.Town
RESAT, GATE_IN, GATE_OUT, LAKE = ((-6047, -1098), (-5713, -896)), ((-5943, -886), (-5899, -993)), ((-5899, -993), (-5943, -886)), ((-5965, -818), (-5943, -886))
TO_MOSQUE, INWARD, MOSQUE = ((-5899, -993), (-5811, -965)), ((-5899, -993), (-5832, -1155)), ((-5820, -934), (-5777, -1057))
SHORE, NOT_THERE = ((-6304, -862), (-4906, -532)), (((-6311, -742), (-6315, -1023)), ((-7003, -759), (-6311, -742)))
BRANCH = 75.0                                    # m of road left on either side at the lake, estimated


def read(path):
    b = open(path, "rb").read()
    n, at, roads = struct.unpack_from("<i", b)[0], 4, []
    for _ in range(n):
        tarmac, flags, m = struct.unpack_from("<iii", b, at)
        roads.append([tarmac, flags, np.frombuffer(b, "<f4", 3 * m, at + 12).reshape(m, 3)])
        at += 12 + 12 * m
    return roads, b[at:]


def write(path, roads, rest):
    with open(path, "wb") as f:
        f.write(struct.pack("<i", len(roads)))
        for tarmac, flags, p in roads:
            f.write(struct.pack("<iii", tarmac, flags, len(p)) + p.astype("<f4").tobytes())
        f.write(rest)


def find(roads, ends, turn=True):
    """The road between two places; its points start at the first of them. turn: it may be stored the other way round."""
    best = None
    for k, (_, _, p) in enumerate(roads):
        for q in (p, p[::-1])[:2 if turn else 1]:
            off = max(np.hypot(*(q[0, :2] - ends[0])), np.hypot(*(q[-1, :2] - ends[1])))
            if best is None or off < best[0]:
                best = off, k, q
    if best[0] > 25:
        raise SystemExit(f"no road between {ends}: nearest {best[0]:.0f} m off")
    return best[1], best[2]


def closest(p, q):
    return int(np.argmin(np.hypot(*(p[:, :2] - q).T)))


def close(roads):
    """Bit 1 of the flags: one way, bit 2: closed."""
    roads = [list(r) for r in roads]
    resat = find(roads, RESAT)[1]
    keep, rest = [find(roads, e, e not in (GATE_IN, GATE_OUT))[0] for e in (RESAT, GATE_IN, GATE_OUT, LAKE, TO_MOSQUE)], []
    for ends in (INWARD, MOSQUE):                 # open up to Reşat Caddesi, closed beyond it
        k, p = find(roads, ends)
        cut = min(range(len(p)), key=lambda i: np.min(np.hypot(*(resat[:, :2] - p[i, :2]).T)))
        roads[k][2] = p[:cut + 1]
        rest.append([roads[k][0], roads[k][1], p[cut:]])
        keep.append(k)
    k, p = find(roads, SHORE)
    cut, step = closest(p, np.array(LAKE[0])), np.median(np.hypot(*np.diff(p[:, :2], axis=0).T))
    roads[k][2] = p[max(0, cut - int(BRANCH / step)):cut + int(BRANCH / step)]
    keep.append(k)
    for ends, other in zip(NOT_THERE, rest):      # their places are taken, so that no other road changes its number
        roads[find(roads, ends)[0]] = other
    x0, z0, x1, z1 = TOWN
    for k, (_, flags, p) in enumerate(roads):
        inside = ((p[:, 0] > x0) & (p[:, 0] < x1) & (p[:, 1] > z0) & (p[:, 1] < z1)).any()
        roads[k][1] = flags | 2 if inside and k not in keep else flags
    return roads


if __name__ == "__main__":
    roads, rest = read(sys.argv[1])
    if any(f & 2 for _, f, _ in roads):
        raise SystemExit("already closed")
    roads = close(roads)
    write(sys.argv[1], roads, rest)
    print(f"{sum(f & 2 > 0 for _, f, _ in roads)} of {len(roads)} roads closed")
