"""Trees, bushes, grass and stones for Unity, made from CC0 models by Poly Haven (polyhaven.com).

    py build_plants.py <raw folder> <output folder>            missing raw files (about 500 MB) are downloaded

The models have millions of triangles. Here trunks are simplified and the leaves become a few hundred cards, each with a
picture of a real piece of the same crown; far trees are one picture of the whole model.
Needs numpy, scipy and opencv-python."""
import io
import json
import struct
import sys
import urllib.request
from concurrent.futures import ProcessPoolExecutor, ThreadPoolExecutor
from pathlib import Path

import cv2
import numpy as np
from scipy.cluster.vq import kmeans2
from scipy.spatial import cKDTree

RAW, OUT = Path(sys.argv[1]), Path(sys.argv[2])
rng = np.random.default_rng(11)


def download(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "road-model-script/1.0"}), timeout=120).read()


def fetch(asset, pictures=()):
    """Model with 1k pictures, plus separate pictures (cut-outs) of the asset."""
    folder = RAW / asset
    folder.mkdir(parents=True, exist_ok=True)
    listing = folder / "files.json"
    if not listing.exists():
        listing.write_bytes(download("https://api.polyhaven.com/files/" + asset))
    files = json.loads(listing.read_text())
    model = files["gltf"]["1k"]["gltf"]
    wanted = {"model.gltf": model["url"], **{n: f["url"] for n, f in model["include"].items()}, **{p + ".png": files[p]["1k"]["png"]["url"] for p in pictures}}

    def one(item):
        path = (folder / item[0]).resolve()
        assert folder.resolve() in path.parents
        path.parent.mkdir(parents=True, exist_ok=True)
        if not path.exists():
            path.write_bytes(download(item[1]))
    with ThreadPoolExecutor(8) as pool:
        list(pool.map(one, wanted.items()))
    return folder


class Part:
    """Triangles of one material: positions (y up), texture coordinates, picture with cut-out."""

    def __init__(self, at, uv, tri, picture):
        self.at, self.uv, self.tri, self.picture = at, uv, tri, picture


def load(asset, alphas=None):
    """Parts per named object. alphas: material name -> cut-out picture of the asset."""
    alphas = alphas or {}
    folder = fetch(asset, sorted(set(alphas.values())))
    j = json.loads((folder / "model.gltf").read_text())
    data = [(folder / b["uri"]).read_bytes() for b in j["buffers"]]
    kinds, sizes = {5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}, {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}

    def read(k):
        a = j["accessors"][k]
        v = j["bufferViews"][a["bufferView"]]
        n = sizes[a["type"]]
        assert v.get("byteStride", 0) in (0, n * np.dtype(kinds[a["componentType"]]).itemsize)
        return np.frombuffer(data[v["buffer"]], kinds[a["componentType"]], a["count"] * n, v.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(-1, n)
    pictures = {}
    for m in j["materials"]:
        t = m["pbrMetallicRoughness"]["baseColorTexture"]["index"]
        colour = cv2.imread(str(folder / j["images"][j["textures"][t]["source"]]["uri"]))
        alpha = np.full(colour.shape[:2], 255, np.uint8)
        if m["name"] in alphas:
            alpha = cv2.resize(cv2.imread(str(folder / (alphas[m["name"]] + ".png")), 0), colour.shape[1::-1])
        pictures[m["name"]] = np.dstack([colour, alpha]).astype(np.float32) / 255
    result = {}
    for node in j["nodes"]:
        if "mesh" not in node:
            continue
        parts = result.setdefault(node["name"], {})
        for p in j["meshes"][node["mesh"]]["primitives"]:
            name = j["materials"][p["material"]]["name"]
            at = read(p["attributes"]["POSITION"]).astype(np.float32) * np.array(node.get("scale", [1, 1, 1]), np.float32)
            parts[name] = Part(at, read(p["attributes"]["TEXCOORD_0"]).astype(np.float32), read(p["indices"]).reshape(-1, 3).astype(np.int64), pictures[name])
    return result


def points(part, count):
    """Random points on the triangles with their colour; see-through ones left out."""
    a, b, c = (part.at[part.tri[:, k]] for k in range(3))
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    k = np.searchsorted(np.cumsum(area) / area.sum(), rng.random(count)).clip(0, len(area) - 1)
    u, v = rng.random(count), rng.random(count)
    swap = u + v > 1
    u[swap], v[swap] = 1 - u[swap], 1 - v[swap]
    w = np.stack([1 - u - v, u, v], 1).astype(np.float32)
    t = part.tri[k]
    at = (part.at[t] * w[..., None]).sum(1)
    uv = (part.uv[t] * w[..., None]).sum(1) % 1
    h, wide = part.picture.shape[:2]
    colour = part.picture[(uv[:, 1] * h).astype(int) % h, (uv[:, 0] * wide).astype(int) % wide]
    keep = colour[:, 3] > 0.45
    return at[keep], colour[keep, :3]


def draw(at, colour, right, up, centre, half_w, half_h, w, h, deep):
    """Picture seen along right x up without perspective. Points farther back are darker: little light gets there."""
    s = 2
    towards = np.cross(right, up)
    q = at - centre
    x, y, z = q @ right, q @ up, q @ towards
    i, j = ((x / half_w + 1) / 2 * w * s).astype(int), ((1 - y / half_h) / 2 * h * s).astype(int)
    ok = (i >= 0) & (i < w * s) & (j >= 0) & (j < h * s)
    i, j, z, colour = i[ok], j[ok], z[ok], colour[ok]
    order = np.argsort(z, kind="stable")
    image, depth = np.zeros((h * s, w * s, 4), np.float32), np.full((h * s, w * s), -1e9, np.float32)
    image[j[order], i[order], :3], image[j[order], i[order], 3] = colour[order], 1
    depth[j[order], i[order]] = z[order]
    front = cv2.blur(cv2.dilate(np.where(depth > -1e8, depth, -1e3), np.ones((9 * s, 9 * s))), (9 * s, 9 * s))
    shade = np.clip(1 - (front - depth) / deep, 0.38, 1)
    image[..., :3] *= shade[..., None]
    # Close pin holes between the sampled points
    near = cv2.GaussianBlur(image, (3, 3), 0.8)
    hole = (image[..., 3] == 0) & (near[..., 3] > 0.45)
    image[hole] = np.dstack([near[..., :3] / np.maximum(near[..., 3:], 1e-3), np.ones_like(near[..., 3])])[hole]
    small = cv2.resize(image, (w, h), interpolation=cv2.INTER_AREA)
    small[..., :3] /= np.maximum(small[..., 3:], 1e-3)
    return small


def spread(image):
    """Fill the see-through part with nearby leaf colour, so that edges do not turn dark in the distance."""
    colour, alpha = image[..., :3] * image[..., 3:], image[..., 3]
    result, found = image[..., :3].copy(), alpha > 0.05
    for k in range(1, 9):
        a = cv2.GaussianBlur(alpha, (0, 0), 1.7 ** k)
        fill = cv2.GaussianBlur(colour, (0, 0), 1.7 ** k) / np.maximum(a, 1e-6)[..., None]
        use = ~found & (a > 1e-3)
        result[use], found = fill[use], found | use
    return np.dstack([result, alpha])


def save(name, image):
    cv2.imwrite(str(OUT / name), (np.clip(image, 0, 1) * 255 + 0.5).astype(np.uint8))


def simplify(parts, count):
    """Fewer triangles; texture coordinates come from the nearest point of the original."""
    at, uv, tri, first = [], [], [], 0
    for p in parts:
        at.append(p.at), uv.append(p.uv), tri.append(p.tri + first)
        first += len(p.at)
    at, uv, tri = np.vstack(at), np.vstack(uv), np.vstack(tri)
    tree = cKDTree(at)
    whole, index = np.unique(np.round(at, 4), axis=0, return_inverse=True)
    joined = index.reshape(-1)[tri]
    joined = joined[(joined[:, 0] != joined[:, 1]) & (joined[:, 1] != joined[:, 2]) & (joined[:, 0] != joined[:, 2])]
    fine, coarse = 1e-4 * np.ptp(whole, axis=0).max(), 0.2 * np.ptp(whole, axis=0).max()
    for _ in range(18 if len(joined) > count else 0):             # points that share a cell of a grid become one; find the grid
        cell = (fine * coarse) ** 0.5
        _, group = np.unique(np.floor(whole / cell).astype(np.int64), axis=0, return_inverse=True)
        group = group.reshape(-1)
        fewer = group[joined]
        fewer = fewer[(fewer[:, 0] != fewer[:, 1]) & (fewer[:, 1] != fewer[:, 2]) & (fewer[:, 0] != fewer[:, 2])]
        fewer = fewer[np.unique(np.sort(fewer, axis=1), axis=0, return_index=True)[1]]
        fine, coarse = (cell, coarse) if len(fewer) > count else (fine, cell)
        best = group, fewer
    if len(joined) > count:
        group, joined = best
        total = np.zeros((group.max() + 1, 3))
        np.add.at(total, group, whole)
        whole = (total / np.bincount(group)[:, None]).astype(np.float32)
    corners = whole[joined]
    n = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
    good = np.linalg.norm(n, axis=1) > 1e-10
    corners, joined, n = corners[good], joined[good], n[good]
    soft = np.zeros_like(whole)
    for k in range(3):
        np.add.at(soft, joined[:, k], n)
    soft /= np.maximum(np.linalg.norm(soft, axis=1, keepdims=True), 1e-12)
    t = uv[tree.query(corners.reshape(-1, 3))[1]].reshape(-1, 3, 2)
    span = np.ptp(t, axis=1).max(1)
    size = np.linalg.norm(corners - corners[:, :1], axis=2).max(1)
    usual = np.median(span / size)
    torn = span > 4 * usual * size + 0.02                        # corners on two sides of a seam
    along = np.stack([corners[..., 0] + corners[..., 2], corners[..., 1]], -1)
    t[torn] = t[torn][:, :1] + (along[torn] - along[torn][:, :1]) * usual
    return corners.reshape(-1, 3), soft[joined].reshape(-1, 3), t.reshape(-1, 2)


CELLS = 4                                                         # pictures of crown pieces, 4 x 4 of 512 pixels


def crown(leaves, twigs, number, wide):
    """Cards for the leaves: positions, normals, picture coordinates, shade; and the sheet of pictures."""
    at = points(leaves, 600_000)[0]
    centres = [(p, p.at[p.tri].mean(1)) for p in [leaves, *twigs]]
    some = at[rng.choice(len(at), 60_000)]
    middle, label = kmeans2(some, number, minit="++", seed=4)
    count = np.bincount(label, minlength=number)
    middle, count = middle[count > 12], count[count > 12]
    radius = np.median(cKDTree(middle).query(middle, 2)[0][:, 1]) * wide
    tree, heart = cKDTree(middle), np.median(at, axis=0)
    centre_y, tall = heart[1], np.ptp(at[:, 1])
    outer = np.linalg.norm((middle - heart) / np.maximum(np.percentile(np.abs(at - heart), 97, axis=0), 1e-3), axis=1)
    rank = np.argsort(-(count * (outer > 0.55)))[:6 * CELLS ** 2]
    chosen = rng.choice(rank, CELLS ** 2, replace=False)
    sheet = np.zeros((2048, 2048, 4), np.float32)
    for k, c in enumerate(chosen):
        out = middle[c] - heart
        out[1] *= 0.3
        out /= np.linalg.norm(out)
        right = np.cross([0, 1, 0], out)
        right /= np.linalg.norm(right)
        near, colour = [], []
        for p, centre in centres:
            d = np.linalg.norm(centre - middle[c], axis=1) / radius
            # A ragged outline: whole leaves go or stay
            cell = np.floor(centre * (14 / radius)).astype(np.int64)
            chance = ((cell @ np.array([73856093, 19349663, 83492791])) % 1009) / 1009
            inside = d < 0.66 + 0.34 * chance
            if inside.sum() > 3:
                a, b = points(Part(p.at, p.uv, p.tri[inside], p.picture), 900_000)
                near.append(a), colour.append(b)
        near, colour = np.vstack(near), np.vstack(colour)
        y, x = 512 * (k // CELLS), 512 * (k % CELLS)
        sheet[y:y + 512, x:x + 512] = draw(near, colour, right, np.cross(out, right), middle[c], radius, radius, 512, 512, radius * 1.1)
    corners, normals, uv, shade = [], [], [], []
    depth = np.clip(outer, 0, 1)
    for c, m in enumerate(middle):
        out = (m - heart) / np.array([1, 1.4, 1])
        out /= max(np.linalg.norm(out), 1e-3)
        flat = np.arctan2(out[0], out[2])
        for card in range(2):
            turn = flat + card * np.pi / 2 + rng.uniform(-0.5, 0.5)
            tilt, roll, size = rng.uniform(-0.45, 0.25), rng.uniform(-0.35, 0.35), radius * rng.uniform(0.9, 1.15)
            face = np.array([np.sin(turn) * np.cos(tilt), -np.sin(tilt), np.cos(turn) * np.cos(tilt)])
            right = np.cross([0, 1, 0], face)
            right /= np.linalg.norm(right)
            up = np.cross(face, right)
            right, up = right * np.cos(roll) + up * np.sin(roll), up * np.cos(roll) - right * np.sin(roll)
            cell, flip = rng.integers(CELLS ** 2), rng.choice([-1, 1])
            for a, b in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
                corners.append(m + size * (a * right + b * up))
                n = out + 0.45 * (a * right + b * up) + np.array([0, 0.35, 0])
                normals.append(n / np.linalg.norm(n))
                uv.append(((cell % CELLS + 0.5 + 0.496 * a * flip) / CELLS, 1 - (cell // CELLS + 0.5 - 0.496 * b) / CELLS))
                shade.append((0.52 + 0.53 * depth[c]) * (0.86 + 0.14 * (m[1] - centre_y) / tall * 2))
    n = len(corners) // 4
    tri = (np.arange(n)[:, None, None] * 4 + np.array([[0, 2, 1], [1, 2, 3]])).reshape(-1)
    return (np.array(corners), np.array(normals), np.array(uv), np.array(shade), tri), spread(sheet)


def picture_of(parts, w=512, h=1024):
    """The whole plant from the side; returns share of the picture it fills."""
    clouds = [points(p, 5_000_000 // len(parts)) for p in parts]
    at, colour = np.vstack([c[0] for c in clouds]), np.vstack([c[1] for c in clouds])
    low, high = 0.0, at[:, 1].max()
    middle = (at[:, 0].min() + at[:, 0].max()) / 2
    half = np.percentile(np.abs(at[:, 0] - middle), 99.9)
    scale = max(half * 2 / (w - 12), (high - low) / (h - 8))
    image = draw(at, colour, np.array([1.0, 0, 0]), np.array([0, 1.0, 0]), np.array([middle, low + scale * h / 2, 0]), scale * w / 2, scale * h / 2, w, h, half * 1.1)
    return image, 2 * half / scale / w, (high - low) / scale / h


def write(f, at, normal, uv, extra, tri):
    """Unity looks along +z with x to the right: z changes sign, and with it the order of the corners."""
    at, normal = np.array(at, np.float32) * [1, 1, -1], np.array(normal, np.float32) * [1, 1, -1]
    tri = np.array(tri).reshape(-1, 3)[:, [0, 2, 1]]
    f.write(struct.pack("<ii", len(at), tri.size))
    for a in (at, normal, uv, extra):
        f.write(np.asarray(a, "<f4").tobytes())
    f.write(tri.astype("<i4").tobytes())


def plant(job):
    """One plant: returns its bytes for Plants.bytes and its picture for the distance."""
    global rng
    k, name, asset, thing, alphas, leaf, thin, wood, number, wide, count, squeeze, sink = job
    rng = np.random.default_rng(100 + k)
    parts = load(asset, alphas)[thing]
    for p in parts.values():
        p.at = p.at * np.array([squeeze, 1, squeeze], np.float32)
    top = max(p.at[:, 1].max() for p in parts.values())
    for p in parts.values():                                      # a long bare trunk goes partly into the ground
        p.at = p.at - np.array([0, sink * top, 0], np.float32)
        p.tri = p.tri[p.at[p.tri][..., 1].max(1) > -0.02 * top]
    image, w, h = picture_of(list(parts.values()))
    cards, sheet = crown(parts[leaf], [parts[t] for t in thin], number, wide)
    save(f"Leaves{k}.png", sheet)
    trunk = simplify([parts[t] for t in wood], count)
    if k in (0, 3, 4, 5):                                         # the others share their bark with one of these
        save(f"Bark{k}.jpg", parts[wood[0]].picture[..., :3])
    f = io.BytesIO()
    at, normal, uv, shade, tri = cards
    tall = at[:, 1].max()
    f.write(struct.pack("<ff", w, h))
    write(f, at / tall, normal, uv, np.c_[shade, at[:, 1] / tall], tri)
    at, normal, uv = trunk
    write(f, at / tall, normal, uv * [1, -1] + [0, 1], np.c_[np.ones(len(at)), at[:, 1] / tall], np.arange(len(at)))
    print(f"{name}: {len(tri) // 6} cards, trunk {len(at) // 3} triangles, picture {w:.2f} x {h:.2f}", flush=True)
    return f.getvalue(), image


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    f, t, j, s = "fir_sapling_medium", "tree_small_02", "jacaranda_tree", "searsia_lucida"
    # name, asset, object, cut-outs, leaves, thin branches for the pictures, wood, cards, size of a card against their distance, triangles of the wood, squeeze, share in the ground
    jobs = [(f"Fir {c}", f, f"{f}_{c}_LOD0", {f + "_twigs": "twigs_alpha"}, f + "_twigs", [], [f + "_branches"], 420, 1.6, 1800, 1, 0.07) for c in "abc"]
    jobs += [("Broad a", t, t + "_LOD0", {t + "_leaves": "leaves_alpha"}, t + "_leaves", [t + "_branches"], [t + "_trunk", t + "_branches"], 420, 1.6, 5000, 1, 0.27),
             ("Broad b", j, j + "_LOD0", {j + "_leaves": "leaves_alpha"}, j + "_leaves", [j + "_branches"], [j + "_trunk"], 520, 1.6, 4000, 1, 0.05),
             ("Bush", s, s + "_a_LOD0", {s + "_leaves": "Alpha", s + "_twigs": "Alpha"}, s + "_leaves", [s + "_twigs"], [s], 190, 1.6, 1500, 1, 0.08),
             ("Poplar", t, t + "_LOD0", {t + "_leaves": "leaves_alpha"}, t + "_leaves", [t + "_branches"], [t + "_trunk"], 420, 1.6, 2500, 0.42, 0.4)]
    for asset in {q[1] for q in jobs}:
        load_first = next(q for q in jobs if q[1] == asset)
        fetch(asset, sorted(set(load_first[3].values())))
    with ProcessPoolExecutor(3) as pool:
        lawn = pool.submit(grass)
        done = list(pool.map(plant, [(k, *q) for k, q in enumerate(jobs)]))
        lawn.result()
    (OUT / "Plants.bytes").write_bytes(struct.pack("<i", len(jobs)) + b"".join(d[0] for d in done))
    save("Trees.png", spread(np.hstack([d[1] for d in done])))


def grass():
    """Three patches of grass with real blades, their picture for the distance, and stones."""
    blades = load("grass_medium_01", {"grass_medium_01": "Alpha"})
    stones = load("namaqualand_stones_01")
    with open(OUT / "Grass.bytes", "wb") as f:
        f.write(struct.pack("<i", 3))
        names = {n[len("grass_medium_01_"):-5]: next(iter(p.values())) for n, p in blades.items()}
        picture = next(iter(names.values())).picture
        patches = []
        for k in range(3):
            at, uv, tri, first = [], [], [], 0
            for n in ["tall_a", "tall_b", "tall_c"] + ["tiny_a", "tiny_c", "tiny_d", "tiny_e"] * 3:
                p = names[n]
                turn, size = rng.uniform(0, 6.28), rng.uniform(0.8, 1.35)
                a, b = np.cos(turn), np.sin(turn)
                off = rng.normal(0, 0.15, 2)
                q = p.at * size @ np.array([[a, 0, b], [0, 1, 0], [-b, 0, a]], np.float32) + np.array([off[0], 0, off[1]], np.float32)
                at.append(q), uv.append(p.uv), tri.append(p.tri + first)
                first += len(q)
            at, uv, tri = np.vstack(at), np.vstack(uv), np.vstack(tri)
            patches.append(Part(at, uv, tri, picture))
            normal = np.c_[at[:, 0], np.full(len(at), 0.45), at[:, 2]]
            normal /= np.linalg.norm(normal, axis=1, keepdims=True)
            write(f, at, normal, uv * [1, -1] + [0, 1], np.c_[0.55 + 0.45 * np.clip(at[:, 1] / 0.2, 0, 1), at[:, 1]], tri)
            print(f"grass patch {len(tri)} triangles, {at[:, 1].max():.2f} m high")
        save("Blades.png", spread(picture))
        sheet = np.zeros((512, 512, 4), np.float32)
        clouds = []
        for k in range(9):
            p, c = points(patches[k % 3], 350_000)
            turn = k * 2.1
            a, b = np.cos(turn), np.sin(turn)
            clouds.append((p @ np.array([[a, 0, b], [0, 1, 0], [-b, 0, a]]) + [rng.normal(0, 0.2), 0, rng.uniform(-0.2, 0.2)], c))
        at, colour = np.vstack([c[0] for c in clouds]), np.vstack([c[1] for c in clouds])
        high = np.percentile(at[:, 1], 99.8)
        shade = 0.55 + 0.45 * np.clip(at[:, 1:2] / 0.2, 0, 1)
        sheet = draw(at, colour * shade, np.array([1.0, 0, 0]), np.array([0, 1.0, 0]), np.array([0, high / 2, 0]), 0.62, high / 2, 512, 512, 0.6)
        save("Grass.png", spread(sheet))
        f.write(struct.pack("<f", high))
        f.write(struct.pack("<i", len(stones)))
        for parts in stones.values():
            p = next(iter(parts.values()))
            at, normal, uv = simplify([p], 160)
            at = at - [(at[:, 0].min() + at[:, 0].max()) / 2, at[:, 1].min(), (at[:, 2].min() + at[:, 2].max()) / 2]
            write(f, at / np.ptp(at[:, 0]), normal, uv * [1, -1] + [0, 1], np.ones((len(at), 2)), np.arange(len(at)))
        save("Stones.jpg", p.picture[..., :3])


if __name__ == "__main__":
    main()
