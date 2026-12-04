#!/usr/bin/env python3
"""What one phone sends to the relay, phase by phase (tools/qa/relay_cost.sh makes the inputs).

    python3 tools/qa/relay_cost.py <mock log> <check log>...

The mock log (tests/mqtt_mock.gd, LW_MOCK_LOG) has one line per WebSocket message it received:
"<unix ms> <connection> <user, first 8> <packets> <bytes> <what,...>". Each check log
(tests/relay_cost_check.gd) names its phases: "COST PHASE <name> <from ms> <to ms> <role> <id8>".
For every phase and copy this prints the WebSocket messages it sent (what the relay's host bills:
every 20 incoming messages count as one request), per minute, and what they were.
"""
import collections
import re
import sys

PHASE = re.compile(r"COST PHASE (\S+) (\d+) (\d+) (\S+) (\S+)")


def main(argv):
    if len(argv) < 3:
        print(__doc__)
        return 2
    rows = []
    with open(argv[1], encoding="utf-8", errors="replace") as f:
        for line in f:
            p = line.split()
            if len(p) >= 6 and p[0].isdigit():
                rows.append((int(p[0]), p[2], int(p[3]), p[5]))
    phases = []
    for path in argv[2:]:
        with open(path, encoding="utf-8", errors="replace") as f:
            for line in f:
                m = PHASE.search(line)
                if m:
                    phases.append((m.group(1), int(m.group(2)), int(m.group(3)), m.group(4), m.group(5)))
    order = ["lobby", "room", "search", "match", "match_relay"]
    phases.sort(key=lambda x: (order.index(x[0]) if x[0] in order else 99, x[3]))
    print("%-12s %-6s %7s %9s %9s  %s" % ("phase", "copy", "secs", "messages", "per min", "what (count)"))
    for name, t0, t1, role, who in phases:
        msgs = 0
        kinds = collections.Counter()
        for at, user, _packets, what in rows:
            if user == who and t0 <= at <= t1:
                msgs += 1
                for k in what.split(","):
                    kinds[k] += 1
        secs = max((t1 - t0) / 1000.0, 0.001)
        top = ", ".join("%s %d" % (k, n) for k, n in kinds.most_common(8))
        print("%-12s %-6s %7.0f %9d %9.1f  %s" % (name, role, secs, msgs, msgs * 60.0 / secs, top))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
