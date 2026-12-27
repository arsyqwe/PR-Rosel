"""Bodies of the parked cars (cars3d.py) for TownBuilder.cs: py parked.py <Assets/D100/Data>
parked.bytes: for each kind the parts paint, glass, black, bright, red: corners (ahead, up, right) in metres from the middle of the car, triangles."""
import pathlib
import struct
import sys

import cars3d
import numpy as np
from shapes import Shapes

KINDS = (("hatch", 3), ("sedan", 3), ("van", 3), ("wagon", 3))
PART = {"glass": ("carglass",), "black": ("paint", "rubber"), "bright": ("chrome", "sign")}


def parts(kind, seed):
    s = Shapes()
    cars3d.STEPS[0] = 26
    cars3d.car(s, (0, 0, 0), (1, 0), kind, "FFFFFF", np.random.default_rng(seed))
    out = {k: [] for k in ("paint", "glass", "black", "bright", "red")}
    for mat in ("carpaint", "lampglass", *sum(PART.values(), ())):
        q = s.mesh(mat)
        if q is None:
            continue
        at, _, _, tint, tri = q
        tone = tint[tri].mean(1)
        _, quad = np.unique(tri.min(1), return_inverse=True)              # both halves of a face get the same part
        tone = (np.stack([np.bincount(quad, tone[:, c]) for c in range(3)], 1) / np.bincount(quad)[:, None])[quad]
        if mat == "carpaint":                                            # sills and bumpers are dark
            dark = tone.mean(1) < 0.45
            out["black"].append((at, tri[dark])); out["paint"].append((at, tri[~dark]))
        elif mat == "lampglass":
            red = tone[:, 0] > 3 * tone[:, 1]
            out["red"].append((at, tri[red])); out["bright"].append((at, tri[~red]))
        else:
            out[next(k for k, v in PART.items() if mat in v)].append((at, tri))
    for k, pieces in out.items():
        P, T, n = [], [], 0
        for at, tri in pieces:
            used, new = np.unique(tri, return_inverse=True)
            P.append(at[used]); T.append(new.reshape(-1, 3) + n); n += len(used)
        at, tri = np.concatenate(P), np.concatenate(T)
        yield np.stack([at[:, 0], at[:, 2], -at[:, 1]], 1).astype("<f4"), tri[:, ::-1].astype("<i4")


with open(pathlib.Path(sys.argv[1]) / "parked.bytes", "wb") as f:
    f.write(struct.pack("<i", len(KINDS)))
    for kind, seed in KINDS:
        total = 0
        for at, tri in parts(kind, seed):
            f.write(struct.pack("<2i", len(at), tri.size) + at.tobytes() + tri.tobytes())
            total += len(tri)
        print(kind, total, "triangles")
