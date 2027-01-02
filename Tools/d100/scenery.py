"""What stands beside the road: buildings, trees, side roads, filling stations and road signs.

Buildings: Microsoft Global ML Building Footprints (ODbL). Trees: canopy height at 1 m by Meta and WRI (CC BY 4.0).
Side roads, villages, mosques, filling stations: (c) OpenStreetMap contributors (ODbL).
Real: where things stand, size and direction of buildings, height of trees. Estimated: storeys, roofs, kind of tree, signs."""
import csv
import gzip
import importlib.util
import json
import math
import struct
import subprocess

import numpy as np

import observed
import streets
import town

PIECE = None                                        # the module with the values of another piece of the road (gerede.py)

BUILDINGS = ("https://minedbuildings.z5.web.core.windows.net/global-buildings/2026-02-03/global-buildings.geojsonl/RegionName=Turkey/"
             "quadkey=122101101/part-00014-4feead82-d499-422b-94cb-c036c212127a.c000.csv.gz")
CANOPY = "/vsicurl/https://dataforgood-fb-data.s3.amazonaws.com/forests/v1/alsgedi_global_v6_float/chm/122101101.tif"
# The picture from which the buildings of Yeniçağa were traced lies 6 m too far west. Fitted: the shift that takes the fewest footprints off the
# mapped streets (the same in every 200 m between these two x; the villages before and after need none).
TOWN_X, TOWN_SHIFT = (-6400.0, -4800.0), (6.0, -1.5)
POWER = 0.0, 0.0                                    # middle of the area in which power lines are kept
AROUND = 4000.0                                     # m beyond the detailed terrain in which buildings are kept
HOUSE, SHED, MOSQUE, BARN = 0, 1, 2, 3
FIR, FIR2, PINE, BROAD, BROAD2, BUSH, POPLAR = range(7)
MAIN = (17174115, 77513332, 181651573, 133614408)       # the D-100 itself
ASPHALT = {"motorway": 11, "trunk": 8, "trunk_link": 6, "secondary": 7, "tertiary": 6}
GRAVEL = {"residential": 4.5, "unclassified": 5, "service": 5, "track": 3}


def download(raw, lonlat, near):
    def get(url, name, data=None):
        if not (raw / name).exists():
            subprocess.run(["curl", "-sSf", "--retry", "4", "--retry-all-errors", "-m", "200", "-A", "road-model-script/1.0", "-o", str(raw / name), url]
                           + (["--data-urlencode", data] if data else []), check=True)
    get(BUILDINGS, "buildings.csv.gz")
    w, s, e, n = lonlat((near[0] - 800, near[1] - 800, near[2] + 800, near[3] + 800))
    kinds = "".join(f"way[{k}]({s},{w},{n},{e});" for k in ("landuse", "natural", "highway", "building", "amenity", "power", "waterway", "railway", "man_made"))
    kinds += f"relation[natural=water]({s},{w},{n},{e});"
    kinds += "".join(f"node[{k}]({s},{w},{n},{e});" for k in ("place", "amenity", "shop", "office"))
    get("https://overpass-api.de/api/interpreter", "osm_wide.json", f"data=[out:json][timeout:80];({kinds});out body geom;")
    if not (raw / "canopy.npz").exists():
        import rasterio                              # only needed for this download
        from rasterio.warp import transform_bounds
        from rasterio.windows import from_bounds
        with rasterio.Env(GDAL_DISABLE_READDIR_ON_OPEN="EMPTY_DIR"), rasterio.open(CANOPY) as d:
            window = from_bounds(*transform_bounds("EPSG:4326", d.crs, *lonlat(near)), d.transform).round_offsets().round_lengths()
            np.savez_compressed(raw / "canopy.npz", height=d.read(1, window=window))


def rectangle(p):
    """Smallest rectangle round an outline: middle, half length, half width, direction of the long side."""
    best = None
    for a, b in zip(p, np.roll(p, -1, axis=0)):
        d = b - a
        if np.hypot(*d) < 0.5:
            continue
        d = d / np.hypot(*d)
        side = np.array([-d[1], d[0]])
        u, v = p @ d, p @ side
        area = np.ptp(u) * np.ptp(v)
        if best is None or area < best[0]:
            best = area, d * (u.min() + u.max()) / 2 + side * (v.min() + v.max()) / 2, np.ptp(u) / 2, np.ptp(v) / 2, d, side
    area, middle, long, short, d, side = best
    x, y = p.T
    true = abs(np.dot(x, np.roll(y, -1)) - np.dot(y, np.roll(x, -1))) / 2
    shrink = math.sqrt(min(1, true / area))
    return (middle, long * shrink, short * shrink, d) if long >= short else (middle, short * shrink, long * shrink, side)


def settled(raw, to_plane):
    """Outlines of the built-up land on the map: (outline, industrial?)."""
    found = []
    for e in json.loads((raw / "osm_wide.json").read_text(encoding="utf-8"))["elements"]:
        use = e.get("tags", {}).get("landuse")
        if use in ("residential", "industrial", "commercial", "retail") and "geometry" in e:
            found.append((np.array([to_plane(q["lon"], q["lat"]) for q in e["geometry"]]), use != "residential"))
    return found


def triangles(p):
    """Cut a simple outline into triangles, ear by ear (indices into p)."""
    turn = lambda a, b, c: (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])  # noqa: E731
    left = list(range(len(p)))
    if sum(p[i - 1][0] * p[i][1] - p[i][0] * p[i - 1][1] for i in left) < 0:
        left.reverse()
    out = []
    while len(left) > 3:
        for k in range(len(left)):
            a, b, c = left[k - 1], left[k], left[(k + 1) % len(left)]
            if turn(p[a], p[b], p[c]) <= 0:
                continue
            q = p[[i for i in left if i not in (a, b, c)]].T
            if not np.any((turn(p[a], p[b], q) >= 0) & (turn(p[b], p[c], q) >= 0) & (turn(p[c], p[a], q) >= 0)):
                break
        out.append((a, b, c))
        left.pop(k)
    return np.array(out + [tuple(left)])


def lakes(raw, out, to_plane, dem, base):
    """Water of more than 1 ha: outline from the map, level = the flat water in the height data. Returns outlines and levels."""
    found = []
    for e in json.loads((raw / "osm_wide.json").read_text(encoding="utf-8"))["elements"]:
        if e.get("tags", {}).get("natural") != "water":
            continue
        ways = [[(q["lon"], q["lat"]) for q in m["geometry"]] for m in e.get("members", ()) if m.get("role") == "outer" and "geometry" in m] or [[(q["lon"], q["lat"]) for q in e.get("geometry", ())]]
        ring = ways.pop(0)
        while ways:                                   # the outline may come in pieces, in any direction
            k = min(range(len(ways)), key=lambda i: min(math.dist(ring[-1], ways[i][0]), math.dist(ring[-1], ways[i][-1])))
            w = ways.pop(k)
            ring += w[1:] if math.dist(ring[-1], w[0]) <= math.dist(ring[-1], w[-1]) else w[-2::-1]
        p = np.array([to_plane(*q) for q in ring])
        if len(p) < 4:
            continue
        p = p[:-1] if np.allclose(p[0], p[-1]) else p
        x, z = p.T
        area = abs(np.dot(x, np.roll(z, -1)) - np.dot(z, np.roll(x, -1))) / 2
        if area < 10000:
            continue
        level = float(np.median(dem(*(p + 0.15 * (p.mean(axis=0) - p)).T))) + 0.2
        print(f"water {e['tags'].get('name', '')}: {area / 1e4:.0f} ha, {level:.1f} m above sea level, {len(p)} points")
        found.append((p, level))
    with open(out / "water.bytes", "wb") as f:
        f.write(struct.pack("<i", len(found)))
        for p, level in found:
            t = triangles(p)
            f.write(struct.pack("<fii", level - base, len(p), 3 * len(t)) + p.astype("<f4").tobytes() + t.astype("<i4").tobytes())
    return found


def build(raw, out, line, half_gap, near, to_plane):
    random = np.random.default_rng(3)
    elements = json.loads((raw / "osm_wide.json").read_text(encoding="utf-8"))["elements"]
    points = lambda e: np.array([to_plane(q["lon"], q["lat"]) for q in (e["geometry"] if "geometry" in e else [e])])  # noqa: E731
    distance = lambda p: np.sqrt(np.min((line[:, 0] - p[0]) ** 2 + (line[:, 1] - p[1]) ** 2))  # noqa: E731
    inside = lambda p, rim: near[0] - rim < p[0] < near[2] + rim and near[1] - rim < p[1] < near[3] + rim  # noqa: E731
    tag = lambda k, v: [points(e).mean(axis=0) for e in elements if e.get("tags", {}).get(k) == v]  # noqa: E731
    mosques = tag("amenity", "place_of_worship") + tag("building", "mosque")
    fuel = [p for p in tag("amenity", "fuel") if inside(p, -40) and distance(p) < 400]

    buildings = []
    traced = (np.array([to_plane(*v) for v in json.loads(row[0])["geometry"]["coordinates"][0]][:-1])
              for row in csv.reader(gzip.open(raw / "buildings.csv.gz", "rt"), delimiter="\t"))
    traced = (p for p in traced if len(p) > 2 and inside(p[0], AROUND))
    for p, use in PIECE.outlines(elements, near, traced, to_plane) if PIECE else ((p, None) for p in traced):
        middle, long, short, d = rectangle(p)
        if TOWN_X[0] <= middle[0] < TOWN_X[1]:
            middle = middle + TOWN_SHIFT
        if distance(middle) < 22 + short or any(np.hypot(*(middle - f)) < 22 for f in fuel):
            continue
        area = 4 * long * short
        kind, tall = HOUSE, 2.9 * (1 if area < 75 else random.choice([1, 2, 2, 3], p=[0.3, 0.3, 0.3, 0.1]))
        if area > 420 or long > 4.5 * short:
            kind, tall = BARN, 4.2 if area < 2500 else 6.5
        elif area < 38:
            kind, tall = SHED, 2.4
        if PIECE:
            kind, tall = PIECE.kind(middle, area, long, short, use, kind, tall, random)
        buildings.append([*middle, long, short, *d, tall, kind])
    buildings = np.array(buildings)
    for m in mosques:                                 # the building the map point lies on
        k = np.argmin(np.hypot(*(buildings[:, :2] - m).T))
        if np.hypot(*(buildings[k, :2] - m)) < 25 and 4 * buildings[k, 2] * buildings[k, 3] < (2000 if PIECE else 900):
            buildings[k, 6:] = 6.0, MOSQUE

    # Trees: from the tallest down, each keeps its neighbours at a distance that fits its crown
    canopy = np.load(raw / "canopy.npz")["height"].astype(np.float32)
    rows, columns = canopy.shape
    top = canopy >= 2
    if PIECE:                                         # large forests: only the highest point of every 2 x 2 takes part
        even = canopy[:rows // 2 * 2, :columns // 2 * 2]
        four = even.reshape(rows // 2, 2, columns // 2, 2).transpose(0, 2, 1, 3).reshape(rows // 2, columns // 2, 4)
        top = np.zeros_like(top)
        i, j = np.nonzero(four.max(axis=2) >= 2)
        k = four[i, j].argmax(axis=1)
        top[2 * i + k // 2, 2 * j + k % 2] = True
    r, c = np.nonzero(top)
    tall = canopy[r, c] + random.uniform(0, 0.9, len(r))
    x = near[0] + (c + random.uniform(0, 1, len(r))) / columns * (near[2] - near[0])
    z = near[3] - (r + random.uniform(0, 1, len(r))) / rows * (near[3] - near[1])
    box = np.ones((61, 61), np.float32)
    padded = np.pad((canopy >= 3).astype(np.float64), 31)
    total = padded.cumsum(0).cumsum(1)
    dense = (total[61:, 61:] - total[:-61, 61:] - total[61:, :-61] + total[:-61, :-61])[:rows, :columns] / box.sum()
    away = np.full(len(r), 1e9)
    for a in range(0, len(r), 20000):
        away[a:a + 20000] = np.sqrt(((x[a:a + 20000, None] - line[::4, 0]) ** 2 + (z[a:a + 20000, None] - line[::4, 1]) ** 2).min(axis=1))
    order = np.argsort(-tall)
    if PIECE:                                         # large forests: only the highest point of each square that is smaller than the room a tree needs
        size = np.where(away < 700, 2.0, 4.5)[order]
        cell = np.c_[size, x[order] // size, z[order] // size]
        order = order[np.sort(np.unique(cell, axis=0, return_index=True)[1])]
    taken, trees = {}, []
    local = buildings[[inside(b, 0) for b in buildings]]
    for k in order:
        if away[k] < 15.5 or not inside((x[k], z[k]), -8):
            continue
        need = (1.3 + 0.33 * tall[k]) * (1.0 if away[k] < 700 else 2.3)
        i, j = int(x[k] // 10), int(z[k] // 10)
        if any((x[k] - u) ** 2 + (z[k] - v) ** 2 < need * need for a in (-1, 0, 1) for b in (-1, 0, 1) for u, v in taken.get((i + a, j + b), ())):
            continue
        taken.setdefault((i, j), []).append((x[k], z[k]))
        rel = np.array([x[k], z[k]]) - local[:, :2]
        if np.any((np.abs((rel * local[:, 4:6]).sum(1)) < local[:, 2] + 0.8) & (np.abs(rel[:, 0] * local[:, 5] - rel[:, 1] * local[:, 4]) < local[:, 3] + 0.8)):
            continue
        forest = dense[r[k], c[k]] > 0.45
        roll = random.random()
        kind = (BUSH if tall[k] < 3 else (PINE if roll < 0.6 else FIR if roll < 0.8 else FIR2) if forest and z[k] > 300
                else POPLAR if tall[k] > 7 and roll < 0.55 else BROAD if roll < 0.8 else BROAD2)
        trees.append((x[k], z[k], tall[k], kind))
    trees = np.vstack([trees, observed.plants(line, half_gap, random)])

    tunnels = [q for e in elements if "highway" in e.get("tags", {}) and "tunnel" in e["tags"] for q in points(e)[[0, -1]]]
    under = lambda q: min(np.hypot(*(q - t)) for t in tunnels) < 1 and distance(q) < 30  # noqa: E731
    # Side roads as mapped, up to the lane they join. Estimated: widths, and the wider mouth at the junction
    roads = []
    for e in elements:
        kind = e.get("tags", {}).get("highway")
        width = ASPHALT.get(kind) or GRAVEL.get(kind)
        if not width or e["id"] in MAIN or "tunnel" in e["tags"]:
            continue
        one_way, p = e["tags"].get("oneway") == "yes", points(e)
        if under(p[0]) and under(p[-1]):              # between the two halves of an underpass
            continue
        if under(p[0]) or under(p[-1]) or PIECE and e["id"] in PIECE.BENEATH:               # the underpass itself is missing: its road ends at the slope
            allowed = lambda q: inside(q, -6) and distance(q) > 26  # noqa: E731
        else:
            allowed = lambda q: inside(q, -6)  # noqa: E731
        sharp = [0]                                   # a loop mapped as one line turns back at its far end
        for i in range(1, len(p) - 1):
            a, b = p[i] - p[i - 1], p[i + 1] - p[i]
            if a @ b < -0.5 * np.hypot(*a) * np.hypot(*b):
                sharp.append(i)
        for i, j in zip(sharp, sharp[1:] + [len(p) - 1]):
            roads += side_road(p[i:j + 1], min(width, 6) if one_way and kind != "trunk" else width, kind in ASPHALT, one_way, line, half_gap, allowed)
    for f in fuel:                                    # way in and out of the filling station: estimated
        k = int(np.argmin(np.hypot(*(line - f).T)))
        ahead = line[k + 1] - line[k - 1]
        side = 1 if (f - line[k]) @ np.array([ahead[1], -ahead[0]]) > 0 else -1
        for way in (-1, 1):
            mouth = []
            for step, off in ((17, 1.0), (13, 6.0), (7, 27.0), (4, 32.0)):
                i = k + way * step
                a = line[i + 1] - line[i - 1]
                mouth.append(line[i] + np.array([a[1], -a[0]]) / np.hypot(*a) * side * (half_gap[i] + off))
            roads += side_road(np.array(mouth), 6, True, True, line, half_gap, lambda q: inside(q, -6))
    for p in PIECE.links(line, half_gap) if PIECE else ():
        roads += side_road(p, 8, True, True, line, half_gap, lambda q: inside(q, -6))
    paths = np.vstack([np.c_[p, half] for _, _, p, half in roads])
    clear = np.ones(len(trees), bool)
    points_ = paths[::2]
    tile = np.floor(trees[:, :2] / 200).astype(int)
    for a, b in np.unique(tile, axis=0):              # only the road points round each square of 200 m
        own = np.nonzero((tile == (a, b)).all(1))[0]
        q = points_[(np.abs(points_[:, 0] - 200 * a - 100) < 120) & (np.abs(points_[:, 1] - 200 * b - 100) < 120)]
        for t in np.array_split(own, len(own) // 2000 + 1) if len(q) else ():
            clear[t] = np.min(np.hypot(trees[t, None, 0] - q[None, :, 0], trees[t, None, 1] - q[None, :, 1]) - q[None, :, 2], axis=1) > 1.8
    trees = trees[clear]
    # Paved ground on both sides, as bright strips in the satellite picture: south from x = -3235 to -3085, north from -3350 to -3215
    west = np.nonzero(trees[:, 0] < -3000)[0]
    k = np.array([np.argmin(np.hypot(*(line - t[:2]).T)) for t in trees[west]])
    if len(west):
        south, x = trees[west, 1] < line[k, 1], line[k, 0]
        paved = np.where(south, (x > -3245) & (x < -3075), (x > -3360) & (x < -3205)) & (np.hypot(*(trees[west, :2] - line[k]).T) < half_gap[k] + 46)
        trees = np.delete(trees, west[paved], axis=0)

    # Signs: a village sign 120 m before each side road that leads to a village, towns at intervals
    villages = [(e["tags"]["name"], points(e)[0]) for e in elements if e.get("tags", {}).get("place") == "village" and "name" in e["tags"]]
    signs, turned = [], []
    for e in elements:
        if e.get("tags", {}).get("highway") not in ("tertiary", "secondary", "unclassified", "residential"):
            continue
        p = points(e)
        for end, other in ((p[0], p[-1]), (p[-1], p[0])):
            if distance(end) > 30:
                continue
            name, place = min(villages, key=lambda v: np.hypot(*(v[1] - other)))
            k = int(np.argmin(np.hypot(*(line - end).T)))
            if np.hypot(*(place - other)) > 900 or any(n == name and abs(k - o) < 200 for n, o in turned):
                continue
            turned.append((name, k))
            ahead = line[min(k + 1, len(line) - 1)] - line[max(k - 1, 0)]
            east_side = (other - end) @ np.array([ahead[1], -ahead[0]]) > 0
            signs += [(k - 24, 1, "village", name, "right" if east_side else "left"), (k + 24, -1, "village", name, "left" if east_side else "right")]
    for k in range(70, len(line) - 40, 420):
        signs += [(k, 1, "town", "Gerede|Ankara", "up"), (k + 60, -1, "town", "Yeniçağa|Bolu", "up")]
    at = lambda x: int(np.argmin(np.abs(line[:, 0] - x)))  # noqa: E731
    if PIECE:
        signs = [s for s in signs if s[2] == "village"] + PIECE.signs(line, at)
    else:                                             # the crossroads with the D750, which leaves to the north; eastbound it has the boards of observed.py
        cross = int(np.argmin(np.hypot(*(line - points(next(e for e in elements if e["id"] == 77513333))[-1]).T)))
        signs = [s for s in signs if s[2] != "town" or min(abs(s[0] - cross + 30), abs(s[0] - cross - 60)) > 25]
        signs += [(cross + 60, -1, "town", "Mengen|Zonguldak", "right")]
        signs += [(at(-6680), 1, "village", "Yeniçağa", ""), (at(-4880), -1, "village", "Yeniçağa", "")]     # where the houses begin: estimated
    signs = [s for s in signs if 5 < s[0] < len(line) - 5] + [(0, 1, "stop", "DUR", "")]            # the last one is put up at every side road
    print(f"{len(buildings)} buildings ({len(local)} on the detailed terrain, {int((buildings[:, 7] == MOSQUE).sum())} mosques), {len(trees)} trees, "
          f"{len(roads)} pieces of side road, {len(fuel)} filling stations, signs: {[(s[0], s[3]) for s in signs]}")
    draw_signs(out / "signs.png", signs)

    with open(out / "roadside.bytes", "wb") as f:
        f.write(struct.pack("<i", len(trees)) + trees.astype("<f4").tobytes())
        f.write(struct.pack("<i", len(buildings)) + buildings.astype("<f4").tobytes())
        f.write(struct.pack("<i", len(fuel)) + np.array(fuel).reshape(-1, 2).astype("<f4").tobytes())
        f.write(struct.pack("<i", len(signs)))
        for k, side, kind, _, _ in signs:
            f.write(struct.pack("<iii", k, side, ("village", "town", "stop").index(kind)))
    # High voltage lines: the map has a point at every tower
    lines = [(float(e["tags"].get("voltage", "154000").split(";")[0]) / 1000, points(e)) for e in elements if e.get("tags", {}).get("power") == "line"]
    with open(out / "powerlines.bytes", "wb") as f:
        f.write(struct.pack("<i", len(lines)))
        for kv, p in lines:
            p = p[(np.abs(p[:, 0] - POWER[0]) < 9000) & (np.abs(p[:, 1] - POWER[1]) < 6000)]
            if len(p) < 2:
                p = p[:0]
            print(f"power line {kv:.0f} kV: {len(p)} towers, {np.median(np.hypot(*np.diff(p, axis=0).T)):.0f} m apart")
            f.write(struct.pack("<fi", kv, len(p)) + p.astype("<f4").tobytes())
    through = [r[0] for r in roads]
    roads = [pave(*r) for r in roads]
    with open(out / "sideroads.bytes", "wb") as f:
        f.write(struct.pack("<i", len(roads)))
        for tarmac, one_way, p, half in roads:
            f.write(struct.pack("<iii", tarmac, one_way, len(p)) + np.c_[p, half].astype("<f4").tobytes())
        f.write(observed.rails(line).tobytes())
    closed = (lambda r: PIECE.close(r, through)) if PIECE else streets.close
    streets.write(out / "sideroads.bytes", closed(streets.read(out / "sideroads.bytes")[0]), observed.rails(line).tobytes())
    (PIECE or observed).draw_boards(out / "boards.png")
    if PIECE:
        town.PLACES = PIECE.places(elements, to_plane)
        town.ROWS = (len(town.PLACES) + len(town.KINDS) + 1) // 2
    town.build(out)
    if not PIECE and importlib.util.find_spec("seen"):              # looks taken from Street View; only in the local copy
        importlib.import_module("seen").build(out)


PAVED = (-7100.0, -1900.0, -4900.0, -60.0)       # Yeniçağa and the south shore of its lake


def pave(tarmac, one_way, p, half):
    """The map does not give the surface of streets; asphalt in and round the town, at least 5.5 m wide, is an estimate. Tracks stay gravel."""
    inside = ((p > PAVED[:2]) & (p < PAVED[2:])).all(1).mean() > 0.5
    return (True, one_way, p, np.maximum(half, 2.75)) if inside and not tarmac and np.median(half) > 1.8 else (tarmac, one_way, p, half)


def side_road(p, width, tarmac, one_way, line, half_gap, inside):
    """Pieces of one mapped road inside the area: points every 1.5 m and the half width at each."""
    steps = [np.linspace(a, b, max(2, int(np.hypot(*(b - a)) / 1.5)), endpoint=False) for a, b in zip(p, p[1:])]
    p = np.vstack(steps + [p[-1:]])
    for _ in range(12):                               # round the corners of the map line
        p[1:-1] = 0.25 * p[:-2] + 0.5 * p[1:-1] + 0.25 * p[2:]
    k = np.array([np.argmin(np.hypot(*(line - q).T)) for q in p])
    beyond = np.hypot(*(line[k] - p).T) - half_gap[k] - 5.5               # past the edge of the main road
    mouth = np.where(beyond > -2.5, np.clip(1 - beyond / 12, 0, 1) ** 2, 0)
    half = width / 2 + (1.0 if one_way else 3.5) * mouth
    parts, start, ok = [], None, [inside(q) for q in p] + [False]
    for i, good in enumerate(ok):
        if good and start is None:
            start = i
        if not good and start is not None:
            if i - start > 2:
                parts.append((tarmac, one_way, p[start:i], half[start:i]))
            start = None
    return parts


def draw_signs(path, signs):
    """One cell of 512 x 256 per sign, four in a row: white villages, blue towns, as on Turkish state roads."""
    from PIL import Image, ImageDraw, ImageFont
    rows = (len(signs) + 3) // 4
    sheet = Image.new("RGB", (2048, 256 * rows), (60, 60, 60))
    draw = ImageDraw.Draw(sheet)
    for i, (_, _, kind, text, arrow) in enumerate(signs):
        x, y = 512 * (i % 4), 256 * (i // 4)
        if kind == "stop":
            draw.rectangle((x, y, x + 511, y + 255), fill=(178, 14, 22))
            draw.text((x + 256, y + 128), text, font=ImageFont.truetype("arialbd.ttf", 150), fill=(250, 250, 250), anchor="mm")
            continue
        back, ink = ((0, 72, 150), (250, 250, 250)) if kind == "town" else ((245, 245, 242), (15, 15, 15))
        draw.rectangle((x, y, x + 511, y + 255), fill=ink)
        draw.rounded_rectangle((x + 9, y + 9, x + 502, y + 246), 22, fill=back)
        ax, lines = (x + 75 if arrow != "right" else x + 437), text.split("|")
        shape = {"up": [(0, -80), (45, -20), (16, -20), (16, 80), (-16, 80), (-16, -20), (-45, -20)],
                 "right": [(60, 0), (5, -48), (5, -16), (-55, -16), (-55, 16), (5, 16), (5, 48)]}
        pts = shape["up"] if arrow == "up" else [(px if arrow == "right" else -px, py) for px, py in shape["right"]]
        if not arrow:                                 # a place name
            draw.text((x + 256, y + 128), text, font=ImageFont.truetype("arialbd.ttf", 96), fill=ink, anchor="mm")
            continue
        draw.polygon([(ax + px, y + 128 + py) for px, py in pts], fill=ink)
        left = x + (140 if arrow != "right" else 28)
        for n, word in enumerate(lines):
            size = 92 if len(lines) > 1 else 84
            while ImageFont.truetype("arialbd.ttf", size).getlength(word) > 345:
                size -= 4
            draw.text((left, y + 128 + (n - (len(lines) - 1) / 2) * 104), word, font=ImageFont.truetype("arialbd.ttf", size), fill=ink, anchor="lm")
    sheet.save(path)
