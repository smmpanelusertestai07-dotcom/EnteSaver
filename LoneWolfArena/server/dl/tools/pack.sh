#!/usr/bin/env bash
# Publishes a build of the game on the download site (wa-dl), or goes back to the previous one.
# The integrator's tool (README.txt DOWNLOAD SITE): it changes what every player who opens the link
# gets, at once.
#
#   dl/tools/pack.sh <app.apk> <version> <notes.txt>   publish: the APK becomes the current build,
#                                                      the current one the previous
#   dl/tools/pack.sh --rollback                        the previous build becomes the current one again
#   dl/tools/pack.sh --show                            what the site offers now
#
# notes.txt: the "what is new" lines, one a line (at most 8, at most 140 characters each, never a
# word about money: the page must not promote money games; dl/src/build.js MONEY_RE decides, for
# the version too). No word list is complete: before anything is stored, publishing shows the
# lines as the page will show them and asks for "yes" on its input (echo yes | ... to script it,
# once you have read them). A version names one file for good: the name of the current or the
# previous build is refused for another APK (a download that resumes would join the two files).
#
# Publishing stores the APK in Workers KV as parts of 20 MiB ("<id>:000", "<id>:001", ...; id = the
# first 12 hex of its SHA-256), with retries, reads every part back to check its SHA-256, and only
# then writes the manifest "m" (dl/src/build.js) that switches the site over. The previous build's
# parts are kept (for --rollback); every older build's parts are deleted.
#
# Environment (nothing is read from any file but the APK and the notes):
#   CLOUDFLARE_API_TOKEN   an API token with Workers KV Storage: Edit on the account. Never printed;
#                          handed to curl in a file only this user can read, deleted at the end
#   CF_ACCOUNT_ID          the account id (or CLOUDFLARE_ACCOUNT_ID)
#   WA_DL_KV               the KV namespace id (dl/wrangler.toml [[kv_namespaces]] id)
#   WA_DL_API              optional: the namespace's API address instead of
#                          https://api.cloudflare.com/client/v4/accounts/<account>/storage/kv/namespaces/<id>
#   WA_DL_PART_BYTES, WA_DL_RETRIES, WA_DL_RETRY_WAIT
#                          optional: the part size (20971520), the attempts a call gets (5), the
#                          seconds between them (5)
# Needs bash, curl, node (as wrangler does), split and sha256sum.
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
DL="$(cd "$HERE/.." && pwd)"
PART_BYTES="${WA_DL_PART_BYTES:-20971520}"
RETRIES="${WA_DL_RETRIES:-5}"
WAIT="${WA_DL_RETRY_WAIT:-5}"

die() { echo "pack.sh: $*" >&2; exit 1; }
usage() { sed -n '6,9p' "$0" | sed 's/^# \{0,1\}//' >&2; exit 2; }

[ $# -ge 1 ] || usage
case "$1" in
  --rollback|--show) [ $# -eq 1 ] || usage; MODE="${1#--}" ;;
  -*) usage ;;
  *) [ $# -eq 3 ] || usage; MODE=publish ;;
esac

for tool in curl node split sha256sum; do command -v "$tool" > /dev/null || die "needs $tool"; done
[ -n "${CLOUDFLARE_API_TOKEN:-}" ] || die "set CLOUDFLARE_API_TOKEN (an API token with Workers KV Storage: Edit)"
ACCOUNT="${CF_ACCOUNT_ID:-${CLOUDFLARE_ACCOUNT_ID:-}}"
if [ -n "${WA_DL_API:-}" ]; then
  API="${WA_DL_API%/}"
else
  [[ "$ACCOUNT" =~ ^[0-9a-f]{32}$ ]] || die "set CF_ACCOUNT_ID (the account id: 32 hex)"
  [[ "${WA_DL_KV:-}" =~ ^[0-9a-f]{32}$ ]] || die "set WA_DL_KV (the KV namespace id of dl/wrangler.toml: 32 hex)"
  API="https://api.cloudflare.com/client/v4/accounts/$ACCOUNT/storage/kv/namespaces/$WA_DL_KV"
fi
[[ "$PART_BYTES" =~ ^[0-9]+$ ]] && [ "$PART_BYTES" -ge 1 ] && [ "$PART_BYTES" -le 26214400 ] || die "WA_DL_PART_BYTES: 1 to 26214400"

WORK="$(mktemp -d)"
chmod 700 "$WORK"
trap 'rm -rf "$WORK"' EXIT
# the token only in a file of this user's (curl reads the header from it): never on a command line
( umask 077; printf 'Authorization: Bearer %s\n' "$CLOUDFLARE_API_TOKEN" > "$WORK/auth" )

# api METHOD PATH [curl args...]: one call to the namespace's API, again on a failure (up to
# RETRIES times); the answer's body in $WORK/out. A GET of a value that is not there: status 1.
api() {
  local method="$1" path="$2"; shift 2
  local try code
  for ((try = 1; try <= RETRIES; try++)); do
    code="$(curl -sS -o "$WORK/out" -w '%{http_code}' -X "$method" -H @"$WORK/auth" --connect-timeout 20 -m 900 "$@" "$API/$path" 2> "$WORK/err")" || code=000
    if [ "$code" = 200 ]; then
      if [ "$method" = GET ] && [[ "$path" == values/* ]]; then return 0; fi
      if node -e 'process.exit(JSON.parse(require("fs").readFileSync(process.argv[1], "utf8")).success === true ? 0 : 1)' "$WORK/out" 2> /dev/null; then return 0; fi
    fi
    if [ "$code" = 404 ] && [ "$method" = GET ]; then return 1; fi
    echo "pack.sh: $method $path: HTTP $code (try $try of $RETRIES) $(cat "$WORK/err" "$WORK/out" 2> /dev/null | head -c 300 | tr -s '\n' ' ')" >&2
    [ "$try" -lt "$RETRIES" ] && sleep "$WAIT"
  done
  die "$method $path failed $RETRIES times: nothing more is changed"
}

# node with the manifest rules of the Worker itself (src/build.js), so the two never differ
js() { node --input-type=module -e "import * as B from '$DL/src/build.js'; $1" -- "${@:2}"; }

# the manifest now, in $WORK/m.json ('null' when there is none or it cannot be read)
read_manifest() {
  if api GET values/m; then cp "$WORK/out" "$WORK/m.json"; else echo null > "$WORK/m.json"; fi
  js 'import { readFileSync } from "node:fs";
    let m = null; try { m = JSON.parse(readFileSync(process.argv[1], "utf8")); } catch {}
    process.stdout.write(JSON.stringify(m && B.buildOf(m) ? m : null));' "$WORK/m.json" > "$WORK/cur.json"
}

show() {
  js 'import { readFileSync } from "node:fs";
    const m = JSON.parse(readFileSync(process.argv[1], "utf8"));
    const line = (what, b) => b ? `${what}: ${b.name}  ${b.version || "-"}  ${b.size} bytes  ${b.date ? new Date(b.date).toISOString() : "-"}  sha256 ${b.sha256}` : `${what}: none`;
    console.log(line("current ", m && B.buildOf(m)));
    console.log(line("previous", m && B.buildOf(m.prev)));
    for (const n of (m && B.buildOf(m) ? B.buildOf(m).notes : [])) console.log(`  - ${n}`);' "$WORK/cur.json"
}

# every part key of the namespace ("<12 hex>:<3 digits>"), one a line
part_keys() {
  local cursor="" args
  : > "$WORK/keys"
  while :; do
    args=(--get --data-urlencode "limit=1000")
    [ -n "$cursor" ] && args+=(--data-urlencode "cursor=$cursor")
    api GET keys "${args[@]}"
    cursor="$(node -e '
      const r = JSON.parse(require("fs").readFileSync(process.argv[1], "utf8"));
      for (const k of r.result || []) if (/^[0-9a-f]{12}:[0-9]{3}$/.test(k.name)) require("fs").appendFileSync(process.argv[2], k.name + "\n");
      process.stdout.write((r.result_info && r.result_info.cursor) || "");' "$WORK/out" "$WORK/keys")"
    [ -n "$cursor" ] || break
  done
}

case "$MODE" in
show)
  read_manifest
  show
  ;;

rollback)
  read_manifest
  js 'import { readFileSync, writeFileSync } from "node:fs";
    const m = JSON.parse(readFileSync(process.argv[1], "utf8"));
    if (!m || !B.buildOf(m.prev)) { console.error("pack.sh: there is no previous build to go back to"); process.exit(1); }
    const { prev, ...cur } = m;
    writeFileSync(process.argv[2], JSON.stringify({ ...prev, prev: cur }));
    writeFileSync(process.argv[3], `${prev.id} ${B.buildOf(prev).parts}\n`);' "$WORK/cur.json" "$WORK/new.json" "$WORK/want" || exit 1
  read -r ID PARTS < "$WORK/want"
  part_keys
  have="$(grep -c "^$ID:" "$WORK/keys" || true)"
  [ "$have" = "$PARTS" ] || die "the previous build has $have of its $PARTS parts in KV: not going back to it"
  api PUT values/m -H 'Content-Type: application/octet-stream' --data-binary @"$WORK/new.json"
  echo "pack.sh: the previous build is the current one again:"
  cp "$WORK/new.json" "$WORK/cur.json"
  show
  ;;

publish)
  APK="$1"; VERSION="$2"; NOTES="$3"
  [ -f "$APK" ] || die "no file $APK"
  [ -f "$NOTES" ] || die "no notes file $NOTES (the what-is-new lines; an empty file for none)"
  [ "$(head -c 4 "$APK" | od -An -tx1 | tr -d ' \n')" = 504b0304 ] || die "$APK is not an APK (no zip header)"
  SIZE="$(stat -c %s "$APK")"
  SHA="$(sha256sum "$APK" | cut -d' ' -f1)"
  ID="${SHA:0:12}"
  NAME="WolfArena-$VERSION.apk"
  # the new manifest entry, checked by the Worker's own rules (version, name, parts, notes)
  js 'import { readFileSync, writeFileSync } from "node:fs";
    const [version, notesFile, size, psize, sha256, name, out] = process.argv.slice(1);
    const fail = (why) => { console.error(`pack.sh: ${why}`); process.exit(1); };
    if (!B.VERSION_RE.test(version)) fail(`version ${JSON.stringify(version)}: like 1.14.0 (or 1.14.0-rc.1)`);
    if (B.MONEY_RE.test(version)) fail(`version ${JSON.stringify(version)}: a word about money ("${B.moneyWord(version)}"), and the page shows the version`);
    const lines = readFileSync(notesFile, "utf8").split(/\r?\n/).map((l) => l.replace(/^\s*[-*•]\s*/, "").replace(/\s+/g, " ").trim()).filter(Boolean);
    if (lines.length > B.NOTES_MAX) fail(`${lines.length} notes: at most ${B.NOTES_MAX} lines`);
    for (const l of lines) {
      if (l.length > B.NOTE_MAX) fail(`a note of ${l.length} characters (at most ${B.NOTE_MAX}): ${l}`);
      if (B.MONEY_RE.test(l)) fail(`a note about money ("${B.moneyWord(l)}": the site never talks about money; say it another way or leave it out): ${l}`);
    }
    const e = { id: sha256.slice(0, 12), name, size: Number(size), parts: Math.ceil(Number(size) / Number(psize)), psize: Number(psize), sha256, version, date: Date.now(), notes: lines };
    const b = B.buildOf(e);
    if (!b) fail(`the build does not make a manifest the site can serve: ${JSON.stringify({ ...e, notes: undefined })}`);
    if (b.notes.length !== lines.length) fail("a note the site would not show");
    writeFileSync(out, JSON.stringify(e));' "$VERSION" "$NOTES" "$SIZE" "$PART_BYTES" "$SHA" "$NAME" "$WORK/entry.json" || exit 1

  read_manifest
  echo "pack.sh: now on the site:"
  show
  # A name is one file for good: a download manager that resumes WolfArena-1.14.0.apk with a Range
  # and no If-Range (or none the Worker can check) gets the bytes of whatever file has that name
  # now. So the name of the current or the previous build (a rollback serves it again) never gets
  # another APK; the same APK again (new notes) is fine.
  js 'import { readFileSync } from "node:fs";
    const e = JSON.parse(readFileSync(process.argv[1], "utf8"));
    const m = JSON.parse(readFileSync(process.argv[2], "utf8"));
    for (const [what, b] of [["current", m], ["previous", m && m.prev]]) {
      if (b && b.name === e.name && b.sha256 !== e.sha256) {
        console.error(`pack.sh: ${e.name} is the name of the ${what} build, another APK (sha256 ${b.sha256}): give this one a new version (a download that resumes would join the two files)`);
        process.exit(1);
      }
    }' "$WORK/entry.json" "$WORK/cur.json" || exit 1
  # what the page will show, then a yes from the person who publishes (stdin), before anything is stored
  js 'import { readFileSync } from "node:fs";
    const b = B.buildOf(JSON.parse(readFileSync(process.argv[1], "utf8")));
    console.log(`pack.sh: to publish: ${b.name}  ${b.version}  ${b.size} bytes  sha256 ${b.sha256}`);
    if (!b.notes.length) console.log("pack.sh: no notes: the page shows no WHAT'"'"'S NEW");
    else console.log(`pack.sh: the page will show, under WHAT'"'"'S NEW IN ${b.version}:\n${b.notes.map((n) => `  - ${n}`).join("\n")}`);' "$WORK/entry.json"
  printf '%s' "pack.sh: the page must never talk about money (coins, diamonds, prizes, entry fees, buying, withdrawals, rupees, earning). Publish this build to every player who opens the link? Type yes: " >&2
  answer=""
  IFS= read -r -t 600 answer || true # (no input, or a last line with no newline: what was read)
  echo >&2
  answer="${answer//[[:space:]]/}"
  [ "${answer,,}" = yes ] || die "not published (the answer was not yes): nothing is changed"
  mkdir "$WORK/parts"
  split -b "$PART_BYTES" -d -a 3 "$APK" "$WORK/parts/"
  n=0
  for f in "$WORK"/parts/*; do
    key="$ID:$(basename "$f")"
    api PUT "values/$key" -H 'Content-Type: application/octet-stream' --data-binary @"$f"
    api GET "values/$key" || die "part $key is not there after it was stored"
    [ "$(sha256sum < "$WORK/out" | cut -d' ' -f1)" = "$(sha256sum < "$f" | cut -d' ' -f1)" ] || die "part $key reads back different: the manifest is not changed"
    n=$((n + 1))
    echo "pack.sh: stored and checked part $n ($key, $(stat -c %s "$f") bytes)"
  done
  # the new manifest: this build, and the one it replaces as the previous (the same file again:
  # its previous stays)
  js 'import { readFileSync, writeFileSync } from "node:fs";
    const e = JSON.parse(readFileSync(process.argv[1], "utf8"));
    const m = JSON.parse(readFileSync(process.argv[2], "utf8"));
    let prev = null;
    if (m) { const { prev: older, ...cur } = m; prev = cur.id === e.id ? (B.buildOf(older) ? older : null) : cur; }
    if (e.parts !== Number(process.argv[4])) { console.error(`pack.sh: ${process.argv[4]} parts stored, ${e.parts} expected`); process.exit(1); }
    writeFileSync(process.argv[3], JSON.stringify({ ...e, prev }));' "$WORK/entry.json" "$WORK/cur.json" "$WORK/new.json" "$n" || exit 1
  api PUT values/m -H 'Content-Type: application/octet-stream' --data-binary @"$WORK/new.json"
  echo "pack.sh: the site offers it now:"
  cp "$WORK/new.json" "$WORK/cur.json"
  show
  # the parts of any build that is neither the current nor the previous one
  PREV_ID="$(node -e 'const m = JSON.parse(require("fs").readFileSync(process.argv[1], "utf8")); process.stdout.write((m.prev && m.prev.id) || "-")' "$WORK/new.json")"
  part_keys
  while read -r key; do
    case "$key" in "$ID":*|"$PREV_ID":*) continue ;; esac
    api DELETE "values/$key"
    echo "pack.sh: deleted $key (an older build)"
  done < "$WORK/keys"
  ;;
esac
