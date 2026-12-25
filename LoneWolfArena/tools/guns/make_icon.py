#!/usr/bin/env python3
"""The glyph of the page GUNS for the lobby's bottom bar, from our own pistol's outline (Resources/Art/Hud/weapon_pistol.png, our
model seen from the side), white on clear like the other glyphs. Same input, same output."""
import os

from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.join(HERE, '..', '..', 'Unity', 'Assets', 'WolfArena', 'Resources', 'Art')
SIDE, BIG = 96, 8


def outline(name, wide):
    a = Image.open(os.path.join(ART, 'Hud', name + '.png')).convert('RGBA').getchannel('A')
    a = a.crop(a.getbbox())
    return a.resize((wide * BIG, round(a.height * wide * BIG / a.width)), Image.LANCZOS)


def main():
    a = outline('weapon_pistol', 86).point(lambda v: 255 if v > 90 else 0).filter(ImageFilter.MaxFilter(13))   # (thin parts stay)
    page = Image.new('L', (SIDE * BIG, SIDE * BIG), 0)
    page.paste(a, ((page.width - a.width) // 2, (page.height - a.height) // 2))
    a = page.rotate(10, Image.BICUBIC).resize((SIDE, SIDE), Image.LANCZOS)
    out = Image.merge('RGBA', [Image.new('L', a.size, 255)] * 3 + [a])
    out.save(os.path.join(ART, 'Hud', 'v_guns.png'), optimize=True)


main()
