"""Turn open map data into the files the D-100 scene is built from.

    py build_d100.py <raw folder> <output folder>          (add --download to fetch raw files that are missing)

Road line and buildings: (c) OpenStreetMap contributors, ODbL. Height: NASA SRTM, tiles from AWS Terrain Tiles.
Satellite picture: Sentinel-2 cloudless 2016 by EOX, contains modified Copernicus Sentinel data, CC BY 4.0.

Measured: road line, distance between the carriageways, general height. Estimated: crossfall and banking,
where trees stand (dark green in the satellite picture), building heights without a tag."""
import gzip
import json
import math
import struct
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image

LAT0, LON0 = 40.78, 32.10                       # world origin; x = east, z = north (m)
KX, KZ = 111320 * math.cos(math.radians(LAT0)), 111050
NEAR = (-3700.0, -1500.0, 3100.0, 1900.0)       # x0, z0, x1, z1 of the detailed terrain
FAR = (-13000.0, -9000.0, 13000.0, 9000.0)
EAST, WEST = (17174115, 77513332), (181651573, 133614408)   # OSM ways of the two carriageways
X_FROM, X_TO, DS = -3550.0, 2950.0, 5.0
HEIGHT_SMOOTH = 200.0                           # m; SRTM is off by a few metres, a road is not that bumpy


def lonlat(box):
    return box[0] / KX + LON0, box[1] / KZ + LAT0, box[2] / KX + LON0, box[3] / KZ + LAT0


def download(raw):
    def get(url, name, data=None):
        if (raw / name).exists():
            return
        # curl: it checks certificates against the system's list, which Python on Windows can miss parts of
        command = ["curl", "-sSf", "--retry", "4", "--retry-all-errors", "-m", "120", "-A", "road-model-script/1.0", "-o", str(raw / name), url]
        subprocess.run(command + (["--data-urlencode", data] if data else []), check=True)
        print(name, (raw / name).stat().st_size)
    w, s, e, n = lonlat(NEAR)
    ids = ",".join(map(str, EAST + WEST))
    q = f'[out:json][timeout:80];(way(id:{ids});way["building"]({s},{w},{n},{e}););out body geom;'
    get("https://overpass-api.de/api/interpreter", "osm.json", "data=" + q)
    for tile in ("N40E031", "N40E032"):
        get(f"https://s3.amazonaws.com/elevation-tiles-prod/skadi/N40/{tile}.hgt.gz", tile + ".hgt.gz")
    for name, box, size in (("near", NEAR, (4096, 2048)), ("far", FAR, (2048, 1418))):
        get("https://tiles.maps.eox.at/wms?service=WMS&version=1.1.1&request=GetMap&layers=s2cloudless&styles=&srs=EPSG:4326"
            f"&bbox={','.join(f'{v:.6f}' for v in lonlat(box))}&width={size[0]}&height={size[1]}&format=image/jpeg", name + ".jpg")


class Height:
    def __init__(self, raw):
        t = [np.frombuffer(gzip.open(raw / f"N40E0{e}.hgt.gz").read(), ">i2").reshape(3601, 3601).astype(float) for e in (31, 32)]
        self.t = np.hstack([t[0], t[1][:, 1:]])   # one picture, 31 to 33 degrees east

    def __call__(self, x, z):
        r = (41 - (LAT0 + np.asarray(z) / KZ)) * 3600
        c = (LON0 + np.asarray(x) / KX - 31) * 3600
        i, j = r.astype(int), c.astype(int)
        a, b = r - i, c - j
        t = self.t
        return (1 - a) * ((1 - b) * t[i, j] + b * t[i, j + 1]) + a * ((1 - b) * t[i + 1, j] + b * t[i + 1, j + 1])


def gauss(a, sigma):
    """Smooth along the first axis; the ends are mirrored through their last point so slopes survive."""
    n = int(4 * sigma) + 1
    k = np.exp(-0.5 * (np.arange(-n, n + 1) / sigma) ** 2)
    a = np.asarray(a, float)
    padded = np.concatenate([2 * a[0] - a[n:0:-1], a, 2 * a[-1] - a[-2:-n - 2:-1]])
    out = np.apply_along_axis(lambda v: np.convolve(v, k / k.sum(), "valid"), 0, padded)
    return out


def resample(p, ds):
    d = np.r_[0, np.cumsum(np.hypot(*np.diff(p, axis=0).T))]
    s = np.arange(0, d[-1], ds)
    return np.c_[np.interp(s, d, p[:, 0]), np.interp(s, d, p[:, 1])]


def curve(points, ds=1.0):
    """Centripetal Catmull-Rom through the map's points, which lie about 150 m apart."""
    p = np.vstack([2 * points[0] - points[1], points, 2 * points[-1] - points[-2]])
    out = []
    for a, b, c, d in zip(p, p[1:], p[2:], p[3:]):
        t0 = 0.0
        t1 = t0 + math.dist(a, b) ** 0.5
        t2 = t1 + math.dist(b, c) ** 0.5
        t3 = t2 + math.dist(c, d) ** 0.5
        t = np.linspace(t1, t2, max(2, int(math.dist(b, c))), endpoint=False)[:, None]
        a1 = (t1 - t) / (t1 - t0) * a + (t - t0) / (t1 - t0) * b
        a2 = (t2 - t) / (t2 - t1) * b + (t - t1) / (t2 - t1) * c
        a3 = (t3 - t) / (t3 - t2) * c + (t - t2) / (t3 - t2) * d
        b1 = (t2 - t) / (t2 - t0) * a1 + (t - t0) / (t2 - t0) * a2
        b2 = (t3 - t) / (t3 - t1) * a2 + (t - t1) / (t3 - t1) * a3
        out.append((t2 - t) / (t2 - t1) * b1 + (t - t1) / (t2 - t1) * b2)
    return resample(np.vstack(out), ds)


def main():
    raw, out = Path(sys.argv[1]), Path(sys.argv[2])
    raw.mkdir(parents=True, exist_ok=True)
    out.mkdir(parents=True, exist_ok=True)
    if "--download" in sys.argv:
        download(raw)
    dem = Height(raw)
    elements = json.loads((raw / "osm.json").read_text(encoding="utf-8"))["elements"]
    ways = {e["id"]: e for e in elements}
    to_xz = lambda e: np.array([((q["lon"] - LON0) * KX, (q["lat"] - LAT0) * KZ) for q in e["geometry"]])  # noqa: E731

    def carriageway(ids):
        p = np.vstack([to_xz(ways[i]) if k == 0 else to_xz(ways[i])[1:] for k, i in enumerate(ids)])
        return p if p[0, 0] < p[-1, 0] else p[::-1]
    east, west = curve(carriageway(EAST)), curve(carriageway(WEST))

    # Reference line: halfway between the carriageways, one station every DS metres
    keep = east[(east[:, 0] > X_FROM - 400) & (east[:, 0] < X_TO + 400)]
    near = np.array([west[np.argmin(np.hypot(*(west - p).T))] for p in keep])
    line = resample(gauss(0.5 * (keep + near), 20.0), DS)
    line = gauss(line, 4.0)
    ahead = np.gradient(line, axis=0)
    ahead /= np.hypot(*ahead.T)[:, None]
    right = np.c_[ahead[:, 1], -ahead[:, 0]]
    side = lambda road: np.array([(road[np.argmin(np.hypot(*(road - p).T))] - p) @ r for p, r in zip(line, right)])  # noqa: E731
    # From the straight map lines: the curve swings past them where the carriageways part at the junction
    plain_east, plain_west = (resample(carriageway(ids), 1.0) for ids in (EAST, WEST))
    half_gap = gauss(0.5 * (side(plain_east) - side(plain_west)), 8.0)
    heading = np.unwrap(np.arctan2(ahead[:, 0], ahead[:, 1]))      # like Unity's yaw: positive = to the right
    bend = gauss(np.gradient(heading, DS), 6.0)

    raw_height = np.mean([dem(*(line + right * d).T) for d in (-half_gap.mean(), 0, half_gap.mean())], axis=0)
    height = gauss(raw_height, HEIGHT_SMOOTH / DS)
    keep = (line[:, 0] > X_FROM) & (line[:, 0] < X_TO)
    line, half_gap, bend, height, raw_height = (a[keep] for a in (line, half_gap, bend, height, raw_height))
    assert half_gap.min() > 5.0, "carriageways overlap"
    base = math.floor(height.min() / 50) * 50.0
    grade = np.gradient(height, DS)
    # Estimated: 2% away from the middle on straights, up to 6% towards the inside in bends (design speed 90 km/h)
    bank = np.clip(0.4 * (90 / 3.6) ** 2 / 9.81 * bend, -0.06, 0.06)
    turn = np.clip((np.abs(bank) - 0.01) / 0.02, 0, 1)
    cross_east = gauss((1 - turn) * -0.02 - turn * np.sign(bank) * np.maximum(np.abs(bank), 0.02), 6.0)
    cross_west = gauss((1 - turn) * 0.02 - turn * np.sign(bank) * np.maximum(np.abs(bank), 0.02), 6.0)

    print(f"road {len(line) * DS / 1000:.2f} km, height {height.min():.0f}..{height.max():.0f} m, grade {100 * grade.min():.1f}..{100 * grade.max():.1f} %, "
          f"tightest radius {1 / np.abs(bend).max():.0f} m, carriageways {2 * half_gap.min():.1f}..{2 * half_gap.max():.1f} m apart, "
          f"SRTM minus smoothed: rms {np.std(raw_height - height):.1f} m, tightest crest/dip {1 / np.abs(np.gradient(grade, DS)).max():.0f} m")

    def grid(box, cell, smooth):
        xs, zs = np.arange(box[0], box[2] + cell / 2, cell), np.arange(box[1], box[3] + cell / 2, cell)
        gx, gz = np.meshgrid(xs, zs)
        h = gauss(gauss(dem(gx, gz), smooth / cell).T, smooth / cell).T
        return struct.pack("<iifff", len(xs), len(zs), box[0], box[1], cell) + (h - base).astype("<f4").tobytes()

    picture = np.asarray(Image.open(raw / "near.jpg").convert("RGB")).astype(float)
    trees = place_trees(picture, line)
    houses = []
    for e in elements:
        if "building" not in e.get("tags", {}):
            continue
        p = to_xz(e)[:-1]
        if len(p) < 3 or not (NEAR[0] + 50 < p[:, 0].mean() < NEAR[2] - 50 and NEAR[1] + 50 < p[:, 1].mean() < NEAR[3] - 50):
            continue
        t = e["tags"]
        tall = float(t["height"].split()[0]) if "height" in t else 3.0 * float(t.get("building:levels", 2))
        houses.append((tall, p))
    print(f"{len(trees)} trees, {len(houses)} buildings, height 0 in the scene = {base:.0f} m above sea level")

    with open(out / "d100.bytes", "wb") as f:
        f.write(struct.pack("<iff", len(line), DS, base))
        f.write(np.c_[line, height - base, grade, half_gap, cross_east, cross_west].astype("<f4").tobytes())
        f.write(grid(NEAR, 20.0, 20.0))
    with open(out / "scenery.bytes", "wb") as f:
        f.write(grid(FAR, 100.0, 60.0))
        f.write(struct.pack("<i", len(trees)) + trees.astype("<f4").tobytes())
        f.write(struct.pack("<i", len(houses)))
        for tall, p in houses:
            f.write(struct.pack("<fi", tall, len(p)) + p.astype("<f4").tobytes())
    for name in ("near.jpg", "far.jpg"):
        (out / name).write_bytes((raw / name).read_bytes())


def place_trees(picture, line):
    """x, z, size of trees where the satellite picture is dark green."""
    random = np.random.default_rng(1)
    rows, columns = picture.shape[:2]
    x, z = random.uniform(NEAR[0] + 20, NEAR[2] - 20, 400000), random.uniform(NEAR[1] + 20, NEAR[3] - 20, 400000)
    c = ((x - NEAR[0]) / (NEAR[2] - NEAR[0]) * columns).astype(int)
    r = ((NEAR[3] - z) / (NEAR[3] - NEAR[1]) * rows).astype(int)
    red, green, blue = picture[r, c].T
    wood = (green > red + 4) & (green < 75) & (blue < green)
    p = np.c_[x, z][wood]
    clear = np.array([np.min((line[:, 0] - a) ** 2 + (line[:, 1] - b) ** 2) for a, b in p]) > 24 ** 2
    p = p[clear]
    taken, chosen = set(), []
    for a, b in p:                                     # at most one per 7 m square
        key = int(a // 7), int(b // 7)
        if key not in taken:
            taken.add(key)
            chosen.append((a, b, random.uniform(0.7, 1.3)))
    return np.array(chosen[:9000])


if __name__ == "__main__":
    main()
