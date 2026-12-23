#!/usr/bin/env python3
"""The test of make_pictures.py and of the pictures it put into the game: their size and kind, that they read small, that
no two look alike, that a name can stand on the name cards, and that the files are what the script draws.
Run: python3 Tools/look/test_make_pictures.py"""
import os
import sys
import tempfile
import unittest

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_pictures as mp  # noqa: E402

FACES = [n for n, p in mp.PICTURES.items() if p[1] == mp.AVATARS]
CARDS = [n for n, p in mp.PICTURES.items() if p[1] == mp.BANNERS]


def picture(name):
    with Image.open(mp.place(name)) as img:
        img.load()
        return img


def grey(img, size=None):
    img = img.convert("RGB")
    if size:
        img = img.resize(size, Image.LANCZOS)
    return np.asarray(img, float) @ np.array([0.2126, 0.7152, 0.0722])


def busy(g):
    """How much a picture changes from point to point, on average."""
    return float(np.hypot(np.diff(g, axis=1)[:-1], np.diff(g, axis=0)[:, :-1]).mean())


class Pictures(unittest.TestCase):
    def test_every_picture_lies_in_the_game_in_its_size(self):
        for name, (_, _, w, h, _) in mp.PICTURES.items():
            with self.subTest(name):
                img = picture(name)
                self.assertEqual(img.size, (w, h))
                self.assertTrue(os.path.exists(mp.place(name) + ".meta"), "Unity's settings for it")

    def test_the_eight_profile_pictures_are_full_squares(self):
        self.assertEqual(len(FACES), 8)
        for name in FACES:
            with self.subTest(name):
                self.assertEqual(picture(name).mode, "RGB")

    def test_a_profile_picture_reads_at_44_points(self):
        for name in FACES:
            with self.subTest(name):
                g = grey(picture(name), (44, 44))
                dark, light = np.percentile(g, (10, 97))
                self.assertLess(dark, 45, "something dark in it")
                self.assertGreater(light, 105, "something bright in it")

    def test_no_two_profile_pictures_look_alike(self):
        small = {n: np.asarray(picture(n).convert("RGB").resize((16, 16), Image.BOX), float) for n in FACES}
        for i, a in enumerate(FACES):
            for b in FACES[i + 1:]:
                with self.subTest(a + " and " + b):
                    self.assertGreater(np.abs(small[a] - small[b]).mean(), 22)

    def test_a_name_reads_on_a_name_card(self):
        self.assertEqual(len(CARDS), 4)
        for name in CARDS:
            with self.subTest(name):
                self.assertEqual(picture(name).mode, "RGB")
                g = grey(picture(name))
                left, right = g[40:160, 20:270], g[:, 300:]
                self.assertLess(np.percentile(left, 98), 110, "white letters stand out on the left half")
                self.assertLess(busy(left), 0.5 * busy(right), "calm there: the picture is on the right")
                self.assertGreater(np.percentile(right, 98), 110, "something bright on the right")

    def test_the_wave_of_light_is_one_grey_channel_and_leaves_its_edges_black(self):
        img = picture("aura_wolf")
        self.assertEqual(img.mode, "L")
        a = np.asarray(img)
        self.assertEqual(max(a[:2].max(), a[-2:].max(), a[:, :2].max(), a[:, -2:].max()), 0)

    def test_the_badge_is_a_round_plate_with_one_cut_corner_and_reads_at_28_points(self):
        img = picture("badge_elim")
        self.assertEqual(img.mode, "RGBA")
        alpha = np.asarray(img)[..., 3]
        self.assertEqual(max(alpha[0].max(), alpha[-1].max(), alpha[:, 0].max(), alpha[:, -1].max()), 0, "clear of its edges")
        self.assertEqual(alpha[192, 192], 255)
        at = [alpha[y, x] for x, y in ((62, 62), (322, 62), (322, 322), (62, 322))]                # 184 points from the middle
        self.assertEqual([a > 200 for a in at], [False, True, True, True], "the upper left corner is cut")
        small = np.asarray(img.resize((28, 28), Image.LANCZOS), float)
        red = (small[..., 0] > 150) & (small[..., 0] > 1.8 * small[..., 2]) & (small[..., 3] > 200)
        self.assertGreater(red.sum(), 40, "the vermilion flash")
        dark = (small[..., :3].max(axis=2) < 80) & (small[..., 3] > 200)
        self.assertGreater(dark.sum(), 60, "on a dark plate")

    def test_the_badge_is_a_flash_of_six_spikes_and_no_red_star(self):
        t = np.radians(np.arange(0, 360, 0.5))
        for size in (384, 86, 28):                                                              # drawn, on a small phone, tiny
            a = np.asarray(picture("badge_elim").resize((size, size), Image.LANCZOS), float)
            y, x = (size / 2 + np.stack([np.sin(t), np.cos(t)]) * 0.25 * size).astype(int)      # a ring half way out on the spikes
            on = (a[y, x, 0] > 150) & (a[y, x, 0] > 1.8 * a[y, x, 2])
            self.assertEqual(6, int((on & ~np.roll(on, 1)).sum()), "%d points wide: five would be an order's star" % size)
            self.assertGreater(a[size // 2, size // 2, :3].min(), 170, "white hot in the middle")

    def test_the_files_are_what_the_script_draws(self):
        for name in mp.PICTURES:                                                                # all: a helper may serve many (a minute)
            with self.subTest(name):
                d = mp.apart(mp.draw(name), mp.place(name))
                self.assertIsNotNone(d)
                self.assertLess(d, 0.5)

    def test_every_run_draws_the_same(self):
        for name in ("howler", "claw_mark"):
            with self.subTest(name):
                self.assertEqual(mp.draw(name, 1).tobytes(), mp.draw(name, 1).tobytes())

    def test_a_picture_that_did_not_change_is_not_written_again(self):
        whole = dict(mp.PICTURES)
        try:
            fn, folder, w, h, _ = whole["howler"]
            mp.PICTURES["howler"] = (fn, folder, w, h, 1)
            with tempfile.TemporaryDirectory() as out:
                self.assertEqual(mp.main(["howler", "--out", out, "--check"]), 1, "not there yet")
                self.assertEqual(os.listdir(out), [], "--check writes nothing")
                self.assertEqual(mp.main(["howler", "--out", out]), 0)
                path = mp.place("howler", out)
                os.utime(path, (1, 1))
                self.assertEqual(mp.main(["howler", "--out", out]), 0)
                self.assertEqual(os.path.getmtime(path), 1)
                self.assertEqual(mp.main(["howler", "--out", out, "--check"]), 0)
        finally:
            mp.PICTURES.clear()
            mp.PICTURES.update(whole)


if __name__ == "__main__":
    unittest.main()
