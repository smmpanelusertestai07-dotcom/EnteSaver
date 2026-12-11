#!/usr/bin/env bash
# Deploys the Worker "wa-qa" (qa/README.txt), or sets its secret TOKEN. Its wrangler config is
# written into a new folder of its own (deleted at the end), so wa-qa's namespace id is never
# written in the repository, and wrangler runs there (no other config or .env is ever picked up):
#
#   name "wa-qa", main qa/src/index.js, workers_dev on, preview URLs off, one binding: KV, the
#   namespace WA_QA_KV. No D1, no cron, no route, no variable, no other binding.
#
#   qa/tools/deploy.sh [wrangler deploy options]   the code (a deploy keeps TOKEN); --dry-run
#                                                  --outdir <dir> shows the bundle and deploys nothing
#   qa/tools/deploy.sh --token                     TOKEN, read from stdin, never on a command line:
#                                                  printf '%s' "$WA_QA_TOKEN" | qa/tools/deploy.sh --token
#
# Environment:
#   WA_QA_KV               the id of wa-qa's own KV namespace (32 hex). wa-dl's (dl/wrangler.toml) is
#                          refused: the QA link never serves from the players' site's namespace
#   CLOUDFLARE_API_TOKEN, CLOUDFLARE_ACCOUNT_ID   as for any wrangler deploy (never printed here)
#   WRANGLER               optional: the wrangler to run (default: LoneWolfArena/server/node_modules/
#                          .bin/wrangler, from npm install)
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
QA="$(cd "$HERE/.." && pwd)"
SERVER="$(cd "$QA/.." && pwd)"
die() { echo "deploy.sh: $*" >&2; exit 1; }

MODE=deploy
if [ "${1:-}" = --token ]; then
  [ $# -eq 1 ] || die "--token takes nothing more (the token comes on stdin)"
  MODE=token
fi
[[ "${WA_QA_KV:-}" =~ ^[0-9a-f]{32}$ ]] || die "set WA_QA_KV (the id of wa-qa's own KV namespace: 32 hex)"
if grep -o '[0-9a-f]\{32\}' "$SERVER/dl/wrangler.toml" | grep -qx "$WA_QA_KV"; then
  die "WA_QA_KV is wa-dl's namespace (dl/wrangler.toml): wa-qa has a namespace of its own"
fi
WRANGLER="${WRANGLER:-$SERVER/node_modules/.bin/wrangler}"
[ -x "$WRANGLER" ] || die "no wrangler at $WRANGLER (npm install in LoneWolfArena/server, or set WRANGLER)"
[[ "$QA" != *[\"\\]* ]] || die "the folder $QA has a quote or a backslash in its path"

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
cat > "$WORK/wrangler.toml" << EOF
name = "wa-qa"
main = "$QA/src/index.js"
compatibility_date = "2026-11-01"
workers_dev = true
preview_urls = false

[[kv_namespaces]]
binding = "KV"
id = "$WA_QA_KV"
EOF
cd "$WORK"
if [ "$MODE" = token ]; then
  "$WRANGLER" secret put TOKEN --config "$WORK/wrangler.toml"
else
  "$WRANGLER" deploy --config "$WORK/wrangler.toml" "$@"
fi
