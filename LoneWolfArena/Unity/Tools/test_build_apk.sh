#!/usr/bin/env bash
# Tests Tools/build_apk.sh without Unity and without the game's key: its release signing, the signature,
# APK and contents checks, the package guards and the release's version (--version-code and --version-name
# against the project's BuildInfo.cs), on a debug APK that `uwrun apk` made, with a throwaway
# key made here (the key folder in env.sh is never read). A stand-in for uwrun hands the script that APK,
# so the whole script runs too: it also looks, while the build runs, for any copy of the release keys where
# build_apk.sh works or delivers (the keys must reach uwrun on a pipe alone), and <out.apk> in a git work
# tree is refused unless git ignores it. Takes a few seconds.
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

# (everything the test makes goes into a fresh temporary folder: with none (a full disk, a TMPDIR that is not
# there) its paths would be the machine's own)
WORK="$(mktemp -d)" || { echo "test_build_apk: no temporary folder (mktemp failed)"; exit 3; }
[ -n "$WORK" ] && [ -d "$WORK" ] || { echo "test_build_apk: no temporary folder (mktemp failed)"; exit 3; }
trap 'rm -rf -- "${WORK:?}"' EXIT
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

# The package guards: a project always holds the test app's package, for a test build and for the release alike
# (the release's package is the release mode's, for its one build: BuildTools, ReleaseMode).
expect 0 "a test build of the test app's project" package_allowed 0 com.lonewolf.arena.unity
expect 0 "the release of the test app's project (ReleaseMode makes that build $RELEASE_PACKAGE)" package_allowed 1 com.lonewolf.arena.unity
expect fail "a project that holds the real game's package is refused for the release" package_allowed 1 "$RELEASE_PACKAGE"
said "  ... saying why" "the real game's package: a project never does"
expect fail "  ... and for a test build (a debug-key build of it would block the real game's install)" package_allowed 0 "$RELEASE_PACKAGE"
expect fail "a project of any other package is refused" package_allowed 0 com.lonewolf.arena.unity.goldens

# The release's version: the project's BuildInfo.cs (the versions the game went out with, and the rules of
# ReleaseCodeProblem and ReleaseNameProblem, which ReleaseMode applies again in the Editor). The numbers here follow its
# tables: LAST is the last release that went out, NEXT the next one, and a second BuildInfo.cs has NEXT in its table too,
# as LoneWolfArena/tools/qa/release_codes.py writes it there when it goes out; a third has the Godot game's releases alone.
BI="$here/../$BUILD_INFO"
VERSIONS="$(python3 -B - "$QA" "$BI" "$WORK/BuildInfo.cs" "$WORK/GodotInfo.cs" << 'PY'
import sys
sys.path.insert(0, sys.argv[1])
import release_codes as lists
text = open(sys.argv[2], encoding="utf-8").read()
code, name = max((int(code), name) for name, code in lists.SHIPPED_RE.findall(text))
major, minor = name.split(".")[:2]
after = "%s.%d.0" % (major, int(minor) + 1)
open(sys.argv[3], "w", encoding="utf-8").write(lists.with_release(text, code + 1, after))
godot = lists.table_re("UnityReleases").sub(lambda m: m[1] + "{ };", text)
open(sys.argv[4], "w", encoding="utf-8").write(godot)
print(code, name, code + 1, after, max((int(code), name) for name, code in lists.SHIPPED_RE.findall(godot))[1])
PY
)" || { echo "test_build_apk: cannot read the releases in $BUILD_INFO"; exit 3; }
read -r LAST LAST_NAME NEXT NEXT_NAME GODOT_NAME <<< "$VERSIONS"
expect 0 "a release above the last one that went out ($LAST_NAME, versionCode $LAST)" release_version_problem "$NEXT" "$NEXT_NAME" "$BI"
expect 0 "  ... the Godot game's last name with a higher code" release_version_problem "$((LAST + 2))" "$GODOT_NAME" "$WORK/GodotInfo.cs"
expect 0 "  ... up to versionCode 1000" release_version_problem 1000 99.0 "$BI"
expect fail "a release code at the last release's is refused" release_version_problem "$LAST" "$NEXT_NAME" "$BI"
said "  ... saying why" "at or below $LAST ($LAST_NAME"
expect fail "  ... and one below it" release_version_problem 1 "$NEXT_NAME" "$BI"
expect fail "a release code among the test builds' (1000 + n) is refused" release_version_problem 1001 "$NEXT_NAME" "$BI"
said "  ... saying why" "the test builds' (1000 + n)"
expect fail "a release code that is not plain digits is refused (a leading zero)" release_version_problem "0$NEXT" "$NEXT_NAME" "$BI"
expect fail "  ... (a letter)" release_version_problem "${NEXT}x" "$NEXT_NAME" "$BI"
expect fail "  ... (more than 7 digits)" release_version_problem 12345678 "$NEXT_NAME" "$BI"
expect fail "a release name below the last release's is refused" release_version_problem "$NEXT" 1.14.0 "$BI"
said "  ... saying why" "lower than $LAST_NAME"
expect fail "  ... and a shorter one below it" release_version_problem "$NEXT" 1.14 "$BI"
expect fail "a release name with a suffix is refused" release_version_problem "$NEXT" "$NEXT_NAME-unity.1" "$BI"
expect fail "  ... and one of a single number" release_version_problem "$NEXT" 99 "$BI"
expect fail "  ... and one with a leading zero" release_version_problem "$NEXT" 99.015.0 "$BI"
expect fail "a release that went out raises the floor of the code" release_version_problem "$NEXT" "$NEXT_NAME" "$WORK/BuildInfo.cs"
said "  ... saying why" "at or below $NEXT ($NEXT_NAME"
expect fail "  ... and of the name" release_version_problem "$((NEXT + 1))" "$LAST_NAME" "$WORK/BuildInfo.cs"
expect 0 "  ... and the next release goes above it" release_version_problem "$((NEXT + 1))" "$NEXT_NAME.1" "$WORK/BuildInfo.cs"
expect fail "  ... not with its name again (the lists would not take it, after the build)" \
  release_version_problem "$((NEXT + 1))" "$NEXT_NAME" "$WORK/BuildInfo.cs"
said "  ... saying why" "is the name of the release with the code $NEXT: a new release has a new name"
expect fail "  ... however it is written" release_version_problem "$((NEXT + 1))" "${NEXT_NAME%.0}" "$WORK/BuildInfo.cs"
expect fail "no BuildInfo.cs: nothing is decided" release_version_problem "$NEXT" "$NEXT_NAME" "$WORK/none/BuildInfo.cs"
expect 0 "a release that was built says what comes before it leaves the machine" release_next_steps "$NEXT" "$NEXT_NAME"
said "  ... the command that writes it into the lists" "python3 LoneWolfArena/tools/qa/release_codes.py add $NEXT $NEXT_NAME "
said "  ... and the crash server" "deploy the crash server"

# The version the APK carries (the release: the one ReleaseMode stamped from --version-code and --version-name).
DEBUG_VERSION="$("$BT/aapt" dump badging "$APK" | sed -n "s/^package: name='[^']*' versionCode='\([0-9]*\)' versionName='\([^']*\)' .*/\1 \2/p")"
expect 0 "the version check reads the APK's versionCode and version name" check_version "$APK" "${DEBUG_VERSION%% *}" "${DEBUG_VERSION#* }"
expect fail "  ... and refuses another code" check_version "$APK" 99999 "${DEBUG_VERSION#* }"
said "  ... saying so" "the APK's version is not code 99999"
expect fail "  ... or another name" check_version "$APK" "${DEBUG_VERSION%% *}" 9.9.9

# The checks on the debug APK.
expect 0 "the debug APK carries Unity's debug key" check_signature "$APK" ""
expect fail "the debug APK is not the release key" check_signature "$APK" "$FP"
expect 0 "the debug APK passes the APK checks" check_apk "$APK" com.lonewolf.arena.unity
RULES="$(sed -n 's/^android:dataExtractionRules -> //p' "$WORK/out.txt")"
said "  ... its manifest's files read too (the backup and transfer rules)" "android:dataExtractionRules -> res/"
said "  ... and its 64-bit libraries' own headers" "16 KB pages: ok"
expect fail "the APK check wants the expected package" check_apk "$APK" "$RELEASE_PACKAGE"
# No phone is left out for a piece of hardware it lacks (aapt's badging: declared, or implied by a permission).
"$BT/aapt" dump badging "$APK" > "$WORK/badging.txt"
expect 0 "the APK requires no hardware" hardware_problem "$WORK/badging.txt"
sed "s/^  uses-feature-not-required: name='android.hardware.wifi'/  uses-feature: name='android.hardware.wifi'/" "$WORK/badging.txt" > "$WORK/badging_wifi.txt"
expect fail "  ... one that requires Wi-Fi is refused" hardware_problem "$WORK/badging_wifi.txt"
said "  ... saying which" "android.hardware.wifi"
# The same APK with one file changed: the transfer rules' file holds the older format's text, or a 64-bit library's
# loaded parts are aligned for 4 KB pages alone (the zip's own alignment is right in both: zipalign cannot see it).
changed_apk() {  # <out.apk> <entry> <python statements that change the bytearray b>
  local dir="$WORK/changed"
  rm -rf -- "$dir" && mkdir -p "$dir/$(dirname "$2")" && cp "$APK" "$dir/in.apk" || return 1
  python3 -I - "$APK" "$2" "$dir/$2" "$3" << 'PY' || return 1
import struct, sys, zipfile
z = zipfile.ZipFile(sys.argv[1])
b = bytearray(z.read(sys.argv[2]))
exec(sys.argv[4])
open(sys.argv[3], "wb").write(b)
PY
  (cd "$dir" && "$BT/aapt" remove in.apk "$2" && "$BT/aapt" add -0 so in.apk "$2") > /dev/null \
    && "$BT/zipalign" -f -P 16 4 "$dir/in.apk" "$1" && rm -rf -- "$dir"
}
BACKUP="$(sed -n 's/^android:fullBackupContent -> //p' "$WORK/all.txt" | head -1)"
expect 0 "(an APK with other transfer rules is made)" changed_apk "$WORK/rules.apk" "$RULES" "b[:] = z.read('$BACKUP')"
expect fail "an APK whose rules let files out in a transfer to another phone is refused" check_apk "$WORK/rules.apk" com.lonewolf.arena.unity
said "  ... saying which file" "$RULES is <full-backup-content>"
rm -f "$WORK/rules.apk"
expect 0 "(an APK with a library for 4 KB pages alone is made)" changed_apk "$WORK/libs.apk" lib/arm64-v8a/libgame.so \
  "o, = struct.unpack_from('<Q', b, 32); [struct.pack_into('<Q', b, o + 56 * i + 48, 0x1000) for i in range(struct.unpack_from('<H', b, 56)[0]) if struct.unpack_from('<I', b, o + 56 * i)[0] == 1]"
expect fail "an APK with a library that 16 KB pages cannot load is refused" check_apk "$WORK/libs.apk" com.lonewolf.arena.unity
said "  ... saying which" "libgame.so"
rm -f "$WORK/libs.apk"
# What the app's Java side writes into the phone's log (dexdump -d): the first line with the commit and the APK's build
# number, in every kind of APK; and in a hardened one nothing of what a player types (the text input library's own lines).
expect 0 "the APK's first log line names the code it was built from and its build number" check_java_log "$APK" "$WORK" 0 0
said "  ... as the APK is stamped" ", build ${DEBUG_VERSION%% *} (${DEBUG_VERSION#* })"
# (made-up APKs from here on: dexdump's and aapt's text as the real tools print it)
mkdir -p "$WORK/stub"
printf '#!/bin/sh\ncat "%s"\n' "$WORK/dex.txt" > "$WORK/stub/dexdump"
printf '#!/bin/sh\necho "package: name='"'com.lonewolf.arena.unity' versionCode='1002' versionName='1.14.1-unity.2'"' platformBuildVersionName=16"\n' > "$WORK/stub/aapt"
chmod +x "$WORK/stub/dexdump" "$WORK/stub/aapt"
python3 -c 'import sys, zipfile
with zipfile.ZipFile(sys.argv[1], "w") as z:
    z.writestr("classes.dex", "dex")' "$WORK/java.apk"
java_log() {  # <hardened> <release> <what the first line says, or none> <Log's method> [the class that calls it]
  {
    printf "Class #0            -\n  Class descriptor  : 'Lcom/google/androidgamesdk/gametextinput/%s;'\n" "${LIBRARY:-InputConnection}"
    printf "Class #1            -\n  Class descriptor  : 'L%s;'\n" "${5:-com/google/androidgamesdk/gametextinput/InputConnection}"
    printf '0f0cea: 7120 a008 0300                         |0045: invoke-static {v3, v0}, Landroid/util/Log;.%s:(Ljava/lang/String;Ljava/lang/String;)I // method@08a0\n' "$4"
    [ "$3" = none ] || printf "Class #2            -\n  Class descriptor  : 'Lcom/lonewolf/arena/build/StampedApplication;'\n0f0d10: 1a00 0100                              |0003: const-string v0, \"WolfArena: %s\" // string@0001\n" "$3"
  } > "$WORK/dex.txt"
  (BT="$WORK/stub" && check_java_log "$WORK/java.apk" "$WORK" "$1" "$2")
}
CLEAN="built from 1a2b3c4d, build 1002 (1.14.1-unity.2)"
DIRTY="built from 1a2b3c4d and changes that are in no commit, build 1002 (1.14.1-unity.2)"
NAMELESS="built from a commit nobody named, build 1002 (1.14.1-unity.2)"
expect 0 "a hardened APK whose text input library logs only warnings passes" java_log 1 1 "$CLEAN" w
said "  ... and says its first log line" "WolfArena: $CLEAN"
for level in v d i println; do
  expect fail "  ... one that still has Log.$level there is refused" java_log 1 0 "$CLEAN" "$level"
  said "  ... saying where" "InputConnection calls Log.$level 1 times"
done
expect 0 "  ... another class's Log.d is its own" java_log 1 0 "$CLEAN" d com/unity3d/player/UnityPlayer
LIBRARY=Other expect fail "  ... and one whose library is not found under its name is refused" java_log 1 0 "$CLEAN" w com/unity3d/player/UnityPlayer
said "  ... saying so" "is not in the APK under the name QuietTextInputSetup looks for"
expect 0 "a test APK keeps the library's lines" java_log 0 0 "$CLEAN" d
expect fail "an APK that does not say which code it was built from is refused" java_log 0 0 none w
expect fail "  ... and one that names another build number" java_log 0 0 "built from 1a2b3c4d, build 1001 (1.14.1-unity.2)" w
expect 0 "a test APK may be built from a changed tree and says so" java_log 0 0 "$DIRTY" w
said "  ... in its first log line" "$DIRTY"
expect fail "  ... a release may not" java_log 1 1 "$DIRTY" w
said "  ... saying why" "a release is built from a commit and nothing else"
expect 0 "a test APK whose commit nobody named passes" java_log 0 0 "$NAMELESS" w
expect fail "  ... a release does not" java_log 1 1 "$NAMELESS" w
said "  ... saying what to do" "Tools/install_uwrun.sh"
# [sp-release] The update keeps the Godot game's home-screen icons (LauncherAliasSetup): the one launcher entry is its
# alias, read from the manifest's tree as aapt prints it (changed here as a manifest without the step would be).
"$BT/aapt" dump xmltree "$APK" AndroidManifest.xml > "$WORK/tree.txt"
expect 0 "the APK's one launcher entry is the Godot game's alias" launcher_problem "$WORK/tree.txt"
said "  ... over Unity's activity" "launcher entry: com.godot.game.GodotAppLauncher -> com.unity3d.player.UnityPlayerGameActivity"
sed 's/"com\.godot\.game\.GodotAppLauncher"/"com.example.OtherLauncher"/g' "$WORK/tree.txt" > "$WORK/tree_name.txt"
expect fail "  ... a launcher of another name is refused" launcher_problem "$WORK/tree_name.txt"
said "  ... saying which" "activity-alias com.example.OtherLauncher"
sed 's/android:exported(0x01010010)=(type 0x12)0xffffffff/android:exported(0x01010010)=(type 0x12)0x0/' "$WORK/tree.txt" > "$WORK/tree_hidden.txt"
expect fail "  ... an alias that is not exported is refused" launcher_problem "$WORK/tree_hidden.txt"
grep -v '"android.intent.category.DEFAULT"' "$WORK/tree.txt" > "$WORK/tree_nodefault.txt"
expect fail "  ... and one without the Godot alias's category DEFAULT" launcher_problem "$WORK/tree_nodefault.txt"
sed 's/targetActivity(0x01010202)="[^"]*" (Raw: "[^"]*")/targetActivity(0x01010202)="com.example.Later" (Raw: "com.example.Later")/' \
  "$WORK/tree.txt" > "$WORK/tree_target.txt"
expect fail "  ... and one whose target is not an activity declared before it" launcher_problem "$WORK/tree_target.txt"
expect 0 "every part of the APK is named in Licences.txt" check_contents "$APK" "$LICENCES" "$WORK"
grep -v "In the APK: kotlin\.\* kotlinx\.coroutines\.\*" "$LICENCES" > "$WORK/no_kotlin.txt"
expect fail "a Java library missing from Licences.txt fails the build" check_contents "$APK" "$WORK/no_kotlin.txt" "$WORK"
said "  ... and the failure names it" "kotlinx.coroutines"
sed 's/ libgame\.so / /' "$LICENCES" > "$WORK/no_libgame.txt"
expect fail "a native library missing from Licences.txt fails the build" check_contents "$APK" "$WORK/no_libgame.txt" "$WORK"
said "  ... and the failure names it" "libgame.so"
printf '%s\n' "  In the APK: com.lonewolf.* stray" > "$WORK/bad_token.txt"
expect fail "a malformed 'In the APK:' token fails" check_contents "$APK" "$WORK/bad_token.txt" "$WORK"

# THE TEST-WORLD BUILD's marks (its version name, its name on the phone, its address in the APK): the debug APK has none.
WORLD="https://world.invalid/$(head -c 12 /dev/urandom | od -An -tx1 | tr -d ' \n')"   # (made up: no such host, RFC 2606)
expect 0 "the debug APK has nothing of a test-world build" check_test_world "$APK" 0
expect fail "  ... and is none" bash -c '. "$1"; set +e; setup_tools && printf "%s" "$3" | check_test_world "$2" 1' _ "$here/build_apk.sh" "$APK" "$WORLD"
said "  ... saying why" "does not end in -TESTWORLD"
expect fail "  ... and carries no address" bash -c '. "$1"; printf "%s" "$3" | check_world_text "$2" 1' _ "$here/build_apk.sh" "$APK" "$WORLD"
said "  ... saying so" "(texts with an address: 0, with the asked one: 0; other files that hold it: 0)"
grep -qF -- "${WORLD##*/}" "$WORK/out.txt" && { echo "FAILED:   ... and shows it"; FAILS=$((FAILS + 1)); } || echo "ok:   ... without showing it"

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

# THE RELEASE FENCE: the release keys (the Godot build's build_keys.gd) from the key folder: the save secret as the
# Godot build reads it, the signers, the keys file uwrun takes (it compiles with its declaring half and gives the
# values), and that the APK holds them. Stand-in values only.
hex() { head -c "$1" /dev/urandom | od -An -tx1 | tr -d ' \n'; }
SECRET="$(hex 24)"
printf '%s\n' "$SECRET" > "$WORK/keys/save_secret"   # (as the Godot build makes it: 48 hex digits, a newline)
chmod 600 "$WORK/keys/save_secret"
RECORDED="$WORK/tools/save_secret.sha256"   # (beside the stand-in project below: the secret of the releases)
mkdir -p "$WORK/tools"
printf '%s' "$SECRET" | sha256sum | cut -c1-64 > "$RECORDED"
equal() {  # <name> <want> <got>
  if [ "$2" = "$3" ]; then echo "ok: $1"; else echo "FAILED: $1"; FAILS=$((FAILS + 1)); fi
}
equal "the save secret is read as the Godot build reads it" "$SECRET" "$(read_save_secret "$WORK/keys/save_secret" "$RECORDED" 2> /dev/null)"
printf ' %s \n%s\n\n' "${SECRET:0:20}" "${SECRET:20}" > "$WORK/spaced_secret"
equal "  ... its spaces and newlines removed, as tools/build_apk.sh does" "$SECRET" "$(read_save_secret "$WORK/spaced_secret" "$RECORDED" 2> /dev/null)"
printf '%s\n' "${SECRET:0:31}" > "$WORK/short_secret"
expect fail "a save secret shorter than 32 characters stops the build" read_save_secret "$WORK/short_secret" "$RECORDED"
said "  ... saying why" "shorter than 32 characters"
grep -qF -- "${SECRET:0:31}" "$WORK/out.txt" && { echo "FAILED:   ... and shows it"; FAILS=$((FAILS + 1)); } || echo "ok:   ... without showing it"
printf '%s\n' "$(tr 'a-f' 'A-F' <<< "$SECRET")" > "$WORK/upper_secret"
expect fail "a save secret that is not lower-case hex stops the build" read_save_secret "$WORK/upper_secret" "$RECORDED"
said "  ... saying why" "not 32 to 1024 hex digits"
expect fail "no save secret stops the build" read_save_secret "$WORK/keys/none" "$RECORDED"
said "  ... saying why" "never make a new one"

EXTRA="$(hex 32)"
EXTRA_COLONS="$(tr 'a-f' 'A-F' <<< "$EXTRA" | sed 's/../&:/g; s/:$//')"
equal "the signers: the release certificate's, then LW_EXTRA_SIGNERS' (colons and capitals as the Godot build takes them)" \
  "$FP $EXTRA" "$(LW_EXTRA_SIGNERS="$EXTRA_COLONS" release_signers "$FP" | tr '\n' ' ' | sed 's/ $//')"
LW_EXTRA_SIGNERS="abc" expect fail "an extra signer that is not a SHA-256 stops the build" release_signers "$FP"

release_keys_text "$SECRET" "$FP" "$EXTRA" > "$WORK/keys.cs"
printf '%s\n' \
  "// WolfArena.App.BuildKeys, its release half: GENERATED by Tools/build_apk.sh --release for one build of" \
  "// $RELEASE_PACKAGE and written by uwrun into its build slot only, after the mirror; wiped there with every" \
  "// build file made from it after the build (PLAN 2.11). Never in a worktree, never in git." \
  "// Godot: res://build_keys.gd (LoneWolfArena/tools/build_apk.sh)." \
  "namespace WolfArena.App" "{" "    partial class BuildKeys" "    {" \
  "        static partial void Release(ref string saveSecret, ref string[] signers)" "        {" \
  "            saveSecret = \"$SECRET\";" "            signers = new string[] { \"$FP\", \"$EXTRA\" };" \
  "        }" "    }" "}" > "$WORK/keys.want"
cmp -s "$WORK/keys.cs" "$WORK/keys.want" && echo "ok: the keys file is exactly what Tools/AGENTS.txt (RELEASE BUILD) shows the data lane" \
  || { echo "FAILED: the keys file is not the form Tools/AGENTS.txt shows"; diff "$WORK/keys.want" "$WORK/keys.cs" | head -5; FAILS=$((FAILS + 1)); }
# The declaring half (what the data lane's Scripts/App/BuildKeys.cs declares; Tools/AGENTS.txt: RELEASE BUILD).
DECLARING='namespace WolfArena.App
{
    public static partial class BuildKeys
    {
        public static readonly string SAVE_SECRET;
        public static readonly string[] SIGNERS;
        static BuildKeys()
        {
            string secret = "dev";
            string[] signers = new string[0];
            Release(ref secret, ref signers);
            SAVE_SECRET = secret;
            SIGNERS = signers;
        }
        static partial void Release(ref string saveSecret, ref string[] signers);
    }
}'
if [ -x "${DOTNET:-}" ]; then
  # C# 9, warnings as errors, as Unity compiles the game: with the keys file the values, without it "dev".
  # (no build server: no compiler process outlives the test with the stand-in values)
  mkdir -p "$WORK/cs"
  printf '%s\n' '<Project Sdk="Microsoft.NET.Sdk">' '  <PropertyGroup>' '    <OutputType>Exe</OutputType>' \
    '    <TargetFramework>net8.0</TargetFramework>' '    <LangVersion>9.0</LangVersion>' '    <Nullable>disable</Nullable>' \
    '    <ImplicitUsings>disable</ImplicitUsings>' '    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>' \
    '  </PropertyGroup>' '</Project>' > "$WORK/cs/keys.csproj"
  printf '%s\n' "$DECLARING" > "$WORK/cs/BuildKeys.cs"
  printf '%s\n' 'static class Show { static void Main() { System.Console.WriteLine(WolfArena.App.BuildKeys.SAVE_SECRET'\
' + " " + string.Join(" ", WolfArena.App.BuildKeys.SIGNERS)); } }' > "$WORK/cs/Show.cs"
  cp -p "$WORK/keys.cs" "$WORK/cs/BuildKeys.Release.cs"
  equal "the keys file compiles with its declaring half (C# 9) and gives the save secret and the signers" \
    "$SECRET $FP $EXTRA" "$(cd "$WORK/cs" && "$DOTNET" run -m:1 --nologo --disable-build-servers 2> /dev/null | tail -1)"
  rm -f "$WORK/cs/BuildKeys.Release.cs"
  equal "  ... and without it the game has \"dev\" and no signers" "dev " "$(cd "$WORK/cs" && "$DOTNET" run -m:1 --nologo --disable-build-servers 2> /dev/null | tail -1)"
else
  echo "test_build_apk: (no dotnet in env.sh: the keys file's compile check is skipped)"
fi

# The keys in the APK: IL2CPP's metadata must hold every value (stdin), a missing one fails without showing any.
mkzip() {  # <out.zip> <metadata text>
  python3 -c 'import sys, zipfile
with zipfile.ZipFile(sys.argv[1], "w") as z:
    z.writestr("assets/bin/Data/Managed/Metadata/global-metadata.dat", sys.argv[2])' "$1" "$2"
}
mkzip "$WORK/keys_in.apk" "x${SECRET}x${FP}x${EXTRA}x"
mkzip "$WORK/keys_part.apk" "x${SECRET}x${FP}x"
expect 0 "an APK whose metadata holds the keys passes" bash -c '. "$1"; printf "%s\n" "$3" "$4" "$5" | check_release_keys "$2"' _ \
  "$here/build_apk.sh" "$WORK/keys_in.apk" "$SECRET" "$FP" "$EXTRA"
expect fail "an APK without one of them fails" bash -c '. "$1"; printf "%s\n" "$3" "$4" "$5" | check_release_keys "$2"' _ \
  "$here/build_apk.sh" "$WORK/keys_part.apk" "$SECRET" "$FP" "$EXTRA"
said "  ... saying so" "the release keys are not in the APK (1 of 3 values missing)"
expect fail "the debug APK holds no release keys" bash -c '. "$1"; printf "%s\n" "$3" "$4" | check_release_keys "$2"' _ \
  "$here/build_apk.sh" "$APK" "$SECRET" "$FP"
grep -qF -- "$SECRET" "$WORK/out.txt" && { echo "FAILED:   ... and shows the secret"; FAILS=$((FAILS + 1)); } || echo "ok:   ... without showing a value"
expect 0 "the debug APK is no debuggable build" check_not_debuggable "$APK"

# The whole script, with a stand-in for uwrun that hands it the debug APK. It records the keys it was given
# (whether they came on a pipe, and their SHA-256) and, while the build runs, every file in STUB_SCAN's folders
# (the out folder, the build folder's TMPDIR, the project, a git work tree) that holds the save secret or is
# named BuildKeys.Release.cs*: "leaks none" when there is none.
cat > "$WORK/uwrun" << 'EOF'
#!/usr/bin/env bash
if [ "$1" = status ]; then
  # (as uwrun: the test-world build's file is for `uwrun apk` alone; STUB_OLD: a uwrun from before that build)
  [ -n "${UW_TEST_WORLD_FILE+x}" ] && [ -z "${STUB_OLD:-}" ] && exit 2
  exit 0
fi
echo "$*" >> "$STUB_LOG"
echo "version ${WA_RELEASE_VERSION_CODE-unset} ${WA_RELEASE_VERSION_NAME-unset}" >> "$STUB_LOG"
[ -n "${UW_RELEASE_KEYS:-}" ] && echo "a keys file was named (UW_RELEASE_KEYS)" >> "$STUB_LOG"
f="${UW_TEST_WORLD_FILE-}"
echo "world ${f:-unset}${f:+ $(stat -c %a "$f") $(sha256sum < "$f" | cut -c1-64) $(env | grep -cF -- "$(cat "$f")")}" >> "$STUB_LOG"
if [ -n "${UW_RELEASE_KEYS_FD:-}" ]; then
  fd="$UW_RELEASE_KEYS_FD"
  kind=pipe
  [ -p "/dev/fd/$fd" ] || kind=not-a-pipe
  text="$(cat <&"$fd"; echo x)"
  text="${text%x}"
  echo "keys $kind $(printf '%s' "$text" | sha256sum | cut -c1-64)" >> "$STUB_LOG"
  secret="$(sed -n 's/.*saveSecret = "\([0-9a-f]*\)".*/\1/p' <<< "$text")"
  leaks="$(for d in $STUB_SCAN; do
    [ -d "$d" ] || continue
    [ -n "$secret" ] && grep -rlaF -- "$secret" "$d"
    find "$d" -name 'BuildKeys.Release.cs*'
  done 2> /dev/null | sort -u | tr '\n' ' ')"
  echo "leaks ${leaks:-none}" >> "$STUB_LOG"
else
  echo "no keys" >> "$STUB_LOG"
fi
[ "$1" = apk ] && cp "$STUB_APK" "$3"
EOF
chmod +x "$WORK/uwrun"
{
  printf 'ANDROID_BUILD_TOOLS=%q\nANDROID_JDK=%q\n' "$ANDROID_BUILD_TOOLS" "$ANDROID_JDK"
  printf 'UW_LAUNCHER=%q\nLW_KEY_DIR=%q\n' "$WORK/uwrun" "$WORK/keys"
} > "$WORK/env.sh"
export STUB_APK="$APK" STUB_LOG="$WORK/uwrun.log" STUB_SCAN="$WORK/out $WORK/tmp $WORK/proj $WORK/repo"
mkdir -p "$WORK/out" "$WORK/tmp"
echo "old" > "$WORK/out/game.apk"
BUILD_TMP="$WORK/tmp"   # (the TMPDIR build_apk.sh makes its build folder in)
script() {  # <0|fail> <name> <build_apk.sh arguments...>: the whole script; its output also kept in script.txt
  local want="$1" name="$2"
  shift 2
  expect "$want" "$name" env TMPDIR="$BUILD_TMP" UW_ENV="$WORK/env.sh" bash "$here/build_apk.sh" "$@"
  cat "$WORK/out.txt" >> "$WORK/script.txt"
}
nothing_left() {  # <what> : no build folder (nor anything else) of build_apk.sh's left in its TMPDIR
  [ -z "$(ls -A "$WORK/tmp")" ] && echo "ok:   ... $1" || { echo "FAILED: build_apk.sh left $(ls -A "$WORK/tmp") in its TMPDIR"; FAILS=$((FAILS + 1)); }
}
script 0 "build_apk.sh (debug) builds, checks and delivers" "$here/.." "$WORK/out/game.apk"
cmp -s "$APK" "$WORK/out/game.apk" && echo "ok:   ... the APK at <out.apk>" || { echo "FAILED: no APK delivered"; FAILS=$((FAILS + 1)); }
[ -z "$(ls -A "$WORK/out" | grep -v '^game\.apk$')" ] && echo "ok:   ... and nothing else beside it" \
  || { echo "FAILED: build files left in $WORK/out"; FAILS=$((FAILS + 1)); }
grep -q "^apk $here/\.\. $WORK/tmp/build_apk\.[A-Za-z0-9]*/unity\.apk\$" "$STUB_LOG" \
  && echo "ok:   ... built in a temporary folder of its own (TMPDIR), not beside <out.apk>" \
  || { echo "FAILED: the build folder is not a temporary one: $(head -1 "$STUB_LOG")"; FAILS=$((FAILS + 1)); }
nothing_left "and its build folder is gone"
grep -qx "no keys" "$STUB_LOG" && echo "ok:   ... and gave uwrun no keys" || { echo "FAILED: a debug build got keys"; FAILS=$((FAILS + 1)); }
grep -qx "version unset unset" "$STUB_LOG" && echo "ok:   ... nor a release version (a test build: ReleaseMode's test app and code)" \
  || { echo "FAILED: a debug build got a release version: $(grep '^version' "$STUB_LOG")"; FAILS=$((FAILS + 1)); }
grep -qx "world unset" "$STUB_LOG" && echo "ok:   ... nor a test world's address" \
  || { echo "FAILED: a debug build got a test world: $(grep '^world' "$STUB_LOG")"; FAILS=$((FAILS + 1)); }

# <out.apk> in a git work tree is refused unless git ignores the path (an APK is never committed; a release APK
# holds the save secret), as uwrun shot refuses a PNG there.
git init -q "$WORK/repo"
: > "$STUB_LOG"
script fail "build_apk.sh refuses an APK into a git work tree that does not ignore it" "$here/.." "$WORK/repo/game.apk"
said "  ... saying why" "the APK cannot go into the repository"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
printf '*.apk\n' > "$WORK/repo/.gitignore"
script 0 "build_apk.sh delivers into a git work tree where git ignores the APK" "$here/.." "$WORK/repo/game.apk"
[ -s "$WORK/repo/game.apk" ] && [ "$(ls -A "$WORK/repo")" = "$(printf '.git\n.gitignore\ngame.apk')" ] \
  && echo "ok:   ... the APK alone (no build folder in the work tree)" || { echo "FAILED: $(ls -A "$WORK/repo")"; FAILS=$((FAILS + 1)); }
rm -f "$WORK/repo/game.apk"
mkdir -p "$WORK/repo/tmp"
BUILD_TMP="$WORK/repo/tmp"
: > "$STUB_LOG"
script fail "build_apk.sh refuses a TMPDIR inside a git work tree for its build folder" "$here/.." "$WORK/out/game.apk"
said "  ... saying why" "is in a git work tree: set TMPDIR to a folder outside every repository"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
[ -z "$(ls -A "$WORK/repo/tmp")" ] && echo "ok:   ... and leaves nothing there" || { echo "FAILED: left $(ls -A "$WORK/repo/tmp")"; FAILS=$((FAILS + 1)); }
rmdir "$WORK/repo/tmp"
BUILD_TMP="$WORK/tmp"
# A fast test APK (WA_FAST: ARM64 alone, IL2CPP's C++ Debug) is uwrun's alone: this build is the full one (both
# ARM libraries, checked), and a release build is never a fast build.
: > "$STUB_LOG"
WA_FAST=1 script fail "build_apk.sh refuses WA_FAST (it is the full build)" "$here/.." "$WORK/out/fast.apk"
said "  ... saying where a fast test APK comes from" "a fast test APK is \`uwrun apk <worktree> <out.apk> fast\`"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
# A test APK without frame pacing (WA_NO_PACING) is uwrun's alone too: every build made here paces its frames.
: > "$STUB_LOG"
WA_NO_PACING=1 script fail "build_apk.sh refuses WA_NO_PACING (its builds always pace their frames)" "$here/.." "$WORK/out/nopacing.apk"
said "  ... saying where a test APK without frame pacing comes from" "a test APK without frame pacing is \`uwrun apk <worktree> <out.apk> nopacing\`"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
# THE TEST-WORLD BUILD (--test-world <file with the address>): uwrun gets a copy of the address in the build folder, for its
# owner alone, and no variable or line holds it; the stand-in's APK is not that app, so nothing is delivered.
printf '%s\n' "$WORLD" > "$WORK/world.txt"
: > "$STUB_LOG"
script fail "build_apk.sh --test-world delivers only an APK of com.lonewolf.arena.world" --test-world "$WORK/world.txt" "$here/.." "$WORK/out/a-TESTWORLD.apk"
said "  ... saying why" "the APK's package is not com.lonewolf.arena.world"
[ ! -e "$WORK/out/a-TESTWORLD.apk" ] && echo "ok:   ... and leaves none" || { echo "FAILED: an APK was delivered"; FAILS=$((FAILS + 1)); }
grep -qE "^world $WORK/tmp/build_apk\.[A-Za-z0-9]*/test-world 600 $(sha256sum < "$WORK/world.txt" | cut -c1-64) 0\$" "$STUB_LOG" \
  && echo "ok:   ... uwrun was given the address in a file of the build folder, for its owner alone, and in no variable" \
  || { echo "FAILED: uwrun was given: $(grep '^world' "$STUB_LOG" | cut -c1-200)"; FAILS=$((FAILS + 1)); }
nothing_left "and its build folder is gone"
: > "$STUB_LOG"
STUB_OLD=1 script fail "build_apk.sh --test-world wants a uwrun that knows such a build" --test-world "$WORK/world.txt" "$here/.." "$WORK/out/a-TESTWORLD.apk"
said "  ... saying what to do" "run Tools/install_uwrun.sh of this project first"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
printf 'http://%s\n' "${WORLD#https://}" > "$WORK/bad_world.txt"
: > "$STUB_LOG"
script fail "build_apk.sh --test-world refuses an address that breaks the rule" --test-world "$WORK/bad_world.txt" "$here/.." "$WORK/out/a-TESTWORLD.apk"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
# The release: --release with the release's version (above every code the game went out with), all checked
# before the key folder is read or anything is built; a version from the environment is refused.
REL=(--release --version-code "$NEXT" --version-name "$NEXT_NAME")
WA_FAST=1 script fail "build_apk.sh --release refuses WA_FAST" "${REL[@]}" "$here/.." "$WORK/out/rel.apk"
said "  ... saying why" "a release build is never a fast build"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before the key folder is read or anything is built" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
WA_NO_PACING=1 script fail "build_apk.sh --release refuses WA_NO_PACING" "${REL[@]}" "$here/.." "$WORK/out/rel.apk"
said "  ... saying why" "a release build is never one without frame pacing"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before the key folder is read or anything is built" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
WA_FAST=0 WA_NO_PACING=0 script 0 "build_apk.sh with WA_FAST=0 and WA_NO_PACING=0 builds as without them" "$here/.." "$WORK/out/game.apk"
grep -q "^apk " "$STUB_LOG" && ! grep -qE " (fast|nopacing)$" "$STUB_LOG" && echo "ok:   ... a full build" || { echo "FAILED: $(head -1 "$STUB_LOG")"; FAILS=$((FAILS + 1)); }
: > "$STUB_LOG"
script fail "build_apk.sh --release needs the release's version code and name" --release "$here/.." "$WORK/out/rel.apk"
said "  ... saying which" "--release needs --version-code <n> and --version-name <x.y.z>"
script fail "  ... both of them" --release --version-code "$NEXT" "$here/.." "$WORK/out/rel.apk"
script fail "a version is only for the release" --version-code "$NEXT" --version-name "$NEXT_NAME" "$here/.." "$WORK/out/rel.apk"
said "  ... saying so" "--version-code is only for the release"
script fail "build_apk.sh --release refuses a code at or below the last release's" --release --version-code "$LAST" \
  --version-name "$NEXT_NAME" "$here/.." "$WORK/out/rel.apk"
said "  ... saying why" "at or below $LAST ($LAST_NAME"
script fail "  ... and a name below the last release's" --release --version-code "$NEXT" --version-name 1.14.0 "$here/.." "$WORK/out/rel.apk"
said "  ... saying why" "lower than $LAST_NAME"
WA_RELEASE_VERSION_CODE="$NEXT" script fail "build_apk.sh refuses a release version from the environment" "$here/.." "$WORK/out/game.apk"
said "  ... saying why" "WA_RELEASE_VERSION_CODE or WA_RELEASE_VERSION_NAME is set"
WA_RELEASE_VERSION_NAME="" script fail "  ... even an empty one, and with --release" "${REL[@]}" "$here/.." "$WORK/out/rel.apk"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... all before the key folder is read or anything is built" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
# A project that holds the real game's package is refused, the release and a test build alike.
mkdir -p "$WORK/realproj/ProjectSettings" "$WORK/realproj/Assets/WolfArena"
touch "$WORK/realproj/ProjectSettings/ProjectVersion.txt"
cp "$LICENCES" "$WORK/realproj/Assets/WolfArena/Licences.txt"
printf 'PlayerSettings:\n  applicationIdentifier:\n    Android: %s\n  buildNumber:\n' "$RELEASE_PACKAGE" \
  > "$WORK/realproj/ProjectSettings/ProjectSettings.asset"
script fail "build_apk.sh --release refuses a project that holds the real game's package" "${REL[@]}" "$WORK/realproj" "$WORK/out/rel.apk"
said "  ... saying why" "the real game's package: a project never does"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
# The test app's project, whose stand-in build stays the test app: the keys must have a declaring half and a
# save secret of 32+ characters before anything is built; then the APK is checked before signing.
mkdir -p "$WORK/proj/ProjectSettings" "$WORK/proj/Assets/WolfArena/Scripts/App" "$WORK/proj/$(dirname "$BUILD_INFO")"
touch "$WORK/proj/ProjectSettings/ProjectVersion.txt"
cp "$LICENCES" "$WORK/proj/Assets/WolfArena/Licences.txt"
cp "$BI" "$WORK/proj/$BUILD_INFO"
printf 'PlayerSettings:\n  applicationIdentifier:\n    Android: com.lonewolf.arena.unity\n  buildNumber:\n' \
  > "$WORK/proj/ProjectSettings/ProjectSettings.asset"
# (whose release it is: the package and the certificate named beside the project, LoneWolfArena/tools/release_identity.txt)
: > "$STUB_LOG"
NAMED="$WORK/tools/release_identity.txt"
script fail "build_apk.sh --release needs the release's certificate named beside the project" "${REL[@]}" "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying which file" "../tools/release_identity.txt does not name the release's certificate"
printf 'package com.lonewolf.another\ncertificate %s\n' "$FP" > "$NAMED"
script fail "build_apk.sh --release stops when the repository names another package" "${REL[@]}" "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying so" "names another package than $RELEASE_PACKAGE"
printf 'package %s\ncertificate %s\n' "$RELEASE_PACKAGE" "$FP" > "$NAMED"
sed -i 's/ReleasePackage = "[^"]*"/ReleasePackage = "com.lonewolf.another"/' "$WORK/proj/$BUILD_INFO"
script fail "  ... or the game does" "${REL[@]}" "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying so" "names another package than $RELEASE_PACKAGE"
cp "$BI" "$WORK/proj/$BUILD_INFO"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
script fail "build_apk.sh --release needs the keys' declaring half (the data lane's BuildKeys.cs)" "${REL[@]}" "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying which" "static partial void Release(ref string saveSecret, ref string[] signers);"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
printf '%s\n' "$DECLARING" > "$WORK/proj/Assets/WolfArena/Scripts/App/BuildKeys.cs"
cp -p "$WORK/keys/save_secret" "$WORK/save_secret.kept"
cp -p "$WORK/short_secret" "$WORK/keys/save_secret"
script fail "build_apk.sh --release stops at a save secret shorter than 32 characters" "${REL[@]}" "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying why" "shorter than 32 characters"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
hex 24 > "$WORK/keys/save_secret"
script fail "build_apk.sh --release stops at a save secret that is not the releases' (tools/save_secret.sha256)" "${REL[@]}" "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying why" "is NOT the one the game's releases were built with"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
cp -p "$WORK/save_secret.kept" "$WORK/keys/save_secret"
mv "$RECORDED" "$WORK/recorded.kept"
script fail "  ... and at the real one while nothing in the repository says which one that is" "${REL[@]}" "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying what to do" "tools/save_secret.sh record"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
mv "$WORK/recorded.kept" "$RECORDED"
OTHER="$(printf 'another certificate' | sha256sum | cut -c1-64)"
printf 'package %s\ncertificate %s\n' "$RELEASE_PACKAGE" "$OTHER" > "$NAMED"
script fail "build_apk.sh --release stops at a key that is not the releases' (tools/release_identity.txt)" "${REL[@]}" "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying why" "the key in the key folder is NOT the release's"
said "  ... with its certificate" "$FP, and the releases are signed with"
said "  ... and the wanted one" "$OTHER (LoneWolfArena/tools/release_identity.txt)"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
printf 'package %s\ncertificate %s\n' "$RELEASE_PACKAGE" "$FP" > "$NAMED"
release_keys_text "$SECRET" "$FP" > "$WORK/keys.expected"
# (<out.apk> in a git work tree that ignores it: the keys must never be there, nor beside it, nor in the build
# folder, while uwrun waits and builds)
: > "$STUB_LOG"
script fail "build_apk.sh --release signs only an APK of $RELEASE_PACKAGE" "${REL[@]}" "$WORK/proj" "$WORK/repo/rel.apk"
said "  ... saying why" "not signed"
grep -qF "release key, certificate SHA-256 $FP (the release's)" "$WORK/out.txt" && echo "ok:   ... with the release's key" \
  || { echo "FAILED: it does not name the release's key"; FAILS=$((FAILS + 1)); }
grep -qx "version $NEXT $NEXT_NAME" "$STUB_LOG" \
  && echo "ok:   ... uwrun was given the release's version with the keys (WA_RELEASE_VERSION_CODE and WA_RELEASE_VERSION_NAME)" \
  || { echo "FAILED: uwrun was not given the release's version: $(grep '^version' "$STUB_LOG")"; FAILS=$((FAILS + 1)); }
[ ! -e "$WORK/repo/rel.apk" ] && echo "ok:   ... and delivers nothing" || { echo "FAILED: an APK was delivered"; FAILS=$((FAILS + 1)); }
grep -qxF "keys pipe $(sha256sum < "$WORK/keys.expected" | cut -c1-64)" "$STUB_LOG" \
  && echo "ok:   ... uwrun was given the keys on a pipe: the save secret and the release certificate" \
  || { echo "FAILED: uwrun was not given the expected keys on a pipe: $(grep '^keys' "$STUB_LOG")"; FAILS=$((FAILS + 1)); }
! grep -q "UW_RELEASE_KEYS" "$STUB_LOG" && echo "ok:   ... and no keys file named" || { echo "FAILED: a keys file was named"; FAILS=$((FAILS + 1)); }
grep -qx "leaks none" "$STUB_LOG" \
  && echo "ok:   ... and while it built no file held the keys in the work tree, beside <out.apk>, in the build folder or the project" \
  || { echo "FAILED: the keys were on disk during the build: $(grep '^leaks' "$STUB_LOG")"; FAILS=$((FAILS + 1)); }
[ -z "$(find "$WORK/out" "$WORK/repo" "$WORK/tmp" -name 'BuildKeys.Release.cs*')" ] && ! grep -rqaF -- "$SECRET" "$WORK/repo" "$WORK/tmp" \
  && echo "ok:   ... nor after it" || { echo "FAILED: the keys are left after the build"; FAILS=$((FAILS + 1)); }
nothing_left "and its build folder is gone"
# A release names the commit it was built from and nothing else in its first log line, which is asked of the APK (above): a
# project with a change that is in no commit is refused before the key folder is read and before the long build.
mkdir -p "$WORK/tree"
cp -R "$WORK/proj" "$WORK/tools" "$WORK/tree/"
git init -q "$WORK/tree"
git -C "$WORK/tree" add -A
git -C "$WORK/tree" -c user.name=stand-in -c user.email=stand-in -c commit.gpgsign=false -c core.hooksPath=/dev/null commit -q -m "stand-in"
: > "$STUB_LOG"
script fail "build_apk.sh --release builds a project whose files are all in a commit" "${REL[@]}" "$WORK/tree/proj" "$WORK/repo/rel.apk"
said "  ... (and signs only an APK of $RELEASE_PACKAGE)" "not signed"
grep -q "^apk " "$STUB_LOG" && echo "ok:   ... it built" || { echo "FAILED: it did not build"; FAILS=$((FAILS + 1)); }
echo "// a change" >> "$WORK/tree/proj/Assets/WolfArena/Scripts/App/BuildKeys.cs"
echo "a new file" > "$WORK/tree/proj/Assets/WolfArena/new.txt"
: > "$STUB_LOG"
script fail "build_apk.sh --release refuses a project with changes that are in no commit" "${REL[@]}" "$WORK/tree/proj" "$WORK/repo/rel.apk"
said "  ... saying why" "a release is built from a commit and nothing else"
said "  ... and which" " M proj/Assets/WolfArena/Scripts/App/BuildKeys.cs"
said "  ... each of them" "?? proj/Assets/WolfArena/new.txt"
[ ! -s "$STUB_LOG" ] && ! grep -q "release key" "$WORK/out.txt" && echo "ok:   ... before the key folder is read or anything is built" \
  || { echo "FAILED: it read the key or built"; FAILS=$((FAILS + 1)); }
# (no key in the key folder: said, and nothing is built)
mv "$KS" "$WORK/release.keystore.kept"
script fail "build_apk.sh --release without a key in the key folder" "${REL[@]}" "$WORK/proj" "$WORK/repo/rel.apk"
said "  ... says what to do, and never to make a new one" "Never make a new one."
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
mv "$WORK/release.keystore.kept" "$KS"
script fail "build_apk.sh refuses a test build of a project that holds the real game's package" "$WORK/realproj" "$WORK/out/dbg.apk"
said "  ... saying why" "the real game's package: a project never does"

if grep -qF -- "$(cat "$PASS")" "$WORK/all.txt"; then
  echo "FAILED: the key's password appeared in the output"
  FAILS=$((FAILS + 1))
else
  echo "ok: the password never appears in any output"
fi
if grep -qF -- "$SECRET" "$WORK/script.txt" || grep -qF -- "${SECRET:0:31}" "$WORK/script.txt"; then
  echo "FAILED: the save secret appeared in build_apk.sh's output"
  FAILS=$((FAILS + 1))
else
  echo "ok: the save secret never appears in build_apk.sh's output"
fi
if grep -qF -- "${WORLD##*/}" "$WORK/all.txt"; then
  echo "FAILED: the test world's address appeared in the output"
  FAILS=$((FAILS + 1))
else
  echo "ok: the test world's address never appears in any output"
fi
if [ "$FAILS" = 0 ]; then
  echo "test_build_apk: OK"
  exit 0
fi
echo "test_build_apk: FAILED ($FAILS)"
exit 1
