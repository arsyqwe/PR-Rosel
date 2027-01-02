"""The second piece of the D-100: from the crossing of the first piece to the roundabout of Gerede, in the same coordinates, as a scene of its own.

    py build_d100.py <raw folder> ../../Assets/Gerede/Data --gerede [--download]

Only values that differ from the first piece stand here; apply() puts them into the other modules.
Noted by eye from street level pictures of 2026 up to the first crossroads of the town (x = 7150): rails, kerbs, lamps, planting, boards. Places are good
to about 30 m. East of it nothing was seen: kerbs and planting there are estimates."""
import sys

import numpy as np

from observed import BROAD, BUSH, FIR, KERB, NONE, PAINTED_KERB, STEEL

NEAR = (2400.0, -400.0, 10000.0, 3600.0)
FAR = (-7000.0, -7500.0, 19000.0, 10500.0)
EAST, WEST = (77513332, 181651570, 181651569), (133537483, 181651572, 181651573)
BENEATH = {181651627}                                  # passes below the bridge of the D-100; here it ends at the slope on both sides
X_FROM, X_TO = 2500.0, 9090.0
TOWN = (6900.0, 300.0, 9990.0, 2900.0)                # x0, z0, x1, z1: most streets are closed, as in Yeniçağa; also in GeredeBuilder.cs

EASTBOUND = [(-9999, STEEL), (2990, NONE), (3350, STEEL), (3560, NONE), (3740, STEEL), (3930, NONE), (4980, STEEL), (5180, NONE), (5540, STEEL), (5860, NONE),
             (6130, STEEL), (6830, NONE), (6950, KERB)]
WESTBOUND = [(-9999, STEEL), (4330, NONE), (6700, STEEL), (6830, NONE), (6950, KERB)]
MEDIAN = [(-9999, STEEL), (4330, PAINTED_KERB), (4640, KERB)]
GREEN = [(2600, 2980, 1, 4, (BROAD, .5, 4, 9), (BUSH, .5, 1.2, 3)), (2980, 3260, 1, 1.5, (BROAD, .8, 6, 11), (BUSH, .2, 1, 2)),
         (3260, 3950, 1, 1.5, (FIR, .5, 2, 5), (BUSH, .3, 1, 2.5), (BROAD, .2, 4, 7)), (4000, 4640, 1, .6, (BUSH, .7, 1, 2), (BROAD, .3, 4, 6)),
         (4700, 5300, 1, 1.2, (FIR, .6, 1.5, 4), (BUSH, .4, 1, 2)), (5400, 5800, 1, 2, (FIR, .3, 2, 4.5), (BUSH, .7, 1, 2.5)),
         (5300, 5550, -1, 2, (BUSH, .7, 1, 3), (FIR, .3, 2, 4)), (5550, 6000, -1, 5, (FIR, .85, 2, 5), (BUSH, .15, 1, 2)),
         (6000, 6650, -1, 3, (FIR, .8, 3, 7), (BUSH, .2, 1, 2)), (6350, 6520, 1, 3, (FIR, .8, 3, 6), (BUSH, .2, 1, 2)),
         (6650, 6820, -1, 2.5, (BROAD, .6, 5, 8), (FIR, .4, 3, 5)), (7000, 7200, -1, 2, (FIR, .5, 4, 9), (BROAD, .5, 4, 7)),
         (7250, 7600, 1, 1.5, (FIR, .5, 4, 9), (BROAD, .5, 4, 7))]
RED, BLUE, GREEN_, WHITE, YELLOW = (176, 24, 28), (22, 62, 130), (24, 104, 58), (232, 232, 228), (236, 186, 34)
BRANDS = {"ŞOK": (YELLOW, RED), "BİM": (RED, WHITE), "A101": ((0, 150, 170), WHITE), "MİGROS": ((240, 120, 20), WHITE)}
FLATS = 4                                              # beside the kinds of scenery.py
upper = lambda s: s.replace("i", "İ").replace("ı", "I").upper()  # noqa: E731


def centre(e, to_plane):
    return np.mean([to_plane(q["lon"], q["lat"]) for q in (e["geometry"] if "geometry" in e else [e])], axis=0)


def places(elements, to_plane):
    """Shops and offices of the map that have a name, as rows for town.py."""
    out = []
    for e in elements:
        t = e.get("tags", {})
        name = t.get("name")
        if not name or "building" in t and not ({"amenity", "office", "shop"} & t.keys()) or not ({"amenity", "office", "shop"} & t.keys()) or t.get("amenity") in (
                "place_of_worship", "fuel", "prison", "parking_space", "school", "college") or t.get("shop") == "tyres":
            continue
        x, z = centre(e, to_plane)
        if not (TOWN[0] < x < TOWN[2] and TOWN[1] < z < TOWN[3]) or any(p[2] == upper(name) and np.hypot(p[0] - x, p[1] - z) < 60 for p in out):
            continue
        back, ink = BRANDS.get(upper(name), (WHITE, RED) if t.get("amenity") in ("pharmacy", "hospital") else (WHITE, BLUE))
        out.append((x, z, upper(name), back, ink))
    return out


def outlines(elements, near, rows, to_plane):
    """Footprints: those of the map, and of the other source where the map has none. Yields outline and the kind the map gives."""
    import cv2
    taken = np.zeros((int(near[3] - near[1]) + 2000, int(near[2] - near[0]) + 2000), np.uint8)
    pixels = lambda p: np.round(p - [near[0] - 1000, near[1] - 1000]).astype(np.int32)  # noqa: E731
    for e in elements:
        kind = e.get("tags", {}).get("building")
        if not kind or "geometry" not in e or len(e["geometry"]) < 4 or kind == "roof":
            continue
        p = np.array([to_plane(q["lon"], q["lat"]) for q in e["geometry"]])[:-1]
        cv2.fillPoly(taken, [pixels(p)], 1)
        yield p, kind
    for p in rows:
        q = pixels(p) - pixels(p).min(axis=0)
        own = np.zeros((q[:, 1].max() + 1, q[:, 0].max() + 1), np.uint8)
        cv2.fillPoly(own, [q], 1)
        x, y = pixels(p).min(axis=0)
        if x >= 0 and y >= 0 and x + own.shape[1] <= taken.shape[1] and y + own.shape[0] <= taken.shape[0]:
            if (taken[y:y + own.shape[0], x:x + own.shape[1]] & own).sum() > 0.15 * own.sum():
                continue
        yield p, ""


def kind(middle, area, long, short, use, kind, tall, random):
    """What stands on a footprint and how high it is: the map tells works from houses, the storeys are an estimate."""
    from scenery import BARN, HOUSE, PAVED, SHED
    if use in ("industrial", "warehouse"):
        return (BARN, 6.5) if area > 200 else (SHED, 3.5)
    if not (PAVED[0] < middle[0] < PAVED[2] and PAVED[1] < middle[1] < PAVED[3]) or area < 38:
        return kind, tall
    return (FLATS, 2.9 * random.choice([3, 4, 5], p=[0.4, 0.4, 0.2])) if area > 260 else (HOUSE, tall)


def close(roads, through):
    """Only the main streets of the town can be driven: those the map gives a class above that of a residential street."""
    x0, z0, x1, z1 = TOWN
    out = []
    for (tarmac, flags, p), main in zip(roads, through):
        inside = ((p[:, 0] > x0) & (p[:, 0] < x1) & (p[:, 1] > z0) & (p[:, 1] < z1)).any()
        out.append([tarmac, flags | 2 if inside and not main else flags, p])
    print(f"{sum(f & 2 > 0 for _, f, _ in out)} of {len(out)} roads closed")
    return out


def draw_boards(path):
    """The boards seen at the entrance of Gerede, drawn anew with plain letters."""
    from PIL import Image, ImageDraw, ImageFont
    sheet = Image.new("RGB", (2048, 1536), (60, 60, 60))
    d = ImageDraw.Draw(sheet)
    font = lambda s: ImageFont.truetype("arialbd.ttf", s)  # noqa: E731
    blue, white, dark = (0, 72, 150), (250, 250, 250), (20, 20, 20)

    def text(x, y, t, size, ink=white):
        d.text((x, y), t, font=font(size), fill=ink, anchor="mm")

    def board(x, y, w, h=512):
        d.rectangle((x, y, x + w - 1, y + h - 1), fill=white)
        d.rounded_rectangle((x + 9, y + 9, x + w - 10, y + h - 10), 24, fill=blue)

    def arrow(x, y, turn, s=1.0, ink=white):
        a = np.radians(turn)
        shape = np.array([(0, -80), (45, -20), (16, -20), (16, 80), (-16, 80), (-16, -20), (-45, -20)]) * s
        d.polygon([(x + px * np.cos(a) - py * np.sin(a), y + px * np.sin(a) + py * np.cos(a)) for px, py in shape], fill=ink)
    board(0, 0, 640)                                                # bridge before the crossroads, three boards
    d.rectangle((90, 50, 550, 300), fill=white)
    text(320, 115, "Şehir", 96, dark)
    text(320, 225, "Merkezi", 96, dark)
    arrow(320, 405, -90)
    board(640, 0, 768)
    text(1024, 105, "Kızılcahamam", 92)
    text(1024, 220, "Ankara", 92)
    text(1024, 395, "D.100", 60)
    arrow(780, 395, 180)
    arrow(1268, 395, 180)
    board(1408, 0, 640)
    text(1728, 150, "Dörtdivan", 100)
    arrow(1728, 370, 45)
    board(0, 512, 640)                                              # announces the crossroads
    d.line((320, 760, 320, 990), fill=white, width=26)
    d.line((240, 850, 400, 850), fill=white, width=26)
    arrow(320, 735, 0, 0.6)
    text(320, 580, "Kızılcahamam", 62)
    text(320, 650, "Ankara", 62)
    d.rectangle((24, 800, 225, 905), fill=white)
    text(124, 828, "Şehir", 44, dark)
    text(124, 876, "Merkezi", 44, dark)
    text(515, 850, "Dörtdivan", 46)
    board(640, 512, 640, 256)
    text(960, 640, "GEREDE", 130)
    d.rectangle((640, 768, 1279, 1023), fill=(222, 222, 216))       # advertising, kind of business only
    text(960, 896, "HOTEL", 150, (150, 24, 30))
    d.rectangle((1280, 512, 1663, 1023), fill=white)
    d.polygon([(1350, 540), (1480, 540), (1620, 768), (1480, 996), (1350, 996), (1490, 768)], fill=(200, 24, 28))
    d.rectangle((1664, 512, 2047, 1023), fill=(250, 190, 10))
    for i in range(3):
        y = 560 + 150 * i
        d.polygon([(1680, y + 130), (1856, y), (2032, y + 130), (2032, y + 200), (1856, y + 70), (1680, y + 200)], fill=dark)
    d.rectangle((0, 1024, 767, 1535), fill=(236, 236, 232))
    d.ellipse((264, 1060, 504, 1300), fill=(200, 24, 28))
    text(384, 1180, "TP", 130)
    text(384, 1420, "TÜRKİYE PETROLLERİ", 62, dark)
    for k, (t, back, ink) in enumerate((("BELKIS SABANCI ÖĞRENCİ YURDU", (214, 196, 150), dark), ("YÜZME HAVUZU VE SPOR", white, (0, 90, 130)), ("GEREDE BELEDİYESİ", white, (22, 62, 130)))):
        d.rectangle((768, 1024 + 160 * k, 1791, 1183 + 160 * k), fill=back)
        text(1280, 1104 + 160 * k, t, 54 if k < 2 else 84, ink)
    d.rectangle((1792, 1024, 2047, 1279), fill=blue)
    arrow(1920, 1152, 135)
    sheet.save(path)


def links(line, half_gap):
    """The last metres of both carriageways, from where the line of the D-100 ends to the roundabout (points of the map)."""
    a = line[-1] - line[-4]
    right = np.array([a[1], -a[0]]) / np.hypot(*a) * (half_gap[-4] + 0.2)
    return [np.array([line[-4] + right, (9094, 1305), (9099, 1285)]), np.array([(9122, 1301), (9106, 1312), line[-4] - right])]


def signs(line, at):
    """Place names and distance boards: where the houses begin (estimated places)."""
    out = [(at(6790), 1, "village", "Gerede", ""), (at(9000), -1, "village", "Gerede", "")]
    for x in (2900, 5000):
        out.append((at(x), 1, "town", "Gerede|Ankara", "up"))
    for x in (4300, 6300, 8300):
        out.append((at(x), -1, "town", "Yeniçağa|Bolu", "up"))
    return out + [(at(8250), 1, "town", "Ankara|Samsun", "up")]


def apply(build, scenery, observed, town):
    """build: the names of build_d100.py."""
    build.update(NEAR=NEAR, FAR=FAR, EAST=EAST, WEST=WEST, X_FROM=X_FROM, X_TO=X_TO, BASE=950.0)
    scenery.MAIN, scenery.PAVED, scenery.TOWN_X = EAST + WEST, (6700.0, 300.0, 10000.0, 3000.0), (0.0, 0.0)
    scenery.PIECE, scenery.POWER = sys.modules[__name__], (6200.0, 1600.0)
    observed.EASTBOUND, observed.WESTBOUND, observed.MEDIAN, observed.GREEN = EASTBOUND, WESTBOUND, MEDIAN, GREEN
