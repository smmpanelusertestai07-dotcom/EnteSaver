#!/usr/bin/env bash
# The relay's worst real case, measured: an all-human SQUAD (4 VS 4: eight copies of the game, about
# 4 GB of memory) plays tests/relay_load_check.gd through tests/mqtt_mock.gd with the direct path
# off, every player turning, firing and talking without a pause for 40 s. The mock logs every
# WebSocket message (LW_MOCK_LOG); tools/qa/relay_cost.py counts them per copy (phase "load"), and
# the mock's own count per connection (its busiest second's packets, its subscriptions, its largest
# payload) is held to the relay's limits (server/relay: RATE_PER_S, MAX_SUBS, MAX_PAYLOAD; the
# same numbers as tests/mqtt_mock.gd). About 4 minutes. Run from anywhere:
#   tools/qa/relay_load.sh <out dir> [team size: 4 SQUAD (the default), 2 DUO]
# Uses port 47841: with other runs on the same machine, hold their port lock while it runs.
set -uo pipefail
cd "$(dirname "$0")/../.."
OUT="${1:?out dir}"
T="${2:-4}"
mkdir -p "$OUT"
export LW_SERVER_URL=http://127.0.0.1:9 LW_LOAD_TEAM="$T"
export LW_MQTT_URL=ws://127.0.0.1:47841
LW_MOCK_S=420 LW_MOCK_LOG="$OUT/relay.log" timeout 440 godot --headless -s res://tests/mqtt_mock.gd -- 47841 > "$OUT/mock.txt" 2>&1 &
m=$!
sleep 2
roles=(host)
for i in $(seq 1 $((2 * T - 1))); do roles+=("m$i"); done
pids=()
for r in "${roles[@]}"; do
  XDG_DATA_HOME="$OUT/data/$r" LW_NET_ROLE=$r timeout 360 godot --headless --path . -- \
    --autotest=script:res://tests/relay_load_check.gd > "$OUT/$r.txt" 2>&1 &
  pids+=($!)
  if [ "$r" = host ]; then sleep 1; fi
done
bad=0
for p in "${pids[@]}"; do wait "$p" || bad=1; done
sleep 2                                  # (the mock sees the copies' links close: its count per connection)
kill $m 2>/dev/null
wait $m 2>/dev/null
LOGS=("${roles[@]/#/$OUT/}")
LOGS=("${LOGS[@]/%/.txt}")
grep -h "LOAD \|FAIL\|LOAD CHECK DONE" "${LOGS[@]}" | sed 's/^\[autotest\] //'
if grep -q "SCRIPT ERROR" "${LOGS[@]}"; then grep -h "SCRIPT ERROR" "${LOGS[@]}" | head -5; bad=1; fi
python3 tools/qa/relay_cost.py "$OUT/relay.log" "${LOGS[@]}"
grep -h "RELAY RULE BROKEN\|RELAY RATE\|RELAY REFUSED" "$OUT/mock.txt" | sort | uniq -c | head -20
grep -q "RELAY RULE BROKEN\|RELAY RATE" "$OUT/mock.txt" && bad=1
# The busiest connection against the relay's limits (the mock's own count, whole connections).
lim() { grep "^const $1 " tests/mqtt_mock.gd | sed 's/ \* /*/' | awk '{print $NF}'; }
rate=$(($(lim RATE_PER_S)))
subs=$(($(lim MAX_SUBS)))
pay=$(($(lim MAX_PAYLOAD)))
grep -h "^MOCK connection" "$OUT/mock.txt" | sed 's/.*at most \([0-9]*\) packets in a second, \([0-9]*\) subscriptions at once, payloads up to \([0-9]*\) bytes/\1 \2 \3/' \
  | awk -v r="$rate" -v s="$subs" -v p="$pay" '
      { if ($1 > mr) mr = $1; if ($2 > ms) ms = $2; if ($3 > mp) mp = $3; n++ }
      END { printf "the busiest of %d connections: %d packets in a second (RATE_PER_S %d), %d subscriptions (MAX_SUBS %d), a payload of %d bytes (MAX_PAYLOAD %d)\n", n, mr, r, ms, s, mp, p
            exit (n > 0 && mr <= r && ms <= s && mp <= p) ? 0 : 1 }' || bad=1
echo "logs: $OUT"
[ $bad -eq 0 ]
