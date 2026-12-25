"""MONSOON BAY, the things: the painted boards (cinema board, clock, river gauge, place names), all drawn here. The letters are
the app's own fonts. No real film, person, brand or place. python3 boards.py <work folder> <folder Resources/Fonts>"""
import math, os, random, sys
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

INK, CREAM, TEAL, GOLD, RED, NIGHT = (14, 35, 41), (236, 226, 203), (38, 128, 121), (226, 158, 52), (188, 70, 48), (38, 58, 68)
OUT, FONTS = '', ''


def noise(w, h, cells, seed, stretch=1.0):
    r = np.random.default_rng(seed); a = r.random((max(2, int(cells * h / w)), max(2, int(cells * stretch)))) * 255; return np.asarray(Image.fromarray(a.astype('uint8')).resize((w, h), Image.BICUBIC)) / 255.0


def font(name, size): return ImageFont.truetype(os.path.join(FONTS, name + '.ttf'), size)


def words(d, x, y, text, size, fill, name='title', edge=None, wide=0, anchor='mm', space=0):
    f = font(name, size)
    if space:
        w = [f.getlength(c) + space for c in text]; x -= sum(w) / 2
        for c, k in zip(text, w): d.text((x + k / 2, y), c, font=f, fill=fill, anchor='mm', stroke_width=wide, stroke_fill=edge); x += k
    else: d.text((x, y), text, font=f, fill=fill, anchor=anchor, stroke_width=wide, stroke_fill=edge)


def aged(im, seed, panels=(1, 1), fade=.16, scratch=.5, chips=.80):
    """sun, rain and years: faded, streaked, the joints of its panels, chips along them"""
    w, h = im.size; a = np.asarray(im.convert('RGB')).astype(float) / 255; g = a @ np.array((.3, .59, .11)); a = a * (1 - fade) + np.array((.78, .74, .64)) * fade * (.6 + .8 * noise(w, h, 5, seed))[..., None]
    a *= (1 - .20 * np.clip(noise(w, h, 90, seed + 1, 1.0) ** 0 * noise(w, 8 * h // 8, 70, seed + 2)[:, :] * 0 + np.asarray(Image.fromarray((np.random.default_rng(seed + 3).random((4, w // 6)) * 255).astype('uint8')).resize((w, h), Image.BICUBIC)) / 255.0 - .45, 0, 1) * 2)[..., None]
    y, x = np.mgrid[0:h, 0:w]; d = np.full((h, w), 99.0)
    for i in range(1, panels[0]): d = np.minimum(d, abs(x - w * i / panels[0]))
    for i in range(1, panels[1]): d = np.minimum(d, abs(y - h * i / panels[1]))
    e = np.minimum(np.minimum(x, w - 1 - x), np.minimum(y, h - 1 - y)); n = noise(w, h, 110, seed + 5) * .6 + noise(w, h, 30, seed + 6) * .5; chip = np.clip((n - chips + .35 * np.exp(-np.minimum(d, e) / 7.0) * scratch * 2) * 9, 0, 1); a = a * (1 - chip[..., None] * .85) + np.array((.50, .42, .33)) * chip[..., None] * .85
    a *= (1 - .55 * np.exp(-(d / 1.5) ** 2))[..., None]; a *= (1 - .35 * np.clip(1 - e / 5.0, 0, 1))[..., None]; a *= (.93 + .14 * noise(w, h, 9, seed + 7))[..., None]; return Image.fromarray((np.clip(a, 0, 1) * 255).astype('uint8'))


def save(im, name): Image.Image.save(im.convert('RGBA'), os.path.join(OUT, name + '.png'))


def cinema():
    """the big board: a boat with a lamp on a river in the rain, the sun going down behind the town"""
    W, H = 1536, 768; r = random.Random(4); a = np.zeros((H, W, 3)); t = np.linspace(0, 1, H)[:, None, None]; sky = [(0, (52, 78, 92)), (.30, (96, 122, 124)), (.48, (222, 158, 92)), (.58, (246, 200, 118))]
    for (p, c), (q, e) in zip(sky, sky[1:]): k = np.clip((t - p) / (q - p), 0, 1); a = np.where(t >= p, np.array(c) * (1 - k) + np.array(e) * k, a)
    cl = noise(W, H, 7, 3, 1) * .6 + noise(W, H, 20, 4, 1) * .3; k = np.clip((cl - .42) * 5, 0, 1)[..., None] * np.clip(1 - t * 2.0, 0, 1); a = a * (1 - k * .8) + np.array((40, 56, 68)) * k * .8; im = Image.fromarray(a.astype('uint8')); d = ImageDraw.Draw(im, 'RGBA')
    sx, sy, R = 980, 392, 150
    for i in range(18): q = R + 150 - i * 8; d.ellipse((sx - q, sy - q, sx + q, sy + q), fill=(255, 206, 120, 9))
    d.ellipse((sx - R, sy - R, sx + R, sy + R), fill=(232, 92, 52, 255)); d.ellipse((sx - R + 16, sy - R + 10, sx + R - 22, sy + R - 30), fill=(244, 122, 60, 255))
    for y, w, x in ((330, 420, 900), (372, 520, 1060), (420, 640, 930)): d.rounded_rectangle((x - w // 2, y, x + w // 2, y + 13), 7, fill=(70, 84, 92, 235))
    base = 470; d.rectangle((0, base, W, H), fill=(46, 92, 94, 255))
    x = 0
    while x < W:                                                        # the town behind the river: roofs, the kiln, the tank on its legs
        w, h = r.randint(50, 110), r.randint(26, 78); c = r.choice(((44, 62, 68), (52, 70, 74), (38, 54, 62))); d.rectangle((x, base - h, x + w, base), fill=c); d.polygon([(x - 8, base - h), (x + w / 2, base - h - r.randint(14, 34)), (x + w + 8, base - h)], fill=c); [d.rectangle((x + 12 + i * 22, base - h + 12, x + 20 + i * 22, base - h + 24), fill=(248, 196, 98)) for i in range(max(1, w // 26)) if r.random() < .6]; x += w - 6
    d.polygon([(248, base), (264, 214), (292, 214), (308, base)], fill=(40, 56, 64)); [d.ellipse((256 - i * 34, 186 - i * 24, 306 - i * 22 + i * 14, 226 - i * 22), fill=(120, 136, 138, 190 - i * 28)) for i in range(5)]; d.rectangle((1290, 290, 1390, 350), fill=(40, 56, 64)); d.polygon([(1284, 290), (1340, 258), (1396, 290)], fill=(40, 56, 64)); [d.line((x0, 350, x1, base), fill=(40, 56, 64), width=7) for x0, x1 in ((1300, 1290), (1380, 1390), (1340, 1340))]
    for i in range(170): y = base + 6 + (i / 170) ** 1.4 * (H - base); l = 20 + (y - base) * .8; x = r.gauss(sx, 40 + (y - base) * .5) if i % 2 else r.uniform(0, W); d.line((x - l, y, x + l, y), fill=((250, 166, 84, 190) if i % 2 else (112, 158, 150, 130)), width=2 + int((y - base) / 60))
    bx, by = 640, 610                                                   # the boat, somebody under an umbrella seen from behind, the lamp
    d.polygon([(bx - 250, by - 26), (bx - 180, by + 26), (bx + 170, by + 26), (bx + 262, by - 40), (bx + 178, by - 6), (bx - 170, by - 2)], fill=(24, 34, 40)); d.polygon([(bx - 244, by - 25), (bx - 170, by - 1), (bx + 178, by - 5), (bx + 256, by - 38), (bx + 176, by - 16), (bx - 166, by - 12)], fill=(196, 84, 56)); d.chord((bx - 130, by - 118, bx + 60, by + 60), 180, 360, fill=(150, 116, 72)); [d.arc((bx - 130 + i * 24, by - 118, bx + 60 - i * 24, by + 60), 180, 360, fill=(104, 78, 48), width=5) for i in range(4)]
    d.polygon([(bx + 104, by - 8), (bx + 98, by - 96), (bx + 116, by - 118), (bx + 146, by - 118), (bx + 162, by - 94), (bx + 158, by - 8)], fill=(28, 44, 52)); d.ellipse((bx + 114, by - 150, bx + 148, by - 112), fill=(28, 40, 46)); d.line((bx + 131, by - 100, bx + 131, by - 214), fill=(24, 34, 40), width=6); d.chord((bx + 26, by - 226, bx + 236, by - 92), 180, 360, fill=(34, 142, 132)); [d.chord((bx + 26 + i * 42, by - 226, bx + 236 - i * 42, by - 92), 180, 360, outline=(18, 84, 80), width=5) for i in range(3)]
    for q in (46, 34, 22): d.ellipse((bx - 214 - q, by - 66 - q, bx - 214 + q, by - 66 + q), fill=(255, 214, 120, 60))
    d.line((bx - 214, by - 14, bx - 214, by - 92), fill=(24, 34, 40), width=5); d.ellipse((bx - 226, by - 80, bx - 202, by - 52), fill=(255, 232, 160)); im2 = im.copy(); d = ImageDraw.Draw(im2, 'RGBA')
    for px, py, s, lean in ((120, 560, 1.25, 26), (1430, 600, 1.45, -34), (40, 620, .9, -14)):     # palms at both sides
        tx, ty = px + lean * s * 2, py - 330 * s; d.line([(px, py + 170), (px + lean * .4 * s, py - 120 * s), (tx, ty)], fill=(20, 32, 36), width=int(17 * s), joint='curve')
        for i in range(11):
            an = math.pi * (i / 10) * 1.5 - .25 * math.pi + r.uniform(-.1, .1); L = 150 * s; pts = [(tx + math.cos(an) * L * f, ty - math.sin(an) * L * f * .8 + 120 * s * f * f) for f in (0, .25, .5, .75, 1)]
            for f0, f1 in zip(pts, pts[1:]): d.line((*f0, *f1), fill=(22, 40, 40), width=int(8 * s))
            for j in range(1, 30): f = j / 30; q = (tx + math.cos(an) * L * f, ty - math.sin(an) * L * f * .8 + 120 * s * f * f); d.line((*q, q[0] + 5 * s * math.cos(an), q[1] + (34 - 14 * f) * s), fill=(24, 44, 44) if j % 2 else (36, 66, 58), width=int(4 * s))
    d.line([(330, 40), (300, 120), (338, 132), (296, 236)], fill=(250, 240, 200, 235), width=8, joint='curve'); d.line([(330, 40), (300, 120), (338, 132), (296, 236)], fill=(255, 255, 240, 255), width=3)
    for i in range(520): x, y, l = r.uniform(-40, W), r.uniform(-40, H), r.uniform(26, 70); d.line((x, y, x - l * .26, y + l), fill=(222, 232, 226, r.randint(40, 110)), width=r.choice((1, 2, 2, 3)))
    d.rectangle((0, 640, W, H), fill=(*INK, 232)); d.rectangle((0, 632, W, 640), fill=GOLD); words(d, W * .37, 706, 'TODAY: RAIN', 118, CREAM, edge=RED, wide=6); words(d, W * .81, 682, '3 SHOWS A DAY', 50, GOLD, 'ui_bold'); words(d, W * .81, 732, 'BRING A BOAT', 44, CREAM, 'ui_bold')
    a = np.asarray(im2).astype(float); n = noise(W, H, 260, 9) - .5; m = noise(W, H, 120, 10, .25) - .5; a = np.clip(a * (1 + .14 * n[..., None] + .16 * m[..., None]), 0, 255); save(aged(Image.fromarray(a.astype('uint8')).resize((1024, 512), Image.LANCZOS), 21, (6, 2), .10, .4, .87), 'cinema_board')


def plate(name, w, h, text, ground, ink, size, seed, line=None, font_='title', sub=None, space=0, panels=(1, 1)):
    k = 3; im = Image.new('RGB', (w * k, h * k), ground); d = ImageDraw.Draw(im); m = int(h * k * .07)
    if line: d.rounded_rectangle((m, m, w * k - m, h * k - m), m, outline=line, width=max(3, int(h * k * .03)))
    words(d, w * k / 2, h * k * (.5 if not sub else .40), text, size * k, ink, font_, space=space * k)
    if sub: words(d, w * k / 2, h * k * .78, sub, int(size * k * .42), ink, 'ui_bold')
    save(aged(im.resize((w, h), Image.LANCZOS), seed, panels), name)


def fin():
    w, h = 128, 680; im = Image.new('RGB', (w, h), (170, 62, 44)); d = ImageDraw.Draw(im); d.rectangle((9, 9, w - 10, h - 10), outline=(236, 190, 110), width=6)
    for i, c in enumerate('CINEMA'): words(d, w / 2, 66 + i * 110, c, 116, (244, 234, 208), edge=(96, 34, 28), wide=3)
    save(aged(im, 61, (1, 3), .10, .5, .86), 'fin')


def clock():
    k = 1024; im = Image.new('RGB', (k, k), (228, 220, 200)); d = ImageDraw.Draw(im); c = k / 2; d.ellipse((14, 14, k - 14, k - 14), fill=(70, 78, 80)); d.ellipse((46, 46, k - 46, k - 46), fill=(238, 231, 212)); d.ellipse((82, 82, k - 82, k - 82), outline=(60, 70, 74), width=7)
    for i in range(60): a = i * math.pi / 30; r0, r1, w = (326, 422, 26) if i % 5 == 0 else (398, 422, 7); d.line((c + math.sin(a) * r0, c - math.cos(a) * r0, c + math.sin(a) * r1, c - math.cos(a) * r1), fill=(36, 46, 50), width=w)
    for deg, l, w in ((127.5, 230, 34), (90, 366, 22)): a = math.radians(deg); d.line((c - math.sin(a) * 60, c + math.cos(a) * 60, c + math.sin(a) * l, c - math.cos(a) * l), fill=(28, 36, 40), width=w)
    d.ellipse((c - 34, c - 34, c + 34, c + 34), fill=(150, 62, 46)); im = im.resize((384, 384), Image.LANCZOS); a = np.asarray(aged(im, 31, (1, 1), .08, .3)).astype(float); n = noise(384, 384, 26, 33); y = np.linspace(0, 1, 384)[:, None]; k_ = np.clip((np.asarray(Image.fromarray((np.random.default_rng(5).random((3, 40)) * 255).astype('uint8')).resize((384, 384), Image.BICUBIC)) / 255.0 - .55) * 2.4 * y, 0, 1)[..., None]; save(Image.fromarray((a * (1 - .4 * k_) + np.array((120, 76, 48)) * .4 * k_).astype('uint8')), 'clock')


def gauge():
    w, h = 96, 768; im = Image.new('RGB', (w, h), (232, 226, 208)); d = ImageDraw.Draw(im)
    for i in range(48): y = h - (i + 1) * 16; d.rectangle((0 if i % 4 < 2 else 0, y, w * (.52 if i % 4 == 0 else .30 if i % 2 == 0 else 0), y + 15), fill=(30, 40, 44))
    for i in range(6): words(d, w * .74, h - i * 128 - 64, str(i + 4), 60, (30, 40, 44), 'number'); d.rectangle((0, h - i * 128 - 3, w, h - i * 128 + 2), fill=RED)
    save(aged(im, 41, (1, 3), .10, .6), 'gauge')


def posters():
    im = Image.new('RGB', (768, 512), (150, 140, 118)); d = ImageDraw.Draw(im)
    d.rectangle((24, 24, 368, 488), fill=(206, 150, 70)); d.ellipse((96, 90, 296, 290), fill=(188, 70, 48)); d.chord((70, 170, 322, 410), 180, 360, fill=(24, 60, 66)); d.line((196, 290, 196, 440), fill=(24, 60, 66), width=12); d.arc((160, 410, 198, 462), 0, 180, fill=(24, 60, 66), width=12); [d.line((60 + i * 34, 40 + (i * 53) % 60, 48 + i * 34, 90 + (i * 53) % 60), fill=(240, 226, 196), width=5) for i in range(9)]; words(d, 196, 60, 'WET FEET', 58, (240, 230, 206))
    d.rectangle((400, 24, 744, 488), fill=(46, 110, 108)); d.polygon([(400, 360), (500, 220), (580, 330), (660, 190), (744, 340), (744, 488), (400, 488)], fill=(26, 56, 62)); d.ellipse((470, 110, 570, 210), fill=(236, 196, 110)); [d.line((400, 400 + i * 22, 744, 404 + i * 20), fill=(96, 158, 148), width=7) for i in range(4)]; d.polygon([(520, 392), (560, 420), (640, 420), (684, 384)], fill=(196, 84, 56)); words(d, 572, 60, 'FERRY LATE', 54, (240, 230, 206)); im = aged(im.resize((384, 256), Image.LANCZOS), 51, (2, 1), .26, .9); save(im.crop((12, 12, 184, 244)), 'poster_a'); save(im.crop((200, 12, 372, 244)), 'poster_b')


if __name__ == '__main__':
    OUT = os.path.join(sys.argv[1], 'boards'); FONTS = sys.argv[2]; os.makedirs(OUT, exist_ok=True); save(Image.new('RGB', (64, 64), (30, 30, 30)), 'dark'); cinema(); clock(); gauge(); posters()
    fin(); plate('stand', 640, 96, 'BUS STAND', (36, 116, 110), (240, 228, 200), 72, 62, (240, 228, 200), sub=None, panels=(4, 1)); plate('bus', 320, 64, 'RIVERSIDE 7', (30, 40, 44), (240, 190, 90), 44, 63, None, 'ui_bold')
    plate('pump', 512, 96, 'PUMP HOUSE', (226, 216, 190), (30, 84, 82), 70, 64, (30, 84, 82), panels=(3, 1)); plate('water', 512, 96, 'WATER', (226, 216, 190), (30, 84, 82), 74, 77, (30, 84, 82), panels=(3, 1), space=10); plate('timber', 512, 96, 'TIMBER YARD', (118, 86, 58), (240, 224, 188), 66, 65, None, panels=(3, 1)); plate('tea', 512, 96, 'TEA GARDEN', (66, 96, 78), (240, 228, 200), 70, 66, (240, 228, 200), panels=(3, 1)); plate('signal', 384, 96, 'COACH YARD', (150, 58, 44), (240, 228, 200), 62, 67, (240, 228, 200))
