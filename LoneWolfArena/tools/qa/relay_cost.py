#!/usr/bin/env python3
"""What one phone sends to the relay, phase by phase (tools/qa/relay_cost.sh makes the inputs).

    python3 tools/qa/relay_cost.py <mock log> <check log>...

The mock log (tests/mqtt_mock.gd, LW_MOCK_LOG) has one line per WebSocket message it received:
"<unix ms> <connection> <user, first 8> <packets> <bytes> <what,...>". Each check log
(tests/relay_cost_check.gd) names its phases: "COST PHASE <name> <from ms> <to ms> <role> <id8>".
For every phase and copy this prints the WebSocket messages it sent (what the relay's host bills:
every 20 incoming messages count as one request), per minute, the MQTT packets in them a second (on
average and in the busiest calendar second: the relay's RATE_PER_S counts those), the largest
message in bytes, and what they were. tests/relay_load_check.gd's phase is "load".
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
                rows.append((int(p[0]), p[2], int(p[3]), p[5], int(p[4])))
    phases = []
    for path in argv[2:]:
        with open(path, encoding="utf-8", errors="replace") as f:
            for line in f:
                m = PHASE.search(line)
                if m:
                    phases.append((m.group(1), int(m.group(2)), int(m.group(3)), m.group(4), m.group(5)))
    order = ["lobby", "room", "search", "match", "match_relay", "load"]
    phases.sort(key=lambda x: (order.index(x[0]) if x[0] in order else 99, x[3]))
    print("%-12s %-6s %5s %9s %8s %9s %8s %8s  %s" % ("phase", "copy", "secs", "messages", "per min",
                                                     "packets/s", "busiest", "largest", "what (count)"))
    for name, t0, t1, role, who in phases:
        msgs = 0
        packets = 0
        largest = 0
        per_s = collections.Counter()
        kinds = collections.Counter()
        for at, user, n, what, size in rows:
            if user == who and t0 <= at <= t1:
                msgs += 1
                packets += n
                largest = max(largest, size)
                per_s[at // 1000] += n
                for k in what.split(","):
                    kinds[k] += 1
        secs = max((t1 - t0) / 1000.0, 0.001)
        top = ", ".join("%s %d" % (k, c) for k, c in kinds.most_common(8))
        print("%-12s %-6s %5.0f %9d %8.1f %9.1f %8d %8d  %s" % (name, role, secs, msgs, msgs * 60.0 / secs,
                                                             packets / secs, max(per_s.values(), default=0), largest, top))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
