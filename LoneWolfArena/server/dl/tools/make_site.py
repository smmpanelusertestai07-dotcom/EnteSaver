#!/usr/bin/env python3
"""Makes the download site's pictures and fonts (server/dl/site/) from the game's own files.

    cd LoneWolfArena
    tools/qa/capture.sh <dir1> 1560x720 screens                              (the wardrobe)
    tools/qa/capture.sh <dir2> 1560x720 script:res://tests/shots_results.gd   (the results)
    tools/qa/capture.sh <dir3> 1560x720 script:res://tests/shots_site.gd      (the lobby, the fight)
    cd server
    python3 dl/tools/make_site.py --shots <dir1> --shots <dir2> --shots <dir3>

(tests/shots_site.gd plays the lobby and HUD tours as a player sees them: without the FPS counter
the HUD tour shows for itself, and without the lobby's wallet bar.)

Writes into dl/site/ (then runs node dl/tools/site_assets.mjs, which writes dl/src/assets.js):
  hero.webp, hero-m.webp     the key art (assets/ui/keyart_clean.jpg, rendered from the game's own
                             3D assets by tools/media/make_keyart.py): 1920 x 1080 whatever its
                             size, and its middle square (1080 x 1080) for phones
  emblem.webp                the wolf emblem (assets/icon/emblem_1024.png), 264 px (its largest
                             place on the page is 92 px on a phone, 120 px on a desktop)
  icon.png                   the app icon (assets/icon/icon_512.png), 64 px: the browser tab's
  shot-<name>.webp, -m.webp, -s.webp
                             the screenshots of SHOTS below, 1200, 960 and 640 px wide: the page
                             (src/page.js SHOTS, which says what each shows) lets the browser take
                             the one its screen needs (640: a 720p phone or a desktop; 960: most
                             1080p phones), and a tap opens the 1200 px one full size
  bebas.woff2, rajdhani-700.woff2
                             the game's title and UI fonts (assets/fonts: Bebas Neue, Rajdhani
                             Bold; SIL Open Font License 1.1, their copyright and licence kept in
                             the font's name table), cut down to the Latin letters the page uses
Keep the PNGs out of the repository; only the files above are committed. Pick screenshots with no
money in them (no COINS, DIAMONDS, prizes or prices: the page never talks about money).

Needs Pillow (with WebP) and fontTools with brotli: pip install pillow fonttools brotli. These make
the files; the site and the server do not depend on them.
"""
from __future__ import annotations

import argparse
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageOps

HERE = Path(__file__).resolve().parent
DL = HERE.parent
SITE = DL / "site"
GAME = DL.parent.parent  # LoneWolfArena/

# site name -> (capture PNG, crop box in its pixels (left, top, right, bottom) or None: the whole
# frame). Every crop keeps the frame's 1560 x 720 shape (13:6).
SHOTS = {
    "fight": ("hud_15_kill.png", None),
    "squad": ("l14_group_lobby.png", None),
    "pick": ("hud_01_pick.png", None),
    "victory": ("res_online_1.png", None),
    "results": ("res_online_2.png", None),
    "wardrobe": ("02_bundles.png", None),
}
# width -> (file suffix, height, WebP quality)
SHOT_SIZES = {1200: ("", 554, 80), 960: ("-m", 443, 78), 640: ("-s", 295, 78)}

# The characters the page's text uses (Basic Latin and a few marks): the fonts keep only these.
UNICODES = list(range(0x20, 0x7F)) + [0xA0, 0xA9, 0xB7, 0xD7, 0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2026, 0x2192]
FONTS = {"bebas.woff2": "title.ttf", "rajdhani-700.woff2": "ui_bold.ttf"}


def find(name: str, dirs: list[Path]) -> Path:
    for d in dirs:
        if (d / name).is_file():
            return d / name
    sys.exit(f"make_site: {name} is in none of the --shots folders")


def webp(im: Image.Image, path: Path, quality: int) -> None:
    im.save(path, "WEBP", quality=quality, method=6)
    print(f"  {path.name}: {im.size[0]}x{im.size[1]}, {path.stat().st_size // 1024} KB")


def shots(dirs: list[Path]) -> None:
    for old in SITE.glob("shot-*.webp"):  # a screenshot the page no longer shows
        if old.stem.removesuffix("-s").removesuffix("-m").removeprefix("shot-") not in SHOTS:
            old.unlink()
            print(f"  removed {old.name}")
    for name, (png, box) in SHOTS.items():
        im = Image.open(find(png, dirs)).convert("RGB")
        if box:
            im = im.crop(box)
        for w, (suffix, h, quality) in SHOT_SIZES.items():
            webp(im.resize((w, h), Image.LANCZOS), SITE / f"shot-{name}{suffix}.webp", quality)


def hero() -> None:
    # 1920 x 1080 whatever size the key art is (the page says so: src/page.js hero), cut to 16:9
    # around its middle if it is not
    art = ImageOps.fit(Image.open(GAME / "assets/ui/keyart_clean.jpg").convert("RGB"), (1920, 1080), Image.LANCZOS)
    webp(art, SITE / "hero.webp", 72)
    # phones: its middle square (today the fighter on its left, clear of the emblem the page puts at
    # the bottom middle, and the one waiting on the container on its right)
    webp(art.crop((420, 0, 1500, 1080)), SITE / "hero-m.webp", 70)


def icons() -> None:
    em = Image.open(GAME / "assets/icon/emblem_1024.png").convert("RGBA")
    em.resize((264, 264), Image.LANCZOS).save(SITE / "emblem.webp", "WEBP", quality=80, alpha_quality=80, method=6)
    print(f"  emblem.webp: {(SITE / 'emblem.webp').stat().st_size // 1024} KB")
    ic = Image.open(GAME / "assets/icon/icon_512.png").convert("RGB")
    ic.resize((64, 64), Image.LANCZOS).save(SITE / "icon.png", "PNG", optimize=True)
    print(f"  icon.png: {(SITE / 'icon.png').stat().st_size // 1024} KB")


def fonts() -> None:
    from fontTools import subset
    from fontTools.ttLib import TTFont

    for out, src in FONTS.items():
        opts = subset.Options()
        opts.flavor = "woff2"
        opts.layout_features = ["kern", "liga", "calt"]
        opts.name_IDs = ["*"]  # the copyright and the licence stay in the font (OFL)
        opts.name_languages = ["*"]
        opts.name_legacy = True
        opts.hinting = False
        font = TTFont(GAME / "assets/fonts" / src)
        sub = subset.Subsetter(opts)
        sub.populate(unicodes=UNICODES)
        sub.subset(font)
        font.flavor = "woff2"
        font.save(SITE / out)
        print(f"  {out}: {(SITE / out).stat().st_size // 1024} KB")


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--shots", action="append", type=Path, default=[], help="a folder of capture PNGs (again for more)")
    ap.add_argument("--only", default="hero,icons,fonts,shots", help="which parts to make (hero,icons,fonts,shots)")
    a = ap.parse_args()
    parts = set(a.only.split(","))
    SITE.mkdir(exist_ok=True)
    if "hero" in parts:
        hero()
    if "icons" in parts:
        icons()
    if "fonts" in parts:
        fonts()
    if "shots" in parts:
        if not a.shots:
            sys.exit("make_site: --shots <folder of capture PNGs> is needed for the screenshots")
        shots(a.shots)
    subprocess.run(["node", str(HERE / "site_assets.mjs")], check=True)
    total = sum(p.stat().st_size for p in SITE.iterdir() if p.is_file())
    print(f"site/: {total // 1024} KB in all")


if __name__ == "__main__":
    main()
