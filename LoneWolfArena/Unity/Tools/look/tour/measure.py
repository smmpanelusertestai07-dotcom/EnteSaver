# How bright and how colourful pictures of a match are, all with one ruler: the scene alone, without the buttons and one's own man.
#   python3 Tools/look/tour/measure.py <picture> ...      (needs numpy and PIL; pictures of the whole screen, about 2.2 times as wide as high)
import os
import sys

import numpy as np
from PIL import Image


def scene(path):
    im = np.asarray(Image.open(path).convert("RGB").resize((800, 360), Image.BOX), float)
    y, x = np.mgrid[0:360, 0:800] / np.array([360.0, 800.0])[:, None, None]
    return im[(x > .215) & (x < .70) & (y > .135) & (y < .83) & ~((x > .385) & (x < .50) & (y > .40)) & ~((x > .66) & (y > .60))]


def stats(o):
    light, most, least = o @ [.299, .587, .114], o.max(-1), o.min(-1)
    blue = np.mean((o[:, 2] > o[:, 0] + 10) & (o[:, 2] >= o[:, 1] - 4))
    return [light.mean(), light.std()] + [np.percentile(light, p) for p in (1, 5, 25, 50, 75, 95, 99)] + [
        100 * np.mean((most - least) / np.maximum(most, 1)), 100 * blue, 100 * np.mean(most - least < 20), (o[:, 0] - o[:, 2]).mean()]


if __name__ == "__main__":
    print("%-34s mean  dev   p1   p5  p25  p50  p75  p95  p99 sat%% blue%% grey%% red-blue" % "")
    for f in sys.argv[1:]:
        print("%-34s %s" % (os.path.basename(f)[:33], " ".join("%4.0f" % v for v in stats(scene(f)))))
