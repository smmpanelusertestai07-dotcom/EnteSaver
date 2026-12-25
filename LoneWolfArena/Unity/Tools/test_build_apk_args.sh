#!/usr/bin/env bash
# Tests Tools/build_apk.sh's command line without Unity, an APK, the Android tools or any key (the sp-release lane):
# THE LIVE-TEST BUILD's option (--live-test --accounts <ids>: the accounts' form, never with --release, the accounts
# from the command line only, the -LIVETEST.apk file name) and its version-name marker; THE TEST-WORLD BUILD's
# (--test-world <file>: the address' rule, from a file only and in no message, never with another kind of build, the
# -TESTWORLD.apk file name) and its marks in an APK; with the release's options beside them, and what the release asks of
# its save secret and of its key (stand-ins: no key is read). Each refusal must come
# before the build's tools are looked for (exit 2); a command line that is accepted goes on to them and stops there (the
# stand-in env.sh names no Android tools: "set ANDROID_BUILD_TOOLS"), so nothing is built. Takes a few seconds. The
# whole script with a debug APK: Tools/test_build_apk.sh.
#
#   bash Tools/test_build_apk_args.sh
#
# Exit code: 0 all passed, 1 a test failed, 3 no temporary folder.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
T="$(mktemp -d)" || { echo "test_build_apk_args: no temporary folder (mktemp failed)"; exit 3; }
[ -n "$T" ] && [ -d "$T" ] || { echo "test_build_apk_args: no temporary folder (mktemp failed)"; exit 3; }
trap 'rm -rf -- "${T:?}"' EXIT
# shellcheck source=build_apk.sh
. "$here/build_apk.sh"
set +e
FAILS=0
ok() { echo "ok: $1"; }
bad() { echo "FAILED: $1"; FAILS=$((FAILS + 1)); }

A1=0123456789abcdef0123456789abcdef
A2=fedcba9876543210fedcba9876543210

# The accounts' form: 1 to 4 ids of 32 lower-case hex digits, joined by commas.
for good in "$A1" "$A1,$A2" "$A1,$A2,$A1,$A2" "$A1,$A1"; do
  if live_test_accounts_problem "$good" > /dev/null; then ok "accounts '$good' are taken"; else bad "accounts '$good' are taken"; fi
done
for wrong in "" "${A1:0:31}" "${A1}0" "0123456789ABCDEF0123456789ABCDEF" "$A1 $A2" "$A1, $A2" "$A1," ",$A1" "$A1;$A2" \
  "$A1,$A2,$A1,$A2,$A1" "g123456789abcdef0123456789abcdef"; do
  why="$(live_test_accounts_problem "$wrong")"
  if [ $? != 0 ] && grep -qF "1 to 4 account ids" <<< "$why"; then ok "accounts '$wrong' are refused"; else bad "accounts '$wrong' are refused"; fi
done

# THE SAVE SECRET of a release is the one whose SHA-256 the repository names (LoneWolfArena/tools/save_secret.sha256):
# another one of the same length and a cut one would take every player's profile away. Stand-ins only.
SECRET="$(head -c 24 /dev/urandom | od -An -tx1 | tr -d ' \n')"
printf '%s\n' "$SECRET" > "$T/secret"
printf '%s' "$SECRET" | sha256sum | cut -c1-64 > "$T/secret.sha256"
if [ "$(read_save_secret "$T/secret" "$T/secret.sha256" 2> /dev/null)" = "$SECRET" ]; then ok "the save secret of the releases is taken"
else bad "the save secret of the releases is taken"; fi
refused_secret() {  # <what it is> <the secret> <the file with the SHA-256> <words of the reason>
  printf '%s\n' "$2" > "$T/other"
  why="$(read_save_secret "$T/other" "$3" 2>&1)"
  if [ $? != 0 ] && grep -qF -- "$4" <<< "$why" && ! grep -qF -- "$2" <<< "$why"; then ok "a save secret is refused: $1"
  else bad "a save secret is refused: $1 (or it is shown; not '$4')"; fi
}
refused_secret "another one of the same length" "$(head -c 24 /dev/urandom | od -An -tx1 | tr -d ' \n')" "$T/secret.sha256" "is NOT the one"
refused_secret "a cut one" "${SECRET:0:40}" "$T/secret.sha256" "is NOT the one"
refused_secret "the real one, when nothing says which one that is" "$SECRET" "$T/none.sha256" "tools/save_secret.sh record"
if [ "$(cd "$here/../.." && pwd -P)/tools/save_secret.sh" = "$SAVE_SECRET_SH" ] && [ -f "$SAVE_SECRET_SH" ]; then
  ok "  (the check is the Godot build's: LoneWolfArena/tools/save_secret.sh)"
else bad "  (the check is the Godot build's: LoneWolfArena/tools/save_secret.sh)"; fi

# THE RELEASE'S IDENTITY: the package and the certificate the repository names (LoneWolfArena/tools/release_identity.txt).
# A release signed with another key installs over no game on any phone, so another key in the key folder builds nothing.
CERT_A="$(printf 'a stand-in' | sha256sum | cut -c1-64)"
CERT_B="$(printf 'another one' | sha256sum | cut -c1-64)"
identity() {  # <name> <the file's text (printf's form)> <package | certificate> <what is read; empty: refused>
  local got rc
  printf "$2" > "$T/identity.txt"
  got="$(release_identity "$3" "$T/identity.txt" 2> "$T/identity.err")"
  rc=$?
  if [ "$got" = "$4" ] && { { [ -n "$4" ] && [ "$rc" = 0 ]; } || { [ -z "$4" ] && [ "$rc" != 0 ] && grep -qF "does not name the release's $3" "$T/identity.err"; }; }; then
    ok "the release's $3 is $([ -n "$4" ] && echo read || echo refused): $1"
  else
    bad "the release's $3 is $([ -n "$4" ] && echo read || echo refused): $1 (exit $rc, '$got')"
  fi
}
BOTH="# words\n# package in.words\npackage com.example.game2\ncertificate $CERT_A\n"
identity "one line each" "$BOTH" package com.example.game2
identity "one line each" "$BOTH" certificate "$CERT_A"
identity "no line" "# certificate $CERT_A\npackage com.example.game2\n" certificate ""
identity "no line" "certificate $CERT_A\n" package ""
identity "two lines" "${BOTH}certificate $CERT_B\n" certificate ""
identity "one that is cut" "package com.example.game2\ncertificate ${CERT_A:0:63}\n" certificate ""
identity "one in capitals" "package com.example.game2\ncertificate ${CERT_A^^}\n" certificate ""
identity "a word after it" "package com.example.game2 x\ncertificate $CERT_A\n" package ""
identity "one part alone" "package game\ncertificate $CERT_A\n" package ""
rm -f "$T/identity.txt"
if ! release_identity certificate "$T/identity.txt" > /dev/null 2>&1; then ok "  (nor without the file)"; else bad "  (nor without the file)"; fi
if [ "$IDENTITY" = "$(cd "$here/../.." && pwd -P)/tools/release_identity.txt" ] && [ "$RELEASE_PACKAGE" = "$(sed -n 's/^package //p' "$IDENTITY")" ]; then
  ok "  (build_apk.sh's package is the repository's: LoneWolfArena/tools/release_identity.txt)"
else bad "  (build_apk.sh's package is the repository's: LoneWolfArena/tools/release_identity.txt)"; fi
why="$(release_key_problem "$CERT_A" "$CERT_A")"
if [ $? = 0 ] && [ -z "$why" ]; then ok "the release's own key is taken"; else bad "the release's own key is taken ('$why')"; fi
why="$(release_key_problem "$CERT_B" "$CERT_A")"
if [ $? != 0 ] && grep -qF "is NOT the release's" <<< "$why" && grep -qF "$CERT_A" <<< "$why" && grep -qF "$CERT_B" <<< "$why" \
  && grep -qF "release_identity.py switch <package>" <<< "$why"; then ok "another key is refused: which one it is, which one is wanted, and the one switch to a new one"
else bad "another key is refused: which one it is, which one is wanted, and the one switch to a new one ('$why')"; fi

# The marker: a live-test build's version name ends in -LIVETEST, no other build's holds LIVETEST.
for pair in "1.14.1-unity.2-LIVETEST 1 0" "1.14.1-unity.2 1 1" "1.14.1-LIVETEST-unity.2 1 1" "1.14.1-unity.2 0 0" \
  "1.15.0 0 0" "1.14.1-unity.2-LIVETEST 0 1" "LIVETEST 0 1" " 1 1"; do
  read -r name live want <<< "$pair"
  [ "$name" = 1 ] && { name=""; live=1; want=1; }
  live_test_name_problem "$name" "$live" > /dev/null
  got=$?
  [ "$got" != 0 ] && got=1
  if [ "$got" = "$want" ]; then ok "version name '$name' (live-test $live): $([ "$want" = 0 ] && echo taken || echo refused)"
  else bad "version name '$name' (live-test $live): want $want, got $got"; fi
done

# THE TEST-WORLD BUILD's address: one line https://<host>/<gate>, the game's own rule (Core/TestWorldUrl.cs), said without
# the address or a part of it. (made up: no such host exists, RFC 2606)
HOST=world.invalid
GATE=a1b2c3d4e5f6g7h8i9j0k1l2
WORLD="https://$HOST/$GATE"
hidden() { ! grep -qF -- "$GATE" <<< "$1" && ! grep -qF -- "$HOST" <<< "$1"; }   # (no part of the address in a text)
PART63="$(printf 'a%.0s' {1..63})"
for good in "$WORLD" "$WORLD\n" "$WORLD\r\n" "https://srv1.hstgr.example/${GATE}${GATE:0:16}" "https://1-a.b2.x9/$GATE" \
  "https://$PART63.example/$GATE" "https://notworkers.dev/$GATE" "https://workers.dev.example/$GATE" \
  "https://wolf-world-front.wolfarena.workers.dev/$GATE" "https://wolf-world-front.another-name.workers.dev/$GATE"; do
  if why="$(printf "$good" | test_world_problem "$WORLD_RULE")" && [ -z "$why" ]; then ok "a good address is taken"
  else bad "a good address is taken: '$good' ($why)"; fi
done
refused_world() {  # <what it is> <text (printf's form)> <words of the reason>
  why="$(printf "$2" | test_world_problem "$WORLD_RULE")"
  if [ $? != 0 ] && grep -qF -- "$3" <<< "$why" && hidden "$why"; then ok "the address is refused: $1"
  else bad "the address is refused: $1 (it said '$why', not '$3')"; fi
}
refused_world "an empty file" "" "there is no address"
refused_world "an empty line" "\n" "there is no address"
refused_world "two of them" "$WORLD\n$WORLD\n" "more than one line"
refused_world "an empty line after it" "$WORLD\n\n" "more than one line"
refused_world "a line before it" "# the world\n$WORLD\n" "more than one line"
refused_world "two on one line" "$WORLD$WORLD" "more than one address"
refused_world "plain http" "http://$HOST/$GATE" "does not start with https://"
refused_world "a WebSocket's" "wss://$HOST/$GATE" "does not start with https://"
refused_world "HTTPS in capitals" "HTTPS://$HOST/$GATE" "does not start with https://"
refused_world "a space before it" " $WORLD" "does not start with https://"
refused_world "no scheme" "$HOST/$GATE" "does not start with https://"
for odd in "u@$HOST/$GATE" "u:p@$HOST/$GATE" "$HOST:8443/$GATE" "$HOST/$GATE?x=1" "$HOST/$GATE#x" "$HOST/%%61$GATE" "$HOST\\\\$GATE" \
  "$HOST/$GATE " "World.invalid/$GATE" "$HOST/A$GATE" "wörld.invalid/$GATE" "$HOST/$GATE\t" "$HOST/$GATE;" "$HOST/${GATE}_" "$HOST/$GATE\001" "[2001:db8::1]/$GATE"; do
  refused_world "a character that has no place in it ($odd)" "https://$odd" "holds a character that has no place in it"
done
refused_world "no gate" "https://$HOST" "has no gate"
refused_world "an empty gate" "https://$HOST/" "24 to 40 characters"
refused_world "a \"/\" at its end" "$WORLD/" "more than one part"
refused_world "a second part" "$WORLD/v1" "more than one part"
refused_world "two \"/\"" "https://$HOST//$GATE" "more than one part"
refused_world "a gate of 23 characters" "https://$HOST/${GATE:0:23}" "24 to 40 characters"
refused_world "a gate of 41 characters" "https://$HOST/$GATE${GATE:0:17}" "24 to 40 characters"
refused_world "a \"-\" in the gate" "https://$HOST/a-$GATE" "a character that is not a-z or 0-9"
refused_world "no host" "https:///$GATE" "the host"
refused_world "a host of one part" "https://localhost/$GATE" "the host"
refused_world "an IPv4 address" "https://192.0.2.7/$GATE" "the host"
refused_world "an empty part of the host" "https://world..invalid/$GATE" "the host"
refused_world "a dot at the host's end" "https://$HOST./$GATE" "the host"
refused_world "a part that starts with \"-\"" "https://-world.invalid/$GATE" "the host"
refused_world "a part that ends with \"-\"" "https://world-.invalid/$GATE" "the host"
refused_world "a part of 64 characters" "https://a$PART63.example/$GATE" "the host"
refused_world "a host of more than 253 characters" "https://$PART63.$PART63.$PART63.$PART63.ex/$GATE" "the host"
# (the test world beside the live servers has one name, the one the server's own tool gives its front; no look-alike of it)
front="$(node --input-type=module -e 'const { nameOf } = await import(process.argv[1]); console.log(nameOf("front"))' \
  "$(cd "$here/../../server/world" && pwd -P)/cf_build.mjs" 2> /dev/null)"
rule="$(sed -n 's/.*const string WORLD_FRONT = "\([^"]*\)".*/\1/p' "$WORLD_RULE")"
if [ -n "$rule" ] && [ "$rule" = "$front" ]; then ok "the test world's front has one name in the game's rule and in the server's tool"
else bad "the test world's front has one name in the game's rule ('$rule') and in the server's tool ('$front', server/world/cf_build.mjs)"; fi
for live in wolf-world-front.workers.dev wolf-world-front.a.b.workers.dev x.wolf-world-front.wolfarena.workers.dev \
  wolf-world-fronts.wolfarena.workers.dev my-wolf-world-front.wolfarena.workers.dev wolf-world-api.wolfarena.workers.dev; do
  refused_world "a name that only looks like the test world's ($live)" "https://$live/$GATE" "a live server's"
done
for live in workers.dev any.workers.dev a.b.workers.dev $(sed -n 's/^ *"\([a-z.-]*\)",.*/\1/p' "$WORLD_RULE") wa-relay.wolfarena.workers.dev; do
  refused_world "a live server's of the game ($live)" "https://$live/$GATE" "a live server's"
done
sed 's/"workers\.dev"/"moved.example"/; s/"wa-api\.[a-z.]*"/"api.other.example"/' "$WORLD_RULE" > "$T/moved.cs"
for live in x.moved.example api.other.example; do
  why="$(printf 'https://%s/%s' "$live" "$GATE" | test_world_problem "$T/moved.cs")"
  if [ $? != 0 ] && grep -qF "a live server's" <<< "$why"; then ok "  the live servers are the ones the game's rule names"
  else bad "  the live servers are the ones the game's rule names ($live: '$why')"; fi
done
: > "$T/empty.cs"
for rule in "$T/none.cs" "$T/empty.cs"; do
  why="$(printf '%s' "$WORLD" | test_world_problem "$rule")"
  if [ $? != 0 ] && grep -qF "live servers" <<< "$why"; then ok "  without them nothing is taken"; else bad "  without them nothing is taken ('$why')"; fi
done
refused_world "a file that is longer than an address" "$WORLD$(printf 'a%.0s' {1..4100})" "longer than an address"

# Its marks in an APK: the version name's end and the name on the phone; no other build has one of them.
while IFS='|' read -r name label world want; do
  test_world_name_problem "$name" "$label" "$world" > /dev/null
  got=$?
  [ "$got" != 0 ] && got=1
  if [ "$got" = "$want" ]; then ok "version name '$name', app '$label' (test world $world): $([ "$want" = 0 ] && echo taken || echo refused)"
  else bad "version name '$name', app '$label' (test world $world): want $want, got $got"; fi
done << 'EOF'
1.14.1-unity.2-TESTWORLD|WOLF WORLD TEST|1|0
1.14.1-unity.2|WOLF WORLD TEST|1|1
1.14.1-TESTWORLD-unity.2|WOLF WORLD TEST|1|1
1.14.1-unity.2-TESTWORLD|WOLF ARENA|1|1
1.14.1-unity.2-TESTWORLD||1|1
|WOLF WORLD TEST|1|1
1.14.1-unity.2|WOLF ARENA|0|0
1.15.0|WOLF ARENA|0|0
1.14.1-unity.2-LIVETEST|WOLF ARENA|0|0
1.14.1-unity.2-TESTWORLD|WOLF ARENA|0|1
1.14.1-unity.2|WOLF WORLD TEST|0|1
EOF
# (.. and its kind with money: -MONEY before that end, which no other build has)
while IFS='|' read -r name world money want; do
  test_world_name_problem "$name" "$([ "$world" = 1 ] && echo "WOLF WORLD TEST" || echo "WOLF ARENA")" "$world" "$money" > /dev/null
  got=$?
  [ "$got" != 0 ] && got=1
  if [ "$got" = "$want" ]; then ok "version name '$name' (test world $world, with money $money): $([ "$want" = 0 ] && echo taken || echo refused)"
  else bad "version name '$name' (test world $world, with money $money): want $want, got $got"; fi
done << 'EOF'
1.14.1-unity.2-MONEY-TESTWORLD|1|1|0
1.14.1-unity.2-TESTWORLD|1|0|0
1.14.1-unity.2-TESTWORLD|1|1|1
1.14.1-unity.2-MONEY-TESTWORLD|1|0|1
1.14.1-TESTWORLD-MONEY|1|1|1
1.14.1-unity.2-MONEY|0|0|1
1.14.1-unity.2|0|0|0
EOF
# A RELEASE IS BUILT FROM A COMMIT and nothing else: which files of the project are in none (uncommitted: the question uwrun
# asks for the APK's first log line), so that a build that would be refused at its end is not begun. A change beside the
# Unity project, a file git ignores and a project git does not know say nothing.
TREE="$T/tree"
in_tree() { git -C "$TREE" -c user.name=stand-in -c user.email=stand-in -c commit.gpgsign=false -c core.hooksPath=/dev/null "$@"; }
loose() {  # <what> <the lines, joined by "|">
  local got
  got="$(uncommitted "$TREE/game" | paste -sd'|')"
  if [ "$got" = "$2" ]; then ok "files in no commit: $1"; else bad "files in no commit: $1 (want '$2', got '$got')"; fi
}
mkdir -p "$TREE/game/Assets"
echo one > "$TREE/game/Assets/a.txt"
echo one > "$TREE/beside.txt"
printf '*.log\n' > "$TREE/.gitignore"
loose "a project git does not know" ""
git init -q "$TREE"
loose "a repository without a commit" ""
in_tree add -- .gitignore beside.txt game/Assets/a.txt && in_tree commit -q -m one
loose "none" ""
echo two > "$TREE/beside.txt"
echo two > "$TREE/game/Assets/unity.log"
loose "none (a change beside the project, a file git ignores)" ""
echo two > "$TREE/game/Assets/a.txt"
echo new > "$TREE/game/Assets/b.txt"
loose "a change and a new file" " M game/Assets/a.txt|?? game/Assets/b.txt"
in_tree add -- game/Assets/b.txt
loose "a file that is added but in no commit yet" " M game/Assets/a.txt|A  game/Assets/b.txt"
for n in 01 02 03 04 05 06 07 08 09 10 11 12; do echo new > "$TREE/game/Assets/c$n.txt"; done
if [ "$(uncommitted "$TREE/game" | wc -l)" = 10 ]; then ok "  (the first ten of many)"; else bad "  (the first ten of many)"; fi
ASKED='"${git[@]}" status --porcelain -- . 2> /dev/null'
if grep -qF "$ASKED" "$here/uwrun.sh" && grep -qF "$ASKED" "$here/build_apk.sh"; then ok "  (asked as uwrun asks it: commit_of)"
else bad "  (asked as uwrun asks it: commit_of)"; fi

# (the script's own copies of them are the game's: BuildInfo.cs)
for pair in "TestWorldPackage=$WORLD_PACKAGE" "TestWorldLabel=$WORLD_LABEL" "TestWorldBanner=$WORLD_BANNER" "TestWorldResource=$WORLD_TEXT" \
  "TestWorldSuffix=-TESTWORLD" "TestWorldMoneyMark=-MONEY" "TestWorldMoneyBanner=$WORLD_MONEY_BANNER"; do
  if grep -qF "const string ${pair%%=*} = \"${pair#*=}\";" "$here/../$BUILD_INFO"; then ok "BuildInfo.${pair%%=*} is '${pair#*=}'"
  else bad "BuildInfo.${pair%%=*} is '${pair#*=}'"; fi
done

# The address in the APK: in the one text the build reads at its start, and nowhere else; no other build has that text.
data_apk() {  # <out.apk> <entry> <text (printf's form)>...
  python3 -I -c 'import sys, zipfile
with zipfile.ZipFile(sys.argv[1], "w", zipfile.ZIP_DEFLATED) as z:
    for name, text in zip(sys.argv[2::2], sys.argv[3::2]):
        z.writestr(name, text)' "$@"
}
D=assets/bin/Data
CODE="$D/Managed/Metadata/global-metadata.dat"
data_apk "$T/world.apk" "$CODE" "x TestWorldAddress x" "$D/0a1b" "x TestWorldAddress x $WORLD
 x" "$D/0c2d" "another file"
data_apk "$T/plain.apk" "$CODE" "x TestWorldAddress x" "$D/0c2d" "another file"
data_apk "$T/twice.apk" "$D/0a1b" "x TestWorldAddress $WORLD" "$D/boot.config" "$WORLD"
data_apk "$T/other.apk" "$D/0a1b" "x TestWorldAddress https://other.invalid/$GATE"
data_apk "$T/none.apk" "$D/0c2d" "no such text"
echo "no zip" > "$T/broken.apk"
for line in "world 1 0" "plain 1 1" "twice 1 1" "other 1 1" "none 1 1" "broken 1 1" "plain 0 0" "none 0 0" "world 0 1" "other 0 1" "broken 0 1"; do
  read -r apk world want <<< "$line"
  why="$(printf '%s' "$WORLD" | check_world_text "$T/$apk.apk" "$world" 2>&1)"
  got=$?
  [ "$got" != 0 ] && got=1
  if [ "$got" = "$want" ] && hidden "$why"; then ok "an APK like '$apk' (test world $world): $([ "$want" = 0 ] && echo taken || echo refused)"
  else bad "an APK like '$apk' (test world $world): want $want, got $got ($why)"; fi
done

# A test build's signature: the debug key's one name, in either order (keytool's and the Android Gradle plugin's), and no
# other; a stand-in for apksigner prints the certificate.
mkdir -p "$T/bt"
printf '%s\n' '#!/usr/bin/env bash' 'echo "Number of signers: ${SIGNERS:-1}"' 'echo "Signer #1 certificate DN: $DN"' \
  'echo "Signer #1 certificate SHA-256 digest: 00"' > "$T/bt/apksigner"
chmod +x "$T/bt/apksigner"
while IFS='|' read -r dn signers want; do
  (BT="$T/bt" DN="$dn" SIGNERS="$signers"; export DN SIGNERS; check_signature "$T/x.apk" "") > /dev/null 2>&1
  got=$?
  [ "$got" != 0 ] && got=1
  if [ "$got" = "$want" ]; then ok "a debug build signed by '$dn' ($signers): $([ "$want" = 0 ] && echo taken || echo refused)"
  else bad "a debug build signed by '$dn' ($signers): want $want, got $got"; fi
done << 'EOF'
CN=Android Debug, O=Android, C=US|1|0
C=US, O=Android, CN=Android Debug|1|0
CN=Android Debug, O=Android, C=US|2|1
CN=Android Debug, O=Another, C=US|1|1
C=US, O=Android, CN=Android Debug, OU=x|1|1
CN=Android Debug|1|1
CN=Wolf Arena|1|1
EOF

# The whole command line, with a stand-in env.sh that names no Android tools.
printf '%s\n' "# a stand-in env.sh: no Android tools, no key folder" > "$T/env.sh"
mkdir -p "$T/wt"
run() {  # <env...> -- <build_apk.sh arguments...>: its output in $T/out.txt, its exit code
  local -a envs=()
  while [ "$1" != -- ]; do envs+=("$1"); shift; done
  shift
  # (the machine's own Android tools never count: an accepted command line stops where they are looked for)
  env -u UW_LIVE_TEST_ACCOUNTS -u WA_LIVE_TEST_ACCOUNTS -u WA_RELEASE_VERSION_CODE -u WA_RELEASE_VERSION_NAME -u WA_FAST -u WA_NO_PACING \
    -u UW_TEST_WORLD_FILE -u WA_TEST_WORLD_FILE -u ANDROID_BUILD_TOOLS -u ANDROID_JDK \
    UW_ENV="$T/env.sh" ${envs[@]+"${envs[@]}"} bash "$here/build_apk.sh" "$@" > "$T/out.txt" 2>&1
}
expect() {  # <name> <exit code> <text> <env...> -- <arguments...>
  local name="$1" want="$2" text="$3" rc
  shift 3
  run "$@"
  rc=$?
  if [ "$rc" = "$want" ] && grep -qF -- "$text" "$T/out.txt" && hidden "$(cat "$T/out.txt")"; then
    ok "$name"
  else
    bad "$name (exit $rc, want $want and '$text', and no part of a test world's address)"
    sed 's/^/    /' "$T/out.txt" | tail -4
  fi
}
LIVE_APK="$T/x-LIVETEST.apk"
expect "a live-test command line goes on to the build's tools" 1 "set ANDROID_BUILD_TOOLS in env.sh" \
  -- --live-test --accounts "$A1,$A2" "$T/wt" "$LIVE_APK"
expect "--live-test without --accounts is refused" 2 "--live-test needs --accounts" -- --live-test "$T/wt" "$LIVE_APK"
expect "--accounts without a value is refused" 2 "1 to 4 account ids" -- --live-test --accounts "$T/wt" "$LIVE_APK"
expect "accounts not of the form are refused" 2 "1 to 4 account ids" \
  -- --live-test --accounts "$A1 $A2" "$T/wt" "$LIVE_APK"
expect "upper-case ids are refused" 2 "1 to 4 account ids" \
  -- --live-test --accounts 0123456789ABCDEF0123456789ABCDEF "$T/wt" "$LIVE_APK"
expect "--live-test with --release after it is refused" 2 "--live-test is never a release" \
  -- --live-test --accounts "$A1" --release --version-code 33 --version-name 1.15.0 "$T/wt" "$LIVE_APK"
expect "--release with --live-test after it is refused" 2 "options first; never" \
  -- --release --version-code 33 --version-name 1.15.0 --live-test --accounts "$A1" "$T/wt" "$LIVE_APK"
expect "--accounts alone is refused" 2 "a live-test build is" -- --accounts "$A1" "$T/wt" "$LIVE_APK"
expect "a live-test APK's file name must end in -LIVETEST.apk" 2 "ends in -LIVETEST.apk" \
  -- --live-test --accounts "$A1" "$T/wt" "$T/x.apk"
expect "no other build's name holds LIVETEST" 2 "only a live-test build" -- "$T/wt" "$T/x-LIVETEST.apk"
expect "accounts in the environment are refused" 2 "UW_LIVE_TEST_ACCOUNTS or WA_LIVE_TEST_ACCOUNTS is set" \
  UW_LIVE_TEST_ACCOUNTS="$A1" -- --live-test --accounts "$A1" "$T/wt" "$LIVE_APK"
expect "  WA_LIVE_TEST_ACCOUNTS too, for a test build" 2 "UW_LIVE_TEST_ACCOUNTS or WA_LIVE_TEST_ACCOUNTS is set" \
  WA_LIVE_TEST_ACCOUNTS="$A1" -- "$T/wt" "$T/x.apk"
printf 'export UW_LIVE_TEST_ACCOUNTS=%s\n' "$A1" > "$T/env-live.sh"
expect "  and in env.sh" 2 "UW_LIVE_TEST_ACCOUNTS or WA_LIVE_TEST_ACCOUNTS is set" \
  UW_ENV="$T/env-live.sh" -- --live-test --accounts "$A1" "$T/wt" "$LIVE_APK"
expect "a live-test build is never a fast build" 2 "WA_FAST" WA_FAST=1 -- --live-test --accounts "$A1" "$T/wt" "$LIVE_APK"
expect "nor one without frame pacing" 2 "WA_NO_PACING: this build always paces its frames" \
  WA_NO_PACING=1 -- --live-test --accounts "$A1" "$T/wt" "$LIVE_APK"
expect "nor is a test build" 2 "uwrun apk <worktree> <out.apk> nopacing" WA_NO_PACING=1 -- "$T/wt" "$T/x.apk"
expect "nor the release" 2 "a release build is never one without frame pacing" \
  WA_NO_PACING=1 -- --release --version-code 33 --version-name 1.15.0 "$T/wt" "$T/x.apk"
# THE TEST-WORLD BUILD: --test-world <file with the address> first; the address is in no line of any of them.
WORLD_APK="$T/x-TESTWORLD.apk"
printf '%s\n' "$WORLD" > "$T/world.txt"
expect "a test-world command line goes on to the build's tools" 1 "set ANDROID_BUILD_TOOLS in env.sh" \
  -- --test-world "$T/world.txt" "$T/wt" "$WORLD_APK"
expect "--test-world without a file is refused" 2 "--test-world needs the file" -- --test-world
expect "  and with the worktree in its place" 2 "--test-world needs the file" -- --test-world "$T/wt" "$WORLD_APK"
expect "  and with a file that is not there" 2 "there is no such file" -- --test-world "$T/gone.txt" "$T/wt" "$WORLD_APK"
expect "the address itself on the command line is refused" 2 "never goes on the command line" -- --test-world "$WORLD" "$T/wt" "$WORLD_APK"
printf 'http://%s/%s\n' "$HOST" "$GATE" > "$T/bad.txt"
expect "a file whose address breaks the rule is refused" 2 "does not start with https://" -- --test-world "$T/bad.txt" "$T/wt" "$WORLD_APK"
printf 'https://%s/%s\n' "$(sed -n 's/^ *"\(wa-api[a-z.-]*\)".*/\1/p' "$WORLD_RULE")" "$GATE" > "$T/live.txt"
expect "  and a live server's" 2 "a live server's" -- --test-world "$T/live.txt" "$T/wt" "$WORLD_APK"
git init -q "$T/repo" && cp "$T/world.txt" "$T/repo/world.txt"
expect "a file with the address in a repository is refused" 2 "in a git work tree" -- --test-world "$T/repo/world.txt" "$T/wt" "$WORLD_APK"
echo world.txt > "$T/repo/.gitignore"
expect "  unless git ignores it" 1 "set ANDROID_BUILD_TOOLS in env.sh" -- --test-world "$T/repo/world.txt" "$T/wt" "$WORLD_APK"
expect "--test-world with --release after it is refused" 2 "--test-world is never a release" \
  -- --test-world "$T/world.txt" --release --version-code 33 --version-name 1.15.0 "$T/wt" "$WORLD_APK"
expect "--release with --test-world after it is refused" 2 "options first; never" \
  -- --release --version-code 33 --version-name 1.15.0 --test-world "$T/world.txt" "$T/wt" "$WORLD_APK"
expect "--test-world with --live-test after it is refused" 2 "never the live-test build" \
  -- --test-world "$T/world.txt" --live-test --accounts "$A1" "$T/wt" "$WORLD_APK"
expect "--live-test with --test-world after it is refused" 2 "options first; never" \
  -- --live-test --accounts "$A1" --test-world "$T/world.txt" "$T/wt" "$LIVE_APK"
expect "a second --test-world is refused" 2 "options first; never" \
  -- --test-world "$T/world.txt" --test-world "$T/world.txt" "$T/wt" "$WORLD_APK"
expect "a test-world APK's file name must end in -TESTWORLD.apk" 2 "ends in -TESTWORLD.apk" -- --test-world "$T/world.txt" "$T/wt" "$T/x.apk"
expect "  and holds no other build's mark" 2 "only a live-test build" -- --test-world "$T/world.txt" "$T/wt" "$T/x-LIVETEST-TESTWORLD.apk"
expect "no other build's name holds TESTWORLD" 2 "only a test-world build" -- "$T/wt" "$WORLD_APK"
expect "  nor the live-test build's" 2 "only a test-world build" -- --live-test --accounts "$A1" "$T/wt" "$T/x-TESTWORLD-LIVETEST.apk"
for var in UW_TEST_WORLD_FILE WA_TEST_WORLD_FILE; do
  expect "a test world in the environment is refused ($var)" 2 "UW_TEST_WORLD_FILE or WA_TEST_WORLD_FILE is set" \
    "$var=$T/world.txt" -- --test-world "$T/world.txt" "$T/wt" "$WORLD_APK"
  expect "  for a test build too" 2 "UW_TEST_WORLD_FILE or WA_TEST_WORLD_FILE is set" "$var=$T/world.txt" -- "$T/wt" "$T/x.apk"
done
printf 'export UW_TEST_WORLD_FILE=%s\n' "$T/world.txt" > "$T/env-world.sh"
expect "  and in env.sh" 2 "UW_TEST_WORLD_FILE or WA_TEST_WORLD_FILE is set" \
  UW_ENV="$T/env-world.sh" -- --test-world "$T/world.txt" "$T/wt" "$WORLD_APK"
expect "a test-world build is never a fast build" 2 "WA_FAST" WA_FAST=1 -- --test-world "$T/world.txt" "$T/wt" "$WORLD_APK"
expect "  nor one without frame pacing" 2 "WA_NO_PACING: this build always paces its frames" \
  WA_NO_PACING=1 -- --test-world "$T/world.txt" "$T/wt" "$WORLD_APK"
# .. ITS KIND WITH MONEY: --test-money right after that file.
MONEY_APK="$T/x-MONEY-TESTWORLD.apk"
expect "--test-money after the file goes on to the build's tools" 1 "set ANDROID_BUILD_TOOLS in env.sh" \
  -- --test-world "$T/world.txt" --test-money "$T/wt" "$MONEY_APK"
expect "--test-money alone is refused" 2 "only a test-world build has a kind with money" -- --test-money "$T/wt" "$MONEY_APK"
expect "  and before --test-world" 2 "only a test-world build has a kind with money" -- --test-money --test-world "$T/world.txt" "$T/wt" "$MONEY_APK"
expect "  and with a release" 2 "only a test-world build has a kind with money" -- --release --version-code 33 --version-name 1.15.0 --test-money "$T/wt" "$MONEY_APK"
expect "  and with a live-test build" 2 "only a test-world build has a kind with money" -- --live-test --accounts "$A1" --test-money "$T/wt" "$T/x-LIVETEST.apk"
expect "  and a release after it" 2 "--test-world is never a release" \
  -- --test-world "$T/world.txt" --test-money --release --version-code 33 --version-name 1.15.0 "$T/wt" "$MONEY_APK"
expect "its APK's file name must end in -MONEY-TESTWORLD.apk" 2 "ends in -MONEY-TESTWORLD.apk" \
  -- --test-world "$T/world.txt" --test-money "$T/wt" "$WORLD_APK"
expect "  which the kind without money never does" 2 "only a test-world build with money" -- --test-world "$T/world.txt" "$T/wt" "$MONEY_APK"
expect "  nor any other build" 2 "only a test-world build with money" -- "$T/wt" "$T/x-MONEY.apk"
for value in 1 ""; do
  expect "the switch in the environment is refused ('$value')" 2 "WA_TEST_WORLD_WITH_MONEY is set" \
    WA_TEST_WORLD_WITH_MONEY="$value" -- --test-world "$T/world.txt" --test-money "$T/wt" "$MONEY_APK"
  expect "  for a test build too" 2 "WA_TEST_WORLD_WITH_MONEY is set" WA_TEST_WORLD_WITH_MONEY="$value" -- "$T/wt" "$T/x.apk"
done
expect "a test build's command line goes on to the build's tools as before" 1 "set ANDROID_BUILD_TOOLS in env.sh" \
  -- "$T/wt" "$T/x.apk"
expect "the release's options still come first" 2 "is only for the release" -- --version-code 33 "$T/wt" "$T/x.apk"

if [ "$FAILS" = 0 ]; then
  echo "test_build_apk_args: OK"
  exit 0
fi
echo "test_build_apk_args: $FAILS test(s) FAILED"
exit 1
