"""What stands along the road, noted by eye in street level pictures of 2014 - 2026 (Google Street View, eastbound lane).
Only notes were taken: no picture, texture or measurement from them is used. Places are good to about 30 m.
x = metres east of 32.10 E, as everywhere here. The westbound side was only seen from across the road."""
import numpy as np

NONE, STEEL, CONCRETE, WALL, KERB, PAINTED_KERB = range(6)
# (from x, what stands there from here on)
EASTBOUND = [(-9999, NONE), (-3330, PAINTED_KERB), (-3140, STEEL), (-2850, NONE), (-2760, STEEL), (-2450, NONE), (-2375, STEEL), (-2190, NONE), (-1690, STEEL),
             (-1570, NONE), (-830, STEEL), (-690, CONCRETE), (-590, NONE), (-290, STEEL), (-100, NONE), (290, STEEL), (420, NONE),
             (600, STEEL), (700, NONE), (800, STEEL), (1040, CONCRETE), (1210, STEEL), (1450, NONE), (2040, WALL), (2330, STEEL)]
WESTBOUND = [(-9999, NONE), (-2700, STEEL), (2060, NONE), (2330, STEEL)]
MEDIAN = [(-9999, PAINTED_KERB), (-2850, KERB), (-2400, STEEL), (2060, KERB), (2340, STEEL)]
FIR, BROAD, BUSH, POPLAR = 0, 3, 5, 6
# (from x, to x, side: 1 = beside the eastbound lane, plants per 10 m, (kind, share, lowest, highest in m) ...)
GREEN = [(-2350, -2200, 1, 4, (BROAD, .5, 4, 8), (BUSH, .5, 1.5, 3)), (-1960, -1630, 1, 7, (BROAD, .45, 4, 8), (BUSH, .55, 1.2, 3)),
         (-1630, -1380, 1, 5, (BUSH, .8, 1, 2.6), (BROAD, .2, 4, 7)), (-1180, -900, 1, 7, (BROAD, .5, 4, 9), (BUSH, .5, 1.2, 3)),
         (-800, -300, 1, 2.5, (FIR, .8, 1.5, 5), (BUSH, .2, 1, 2)), (-60, 280, 1, 1.5, (FIR, .6, 1.5, 4), (BUSH, .4, 1, 2.5)),
         (420, 900, 1, 3.5, (FIR, .7, 2, 7), (BUSH, .3, 1, 2.5)), (1000, 1260, 1, 8, (FIR, .5, 4, 9), (BROAD, .3, 4, 8), (BUSH, .2, 1.5, 3)),
         (1260, 1500, 1, 2, (FIR, .7, 2, 5), (BUSH, .3, 1, 2)), (1500, 1990, 1, 6, (FIR, .5, 2, 7), (BUSH, .3, 1, 3), (BROAD, .2, 5, 9)),
         (2350, 2480, 1, 6, (BROAD, .9, 5, 9), (BUSH, .1, 1.5, 3)), (2480, 2950, 1, 2, (FIR, .5, 2, 6), (BROAD, .3, 4, 7), (BUSH, .2, 1, 2)),
         (-2050, -900, -1, 3, (BROAD, .5, 4, 9), (BUSH, .5, 1.2, 3)), (420, 720, -1, 2.5, (BROAD, .4, 4, 7), (BUSH, .6, 1.2, 3)),
         (1200, 2000, -1, 2.5, (BROAD, .5, 4, 8), (BUSH, .5, 1.2, 3))]


def rails(line):
    """One byte per station and line: eastbound outer edge, westbound outer edge, median."""
    out = np.zeros((len(line), 3), np.uint8)
    for column, table in enumerate((EASTBOUND, WESTBOUND, MEDIAN)):
        for start, kind in table:
            out[line[:, 0] >= start, column] = kind
    return out


def plants(line, half_gap, random):
    out = []
    ahead = np.gradient(line, axis=0)
    ahead /= np.hypot(*ahead.T)[:, None]
    for start, end, side, rate, *kinds in GREEN:
        where = np.nonzero((line[:, 0] >= start) & (line[:, 0] < end))[0]
        for k in random.choice(where, int(rate * len(where) / 2)):
            kind, _, low, high = kinds[random.choice(len(kinds), p=[q[1] for q in kinds])]
            tall = random.uniform(low, high)
            off = side * (half_gap[k] + 8.2 + 0.15 * tall + 16 * random.random() ** 1.4)
            p = line[k] + np.array([ahead[k, 1], -ahead[k, 0]]) * off + ahead[k] * random.uniform(-2.5, 2.5)
            out.append((*p, tall, kind))
    return np.array(out)


def draw_boards(path):
    """Blue boards and warning signs as they stand there, drawn anew."""
    from PIL import Image, ImageDraw, ImageFont
    sheet = Image.new("RGB", (2048, 1024), (60, 60, 60))
    d = ImageDraw.Draw(sheet)
    font = lambda s: ImageFont.truetype("arialbd.ttf", s)  # noqa: E731
    blue, white = (0, 72, 150), (250, 250, 250)

    def board(x, y, w):
        d.rectangle((x, y, x + w - 1, y + 511), fill=white)
        d.rounded_rectangle((x + 9, y + 9, x + w - 10, y + 502), 24, fill=blue)

    def arrow(x, y, turn, s=1.0):
        a = np.radians(turn)
        shape = np.array([(0, -80), (45, -20), (16, -20), (16, 80), (-16, 80), (-16, -20), (-45, -20)]) * s
        d.polygon([(x + px * np.cos(a) - py * np.sin(a), y + px * np.sin(a) + py * np.cos(a)) for px, py in shape], fill=white)
    board(0, 0, 640)
    arrow(110, 230, -90)
    for i, t in enumerate(("Mengen", "Bartın", "Zonguldak")):
        d.text((210, 90 + 105 * i), t, font=font(74), fill=white, anchor="lm")
    d.text((320, 440), "D.750", font=font(60), fill=white, anchor="mm")
    board(640, 0, 1152)
    d.text((1216, 100), "Gerede", font=font(92), fill=white, anchor="mm")
    d.text((1216, 225), "Kızılcahamam   Ankara", font=font(88), fill=white, anchor="mm")
    arrow(900, 395, 180)
    arrow(1530, 395, 180)
    d.text((1216, 400), "D.100", font=font(64), fill=white, anchor="mm")
    board(0, 512, 640)
    d.text((320, 620), "Dörtdivan", font=font(104), fill=white, anchor="mm")
    d.rounded_rectangle((50, 700, 590, 815), 12, fill=(130, 66, 24))
    d.text((320, 757), "Kartalkaya 41", font=font(72), fill=white, anchor="mm")
    arrow(320, 915, 90)
    for k, x in enumerate((640, 1152)):               # steep climb, traffic lights ahead
        d.rectangle((x, 512, x + 511, 1023), fill=(196, 20, 28))
        d.polygon([(x + 256, 610), (x + 440, 940), (x + 72, 940)], fill=white)
        if k == 0:
            d.polygon([(x + 150, 905), (x + 365, 905), (x + 365, 790)], fill=(15, 15, 15))
        else:
            for i, c in enumerate(((200, 20, 25), (235, 170, 20), (20, 140, 60))):
                d.ellipse((x + 230, 730 + 62 * i, x + 282, 782 + 62 * i), fill=c)
    d.rectangle((1664, 512, 2047, 1023), fill=(250, 190, 10))
    for i in range(3):
        y = 560 + 150 * i
        d.polygon([(1680, y + 130), (1856, y), (2032, y + 130), (2032, y + 200), (1856, y + 70), (1680, y + 200)], fill=(20, 20, 20))
    sheet.save(path)


def draw_stones(path):
    """Rubble wall, drawn: 4 x 4 m, repeats in both directions."""
    from PIL import Image
    random, n, m = np.random.default_rng(5), 1024, 19
    gy, gx = np.mgrid[0:m, 0:m]
    seeds = (np.c_[gx.ravel(), gy.ravel()] + 0.5 + random.uniform(-0.38, 0.38, (m * m, 2))) * n / m
    tone = random.uniform(0.62, 1.0, m * m)[:, None] * (np.array([196, 189, 176]) + random.uniform(-4, 4, (m * m, 3)))
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    first, second, owner = np.full((n, n), 1e9, np.float32), np.full((n, n), 1e9, np.float32), np.zeros((n, n), int)
    for k, (sx, sy) in enumerate(seeds):
        dx, dy = np.abs(x - sx), np.abs(y - sy)
        d = np.hypot(np.minimum(dx, n - dx), 1.25 * np.minimum(dy, n - dy))
        nearer = d < first
        second = np.where(nearer, first, np.minimum(second, d))
        first, owner = np.where(nearer, d, first), np.where(nearer, k, owner)
    joint = np.clip((second - first) / 11, 0, 1)[..., None]
    grain = random.normal(0, 7, (n, n, 1))
    stone = tone[owner] * (0.72 + 0.28 * np.clip((second - first) / 45, 0, 1)[..., None])
    picture = joint * stone + (1 - joint) * np.array([92, 87, 79]) + grain
    Image.fromarray(np.clip(picture, 0, 255).astype(np.uint8)).save(path)
