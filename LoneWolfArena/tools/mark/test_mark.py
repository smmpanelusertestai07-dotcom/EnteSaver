#!/usr/bin/env python3
"""mark.py's own test: an invented sign (a circle with a cut) goes into a copy of the files, never into the game. It holds for
any sign that lies there, today's or the next.

    python3 tools/mark/test_mark.py      needs Pillow, numpy and Chrome or Chromium; with node it also tells the download page
"""
import contextlib
import hashlib
import io
import json
import os
import re
import resource
import shutil
import sys
import tempfile
import unittest
from unittest import mock

import numpy as np
from PIL import Image, ImageDraw

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import mark  # noqa: E402

U, S = mark.UNITY, mark.SERVER
ICONS = [U + "Icons/" + n for n in ("icon_192.png", "icon_bg_432.png", "icon_fg_432.png", "icon_mono_432.png")]
BOOT, EMBLEM, LOGO = U + "Resources/Boot/boot_splash.png", U + "Resources/Art/UI/emblem.png", U + "Resources/Art/UI/logo.png"
PAGE_SIGN, PAGE_TAB = S + "dl/site/emblem.webp", S + "dl/site/icon.png"
PICTURES = [*ICONS, BOOT, EMBLEM, LOGO, PAGE_SIGN, PAGE_TAB]
TEXTS = [S + "admin/ui/index.html", S + "admin/ui/icon.svg", mark.ICON_TEST, mark.ART_TEST, mark.PANEL_TEST, mark.LICENCES, mark.NOTICE]
NEEDED = PICTURES + TEXTS + [S + "dl/tools", S + "dl/src", S + "dl/site", S + "package.json"]
SHARE = mark.Mark.SHARE

INK, CREAM, TEAL, RED = "#0e2329", "#f3ebd8", "#0fa69b", "#e8452c"


def svg(inside, wide=200, high=200):
    return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 %d %d">%s</svg>' % (wide, high, inside)


def sign(line=INK, up=CREAM, low=TEAL, water=118):
    return ('<circle cx="100" cy="100" r="92" fill="%s"/>'
            '<path d="M100 18A82 82 0 0 0 20 118H180A82 82 0 0 0 182 100H118A18 18 0 0 1 100 82Z" fill="%s"/>'
            '<path style="fill:%s;font-size:3px" d="M20 %dA82 82 0 0 0 180 %dZ"/>' % (line, up, low, water, water))


ONE = ('<g fill="#fff"><path d="M100 18A82 82 0 0 0 19 112H181A82 82 0 0 0 182 100H118A18 18 0 0 1 100 82Z"/>'
       '<path d="M22 124A82 82 0 0 0 178 124Z"/></g>')
NAME = '<g fill="%s" stroke="%s" stroke-width="10"><path d="M220 24H640V90H220Z"/><path d="M220 110H640V176H220Z"/></g>'
GOOD = {"sign.svg": svg(sign()), "sign_one_colour.svg": svg(ONE), "logo.svg": svg(sign() + NAME % (CREAM, INK), 660),
        "ground.txt": "colours E2503A BE3A28\nangle 135\n"}
OTHER = dict(GOOD, **{"sign.svg": svg(sign(low="#f0a21c")), "ground.txt": "# one colour only\ncolours: #0E2329\nsize: 90"})
A_LITTLE = dict(GOOD, **{"sign.svg": svg(sign(water=119))})
ON_ONE_LINE = dict(GOOD, **{"logo.svg": svg(sign() + '<path d="M220 44H980V156H220Z" fill="%s" stroke="%s" stroke-width="10"/>' % (CREAM, INK), 1000)})


# painted pictures, invented too: a logo in two rows of blocks, a head with shoulders before a light ground
def slope(top, low, wide, high):
    """Two colours that run into each other, as a painter's brush leaves them."""
    t = np.linspace(0, 1, high)[:, None, None]
    return Image.fromarray(np.broadcast_to(np.array(top) * (1 - t) + np.array(low) * t, (high, wide, 3)).astype(np.uint8))


def painted(wide, high, shapes, top, low, line=0):
    """What `shapes` draws, filled with a slope of colour, inside a dark line, see-through round it."""
    shape, edge = Image.new("L", (wide, high)), Image.new("L", (wide, high))
    shapes(ImageDraw.Draw(shape), 0)
    shapes(ImageDraw.Draw(edge), line)
    out = Image.new("RGBA", (wide, high), (14, 35, 41, 255))
    out.paste(slope(top, low, wide, high), (0, 0), shape)
    out.putalpha(edge)
    return out


def rows(d, line):
    for y in (60, 320):
        for x in range(60, 1140, 180):
            d.rectangle((x - line, y - line, x + 150 + line, y + 210 + line), fill=255)


def head(d, line):
    d.ellipse((560 - line, 420 - line, 976 + line, 900 + line), fill=255)
    d.rounded_rectangle((330 - line, 940 - line, 1206 + line, 1700), 200, fill=255)


P_LOGO = painted(1200, 600, rows, (243, 235, 216), (232, 69, 44), 14)
FRONT = painted(1536, 1536, head, (240, 180, 90), (60, 90, 40), 10)     # an icon's layers, 432 points of them, drawn finely
BACK = slope((40, 210, 190), (10, 110, 100), 1536, 1536).convert("RGBA")
SHAPE = painted(1536, 1536, head, (0, 0, 0), (0, 0, 0))


def layer(picture):
    return picture.resize((432, 432), Image.LANCZOS)


P_ICON = {"icon.png": Image.alpha_composite(BACK, FRONT).crop((256, 256, 1280, 1280)), "icon_back.png": layer(BACK),
          "icon_front.png": layer(FRONT), "icon_mono.png": layer(SHAPE)}
PLAIN = Image.linear_gradient("L").resize((1200, 630)).convert("RGB")
PAINTED = dict(OTHER, **{"logo.svg": None, "logo.png": P_LOGO, "share.png": PLAIN, **P_ICON})

# what is wrong with the folder: the files that differ, and words of the sentence
WRONG = {
    "no sign": ({"sign.svg": None}, "sign.svg is not in the folder"),
    "no drawing": ({"logo.svg": "a name"}, "logo.svg does not read as a drawing"),
    "an empty sign": ({"sign.svg": svg("")}, "sign.svg is empty"),
    "a sign nobody can see": ({"sign.svg": svg('<g opacity="0">%s</g>' % sign())}, "sign.svg is empty"),
    "no ground": ({"ground.txt": None}, "ground.txt is not in the folder"),
    "three colours of ground": ({"ground.txt": "colours 111111 222222 333333"}, "one or two are wanted"),
    "a ground nobody can read": ({"ground.txt": "colours red"}, 'ground.txt says "red"'),
    "a colour nobody can read": ({"sign.svg": svg(sign(low="nice"))}, 'sign.svg has the colour "nice"'),
    "letters in the sign": (
        {"sign.svg": svg(sign() + '<text x="50" y="50" font-family="Arial">A</text>')}, "turn its letters into shapes"),
    "a font that is not here": (
        {"logo.svg": svg('<text x="50" y="50" font-family="No Such Font 7">A</text>')},
        "needs a font that is not on this computer (No Such Font 7)"),
    "a clip path in the sign": (
        {"sign.svg": svg('<defs><clipPath id="a"><path d="M0 0H9V9Z"/></clipPath></defs>' + sign())},
        "draw the cut or shaded shapes themselves"),
    "a picture": ({"logo.svg": svg('<image href="a.png"/>')}, "logo.svg holds a picture"),
    "a script": ({"sign.svg": svg(sign().replace("<circle", '<circle onclick="go()"'))}, "sign.svg holds a script"),
    "another file": ({"logo.svg": svg(sign() + '<use href="else.svg#a"/>', 660)}, "logo.svg needs another file (else.svg#a)"),
    "what gets lost on the way": (
        {"sign.svg": svg(sign().replace("<circle", '<circle transform-origin="50 50"'))}, 'sign.svg says transform-origin="50 50"'),
    "a turn as a style sheet writes it": (
        {"sign.svg": svg('<g style="transform:rotate(20deg)">%s</g>' % sign())}, 'sign.svg says transform="rotate(20deg)"'),
    "a length in parts of the frame": ({"sign.svg": svg(sign().replace('cx="100"', 'cx="50%"'))}, 'sign.svg says cx="50%"'),
    "out of its frame": ({"sign.svg": svg(sign(), 170)}, "sign.svg runs out of its own frame at the right"),
    "its own ground": (
        {"sign.svg": svg('<path d="M0 0H200V200H0Z" fill="%s"/>' % RED + sign())}, "sign.svg brings a ground of its own"),
    "its own white ground with round corners": (
        {"sign.svg": svg('<rect width="200" height="200" rx="40" fill="#fff"/>' + sign())}, "Too little contrast: on a light ground"),
    "out of the safe zone": ({"ground.txt": "colours E8452C\nsize 112"}, "The sign leaves the safe zone"),
    "too thin": (
        {"sign.svg": svg('<path d="M10 10H590V70H10Z" fill="%s"/>' % RED, 600, 80)}, "times as long as it is wide: at 48 px"),
    "lost on a dark ground": ({"sign.svg": svg(sign(INK, INK, TEAL))}, "Too little contrast: on a dark ground"),
    "lost on a light ground": (
        {"sign.svg": svg(sign(CREAM, CREAM, TEAL)), "ground.txt": "colours 0E2329"}, "Too little contrast: on a light ground"),
    "a logo lost on a light ground": (
        {"logo.svg": svg(sign() + NAME % (CREAM, CREAM), 660)}, "of the outline of logo.svg can be seen"),
    "lost on its own ground": (
        {"sign.svg": svg(sign(RED, RED, RED)), "ground.txt": "colours D23A22"}, "stand out on its own ground"),
    "a logo too wide for its corner": (
        {"logo.svg": svg('<path d="M10 10H1190V190H10Z" fill="%s"/>' % RED, 1200)}, "The logo is too wide for the corner of a loading page"),
    "two colours in one colour": (
        {"sign_one_colour.svg": svg(ONE + '<path d="M60 40H100V80H60Z" fill="%s"/>' % TEAL)},
        "sign_one_colour.svg has two colours (#ffffff and #0fa69b)"),
    "one colour, half see-through": (
        {"sign_one_colour.svg": svg('<g opacity=".5">%s</g><path d="M22 124A82 82 0 0 0 178 124Z" fill="#fff"/>' % ONE)},
        "half see-through"),
    "one colour of another sign": (
        {"sign_one_colour.svg": svg('<path d="M10 10H190V60H10ZM10 140H190V190H10Z"/>')}, "is not the sign of sign.svg"),
    "a tint that one colour loses": (
        {"sign_one_colour.svg": svg('<path d="M100 18A82 82 0 1 0 182 100H118A18 18 0 0 1 100 82Z"/>')}, "loses a detail"),
    "two logos": ({"logo.png": P_LOGO}, "which of the two is the logo?"),
    "a painted logo that is no picture": ({"logo.svg": None, "logo.png": "a name"}, "logo.png does not read as a picture"),
    "a painted logo on its own ground": ({"logo.svg": None, "logo.png": BACK}, "logo.png brings a ground of its own"),
    "a painted logo of a few points": (
        {"logo.svg": None, "logo.png": P_LOGO.resize((480, 240))}, "768 wide or 281 high at least, or it is blurred on a large phone"),
    "a painted logo lost on a dark ground": (
        {"logo.svg": None, "logo.png": painted(1200, 600, rows, (20, 24, 30), (14, 18, 20), 14)}, "of the outline of logo.png can be seen"),
    "an icon without its layers": ({"icon.png": P_ICON["icon.png"]}, "icon_back.png is not in the folder: a painted icon is four pictures"),
    "a small icon": (dict(P_ICON, **{"icon.png": P_ICON["icon.png"].resize((256, 256))}), "icon.png is 256 x 256: a square of 512"),
    "a layer of another size": (dict(P_ICON, **{"icon_front.png": FRONT}), "icon_front.png is 1536 x 1536: a layer has 432 x 432"),
    "a ground with holes": (dict(P_ICON, **{"icon_back.png": P_ICON["icon_front.png"]}), "icon_back.png is see-through in places"),
    "a front that is a ground": (dict(P_ICON, **{"icon_front.png": P_ICON["icon_back.png"]}), "it is the picture alone, see-through round it"),
    "an icon of another picture": (
        dict(P_ICON, **{"icon.png": Image.alpha_composite(slope((232, 69, 44), (120, 30, 20), 1536, 1536).convert("RGBA"), FRONT)}),
        "icon.png is another picture than icon_back.png with icon_front.png on it"),
    "one colour of another picture": (
        dict(P_ICON, **{"icon_mono.png": layer(painted(1536, 1536, lambda d, _: d.rectangle((300, 300, 1236, 700), fill=255), (0, 0, 0), (0, 0, 0)))}),
        "icon_mono.png is not the shape of icon_front.png"),
}


def put(name, files):
    """A folder with the drawings, beside the copy."""
    folder = os.path.join(TMP, name)
    os.makedirs(folder)
    for file, words in files.items():
        if isinstance(words, Image.Image):
            words.save(os.path.join(folder, file), compress_level=1)
        elif words is not None:
            with open(os.path.join(folder, file), "w", encoding="utf-8") as f:
                f.write(words)
    return folder


def setUpModule():
    global TMP, REPO, GOODS, OTHERS, LITTLE, LONG, PAINTS, WRONGS
    TMP = tempfile.mkdtemp(prefix="mark_test_")
    REPO = os.path.join(TMP, "repo")
    for name in NEEDED:
        at, to = os.path.join(mark.ROOT, name), os.path.join(REPO, name)
        os.makedirs(os.path.dirname(to), exist_ok=True)
        shutil.copytree(at, to, dirs_exist_ok=True) if os.path.isdir(at) else shutil.copy(at, to)
    GOODS, OTHERS, LITTLE, LONG = put("good", GOOD), put("other", OTHER), put("a_little", A_LITTLE), put("on_one_line", ON_ONE_LINE)
    PAINTS = put("painted", PAINTED)
    WRONGS = {why: put("wrong_%d" % i, dict(GOOD, **files)) for i, (why, (files, _)) in enumerate(WRONG.items())}
    papers = []                                                         # all drawings in one go: the browser starts once
    for folder in [GOODS, OTHERS, LITTLE, LONG, *WRONGS.values()]:
        for name in ("sign.svg", "sign_one_colour.svg", "logo.svg"):
            with contextlib.suppress(mark.Wrong):
                papers.append(mark.Drawing(folder, name, web=name == "sign.svg").document())
    mark.paint(papers)


def tearDownModule():
    shutil.rmtree(TMP)


def run(folder, *what):
    said = io.StringIO()
    with contextlib.redirect_stdout(said), contextlib.redirect_stderr(said):
        code = mark.main([folder, *what, "--root", REPO])
    return code, said.getvalue()


def data(name):
    with open(os.path.join(REPO, name), "rb") as f:
        return f.read()


def text(name):
    return data(name).decode()


def total(name):
    return hashlib.sha256(data(name)).hexdigest()


def everything():
    names = [os.path.relpath(os.path.join(at, n), REPO) for at, _, files in os.walk(REPO) for n in files]
    return {name: data(name) for name in names}


def changed_since(before):
    """Which files are not what they were (names only: a list of all their bytes would take an hour to compare in words)."""
    now = everything()
    return sorted(name for name in {*before, *now} if before.get(name) != now.get(name))


def picture(name):
    with Image.open(io.BytesIO(data(name))) as img:
        return img.copy()


def kind(name):
    with Image.open(io.BytesIO(data(name))) as img:
        return img.format, img.mode, img.size


def corners(img):
    return [img.getpixel(p) for p in ((0, 0), (img.width - 1, 0), (0, img.height - 1), (img.width - 1, img.height - 1))]


class InOrder(unittest.TestCase):
    """The steps build on each other: the name's number is their order."""

    def test_1_check_says_what_would_change_and_changes_nothing(self):
        before = everything()
        code, said = run(GOODS, "--check")
        self.assertEqual(1, code, said)
        other, same = (set(re.findall(r"(?m)^%s +(\S+)$" % word, said)) for word in ("OTHER", "same"))
        self.assertEqual({*PICTURES, *TEXTS, mark.NOTE}, other | same)
        self.assertLessEqual({*PICTURES, *TEXTS[:3]}, other, "all that hold the sign itself or its sum; the lists may know it already")
        self.assertIn("server/site/pictures/ is not there yet", said)
        self.assertEqual([], changed_since(before))

    def test_2_every_file_has_the_size_and_kind_of_the_one_before(self):
        kinds = {name: kind(name) for name in PICTURES}
        code, said = run(GOODS, "--write")
        self.assertEqual(3, code, "3: done, the website waits. " + said)
        self.assertEqual(kinds, {name: kind(name) for name in PICTURES})
        for name in PICTURES:
            if name.endswith(".png"):
                parts = set(re.findall(rb"IHDR|IDAT|IEND|tEXt|iTXt|zTXt|eXIf|tIME", data(name)))
                self.assertEqual({b"IHDR", b"IDAT", b"IEND"}, parts, name + " is a picture and nothing else")

    def test_3_the_sign_fills_the_safe_zone_and_the_ground_fills_the_icon(self):
        small, ground, front, one = (picture(name) for name in ICONS)
        y, x = np.mgrid[0:432, 0:432] + 0.5
        far = np.hypot(x - 216, y - 216)
        for layer in (front, one):
            ink = np.asarray(layer)[..., 3]
            self.assertEqual(0, ink[far > 133.5].max(), "nothing outside the 264 points that every phone shows")
            self.assertTrue(128 <= far[ink > 127].max() <= 132.5, "and it fills them (%.1f)" % far[ink > 127].max())
        self.assertEqual([255, 255, 255], np.asarray(one)[..., :3].min(axis=(0, 1)).tolist(), "white: the phone paints it")
        self.assertEqual([(226, 80, 58), (190, 58, 40)], corners(ground)[::3], "from the upper left to the lower right")
        # Android 7 shows icon_192: the two layers as a new phone shows them, their middle 288 points
        both = ground.convert("RGBA")
        both.alpha_composite(front)
        seen = both.convert("RGB").resize((192, 192), Image.LANCZOS, box=(72, 72, 360, 360))
        self.assertLess(np.abs(np.asarray(seen, float) - np.asarray(small, float)).mean(), 1.5)

    def test_4_the_other_pictures_stand_free(self):
        start = picture(BOOT)
        self.assertEqual({(14, 35, 41)}, {*corners(start), start.getpixel((256, 60)), start.getpixel((90, 256))}, "the start's ground")
        for name, wide in ((EMBLEM, 244), (LOGO, 892), (PAGE_SIGN, 252)):
            ink = picture(name).getchannel("A")
            self.assertEqual({0}, set(corners(ink)), name)
            x0, y0, x1, y1 = ink.point(lambda v: 255 * (v > 127)).getbbox()
            self.assertAlmostEqual(wide, x1 - x0, delta=2, msg=name)
            self.assertAlmostEqual(ink.height, y0 + y1, delta=2, msg=name + " stands in the middle")
        tab = picture(PAGE_TAB)
        self.assertEqual(3, len({tab.getpixel(p) for p in ((2, 32), (25, 25), (32, 50))}), "ground, face and water in the tab's icon")

    def test_5_the_panel_has_one_drawing_in_two_places(self):
        inner = re.search(r'<svg id="i-mark" class="art" viewBox="0 0 48 48">([\s\S]*?)</svg>', text(S + "admin/ui/index.html"))[1]
        tab = text(S + "admin/ui/icon.svg")
        self.assertIn('<rect width="64" height="64" rx="14" fill="#0e0b12"/>', tab)
        self.assertIn(">%s</g>" % inner, tab)
        self.assertNotRegex(inner, r"\bid=|url\(|style=|font|href", "the page shows it twice, so nothing in it goes by a name")
        for colour in (INK, CREAM, TEAL):
            self.assertIn('fill="%s"' % colour, inner)
        self.assertIn("for (const want of ['%s', '%s', '%s'])" % (INK, CREAM, TEAL), text(mark.PANEL_TEST))
        x, y, k = map(float, re.match(r'<g transform="translate\((\S+) (\S+)\) scale\((\S+)\)">', inner).groups())
        self.assertEqual((24, 24, 22.5), tuple(round(v, 1) for v in (x + 100 * k, y + 100 * k, 92 * k)), "in the middle, 45 of 48 wide")

    def test_6_the_tests_that_hold_the_files_are_told(self):
        held = dict(re.findall(r'\{ ProjectSetupIcons\.(\w+), "([0-9a-f]{64})" \}', text(mark.ICON_TEST)))
        self.assertEqual({slot: total(U + "Icons/" + name) for slot, name in mark.SLOTS.items()}, held)
        self.assertNotIn("byte for byte", text(mark.ICON_TEST), "they are not the first game's any more")
        differ = re.search(r"Dictionary<string, string> Differ = .*?\n {8}\};", text(mark.ART_TEST), re.S)[0]
        for name in PICTURES[:7]:
            self.assertEqual(1, differ.count('["%s"] = "' % name[len(U):]), name)
        licences = text(mark.LICENCES)
        self.assertEqual([1, 1, 0], [licences.count(w) for w in ("by tools/mark/mark.py from our own drawing", "boot_splash.png", "make_icon.py):")])
        shipped = licences[licences.index("\nSHIPPED IN THE APK\n"):licences.index("\nNOT SHIPPED")]
        self.assertIn("\n\nResources/Boot/boot_splash.png, ", shipped, "the start picture's folder begins an entry of its own")
        if shutil.which("node"):
            self.assertIn(total(PAGE_SIGN)[:10], text(S + "dl/src/assets.js"), "the download page's list of files")

    def test_7_a_second_run_changes_nothing_and_another_sign_takes_the_place(self):
        before = everything()
        code, said = run(GOODS, "--check")
        self.assertEqual(0, code, said)
        self.assertIn("all of it is in place", said)
        run(GOODS, "--write")
        self.assertEqual([], changed_since(before))
        code, said = run(LITTLE, "--check")
        self.assertEqual(1, code, "a water line that is half a point lower is another picture")
        self.assertRegex(said, r"OTHER +\S+/icon_fg_432\.png\n")
        self.assertRegex(said, r"same +\S+/icon_bg_432\.png\n")
        self.assertEqual(3, run(OTHERS, "--write")[0])
        self.assertEqual([(432 * 432, (14, 35, 41))], picture(ICONS[1]).getcolors(), "one colour of ground")
        y, x = np.nonzero(np.asarray(picture(ICONS[2]))[..., 3] > 127)
        self.assertAlmostEqual(0.9 * 132, np.hypot(x - 215.5, y - 215.5).max(), delta=1.5, msg="size 90")
        self.test_6_the_tests_that_hold_the_files_are_told()
        self.assertEqual(before.keys(), everything().keys())
        run(GOODS, "--write")
        self.assertEqual([], changed_since(before), "and back again")

    def test_8_the_website_gets_its_six_pictures_when_its_folder_is_there(self):
        at = os.path.join(REPO, mark.SITE)
        os.makedirs(at)
        plain = Image.linear_gradient("L").resize((1200, 630)).convert("RGB")
        plain.save(os.path.join(at, "share-1200x630.jpg"), quality=90)
        most = {"share-1200x630.jpg": 290, "logo-512.png": 60, "icon-192.png": 20, "icon-180.png": 20, "icon.svg": 6, "favicon.ico": 16}
        with open(os.path.join(at, "list.json"), "w") as f:
            json.dump([{"file": n, "max_kb": kb, "drawn": total(SHARE)[:12] if "share" in n else "0" * 12} for n, kb in most.items()], f)
        self.assertEqual(1, run(GOODS, "--check")[0])
        code, said = run(GOODS, "--write")
        self.assertEqual(0, code, said)
        for name, kb in most.items():
            self.assertLessEqual(len(data(mark.SITE + name)), kb * 1000, name)
        for name, side in (("logo-512.png", 512), ("icon-192.png", 192), ("icon-180.png", 180)):
            self.assertEqual(("PNG", (side, side)), kind(mark.SITE + name)[::2])
        with Image.open(os.path.join(at, "favicon.ico")) as ico:
            self.assertEqual({(16, 16), (32, 32), (48, 48)}, ico.ico.sizes())
            biggest = ico.ico.getimage((48, 48)).convert("RGBA").getchannel("A")
        self.assertEqual([0, 255], [biggest.getpixel((0, 0)), biggest.getpixel((24, 24))], "round corners")
        icon = text(mark.SITE + "icon.svg")
        self.assertRegex(icon, r'^<svg[^>]* viewBox="0 0 64 64">')
        self.assertIn('<rect width="64" height="64" rx="13" fill="url(#ground)"/>', icon)
        # the share picture: the sign in its corner, the rest as it was, and the site still knows it as its own drawing
        share, (x, y, n) = picture(SHARE), mark.Mark.STAMP
        self.assertEqual((1200, 630), share.size)
        apart = np.abs(np.asarray(share, float) - np.asarray(plain, float)).max(axis=2)
        self.assertGreater(apart[y:y + n, x:x + n].mean(), 60)
        self.assertLess(apart[:, x + n + 60:].mean(), 3)
        self.assertEqual(total(SHARE)[:12], json.loads(text(mark.SITE + "list.json"))[0]["drawn"])
        before = everything()
        self.assertEqual(0, run(GOODS, "--write")[0])
        self.assertEqual([], changed_since(before), "the sign goes on it once")
        # another sign needs the picture without one
        code, said = run(OTHERS, "--check")
        self.assertIn("share-1200x630.jpg has another sign already: put the picture without it into the folder as share.jpg", said)
        plain.save(os.path.join(OTHERS, "share.jpg"), quality=95)
        self.assertEqual((0, 0), (run(OTHERS, "--write")[0], run(OTHERS, "--check")[0]))
        apart = np.abs(np.asarray(picture(SHARE), float) - np.asarray(share, float))
        self.assertGreater(apart[y:y + n, x:x + n].mean(), 20)

    def test_9_the_sheet_shows_all_of_it(self):
        before = everything()
        sheet = os.path.join(TMP, "sheet.png")
        self.assertEqual(0, run(OTHERS, "--sheet", sheet)[0])
        self.assertEqual([], changed_since(before))
        with Image.open(sheet) as img:
            self.assertEqual((1800, 2160), img.size)
            self.assertGreater(len(img.resize((90, 108)).quantize(64).convert("RGB").getcolors()), 30)

    def test_9b_painted_pictures_go_where_there_is_room_and_the_drawn_sign_stays_where_it_was(self):
        run(OTHERS, "--write")
        before = everything()
        website = [mark.SITE + n for n in ("logo-512.png", "icon-192.png", "icon-180.png")]
        limits = json.loads(text(mark.SITE + "list.json"))
        with open(os.path.join(mark.ROOT, mark.SITE, "list.json"), encoding="utf-8") as f:
            real = {p["file"]: p["max_kb"] for p in json.load(f)}
        with open(os.path.join(REPO, mark.SITE, "list.json"), "w") as f:
            json.dump([dict(p, max_kb=real[p["file"]]) for p in limits], f)
        told = {mark.ICON_TEST, mark.LICENCES, mark.NOTICE, mark.SITE + "list.json"}
        code, said = run(PAINTS, "--write")
        self.assertEqual(0, code, said)
        self.assertEqual(sorted({*ICONS, LOGO, *website, SHARE, *told}), changed_since(before), "and nothing else")
        small, ground, front, one = (np.asarray(picture(name).convert("RGBA"), float) for name in ICONS)
        for name, there, own in (("back", ground, "icon_back.png"), ("front", front, "icon_front.png")):
            own = np.asarray(P_ICON[own], float)
            self.assertEqual(0, np.abs(there - own)[own[..., 3] > 0].max(), name + ": point for point")
        self.assertEqual(0, np.abs(one[..., 3] - np.asarray(P_ICON["icon_mono.png"], float)[..., 3]).max())
        self.assertEqual(255, one[..., :3].min(), "white: the phone paints it")
        whole = np.asarray(P_ICON["icon.png"].convert("RGB").resize((192, 192), Image.LANCZOS), float)
        self.assertLess(np.abs(small[..., :3] - whole).mean(), 1)
        for name, side in zip(website, (512, 192, 180)):
            self.assertEqual(("PNG", (side, side)), kind(name)[::2])
            shown = np.asarray(P_ICON["icon.png"].convert("RGB").resize((side, side), Image.LANCZOS), float)
            self.assertLess(np.abs(np.asarray(picture(name).convert("RGB"), float) - shown).mean(), 4, name)
        # the logo in its own form: the ink of 1078 x 498 points, never made bigger, four points of room round it
        logo = picture(LOGO)
        self.assertEqual(("RGBA", (1024, 480)), (logo.mode, logo.size))
        ink = logo.getchannel("A")
        self.assertEqual({0}, set(corners(ink)))
        x0, y0, x1, y1 = ink.point(lambda v: 255 * (v > 127)).getbbox()
        self.assertAlmostEqual((1078 / 498), (x1 - x0) / (y1 - y0), delta=0.02)
        self.assertAlmostEqual(1024, x0 + x1, delta=2)
        self.assertAlmostEqual(480, y0 + y1, delta=2)
        licences = text(mark.LICENCES)
        self.assertEqual([1, 1], [licences.count(w) for w in ("by tools/mark/mark.py from our own drawing",
                                                              "  The logo and the icon's picture are painted over our own drawings by an AI image model")])
        notice = text(mark.NOTICE)
        self.assertIn('"PICTURES - the outfits\' portraits', notice, "the scripts drew these, not the logo")
        self.assertIn("then mended by us: the logo, the app's icon and the large pictures of the first page", notice)
        self.assertEqual(0, run(PAINTS, "--check")[0])
        sheet = os.path.join(TMP, "painted.png")
        self.assertEqual(0, run(PAINTS, "--sheet", sheet)[0])
        with Image.open(sheet) as img:
            self.assertEqual((1800, 2160), img.size)
        run(OTHERS, "--write")
        self.assertNotIn("painted over our own drawings by an AI image model (through Meshy, meshy.ai, a paid account), and what it got wrong was",
                         text(mark.LICENCES), "drawn again: the licence list says so")
        self.assertIn('"PICTURES - the logo, the outfits\' portraits', text(mark.NOTICE))
        self.assertIn("then mended by us: the large pictures of the first page", text(mark.NOTICE))
        with open(os.path.join(REPO, mark.SITE, "list.json"), "w") as f:
            json.dump(limits, f)
        self.assertEqual([], [n for n in changed_since(before) if n not in (SHARE, mark.SITE + "list.json")])


class WhenItStops(unittest.TestCase):
    def test_a_plain_sentence_and_nothing_is_written(self):
        before = everything()
        for why, folder in WRONGS.items():
            with self.subTest(why):
                code, said = run(folder, "--write")
                self.assertEqual(2, code, said)
                self.assertIn(WRONG[why][1], said)
                self.assertEqual(1, said.count("\n"), "one sentence: " + said)
        self.assertEqual([], changed_since(before))

    def test_a_name_on_one_line_is_not_too_wide(self):
        code, said = run(LONG, "--check")
        self.assertEqual(1, code, "five times as wide as it is high: 43 of 68 points stay in the corner. " + said)

    def test_a_run_that_breaks_off_leaves_every_file_as_it_was(self):
        self.assertEqual(1, run(GOODS, "--check")[0], "there is something to write, and all of it is painted")
        before = everything()
        # the disk is full in the middle of a picture: here no file can get longer than 20,000 bytes
        most = resource.getrlimit(resource.RLIMIT_FSIZE)
        resource.setrlimit(resource.RLIMIT_FSIZE, (20000, most[1]))
        try:
            code, said = run(GOODS, "--write")
        finally:
            resource.setrlimit(resource.RLIMIT_FSIZE, most)
        self.assertEqual([], changed_since(before))
        self.assertEqual(2, code, said)
        self.assertRegex(said, r"^mark\.py: \S+ could not be written \(.+\): every file is as it was\.\n$")
        # or one of them cannot take its place, or somebody stops the tool there
        real = os.replace
        for what in (OSError(5, "Input/output error"), KeyboardInterrupt()):
            calls = []

            def third_fails(new, place):
                calls.append(place)
                if len(calls) == 3:
                    raise what
                real(new, place)

            with self.subTest(repr(what)), mock.patch("os.replace", third_fails):
                if isinstance(what, OSError):
                    self.assertEqual(2, run(GOODS, "--write")[0])
                else:
                    self.assertRaises(KeyboardInterrupt, run, GOODS, "--write")
                self.assertGreater(len(calls), 3, "the first two went back")
            self.assertEqual([], changed_since(before))

    def test_the_drawings_stay_outside_of_the_repository(self):
        code, said = run(os.path.join(REPO, S, "admin"), "--write")
        self.assertEqual(2, code)
        self.assertIn("lies inside the repository", said)

    def test_long_numbers_get_short_and_a_drawing_keeps_its_form(self):
        self.assertEqual("M0.123 0.679-1 0 1", mark.short("M0.1234.6789-0.99996-0.00001 1"))
        arc, line = "M9 9a5.12345 5.12345 0 01.12345.5z", "M9.00001 9.12345h.5z"
        folder = put("numbers", {"sign.svg": svg('<path d="%s"/><path d="%s"/>' % (arc, line))})
        self.assertEqual('<path d="%s"/><path d="M9 9.123h.5z"/>' % arc, mark.Drawing(folder, "sign.svg", web=True).inner)
        # drawn a thousand times as big and made small again; a line that lies under the colour
        kept = '<g transform="scale(0.000488281)" paint-order="stroke"><path d="M9 9h9v9z"/></g>'
        self.assertEqual(kept, mark.Drawing(put("made_small", {"sign.svg": svg(kept)}), "sign.svg", web=True).inner)
        # what is empty is no reason to stop: drawing programs write it into every file
        kept = '<path d="M9 9h9v9z" transform="matrix(1,0,0,1,1e-1,2) rotate(20 100 100)"/>'
        self.assertEqual(kept, mark.Drawing(put("a_program", {"sign.svg": svg('<defs id="d"/>' + kept)}), "sign.svg", web=True).inner)


if __name__ == "__main__":
    unittest.main(verbosity=2)
