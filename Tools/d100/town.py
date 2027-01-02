"""Things for the town of Yeniçağa: the names over the shops and the paving of the footways.

Real: name and place of the shops and offices in PLACES (OpenStreetMap, ODbL). Estimated: how the signs look (plain letters, no logos), and
every sign without a name of its own, which only says what kind of shop it is."""
import struct

import numpy as np

# Scene coordinates (m east and north of 40.78 N 32.10 E), text, background, letters
RED, BLUE, GREEN, WHITE, YELLOW, DARK = (176, 24, 28), (22, 62, 130), (24, 104, 58), (232, 232, 228), (236, 186, 34), (38, 38, 42)
PLACES = [(-5761, -1005, "BİM", RED, WHITE), (-5656, -1024, "A101", (0, 150, 170), WHITE), (-5906, -1093, "ŞOK MARKET", YELLOW, RED),
          (-5743, -995, "ZİRAAT BANKASI", WHITE, RED), (-5714, -1023, "EBRAR ECZANESİ", WHITE, RED), (-5673, -1006, "AYÇİÇEĞİ ECZANESİ", WHITE, RED),
          (-5780, -956, "SARAY LOKANTASI", (120, 30, 24), WHITE), (-5776, -955, "ÇÖREKÇİOĞLU PASTANESİ", (96, 52, 26), WHITE),
          (-5903, -1109, "KARDEŞLER EKMEK FIRINI", (150, 84, 30), WHITE), (-5691, -948, "YENİÇAĞA BELEDİYESİ", WHITE, BLUE),
          (-5703, -907, "YENİÇAĞA KAYMAKAMLIĞI", WHITE, RED), (-5699, -1042, "YENİÇAĞA DEVLET HASTANESİ", WHITE, RED),
          (-5771, -976, "İLÇE HALK KÜTÜPHANESİ", WHITE, BLUE), (-5851, -1093, "ÇAY SALONU", GREEN, WHITE), (-5769, -881, "HASAN'IN YERİ ÇAY SALONU", GREEN, WHITE)]
KINDS = [("MARKET", RED, WHITE), ("BERBER", BLUE, WHITE), ("KASAP", RED, WHITE), ("MANAV", GREEN, WHITE), ("LOKANTA", (120, 30, 24), WHITE), ("KIRTASİYE", BLUE, WHITE),
         ("NALBUR", YELLOW, DARK), ("OTO YEDEK PARÇA", BLUE, YELLOW), ("ELEKTRİK", YELLOW, DARK), ("GİYİM", DARK, WHITE), ("KUAFÖR", (120, 40, 96), WHITE), ("EMLAK", GREEN, WHITE),
         ("TARIM MARKET", GREEN, YELLOW), ("OTO LASTİK", DARK, YELLOW), ("TUHAFİYE", (140, 60, 90), WHITE), ("TELEFON", (30, 90, 170), WHITE), ("TERZİ", WHITE, DARK),
         ("MOBİLYA", (90, 50, 28), WHITE), ("ÇAY OCAĞI", GREEN, WHITE), ("DÖNER", RED, YELLOW), ("KURUYEMİŞ", (110, 70, 20), WHITE), ("SİGORTA", BLUE, WHITE)]
ROWS = 20                                              # two signs beside each other in every row


def build(out):
    from PIL import Image, ImageDraw, ImageFont
    tall = 2048 if ROWS <= 24 else 4096
    sheet = Image.new("RGB", (2048, tall), (90, 90, 90))
    draw = ImageDraw.Draw(sheet)
    high = tall / ROWS
    for i, (text, back, ink) in enumerate([p[2:] for p in PLACES] + KINDS):
        x, y = 1024 * (i % 2), high * (i // 2)
        draw.rectangle((x, y, x + 1023, y + high - 1), fill=back)
        size = min(74, int(0.73 * high))
        while ImageFont.truetype("arialbd.ttf", size).getlength(text) > 940:
            size -= 3
        draw.text((x + 512, y + high / 2), text, font=ImageFont.truetype("arialbd.ttf", size), fill=ink, anchor="mm")
    sheet.save(out / "shopsigns.png")
    with open(out / "places.bytes", "wb") as f:
        f.write(struct.pack("<iii", ROWS, len(PLACES), len(KINDS)) + np.array([p[:2] for p in PLACES], "<f4").tobytes())
    # Grey concrete blocks of 10 x 20 cm in a brick bond, 1.6 m of them
    n, random = 1024, np.random.default_rng(4)
    v, u = np.mgrid[0:n, 0:n] / n
    row = (v * 16).astype(int)
    a = u * 8 + 0.5 * (row % 2)
    block = np.floor(a).astype(int) % 8
    edge = np.minimum(np.minimum(a % 1, 1 - a % 1) * 2, np.minimum(v * 16 % 1, 1 - v * 16 % 1))
    tone = 0.62 + 0.07 * random.normal(size=(16, 8))[row, block] + 0.035 * random.normal(size=(n, n))
    tone = tone * (0.55 + 0.45 * np.clip(edge / 0.09, 0, 1))
    Image.fromarray((np.clip(tone[..., None] * np.array([1.0, 0.975, 0.93]), 0, 1) * 255).astype(np.uint8)).save(out / "paving.png")
