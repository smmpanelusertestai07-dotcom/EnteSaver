#!/usr/bin/env python3
"""Tables from the match lab's JSON lines (tests/match_lab.gd: whole offline matches against the bots).

usage: match_lab_report.py <file.jsonl> [more.jsonl ...]

Per mode, bot level and the player's gun (LW_MATCH_GUN; "picked": the match's own picks): the
matches and how many the player's side won, the rounds and their length, the player's hits on the
head (of its hits on enemies still up), the presses with a careless drag that put a shot on the
head, the time to kill (the player's first hit on an enemy to its going down, over that enemy's
whole life: a fight broken off and taken up again counts from its first hit; "fight": from the
first hit of the last fight, hits at most the lab's FIGHT_GAP_S apart; "full": the fights that
began with the one going down at full HP, which compare with a 200 HP time to kill) and to be
killed (the same, from the damage the player took until it went down), and the bots' hits on the
head on either side. Then the times to kill by gun and the player's press families over every
match. Only the standard library."""
import json
import statistics
import sys
from collections import OrderedDict


def load(paths):
    rows = []
    for path in paths:
        with open(path, encoding="utf-8") as f:
            for line in f:
                line = line.strip()
                if line:
                    rows.append(json.loads(line))
    return rows


def pct(a, b):
    return "  -  " if b == 0 else "%5.1f" % (100.0 * a / b)


def med(xs):
    return "  -  " if not xs else "%5.2f" % statistics.median(xs)


FULL_HP = 200.0


def full(k):
    """A kill whose last fight began with the one going down at full HP (older files: unknown)."""
    return float(k.get("hp0", -1.0)) >= FULL_HP - 0.5


def main(paths):
    rows = load(paths)
    if not rows:
        print("no rows")
        return 1
    groups = OrderedDict()
    for r in rows:
        groups.setdefault((r["mode"], int(r["level"]), r["gun"] or "picked"), []).append(r)
    print("MATCH LAB REPORT: %d matches; game speed x%.2f-x%.2f against the wall clock; %d never ended"
          % (len(rows), min(float(r["speed"]) for r in rows), max(float(r["speed"]) for r in rows),
             sum(1 for r in rows if not r["ended"])))
    print()
    print("%-6s %-5s %-7s %4s %4s %6s %6s | %5s %5s %5s | %10s | %-25s | %-25s | %5s %5s" % (
        "mode", "level", "gun", "n", "won", "rounds", "s/rnd", "shots", "hit%", "head%", "sloppy hd",
        "ttk life fight full (n)", "killed life fight full", "enemy", "ally"))
    for (mode, level, gun), rs in groups.items():
        rounds = [x for r in rs for x in r["rounds"]]
        a = {k: sum(int(r["all"][k]) for r in rs) for k in ("shots", "hits", "heads", "presses", "head1")}
        sl_p = sum(int(r["fam"].get("sloppy", {}).get("presses", 0)) for r in rs)
        sl_h = sum(int(r["fam"].get("sloppy", {}).get("head1", 0)) for r in rs)
        ttk = [float(k["s"]) for r in rs for k in r["ttk"]]
        ttd = [float(k["s"]) for r in rs for k in r["ttd"]]
        ttk_f = [float(k["fight"]) for r in rs for k in r["ttk"] if "fight" in k]
        ttd_f = [float(k["fight"]) for r in rs for k in r["ttd"] if "fight" in k]
        ttk_full = [float(k["fight"]) for r in rs for k in r["ttk"] if full(k)]
        ttd_full = [float(k["fight"]) for r in rs for k in r["ttd"] if full(k)]
        en = {k: sum(int(r["enemies"][k]) for r in rs) for k in ("hits", "heads")}
        al = {k: sum(int(r["allies"][k]) for r in rs) for k in ("hits", "heads")}
        print("%-6s %-5s %-7s %4d %4d %6d %6.1f | %5d %5s %5s | %5s %4d | %5s %5s %5s (%3d) | %5s %5s %5s (%3d) | %5s %5s" % (
            mode, ["EASY", "NORM", "HARD"][level], gun, len(rs), sum(1 for r in rs if r["won"]), len(rounds),
            statistics.mean([float(x["s"]) for x in rounds]) if rounds else 0.0,
            a["shots"], pct(a["hits"], a["shots"]), pct(a["heads"], a["hits"]), pct(sl_h, sl_p), sl_p,
            med(ttk), med(ttk_f), med(ttk_full), len(ttk), med(ttd), med(ttd_f), med(ttd_full), len(ttd),
            pct(en["heads"], en["hits"]),
            pct(al["heads"], al["hits"])))
    print()
    print("TIME TO KILL BY GUN OVER EVERY MATCH (s, first hit to down): the player's kills by its gun, and the player")
    print("killed by the enemy's gun (first damage to down); n, median, quartiles, the last fight's median, the fights")
    print("begun at full HP (n, median, quartiles of their fight times), share ended by a head hit")
    for title, key in (("player kills", "ttk"), ("player killed", "ttd")):
        by = OrderedDict()
        for r in rows:
            for k in r[key]:
                by.setdefault(k["gun"], []).append(k)
        for g, ks in sorted(by.items()):
            xs = sorted(float(k["s"]) for k in ks)
            q = statistics.quantiles(xs, n=4, method="inclusive") if len(xs) >= 2 else [xs[0], xs[0], xs[0]]
            fs = [float(k["fight"]) for k in ks if "fight" in k]
            fu = sorted(float(k["fight"]) for k in ks if full(k))
            fq = statistics.quantiles(fu, n=4, method="inclusive") if len(fu) >= 2 else (fu * 3 if fu else [0, 0, 0])
            fulls = "full n=%2d %s (%s)" % (len(fu), med(fu).strip(), "%.2f-%.2f" % (fq[0], fq[2]) if fu else "-")
            print("  %-13s %-7s n=%3d  median %5.2f  (%5.2f-%5.2f)  fight %s  %-26s head %s%%" % (
                title, g, len(xs), statistics.median(xs), q[0], q[2], med(fs).strip(), fulls,
                pct(sum(1 for k in ks if k["head"]), len(ks)).strip()))
    print()
    print("THE PLAYER'S PRESS FAMILIES OVER EVERY MATCH: presses, shots, hit %, head % of hits, presses with a head hit %")
    fams = OrderedDict()
    for r in rows:
        for f, v in r["fam"].items():
            acc = fams.setdefault(f, {"presses": 0, "shots": 0, "hits": 0, "heads": 0, "head1": 0})
            for k in acc:
                acc[k] += int(v.get(k, 0))
    for f, v in fams.items():
        print("  %-10s %5d %6d %5s %5s %5s" % (f, v["presses"], v["shots"], pct(v["hits"], v["shots"]),
                                            pct(v["heads"], v["hits"]), pct(v["head1"], v["presses"])))
    return 0


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(2)
    sys.exit(main(sys.argv[1:]))
