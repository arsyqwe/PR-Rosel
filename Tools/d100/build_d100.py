"""Turn open map data into the files the D-100 scene is built from.

    py build_d100.py <raw folder> <output folder>          (add --download to fetch raw files that are missing,
                                                            --gerede for the second piece, see gerede.py)

Road line: (c) OpenStreetMap contributors, ODbL. Height: Copernicus DEM GLO-30 (ESA),
checked against NASA SRTM.
Satellite picture: Sentinel-2 cloudless 2016 by EOX, contains modified Copernicus Sentinel data, CC BY 4.0.

Measured: road line, distance between the carriageways, general height. Estimated: crossfall and banking,
see scenery.py for what stands beside the road."""
import json
import math
import struct
import subprocess
import sys
from pathlib import Path

import cv2
import numpy as np

import gerede
import landcover
import observed
import scenery
import town

LAT0, LON0 = 40.78, 32.10                       # world origin; x = east, z = north (m)
KX, KZ = 111320 * math.cos(math.radians(LAT0)), 111050
NEAR = (-7300.0, -2100.0, 3100.0, 1900.0)       # x0, z0, x1, z1 of the detailed terrain
FAR = (-13000.0, -9000.0, 13000.0, 9000.0)
EAST, WEST = (17174115, 77513332), (181651573, 133614408)   # OSM ways of the two carriageways
X_FROM, X_TO, DS = -7000.0, 2950.0, 5.0
BASE = None                                     # m above sea level of height 0; None: just below the road
HEIGHT_SMOOTH = 80.0                            # m; one pixel is 30 m wide and also sees trees and banks beside the road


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
    scenery.download(raw, lonlat, NEAR)
    ids = ",".join(map(str, EAST + WEST))
    q = f"[out:json][timeout:80];way(id:{ids});out body geom;"
    get("https://overpass-api.de/api/interpreter", "osm.json", "data=" + q)
    for east in ("031", "032"):
        name = f"Copernicus_DSM_COG_10_N40_00_E{east}_00_DEM"
        get(f"https://copernicus-dem-30m.s3.amazonaws.com/{name}/{name}.tif", f"copernicus_{east}.tif")
    if not (raw / "copernicus.npz").exists():
        import rasterio                              # only needed for this download
        with rasterio.open(raw / "copernicus_031.tif") as a, rasterio.open(raw / "copernicus_032.tif") as b:
            t, both = a.transform, np.hstack([a.read(1), b.read(1)])
        w, s, e, n = lonlat((FAR[0] - 2000, FAR[1] - 2000, FAR[2] + 2000, FAR[3] + 2000))
        i0, i1, j0, j1 = int((t.f - n) / t.a), int((t.f - s) / t.a), int((w - t.c) / t.a), int((e - t.c) / t.a)
        np.savez_compressed(raw / "copernicus.npz", height=both[i0:i1, j0:j1], west=t.c + (j0 + 0.5) * t.a, north=t.f - (i0 + 0.5) * t.a, step=t.a)
    for name, box, size in (("near", NEAR, (4096, math.ceil(4096 * (NEAR[3] - NEAR[1]) / (NEAR[2] - NEAR[0])))), ("far", FAR, (2048, 1418))):
        get("https://tiles.maps.eox.at/wms?service=WMS&version=1.1.1&request=GetMap&layers=s2cloudless&styles=&srs=EPSG:4326"
            f"&bbox={','.join(f'{v:.6f}' for v in lonlat(box))}&width={size[0]}&height={size[1]}&format=image/jpeg", name + ".jpg")


class Height:
    """Copernicus GLO-30, bilinear between the middles of its pixels."""
    def __init__(self, raw):
        d = np.load(raw / "copernicus.npz")
        self.t, self.west, self.north, self.step = d["height"].astype(float), float(d["west"]), float(d["north"]), float(d["step"])

    def __call__(self, x, z):
        r = (self.north - (LAT0 + np.asarray(z) / KZ)) / self.step
        c = (LON0 + np.asarray(x) / KX - self.west) / self.step
        i, j = np.floor(r).astype(int), np.floor(c).astype(int)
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
    if "--gerede" in sys.argv:                        # the second piece, a scene of its own
        gerede.apply(globals(), scenery, observed, town)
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
    half_gap = gauss(np.maximum(half_gap, 5.4), 4.0)               # room for a narrow kerbed median in the town: estimated
    heading = np.unwrap(np.arctan2(ahead[:, 0], ahead[:, 1]))      # like Unity's yaw: positive = to the right
    bend = gauss(np.gradient(heading, DS), 6.0)

    raw_height = np.mean([dem(*(line + right * d).T) for d in (-half_gap.mean(), 0, half_gap.mean())], axis=0)
    height = gauss(raw_height, HEIGHT_SMOOTH / DS)
    keep = (line[:, 0] > X_FROM) & (line[:, 0] < X_TO)
    line, half_gap, bend, height, raw_height = (a[keep] for a in (line, half_gap, bend, height, raw_height))
    assert half_gap.min() > 5.0, "carriageways overlap"
    base = math.floor(height.min() / 50) * 50.0 if BASE is None else BASE
    grade = np.gradient(height, DS)
    # Estimated: 2% away from the middle on straights, up to 6% towards the inside in bends (design speed 90 km/h)
    bank = np.clip(0.4 * (90 / 3.6) ** 2 / 9.81 * bend, -0.06, 0.06)
    turn = np.clip((np.abs(bank) - 0.01) / 0.02, 0, 1)
    cross_east = gauss((1 - turn) * -0.02 - turn * np.sign(bank) * np.maximum(np.abs(bank), 0.02), 6.0)
    cross_west = gauss((1 - turn) * 0.02 - turn * np.sign(bank) * np.maximum(np.abs(bank), 0.02), 6.0)

    print(f"road {len(line) * DS / 1000:.2f} km, height {height.min():.0f}..{height.max():.0f} m, grade {100 * grade.min():.1f}..{100 * grade.max():.1f} %, "
          f"tightest radius {1 / np.abs(bend).max():.0f} m, carriageways {2 * half_gap.min():.1f}..{2 * half_gap.max():.1f} m apart, "
          f"data minus smoothed: rms {np.std(raw_height - height):.1f} m, tightest crest/dip {1 / np.abs(np.gradient(grade, DS)).max():.0f} m")

    def grid(box, cell, smooth):
        xs, zs = np.arange(box[0], box[2] + cell / 2, cell), np.arange(box[1], box[3] + cell / 2, cell)
        gx, gz = np.meshgrid(xs, zs)
        h = gauss(gauss(dem(gx, gz), smooth / cell).T, smooth / cell).T
        for shore, level in lakes:                    # a shallow bed below the water
            pixels = np.round((shore - [box[0], box[1]]) / cell).astype(np.int32)
            bed = cv2.fillPoly(np.zeros(h.shape, np.uint8), [pixels], 1) > 0
            h[bed] = np.minimum(h[bed], level - 1.5)
        return struct.pack("<iifff", len(xs), len(zs), box[0], box[1], cell) + (h - base).astype("<f4").tobytes()

    lakes = scenery.lakes(raw, out, lambda lon, lat: ((lon - LON0) * KX, (lat - LAT0) * KZ), dem, base)
    print(f"height 0 in the scene = {base:.0f} m above sea level")
    scenery.build(raw, out, line, half_gap, NEAR, lambda lon, lat: ((lon - LON0) * KX, (lat - LAT0) * KZ))

    with open(out / "d100.bytes", "wb") as f:
        f.write(struct.pack("<iff", len(line), DS, base))
        f.write(np.c_[line, height - base, grade, half_gap, cross_east, cross_west].astype("<f4").tobytes())
        f.write(grid(NEAR, 20.0, 12.0))
    with open(out / "scenery.bytes", "wb") as f:
        f.write(grid(FAR, 50.0, 25.0))
    landcover.build(raw, out, NEAR, FAR, dem, line, height, scenery.settled(raw, lambda lon, lat: ((lon - LON0) * KX, (lat - LAT0) * KZ)))


if __name__ == "__main__":
    main()
