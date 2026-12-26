#!/usr/bin/env python3
"""The sounds of a match's big moments and the menus' tap, made by this script alone (no recording, no sample): a second and a
third kill, a knock, going down oneself, a mate down, a man back on his feet, a round won, a round lost, the match point, the last
five seconds before the flood, the counter's yes and no, and a tap on wood. Mono, 44.1 kHz, 16 bit, peak -1 dB, into the app's
Resources/Audio.

    python3 make_match_sounds.py            writes them all
    python3 make_match_sounds.py --check    says how long and how loud each is and whether the file is what the script makes;
                                            writes nothing

Where each is played and how loud: Arena.Round.cs, Arena.TeamRounds.cs, OnlineArenaView.cs, RoundSounds.cs, HudShop.cs."""
import os
import sys
import wave

import numpy as np

RATE = 44100
PEAK = 10 ** (-1.0 / 20)
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Unity", "Assets", "WolfArena", "Resources", "Audio")

# (a hanging disc of brass, struck with a hammer: how high its tones lie over the lowest, how strong, how long each rings)
DISC = ((1.0, 1.0, 1.0), (1.51, 0.55, 0.8), (2.09, 0.7, 0.62), (2.83, 0.45, 0.42), (3.61, 0.38, 0.3), (4.74, 0.25, 0.2), (6.2, 0.16, 0.12))
# (a small bell with a clean note: octave, the third over it, the twelfth)
BELL = ((1.0, 1.0, 1.0), (2.0, 0.5, 0.7), (2.4, 0.16, 0.45), (3.0, 0.3, 0.5), (4.16, 0.2, 0.3), (5.43, 0.16, 0.2), (8.1, 0.08, 0.08))


def span(s):
    return np.arange(int(round(s * RATE))) / RATE


def note(n):
    """The pitch of a piano's key (69: the A of 440 Hz)."""
    return 440.0 * 2.0 ** ((n - 69) / 12.0)


def struck(t, at, freq, tones, ring, soft=0.0, beat=0.7):
    """Metal struck at `at` s: its tones at once, the high ones over first. `soft`: a hammer with cloth on it (fewer high tones).
    Each tone is two that lie `beat` Hz apart: it hovers, as a cast piece does."""
    u = np.maximum(t - at, 0.0)
    on = np.where(t < at, 0.0, np.minimum(u / (0.0008 + 0.004 * soft), 1.0))
    y = np.zeros(len(t))
    for k, (up, strong, long) in enumerate(tones):
        f = freq * up
        if f > 15000:
            continue
        strong = strong * np.exp(-soft * 1.1 * k)
        hover = 0.72 * np.sin(2 * np.pi * f * u + 0.7 * k) + 0.28 * np.sin(2 * np.pi * (f + beat * (1 + 0.4 * k)) * u + 1.9 * k)
        y += strong * hover * np.exp(-u / (ring * long))
    return y * on


def click(t, at, low, fall, seed):
    """The hammer's own knock: a breath of noise above `low` Hz."""
    u = np.maximum(t - at, 0.0)
    n = np.random.default_rng(seed).standard_normal(len(t))
    f = np.fft.rfftfreq(len(t), 1.0 / RATE)
    n = np.fft.irfft(np.fft.rfft(n) * np.clip((f - low * 0.6) / (low * 0.4), 0, 1) * np.clip((13000 - f) / 4000, 0, 1), len(t))
    return np.where(t < at, 0.0, n * np.exp(-u / fall))


def drum(t, at, high, low, fall, seed, skin=0.25):
    """A big drum: its pitch falls from `high` to `low` Hz as the skin comes to rest; the stick on the skin before it."""
    u = np.maximum(t - at, 0.0)
    f = low + (high - low) * np.exp(-u / 0.028)
    body = np.sin(2 * np.pi * np.cumsum(np.where(t < at, 0.0, f)) / RATE) * np.exp(-u / fall) * np.minimum(u / 0.0015, 1.0)
    second = 0.3 * np.sin(2 * np.pi * np.cumsum(np.where(t < at, 0.0, f * 1.59)) / RATE) * np.exp(-u / (fall * 0.45))
    return np.where(t < at, 0.0, body + second) + skin * click(t, at, 300, 0.006, seed) * 0.35


def board(t, at, freq):
    """A knuckle on a hollow board: four tones that are over at once."""
    u = np.maximum(t - at, 0.0)
    y = np.zeros(len(t))
    for up, strong, fall in ((1.0, 1.0, 0.045), (2.3, 0.5, 0.022), (3.9, 0.28, 0.012), (6.1, 0.12, 0.006)):
        y += strong * np.sin(2 * np.pi * freq * up * u) * np.exp(-u / fall)
    return np.where(t < at, 0.0, y * np.minimum(u / 0.0006, 1.0))


def sink(t, at, high, low, fast, fall, on=0.02, over=(0.34, 0.12)):
    """A soft tone that sinks from `high` to `low` Hz (`fast` s: how soon) and dies away (`fall` s). `over`: how strong its octave
    and the tones over it are (a phone's small speaker has nothing under 300 Hz: there the ear hears a low tone by these)."""
    u = np.maximum(t - at, 0.0)
    turn = 2 * np.pi * np.cumsum(np.where(t < at, 0.0, low + (high - low) * np.exp(-u / fast))) / RATE
    y = np.sin(turn) + sum(strong * np.sin((k + 2) * turn + 0.4 + 0.7 * k) for k, strong in enumerate(over))
    return np.where(t < at, 0.0, y * np.minimum(u / on, 1.0) * np.exp(-u / fall))


def breath(t, at, come, go, low, high, seed):
    """Air or cloth: noise between `low` and `high` Hz that comes in `come` s and goes in `go` s."""
    n = np.random.default_rng(seed).standard_normal(len(t))
    f = np.fft.rfftfreq(len(t), 1.0 / RATE)
    n = np.fft.irfft(np.fft.rfft(n) / (1.0 + (low / np.maximum(f, 1.0)) ** 4) / (1.0 + (f / high) ** 4), len(t))
    u = t - at
    return n / np.abs(n).max() * np.where(u < 0, 0.0, np.where(u < come, np.sin(np.pi / 2 * np.clip(u / come, 0, 1)) ** 2, np.exp(-(u - come) / go)))


def hall(x, seed, size=0.35, much=0.12):
    """A little of the hall: the sound thrown back many times, duller each time."""
    n = int(size * 2.2 * RATE)
    t = np.arange(n) / RATE
    back = np.random.default_rng(seed).standard_normal(n) * np.exp(-t / (size * 0.42))
    back[: int(0.011 * RATE)] = 0.0
    f = np.fft.rfftfreq(n, 1.0 / RATE)
    back = np.fft.irfft(np.fft.rfft(back) / (1.0 + (f / 2600.0) ** 2) * np.clip(f / 180.0, 0, 1), n)
    back /= np.sqrt((back ** 2).sum())
    m = len(x) + n
    return x + much * np.fft.irfft(np.fft.rfft(x, m) * np.fft.rfft(back, m), m)[: len(x)]


def warm(x, much=1.4):
    return np.tanh(x / np.abs(x).max() * much)


def kill_2():
    """The second one of a round: two bell notes going up."""
    t = span(0.9)
    y = 0.75 * struck(t, 0.0, note(83), BELL, 0.13) + 1.0 * struck(t, 0.13, note(88), BELL, 0.22)
    y += 0.10 * click(t, 0.0, 2500, 0.004, 5) + 0.12 * click(t, 0.13, 2500, 0.004, 6)
    return hall(warm(y, 1.0), 7, 0.4, 0.14)


def kill_3():
    """The third: three notes going up, and a drum under the last."""
    t = span(1.1)
    y = 0.65 * struck(t, 0.0, note(83), BELL, 0.12) + 0.8 * struck(t, 0.11, note(88), BELL, 0.14) + 1.0 * struck(t, 0.22, note(92), BELL, 0.24)
    y += 0.10 * (click(t, 0.0, 2500, 0.004, 5) + click(t, 0.11, 2500, 0.004, 6) + click(t, 0.22, 2500, 0.004, 8))
    y = y / np.abs(y).max() + 0.85 * drum(t, 0.22, 150, 72, 0.16, 9)
    return hall(warm(y, 1.3), 10, 0.45, 0.14)


def knock():
    """He goes down on his knees: a dull thud, and a short low bell that says it is not over."""
    t = span(0.35)
    y = drum(t, 0.0, 170, 62, 0.06, 11, 0.15) + 0.42 * struck(t, 0.012, note(76), BELL, 0.075, 0.4)
    return hall(warm(y, 1.5), 12, 0.2, 0.08)


def down_self():
    """You go down: a heavy thump, and a tone that sinks an octave."""
    t = span(0.9)
    y = drum(t, 0.0, 150, 70, 0.10, 24, 0.12) + 0.5 * sink(t, 0.04, 220, 110, 0.20, 0.30, 0.02, (0.8, 0.6, 0.45, 0.3))
    return hall(warm(y, 1.3), 25, 0.4, 0.13)


def mate_down():
    """One of yours goes down: two knocks on wood, the second lower."""
    t = span(0.45)
    y = 0.95 * board(t, 0.0, 520) + 1.0 * board(t, 0.15, 390)
    return hall(warm(y, 1.1), 26, 0.3, 0.12)


def revived():
    """Back on his feet: a breath, then two soft notes going up."""
    t = span(0.7)
    y = 0.40 * breath(t, 0.0, 0.15, 0.07, 600, 3200, 27) + 0.75 * struck(t, 0.17, 392.0, BELL, 0.15, 0.5) + 1.0 * struck(t, 0.32, 587.3, BELL, 0.17, 0.45)
    return hall(warm(y, 1.0), 28, 0.35, 0.13)


def shop_buy():
    """Bought: cloth, metal set down on it, a small ring."""
    t = span(0.38)
    y = 0.55 * breath(t, 0.0, 0.012, 0.035, 900, 6000, 29) + 0.55 * board(t, 0.05, 240) + 0.60 * struck(t, 0.055, 2100, DISC, 0.085)
    y += 0.25 * click(t, 0.05, 1800, 0.006, 30)
    return hall(warm(y, 1.2), 31, 0.2, 0.08)


def shop_no():
    """Not enough: two dull taps, close together."""
    t = span(0.18)
    y = np.zeros(len(t))
    for at, strong in ((0.0, 1.0), (0.07, 0.9)):
        u = np.maximum(t - at, 0.0)
        y += strong * np.where(t < at, 0.0, (np.sin(2 * np.pi * 170 * u) + np.sin(2 * np.pi * 391 * u) + 0.6 * np.sin(2 * np.pi * 663 * u)) * np.exp(-u / 0.022) * np.minimum(u / 0.001, 1.0))
        y += 0.10 * strong * click(t, at, 500, 0.003, 32)
    return warm(y, 1.5)


def flood_tick():
    """One of the last seconds before the flood: a drop."""
    t = span(0.12)
    return warm(sink(t, 0.0, 640, 430, 0.026, 0.034, 0.002), 0.9)


def round_won():
    """The school's bell, struck twice, and two beats on the drum."""
    t = span(1.2)
    y = 0.8 * struck(t, 0.0, 640, DISC, 0.20) + 1.0 * struck(t, 0.17, 640, DISC, 0.34)
    y += 0.12 * (click(t, 0.0, 2200, 0.005, 13) + click(t, 0.17, 2200, 0.005, 14))
    y = y / np.abs(y).max() + 0.8 * drum(t, 0.34, 150, 78, 0.12, 15) + 1.0 * drum(t, 0.52, 160, 74, 0.17, 16)
    return hall(warm(y, 1.2), 17, 0.4, 0.12)


def round_lost():
    """The same bell once, lower, with a cloth round the hammer: the round is over."""
    t = span(1.2)
    y = struck(t, 0.0, 311, DISC, 0.40, 0.45, 1.1) + 0.35 * drum(t, 0.0, 110, 58, 0.12, 18, 0.05)
    return hall(warm(y, 0.9), 19, 0.45, 0.14)


def match_point():
    """A small bell struck twice at once: one round decides it."""
    t = span(0.8)
    y = 0.85 * struck(t, 0.0, note(86), BELL, 0.07) + 1.0 * struck(t, 0.105, note(86), BELL, 0.15)
    y += 0.12 * (click(t, 0.0, 3000, 0.003, 20) + click(t, 0.105, 3000, 0.003, 21))
    return hall(warm(y, 0.8), 22, 0.35, 0.12)


def ui_click():
    """A finger on wood: a short, soft knock."""
    t = span(0.07)
    y = np.zeros(len(t))
    for f, strong, fall in ((640.0, 1.0, 0.021), (1210.0, 0.6, 0.014), (2140.0, 0.34, 0.008), (3400.0, 0.14, 0.004)):
        y += strong * np.sin(2 * np.pi * f * t) * np.exp(-t / fall)
    y *= np.minimum(t / 0.0007, 1.0)
    return warm(y + 0.05 * click(t, 0.0, 1500, 0.0015, 23), 2.2)


SOUNDS = (("kill_2", kill_2, 0.25), ("kill_3", kill_3, 0.3), ("knock", knock, 0.08), ("round_won", round_won, 0.35),
          ("round_lost", round_lost, 0.45), ("match_point", match_point, 0.25), ("ui_click", ui_click, 0.02),
          ("down_self", down_self, 0.3), ("mate_down", mate_down, 0.12), ("revived", revived, 0.2), ("shop_buy", shop_buy, 0.1),
          ("shop_no", shop_no, 0.04), ("flood_tick", flood_tick, 0.03))


def finished(x, out_s):
    """The last `out_s` s go down to nothing; the peak at -1 dB; 16 bit."""
    n = int(out_s * RATE)
    x = x - x.mean()
    x[-n:] *= 0.5 + 0.5 * np.cos(np.pi * np.arange(1, n + 1) / n)
    return np.round(x / np.abs(x).max() * PEAK * 32767).astype("<i2")


def loudness(x):
    """The ear's loudness of its loudest 0.4 s (LUFS, as broadcasts count it), with silence round a shorter one."""
    x = np.concatenate([np.zeros(RATE), x.astype(float) / 32768, np.zeros(RATE)])
    f = np.fft.rfftfreq(len(x), 1.0 / RATE)
    z = np.exp(-2j * np.pi * f / RATE)

    def part(b, a):
        return (b[0] + b[1] * z + b[2] * z * z) / (1 + a[0] * z + a[1] * z * z)
    k = part((1.5308412300498355, -2.6509799951536985, 1.1690790799210682), (-1.6636551132560204, 0.7125954280732254)) \
        * part((1.0, -2.0, 1.0), (-1.9891696736297957, 0.9891990357870394))
    y = np.fft.irfft(np.fft.rfft(x) * k, len(x)) ** 2
    s = np.concatenate([[0.0], np.cumsum(y)])
    w = int(0.4 * RATE)
    return -0.691 + 10 * np.log10((s[w:] - s[:-w]).max() / w)


def read(path):
    with wave.open(path) as w:
        return np.frombuffer(w.readframes(w.getnframes()), dtype="<i2")


def main():
    check, bad = "--check" in sys.argv[1:], 0
    for name, make, out_s in SOUNDS:
        x, path = finished(make(), out_s), os.path.join(OUT, name + ".wav")
        same = os.path.exists(path) and np.array_equal(read(path), x)
        if not check:
            with wave.open(path, "wb") as w:
                w.setnchannels(1)
                w.setsampwidth(2)
                w.setframerate(RATE)
                w.writeframes(x.tobytes())
        bad += check and not same
        print("%-12s %.2f s, peak %.1f dB, %.1f LUFS%s" % (name, len(x) / RATE, 20 * np.log10(np.abs(x).max() / 32767), loudness(x),
                                                            "" if not check else ", the file is this" if same else ", THE FILE IS ANOTHER"))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
