"""Make the textures of the D-100 scene from CC0 material by Poly Haven (polyhaven.com).

    py build_art.py <raw folder> <output folder> [sky skies road ground walls stubble houses]    missing raw files are downloaded

Road, shoulder, field and wall surfaces are blended from scanned textures. Plants: see build_plants.py."""
import json
import math
import subprocess
import sys
from pathlib import Path

import cv2
import numpy as np

RAW, OUT = Path(sys.argv[1]), Path(sys.argv[2])
SKY = "sunflowers_puresky"
UNITY_NORTH = 180                                   # degrees from the left edge of the picture to north
LATER = dict(Dawn=("belfast_sunset_puresky", 98), Night=("qwantani_moon_noon_puresky", 150))      # name: sky, way to its brightest spot in degrees from north
SKY_TURN = 94                                       # degrees clockwise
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


def asphalt():
    """Plain asphalt, coarse and fine; the shader Rosel/Worn puts marks, repairs and paint on it."""
    n = 2048
    for name, asset, contrast in (("AsphaltOld", "asphalt_02", 1.0), ("AsphaltNew", "asphalt_track", 1.2)):
        save(name + ".jpg", grey(tile(scan(asset, "Diffuse"), n, n, 1, 1), 0.40, contrast, (0.97, 1.0, 1.02)))
        save(name + "Normal.png", tile(scan(asset, "nor_gl"), n, n, 1, 1))


def ground():
    n = 1024
    # Ripe or cut grain: the straw pattern of a forest floor, coloured like straw
    straw = tile(scan("forrest_ground_01", "Diffuse"), n, n, 1, 1)
    g = straw.mean(axis=2)
    g = np.clip(0.5 + 1.5 * (g - cv2.GaussianBlur(g, (0, 0), 60, borderType=cv2.BORDER_REFLECT)), 0, 1)
    dark, light = np.array([0.16, 0.30, 0.40]), np.array([0.50, 0.74, 0.88])
    save("Field.jpg", dark + g[..., None] * (light - dark))
    save("FieldNormal.png", tile(scan("forrest_ground_01", "nor_gl"), n, n, 1, 1))
    # Early summer meadow: leafy grass, a little thinner here and there. No bare spots: seen repeated on a slope they look like blots
    n = 2048
    lush, thin = tile(scan("leafy_grass", "Diffuse"), n, n, 2, 2), tile(scan("grass_path_2", "Diffuse"), n, n, 2, 2)
    m = np.clip((cv2.GaussianBlur(noise(n, n, 23, 23), (0, 0), 9) - 0.55) * 1.5, 0, 0.22)[..., None]
    g = lush.mean(axis=2, keepdims=True)
    green = 0.35 * lush + 0.65 * g * np.array([0.52, 1.22, 0.98])
    save("Meadow.jpg", np.clip((green * (1 - m) + 0.95 * thin * m) * 1.15, 0, 1))
    save("MeadowNormal.png", tile(scan("leafy_grass", "nor_gl"), n, n, 2, 2) * (1 - m) + tile(scan("grass_path_2", "nor_gl"), n, n, 2, 2) * m)
    n = 1024
    gravel = tile(scan("gravelly_sand", "Diffuse"), n, n, 1, 1)
    save("Gravel.jpg", 0.92 * grey(gravel, 0.47, 1.0, (0.86, 0.98, 1.05)) + 0.08 * gravel)
    save("GravelNormal.png", tile(scan("gravelly_sand", "nor_gl"), n, n, 1, 1))


def walls():
    """Rubble wall of pale limestone, and weathered concrete."""
    stone = scan("rock_wall_12", "Diffuse")
    g = cv2.GaussianBlur(stone.mean(axis=2).astype(np.float32), (0, 0), 2)
    # The scan shows dark stones in pale mortar; along this road it is the other way round
    low, high = np.percentile(g, (20, 85))
    face = np.clip((high - 0.12 * (high - low) - g) / (0.35 * (high - low)), 0, 1)[..., None]
    broad = cv2.GaussianBlur(stone.mean(axis=2).astype(np.float32), (0, 0), 40)[..., None]
    pale = 0.78 * (0.55 + 0.45 * stone / stone.mean(axis=2, keepdims=True)) * (0.45 + 0.55 * stone.mean(axis=2, keepdims=True) / low) * (broad / broad.mean()) ** 0.7
    save("StoneWall.jpg", np.clip(pale * face + 1.0 * stone * (1 - face), 0, 0.9))
    save("StoneWallNormal.png", scan("rock_wall_12", "nor_gl"))
    save("Concrete.jpg", grey(scan("concrete_wall_008", "Diffuse"), 0.60, 1.2, (0.94, 0.99, 1.0)))
    save("ConcreteNormal.png", scan("concrete_wall_008", "nor_gl"))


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

    n = 2048
    for name, asset in (("RoofTile", "roof_tiles"), ("RoofTileOld", "clay_roof_tiles_02"), ("Planks", "weathered_brown_planks"), ("Plaster", "painted_plaster_wall")):
        colour = tile(scan(asset, "Diffuse"), n, n, 1, 1)
        save(name + ".jpg", np.clip(colour * (0.62 / colour.mean()), 0, 1) if name in ("RoofTile", "Planks", "Plaster") else colour)
        save(name + "Normal.png", tile(scan(asset, "nor_gl"), n, n, 1, 1))
    n = 1024
    save("Brick.jpg", tile(cells[7], n, n, 1, 1))
    sheeting()


def sheeting():
    """3 m of galvanised trapezoidal sheet, ribs upwards: 25 cm from rib to rib, sheets 1 m wide, a row of screws every 1.5 m."""
    n = 2048
    y, x = np.mgrid[0:n, 0:n] / n
    rib = (x * 12) % 1
    height = np.clip((0.5 - np.abs(rib - 0.5) - 0.22) / 0.07, 0, 1)                    # flat, flank, top
    joint = np.exp(-((((x * 3 + 0.04) % 1) - 0.04) * 1000 / 5) ** 2)
    lap = np.exp(-(((y * 2 + 0.05) % 1 - 0.05) * 1500 / 7) ** 2)
    screw = ((np.hypot((rib - 0.5) * 250, ((y * 2 + 0.5) % 1 - 0.5) * 1500) < 9)).astype(np.float32)
    streak = 0.6 * noise(n, n, 190, 5) + 0.4 * noise(n, n, 60, 3)                        # rain runs down the sheet
    cloud, grain = noise(n, n, 5, 5), noise(n, n, 700, 700)
    sheet = np.repeat(rng.random(3), [n // 3, n // 3, n - 2 * (n // 3)])[None, :]        # no two sheets from the same batch
    tone = 0.60 + 0.06 * (sheet - 0.5) + 0.12 * (streak - 0.5) + 0.08 * (cloud - 0.5) + 0.04 * (grain - 0.5) - 0.05 * (1 - height) - 0.22 * joint - 0.16 * lap - 0.2 * screw
    below = (y * 2 + 0.5) % 1                                                              # rust runs from a few of the screws
    chosen = np.repeat((rng.random((2, 12)) < 0.35).astype(np.float32), n // 2, 0)
    chosen = chosen[:, np.minimum((x[0] * 12).astype(int), 11)]
    rust = chosen * np.exp(-((rib - 0.5) * 250 / 11) ** 2) * np.exp(-((below - 0.5) % 1) * 9) * (0.4 + 0.6 * streak) + 0.35 * np.clip(noise(n, n, 40, 8) - 0.78, 0, 1) * 4
    rust = np.clip(rust * 0.6, 0, 0.55)[..., None]
    save("RoofMetal.jpg", tone[..., None] * np.array([1.02, 1.0, 0.97]) * (1 - rust) + rust * np.array([0.20, 0.31, 0.45]))
    h = cv2.GaussianBlur((height * 30 - 3 * joint - 2 * lap + 3 * screw + 0.15 * grain).astype(np.float32), (0, 0), 1.2, borderType=cv2.BORDER_REPLICATE)
    mm = 3000 / n
    dx, dy = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / (2 * mm), (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / (2 * mm)
    normal = np.dstack([np.ones_like(dx), dy, -dx])
    normal /= np.linalg.norm(normal, axis=2, keepdims=True)
    save("RoofMetalNormal.png", normal * 0.5 + 0.5)


def sky():
    files = json.loads(fetch(f"https://api.polyhaven.com/files/{SKY}", SKY + ".json").read_text())
    path = fetch(files["hdri"]["8k"]["hdr"]["url"], SKY + "_8k.hdr")
    whole = cv2.imread(str(path), cv2.IMREAD_UNCHANGED)
    # Turned so that the sun stands in the south-east, as in the morning: ahead of a driver heading for Gerede, to the right
    whole = np.roll(whole, round(SKY_TURN / 360 * whole.shape[1]), axis=1)
    g = whole.mean(axis=2, keepdims=True)
    whole = np.maximum(g + 1.35 * (whole - g), 0).astype(np.float32)        # a deeper blue, as a camera shows it
    cv2.imwrite(str(OUT / "Sky.hdr"), cv2.resize(whole, (6144, 3072), interpolation=cv2.INTER_AREA))
    # For reflections: the same sky above sunlit dry ground, because the picture has sky below the horizon too
    small = cv2.resize(whole, (1024, 512), interpolation=cv2.INTER_AREA)
    down = np.clip((np.arange(512) - 254) / 6, 0, 1)[:, None, None]
    ground = np.array([0.13, 0.20, 0.25]) * (1 - 0.45 * np.clip((np.arange(512) - 256) / 256, 0, 1))[:, None, None]
    cv2.imwrite(str(OUT / "SkyAndGround.hdr"), (small * (1 - down) + ground * down).astype(np.float32))


def skies():
    """Skies of the early morning and the night, their sun or moon turned to where it belongs, and what surfaces mirror of them."""
    for name, (asset, way) in LATER.items():
        files = json.loads(fetch(f"https://api.polyhaven.com/files/{asset}", asset + ".json").read_text())
        whole = cv2.imread(str(fetch(files["hdri"]["4k"]["hdr"]["url"], asset + "_4k.hdr")), cv2.IMREAD_UNCHANGED).astype(np.float32)
        high, wide = whole.shape[:2]
        soft = cv2.GaussianBlur(whole.mean(axis=2)[:high // 2], (0, 0), 6)
        row, column = np.unravel_index(np.argmax(soft), soft.shape)
        whole = np.roll(whole, round(((way + UNITY_NORTH) / 360 % 1) * wide) - column, axis=1)
        print(f"{name}: brightest {90 - 180 * row / high:.0f} deg high, upper sky {whole[:high * 2 // 5].mean(axis=(0, 1))[::-1].round(4)}")
        cv2.imwrite(str(OUT / f"Sky{name}.hdr"), whole)
        small = cv2.resize(whole, (1024, 512), interpolation=cv2.INTER_AREA)
        down = np.clip((np.arange(512) - 254) / 6, 0, 1)[:, None, None]
        ground = np.array([0.13, 0.20, 0.25]) * 0.5 * small[200:254].mean(axis=(0, 1))
        cv2.imwrite(str(OUT / f"SkyAndGround{name}.hdr"), (small * (1 - down) + ground * down).astype(np.float32))


if __name__ == "__main__":
    RAW.mkdir(parents=True, exist_ok=True)
    OUT.mkdir(parents=True, exist_ok=True)
    steps = dict(sky=sky, skies=skies, asphalt=asphalt, road=road, ground=ground, walls=walls, stubble=stubble, houses=houses)
    for name in sys.argv[3:] or steps:
        steps[name]()
