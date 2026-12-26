"""Colour and cover of the land from the satellite pictures, and the forest on the hills that can be seen from the road.

The pictures (Sentinel-2, 10 m per pixel) give the parcels, their brightness and how green they are. Estimated: the colours of early
summer put on them, the sharp edges, the direction of the rows, and the single trees of the far forest (the wood itself is real)."""
import struct

import cv2
import numpy as np

SOIL, STRAW, DRY, GREEN, WOOD = (np.array(c, np.float32) for c in
                                 ((0.47, 0.38, 0.28), (0.66, 0.59, 0.38), (0.50, 0.49, 0.29), (0.36, 0.38, 0.22), (0.15, 0.20, 0.12)))


def cover(picture, metres):
    """Colour (RGB 0..1) and masks (forest, tilled, row direction) for a picture whose pixels are this large (m)."""
    size = picture.shape[1], picture.shape[0]
    native = cv2.resize(picture, None, fx=metres / 10, fy=metres / 10, interpolation=cv2.INTER_AREA) if metres < 10 else picture
    flat = cv2.pyrMeanShiftFiltering(native, 5, 9)                                   # even colour within a parcel
    flat = cv2.resize(flat, size, interpolation=cv2.INTER_CUBIC)
    if metres < 10:                                                                 # edges sharp again after enlarging
        flat = cv2.pyrMeanShiftFiltering(cv2.medianBlur(flat, 9), 7, 7)
    c = flat[..., ::-1].astype(np.float32) / 255
    r, g, b = c[..., 0], c[..., 1], c[..., 2]
    light = c.mean(axis=2)
    leafy = (g - r) / (light + 0.05)
    smooth = lambda v, lo, hi: np.clip((v - lo) / (hi - lo), 0, 1) ** 2 * (3 - 2 * np.clip((v - lo) / (hi - lo), 0, 1))  # noqa: E731
    wood = smooth(leafy, 0.04, 0.16) * smooth(-light, -0.24, -0.17)
    lake = cv2.morphologyEx(((b > 0.70 * g) & (g > 1.6 * r) & (light > 0.13) & (light < 0.24)).astype(np.uint8), cv2.MORPH_OPEN, np.ones((9, 9), np.uint8))
    lake = cv2.GaussianBlur(cv2.dilate(lake, np.ones((5, 5), np.uint8)).astype(np.float32), (0, 0), 1)
    wood = wood * (1 - lake)
    bare = smooth(light, 0.52, 0.70)                                                # quarries, yards, roofs keep their colour
    red = smooth(-leafy, 0.03, 0.30)                                                # ploughed or dry, against grown
    # Neighbouring parcels of nearly the same colour get different crops
    pick = np.sin(37 * r + 91 * g) * 0.5 + 0.5
    field = STRAW * pick[..., None] + SOIL * (1 - pick[..., None])
    ground = GREEN * (1 - red[..., None]) + (0.45 * field + 0.55 * DRY) * red[..., None]
    ground = ground * np.clip(light / cv2.GaussianBlur(light, (0, 0), 600 / metres), 0.62, 1.6)[..., None] ** 0.9
    ground = ground * 0.80 + 0.20 * c / np.maximum(light[..., None], 0.05) * ground.mean(axis=2, keepdims=True)
    out = ground * (1 - wood[..., None]) + WOOD * wood[..., None]
    out = out * (1 - bare[..., None]) + 0.9 * c * bare[..., None]
    out = out * (1 - lake[..., None]) + np.array([0.20, 0.27, 0.30], np.float32) * lake[..., None]
    # Rows run along the longer edges of the parcels
    grey = cv2.GaussianBlur(cv2.cvtColor(flat, cv2.COLOR_BGR2GRAY).astype(np.float32), (0, 0), 15 / metres + 0.5)
    gx, gy = cv2.Sobel(grey, cv2.CV_32F, 1, 0), cv2.Sobel(grey, cv2.CV_32F, 0, 1)
    blur = lambda v: cv2.GaussianBlur(v, (0, 0), 90 / metres)  # noqa: E731
    turn = 0.5 * np.arctan2(2 * blur(gx * gy), blur(gx * gx) - blur(gy * gy))        # direction across the rows, picture axes
    turn = np.round((turn / np.pi % 1) * 12) / 12 % 1
    return np.clip(out, 0, 1), np.dstack([wood, red * (1 - wood) * (1 - bare), turn])


def height_grid(dem, box, cell):
    x, z = np.arange(box[0], box[2] + 1, cell), np.arange(box[1], box[3] + 1, cell)
    return dem(*np.meshgrid(x, z))


def seen(ground, box, cell, points, tops, eyes):
    """Can the top of a tree at these points be seen from one of the eyes (x, z, height)?"""
    found = np.zeros(len(points), bool)
    for eye in eyes:
        rest = np.nonzero(~found)[0]
        way = points[rest] - eye[:2]
        clear = np.ones(len(rest), bool)
        for t in np.linspace(0.03, 0.985, 60):
            p = eye[:2] + way * t
            i, j = ((p[:, 1] - box[1]) / cell).astype(int), ((p[:, 0] - box[0]) / cell).astype(int)
            clear &= ground[i, j] < eye[2] + (tops[rest] - eye[2]) * t + 2
        found[rest[clear]] = True
    return found


def build(raw, out, near, far, dem, line, height, settled=()):
    masks = {}
    for name, box in (("near", near), ("far", far)):
        picture = cv2.imread(str(raw / f"{name}.jpg"))
        colour, mask = cover(picture, (box[2] - box[0]) / picture.shape[1])
        # Between houses: trodden earth, gravel and yards with some grass (places from the map, colours estimated)
        metres = (box[2] - box[0]) / picture.shape[1]
        yards = np.zeros(colour.shape[:2], np.float32)
        for outline, industrial in settled:
            cv2.fillPoly(yards, [np.round((outline - [box[0], box[3]]) / [metres, -(box[3] - box[1]) / picture.shape[0]]).astype(np.int32)], 0.85 if industrial else 0.62)
        blots = cv2.resize(np.random.default_rng(5).random((colour.shape[0] // 6 + 2, colour.shape[1] // 6 + 2)).astype(np.float32), colour.shape[1::-1], interpolation=cv2.INTER_CUBIC)
        yards = (cv2.GaussianBlur(yards, (0, 0), 8 / metres) * np.clip(0.45 + 0.9 * blots, 0, 1.1) * (1 - 0.7 * mask[..., 0]))[..., None]
        colour = colour * (1 - yards) + np.array([0.50, 0.46, 0.40], np.float32) * yards
        mask[..., 1] *= 1 - np.minimum(1, 1.5 * yards[..., 0])                      # no rows of crops there
        # Paved or trodden ground in and around the built-up land: where the satellite sees grey or brown instead of green
        around = cv2.GaussianBlur(cv2.dilate((yards[..., 0] > 0.05).astype(np.uint8), np.ones((2 * int(70 / metres) + 1,) * 2, np.uint8)).astype(np.float32), (0, 0), 12 / metres)
        seen_ = cv2.GaussianBlur(picture, (0, 0), 4 / metres)[..., ::-1].astype(np.float32) / 255
        light = seen_.mean(axis=2)
        ramp = lambda v, lo, hi: np.clip((v - lo) / (hi - lo), 0, 1)  # noqa: E731
        bare = around * ramp((seen_[..., 0] - seen_[..., 1]) / (light + 0.05), -0.02, 0.10) * ramp(light, 0.22, 0.36) * (1 - mask[..., 0])
        bare = np.clip(bare * (0.75 + 0.5 * blots), 0, 1)[..., None]
        brown = ramp((seen_[..., 0] - seen_[..., 2]) / (light + 0.05), 0.20, 0.75)[..., None]
        floor = np.array([0.49, 0.48, 0.46], np.float32) * (1 - brown) + np.array([0.52, 0.47, 0.40], np.float32) * brown
        colour = colour * (1 - bare) + floor * np.clip(0.75 + 0.6 * light, 0.8, 1.2)[..., None] * bare
        mask = np.dstack([mask, 1 - bare[..., 0]])                                   # fourth channel: 0 = no grass
        cv2.imwrite(str(out / f"{name}.jpg"), (colour[..., ::-1] * 255).round().astype(np.uint8), [cv2.IMWRITE_JPEG_QUALITY, 93])
        cv2.imwrite(str(out / f"{name}_cover.png"), (mask[..., [2, 1, 0, 3]] * 255).round().astype(np.uint8))
        masks[name] = mask[..., 0]

    random = np.random.default_rng(12)
    wood = masks["far"]
    rows, columns = wood.shape
    cell = 30.0
    ground = height_grid(dem, far, cell)
    step = 21.0
    x, z = np.meshgrid(np.arange(far[0] + 60, far[2] - 60, step), np.arange(far[1] + 60, far[3] - 60, step))
    p = np.c_[x.ravel(), z.ravel()] + random.uniform(-0.45, 0.45, (x.size, 2)) * step
    share = wood[((far[3] - p[:, 1]) / (far[3] - far[1]) * rows).astype(int), ((p[:, 0] - far[0]) / (far[2] - far[0]) * columns).astype(int)]
    outside = (p[:, 0] < near[0] + 5) | (p[:, 0] > near[2] - 5) | (p[:, 1] < near[1] + 5) | (p[:, 1] > near[3] - 5)
    away = np.sqrt(((p[:, None, 0] - line[None, ::60, 0]) ** 2 + (p[:, None, 1] - line[None, ::60, 1]) ** 2).min(axis=1))
    p = p[outside & (share > 0.45) & (away < 9000) & (random.uniform(size=len(p)) < np.clip(9000 / np.maximum(away, 1) - 1, 0.25, 1))]
    top = dem(*p.T) + 14
    # A little above the car, so that no tree is missing that shows up on a crest
    eyes = [(line[i, 0], line[i, 1], height[i] + 4) for i in range(0, len(line), 50)]
    p = p[seen(ground, far, cell, p, top, eyes)]
    away = np.sqrt(((p[:, None, 0] - line[None, ::60, 0]) ** 2 + (p[:, None, 1] - line[None, ::60, 1]) ** 2).min(axis=1))
    tall = random.uniform(13, 21, len(p)) * np.clip(away / 5000, 1, 1.5)            # fewer but larger far away
    north = p[:, 1] > 1000                                                          # firs on the northern range, more oaks and beeches elsewhere
    kind = np.where(random.uniform(size=len(p)) < np.where(north, 0.65, 0.35), random.integers(0, 3, len(p)), random.integers(3, 5, len(p)))
    with open(out / "farforest.bytes", "wb") as f:
        f.write(struct.pack("<i", len(p)) + np.c_[p, tall, kind].astype("<f4").tobytes())
    print(f"forest on the hills: {100 * wood.mean():.0f} % of the far picture, {len(p)} trees that can be seen from the road")
