"""Make the textures of the D-100 scene from CC0 material by Poly Haven (polyhaven.com).

    py build_art.py <raw folder> <output folder> [sky road ground trees grass stubble]    missing raw files are downloaded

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


def trees():
    """Six trees side by side in one picture: three firs or pines, two broad-leaved, one bush."""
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
    w, h = 512, 1024
    sheet = np.zeros((h, 6 * w, 4), np.float32)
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
    steps = dict(sky=sky, road=road, ground=ground, trees=trees, grass=grass, stubble=stubble)
    for name in sys.argv[3:] or steps:
        steps[name]()
