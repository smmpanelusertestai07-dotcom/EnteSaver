#!/bin/bash
# The game's server on this machine for the Unity client's money tests [sp-e2e]: wa-api under
# wrangler dev --local (local_money.mjs: the server unchanged, TranzUPI faked), its D1 in <state dir>
# with every migration of ../../../server/migrations and seed.sql. Nothing leaves the machine.
#   usage: local_money.sh <port> <state dir>
# A fresh <state dir> is a fresh server (the D1 and wrangler's own files live only there: an IST day
# takes at most 20 new accounts from one address). The two Worker keys a run needs (IP_KEY,
# TRANZUPI_KEY: the fake gateway takes any) are random for each run, in the state dir's .dev.vars
# only. Prints "local_money: api http://127.0.0.1:<port>" once it answers, then runs until its stdin
# closes (as Goldens/Match/local_match.mjs), SIGTERM or SIGINT. Uses the server's own wrangler
# (server/node_modules: npm ci there first).
set -euo pipefail
port="${1:?usage: local_money.sh <port> <state dir>}"
state="${2:?usage: local_money.sh <port> <state dir>}"
here="$(cd "$(dirname "$0")" && pwd)"
server="$(cd "$here/../../../server" && pwd)"
wrangler="$server/node_modules/.bin/wrangler"
[ -x "$wrangler" ] || { echo "local_money: no wrangler in the server's node_modules" >&2; exit 2; }
mkdir -p "$state"
state="$(cd "$state" && pwd)"
# Everything wrangler writes stays in the state dir (its .wrangler/ beside the config, its debug
# logs, cache and dev registry), and it fetches nothing: no banner (it checks for a newer wrangler),
# no request.cf data file (cf.json), no metrics or error reports.
cd "$state"
mkdir -p logs cache registry
export CLOUDFLARE_CF_FETCH_ENABLED=false WRANGLER_HIDE_BANNER=true WRANGLER_SEND_METRICS=false \
  WRANGLER_SEND_ERROR_REPORTS=false WRANGLER_LOG_PATH="$state/logs" WRANGLER_CACHE_DIR="$state/cache" \
  WRANGLER_REGISTRY_PATH="$state/registry"
conf="$state/wrangler.toml"
cat > "$conf" <<TOML
name = "wa-api-local"
main = "$here/local_money.mjs"
compatibility_date = "2026-11-01"

[vars]
TEST_MODE = "false"
MAX_ACCOUNTS = "100"

[[d1_databases]]
binding = "DB"
database_name = "wolf-arena-local"
database_id = "00000000-0000-0000-0000-000000000000"
migrations_dir = "$server/migrations"
TOML
"$wrangler" d1 migrations apply wolf-arena-local --local -c "$conf" --persist-to "$state" >"$state/migrate.log" 2>&1 \
  || { cat "$state/migrate.log" >&2; exit 3; }
"$wrangler" d1 execute wolf-arena-local --local -c "$conf" --persist-to "$state" --file "$here/seed.sql" >"$state/seed.log" 2>&1 \
  || { cat "$state/seed.log" >&2; exit 3; }
# (wrangler dev reads .dev.vars beside its config: the keys never reach a command line)
(umask 077; node -e "const k=()=>require('crypto').randomBytes(32).toString('base64');
  process.stdout.write('IP_KEY=' + k() + '\\nTRANZUPI_KEY=' + k() + '\\n')" > "$state/.dev.vars")
"$wrangler" dev --local -c "$conf" --ip 127.0.0.1 --port "$port" --persist-to "$state" \
  --show-interactive-dev-session=false --log-level warn </dev/null &
dev=$!
trap 'set +e; kill $dev 2>/dev/null; wait $dev 2>/dev/null' EXIT
trap 'exit 0' INT TERM
for _ in $(seq 1 120); do
  if node -e "fetch('http://127.0.0.1:$port/v1/status').then(r=>process.exit(r.ok?0:1),()=>process.exit(1))" 2>/dev/null; then
    echo "local_money: api http://127.0.0.1:$port"
    # until stdin closes (read: 1 at its end, over 128 when a second passed) or wrangler stops
    while kill -0 $dev 2>/dev/null; do
      rc=0
      read -r -t 1 _ || rc=$?
      [ "$rc" -eq 0 ] || [ "$rc" -gt 128 ] || exit 0
    done
    echo "local_money: wrangler dev stopped" >&2
    exit 3
  fi
  kill -0 $dev 2>/dev/null || { echo "local_money: wrangler dev stopped" >&2; exit 3; }
  sleep 0.5
done
echo "local_money: no answer from wrangler dev" >&2
exit 3
