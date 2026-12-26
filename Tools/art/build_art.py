"""Make the textures of the D-100 scene from CC0 material by Poly Haven (polyhaven.com).

    py build_art.py <raw folder> <output folder> [sky road ground trees grass stubble houses]    missing raw files are downloaded

Road, shoulder and field surfaces are blended from scanned textures; trees are cut out of Poly Haven's renders of
their tree models; grass blades are drawn here."""
import json
import math
import subprocess
import sys
from pathlib import Path

import cv2
import numpy as np

RAW, OUT = Path(sys.argv[1]), Path(sys.argv[2])
SKY = "kloofendal_48d_partly_cloudy_puresky"
LANE, INNER, OUTER = 3.5, 1.0, 2.0                  # m, as in HillRoad.cs
rng = np.random.default_rng(4)


def fetch(url, name):
    path = RAW / name
    if not path.exists():
        subprocess.run(["curl", "-sSf", "--retry", "4", "--retry-all-errors", "-m", "300", "-A", "road-model-script/1.0", "-o", str(path), url], check=True)
    return path


def scan(asset, kind, size="2k"):
    files = json.loads(fetch(f"https://api.polyhaven.com/files/{asset}", asset + ".json").read_text())
    path = fetch(files[kind][size]["jpg"]["url"], f"{asset}_{kind}.jpg")
    return cv2.imread(str(path)).astype(np.float32) / 255          # blue, green, red


def tile(image, width, height, across, along):
    """Repeat a texture a whole number of times over a picture."""
    small = cv2.resize(image, (width // across, height // along), interpolation=cv2.INTER_AREA)
    return cv2.resize(np.tile(small, (along, across, 1)), (width, height))


def noise(width, height, cells_x, cells_y):
    """Smooth random field, 0..1, that repeats at the edges."""
    grid = rng.random((cells_y, cells_x)).astype(np.float32)
    grid = np.pad(grid, 3, mode="wrap")
    big = cv2.resize(grid, None, fx=width / cells_x, fy=height / cells_y, interpolation=cv2.INTER_CUBIC)
    mx, my = round(3 * width / cells_x), round(3 * height / cells_y)
    return np.clip(big[my:my + height, mx:mx + width], 0, 1)


def grey(image, level, contrast=1.0, tint=(1.0, 1.0, 1.0)):
    g = image.mean(axis=2, keepdims=True)
    return np.clip((level + contrast * (g - g.mean())) * np.array(tint, np.float32), 0, 1)


def save(name, image):
    options = [cv2.IMWRITE_JPEG_QUALITY, 92] if name.endswith("jpg") else []
    cv2.imwrite(str(OUT / name), (np.clip(image, 0, 1) * 255 + 0.5).astype(np.uint8), options)


def road():
    """10 m across (inner edge left) by 12 m along with one 3 m dash. Smoothness goes into alpha."""
    n = 2048
    wide = 2 * LANE + INNER + OUTER
    x = (np.arange(n) + 0.5) / n * wide
    y = np.arange(n) / n * 12
    X, Y = np.meshgrid(x, y)
    a, b = tile(scan("asphalt_02", "Diffuse"), n, n, 3, 4), tile(scan("asphalt_track", "Diffuse"), n, n, 4, 5)
    na, nb = tile(scan("asphalt_02", "nor_gl"), n, n, 3, 4), tile(scan("asphalt_track", "nor_gl"), n, n, 4, 5)
    m = cv2.GaussianBlur(noise(n, n, 5, 6), (0, 0), 20)[..., None]
    m = np.clip((m - 0.35) * 3, 0, 1)
    colour = m * grey(a, 0.40, 0.75, (0.97, 1.0, 1.02)) + (1 - m) * grey(b, 0.37, 1.3, (0.98, 1.0, 1.01))
    normal = m * na + (1 - m) * nb
    colour *= (0.93 + 0.14 * noise(n, n, 3, 3))[..., None]

    track = np.zeros((n, n), np.float32)                      # tyres polish and darken two bands per lane
    for lane in (0.5, 1.5):
        for wheel in (-0.8, 0.8):
            track += np.exp(-((X - INNER - lane * LANE - wheel) / 0.33) ** 2)
    oil = sum(np.exp(-((X - INNER - lane * LANE) / 0.22) ** 2) for lane in (0.5, 1.5)) * noise(n, n, 6, 5)
    colour *= (1 - 0.14 * track - 0.12 * oil)[..., None]
    shoulder = np.clip((X - INNER - 2 * LANE - 0.1) / 0.3, 0, 1)
    dust = np.clip(shoulder * (0.25 + 0.5 * noise(n, n, 7, 5)) + np.exp(-X / 0.35) * 0.6, 0, 1)[..., None]
    colour = colour * (1 - 0.4 * dust) + 0.4 * dust * np.array([0.36, 0.43, 0.47])

    def band(centre):
        return np.clip((0.075 - np.abs(X - centre)) / 0.006 + 0.5, 0, 1)
    dash = band(INNER + LANE) * np.clip(np.minimum(Y - 1, 4 - Y) / 0.01 + 0.5, 0, 1)
    paint = np.maximum.reduce([band(INNER), band(INNER + 2 * LANE), dash])
    grit = a.mean(axis=2)
    worn = np.clip(0.95 + 2.2 * (grit - grit.mean()) - 0.55 * np.clip(noise(n, n, 40, 48) - 0.55, 0, 1) * 2, 0.15, 1)
    paint = (paint * worn)[..., None]
    colour = colour * (1 - paint) + paint * np.array([0.80, 0.83, 0.84])
    normal = normal * (1 - 0.6 * paint) + 0.6 * paint * np.array([1.0, 0.5, 0.5])
    smooth = 0.20 + 0.13 * track + 0.10 * oil + 0.12 * paint[..., 0] - 0.08 * dust[..., 0]
    save("Road.png", np.dstack([colour, smooth]))
    save("RoadNormal.png", normal)


def ground():
    n = 1024
    # Ripe or cut grain: the straw pattern of a forest floor, coloured like straw
    straw = tile(scan("forrest_ground_01", "Diffuse"), n, n, 1, 1)
    g = straw.mean(axis=2)
    g = np.clip(0.5 + 1.5 * (g - cv2.GaussianBlur(g, (0, 0), 60, borderType=cv2.BORDER_REFLECT)), 0, 1)
    dark, light = np.array([0.16, 0.30, 0.40]), np.array([0.50, 0.74, 0.88])
    save("Field.jpg", dark + g[..., None] * (light - dark))
    save("FieldNormal.png", tile(scan("forrest_ground_01", "nor_gl"), n, n, 1, 1))
    meadow = tile(scan("aerial_grass_rock", "Diffuse"), n, n, 1, 1)
    pale = meadow.mean(axis=2, keepdims=True) * np.array([0.72, 1.06, 1.12])
    save("Meadow.jpg", np.clip((0.35 * meadow + 0.65 * pale) * 1.25, 0, 1))
    save("MeadowNormal.png", tile(scan("aerial_grass_rock", "nor_gl"), n, n, 1, 1))
    gravel = tile(scan("gravelly_sand", "Diffuse"), n, n, 1, 1)
    save("Gravel.jpg", 0.92 * grey(gravel, 0.47, 1.0, (0.86, 0.98, 1.05)) + 0.08 * gravel)
    save("GravelNormal.png", tile(scan("gravelly_sand", "nor_gl"), n, n, 1, 1))


def spread_colour(image):
    """Fill the transparent part with the nearest leaf colour, so that edges do not turn dark in the distance."""
    colour, alpha = image[..., :3], image[..., 3:]
    out, weight = colour * alpha, alpha.copy()
    result, found = out.copy(), alpha.copy()
    for k in range(1, 8):
        s = 2.0 ** k
        o, w = cv2.GaussianBlur(out, (0, 0), s), cv2.GaussianBlur(weight, (0, 0), s)[..., None]
        fill = o / np.maximum(w, 1e-5)
        use = (found < 0.02) & (w > 1e-4)
        result = np.where(use, fill * 1.0, result)
        found = np.where(use, 1.0, found)
    solid = np.where(alpha > 0.02, colour, result)
    return np.dstack([solid, alpha])


def poplar(tree):
    """A tall narrow crown, put together from pieces of a broad-leaved one."""
    crown = tree[:int(tree.shape[0] * 0.5)]
    out = np.zeros((1400, 420, 4), np.float32)
    cv2.line(out, (210, 1399), (210, 500), (0.16, 0.20, 0.24, 1.0), 16, cv2.LINE_AA)
    for k in range(170):
        t = 1 - k / 170                               # from the bottom up, so that upper leaves lie in front
        half = 135 * math.sin(math.pi * min(1, (1 - t) * 0.93 + 0.07)) ** 0.6
        size = int(rng.uniform(70, 130))
        a, b = rng.integers(0, crown.shape[0] - 170), rng.integers(crown.shape[1] // 4, 3 * crown.shape[1] // 4 - 170)
        piece = cv2.resize(crown[a:a + 170, b:b + 170], (size, size), interpolation=cv2.INTER_AREA)
        yy, xx = np.mgrid[-1:1:size * 1j, -1:1:size * 1j]
        piece[..., 3] *= np.clip((1 - np.hypot(xx, yy)) * 3, 0, 1)
        x = int(210 + rng.uniform(-0.75, 0.75) * half - size / 2)
        y = int(20 + 1080 * t + rng.uniform(-20, 20))
        x, y = min(max(x, 0), 420 - size), min(max(y, 0), 1400 - size)
        shade = 0.62 + 0.5 * rng.random()
        cell, m = out[y:y + size, x:x + size], piece[..., 3:]
        cell[..., :3] = cell[..., :3] * (1 - m) + piece[..., :3] * shade * m
        cell[..., 3:] = np.maximum(cell[..., 3:], m)
    return out


def trees():
    """Trees side by side in one picture: three firs or pines, two broad-leaved, a bush and a poplar."""
    def render(name):
        path = fetch(f"https://cdn.polyhaven.com/asset_img/primary/{name}.png?height=1400", name + "_render.png")
        return cv2.imread(str(path), cv2.IMREAD_UNCHANGED).astype(np.float32) / 255

    def pieces(image, count):
        columns = (image[..., 3] > 0.1).sum(axis=0) > 0
        count_, labels, stats, _ = cv2.connectedComponentsWithStats((cv2.dilate(image[..., 3], np.ones((9, 9))) > 0.1).astype(np.uint8))
        best = sorted(range(1, count_), key=lambda k: -stats[k, 4])[:count]
        for k in sorted(best, key=lambda k: stats[k, 0]):
            x, y, w, h = stats[k, :4]
            cut = image[y:y + h, x:x + w].copy()
            cut[..., 3] *= labels[y:y + h, x:x + w] == k
            yield cut
    cuts = list(pieces(render("fir_tree_01"), 2)) + [c[:, :int(c.shape[1] * 0.36)] for c in pieces(render("pine_tree_01"), 1)]
    cuts += [c for name in ("island_tree_01", "island_tree_02") for c in pieces(render(name), 1)]
    bush = cuts[3][:int(cuts[3].shape[0] * 0.62)].copy()      # the crown alone
    cuts.append(bush)
    cuts.append(poplar(cuts[3]))
    w, h = 512, 1024
    sheet = np.zeros((h, len(cuts) * w, 4), np.float32)
    shape = []
    for k, cut in enumerate(cuts):
        scale = min((w - 24) / cut.shape[1], (h - 12) / cut.shape[0])
        small = cv2.resize(cut, None, fx=scale, fy=scale, interpolation=cv2.INTER_AREA)
        b, a = small.shape[:2]
        x = k * w + (w - a) // 2
        sheet[h - b:h, x:x + a] = small
        shape.append((a / w, b / h))
    print("tree cards, share of width and height used:", [(round(a, 3), round(b, 3)) for a, b in shape])
    sheet[..., :3] = np.clip(sheet[..., :3] * 1.25, 0, 1)
    save("Trees.png", spread_colour(sheet))


def grass():
    """A clump of dry grass, 1 m wide and 1 m high: tall in the middle, thin and low towards the sides."""
    n, big = 512, 2048
    picture = np.zeros((big, big, 4), np.float32)
    for k in range(260):
        side = np.clip(rng.normal(0, 0.17), -0.42, 0.42)
        x0 = (0.5 + side) * big
        tall = rng.uniform(0.35, 0.97) * big * math.exp(-(side / 0.27) ** 2)
        lean = (rng.normal(0, 0.10) + 0.35 * side) * big * tall / big
        depth = k / 260
        base = np.array([0.42, 0.60, 0.68]) if rng.random() < 0.72 else np.array([0.30, 0.50, 0.49])
        colour = base * rng.uniform(0.85, 1.12) * (0.72 + 0.35 * depth)
        t = np.linspace(0, 1, 24)
        x, y = x0 + lean * t ** 2, big - 1 - tall * t
        wide = rng.uniform(4, 9) * (1 - 0.85 * t)
        shape = np.r_[np.c_[x - wide, y], np.c_[x + wide, y][::-1]].astype(np.int32)
        cv2.fillPoly(picture, [shape], (*colour.tolist(), 1.0), cv2.LINE_AA)
        if rng.random() < 0.35 and tall > 0.4 * big:
            angle = math.degrees(math.atan2(lean * 2, tall))
            cv2.ellipse(picture, (int(x[-1]), int(y[-1])), (9, 42), angle, 0, 360, (*(np.array([0.48, 0.67, 0.76]) * (0.8 + 0.3 * depth)).tolist(), 1.0), -1, cv2.LINE_AA)
    small = cv2.resize(picture, (n, n), interpolation=cv2.INTER_AREA)
    small[..., :3] /= np.maximum(small[..., 3:], 1e-3)
    small[..., :3] *= (0.78 + 0.22 * np.linspace(1, 0, n)[:, None])[..., None]
    save("Grass.png", spread_colour(np.clip(small, 0, 1)))


def stubble():
    """40 m of field seen from afar: rows of the drill, tyre tracks, thin and dense patches, weeds."""
    n = 1024
    y, x = np.mgrid[0:n, 0:n] / n
    wobble = 0.004 * np.sin(2 * np.pi * (y * 2 + 0.3)) + 0.003 * np.sin(2 * np.pi * y * 5)
    rows = 0.5 + 0.5 * np.sin(2 * np.pi * 66 * (x + wobble))
    tracks = sum(np.exp(-((((x + wobble) * 3) % 1 - c) / 0.018) ** 2) for c in (0.44, 0.56))
    patch, fine = noise(n, n, 6, 6), noise(n, n, 150, 150)
    mid = noise(n, n, 34, 26)
    tone = 0.56 + 0.10 * (rows - 0.5) * (0.4 + patch) + 0.22 * (patch - 0.5) + 0.26 * (fine - 0.5) + 0.20 * (mid - 0.5) - 0.12 * tracks
    colour = tone[..., None] * np.array([0.60, 0.86, 1.0])
    weeds = np.clip((noise(n, n, 60, 60) - 0.70) * 6, 0, 1) * np.clip((patch - 0.35) * 3, 0, 1)
    colour = colour * (1 - 0.6 * weeds[..., None]) + 0.6 * weeds[..., None] * np.array([0.16, 0.33, 0.29])
    save("Stubble.jpg", colour)
    height = 0.25 * rows + 0.9 * fine + 0.7 * mid
    dx, dy = np.roll(height, -1, 1) - np.roll(height, 1, 1), np.roll(height, -1, 0) - np.roll(height, 1, 0)
    normal = np.dstack([np.ones_like(dx), dy * 2.2, -dx * 2.2])
    normal /= np.linalg.norm(normal, axis=2, keepdims=True)
    save("StubbleNormal.png", normal * 0.5 + 0.5)


def houses():
    """Eight wall pieces of 3.2 m by 2.9 m, four in a row, and two roof coverings."""
    w, h = 512, 464
    sheet = np.zeros((2 * h, 4 * w, 3), np.float32)

    def plaster(level=0.80):
        cloudy = 0.05 * (noise(w, h, 4, 4) - 0.5) + 0.06 * (noise(w, h, 90, 80) - 0.5)
        stain = 0.05 * noise(w, h, 24, 2) * np.linspace(0.3, 1.2, h)[:, None]
        return np.repeat((level + cloudy - stain)[..., None], 3, 2).astype(np.float32)

    def box(im, x0, y0, x1, y1, colour):
        cv2.rectangle(im, (x0, y0), (x1, y1), colour, -1)

    def window(im, x0, y0, x1, y1, panes=2, curtain=True):
        im[y0 - 14:y1 + 26, x0 - 14:x1 + 14] *= 0.93
        box(im, x0 - 9, y0 - 9, x1 + 9, y1 + 9, (0.90, 0.92, 0.92))
        step = (x1 - x0) // panes
        for p in range(panes):
            a, b = x0 + p * step + 5, x0 + (p + 1) * step - 5
            glass = np.linspace(0.30, 0.10, y1 - y0)[:, None, None] * np.array([1.0, 0.86, 0.72])
            im[y0:y1, a:b] = glass
            if curtain:
                fold = 0.5 + 0.10 * np.sin(np.arange(b - a) * 0.35)
                im[y0:y1, a:b] = im[y0:y1, a:b] * 0.6 + 0.4 * fold[None, :, None] * np.array([0.88, 0.95, 1.0])
        im[y0:y0 + 12, x0:x1] *= 0.45                 # shadow of the reveal
        box(im, x0 - 18, y1 + 9, x1 + 18, y1 + 20, (0.70, 0.72, 0.73))
        im[y1 + 20:y1 + 34, x0 - 14:x1 + 14] *= 0.78
    cells = [plaster() for _ in range(8)]
    window(cells[1], 150, 120, 362, 300)
    window(cells[2], 90, 110, 422, 310, 3)
    box(cells[3], 170, 90, 342, h, (0.16, 0.22, 0.32))
    box(cells[3], 190, 110, 322, 200, (0.22, 0.20, 0.18))
    box(cells[3], 130, h - 18, 382, h, (0.55, 0.57, 0.58))
    rib = 0.62 + 0.10 * np.sin(np.arange(w) * 2 * np.pi / 32)
    cells[4] = np.repeat(np.tile(rib, (h, 1))[..., None], 3, 2) * (0.92 + 0.12 * noise(w, h, 5, 5))[..., None]
    cells[5] = cells[4].copy()
    box(cells[5], 0, 70, w, 170, (0.20, 0.20, 0.19))
    for x in range(0, w, 64):
        box(cells[5], x, 70, x + 5, 170, (0.72, 0.73, 0.73))
    box(cells[6], 40, 110, 472, h, (0.33, 0.32, 0.30))
    for y in range(110, h, 26):
        cells[6][y:y + 4, 40:472] *= 0.6
    brick = np.zeros((h, w, 3), np.float32) + np.array([0.52, 0.56, 0.58])
    for row, y in enumerate(range(0, h, 29)):         # bare hollow brick with concrete posts
        for x in range(-(row % 2) * 32, w, 64):
            box(brick, x + 2, y + 2, x + 61, y + 26, tuple((np.array([0.24, 0.36, 0.62]) * rng.uniform(0.85, 1.12)).tolist()))
    brick[:, :46] = brick[:, -46:] = brick[:40] = np.array([0.58, 0.61, 0.62])
    cells[7] = brick * (0.9 + 0.2 * noise(w, h, 60, 50))[..., None]
    for k, cell in enumerate(cells):
        sheet[(k // 4) * h:(k // 4 + 1) * h, (k % 4) * w:(k % 4 + 1) * w] = cell
    save("Facade.png", sheet)

    n = 1024                                          # 3 m of tiles: 12 across, 8 rows
    y, x = np.mgrid[0:n, 0:n] / n
    along, down = (x * 12) % 1, (y * 8) % 1
    height = np.sin(np.pi * along) * 0.6 + down * 0.5
    each = rng.random((8, 12)).astype(np.float32)[(y * 8).astype(int), (x * 12).astype(int)]
    tone = (0.62 + 0.30 * np.sin(np.pi * along)) * (0.80 + 0.35 * each) * (0.45 + 0.55 * np.clip((1 - down) * 9, 0, 1)) * (0.85 + 0.3 * noise(n, n, 7, 7))
    save("RoofTile.jpg", tone[..., None] * np.array([0.25, 0.38, 0.72]))
    dx, dy = np.gradient(height, axis=1), np.gradient(height, axis=0)
    normal = np.dstack([np.ones_like(dx), dy * 60, -dx * 60])
    save("RoofTileNormal.png", normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5)
    rust = np.clip((noise(n, n, 9, 5) - 0.55) * 4, 0, 1)[..., None]
    metal = (0.62 + 0.12 * np.sin(x * 2 * np.pi * 24))[..., None] * np.array([1.0, 1.0, 0.98]) * (0.85 + 0.25 * noise(n, n, 6, 6))[..., None]
    save("RoofMetal.jpg", metal * (1 - 0.6 * rust) + 0.6 * rust * np.array([0.18, 0.28, 0.42]))


def sky():
    files = json.loads(fetch(f"https://api.polyhaven.com/files/{SKY}", SKY + ".json").read_text())
    path = fetch(files["hdri"]["4k"]["hdr"]["url"], SKY + "_4k.hdr")
    (OUT / "Sky.hdr").write_bytes(path.read_bytes())
    # For reflections: the same sky above sunlit dry ground, because the picture has sky below the horizon too
    small = cv2.resize(cv2.imread(str(path), cv2.IMREAD_UNCHANGED), (1024, 512), interpolation=cv2.INTER_AREA)
    down = np.clip((np.arange(512) - 254) / 6, 0, 1)[:, None, None]
    ground = np.array([0.13, 0.20, 0.25]) * (1 - 0.45 * np.clip((np.arange(512) - 256) / 256, 0, 1))[:, None, None]
    cv2.imwrite(str(OUT / "SkyAndGround.hdr"), (small * (1 - down) + ground * down).astype(np.float32))


if __name__ == "__main__":
    RAW.mkdir(parents=True, exist_ok=True)
    OUT.mkdir(parents=True, exist_ok=True)
    steps = dict(sky=sky, road=road, ground=ground, trees=trees, grass=grass, stubble=stubble, houses=houses)
    for name in sys.argv[3:] or steps:
        steps[name]()
