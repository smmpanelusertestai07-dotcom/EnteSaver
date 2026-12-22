#!/usr/bin/env bash
# Tests Tools/build_apk.sh's command line without Unity, an APK, the Android tools or any key (the sp-release lane):
# THE LIVE-TEST BUILD's option (--live-test --accounts <ids>: the accounts' form, never with --release, the accounts
# from the command line only, the -LIVETEST.apk file name) and its version-name marker, with the release's options
# beside them. Each refusal must come before the build's tools are looked for (exit 2); a command line that is
# accepted goes on to them and stops there (the stand-in env.sh names no Android tools: "set ANDROID_BUILD_TOOLS"),
# so nothing is built. Takes a second. The whole script with a debug APK: Tools/test_build_apk.sh.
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
    -u ANDROID_BUILD_TOOLS -u ANDROID_JDK \
    UW_ENV="$T/env.sh" ${envs[@]+"${envs[@]}"} bash "$here/build_apk.sh" "$@" > "$T/out.txt" 2>&1
}
expect() {  # <name> <exit code> <text> <env...> -- <arguments...>
  local name="$1" want="$2" text="$3" rc
  shift 3
  run "$@"
  rc=$?
  if [ "$rc" = "$want" ] && grep -qF -- "$text" "$T/out.txt"; then
    ok "$name"
  else
    bad "$name (exit $rc, want $want and '$text')"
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
expect "a test build's command line goes on to the build's tools as before" 1 "set ANDROID_BUILD_TOOLS in env.sh" \
  -- "$T/wt" "$T/x.apk"
expect "the release's options still come first" 2 "is only for the release" -- --version-code 33 "$T/wt" "$T/x.apk"

if [ "$FAILS" = 0 ]; then
  echo "test_build_apk_args: OK"
  exit 0
fi
echo "test_build_apk_args: $FAILS test(s) FAILED"
exit 1
