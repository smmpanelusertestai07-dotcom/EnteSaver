"""The horn that sounds when the flood starts to come: our own synthesis, no recording (numpy only).

Two steady blasts, a short one and a long one, of three notes sounded together, as a locomotive's horn has them: no note
slides up or down, so it can never be taken for a siren. A short hall rings after it. Writes the game's file with ffmpeg:

    python3 make_water_horn.py [out.ogg]     (default: the game's own, Resources/Audio/Water/water_horn.ogg)
"""
import os
import subprocess
import sys

import numpy as np

SR = 44100
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Unity", "Assets", "WolfArena", "Resources",
                   "Audio", "Water", "water_horn.ogg")
NOTES = (233.1, 293.7, 349.2)        # Hz: B flat, D, F
BLASTS = ((0.0, 0.50), (0.68, 1.15))  # s: when, how long
LENGTH = 2.75                        # s
PEAK = 10 ** (-1.8 / 20)             # (Unity packs the file anew: its loudest sample comes out up to 0.7 dB higher)


def shape(y, gain_at):
    """`y` through a filter given as gains (dB) at frequencies (Hz), straight lines between them on a log scale."""
    n = len(y) + SR // 2
    f = np.maximum(np.fft.rfftfreq(n, 1 / SR), 1.0)
    db = np.interp(np.log(f), np.log([p[0] for p in gain_at]), [p[1] for p in gain_at])
    return np.fft.irfft(np.fft.rfft(y, n) * 10 ** (db / 20), n)[:len(y)]


def blast(sec, rng):
    n = int(sec * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)
    for i, note in enumerate(NOTES):
        # the reeds speak a little flat for the first twentieth of a second
        f = note * (1 - 0.012 * np.exp(-t / 0.022)) * (1 + 0.0012 * np.sin(2 * np.pi * (4.1 + i) * t + i))
        ph = 2 * np.pi * np.cumsum(f) / SR + i
        for k in range(1, 16):
            if note * k < 9000:
                y += np.sin(k * ph + 0.4 * k) / k ** 0.8 * (1.0 if k % 2 else 0.75)
    air = shape(rng.standard_normal(n), [(100, -60), (500, -6), (1400, 0), (3500, -6), (9000, -30)])
    y = y / np.abs(y).max() + 0.05 * air / np.abs(air).max()
    return y * np.minimum(1, t / 0.03) ** 1.5 * np.minimum(1, (sec - t) / 0.09)


def make():
    rng = np.random.default_rng(1220)
    y = np.zeros(int(LENGTH * SR))
    for at, sec in BLASTS:
        b = blast(sec, rng)
        i = int(at * SR)
        y[i:i + len(b)] += b
    y = shape(y, [(60, -40), (180, -8), (300, 0), (800, 3), (1700, 4), (3200, 0), (6000, -10), (12000, -40)])
    # the hall: noise that dies away in a second, its high notes first
    n = int(1.1 * SR)
    t = np.arange(n) / SR
    ring = rng.standard_normal(n) * 10 ** (-3 * t / 1.0)
    dull = shape(ring, [(80, -30), (250, 0), (2000, -3), (6000, -18), (15000, -50)])
    dull[:int(0.018 * SR)] = 0
    m = 2 ** int(np.ceil(np.log2(len(y) + n)))
    wet = np.fft.irfft(np.fft.rfft(y, m) * np.fft.rfft(dull, m), m)[:len(y)]
    y = y / np.sqrt(np.mean(y ** 2)) + 0.28 * wet / np.sqrt(np.mean(wet ** 2))
    # a rounded top, as loud as the game's other calls
    y = np.tanh(1.15 * y / np.percentile(np.abs(y), 99.5))
    y *= np.minimum(1, (LENGTH - np.arange(len(y)) / SR) / 0.25)
    return y / np.abs(y).max() * PEAK


if __name__ == "__main__":
    out = sys.argv[1] if len(sys.argv) > 1 else OUT
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    pcm = np.round(make() * 32767).astype("<i2").tobytes()
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "s16le", "-ar", str(SR), "-ac", "1", "-i", "-", "-map_metadata", "-1",
                    "-fflags", "+bitexact", "-flags:a", "+bitexact", "-c:a", "libvorbis", "-q:a", "6", out], input=pcm, check=True)
    print("wrote", os.path.normpath(out), os.path.getsize(out), "bytes")
