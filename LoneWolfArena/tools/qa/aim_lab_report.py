#!/usr/bin/env python3
"""Per-gun tables from the aim lab's JSON lines (tests/aim_lab.gd, run by tools/qa/aim_lab.sh).

usage: aim_lab_report.py <file.jsonl> [more.jsonl ...]

Every table pools the cells it names (distance x target x assist): presses of every thumb family
together unless a family is named. Columns:
  hit%      hits of all shots (a shotgun's shell is one shot: any pellet on the bot)
  head%     hits on the head of all hits (a shell with a pellet on the head counts as head)
  1st/later the first shot of a press against the later ones: the head share of their hits (also
            by press family)
  burst     hits on the head per burst press (FIRE held 0.2-0.6 s, no drag); spray: 1.2-2.5 s
  sloppy    presses with a careless drag (5-40 % of the screen) that put at least one shot on the
            head, and the head hits per such press
  of heads  where the head hits came from: the drag headshot (a shot Player.drag_shots counted
            that took the head), the crosshair's ray on the head (aim), or clear of it (the spread);
            dr.hd: the drag headshot's shots that took the head (none past a shotgun's range); also
            by press family
  bands     presses of a drag family by the drag's size (5 % of the screen bands): the share with
            a head hit and the head hits per press
  ttk       median seconds from the first shot to 200 HP through the armour: FIRE held on the
            chest (hold) and a sloppy drag then FIRE held (drag), over the tries that killed
            within the lab's 8 s (Thumb.KILL_S), with the kills out of the tries beside it (a
            median of 3/6 is the median of the 3 that killed; "-": none killed); theory: the
            fewest shots on the body / the head at that distance
  rise      (fixed gestures only) how far the drawn view rose, in pixels of a 960 px high screen:
            the most during the press, at the finger's lift and 0.3 s after it
Only the standard library: the lab's numbers are read as they are, nothing is fitted."""
import json
import statistics
import sys
from collections import OrderedDict

FAST_INTERVAL = 0.1


def load(paths):
    rows = []
    for path in paths:
        with open(path, encoding="utf-8") as f:
            for line in f:
                line = line.strip()
                if line:
                    rows.append(json.loads(line))
    return rows


KEYS = ["presses", "shots", "hits", "heads", "drag_heads", "heads_aim", "heads_off", "first_shots", "first_hits",
        "first_heads", "later_shots", "later_hits", "later_heads", "head1"]


def blank():
    out = {k: 0 for k in KEYS}
    out["hist"] = [0, 0, 0, 0]
    out["dealt"] = 0.0
    out["bands"] = {}
    return out


def add(acc, part):
    for k in KEYS:
        acc[k] += int(part.get(k, 0))
    for i in range(4):
        acc["hist"][i] += int(part.get("hist", [0, 0, 0, 0])[i])
    acc["dealt"] += float(part.get("dealt", 0.0))
    for band, v in part.get("bands", {}).items():
        b = acc["bands"].setdefault(int(band), [0, 0, 0])
        for i in range(3):
            b[i] += int(v[i])


def pool(rows, family=None):
    acc = blank()
    for r in rows:
        add(acc, r["all"] if family is None else r["fam"].get(family, blank()))
    return acc


def ttks(rows, kind):
    out = []
    fails = 0
    for r in rows:
        out.extend(float(t) for t in r.get("ttk", {}).get(kind, []))
        fails += int(r.get("kill_fail", {}).get(kind, 0))
    return out, fails


def pct(a, b):
    return "  -  " if b == 0 else "%5.1f" % (100.0 * a / b)


def per(a, b):
    return "  -  " if b == 0 else "%5.2f" % (float(a) / b)


def med(xs):
    return "  -  " if not xs else "%5.2f" % statistics.median(xs)


def ttk_cell(xs, fails):
    """A time to kill: the median of the tries that killed, and the kills out of the tries (a median
    alone hides the tries that never killed). tools/qa/run_checks.sh runs these examples (doctest):

    >>> ttk_cell([0.5, 0.7, 0.9], 3)
    ' 0.70   3/6'
    >>> ttk_cell([], 6)
    '  -     0/6'
    >>> ttk_cell([], 0)
    '  -       -'
    """
    tries = len(xs) + fails
    return "%5s %5s" % (med(xs), "%d/%d" % (len(xs), tries) if tries else "-")


def group(rows, *keys):
    out = OrderedDict()
    for r in rows:
        out.setdefault(tuple(r[k] for k in keys), []).append(r)
    return out


def gun_order(rows):
    seen = []
    for r in rows:
        if r["gun"] not in seen:
            seen.append(r["gun"])
    return seen


def line_for(rows):
    a = pool(rows)
    bu = pool(rows, "burst")
    sp = pool(rows, "spray")
    sl = pool(rows, "sloppy")
    hold, hold_fail = ttks(rows, "hold")
    drag, drag_fail = ttks(rows, "drag")
    drag_hits = a["heads"] - a["heads_aim"] - a["heads_off"]
    return ("%5s %5s  %5s %5s | %5s %5s %5s | %5s %5s (n=%3d) | %5s %5s %5s %5s | ttk %s  %s" % (
        pct(a["hits"], a["shots"]), pct(a["heads"], a["hits"]),
        pct(a["first_heads"], a["first_hits"]), pct(a["later_heads"], a["later_hits"]),
        per(bu["heads"], bu["presses"]), per(sp["heads"], sp["presses"]), pct(sp["heads"], sp["hits"]),
        pct(sl["head1"], sl["presses"]), per(sl["heads"], sl["presses"]), sl["presses"],
        pct(drag_hits, a["heads"]), pct(a["heads_aim"], a["heads"]), pct(a["heads_off"], a["heads"]),
        pct(drag_hits, a["drag_heads"]), ttk_cell(hold, hold_fail), ttk_cell(drag, drag_fail)))


HEAD = ("%-8s %-6s %5s %5s  %5s %5s | %5s %5s %5s | %5s %5s %7s | %5s %5s %5s %5s | %s" % (
    "", "", "hit%", "head%", "1st", "later", "burst", "spray", "spr%", "slop", "s/hd", "", "drag", "aim", "sprd",
    "dr.hd", "ttk  hold kills   drag kills (s; median of the kills)"))


def section(title):
    print()
    print(title)
    print("-" * len(title))


def main(paths):
    rows = load(paths)
    if not rows:
        print("no rows")
        return 1
    guns = gun_order(rows)
    dists = sorted({r["dist"] for r in rows})
    targets = [t for t in ["stand", "crouch", "strafe"] if any(r["target"] == t for r in rows)]
    assists = [a for a in ["on", "off"] if any(r["assist"] == a for r in rows)]
    cells = len(rows)
    speeds = [float(r.get("speed", 0.0)) for r in rows]
    print("AIM LAB REPORT: %d cells, guns %s, distances %s, targets %s, assist %s; game speed x%.1f-x%.1f"
          % (cells, ",".join(guns), ",".join("%g" % d for d in dists), ",".join(targets), ",".join(assists),
             min(speeds), max(speeds)))

    section("PER GUN AND ASSIST (every distance and target, every press family)")
    print(HEAD)
    by = group(rows, "gun", "assist")
    for g in guns:
        for a in assists:
            rs = by.get((g, a), [])
            if rs:
                print("%-8s %-6s %s" % (g, "on" if a == "on" else "off", line_for(rs)))

    section("PER GUN, DISTANCE AND ASSIST (every target)")
    print(HEAD.replace("      ", " dist ", 1))
    by = group(rows, "gun", "dist", "assist")
    for g in guns:
        for d in dists:
            for a in assists:
                rs = by.get((g, d, a), [])
                if rs:
                    th = rs[0].get("theory", {})
                    print("%-8s %2gm %-3s %s  theory %.2f/%.2f" % (
                        g, d, a, line_for(rs), float(th.get("body_s", 0)), float(th.get("head_s", 0))))

    section("PER GUN, TARGET AND ASSIST (every distance)")
    print(HEAD)
    by = group(rows, "gun", "target", "assist")
    for g in guns:
        for t in targets:
            for a in assists:
                rs = by.get((g, t, a), [])
                if rs:
                    print("%-8s %-6s %s %s" % (g, t[:6], a, line_for(rs)))

    fams = []
    for r in rows:
        for f in r["fam"]:
            if f not in fams and f not in ("hold", "drag"):
                fams.append(f)
    for a in assists:
        section("HEAD SHARE OF HITS BY PRESS FAMILY, ASSIST %s (presses with a head hit in brackets)" % a.upper())
        print("%-8s " % "" + " ".join("%-15s" % f for f in fams))
        by = group(rows, "gun", "assist")
        for g in guns:
            rs = by.get((g, a), [])
            if not rs:
                continue
            cols = []
            for f in fams:
                p = pool(rs, f)
                cols.append("%-15s" % ("%s (%s)" % (pct(p["heads"], p["hits"]).strip(), pct(p["head1"], p["presses"]).strip())))
            print("%-8s %s" % (g, " ".join(cols)))

    by = group(rows, "gun", "assist")
    for a in assists:
        section("FIRST SHOT AGAINST THE LATER ONES BY PRESS FAMILY, ASSIST %s: head share of the first shots' hits"
                " / of the later shots' hits" % a.upper())
        print("%-8s " % "" + " ".join("%-15s" % f for f in fams))
        for g in guns:
            rs = by.get((g, a), [])
            if not rs:
                continue
            cols = []
            for f in fams:
                p = pool(rs, f)
                cols.append("%-15s" % ("%s / %s" % (pct(p["first_heads"], p["first_hits"]).strip(),
                                                    pct(p["later_heads"], p["later_hits"]).strip())))
            print("%-8s %s" % (g, " ".join(cols)))
    for a in assists:
        section("WHERE THE HEAD HITS CAME FROM BY PRESS FAMILY, ASSIST %s: %% of the head hits from the drag headshot"
                " / the crosshair's ray (aim) / the spread" % a.upper())
        print("%-8s " % "" + " ".join("%-15s" % f for f in fams))
        for g in guns:
            rs = by.get((g, a), [])
            if not rs:
                continue
            cols = []
            for f in fams:
                p = pool(rs, f)
                drag_hits = p["heads"] - p["heads_aim"] - p["heads_off"]
                cols.append("%-15s" % ("-" if p["heads"] == 0 else "%s/%s/%s" % (
                    pct(drag_hits, p["heads"]).strip(), pct(p["heads_aim"], p["heads"]).strip(),
                    pct(p["heads_off"], p["heads"]).strip())))
            print("%-8s %s" % (g, " ".join(cols)))

    section("HEAD HITS PER PRESS: SHARE OF PRESSES WITH 0 / 1 / 2 / 3+ HEAD HITS (every family)")
    by = group(rows, "gun", "assist")
    for g in guns:
        for a in assists:
            rs = by.get((g, a), [])
            if rs:
                p = pool(rs)
                n = max(sum(p["hist"]), 1)
                print("%-8s %-3s %s  (n=%d)" % (g, a, "  ".join("%5.1f" % (100.0 * h / n) for h in p["hist"]), n))

    for fam_name in ("sloppy", "through"):
        all_bands = sorted({int(b) for r in rows for b in r["fam"].get(fam_name, {}).get("bands", {})})
        if not all_bands:
            continue                    # (a run of the fixed gestures alone has none of these presses)
        for a in assists:
            section("%s DRAGS BY SIZE (screen heights), ASSIST %s: presses with a head hit %% (head hits a press)"
                    % (fam_name.upper(), a.upper()))
            by = group(rows, "gun", "assist")
            print("%-8s %5s " % ("", "k") + " ".join("%-12s" % ("%d-%d%%" % (b, b + 5)) for b in all_bands))
            for g in guns:
                rs = by.get((g, a), [])
                if not rs:
                    continue
                p = pool(rs, fam_name)
                cells = []
                for b in all_bands:
                    v = p["bands"].get(b, [0, 0, 0])
                    cells.append("%-12s" % ("-" if v[0] == 0 else "%s (%s)" % (pct(v[1], v[0]).strip(), per(v[2], v[0]).strip())))
                print("%-8s %5.2f %s" % (g, float(rs[0].get("k", 0.0)), " ".join(cells)))

    gestures = sorted({f for r in rows for f in r["fam"] if f.startswith("g") and f[1:2].isdigit()})
    if gestures:
        section("FIXED GESTURES (tests/thumb.gd GESTURES): a press's shots / hits / head hits, and presses with a head hit")
        print("%-8s %-3s %-5s " % ("", "", "dist") + " ".join("%-17s" % gname for gname in gestures))
        by = group(rows, "gun", "dist", "assist")
        for (g, d, a), rs in by.items():
            cells = []
            for gname in gestures:
                p = pool(rs, gname)
                n = p["presses"]
                cells.append("%-17s" % ("-" if n == 0 else "%.1f/%.1f/%.2f %s%%" % (
                    p["shots"] / n, p["hits"] / n, p["heads"] / n, pct(p["head1"], n).strip())))
            print("%-8s %-3s %4gm %s  (n=%d)" % (g, a, d, " ".join(cells), pool(rs, gestures[0])["presses"]))
        if any(r["fam"].get(gname, {}).get("rises") for r in rows for gname in gestures):
            section("THE VIEW'S RISE BY GESTURE (px of a 960 px high screen, the drawn view, kick included): median of"
                    " the most / at the lift / 0.3 s after, and the range of the most")
            print("%-8s %-3s %-5s " % ("", "", "dist") + " ".join("%-19s" % gname for gname in gestures))
            for (g, d, a), rs in by.items():
                cells = []
                for gname in gestures:
                    rises = [x for r in rs for x in r["fam"].get(gname, {}).get("rises", [])]
                    if not rises:
                        cells.append("%-19s" % "-")
                        continue
                    most = [float(x[0]) for x in rises]
                    cells.append("%-19s" % ("%.0f/%.0f/%.0f %.0f-%.0f" % (
                        statistics.median(most), statistics.median(float(x[1]) for x in rises),
                        statistics.median(float(x[2]) for x in rises), min(most), max(most))))
                print("%-8s %-3s %4gm %s" % (g, a, d, " ".join(cells)))

    by = group(rows, "gun", "assist")
    # (a run of the fixed gestures alone has none of these presses: no section then)
    fast = [g for g in guns if any(r["gun"] == g and (float(r["interval"]) <= FAST_INTERVAL + 1e-6 or bool(r.get("auto")))
                                   for r in rows)
            and any(pool(by.get((g, a), []), f)["presses"] for a in assists for f in ("sloppy", "through", "spray"))]
    if fast:
        section("FAST AND AUTOMATIC GUNS (interval <= %.2f s, or a spray): A SLOPPY DRAG AND THE HEAD, ASSIST ON vs OFF"
                % FAST_INTERVAL)
    for g in fast:
        parts = []
        for a in assists:
            rs = by.get((g, a), [])
            sl = pool(rs, "sloppy")
            th = pool(rs, "through")
            sp = pool(rs, "spray")
            parts.append("%s: sloppy >=1 head %s%% (%s/press), through-drag %s%%, spray head share %s%%"
                         % (a, pct(sl["head1"], sl["presses"]).strip(), per(sl["heads"], sl["presses"]).strip(),
                            pct(th["head1"], th["presses"]).strip(), pct(sp["heads"], sp["hits"]).strip()))
        print("%-8s %s" % (g, "; ".join(parts)))
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(2)
    sys.exit(main(sys.argv[1:]))
