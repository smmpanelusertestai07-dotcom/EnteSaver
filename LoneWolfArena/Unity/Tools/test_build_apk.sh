#!/usr/bin/env bash
# Tests Tools/build_apk.sh without Unity and without the game's key: its release signing, the signature,
# APK and contents checks, and the package guards, on a debug APK that `uwrun apk` made, with a throwaway
# key made here (the key folder in env.sh is never read). A stand-in for uwrun hands the script that APK,
# so the whole script runs too. Takes a few seconds.
#
#   UW_ENV=<env.sh> Tools/test_build_apk.sh [debug.apk]     (default: slot 1's last `uwrun apk` build)
#
# Exit code: 0 all passed, 1 a test failed, 3 setup problem (env.sh, the APK or a tool missing).
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
[ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ] || { echo "test_build_apk: set UW_ENV to this machine's env.sh"; exit 3; }
# shellcheck disable=SC1090
. "$UW_ENV"
APK="${1:-${UW_SLOT_DIR:-}/1/Builds/WolfArena.apk}"
[ -f "$APK" ] || { echo "test_build_apk: no debug APK at '$APK': give one made by uwrun apk"; exit 3; }
# shellcheck source=build_apk.sh
. "$here/build_apk.sh"
set +e
setup_tools || exit 3
LICENCES="$here/../Assets/WolfArena/Licences.txt"

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
FAILS=0
expect() {  # <0|fail> <name> <command...>: runs the command, wants exit 0 or a failure
  local want="$1" name="$2" rc
  shift 2
  "$@" > "$WORK/out.txt" 2>&1
  rc=$?
  cat "$WORK/out.txt" >> "$WORK/all.txt"
  if { [ "$want" = 0 ] && [ "$rc" = 0 ]; } || { [ "$want" = fail ] && [ "$rc" != 0 ]; }; then
    echo "ok: $name"
  else
    echo "FAILED: $name (exit $rc)"
    grep -v '^Picked up' "$WORK/out.txt" | tail -5 | sed 's/^/    /'
    FAILS=$((FAILS + 1))
  fi
}
said() {  # <name> <text>: the last command's output holds the text
  if grep -qF -- "$2" "$WORK/out.txt"; then echo "ok: $1"; else echo "FAILED: $1 (no '$2')"; FAILS=$((FAILS + 1)); fi
}

# A throwaway key as the Godot build makes the real one: one password (no newline) for store and key.
mkdir -m 700 "$WORK/keys"
head -c 24 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' > "$WORK/keys/release.pass"
"$KEYTOOL" -genkeypair -noprompt -keystore "$WORK/keys/release.keystore" -alias lonewolf -keyalg RSA \
  -keysize 2048 -validity 2 -storepass:file "$WORK/keys/release.pass" -keypass:file "$WORK/keys/release.pass" \
  -dname "CN=Throwaway Test Key" > /dev/null 2>&1 || { echo "test_build_apk: keytool could not make a key"; exit 3; }
KS="$WORK/keys/release.keystore"
PASS="$WORK/keys/release.pass"
printf 'not-the-password' > "$WORK/wrong.pass"
FP="$(key_fingerprint "$KS" "$PASS" lonewolf)"
[[ "$FP" =~ ^[0-9a-f]{64}$ ]] && echo "ok: the key's fingerprint is read with the password from its file" \
  || { echo "FAILED: key_fingerprint"; FAILS=$((FAILS + 1)); }
expect fail "a wrong password reads no fingerprint" key_fingerprint "$KS" "$WORK/wrong.pass" lonewolf

# The package guards.
expect fail "--release refuses the test package" package_allowed 1 com.lonewolf.arena.unity
expect fail "the real game's package needs --release" package_allowed 0 com.lonewolf.arena
expect 0 "a test build of the test package" package_allowed 0 com.lonewolf.arena.unity
expect 0 "a release build of the real package" package_allowed 1 com.lonewolf.arena

# The checks on the debug APK.
expect 0 "the debug APK carries Unity's debug key" check_signature "$APK" ""
expect fail "the debug APK is not the release key" check_signature "$APK" "$FP"
expect 0 "the debug APK passes the APK checks" check_apk "$APK" com.lonewolf.arena.unity
expect fail "the APK check wants the expected package" check_apk "$APK" com.lonewolf.arena
expect 0 "every part of the APK is named in Licences.txt" check_contents "$APK" "$LICENCES" "$WORK"
grep -v "In the APK: kotlin\.\* kotlinx\.coroutines\.\*" "$LICENCES" > "$WORK/no_kotlin.txt"
expect fail "a Java library missing from Licences.txt fails the build" check_contents "$APK" "$WORK/no_kotlin.txt" "$WORK"
said "  ... and the failure names it" "kotlinx.coroutines"
sed 's/ libgame\.so / /' "$LICENCES" > "$WORK/no_libgame.txt"
expect fail "a native library missing from Licences.txt fails the build" check_contents "$APK" "$WORK/no_libgame.txt" "$WORK"
said "  ... and the failure names it" "libgame.so"
printf '%s\n' "  In the APK: com.lonewolf.* stray" > "$WORK/bad_token.txt"
expect fail "a malformed 'In the APK:' token fails" check_contents "$APK" "$WORK/bad_token.txt" "$WORK"

# Release signing with the throwaway key.
expect 0 "apksigner re-signs with the key, the password from its file" \
  sign_release "$APK" "$WORK/signed.apk" "$KS" "$PASS" lonewolf
expect 0 "the re-signed APK's only signer is the key" check_signature "$WORK/signed.apk" "$FP"
expect fail "the re-signed APK no longer carries the debug key" check_signature "$WORK/signed.apk" ""
expect 0 "the re-signed APK stays aligned and passes the APK checks" check_apk "$WORK/signed.apk" com.lonewolf.arena.unity
expect fail "a wrong password signs nothing (and never waits for a prompt)" \
  timeout 120 bash -c '. "$1"; set +e; setup_tools && sign_release "$2" "$3" "$4" "$5" lonewolf' _ \
  "$here/build_apk.sh" "$APK" "$WORK/bad.apk" "$KS" "$WORK/wrong.pass"
[ ! -e "$WORK/bad.apk" ] && echo "ok:   ... and leaves no APK" || { echo "FAILED: a failed signing left an APK"; FAILS=$((FAILS + 1)); }

# The whole script, with a stand-in for uwrun that hands it the debug APK.
cat > "$WORK/uwrun" << 'EOF'
#!/usr/bin/env bash
echo "$*" >> "$STUB_LOG"
[ "$1" = apk ] && cp "$STUB_APK" "$3"
EOF
chmod +x "$WORK/uwrun"
{
  printf 'ANDROID_BUILD_TOOLS=%q\nANDROID_JDK=%q\n' "$ANDROID_BUILD_TOOLS" "$ANDROID_JDK"
  printf 'UW_LAUNCHER=%q\nLW_KEY_DIR=%q\n' "$WORK/uwrun" "$WORK/keys"
} > "$WORK/env.sh"
export STUB_APK="$APK" STUB_LOG="$WORK/uwrun.log"
mkdir -p "$WORK/out"
echo "old" > "$WORK/out/game.apk"
expect 0 "build_apk.sh (debug) builds, checks and delivers" env UW_ENV="$WORK/env.sh" bash "$here/build_apk.sh" "$here/.." "$WORK/out/game.apk"
cmp -s "$APK" "$WORK/out/game.apk" && echo "ok:   ... the APK at <out.apk>" || { echo "FAILED: no APK delivered"; FAILS=$((FAILS + 1)); }
[ -z "$(ls -A "$WORK/out" | grep -v '^game\.apk$')" ] && echo "ok:   ... and no build folder left" \
  || { echo "FAILED: build folder left in $WORK/out"; FAILS=$((FAILS + 1)); }
: > "$STUB_LOG"
expect fail "build_apk.sh --release refuses the test package" env UW_ENV="$WORK/env.sh" bash "$here/build_apk.sh" --release "$here/.." "$WORK/out/rel.apk"
said "  ... saying why" "only for com.lonewolf.arena"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
# A project that claims the real package but builds the test one: the APK is checked before signing.
mkdir -p "$WORK/proj/ProjectSettings" "$WORK/proj/Assets/WolfArena"
touch "$WORK/proj/ProjectSettings/ProjectVersion.txt"
cp "$LICENCES" "$WORK/proj/Assets/WolfArena/Licences.txt"
printf 'PlayerSettings:\n  applicationIdentifier:\n    Android: com.lonewolf.arena\n  buildNumber:\n' \
  > "$WORK/proj/ProjectSettings/ProjectSettings.asset"
expect fail "build_apk.sh --release signs only an APK of com.lonewolf.arena" env UW_ENV="$WORK/env.sh" bash "$here/build_apk.sh" --release "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying why" "not signed"
[ ! -e "$WORK/out/rel.apk" ] && echo "ok:   ... and delivers nothing" || { echo "FAILED: an APK was delivered"; FAILS=$((FAILS + 1)); }
expect fail "build_apk.sh refuses a debug build of the real package" env UW_ENV="$WORK/env.sh" bash "$here/build_apk.sh" "$WORK/proj" "$WORK/out/dbg.apk"

if grep -qF -- "$(cat "$PASS")" "$WORK/all.txt"; then
  echo "FAILED: the key's password appeared in the output"
  FAILS=$((FAILS + 1))
else
  echo "ok: the password never appears in any output"
fi
if [ "$FAILS" = 0 ]; then
  echo "test_build_apk: OK"
  exit 0
fi
echo "test_build_apk: FAILED ($FAILS)"
exit 1
