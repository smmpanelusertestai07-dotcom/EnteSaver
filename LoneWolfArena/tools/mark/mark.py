#!/usr/bin/env python3
"""mark.py: the game's sign, from one drawing into every file that shows it.

    mark.py FOLDER --check | --sheet PICTURE.png | --write   [--root DIR]

FOLDER lies outside the repository and holds four files:
  sign.svg             the sign alone, see-through round it. Plain shapes and flat colours, no clip path, mask or gradient:
                       it also goes into web pages
  sign_one_colour.svg  the same sign as one shape; what the sign shows by a second colour is a gap in it
  logo.svg             the sign and the name side by side, see-through
  ground.txt           what the sign stands on in an icon:
                           colours E8452C C23A24     one or two of them
                           angle 135                 the way from the first to the second: 0 up, 90 right, 180 down
                           size 100                  may be left out: how much of the safe zone the sign fills, of 100
  (share.jpg or .png   the website's share picture without a sign; only wanted when the one in place has another sign)
It may hold PAINTED pictures too. They go where there is room for them; the drawn sign stays where it is small or has to be flat
(the start picture, the game's emblem, the panel, the download page, a browser's tabs):
  logo.png             the logo, see-through round it, in place of logo.svg
  icon.png             all of the icon, a square of 512 points or more, as a phone shows it, and with it its three layers of
                       432 x 432: icon_back.png, icon_front.png (see-through), icon_mono.png (its shape alone). All four or none

  --check   changes nothing and says what would change (exit 1), or that all is in place (exit 0)
  --sheet   one picture of all of it: the icon square, round, as a squircle and at 48 px, on a light and a dark screen, in
            one colour; the start picture, the corner of a loading page, the web pages' files
  --write   puts every file in its place and tells the tests that hold the old ones
  --root    the folder that holds LoneWolfArena/ (default: the one this file is in)

WHAT IT MAKES, each in the size and kind of the file it takes the place of: the launcher's four icons, the start picture, the
sign and the logo of the game's screens (Mark.unity), the admin panel's sign and tab (Mark.panel), the download page's sign and
tab (Mark.download_page), the website's icons and share picture (Mark.website; without its folder server/site it says "not
there yet"). A file with the same picture stays as it is, so the tool can be run again after every change of the drawing.

WHO IS TOLD (told): the tests with the icons' sums (ProjectSetupIconsTests), the list of pictures that are not the first
game's (UiArtTests), the panel's test that names the sign's colours, the licence list and the game's own notice (App/Licences.cs),
Unity/Tools/ported_from/mark.txt.

WHEN IT STOPS with a plain sentence, and nothing is written (exit 2): a file is missing or no drawing, holds letters in a font
that is not here, runs out of its frame or brings its own ground; the sign leaves the safe zone, or too little of its outline
stands out on its ground, on a dark or on a light one; the logo is too wide for its corner of a loading page; the one-colour
sign has two colours, is half see-through, is another sign, or loses what the sign shows by colour. The same when a file
cannot be written: those before it get their old bytes back, so the sign is never half in its places.
Exit 3: done, but something is open (it says what). Its test: python3 tools/mark/test_mark.py"""
from __future__ import annotations

import argparse
import base64
import hashlib
import io
import json
import math
import os
import re
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape, quoteattr

import numpy as np
from PIL import Image, ImageChops, ImageColor, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
GAME = "LoneWolfArena"
UNITY, SERVER = GAME + "/Unity/Assets/WolfArena/", GAME + "/server/"
SITE = SERVER + "site/pictures/"

LAYER, SAFE, SEEN = 432, 264, 288   # an icon's layer (108 dp), its safe zone (66 dp), what a phone shows of it (72 dp)
BOOT = (14, 35, 41)                 # the start picture's ground: the pages' ink (Unity: Palette.BootBackground)
DARK, LIGHT = BOOT, (243, 235, 216)  # the grounds the see-through sign has to stand out on
LOGO = (900, 266)
PAINTED_LOGO, SHOWN = (1024, 512), (768, 281)   # a painted logo has a form of its own: its file at most, and the first page's logo on
                                    # a screen of 2400 x 1080 (Loading.PlaceBigLogo): with fewer points it is blurred there
PAGE, CORNER = (1280, 720), (230, 68)  # the smallest screen in points, and the logo there: in the upper right corner of the first
                                    # picture, the login and the loading pages (Loading.PlaceLogo: 0.18 of the width)
LOW = 36                            # ... and the least height it must keep there
FINE = 1024                         # a drawing's frame is painted this many points wide or high, then made smaller
PAD = 0.25                          # painted round the frame too, in parts of it: what runs out of the frame is seen there
STANDS_OUT, OUTLINE = 3.0, 0.7      # contrast 3 : 1 along seven tenths of the outline ...
LINE = 0.06                         # ... at the edge itself, or behind a line round the sign that is this wide at most


class Wrong(Exception):
    """The drawing or its folder is not fit for use; the sentence says what to change (exit code 2)."""


def hexed(colour):
    return "#%02x%02x%02x" % tuple(int(v) for v in colour[:3])


# ================================================================ reading a drawing
SVG, XLINK = "{http://www.w3.org/2000/svg}", "{http://www.w3.org/1999/xlink}"
SHAPES = {"g", "path", "polygon", "polyline", "rect", "circle", "ellipse", "line"}
BY_NAME = {"defs", "clipPath", "mask", "use", "linearGradient", "radialGradient", "stop"}   # one part points at another's name (id)
LETTERS = {"text", "tspan"}
SKIP = {"title", "desc", "metadata"}
WHY_NOT = {"style": "a style sheet: write the colours at the shapes", "image": "a picture: shapes only", "script": "a script",
           "filter": "an effect: shapes and flat colours only", "foreignObject": "a piece of a web page: shapes only"}
COLOUR = {"fill", "stroke", "stop-color"}
PLACE = {"x", "y", "width", "height"}
SAYS = COLOUR | PLACE | set("""d points rx ry cx cy r x1 y1 x2 y2 fx fy transform opacity fill-opacity fill-rule clip-rule clip-path
    mask stroke-width stroke-linecap stroke-linejoin stroke-miterlimit stroke-dasharray stroke-dashoffset stroke-opacity offset
    stop-opacity gradientUnits gradientTransform spreadMethod clipPathUnits maskUnits maskContentUnits display visibility
    paint-order id""".split())
SAYS_LETTERS = set("""font-family font-size font-weight font-style letter-spacing text-anchor dominant-baseline dx dy
    textLength""".split())
LOST = {"transform-origin", "vector-effect", "mix-blend-mode", "marker", "marker-start", "marker-mid", "marker-end"}
TURNS = re.compile(r"none|(?:(?:matrix|translate|scale|rotate|skewX|skewY)\s*\([-+\d.eE,\s]*\)[\s,]*)*")     # not a style sheet's 20deg
LENGTHS = set("x y width height rx ry cx cy r x1 y1 x2 y2 dx dy stroke-width stroke-dasharray stroke-dashoffset".split())
OF_A_BOX = {"linearGradient", "radialGradient", "mask", "clipPath"}             # their lengths are parts of the shape, not of the frame
NO_NAME = {"serif", "sans-serif", "monospace", "cursive", "fantasy", "system-ui", "inherit", ""}
SHOWN_TWICE = ("The admin panel shows the sign twice on one page, and as soon as the first is hidden the second loses what it "
               "takes from there by name: draw the cut or shaded shapes themselves")


def short(text):
    """Numbers with three digits after the point at most."""
    def less(m):
        n = ("%.3f" % float(m.group(0))).rstrip("0").rstrip(".")
        n = "0" if n in ("-0", "") else n
        close = text[m.start() - 1:m.start()] in tuple("0123456789.")           # "1.23456.78901" are two numbers
        return " " + n if close and n[0] != "-" else n
    return re.sub(r"-?\d*\.\d{4,}(?![\d.]*e)", less, text)


def font_is_here(family):
    try:
        found = subprocess.run(["fc-list", family, "family"], capture_output=True, text=True, timeout=60)
    except (OSError, subprocess.TimeoutExpired):
        return False
    return bool(found.stdout.strip())


class Drawing:
    """One of the folder's SVG files: checked, cleaned, painted once (picture: RGBA) and measured. web: it also goes into web
    pages as it is, so it is shapes with flat colours and nothing else."""

    def __init__(self, folder, name, web=False):
        self.name, self.web, self.colours, self.picture = name, web, [], None
        try:
            root = ET.parse(os.path.join(folder, name)).getroot()
        except OSError:
            raise Wrong("%s is not in the folder." % name) from None
        except ET.ParseError as e:
            raise Wrong("%s does not read as a drawing: %s." % (name, e)) from None
        if root.tag != SVG + "svg":
            raise Wrong("%s is no SVG drawing." % name)
        self.frame = self.frame_of(root)
        self.inner = "".join(self.part(el, None) for el in root)
        own = self.words({k: v for k, v in root.attrib.items() if k not in PLACE | {"id"}}, "svg")
        if own:
            self.inner = "<g%s>%s</g>" % (own, self.inner)

    def frame_of(self, root):
        box = root.get("viewBox", "").replace(",", " ").split()
        try:
            x, y, w, h = [float(v) for v in box or ("0", "0", *(root.get(k, "").removesuffix("px") for k in ("width", "height")))]
        except ValueError:
            raise Wrong("%s has no frame: give its svg a viewBox." % self.name) from None
        if w <= 0 or h <= 0:
            raise Wrong("%s has an empty frame (viewBox)." % self.name)
        return x, y, w, h

    def part(self, el, font):
        """One element with all in it, as text: known shapes and what they say, nothing else."""
        if not isinstance(el.tag, str) or not el.tag.startswith(SVG):
            return ""                                                           # a remark, or a drawing program's own notes
        tag, text = el.tag[len(SVG):], ""
        if tag in SKIP or tag == "defs" and not len(el):
            return ""
        if tag in WHY_NOT:
            raise Wrong("%s holds %s." % (self.name, WHY_NOT[tag]))
        if self.web and tag in BY_NAME:
            raise Wrong("%s holds <%s>. %s." % (self.name, tag, SHOWN_TWICE))
        if tag in LETTERS:
            font = self.said(el.attrib).get("font-family", font)
            first = (font or "").split(",")[0].strip(" '\"")
            called = first or "without a name"
            if self.web:
                raise Wrong("%s writes with a font (%s), and the web pages do not have it: turn its letters into shapes."
                            % (self.name, called))
            if first in NO_NAME or not font_is_here(first):
                raise Wrong("%s needs a font that is not on this computer (%s): turn its letters into shapes." % (self.name, called))
            text = escape(el.text or "")
        elif tag not in SHAPES | BY_NAME:
            raise Wrong("%s holds <%s>, which this tool does not know: shapes and flat colours only." % (self.name, tag))
        inside = text + "".join(self.part(k, font) + (escape(k.tail or "") if tag in LETTERS else "") for k in el)
        words = self.words(el.attrib, tag)
        return "<%s%s>%s</%s>" % (tag, words, inside, tag) if inside else "<%s%s/>" % (tag, words)

    @staticmethod
    def said(attrib):
        """What an element says of itself, its style="..." taken apart."""
        out = {k: v for k, v in attrib.items() if k != "style"}
        for piece in attrib.get("style", "").split(";"):
            if ":" in piece:
                k, v = piece.split(":", 1)
                out[k.strip()] = v.strip()
        return out

    def words(self, attrib, tag):
        out = ""
        for k, v in self.said(attrib).items():
            v = " ".join(v.split())
            if k in ("href", XLINK + "href") or "url(" in v:
                if not re.fullmatch(r"#.+|url\(\s*['\"]?#[^'\")\s]+['\"]?\s*\)", v):
                    raise Wrong("%s needs another file (%s): everything has to be in the drawing."
                                % (self.name, os.path.basename(v.strip("url()'\" "))[:40]))
                if self.web:
                    raise Wrong("%s holds %s=\"%s\". %s." % (self.name, k, v, SHOWN_TWICE))
                k = "href" if k.endswith("href") else k
            if k == "filter" and v != "none":
                raise Wrong("%s holds %s." % (self.name, WHY_NOT["filter"]))
            if k.startswith("on"):
                raise Wrong("%s holds %s (%s)." % (self.name, WHY_NOT["script"], k))
            if k in LOST and v not in ("none", "normal", "0", "0 0", "0px 0px") or k == "transform" and not TURNS.fullmatch(v):
                raise Wrong("%s says %s=\"%s\", which this tool does not know, and without it the drawing is another one: draw the "
                            "shapes as they look." % (self.name, k, v))
            if k in LENGTHS and "%" in v and tag not in OF_A_BOX:
                raise Wrong("%s says %s=\"%s\", a part of the frame, and every file has another frame: write it as a number."
                            % (self.name, k, v))
            if k == "href" or k in SAYS and not (k == "id" and self.web) or tag in LETTERS and k in SAYS_LETTERS:
                if k in COLOUR and v not in ("none", "inherit", "transparent") and "url(" not in v:
                    v = self.colour(v)
                elif k in PLACE or k in ("d", "points") and not re.search("[aA]", v):
                    v = short(v)                                                # an arc's flags may stand without a space: left alone
                out += " %s=%s" % (k, quoteattr(v))
        return out

    def colour(self, v):
        try:
            c = ImageColor.getrgb(v)
        except ValueError:
            c = ()
        if len(c) != 3:
            raise Wrong("%s has the colour \"%s\": write it as #rrggbb." % (self.name, v[:30]))
        if hexed(c) not in self.colours:
            self.colours.append(hexed(c))
        return hexed(c)

    def document(self):
        """The whole drawing with room round its frame, for the browser: (svg, width, height)."""
        x, y, w, h = self.frame
        self.k = FINE / max(w, h)                                               # points for one of the drawing's units
        px, py = PAD * w, PAD * h
        return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="%g %g %g %g">%s</svg>'
                % (x - px, y - py, w + 2 * px, h + 2 * py, self.inner), round((w + 2 * px) * self.k), round((h + 2 * py) * self.k))

    def measure(self, picture):
        """Where the ink lies in the painted picture: its box, the box's middle (cx, cy) and the point farthest from it."""
        self.picture = picture
        a = np.asarray(picture)[..., 3]
        ys, xs = np.nonzero(a > 60)
        if not len(xs):
            raise Wrong("%s is empty." % self.name)
        x, y, w, h = self.frame
        x0, y0, x1, y1 = PAD * w * self.k, PAD * h * self.k, (1 + PAD) * w * self.k, (1 + PAD) * h * self.k     # the frame
        over = {"left": x0 - xs.min(), "top": y0 - ys.min(), "right": xs.max() + 1 - x1, "bottom": ys.max() + 1 - y1}
        out = [side for side, by in over.items() if by > 1.5]
        if out:
            raise Wrong("%s runs out of its own frame at the %s: make its viewBox bigger." % (self.name, " and the ".join(out)))
        if (a[round(y0):round(y1), round(x0):round(x1)] > 200).mean() > 0.97:
            raise Wrong("%s brings a ground of its own that fills its frame: only the drawing is wanted, see-through round it "
                        "(the ground is in ground.txt)." % self.name)
        self.w, self.h = int(np.ptp(xs)) + 1, int(np.ptp(ys)) + 1
        self.cx, self.cy = xs.min() + self.w / 2, ys.min() + self.h / 2
        d = np.hypot(xs + 0.5 - self.cx, ys + 0.5 - self.cy)
        self.far, self.far_at = float(d.max()), (xs[d.argmax()] - self.cx, ys[d.argmax()] - self.cy)
        self.middle = x + (self.cx - x0) / self.k, y + (self.cy - y0) / self.k  # the same middle in the drawing's own units

    def placed(self, w, h, scale):
        """On an empty picture of w x h points, the ink's middle in the middle; scale: points for one of self.picture's."""
        across, down = self.w * scale / 2, self.h * scale / 2
        x0, x1 = max(0, math.floor(w / 2 - across) - 2), min(w, math.ceil(w / 2 + across) + 2)
        y0, y1 = max(0, math.floor(h / 2 - down) - 2), min(h, math.ceil(h / 2 + down) + 2)
        box = [self.cx + (x0 - w / 2) / scale, self.cy + (y0 - h / 2) / scale,
               self.cx + (x1 - w / 2) / scale, self.cy + (y1 - h / 2) / scale]
        picture = self.picture
        more = math.ceil(max(0, -box[0], -box[1], box[2] - picture.width, box[3] - picture.height))
        if more:                                                                # made much smaller: a wider border round it
            picture = Image.new("RGBA", (picture.width + 2 * more, picture.height + 2 * more))
            picture.paste(self.picture, (more, more))
            box = [v + more for v in box]
        out = Image.new("RGBA", (w, h))
        out.paste(picture.resize((x1 - x0, y1 - y0), Image.BICUBIC, box=box), (x0, y0))
        return out

    def as_shapes(self, middle, scale):
        """The drawing for a web page: its ink's middle at `middle`, `scale` page units for one of self.picture's points."""
        s = scale * self.k
        x, y = (short("%.4f" % (at - own * s)) for at, own in zip(middle, self.middle))
        return '<g transform="translate(%s %s) scale(%s)">%s</g>' % (x, y, ("%.5f" % s).rstrip("0"), self.inner)


def opened(folder, name):
    """A picture of the folder, or None."""
    if not os.path.exists(os.path.join(folder, name)):
        return None
    try:
        with Image.open(os.path.join(folder, name)) as img:
            return img.convert("RGBA")
    except OSError:
        raise Wrong("%s does not read as a picture." % name) from None


class Painting(Drawing):
    """A painted picture in a drawing's place: see-through round it, measured and placed as one."""

    def __init__(self, name, picture):
        (w, h), self.name, self.k = picture.size, name, 1
        self.frame = 0, 0, w, h
        room = Image.new("RGBA", (round((1 + 2 * PAD) * w), round((1 + 2 * PAD) * h)))
        room.paste(picture, (round(PAD * w), round(PAD * h)))
        self.measure(room)


class PaintedIcon:
    """The icon as a painted picture: all of it, and the layers a phone lays on each other."""
    NAMES = "icon.png", "icon_back.png", "icon_front.png", "icon_mono.png"

    def __init__(self, parts):
        missing = [n for n, p in zip(self.NAMES, parts) if p is None]
        if missing:
            raise Wrong("%s is not in the folder: a painted icon is four pictures (%s), all of them or none."
                        % (missing[0], ", ".join(self.NAMES)))
        self.whole, self.back, self.front, one = parts
        if self.whole.width != self.whole.height or self.whole.width < 512:
            raise Wrong("icon.png is %d x %d: a square of 512 points at least is wanted." % self.whole.size)
        for name, layer in zip(self.NAMES[1:], parts[1:]):
            if layer.size != (LAYER, LAYER):
                raise Wrong("%s is %d x %d: a layer has %d x %d." % (name, *layer.size, LAYER, LAYER))
        if np.asarray(self.back)[..., 3].min() < 255:
            raise Wrong("icon_back.png is see-through in places: a phone shows it behind the icon, up to the edges.")
        y, x = np.mgrid[0:LAYER, 0:LAYER] + 0.5
        always = np.hypot(x - LAYER / 2, y - LAYER / 2) < SAFE / 2              # what every phone shows
        there = np.asarray(self.front)[..., 3] > 127
        if not 0.25 < there[always].mean() or there.mean() > 0.97:
            raise Wrong("icon_front.png covers %d of 100 parts of what every phone shows of an icon: it is the picture alone, "
                        "see-through round it." % round(100 * there[always].mean()))
        both = self.back.copy()
        both.alpha_composite(self.front)
        cut = (LAYER - SEEN) // 2
        seen, whole = (np.asarray(q.convert("RGB").resize((96, 96), Image.BOX), float)
                       for q in (both.crop((cut, cut, cut + SEEN, cut + SEEN)), self.whole))
        if np.abs(seen - whole).mean() > 12:
            raise Wrong("icon.png is another picture than icon_back.png with icon_front.png on it, its middle %d points." % SEEN)
        shape = np.asarray(one)
        if half_there(shape) > 0.02:
            raise Wrong("icon_mono.png is half see-through in places. A phone makes a flat tint of it: a point is there or it is not.")
        if (shape[..., 3] > 127)[always].mean() < 0.15 or ((shape[..., 3] > 127) & wider(there, 4)).sum() < 0.9 * (shape[..., 3] > 127).sum():
            raise Wrong("icon_mono.png is not the shape of icon_front.png.")
        self.one = Image.new("RGBA", (LAYER, LAYER), (255, 255, 255, 0))
        self.one.putalpha(one.getchannel("A"))


# ================================================================ painting: the browser that is installed here
PAINTED = {}


def browser():
    for name in (os.environ.get("CHROME", ""), "google-chrome", "google-chrome-stable", "chromium", "chromium-browser", "chrome",
                 "chrome-headless-shell"):
        if name and shutil.which(name):
            return shutil.which(name)
    raise Wrong("There is no Chrome or Chromium on this computer to paint the drawings with (its path can stand in CHROME).")


def paint(documents):
    """[(svg, width, height)] -> RGBA pictures. All in one go: the browser starts once."""
    new = [d for d in dict.fromkeys(documents) if d not in PAINTED]
    if new:
        places, x, y, row, wide = [], 0, 0, 0, 600
        for _, w, h in new:                                                     # side by side, in rows
            if x and x + w > 6400:
                x, y, row = 0, y + row, 0
            places.append((x, y))
            x, row = x + w, max(row, h)
            wide = max(wide, x)
        shot = photograph("".join(
            '<img style="left:%dpx;top:%dpx;width:%dpx;height:%dpx" src="data:image/svg+xml;base64,%s">'
            % (x, top, w, h, base64.b64encode(svg.encode()).decode()) for (svg, w, h), (x, top) in zip(new, places)), wide, y + row)
        for d, (x, top) in zip(new, places):
            PAINTED[d] = shot.crop((x, top, x + d[1], top + d[2]))
    return [PAINTED[d] for d in documents]


def photograph(body, wide, high):
    """A web page's picture, wide x high points, see-through where nothing is."""
    page = ("<!doctype html><meta charset=utf-8><style>html,body{margin:0;background:transparent}img{position:absolute;display:block}"
            '</style>%s<i style="position:absolute;left:0;top:%dpx;width:4px;height:4px;background:#f00"></i>' % (body, high))
    with tempfile.TemporaryDirectory() as tmp:
        html, png = os.path.join(tmp, "page.html"), os.path.join(tmp, "page.png")
        with open(html, "w", encoding="utf-8") as f:
            f.write(page)
        try:                                                                    # 300 more: its own bars take some of the height
            done = subprocess.run(
                [browser(), "--headless", "--no-sandbox", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1",
                 "--default-background-color=00000000", "--user-data-dir=" + os.path.join(tmp, "profile"),
                 "--window-size=%d,%d" % (wide, high + 300), "--screenshot=" + png, "file://" + html],
                stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, timeout=600)
        except subprocess.TimeoutExpired:
            raise Wrong("The browser did not end within ten minutes: try again when the computer is less busy.") from None
        if not os.path.exists(png):
            raise Wrong("The browser painted nothing: %s" % done.stderr.decode(errors="replace").strip()[-300:])
        with Image.open(png) as shot:
            shot = shot.convert("RGBA")
    if shot.width < wide or shot.height < high + 4 or shot.getpixel((2, high + 2)) != (255, 0, 0, 255):         # the red foot
        raise Wrong("The browser did not paint the whole page (%d x %d of %d x %d): try another one (CHROME)." % (*shot.size, wide, high))
    return shot


# ================================================================ the ground
class Ground:
    def __init__(self, folder):
        try:
            with open(os.path.join(folder, "ground.txt"), encoding="utf-8") as f:
                text = f.read()
        except OSError:
            raise Wrong("ground.txt is not in the folder: it names the colours the sign stands on in an icon.") from None
        text = re.sub(r"(?m)^\s*#(?![0-9A-Fa-f]{6}\b).*$", "", text)            # a line that begins with # is a remark
        self.colours, self.angle, self.size, key = [], 180.0, 100.0, ""
        for w in text.replace(",", " ").split():
            word = w.lower().rstrip(":=")
            if re.fullmatch(r"#?[0-9a-f]{6}", word):
                self.colours.append(ImageColor.getrgb("#" + word.lstrip("#")))
            elif word in ("colour", "colours", "color", "colors", "angle", "size"):
                key = word
            elif key in ("angle", "size") and re.fullmatch(r"-?\d+(\.\d+)?", word):
                setattr(self, key, float(word))
            else:
                raise Wrong("ground.txt says \"%s\": it is read as colours (rrggbb), an angle and a size." % w[:30])
        if not 1 <= len(self.colours) <= 2:
            raise Wrong("ground.txt has %d colours: one or two are wanted." % len(self.colours))
        if self.size <= 20:
            raise Wrong("ground.txt gives the sign size %g of 100: nobody would see it." % self.size)

    def ends(self, side, crop=SEEN):
        """Where the first and the second colour stand on a square of `side` that shows the middle `crop` of the layer."""
        s, c = math.sin(math.radians(self.angle)), math.cos(math.radians(self.angle))
        half = LAYER * (abs(s) + abs(c)) / 2 * side / crop
        return (side / 2 - s * half, side / 2 + c * half), (side / 2 + s * half, side / 2 - c * half)

    def square(self, side, crop=SEEN):
        """The ground as a picture: the middle `crop` points of the icon's layer on side x side points."""
        a, b = (np.array(c, float) for c in (self.colours * 2)[:2])
        (x0, y0), (x1, y1) = self.ends(side, crop)
        y, x = np.mgrid[0:side, 0:side] + 0.5
        t = ((x - x0) * (x1 - x0) + (y - y0) * (y1 - y0)) / ((x1 - x0) ** 2 + (y1 - y0) ** 2)
        return Image.fromarray((a + (b - a) * np.clip(t, 0, 1)[..., None] + 0.5).astype(np.uint8))

    def fill(self, side):
        """(a gradient or nothing, what "fill" says) for a square of a web page."""
        one = [hexed(c) for c in self.colours]
        if len(set(one)) == 1:
            return "", one[0]
        ends = [short("%.4f" % v) for end in self.ends(side) for v in end]
        return ('<linearGradient id="ground" gradientUnits="userSpaceOnUse" x1="%s" y1="%s" x2="%s" y2="%s"><stop stop-color="%s"/>'
                '<stop offset="1" stop-color="%s"/></linearGradient>' % (*ends, *one), "url(#ground)")


# ================================================================ is the drawing fit for use
def light_of(rgb):
    c = np.asarray(rgb, float) / 255
    c = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
    return c @ np.array([0.2126, 0.7152, 0.0722])


def wider(mask, by):
    """A yes-or-no picture with every yes made wider by so many points, to all sides."""
    img = Image.fromarray(mask.astype(np.uint8) * 255)
    for _ in range(by):
        img = img.filter(ImageFilter.MaxFilter(3))
    return np.asarray(img) > 0


def on_ground(picture, ground):
    """How much of the drawing's outline stands out from `ground` (a colour, or a picture of the same size), 0..1. A dark line
    round a light sign may sink into a dark ground: what lies close behind it counts."""
    a = np.asarray(picture, float)
    back = np.broadcast_to(np.asarray(ground, float), a.shape[:2] + (3,))
    alpha = a[..., 3:] / 255
    here, there = light_of(a[..., :3] * alpha + back * (1 - alpha)) + 0.05, light_of(back) + 0.05
    shape = a[..., 3] > 127
    stands = shape & (np.maximum(here, there) / np.minimum(here, there) >= STANDS_OUT)
    ys, xs = np.nonzero(shape)
    line = LINE * (max(np.ptp(xs), np.ptp(ys)) + 1)
    return float(wider(stands, max(2, round(line)))[shape & wider(~shape, 1)].mean())


def tight(d, side=320):
    """The drawing alone on a square, a few points of room round it."""
    return d.placed(side, side, (side - 12) / max(d.w, d.h))


def flat_colours(a):
    """(the picture's big flat colours, which one each point has (-1: none of them, or between two))."""
    solid = a[..., 3] > 250
    steps = a[..., :3] // 12
    keys = (steps[..., 0] * 64 + steps[..., 1]) * 64 + steps[..., 2]
    found, many = np.unique(keys[solid], return_counts=True)
    main = []
    for i in np.argsort(-many):
        c = np.median(a[..., :3][solid & (keys == found[i])], axis=0)
        if many[i] > 0.02 * solid.sum() and all(np.abs(c - m).max() > 30 for m in main):
            main.append(c)
    which = np.full(solid.shape, -1)
    for i, c in enumerate(main):
        which[solid & (np.abs(a[..., :3] - c).max(axis=2) < 24)] = i
    return main, which


def half_there(a):
    """How much of a shape is a patch that is half see-through (its soft edge is none)."""
    solid = a[..., 3] > 215
    half = (a[..., 3] > 40) & ~solid
    return (half & ~wider(~half, 2)).sum() / max(1, solid.sum())


def check_one_colour(one, sign):
    a, b = (np.asarray(tight(d)).astype(int) for d in (one, sign))
    side = a.shape[0]
    solid = a[..., 3] > 215
    main = np.median(a[..., :3][solid], axis=0)
    other = solid & (np.abs(a[..., :3] - main).max(axis=2) > 40)
    if other.sum() > 0.01 * solid.sum():
        raise Wrong("%s has two colours (%s and %s). A phone paints the whole shape in one tint and the second is lost: cut a gap "
                    "there instead." % (one.name, hexed(main), hexed(np.median(a[..., :3][other], axis=0))))
    if half_there(a) > 0.004:
        raise Wrong("%s is half see-through in places. A phone makes a flat tint of it: a point is there or it is not." % one.name)
    # the same sign? Gaps in it, and the line round it, may be missing in the one-colour one
    p, q = a[..., 3] > 127, b[..., 3] > 127
    inside, covered = (p & wider(q, 2)).sum() / p.sum(), (q & wider(p, round(LINE * side))).sum() / q.sum()
    if inside < 0.9 or covered < 0.7:
        raise Wrong("%s is not the sign of %s: laid on each other, %d of 100 parts of the first lie on the second and %d of 100 "
                    "parts of the second are covered." % (one.name, sign.name, round(100 * inside), round(100 * covered)))
    # where two colours of the sign meet, further in than a line round it, the one-colour sign needs a gap
    main, which = flat_colours(b)
    deep = ~wider(~q, round((LINE + 0.02) * side))
    gap = wider(~p, round(0.03 * side))
    meet = {}
    for dy, dx in ((0, 4), (4, 0)):                                             # neighbours, over the soft edge between them
        one_side, other_side = which[:side - dy, :side - dx], which[dy:, dx:]
        for y, x in zip(*np.nonzero((one_side >= 0) & (other_side >= 0) & (one_side != other_side))):
            at = y + dy // 2, x + dx // 2
            if deep[at]:
                meet.setdefault(tuple(sorted((one_side[y, x], other_side[y, x]))), []).append(bool(gap[at]))
    for (i, j), gaps in meet.items():
        if len(gaps) > 0.03 * side and np.mean(gaps) < 0.6:
            raise Wrong("%s loses a detail: %s shows it by its colours alone (%s beside %s), and in one tint they melt together. "
                        "Cut a gap between them." % (one.name, sign.name, hexed(main[i]), hexed(main[j])))


def check(sign, one, logo, ground):
    if ground.size > 100:
        side = "%s %s" % ("upper" if sign.far_at[1] < 0 else "lower", "left" if sign.far_at[0] < 0 else "right")
        raise Wrong("The sign leaves the safe zone: with size %g its end at the %s is %d points from the middle of the icon, and a "
                    "phone cuts off what is further out than %d. Size 100 just fits."
                    % (ground.size, side, round(SAFE / 2 * ground.size / 100), SAFE / 2))
    longer = max(sign.w, sign.h) / min(sign.w, sign.h)
    if longer > 2.2:
        raise Wrong("The sign is %.1f times as long as it is wide: at 48 px on a phone nothing of it could be read." % longer)
    icon = sign.placed(SEEN, SEEN, SAFE / 2 * ground.size / 100 / sign.far)
    share = on_ground(icon, np.asarray(ground.square(SEEN)))
    if share < OUTLINE:
        raise Wrong("Only %d of 100 parts of the sign's outline stand out on its own ground (%s): give one of them another colour."
                    % (round(100 * share), ", ".join(hexed(c) for c in ground.colours)))
    for d in (sign, logo):
        for back, name in ((DARK, "a dark ground"), (LIGHT, "a light ground")):
            share = on_ground(tight(d), back)
            if share < OUTLINE:
                raise Wrong("Too little contrast: on %s (%s) only %d of 100 parts of the outline of %s can be seen, %d are needed. "
                            "A thin line round it in another colour does it."
                            % (name, hexed(back), round(100 * share), d.name, round(100 * OUTLINE)))
    wide, tall = logo_frame(logo)
    high = round(min(CORNER[1], CORNER[0] * tall / wide)) * logo.h * logo_scale(logo) / tall
    if high < LOW:
        raise Wrong("The logo is too wide for the corner of a loading page: it is %.1f times as wide as it is high, and in its place of "
                    "%d x %d it would be only %d high; %d is the least. Put the name on two lines, or nearer to the sign."
                    % (logo.w / logo.h, *CORNER, int(high), LOW))
    check_one_colour(one, sign)


def logo_frame(logo):
    """The size of the logo's file: a drawn one's is the first game's, a painted one has its own form."""
    if not isinstance(logo, Painting):
        return LOGO
    if min(SHOWN[0] / logo.w, SHOWN[1] / logo.h) > 1:
        raise Wrong("%s is only %d x %d points without its empty border: %d wide or %d high at least, or it is blurred on a large phone."
                    % (logo.name, logo.w, logo.h, *SHOWN))
    k = min(1, (PAINTED_LOGO[0] - 8) / logo.w, (PAINTED_LOGO[1] - 8) / logo.h)
    return tuple(math.ceil((n * k + 8) / 4) * 4 for n in (logo.w, logo.h))


def logo_scale(logo):
    w, h = logo_frame(logo)
    return min((w - 8) / logo.w, (h - 8) / logo.h)


# ================================================================ the files
def shaped(side, kind):
    """The mask of an icon's form on side x side points: "round", "squircle", or a corner radius in points."""
    n = side * 8
    if kind == "squircle":
        v = np.abs((np.arange(n) + 0.5) / n * 2 - 1) ** 4
        mask = Image.fromarray(((v[None] + v[:, None]) <= 1).astype(np.uint8) * 255)
    else:
        mask = Image.new("L", (n, n), 0)
        ImageDraw.Draw(mask).rounded_rectangle((0, 0, n - 1, n - 1), n / 2 if kind == "round" else kind * 8, fill=255)
    return mask.resize((side, side), Image.BOX)


class Mark:
    """All pictures of one folder, made at once. files: path in the repository -> picture, or text; open: what has to wait."""

    def __init__(self, folder, root):
        self.folder, self.root, self.files, self.open = folder, root, {}, []
        self.ground = Ground(folder)
        self.sign, self.one = Drawing(folder, "sign.svg", web=True), Drawing(folder, "sign_one_colour.svg")
        painted, parts = opened(folder, "logo.png"), [opened(folder, name) for name in PaintedIcon.NAMES]
        if painted and os.path.exists(os.path.join(folder, "logo.svg")):
            raise Wrong("There is a painted logo.png and a drawn logo.svg: which of the two is the logo? Take the other one away.")
        self.logo = Painting("logo.png", painted) if painted else Drawing(folder, "logo.svg")
        self.painted = PaintedIcon(parts) if any(parts) else None
        drawn = [d for d in (self.sign, self.one, self.logo) if not isinstance(d, Painting)]
        for d, picture in zip(drawn, paint([d.document() for d in drawn])):
            d.measure(picture)
        check(self.sign, self.one, self.logo, self.ground)
        self.unity()
        self.panel()
        self.download_page()
        self.website()

    def path(self, name):
        return os.path.join(self.root, *name.split("/"))

    def data(self, name):
        try:
            with open(self.path(name), "rb") as f:
                return f.read()
        except OSError:
            return None

    def text(self, name):
        data = self.data(name)
        if data is None:
            raise Wrong("%s is not there: is %s the folder that holds %s/?" % (name, self.root, GAME))
        return data.decode()

    def round_scale(self, d):
        """The scale at which the drawing's farthest point touches the safe zone (or `size` of it) in the icon's layer."""
        return SAFE / 2 * self.ground.size / 100 / d.far

    def icon(self, side, tab=False):
        """The sign on its ground as a phone shows it, full to the edges; tab: for a browser's tab, where nothing is cut off."""
        out = self.ground.square(side).convert("RGBA")
        scale = 0.80 * side / max(self.sign.w, self.sign.h) if tab else self.round_scale(self.sign) * side / SEEN
        out.alpha_composite(self.sign.placed(side, side, scale))
        return out.convert("RGB")

    def square(self, side):
        """The icon as a phone shows it, full to the edges: painted, or the sign on its ground."""
        return self.painted.whole.convert("RGB").resize((side, side), Image.LANCZOS) if self.painted else self.icon(side)

    def alone(self, side, longest):
        return self.sign.placed(side, side, longest / max(self.sign.w, self.sign.h))

    def unity(self):
        icons, screens = UNITY + "Icons/", UNITY + "Resources/Art/UI/"
        front = self.sign.placed(LAYER, LAYER, self.round_scale(self.sign))
        shape = self.one.placed(LAYER, LAYER, self.round_scale(self.one)).getchannel("A")
        for layer in (front.getchannel("A"), shape):                            # what a phone may cut off is empty
            y, x = np.nonzero(np.asarray(layer) > 8)
            if np.hypot(x + 0.5 - LAYER / 2, y + 0.5 - LAYER / 2).max() > SAFE / 2 + 1.5:
                raise Wrong("The sign leaves the safe zone of %d points." % SAFE)
        ground, white = self.ground.square(LAYER, LAYER), Image.new("RGBA", (LAYER, LAYER), (255, 255, 255, 0))
        white.putalpha(shape)
        if self.painted:
            ground, front, white = self.painted.back.convert("RGB"), self.painted.front, self.painted.one
        start = Image.new("RGBA", (512, 512), BOOT + (255,))
        start.alpha_composite(self.alone(512, 300))
        self.files.update({
            icons + "icon_192.png": self.square(192), icons + "icon_bg_432.png": ground,
            icons + "icon_fg_432.png": front, icons + "icon_mono_432.png": white,
            UNITY + "Resources/Boot/boot_splash.png": start.convert("RGB"),
            screens + "emblem.png": self.alone(256, 244), screens + "logo.png": self.logo.placed(*logo_frame(self.logo), logo_scale(self.logo))})

    # ---------------------------------------------------------------- the panel: one drawing in the page and in its tab
    IN_PAGE = re.compile(r'(<svg id="i-mark" class="art" viewBox="0 0 48 48">)(.*?)(</svg>)', re.S)

    def panel(self):
        page, tab = self.text(SERVER + "admin/ui/index.html"), self.text(SERVER + "admin/ui/icon.svg")
        ground = re.search(r'<rect width="64" height="64" rx="14" fill="#[0-9a-f]{6}"/>', tab)
        if len(self.IN_PAGE.findall(page)) != 1 or not ground:
            raise Wrong("The admin panel's page or its icon.svg is not as this tool knows it: look at both and at Mark.panel().")
        mark = self.sign.as_shapes((24, 24), 45 / max(self.sign.w, self.sign.h))
        self.files[SERVER + "admin/ui/index.html"] = self.IN_PAGE.sub(lambda m: m.group(1) + mark + m.group(3), page)
        self.files[SERVER + "admin/ui/icon.svg"] = (
            '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64">%s<g transform="translate(6 6) scale(1.0833)">%s</g></svg>'
            % (ground.group(0), mark) + tab[len(tab.rstrip()):])

    def download_page(self):
        self.files[SERVER + "dl/site/emblem.webp"] = self.alone(264, 252)
        self.files[SERVER + "dl/site/icon.png"] = self.icon(64, tab=True)

    # ---------------------------------------------------------------- the website, once its folder is here
    SHARE, SIGNED = SITE + "share-1200x630.jpg", b"with the sign (tools/mark)"
    STAMP = 48, 44, 132                     # where the sign stands on the share picture, and how big

    def website(self):
        self.site, self.own_drawing = {}, None
        if self.data(SITE + "list.json") is None:
            self.open.append("%s is not there yet: the website's six pictures with the sign wait. Run this again when the folder "
                             "has come." % SITE)
            return
        self.site = {p["file"]: p for p in json.loads(self.text(SITE + "list.json"))}
        tabs = {}
        for side in (16, 32, 48):
            tabs[side] = self.icon(side, tab=True).convert("RGBA")
            tabs[side].putalpha(shaped(side, 13 * side / 64))
        gradient, fill = self.ground.fill(64)
        drawing = ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64">%s<rect width="64" height="64" rx="13" fill="%s"/>'
                   "%s</svg>\n" % (gradient, fill, self.sign.as_shapes((32, 32), 0.80 * 64 / max(self.sign.w, self.sign.h))))
        self.files.update({SITE + "logo-512.png": self.square(512), SITE + "icon-192.png": self.square(192),
                           SITE + "icon-180.png": self.square(180), SITE + "favicon.ico": tabs, SITE + "icon.svg": drawing})
        self.share_picture()

    def share_picture(self):
        """The sign in the corner of the share picture: of the folder's own one, or of the one in place while it has none."""
        own = [n for n in ("share.jpg", "share.png") if os.path.exists(os.path.join(self.folder, n))]
        there = self.data(self.SHARE)
        if own:
            with Image.open(os.path.join(self.folder, own[0])) as img:
                base = img.convert("RGB")
            if base.width < 1200 or base.height < 630:
                raise Wrong("%s is %d x %d: 1200 x 630 at least." % (own[0], *base.size))
            k = max(1200 / base.width, 630 / base.height)
            left, top = (base.width - 1200 / k) / 2, (base.height - 630 / k) / 2
            base = base.resize((1200, 630), Image.LANCZOS, box=(left, top, base.width - left, base.height - top))
            self.files[self.SHARE] = self.signed(base)
        elif there is not None:
            with Image.open(io.BytesIO(there)) as img:
                has_one, base = self.SIGNED in (img.info.get("comment") or b""), img.convert("RGB")
            if not has_one:
                self.files[self.SHARE] = self.signed(base)
                self.own_drawing = hashlib.sha256(there).hexdigest()[:12]
                return
            x, y, n = self.STAMP
            now, wanted = (np.asarray(p.crop((x + 20, y + 20, x + n - 20, y + n - 20)), float) for p in (base, self.signed(base)))
            if np.abs(now - wanted).mean() > 6:
                self.open.append("%s has another sign already: put the picture without it into the folder as share.jpg and run "
                                 "this again." % self.SHARE)

    def signed(self, base):
        x, y, n = self.STAMP
        mask = shaped(n, 0.22 * n)
        shade = Image.new("L", base.size, 0)
        shade.paste(mask.point(lambda v: v * 0.5), (x, y + 5))
        out = Image.composite(Image.new("RGB", base.size, (8, 16, 20)), base, shade.filter(ImageFilter.GaussianBlur(9)))
        out.paste(self.square(n), (x, y), mask)
        return out

    # ---------------------------------------------------------------- bytes, and are they the ones in place
    def packed(self, name, what):
        if isinstance(what, str):
            return what.encode()

        def save(picture, kind, **how):
            out = io.BytesIO()
            picture.save(out, kind, **how)
            return out.getvalue()

        kind = name.rsplit(".", 1)[1]
        most = 1000 * (self.site.get(name[len(SITE):], {}).get("max_kb", 0) if name.startswith(SITE) else 0)
        if kind == "png":
            out = save(what, "PNG", optimize=True)
            if most and len(out) > most:                                        # two colours of ground weigh: 256 of them do
                soft = Image.Dither.FLOYDSTEINBERG if self.painted else Image.Dither.NONE
                out = save(what.quantize(256, dither=soft), "PNG", optimize=True)
        elif kind == "webp":
            out = save(what, "WEBP", lossless=True, quality=100, method=6)
        elif kind == "ico":
            sides = sorted(what)
            out = save(what[sides[-1]], "ICO", sizes=[(n, n) for n in sides], append_images=[what[n] for n in sides[:-1]])
        else:
            for quality in (90, 86, 80, 72):
                out = save(what, "JPEG", quality=quality, optimize=True, progressive=True, comment=self.SIGNED)
                if not most or len(out) <= most:
                    break
        if most and len(out) > most:
            raise Wrong("%s would weigh %d KB, %d at most: a simpler drawing, or one colour of ground."
                        % (name, len(out) / 1000 + 1, most / 1000))
        return out

    def same(self, name, new):
        """Is what lies there this file, or one with the same picture (another Pillow packs the same points in other bytes)?"""
        old = self.data(name)
        if old is None or old == new or name.endswith((".html", ".svg", ".cs", ".txt", ".mjs", ".json")):
            return old == new

        def points(data):
            with Image.open(io.BytesIO(data)) as img:
                sides = sorted(img.ico.sizes()) if name.endswith(".ico") else [None]
                return [(img.mode, p.size, p.tobytes()) for p in ((img.ico.getimage(n) if n else img).convert("RGBA") for n in sides)]
        try:
            return points(old) == points(new)
        except OSError:
            return False


# ================================================================ the tests and lists that hold the old files
ICON_TEST = UNITY + "Tests/Editor/ProjectSetupIconsTests.cs"
ART_TEST = UNITY + "Tests/UI/UiArtTests.cs"
PANEL_TEST = SERVER + "admin/test/look.test.mjs"
LICENCES, NOTICE = UNITY + "Licences.txt", UNITY + "Scripts/App/Licences.cs"
NOTE = GAME + "/Unity/Tools/ported_from/mark.txt"
SLOTS = {"Main": "icon_192.png", "Background": "icon_bg_432.png", "Foreground": "icon_fg_432.png", "Monochrome": "icon_mono_432.png"}
WHY = {"Icons/icon_192.png": "the game's own sign (tools/mark/mark.py)", "Icons/icon_bg_432.png": "the same: its ground",
       "Icons/icon_fg_432.png": "the same: the sign alone", "Icons/icon_mono_432.png": "the same in one colour",
       "Resources/Boot/boot_splash.png": "the same on the start's ground", "Resources/Art/UI/emblem.png": "the same, see-through",
       "Resources/Art/UI/logo.png": "the game's own sign and name (tools/mark/mark.py)"}
NOTE_TEXT = """# The game's own sign and name, where the first game's were. No line names a file of the first game, so Tools/port_meter.py
# counts none of it.
NEW IN UNITY, no Godot source: THE SIGN AND THE NAME
  Icons/icon_192.png, icon_bg_432.png, icon_fg_432.png, icon_mono_432.png, Resources/Boot/boot_splash.png,
  Resources/Art/UI/emblem.png and logo.png are made by tools/mark/mark.py from one drawing of our own. Sizes, kinds, names
  and .meta files are the first game's; a painted logo alone has a size of its own (1024 x 512 at most). A drawn sign lies
  inside the launcher's safe zone (264 of 432 points, round); of a painted icon a phone cuts off what lies outside.
  Tests: Tests/Editor/ProjectSetupIconsTests.cs (their sums), Tests/UI/UiArtTests.cs (Differ).
"""
LICENCE_ENTRY = """Resources/Boot/boot_splash.png, Resources/Art/UI/emblem.png, Resources/Art/UI/logo.png and Icons/ - the sign and the name
  Made for this game by tools/mark/mark.py from our own drawing: ours.
"""
PAINTED_TOO = """  %s painted over our own drawings by an AI image model (through Meshy, meshy.ai, a paid account), and what it got wrong was
  mended by us. No photo and no picture of others went in, and no person of the real world is shown.
"""


def licence_entry(mark):
    painted = ["the logo"] * isinstance(mark.logo, Painting) + ["the icon's picture"] * bool(mark.painted)
    words = " and ".join(painted) + (" are" if len(painted) == 2 else " is")
    return LICENCE_ENTRY + (PAINTED_TOO % (words[0].upper() + words[1:]) if painted else "")


def told(mark, data):
    """What the tests and lists say once the new files (path -> bytes) lie there: path -> text. Every place is found by what
    stands there; one that is not as this tool knows it stops the tool, and nothing is written."""
    out = {}

    def tell(name, *changes):
        """changes: (a pattern, what comes in its place, must it be there); each only as often as it stands there."""
        text = mark.text(name)
        for pattern, new, needed in changes:
            text, n = re.subn(pattern, new, text)
            if needed and not n:
                raise Wrong("%s is not as this tool knows it (nothing is like %s): look at it and at told()." % (name, pattern[:60]))
        out[name] = text

    def total(name):
        return hashlib.sha256(data[name]).hexdigest()

    tell(ICON_TEST,
         *((r'(\{ ProjectSetupIcons\.%s, ")[0-9a-f]{64}(" \})' % slot, r"\g<1>%s\2" % total(UNITY + "Icons/" + name), True)
           for slot, name in SLOTS.items()),
         (r"the Godot(\s+// )game's files byte for byte at their sizes, imported",
          r"our own\1sign (tools/mark/mark.py) at the Godot game's sizes, imported", False),
         (r"The Godot game's assets/icon files at the lane's pin \(Tools/ported_from/smallui\.txt\), SHA-256\.",
          "The icons with the game's own sign, as tools/mark/mark.py made them (the Godot game's no more), SHA-256.", False),
         (r'": the Godot game\'s assets/icon/" \+ Path\.GetFileName\(path\) \+ ", byte for byte"', '": as tools/mark/mark.py made it"', False))
    before = mark.text(ART_TEST)
    rows = "".join('            ["%s"] = "%s",\n' % row for row in WHY.items() if '["%s"] = ' % row[0] not in before)
    tell(ART_TEST, (r"(static readonly Dictionary<string, string> Differ = [^\n]*\n *\{\n)", r"\1" + rows, True))
    wanted = ", ".join("'%s'" % c for c in mark.sign.colours[:3])
    tell(PANEL_TEST,
         (r"for \(const want of \[[^\]]*\]\) assert\.ok\(fills\.has\(want\), `the mark has the [a-z]+'s ",
          "for (const want of [%s]) assert.ok(fills.has(want), `the mark has the sign's " % wanted, True),
         (r"the emblem's colours \(assets/icon/emblem: its orange ring and face, its yellow eyes, its\n *// dark lines\), none",
          "the sign's own colours (tools/mark/mark.py puts it here from one drawing), none", False))
    tell(LICENCES,
         (r"music\), Resources/Boot/boot_splash\.png\n", "music)\n", False),
         (r"; the boot splash: tools/media/make_icon\.py\)", ")", False),
         (r"the logo and the \w+ emblem,", "the logo and the emblem,", False),
         # an entry of its own, the last of what ships: each folder of pictures has one that begins with it (LicencesTests)
         (re.escape(LICENCE_ENTRY.split("\n")[0]) + r"\n(?:  [^\n]*\n)+", licence_entry(mark), False)
         if LICENCE_ENTRY.split("\n")[0] in mark.text(LICENCES) else
         (r"\n\nNOT SHIPPED \(", "\n\n" + licence_entry(mark) + "\nNOT SHIPPED (", True))
    painted = ["the logo"] * isinstance(mark.logo, Painting) + ["the app's icon"] * bool(mark.painted)
    tell(NOTICE,
         (r'"PICTURES - (?:the logo, )?the outfits', '"PICTURES - %sthe outfits' % ("" if "the logo" in painted else "the logo, "), True),
         (r"mended by us: (?:the logo, the app's icon and |the logo and |the app's icon and )?the large pictures",
          "mended by us: %sthe large pictures" % (", ".join(painted) + " and " if painted else ""), True))
    out[NOTE] = NOTE_TEXT
    # the website counts a picture as its own first drawing by its sum: signed, it still is that one
    if mark.own_drawing and mark.site.get("share-1200x630.jpg", {}).get("drawn") == mark.own_drawing:
        tell(SITE + "list.json", ('"%s"' % mark.own_drawing, '"%s"' % total(mark.SHARE)[:12], True))
    return out


# ================================================================ the sheet: everything beside each other
class Sheet:
    WIDE = 1800
    PAPER, WORDS = (30, 34, 38), (214, 218, 220)

    def __init__(self, mark):
        self.mark, self.img = mark, Image.new("RGB", (self.WIDE, 2160), self.PAPER)
        self.draw = ImageDraw.Draw(self.img)
        self.small, self.head = ImageFont.load_default(17), ImageFont.load_default(24)

    def say(self, x, y, text, fill=WORDS, font=None):
        self.draw.text((x, y), text, font=font or self.small, fill=fill)

    def put(self, picture, x, y, mask=None, size=None):
        picture = picture.convert("RGBA")
        if size:
            picture = picture.resize(size, Image.LANCZOS)
        if mask is not None:
            picture.putalpha(ImageChops.multiply(picture.getchannel("A"), mask))
        self.img.paste(picture, (x, y), picture)

    def screen(self, x, y, w, h, top, bottom=None):
        t = np.linspace(0, 1, h)[:, None, None]
        rows = np.array(top) * (1 - t) + np.array(bottom or top) * t
        self.img.paste(Image.fromarray(np.broadcast_to(rows, (h, w, 3)).astype(np.uint8)), (x, y))

    def make(self):
        self.the_icon()
        self.the_game()
        return self.img.crop((0, 0, self.WIDE, self.the_web_pages()))

    def the_icon(self):
        m, icons = self.mark, UNITY + "Icons/"
        self.say(40, 24, "THE ICON", font=self.head)
        both = m.files[icons + "icon_bg_432.png"].convert("RGBA")
        both.alpha_composite(m.files[icons + "icon_fg_432.png"])
        d = ImageDraw.Draw(both)
        for r, c in ((SAFE / 2, (255, 255, 255, 190)), (SEEN / 2, (0, 0, 0, 150))):
            d.ellipse((LAYER / 2 - r, LAYER / 2 - r, LAYER / 2 + r, LAYER / 2 + r), outline=c, width=2)
        self.put(both, 40, 66, size=(324, 324))
        self.say(40, 396, "both layers. White: the safe zone,")
        self.say(40, 418, "black: what a round phone shows")
        for i, (kind, name) in enumerate((("round", "round"), ("squircle", "squircle"), (44, "square with round corners"))):
            self.put(m.square(216), 420 + i * 250, 66, shaped(216, kind))
            self.say(420 + i * 250, 290, name)
        edge = (LAYER - SEEN) // 2
        shape = m.files[icons + "icon_mono_432.png"].getchannel("A").resize((132, 132), Image.LANCZOS, box=(edge, edge, LAYER - edge, LAYER - edge))
        for i, (ground, tint) in enumerate((((214, 227, 216), (24, 56, 40)), ((38, 50, 44), (190, 220, 200)),
                                            ((255, 220, 205), (110, 40, 24)))):
            tile = Image.new("RGB", (132, 132), ground)
            tile.paste(tint, (0, 0, 132, 132), shape)
            self.put(tile, 420 + i * 160, 326, shaped(132, "round"))
        self.say(900, 380, "in one colour, as a phone tints it")
        self.put(m.files[icons + "icon_192.png"], 1190, 66)
        self.say(1190, 264, "icon_192.png (Android 7)")
        self.put(m.files[icons + "icon_mono_432.png"], 1410, 66, size=(192, 192))
        self.say(1410, 264, "icon_mono_432.png")
        for x, top, bottom, name, ink in ((40, (236, 230, 214), (170, 190, 196), "ON A LIGHT SCREEN", (40, 50, 54)),
                                          (920, (22, 34, 42), (10, 12, 18), "ON A DARK SCREEN", self.WORDS)):
            self.screen(x, 486, 840, 210, top, bottom)
            self.say(x + 20, 498, name + " at 72, 48, 36 and 24 px", fill=ink)
            at = x + 24
            for side in (72, 48, 36, 24):
                for kind in ("round", "squircle", side * 0.2):
                    self.put(m.square(side), at, 610 - side // 2, shaped(side, kind))
                    at += side + 14
                at += 20

    def the_game(self):
        files = self.mark.files
        emblem, logo = files[UNITY + "Resources/Art/UI/emblem.png"], files[UNITY + "Resources/Art/UI/logo.png"]
        self.say(40, 722, "THE GAME", font=self.head)
        self.put(files[UNITY + "Resources/Boot/boot_splash.png"], 40, 764, size=(384, 384))
        self.say(40, 1154, "the start picture (512 px)")
        for i, back in enumerate((DARK, LIGHT, (112, 122, 126))):
            self.screen(450, 764 + i * 132, 132, 124, back)
            self.put(emblem, 458, 768 + i * 132, size=(116, 116))
        self.say(450, 1162, "emblem.png")
        for i, back in enumerate((DARK, LIGHT)):
            self.screen(610, 764 + i * 200, 640, 192, back)
            k = min(608 / logo.width, 180 / logo.height)
            self.put(logo, 626, 770 + i * 200, size=(round(logo.width * k), round(logo.height * k)))
        self.say(610, 1166, "logo.png (%d x %d)" % logo.size)
        # a loading page: its upper right corner at its own size, and all of it, small
        self.screen(1280, 764, 480, 140, (30, 44, 50), (58, 64, 64))
        self.on_a_page(logo, 1, 1760, 764)
        self.say(1296, 866, "the corner of a loading page at its size: %d x %d" % CORNER)
        self.screen(1280, 924, 480, 270, (30, 44, 50), (120, 104, 84))
        self.on_a_page(logo, 480 / PAGE[0], 1760, 924)
        self.say(1296, 1164, "all of the page")

    def on_a_page(self, logo, scale, right, top):
        """As the game does it (Loading.PlaceLogo): 0.06 of the width from the right edge, 0.022 of the height from the top."""
        k = min(CORNER[0] / logo.width, CORNER[1] / logo.height) * scale
        w, h = round(logo.width * k), round(logo.height * k)
        self.put(logo, right - round(0.06 * PAGE[0] * scale) - w, top + round(0.022 * PAGE[1] * scale), size=(w, h))

    def the_web_pages(self):
        """Returns where the sheet ends."""
        m, files, page = self.mark, self.mark.files, SERVER + "dl/site/"
        self.say(40, 1216, "THE WEB PAGES", font=self.head)
        tab, inner = files[SERVER + "admin/ui/icon.svg"], Mark.IN_PAGE.search(files[SERVER + "admin/ui/index.html"]).group(2)
        shown = [(tab, 192, 40, 1262), (tab, 32, 246, 1262),
                 ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48">%s</svg>' % inner, 144, 308, 1270)]
        if m.site:
            shown += [(files[SITE + "icon.svg"], n, x, y) for n, x, y in ((192, 1052, 1262), (34, 1264, 1262), (16, 1264, 1310))]
        self.screen(300, 1262, 160, 160, (14, 11, 18))
        for (_, _, x, y), shot in zip(shown, paint([(svg, n, n) for svg, n, _, _ in shown])):
            self.put(shot, x, y)
        self.say(40, 1462, "the panel's tab (icon.svg) and its page (i-mark)")
        self.screen(500, 1262, 300, 192, (16, 20, 24))
        self.put(files[page + "emblem.webp"], 520, 1290, size=(132, 132))
        self.put(files[page + "emblem.webp"], 680, 1290, size=(36, 36))
        self.put(files[page + "icon.png"], 680, 1350)
        self.say(500, 1462, "the download page: 132, 36 px, its tab")
        if not m.site:
            self.say(840, 1290, "the website (server/site): not there yet")
            return 1500
        self.put(files[SITE + "logo-512.png"], 840, 1262, size=(192, 192))
        for n, x in ((16, 1320), (32, 1350), (48, 1396)):
            self.put(files[SITE + "favicon.ico"][n], x, 1262)
        self.put(files[SITE + "icon-180.png"], 1470, 1262, size=(120, 120))
        self.say(840, 1462, "the website: logo-512.png, icon.svg at 192, 34 and 16, favicon.ico, icon-180.png")
        if m.SHARE not in files:
            return 1500
        self.put(files[m.SHARE], 40, 1510)
        self.say(1270, 1520, "the share picture with the sign")
        return 2160


# ================================================================ the run
def run(args):
    folder, root = os.path.realpath(args.folder), os.path.realpath(args.root)
    if not os.path.isdir(folder):
        raise Wrong("There is no folder %s." % args.folder)
    if os.path.commonpath([folder, root]) == root:
        raise Wrong("The folder lies inside the repository: the drawings stay outside of it.")
    mark = Mark(folder, root)
    if args.sheet:
        Sheet(mark).make().save(args.sheet, optimize=True)
        print("the sheet is %s" % args.sheet)
    else:
        data = {}
        for name, what in mark.files.items():
            new = mark.packed(name, what)
            data[name] = mark.data(name) if mark.same(name, new) else new
        data.update({name: text.encode() for name, text in told(mark, data).items()})
        changed = {name: new for name, new in data.items() if mark.data(name) != new}
        if args.write:
            put_all(mark, changed)
        for name in data:
            print("%-5s  %s" % ("same" if name not in changed else "NEW" if args.write else "OTHER", name))
        if args.write:
            tell_the_download_page(mark, changed)
        if not changed:
            print("all of it is in place")
    for line in mark.open:
        print("OPEN   " + line)
    return (3 if mark.open else 0) if args.write else 1 if args.check and changed else 0


def put_all(mark, files):
    """All of `files` (path -> bytes) or none: each is made beside its place first (.tmp: a Unity that is open looks away), then
    they take their places. When one cannot, those that have taken theirs get their old bytes back."""
    old, beside = {name: mark.data(name) for name in files}, {name: mark.path(name) + ".tmp" for name in files}

    def make(name, data):
        with open(beside[name], "wb") as f:
            f.write(data)

    name = ""
    try:
        for name, data in files.items():
            os.makedirs(os.path.dirname(beside[name]), exist_ok=True)
            make(name, data)
        for name in files:
            os.replace(beside[name], mark.path(name))
    except BaseException as e:
        for back, data in old.items():
            if mark.data(back) != data:
                if data is None:
                    os.remove(mark.path(back))
                else:
                    make(back, data)
                    os.replace(beside[back], mark.path(back))
        if isinstance(e, OSError):
            raise Wrong("%s could not be written (%s): every file is as it was." % (name, e.strerror)) from None
        raise
    finally:
        for at in beside.values():
            if os.path.exists(at):
                os.remove(at)


def tell_the_download_page(mark, changed):
    """Its worker keeps the sums of its files."""
    if any(name.startswith(SERVER + "dl/site/") for name in changed):
        try:
            subprocess.run(["node", "dl/tools/site_assets.mjs"], cwd=mark.path(SERVER), check=True, stdout=subprocess.DEVNULL)
            print("NEW    %sdl/src/assets.js" % SERVER)
        except (OSError, subprocess.CalledProcessError):
            mark.open.append("the download page has not been told: cd %s && node dl/tools/site_assets.mjs" % SERVER)


def main(argv):
    p = argparse.ArgumentParser(prog="mark.py", description="The game's sign, from one drawing into every file that shows it.")
    p.add_argument("folder")
    what = p.add_mutually_exclusive_group(required=True)
    what.add_argument("--check", action="store_true")
    what.add_argument("--sheet", metavar="PICTURE.png")
    what.add_argument("--write", action="store_true")
    p.add_argument("--root", default=ROOT)
    try:
        return run(p.parse_args(argv))
    except (Wrong, OSError, UnicodeDecodeError) as e:                           # the last two: a file that nobody can read or write
        print("mark.py: %s" % e, file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
