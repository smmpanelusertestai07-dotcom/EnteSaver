#!/usr/bin/env bash
# What one phone sends to the relay per minute, phase by phase: two copies of the game play
# tests/relay_cost_check.gd (lobby, a custom room, a QUICK MATCH search, a 1 vs 1 with and without
# the direct path) through tests/mqtt_mock.gd, which logs every WebSocket message it receives;
# tools/qa/relay_cost.py counts them. About 9 minutes. Run from anywhere:
#   tools/qa/relay_cost.sh <out dir> [open]
# open: the test relay takes any CONNECT (to measure a build before 1.14, which logs in to nobody).
# Uses port 47840: with other runs on the same machine, hold their port lock while it runs.
set -uo pipefail
cd "$(dirname "$0")/../.."
OUT="${1:?out dir}"
mkdir -p "$OUT"
export XDG_DATA_HOME="$OUT/userdata"
export LW_SERVER_URL=http://127.0.0.1:9 LW_ROUNDS_TO_WIN=1 LW_DIRECT=local
export LW_MQTT_URL=ws://127.0.0.1:47840
LW_MOCK_S=720 LW_MOCK_LOG="$OUT/relay.log" LW_MOCK_LOGIN="${2:-}" \
  timeout 740 godot --headless -s res://tests/mqtt_mock.gd -- 47840 > "$OUT/mock.txt" 2>&1 &
m=$!
sleep 2
LW_NET_ROLE=host timeout 700 godot --headless --path . -- --autotest=script:res://tests/relay_cost_check.gd > "$OUT/host.txt" 2>&1 &
h=$!
LW_NET_ROLE=guest timeout 700 godot --headless --path . -- --autotest=script:res://tests/relay_cost_check.gd > "$OUT/guest.txt" 2>&1
g=$?
wait $h; r=$?
kill $m 2>/dev/null
grep -h "COST CHECK DONE\|FAIL" "$OUT/host.txt" "$OUT/guest.txt"
python3 tools/qa/relay_cost.py "$OUT/relay.log" "$OUT/host.txt" "$OUT/guest.txt"
grep -h "RELAY RULE BROKEN\|RELAY RATE\|RELAY REFUSED" "$OUT/mock.txt" | sort | uniq -c | head -20
[ $g -eq 0 ] && [ $r -eq 0 ]
