#!/usr/bin/env bash
# Publishes a build of the game on the download site (wa-dl), or goes back to the previous one.
# The integrator's tool (README.txt DOWNLOAD SITE): it changes what every player who opens the link
# gets, at once.
#
#   dl/tools/pack.sh <app.apk> <version> <notes.txt>   publish: the APK becomes the current build,
#                                                      the current one the previous
#   dl/tools/pack.sh --rollback                        the previous build becomes the current one again
#   dl/tools/pack.sh --show                            what the site offers now
#   dl/tools/pack.sh --test <app.apk> [hours]          a private link to the APK for the test phones,
#                                                      for 6 hours (or the hours given, 1 to 48)
#   dl/tools/pack.sh --test-clear                      the test link and its APK gone now
#
# notes.txt: the "what is new" lines, one a line (at most 8, at most 140 characters each, never a
# word about money: the page must not promote money games; dl/src/build.js MONEY_RE decides, for
# the version too). The version is the one the APK itself has (THE APK below). No word list is
# complete: before anything is stored, publishing shows the lines as the page will show them and
# asks for "yes" on its input (echo yes | ... to script it, once you have read them). A version
# names one file for good: the name of the current or the previous build is refused for another APK
# (a download that resumes would join the two files).
#
# Publishing stores the APK in Workers KV as parts of 20 MiB ("<id>:000", "<id>:001", ...; id = the
# first 12 hex of its SHA-256), with retries, reads every part back to check its SHA-256, and only
# then writes the manifest "m" (dl/src/build.js) that switches the site over. The previous build's
# parts are kept (for --rollback); every older build's parts are deleted.
#
# --rollback helps only the phones that do not have the current build yet: Android installs no lower
# version code over a higher one ("App not installed"), and a player who uninstalls to go back loses
# his key (only the recovery code brings the account back). Phones on a bad build are helped by a new
# build with a higher code alone: have a tested way to make one the same day before you publish.
#
# TEST (README.txt DOWNLOAD SITE, THE TEST LINK; dl/src/test.js): the APK beside the build, never in
# its place, for the integrator's test phones; it changes nothing players see, so it asks nothing.
# Its parts "t:<id>:000", ... are stored and checked as above, then the test manifest "t" with a new
# key (32 random hex: the link's own secret), all with a KV expiration of those hours; the test
# before it is replaced (its parts deleted). Its stdout is the link alone, t/<key>/<name> after the
# site's token (with WA_DL_URL the whole link), all else goes to stderr, so LINK="$(... --test ...)"
# takes it unseen: never share it or write it down. Its name: the APK's file name when the site
# serves such a name (WolfArena*.apk), else WolfArena-test.apk. No run reads "t" back (--test-clear
# deletes it unread), so that stdout is the only place the key is ever shown.
# A publish or a rollback never reads or deletes a test key, and the test never a build's.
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
#   WA_DL_READBACK_TRIES, WA_DL_READBACK_WAIT
#                          optional: how often a part just stored is read back before it counts as
#                          missing (12), and the seconds between those reads (10): KV can take up to
#                          a minute to show a new value (seen on 5 Dec 2026 with a 20 MiB part)
#   WA_DL_URL              optional, for --test: the site's address with its token, to print the
#                          whole test link
#   WA_DL_SITE_CODE        optional, to publish: the highest version code the players may have, when
#                          it cannot be read from what is on the site (THE APK); the codes that the
#                          site does know count all the same
# Needs bash, curl, node (as wrangler does), split and sha256sum; to publish, aapt2 or aapt, and
# apksigner or keytool.
#
# THE APK (publish only, before anything is asked or stored): it is read with aapt2 (or aapt) dump
# badging, and must be the game (com.lonewolf.arena; never the Unity test app, the goldens app or the
# test world's app) with exactly the version typed, no debuggable build and no marked test build (a
# version name with LIVETEST or TESTWORLD: Unity/Tools/build_apk.sh), and its version code must be above
# the code of the build the site offers and of the one before it (after a rollback that is the higher
# one). The same APK again (new notes) is fine. The manifest keeps each build's code; for a build
# that an older pack.sh stored, its APK is read back from KV once.
#
# THE SIGNER (publish only, before anything is asked or stored): the APK must be signed with the
# release key whose certificate SHA-256 the page shows (dl/src/page.js SIGNING_CERT_SHA256). Read
# with apksigner verify --print-certs (on PATH, else the newest build-tools of ANDROID_HOME,
# ANDROID_SDK_ROOT or ~/Android/Sdk; aapt2 is looked for the same way), else keytool -printcert
# -jarfile (v1 signatures only); another certificate, none, or no tool to read it: refused, nothing
# changed. --test skips it (its link serves no page).
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
DL="$(cd "$HERE/.." && pwd)"
PART_BYTES="${WA_DL_PART_BYTES:-20971520}"
RETRIES="${WA_DL_RETRIES:-5}"
WAIT="${WA_DL_RETRY_WAIT:-5}"
READS="${WA_DL_READBACK_TRIES:-12}"
READ_WAIT="${WA_DL_READBACK_WAIT:-10}"
GAME="com.lonewolf.arena"

die() { echo "pack.sh: $*" >&2; exit 1; }
usage() { sed -n '6,12p' "$0" | sed 's/^# \{0,1\}//' >&2; exit 2; }

[ $# -ge 1 ] || usage
case "$1" in
  --rollback|--show|--test-clear) [ $# -eq 1 ] || usage; MODE="${1#--}" ;;
  --test) [ $# -ge 2 ] && [ $# -le 3 ] || usage; MODE=test ;;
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
[[ "$READS" =~ ^[1-9][0-9]?$ ]] || die "WA_DL_READBACK_TRIES: 1 to 99"
[[ "$READ_WAIT" =~ ^[0-9]+$ ]] || die "WA_DL_READBACK_WAIT: whole seconds"

WORK="$(mktemp -d)"
chmod 700 "$WORK"
trap 'rm -rf "$WORK"' EXIT
# the token only in a file of this user's (curl reads the header from it): never on a command line
( umask 077; printf 'Authorization: Bearer %s\n' "$CLOUDFLARE_API_TOKEN" > "$WORK/auth" )

# api METHOD PATH [curl args...]: one call to the namespace's API, again on a failure (up to
# RETRIES times); the answer's body in $WORK/out. A GET of a value that is not there: status 1.
# A failure is told on stderr with curl's own error, and the answer only when it came whole (the
# API's error: a value comes only in a whole 200 answer, which is never shown); of an answer that
# broke off nothing (it may be part of a value: an APK's bytes, a manifest).
api() {
  local method="$1" path="$2"; shift 2
  local try code
  for ((try = 1; try <= RETRIES; try++)); do
    : > "$WORK/out" # (curl leaves it as it was when a call gets no answer: never an older answer taken for this one's)
    code="$(curl -sS -o "$WORK/out" -w '%{http_code}' -X "$method" -H @"$WORK/auth" --connect-timeout 20 -m 900 "$@" "$API/$path" 2> "$WORK/err")" || code=000
    if [ "$code" = 200 ]; then
      if [ "$method" = GET ] && [[ "$path" == values/* ]]; then return 0; fi
      if node -e 'process.exit(JSON.parse(require("fs").readFileSync(process.argv[1], "utf8")).success === true ? 0 : 1)' "$WORK/out" 2> /dev/null; then return 0; fi
    fi
    if [ "$code" = 404 ] && [ "$method" = GET ]; then return 1; fi
    if [ "$code" = 000 ]; then : > "$WORK/out"; fi # (curl failed: whatever came of the answer is never shown)
    echo "pack.sh: $method $path: HTTP $code (try $try of $RETRIES) $(cat "$WORK/err" "$WORK/out" 2> /dev/null | head -c 300 | tr -s '\n' ' ')" >&2
    [ "$try" -lt "$RETRIES" ] && sleep "$WAIT"
  done
  die "$method $path failed $RETRIES times: nothing more is changed"
}

# node with the manifest rules of the Worker itself (src/build.js, src/test.js), so the two never differ
js() { node --input-type=module -e "import * as B from '$DL/src/build.js'; import * as T from '$DL/src/test.js'; $1" -- "${@:2}"; }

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

# every part key of the namespace ("<12 hex>:<3 digits>"), one a line in $WORK/keys; part_keys t:
# the test's ("t:<12 hex>:<3 digits>"), and only the keys of a test are listed
part_keys() {
  local cursor="" args
  : > "$WORK/keys"
  while :; do
    args=(--get --data-urlencode "limit=1000")
    [ -n "${1:-}" ] && args+=(--data-urlencode "prefix=$1:")
    [ -n "$cursor" ] && args+=(--data-urlencode "cursor=$cursor")
    api GET keys "${args[@]}"
    cursor="$(node -e '
      const r = JSON.parse(require("fs").readFileSync(process.argv[1], "utf8"));
      const re = new RegExp(`^${process.argv[3]}[0-9a-f]{12}:[0-9]{3}$`);
      for (const k of r.result || []) if (re.test(k.name)) require("fs").appendFileSync(process.argv[2], k.name + "\n");
      process.stdout.write((r.result_info && r.result_info.cursor) || "");' "$WORK/out" "$WORK/keys" "${1:+$1:}")"
    [ -n "$cursor" ] || break
  done
}

# store_parts <prefix> [<query>]: the APK as the parts "<prefix>:000", "<prefix>:001", ... (the query
# on each write: their expiration), each read back and its SHA-256 compared; $n: how many
store_parts() {
  mkdir "$WORK/parts"
  split -b "$PART_BYTES" -d -a 3 "$APK" "$WORK/parts/"
  n=0
  for f in "$WORK"/parts/*; do
    key="$1:$(basename "$f")"
    api PUT "values/$key${2:-}" -H 'Content-Type: application/octet-stream' --data-binary @"$f"
    # (KV can take up to a minute to show a value just stored: a missing part is read again for a while)
    local read
    for ((read = 1; read <= READS; read++)); do
      api GET "values/$key" && break
      [ "$read" -lt "$READS" ] || die "part $key is not there after it was stored"
      echo "pack.sh: part $key does not show yet (KV can take up to a minute; read $read of $READS)" >&2
      sleep "$READ_WAIT"
    done
    [ "$(sha256sum < "$WORK/out" | cut -d' ' -f1)" = "$(sha256sum < "$f" | cut -d' ' -f1)" ] || die "part $key reads back different: the manifest is not changed"
    n=$((n + 1))
    echo "pack.sh: stored and checked part $n ($key, $(stat -c %s "$f") bytes)"
  done
}

# The path of the first of these tools that is there: on PATH, else in the newest build-tools folder
# (of ANDROID_HOME, ANDROID_SDK_ROOT or ~/Android/Sdk) that has one of them. Nothing when none has.
android_tool() { # <tool>...
  local t d
  for t in "$@"; do command -v "$t" && return 0; done
  for d in "${ANDROID_HOME:-}" "${ANDROID_SDK_ROOT:-}" "${HOME:-}/Android/Sdk"; do
    [ -n "$d" ] || continue
    while IFS= read -r d; do
      for t in "$@"; do
        if [ -x "$d/$t" ]; then echo "$d/$t"; return 0; fi
      done
    done < <(ls -1d "$d"/build-tools/*/ 2> /dev/null | sed 's:/$::' | sort -rV)
  done
}

# What an APK says about itself (THE APK above): PKG, CODE, NAMED (its version name) and DEBUG (yes
# for a debuggable build). Status 1 when it cannot be read, the reason in $WORK/badging.err.
read_apk() { # <apk>
  local tool line
  tool="$(android_tool aapt2 aapt)"
  [ -n "$tool" ] || die "needs aapt2 or aapt (Android build-tools) to read the APK's own version: nothing is changed"
  "$tool" dump badging "$1" > "$WORK/badging" 2> "$WORK/badging.err" || return 1
  line="$(grep -m1 "^package: " "$WORK/badging" || true)"
  PKG="$(sed -n "s/^package: name='\([^']*\)' .*/\1/p" <<< "$line")"
  CODE="$(sed -n "s/^package: .* versionCode='\([0-9]*\)' .*/\1/p" <<< "$line")"
  NAMED="$(sed -n "s/^package: .* versionName='\([^']*\)'.*/\1/p" <<< "$line")"
  DEBUG=no
  if grep -q "^application-debuggable" "$WORK/badging"; then DEBUG=yes; fi
  [ -n "$PKG" ] && [[ "$CODE" =~ ^[1-9][0-9]{0,9}$ ]]
}

# The APK to publish is the game, of the version typed, and no test build; dies on anything else.
check_apk() {
  case "${VERSION^^}" in
    *LIVETEST*|*TESTWORLD*) die "version \"$VERSION\" is the mark of a test build, never for players: nothing is changed" ;;
  esac
  read_apk "$APK" || die "cannot read what $APK says about itself: $(head -c 300 "$WORK/badging.err" | tr -s '\n' ' ')(nothing is changed)"
  [ "$PKG" = "$GAME" ] || die "$APK is $PKG, not the game ($GAME): nothing is changed"
  [ "$NAMED" = "$VERSION" ] || die "$APK is version $NAMED (code $CODE), not the $VERSION typed: nothing is changed"
  [ "$DEBUG" = no ] || die "$APK is a debuggable build, never for players: nothing is changed"
  echo "pack.sh: the APK is $PKG $NAMED (code $CODE)"
}

# The version code of a build on the site: its manifest's, else (an older pack.sh stored it) its APK's,
# read back from KV; nothing when it cannot be read.
site_code() { # <code or -> <id> <parts> <sha256>
  local i
  if [ "$1" != - ]; then echo "$1"; return 0; fi
  : > "$WORK/site.apk"
  for ((i = 0; i < $3; i++)); do
    api GET "values/$2:$(printf '%03d' "$i")" || return 0
    cat "$WORK/out" >> "$WORK/site.apk"
  done
  if [ "$(sha256sum < "$WORK/site.apk" | cut -d' ' -f1)" = "$4" ] && read_apk "$WORK/site.apk"; then echo "$CODE"; fi
  rm -f "$WORK/site.apk"
}

# The APK's code is above every code the site has offered (the current build's and the previous
# one's) and above WA_DL_SITE_CODE, or the APK is the current build itself; dies on anything else.
# WA_DL_SITE_CODE also stands in for a build whose code the manifest does not name.
check_code() {
  local name code id parts sha known given="${WA_DL_SITE_CODE:-}" mine="$CODE"
  [ -z "$given" ] || [[ "$given" =~ ^[1-9][0-9]{0,9}$ ]] || die "WA_DL_SITE_CODE: a version code (digits)"
  js 'import { readFileSync, writeFileSync } from "node:fs";
    const [file, sha, out, given] = process.argv.slice(1);
    const m = JSON.parse(readFileSync(file, "utf8"));
    const builds = [m, m && m.prev].filter((b) => b && B.buildOf(b));
    const code = (b) => (Number.isSafeInteger(b.code) && b.code > 0 ? b.code : "-");
    const lines = builds.map((b) => `${b.name} ${code(b)} ${b.id} ${b.parts} ${b.sha256}\n`);
    if (given) lines.push(`WA_DL_SITE_CODE ${given} - - -\n`);
    writeFileSync(out, (m && m.sha256 === sha ? [] : lines).join(""));' \
    "$WORK/cur.json" "$SHA" "$WORK/site" "$given" || exit 1
  while read -r name code id parts sha; do
    [ "$code" != - ] || [ -z "$given" ] || continue
    known="$(site_code "$code" "$id" "$parts" "$sha")"
    [ -n "$known" ] || die "cannot read the version code of $name, which is on the site: give the highest version code the players may have as WA_DL_SITE_CODE=<code>; nothing is changed"
    [ "$mine" -gt "$known" ] || die "version code $mine is not above $known ($name): Android installs no lower version over a higher one, and two builds with one code cannot be told apart. Build it again with a higher code (to offer the build before the current one again: --rollback); nothing is changed"
  done < "$WORK/site"
  CODE="$mine"
}

# The APK's signer certificate against the page's (THE SIGNER above); dies on anything else.
check_signer() {
  local want tool found
  want="$(sed -n "s/^export const SIGNING_CERT_SHA256 = '\([0-9a-f]\{64\}\)';\$/\1/p" "$DL/src/page.js")"
  [[ "$want" =~ ^[0-9a-f]{64}$ ]] || die "cannot read SIGNING_CERT_SHA256 in dl/src/page.js: nothing is changed"
  tool="$(android_tool apksigner)"
  if [ -n "$tool" ]; then
    "$tool" verify --print-certs "$APK" > "$WORK/signer" 2> "$WORK/signer.err" \
      || die "apksigner does not verify $APK: $(head -c 300 "$WORK/signer.err" | tr -s '\n' ' ')(nothing is changed)"
    found="$(sed -n 's/^Signer.* certificate SHA-256 digest: \([0-9a-f]\{64\}\)[[:space:]]*$/\1/p' "$WORK/signer" | sort -u)"
  elif command -v keytool > /dev/null; then
    keytool -printcert -jarfile "$APK" > "$WORK/signer" 2>&1 || true
    found="$(sed -n 's/^[[:space:]]*SHA256: \([0-9A-Fa-f:]\{95\}\)[[:space:]]*$/\1/p' "$WORK/signer" | tr -d ':' | tr 'A-F' 'a-f' | sort -u)"
  else
    die "needs apksigner (Android build-tools) or keytool to check the APK's signer: nothing is changed"
  fi
  [ -n "$found" ] || die "$APK: no signer certificate found (expected SHA-256 $want, dl/src/page.js SIGNING_CERT_SHA256): nothing is changed"
  [ "$found" = "$want" ] || die "$APK is signed with another certificate: found SHA-256 $(echo $found), expected $want (dl/src/page.js SIGNING_CERT_SHA256): nothing is changed"
  echo "pack.sh: signed with the release certificate (SHA-256 $want)"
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
    // (a phone that has the build taken back cannot install the one before it: its code is lower)
    const code = (b) => (Number.isSafeInteger(b.code) && b.code > 0 ? b.code : 0);
    const down = code(cur) > code(prev) || !code(cur);
    const has = `${B.buildOf(cur).version || cur.name}${code(cur) ? ` (code ${code(cur)})` : ""}`;
    writeFileSync(process.argv[4], down ? `pack.sh: a phone that has ${has} already is not helped by this: Android installs no lower version over a higher one, and a player who uninstalls it to go back loses his key.\npack.sh: for those phones, publish a new build with a code above ${code(cur) || "its own"} as soon as it is tested.\n` : "");
    writeFileSync(process.argv[3], `${prev.id} ${B.buildOf(prev).parts}\n`);' "$WORK/cur.json" "$WORK/new.json" "$WORK/want" "$WORK/note" || exit 1
  read -r ID PARTS < "$WORK/want"
  part_keys
  have="$(grep -c "^$ID:" "$WORK/keys" || true)"
  [ "$have" = "$PARTS" ] || die "the previous build has $have of its $PARTS parts in KV: not going back to it"
  api PUT values/m -H 'Content-Type: application/octet-stream' --data-binary @"$WORK/new.json"
  echo "pack.sh: the previous build is the current one again:"
  cp "$WORK/new.json" "$WORK/cur.json"
  show
  cat "$WORK/note"
  ;;

publish)
  APK="$1"; VERSION="$2"; NOTES="$3"
  [ -f "$APK" ] || die "no file $APK"
  [ -f "$NOTES" ] || die "no notes file $NOTES (the what-is-new lines; an empty file for none)"
  [ "$(head -c 4 "$APK" | od -An -tx1 | tr -d ' \n')" = 504b0304 ] || die "$APK is not an APK (no zip header)"
  check_signer
  check_apk
  SIZE="$(stat -c %s "$APK")"
  SHA="$(sha256sum "$APK" | cut -d' ' -f1)"
  ID="${SHA:0:12}"
  NAME="WolfArena-$VERSION.apk"
  # the new manifest entry, checked by the Worker's own rules (version, name, parts, notes)
  js 'import { readFileSync, writeFileSync } from "node:fs";
    const [version, notesFile, size, psize, sha256, name, out, code] = process.argv.slice(1);
    const fail = (why) => { console.error(`pack.sh: ${why}`); process.exit(1); };
    if (!B.VERSION_RE.test(version)) fail(`version ${JSON.stringify(version)}: like 1.14.0 (or 1.14.0-rc.1)`);
    if (B.MONEY_RE.test(version)) fail(`version ${JSON.stringify(version)}: a word about money ("${B.moneyWord(version)}"), and the page shows the version`);
    const lines = readFileSync(notesFile, "utf8").split(/\r?\n/).map((l) => l.replace(/^\s*[-*•]\s*/, "").replace(/\s+/g, " ").trim()).filter(Boolean);
    if (lines.length > B.NOTES_MAX) fail(`${lines.length} notes: at most ${B.NOTES_MAX} lines`);
    for (const l of lines) {
      if (l.length > B.NOTE_MAX) fail(`a note of ${l.length} characters (at most ${B.NOTE_MAX}): ${l}`);
      if (B.MONEY_RE.test(l)) fail(`a note about money ("${B.moneyWord(l)}": the site never talks about money; say it another way or leave it out): ${l}`);
    }
    const e = { id: sha256.slice(0, 12), name, size: Number(size), parts: Math.ceil(Number(size) / Number(psize)), psize: Number(psize), sha256, version, code: Number(code), date: Date.now(), notes: lines };
    const b = B.buildOf(e);
    if (!b) fail(`the build does not make a manifest the site can serve: ${JSON.stringify({ ...e, notes: undefined })}`);
    if (b.notes.length !== lines.length) fail("a note the site would not show");
    writeFileSync(out, JSON.stringify(e));' "$VERSION" "$NOTES" "$SIZE" "$PART_BYTES" "$SHA" "$NAME" "$WORK/entry.json" "$CODE" || exit 1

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
  check_code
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
  store_parts "$ID"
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

test)
  APK="$2"; HOURS="${3-6}"
  [ -f "$APK" ] || die "no file $APK"
  [ "$(head -c 4 "$APK" | od -An -tx1 | tr -d ' \n')" = 504b0304 ] || die "$APK is not an APK (no zip header)"
  [[ "$HOURS" =~ ^[1-9][0-9]?$ ]] && [ "$HOURS" -le 48 ] || die "hours: 1 to 48 (6 when not given)"
  SIZE="$(stat -c %s "$APK")"
  SHA="$(sha256sum "$APK" | cut -d' ' -f1)"
  ID="${SHA:0:12}"
  TTL=$((HOURS * 3600)) # every key of the test: KV deletes it then
  # the link's own secret, never on a command line; the manifest by the Worker's rules (src/test.js)
  od -An -tx1 -N16 /dev/urandom | tr -d ' \n' > "$WORK/key"
  js 'import { readFileSync, writeFileSync } from "node:fs";
    const [size, psize, sha256, file, keyFile, ttl, out, want] = process.argv.slice(1);
    const e = { id: sha256.slice(0, 12), name: file, size: Number(size), parts: Math.ceil(Number(size) / Number(psize)), psize: Number(psize), sha256, key: readFileSync(keyFile, "utf8"), until: Date.now() + Number(ttl) * 1000 };
    if (!T.testOf(e)) e.name = "WolfArena-test.apk";
    if (!T.testOf(e)) { console.error("pack.sh: the test does not make a manifest the site can serve"); process.exit(1); }
    writeFileSync(out, JSON.stringify(e));
    writeFileSync(want, `${e.name} ${e.parts} ${new Date(e.until).toISOString().slice(0, 19)}Z\n`);' \
    "$SIZE" "$PART_BYTES" "$SHA" "$(basename "$APK")" "$WORK/key" "$TTL" "$WORK/t.json" "$WORK/want" || exit 1
  read -r NAME PARTS UNTIL < "$WORK/want"
  store_parts "t:$ID" "?expiration_ttl=$TTL" >&2
  [ "$n" = "$PARTS" ] || die "$n parts stored, $PARTS expected"
  api PUT "values/t?expiration_ttl=$TTL" -H 'Content-Type: application/octet-stream' --data-binary @"$WORK/t.json"
  # the parts of the test before it (and of a --test that broke off before its manifest)
  part_keys t
  while read -r key; do
    case "$key" in "t:$ID":*) continue ;; esac
    api DELETE "values/$key"
    echo "pack.sh: deleted $key (the test before)" >&2
  done < "$WORK/keys"
  echo "pack.sh: the test build: $NAME  $SIZE bytes  sha256 $SHA  until $UNTIL" >&2
  echo "pack.sh: its link is on stdout, only for the test phones: never share it or write it down" >&2
  echo "${WA_DL_URL:+${WA_DL_URL%/}/}t/$(cat "$WORK/key")/$NAME"
  ;;

test-clear)
  # the manifest first, so the link ends at once, and unread (a DELETE of a key that is not there
  # succeeds too): its key is never fetched, and no read can fail before the link ends; then every
  # part of a test
  api DELETE values/t
  part_keys t
  while read -r key; do api DELETE "values/$key"; done < "$WORK/keys"
  echo "pack.sh: no test link now ($(wc -l < "$WORK/keys") parts of a test deleted)"
  ;;
esac
