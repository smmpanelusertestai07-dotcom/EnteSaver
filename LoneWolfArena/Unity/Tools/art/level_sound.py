#!/usr/bin/env python3
"""The sound of a new level (UI/Screens/Results): four china bowls with water in them, struck one after the other, each higher than the
one before. Worked out here from nothing but sines (numpy), no recording and no sample goes in; the same every time.

  python3 Tools/art/level_sound.py                 make Resources/Audio/Pages/level_up.wav (22,050 Hz, one channel, 16 bit)
  python3 Tools/art/level_sound.py --out <file>    make it there instead (to listen to)
  python3 Tools/art/level_sound.py --check         say whether the game's file is what this script makes (exit 1: not)"""
import argparse
import io
import os
import sys
import wave

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
FILE = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources", "Audio", "Pages", "level_up.wav"))
RATE, LONG, PEAK = 22050, 1.25, 0.85
BOWLS = [(0.00, 523.25, 0.62), (0.10, 659.25, 0.70), (0.20, 783.99, 0.80), (0.33, 1046.50, 1.00)]     # when, how high, how hard
PARTIALS = [(1.00, 1.00, 0.42), (2.71, 0.34, 0.16), (5.15, 0.16, 0.07), (8.43, 0.07, 0.035)]          # of the note: how high, how loud, how long


def bowl(t, high, hard):
    """One stroke: its partials die one after the other, the highest first; the water lets the tone sink a hair at the start."""
    out = np.zeros_like(t)
    on = t >= 0
    u = t[on]
    for ratio, loud, dies in PARTIALS:
        bend = 1.0 + 0.006 * np.exp(-u / 0.03)
        phase = 2.0 * np.pi * np.cumsum(high * ratio * bend) / RATE
        shimmer = 1.0 + 0.10 * np.sin(2.0 * np.pi * 5.5 * u) * np.minimum(u / 0.15, 1.0)
        out[on] += loud * np.sin(phase) * np.exp(-u / dies) * shimmer
    out[on] *= 1.0 - np.exp(-u / 0.0012)
    return out * hard


def sound():
    t = np.arange(int(LONG * RATE)) / RATE
    s = sum(bowl(t - at, high, hard) for at, high, hard in BOWLS)
    room = np.zeros_like(s)
    for late, part in ((0.031, 0.22), (0.047, 0.17), (0.071, 0.12), (0.103, 0.08)):
        n = int(late * RATE)
        room[n:] += s[:-n] * part
    s = (s + room) * np.clip((LONG - t) / 0.25, 0.0, 1.0)
    return np.round(s / np.max(np.abs(s)) * PEAK * 32767.0).astype("<i2")


def wav(data):
    b = io.BytesIO()
    with wave.open(b, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(data.tobytes())
    return b.getvalue()


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--out", default=FILE)
    ap.add_argument("--check", action="store_true")
    o = ap.parse_args()
    made = wav(sound())
    if o.check:
        same = os.path.exists(FILE) and open(FILE, "rb").read() == made
        print("level_up.wav " + ("is what this script makes" if same else "is NOT what this script makes"))
        return 0 if same else 1
    with open(o.out, "wb") as f:
        f.write(made)
    print("%s: %.2f s, %d bytes" % (os.path.basename(o.out), LONG, len(made)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
