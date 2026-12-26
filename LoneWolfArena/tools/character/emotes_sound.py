#!/usr/bin/env python3
"""The sounds of the emotes, made by this script alone (no recording, no sample): claps, a laugh without words, two drum
strokes, a splash, heels, a stamp, a whistle, a ball off a bat, a small motor and a hand over cloth. Mono, 44.1 kHz, 16 bit, into Resources/Audio/Emotes.

    python3 emotes_sound.py            writes them all
    python3 emotes_sound.py --check    says how long and how loud each is, writes nothing

When each is played, how loud and how far it is heard: Scripts/Core.Rules/Character/EmoteSounds.cs. The loudest twentieth of
a second of each is brought to LOUD, a little under a footstep's, so the numbers there mean the same for all."""
import os
import sys
import wave

import numpy as np

RATE = 44100
LOUD, PEAK = 0.15, 0.92
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Unity", "Assets", "WolfArena", "Resources",
                   "Audio", "Emotes")


def span(s):
    return np.arange(int(s * RATE)) / RATE


def noise(n, seed):
    return np.random.default_rng(seed).standard_normal(n)


def band(x, low, high, soft=0.35):
    """What lies between two pitches (Hz), with soft edges."""
    f = np.fft.rfftfreq(len(x), 1.0 / RATE)
    up = np.clip((f - low * (1 - soft)) / max(low * soft, 1e-6), 0, 1) if low > 0 else np.ones_like(f)
    down = np.clip((high * (1 + soft) - f) / (high * soft), 0, 1)
    return np.fft.irfft(np.fft.rfft(x) * up * down, len(x))


def hit(t, at, rise, fall):
    """A stroke's strength: up in `rise` s, dying away over `fall` s."""
    u = t - at
    return np.where(u < 0, 0, np.minimum(u / rise, 1) * np.exp(-np.maximum(u, 0) / fall))


def tone(freq):
    """A sine whose pitch follows `freq` (Hz, one a sample)."""
    return np.sin(2 * np.pi * np.cumsum(freq) / RATE)


def clap(seed=3):
    """Two palms: a few very short bursts as the skin meets, the hollow between the hands, a little of the hall."""
    t = span(0.30)
    n = noise(len(t), seed)
    skin = sum(g * hit(t, at, 0.0006, 0.0042) for at, g in ((0.004, 0.7), (0.0095, 0.55), (0.0145, 1.0)))
    hollow = hit(t, 0.0145, 0.001, 0.020)
    hall = hit(t, 0.020, 0.006, 0.055)
    return band(n, 900, 5200) * skin * 1.3 + band(n, 700, 1700) * hollow * 1.5 + band(noise(len(t), seed + 1), 500, 3200) * hall * 0.22


def vowel(source, freqs, widths, gains):
    """The throat's hum through a mouth held open: three resonances one after another."""
    out = np.zeros_like(source)
    for f, w, g in zip(freqs, widths, gains):
        r = np.exp(-np.pi * w / RATE)
        a1, a2 = 2 * r * np.cos(2 * np.pi * f / RATE), -r * r
        y1 = y2 = 0.0
        y = np.empty_like(source)
        k = (1 - r) * np.sqrt(1 - 2 * r * np.cos(4 * np.pi * f / RATE) + r * r)
        for i, x in enumerate(source):
            v = k * x + a1 * y1 + a2 * y2
            y2, y1 = y1, v
            y[i] = v
        out += g * y
    return out


def laugh(seed=11):
    """Six short breaths of laughter, each a breath and then an open throat, falling in pitch and strength."""
    beat, count = 1.0 / 4.6, 6
    t = span(beat * count + 0.16)
    rng = np.random.default_rng(seed)
    pitch = np.zeros(len(t))
    voice = np.zeros(len(t))
    breath = np.zeros(len(t))
    for k in range(count):
        at = 0.02 + k * beat * (1 + 0.02 * rng.uniform(-1, 1))
        u = (t - at) / beat
        strength = (0.80, 1.0, 0.95, 0.82, 0.66, 0.50)[k]
        inside = (u >= -0.25) & (u < 0.95)
        pitch[inside] = (218 - 13 * k) * (1.10 - 0.26 * np.clip(u[inside], 0, 1))
        voice += strength * np.where((u > 0) & (u < 0.62), np.sin(np.pi * np.clip(u / 0.62, 0, 1)) ** 0.7, 0)
        breath += strength * np.where((u > -0.22) & (u < 0.75), np.sin(np.pi * np.clip((u + 0.22) / 0.97, 0, 1)) ** 1.2, 0)
    pitch[pitch == 0] = 150
    shake = band(rng.standard_normal(len(t)), 0, 14)
    pitch *= 1 + 0.015 * shake / np.max(np.abs(shake))
    phase = np.cumsum(pitch) / RATE % 1.0
    hum = np.where(phase < 0.42, 0.5 * (1 - np.cos(np.pi * phase / 0.42)), np.where(phase < 0.58, np.cos(np.pi * (phase - 0.42) / 0.32), 0))
    hum = np.diff(hum, prepend=hum[0]) * 14
    n = rng.standard_normal(len(t))
    source = hum * voice + n * (0.05 * voice + 0.10 * breath)
    return vowel(source, (740, 1210, 2550, 3500), (95, 120, 190, 260), (1.0, 0.72, 0.30, 0.14)) + band(n, 1500, 6000) * breath * 0.010


def drum(low, seed):
    """A drum hung round the neck: the deep skin struck with the bent stick, or the high one with the thin one."""
    t = span(0.42 if low else 0.20)
    if low:
        f = 74 + 46 * np.exp(-t / 0.035)
        body = tone(f) * hit(t, 0, 0.0012, 0.120) + 0.42 * tone(f * 1.59) * hit(t, 0, 0.001, 0.055) + 0.2 * tone(f * 2.3) * hit(t, 0, 0.001, 0.030)
        stick = band(noise(len(t), seed), 260, 1500) * hit(t, 0, 0.0005, 0.010)
        return body + 0.45 * stick
    f = 330 + 60 * np.exp(-t / 0.010)
    body = sum(g * tone(f * m) * hit(t, 0, 0.0004, d) for m, g, d in ((1, 0.7, 0.045), (1.56, 0.55, 0.036), (2.27, 0.4, 0.025), (2.9, 0.22, 0.018)))
    return body + 0.8 * band(noise(len(t), seed), 1600, 6500) * hit(t, 0, 0.0003, 0.007)


def splash(seed=23):
    """A foot into a puddle: the slap, the sheet of water, and drops that fall back."""
    t = span(0.62)
    n = noise(len(t), seed)
    rng = np.random.default_rng(seed + 5)
    out = band(n, 160, 700) * hit(t, 0, 0.002, 0.030) * 1.1 + band(n, 900, 5200) * hit(t, 0.012, 0.030, 0.095) * 0.9
    for _ in range(26):
        at = 0.05 + 0.42 * rng.random() ** 1.3
        f0 = rng.uniform(650, 1900)
        u = np.maximum(t - at, 0)
        out += 0.20 * rng.uniform(0.4, 1) * np.where(t >= at, np.sin(2 * np.pi * (f0 * u + f0 * 5.0 * u * u)), 0) * hit(t, at, 0.0015, 0.011)
    return out


def heels(seed=31):
    """Two heels brought together."""
    t = span(0.16)
    n = noise(len(t), seed)
    out = np.zeros(len(t))
    for at, g in ((0.002, 1.0), (0.011, 0.6)):
        out += g * (band(n, 1000, 3400) * hit(t, at, 0.0004, 0.006) + 0.5 * np.sin(2 * np.pi * 720 * t) * hit(t, at, 0.0004, 0.012)
                    + 0.5 * np.sin(2 * np.pi * 190 * t) * hit(t, at, 0.001, 0.018))
    return out


def stamp(seed=37):
    """A boot down on the floor."""
    t = span(0.26)
    f = 62 + 50 * np.exp(-t / 0.018)
    return tone(f) * hit(t, 0, 0.0015, 0.055) + 0.5 * band(noise(len(t), seed), 180, 1300) * hit(t, 0, 0.001, 0.016) \
        + 0.12 * band(noise(len(t), seed + 1), 1800, 5000) * hit(t, 0.004, 0.004, 0.045)


def whistle(seed=41):
    """Through the teeth, up and then down again: hey, over here."""
    t = span(0.52)
    f = np.interp(t, (0, 0.10, 0.17, 0.24, 0.36, 0.52), (1500, 2150, 2200, 1750, 1980, 1480))
    bend = np.hanning(int(0.06 * RATE))
    f = np.convolve(np.pad(f, len(bend) // 2, mode="edge"), bend / bend.sum(), mode="same")[len(bend) // 2:][:len(t)]
    f = f * (1 + 0.006 * np.sin(2 * np.pi * 6.5 * t))
    g = np.interp(t, (0, 0.03, 0.15, 0.19, 0.23, 0.38, 0.52), (0, 1, 0.9, 0.30, 0.95, 0.75, 0))
    air = band(noise(len(t), seed), 1500, 3600)
    return (tone(f) + 0.10 * tone(2 * f)) * g + 0.16 * air * g


def bat(seed=61):
    """A ball off the middle of the bat: the short hollow knock of the wood, a little of the ground behind it."""
    t = span(0.34)
    wood = sum(g * np.sin(2 * np.pi * f * t) * hit(t, 0.001, 0.0003, d) for f, g, d in ((410, 0.8, 0.021), (905, 1.0, 0.014), (1580, 0.7, 0.008), (2650, 0.4, 0.005)))
    crack = band(noise(len(t), seed), 1400, 7000) * hit(t, 0.001, 0.0002, 0.0035)
    ground = band(noise(len(t), seed + 1), 300, 2400) * hit(t, 0.012, 0.006, 0.070)
    return wood + 1.2 * crack + 0.18 * ground


def motor(seed=67):
    """A small motor with one cylinder: it catches, and the throttle is turned up three times (emotes.py: KICK_REVS, from the kick on)."""
    t = span(1.30)
    f = 46.0 + 16.0 * np.exp(-t / 0.09)
    for at in (0.30, 0.65, 1.00):
        u = t - at
        f = f + 84.0 * np.where(u < 0, 0, np.minimum(u / 0.09, 1.0)) * np.exp(-np.maximum(u - 0.12, 0) / 0.075)
    phase = np.cumsum(f) / RATE
    stroke = phase % 1.0
    # a stroke: the thump of the pipe, dying away before the next, and the air that goes with it; every second one a little weaker
    strength = np.where(np.floor(phase) % 2 == 0, 1.0, 0.78) * (0.62 + 0.38 * np.clip((f - 46.0) / 84.0, 0, 1))
    thump = (np.minimum(stroke / 0.05, 1.0) * np.exp(-stroke * 4.2) - 0.22) * strength
    air = band(noise(len(t), seed), 220, 2600) * np.exp(-stroke * 6.0) * strength
    x = band(thump, 60, 900) + 0.42 * band(np.tanh(3.0 * thump), 300, 1800) + 0.30 * air
    return x * np.interp(t, (0, 0.02, 1.12, 1.30), (0.3, 1, 1, 0))


def cloth(seed=71):
    """A hand over cloth, once."""
    t = span(0.15)
    rub = np.interp(t, (0, 0.022, 0.050, 0.095, 0.15), (0, 1.0, 0.55, 0.30, 0))
    return band(noise(len(t), seed), 1500, 6000) * rub + 0.5 * band(noise(len(t), seed + 1), 350, 1300) * rub ** 2


SOUNDS = {
    "emote_clap": clap,
    "emote_laugh": laugh,
    "emote_drum_low": lambda: drum(True, 51),
    "emote_drum_high": lambda: drum(False, 53),
    "emote_splash": splash,
    "emote_heels": heels,
    "emote_stamp": stamp,
    "emote_whistle": whistle,
    "emote_bat": bat,
    "emote_motor": motor,
    "emote_cloth": cloth,
}


def loudest(x):
    k = int(0.05 * RATE)
    s = np.concatenate(([0.0], np.cumsum(x * x)))
    return float(np.sqrt(np.max(s[k:] - s[:-k]) / k))


def finished(x):
    x = np.asarray(x, dtype=float)
    x = x - np.mean(x)
    fade = min(len(x) // 4, int(0.02 * RATE))
    x[-fade:] *= np.linspace(1, 0, fade)
    x[:44] *= np.linspace(0, 1, 44)
    x = x * (LOUD / loudest(x))
    top = np.max(np.abs(x))
    if top > PEAK:                      # (a very short knock: its top is rounded off, not cut)
        x = np.tanh(x / PEAK * 1.15) / np.tanh(top / PEAK * 1.15) * PEAK
    return x


def main():
    check = "--check" in sys.argv[1:]
    os.makedirs(OUT, exist_ok=True)
    for name, make in SOUNDS.items():
        x = finished(make())
        print("%-16s %.2f s, loudest 50 ms %.3f, top %.2f" % (name, len(x) / RATE, loudest(x), np.max(np.abs(x))))
        if check:
            continue
        with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
            w.setnchannels(1)
            w.setsampwidth(2)
            w.setframerate(RATE)
            w.writeframes(np.round(x * 32767).astype("<i2").tobytes())


if __name__ == "__main__":
    main()
