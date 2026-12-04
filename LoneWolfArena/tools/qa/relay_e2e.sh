#!/usr/bin/env bash
# The game against the relay's own code, end to end and offline. server/ (the game's server) and
# server/relay (the relay) run under `wrangler dev --local` on ONE local D1 database (its
# migrations applied first; a shared --persist-to), and copies of the game point LW_SERVER_URL and
# LW_MQTT_URL at them:
#   1. tests/relay_e2e_check.gd "late": an id with no account gets CONNACK 5, the hello makes the
#      account, then the relay takes the login (its real signature check against the key the
#      server keeps), the link lives through the WebSocket's pings, relay_rtt is measured and a
#      dropped link comes back;
#   2. tests/cloud_check.gd host and guest: a whole online 1 vs 1 through the relay (two rounds,
#      the direct path up and then cut: the states back on the relay);
#   3. tests/relay_e2e_check.gd "full": the server's MAX_ACCOUNTS (3 here: the accounts the steps
#      above made) reached: no account, no link to the relay, the lobby says SERVER IS FULL.
# The relay's own faults (an uncaught error in its log) are counted and shown, not failed on: the
# game has to work with the relay that runs.
# Needs server/node_modules (cd server && npm ci). Never deploys, never calls Cloudflare: --local
# only, and the server's own tests (server/test) cover its API. Ports 47850 (server), 47851
# (relay), 47852 and 47853 (their inspectors): with other runs on the machine, hold their port lock.
#   tools/qa/relay_e2e.sh [out dir]
set -uo pipefail
cd "$(dirname "$0")/../.."
ROOT="$(pwd)"
OUT="${1:-$(mktemp -d)}"
mkdir -p "$OUT"
W="$ROOT/server/node_modules/.bin/wrangler"
if [ ! -x "$W" ]; then echo "no wrangler: run npm ci in server/ first"; exit 2; fi
export WRANGLER_SEND_METRICS=false NO_UPDATE_NOTIFIER=1
P="$OUT/persist"
# The relay's entry: workerd takes only handlers and Durable Object classes as a main module's
# exports, and server/relay/src/index.js exports its limits too (for its tests): an entry that
# re-exports the two, with the relay's own wrangler.toml otherwise.
E="$OUT/relay"
mkdir -p "$E"
printf "export { default, Hub } from '%s';\n" "$ROOT/server/relay/src/index.js" > "$E/entry.js"
sed -e 's|^main = .*|main = "entry.js"|' "$ROOT/server/relay/wrangler.toml" > "$E/wrangler.toml"
if ! (cd server && "$W" d1 migrations apply wolf-arena --local --persist-to "$P") > "$OUT/migrations.txt" 2>&1; then
  echo "FAIL  the local D1 migrations"; tail -20 "$OUT/migrations.txt"; exit 1
fi
(cd server && exec "$W" dev --local --ip 127.0.0.1 --port 47850 --inspector-port 47852 --persist-to "$P" --var MAX_ACCOUNTS:3) > "$OUT/server.txt" 2>&1 &
s=$!
(cd "$E" && exec "$W" dev --local --ip 127.0.0.1 --port 47851 --inspector-port 47853 --persist-to "$P") > "$OUT/relay.txt" 2>&1 &
r=$!
trap 'kill $s $r 2>/dev/null; wait $s $r 2>/dev/null' EXIT
up=0
for _ in $(seq 90); do
  if curl -sf --noproxy '*' http://127.0.0.1:47850/v1/status > /dev/null && curl -sf --noproxy '*' http://127.0.0.1:47851/status > /dev/null; then
    up=1; break
  fi
  sleep 1
done
if [ $up -ne 1 ]; then
  echo "FAIL  the server or the relay did not start"; tail -20 "$OUT/server.txt" "$OUT/relay.txt"; exit 1
fi
export LW_SERVER_URL=http://127.0.0.1:47850 LW_MQTT_URL=ws://127.0.0.1:47851/mqtt
G=(godot --headless --path . --)
XDG_DATA_HOME="$OUT/late" LW_E2E_ROLE=late timeout 200 "${G[@]}" --autotest=script:res://tests/relay_e2e_check.gd > "$OUT/late.txt" 2>&1
a=$?
XDG_DATA_HOME="$OUT/cloud" LW_ROUNDS_TO_WIN=2 LW_DIRECT=local LW_NET_ROLE=host timeout 170 "${G[@]}" --autotest=script:res://tests/cloud_check.gd > "$OUT/host.txt" 2>&1 &
h=$!
XDG_DATA_HOME="$OUT/cloud" LW_ROUNDS_TO_WIN=2 LW_DIRECT=local LW_NET_ROLE=guest timeout 170 "${G[@]}" --autotest=script:res://tests/cloud_check.gd > "$OUT/guest.txt" 2>&1
g=$?
wait $h
c=$?
XDG_DATA_HOME="$OUT/full" LW_E2E_ROLE=full timeout 120 "${G[@]}" --autotest=script:res://tests/relay_e2e_check.gd > "$OUT/full.txt" 2>&1
f=$?
for n in late host guest full; do
  echo "--- $n:"; grep -h "\[autotest\] \(ok  \|FAIL\|RELAY E2E DONE\|CLOUD CHECK DONE\)" "$OUT/$n.txt" | sed 's/^\[autotest\] //' | head -40
done
grep -h "SCRIPT ERROR" "$OUT"/late.txt "$OUT"/host.txt "$OUT"/guest.txt "$OUT"/full.txt | head -5
echo "the relay's uncaught errors: $(grep -c "Uncaught" "$OUT/relay.txt")"
grep -h "Uncaught" "$OUT/relay.txt" | sed 's/\x1b\[[0-9;]*m//g' | sort | uniq -c | head -5
echo "logs: $OUT"
[ $a -eq 0 ] && [ $g -eq 0 ] && [ $c -eq 0 ] && [ $f -eq 0 ] && ! grep -q "SCRIPT ERROR" "$OUT"/late.txt "$OUT"/host.txt "$OUT"/guest.txt "$OUT"/full.txt
