#!/usr/bin/env bash
# Builds the signed release APK (arm64-v8a + armeabi-v7a) and checks it; or, for Google Play, the
# signed App Bundle.
#
#   tools/build_apk.sh [preset] [out.apk]        preset defaults to "Android"
#   tools/build_apk.sh Android-AAB out.aab       an App Bundle (any out path that ends in .aab)
#
# Version rule: every APK or bundle that leaves this machine (the download site, a store, a
# tester's or the owner's phone) has a version code no build before it had. Raise version/code in
# every preset of export_presets.cfg and ServerApi.VERSION_CODE (scripts/server_api.gd) together,
# with a new version name (version/name and project.godot's config/version; tests/server_unit.gd
# and tests/run_tests.gd hold them to each other) before such a build, never after: two different
# builds with one code cannot be told apart, neither by Android nor by the server's
# min_version_code, which then cannot keep one of them out. tools/version_codes.txt lists every code
# given out: this script builds only the next free one, and says which line goes in there before the
# build leaves the machine.
#
# App Bundle: Google Play takes only bundles, and builds the APKs phones get from it. Godot makes
# one through its Gradle build: this script unpacks the engine's Gradle template into android/
# (git-ignored), declares the microphone and Wi-Fi as optional (the game runs without them; Play
# would otherwise hide it from phones that lack one), and exports the preset "Android-AAB".
# Needs, on top of the APK build: the Android SDK packages the template names in
# android/build/config.gradle (Platform 36 and Build-Tools 36.1.0 for Godot 4.7.2), a JDK 17 or
# newer, and network access for Gradle's first run. The bundle is signed with the same key as the
# APK: for Play that key is the UPLOAD key. Which key signs what phones get (Play App Signing) is
# the owner's choice in the Play Console: a copy of this key (nothing changes), or Google's own
# (then its SHA-256 goes into LW_EXTRA_SIGNERS, see below). The bundle's own manifest, permissions
# and alignment are read with bundletool: LW_BUNDLETOOL=/path/bundletool.jar, or the one at
# ~/.cache/lonewolf/bundletool.jar (from its releases on GitHub; Unity's Android support has one too).
#
# Signing key: LW_KEYSTORE / LW_KEY_ALIAS / LW_KEY_PASS. When LW_KEYSTORE is not set, the key in
# ~/.lonewolf/release.keystore is used (password in release.pass next to it, both outside the
# repository); the owner keeps a backup of the three files to restore in a new environment. A new
# key is only made with LW_NEW_KEY=1 (updates signed with it no longer install over the game
# already on phones). Never commit keystores or passwords. tools/release_identity.txt (committed) names
# the SHA-256 of the certificate the releases are signed with: a key with another one stops the build.
# A new game's own goes in there first (tools/qa/release_identity.py switch, with its package).
# The certificate's SHA-256 goes into the game, which refuses to count matches when it runs
# from an APK signed with another key. Stores that re-sign the APKs they deliver (Google Play
# App Signing) use their own key: list its SHA-256 (from the store's console) in
# LW_EXTRA_SIGNERS, space-separated, so it counts too.
# The save-signing secret lives next to the keystore (~/.lonewolf/save_secret, or LW_SAVE_SECRET)
# and must stay the same for every release signed with that key: a new one resets every player's
# profile on update. tools/save_secret.sha256 (committed; tools/save_secret.sh record writes it once)
# says which secret that is: any other one, and a missing file, stop the build. A secret is only
# created together with a new keystore (or with LW_NEW_SAVE_SECRET=1), and never for a game whose
# secret is recorded there; otherwise a missing secret stops the build.
# Both go into res://build_keys.gd for the export (compiled into the APK, never a plain file);
# the file is git-ignored and deleted again when the script ends.
# Needs: godot 4.7.2 + Android export templates, Android SDK build-tools 35 or newer (apksigner,
# aapt, zipalign for 16 KB pages), and Godot editor settings pointing at the SDK and JDK. What is
# missing is said first, before anything is built. On a new machine make a build long before the
# release day all the same, and give it to nobody: it shows what else is missing, and uses up no
# version code.
set -euo pipefail
cd "$(dirname "$0")/.."
PRESET="${1:-Android}"
OUT="${2:-build/LoneWolfArena.apk}"
AAB=0
if [[ "$OUT" == *.aab ]] || [ "$PRESET" = "Android-AAB" ]; then
  AAB=1
  PRESET="Android-AAB"
  [[ "$OUT" == *.aab ]] || OUT="build/LoneWolfArena.aab"
fi
# A preset with the custom feature "qa" (the CI emulator test's "Android-x86_64") logs the game's
# progress markers and integrity results (Guard.logs_marks): never a build for players.
if awk -v want="name=\"$PRESET\"" '/^\[/ {on = 0} $0 == want {on = 1} on && /^custom_features=/' export_presets.cfg \
    | grep -qE '^custom_features="([^"]*,)? *qa *(,[^"]*)?"$'; then
  echo "ERROR: preset $PRESET has the custom feature qa (the CI emulator test's build); build players' APKs from Android or Android-AAB"
  exit 1
fi

# Every Android preset asks only for the permissions in tools/permissions.txt and allows no backup.
python3 tools/qa/check_manifest.py presets export_presets.cfg

# The version code is the first free one, the version name a new one (tools/version_codes.txt).
preset() {  # <key>: its value in this build's preset
  awk -v want="name=\"$PRESET\"" -v key="$1=" '/^\[preset\.[0-9]+\]$/ {on = 0} $0 == want {on = 1}
    on && index($0, key) == 1 {v = substr($0, length(key) + 1); gsub(/"/, "", v); print v; exit}' export_presets.cfg
}
CODE="$(preset version/code)"
NAME="$(preset version/name)"
[[ "$CODE" =~ ^[1-9][0-9]*$ ]] && [ -n "$NAME" ] || { echo "ERROR: no version/code or version/name in preset $PRESET"; exit 1; }
[ -f tools/version_codes.txt ] || { echo "ERROR: no tools/version_codes.txt: nothing says which version codes were given out"; exit 1; }
awk -v code="$CODE" -v name="$NAME" '
  function stop(why) { print "ERROR: " why; bad = 1; exit 1 }
  /^#/ || !NF {next}
  !/^[1-9][0-9]* [^ ]+ [0-9]+-[0-9]+-[0-9]+$/ {stop(FILENAME " has a line that is no line of it: " $0)}
  {if ($1 + 0 > last) last = $1 + 0}
  $1 == code {same = $2 ", " $3}
  $2 == name && $1 != code {other = $1 ", " $3}
  END {
    if (bad) exit 1
    new = ": raise both in every preset, and ServerApi.VERSION_CODE (Version rule above)"
    if (same) stop("version code " code " was given out already (" same ")" new)
    if (!last) stop(FILENAME " names no version code")
    if (code < last) stop("version code " code " is below " last ", which was given out already" new)
    if (code > last + 1) stop(FILENAME " says nothing of the codes from " last + 1 " to " code - 1 ": add a line for each, given out or not")
    if (other) stop("version name " name " was given out already (code " other ")" new)
  }' tools/version_codes.txt

# What this machine needs, asked before the key is read and before the import, the tests and the export.
LACKS=""
lacks() { LACKS+=$'\n'"  - $*"; }
for tool in godot java keytool unzip; do command -v "$tool" > /dev/null || lacks "$tool (on PATH)"; done
SETTINGS="${XDG_CONFIG_HOME:-$HOME/.config}/godot/editor_settings-4.7.tres"
SDK="$(sed -n 's/^.*android_sdk_path *= *"\(.*\)".*$/\1/p' "$SETTINGS" 2> /dev/null | head -n 1 || true)"
[ -n "$SDK" ] || lacks "the Android SDK's folder in Godot's editor settings (export/android/android_sdk_path in $SETTINGS)"
TPL="$(ls -d "${XDG_DATA_HOME:-$HOME/.local/share}"/godot/export_templates/* 2> /dev/null | sort -V | tail -n 1 || true)"
BUNDLETOOL="${LW_BUNDLETOOL:-$HOME/.cache/lonewolf/bundletool.jar}"
if [ "$AAB" = 1 ]; then
  if [ -f "$TPL/android_source.zip" ]; then
    # (the SDK packages the Gradle template builds with: a missing one fails deep inside Gradle)
    GRADLE_USES="$(unzip -p "$TPL/android_source.zip" config.gradle)"
    NEED_BT="$(sed -n "s/.*buildTools *: *'\([^']*\)'.*/\1/p" <<< "$GRADLE_USES" | head -n 1)"
    NEED_API="$(sed -n "s/.*compileSdk *: *\([0-9]*\).*/\1/p" <<< "$GRADLE_USES" | head -n 1)"
    [ -d "$SDK/build-tools/$NEED_BT" ] && [ -d "$SDK/platforms/android-$NEED_API" ] \
      || lacks "Android SDK Build-Tools $NEED_BT and Platform $NEED_API in $SDK (sdkmanager \"build-tools;$NEED_BT\" \"platforms;android-$NEED_API\")"
  else
    lacks "Godot's Android export templates (android_source.zip in ${TPL:-export_templates})"
  fi
  [ -f "$BUNDLETOOL" ] || lacks "bundletool ($BUNDLETOOL, or LW_BUNDLETOOL=<the jar>): nothing else can read a bundle's manifest"
else
  [ -f "$TPL/android_release.apk" ] || lacks "Godot's Android export templates (android_release.apk in ${TPL:-export_templates})"
  BT="$(ls -d "$SDK"/build-tools/* 2> /dev/null | sort -V | tail -n 1 || true)"
  WHY="$(tools/apk_config_changes.sh --tools "$BT")" && [ -x "$BT/aapt" ] && [ -x "$BT/aapt2" ] \
    || lacks "good Android SDK build-tools in $SDK (${WHY:-no aapt or no aapt2 in $BT})"
fi
[ -z "$LACKS" ] || { echo "ERROR: this machine cannot make a release build yet. It lacks:$LACKS"; exit 1; }

# (a new key or save secret is only for a brand-new game: updates with one would lock every player out)
brand_new_game_only() {
  [ ! -f tools/save_secret.sha256 ] || {
    echo "ERROR: $1: this game has players (tools/save_secret.sha256 names its save secret), so it never gets a"
    echo "new release key or save secret. Restore the owner's backup (release.keystore, release.pass, save_secret)."
    exit 1
  }
}

if [ -z "${LW_KEYSTORE:-}" ]; then
  mkdir -p "$HOME/.lonewolf"
  chmod 700 "$HOME/.lonewolf"
  LW_KEYSTORE="$HOME/.lonewolf/release.keystore"
  LW_KEY_ALIAS="lonewolf"
  if [ ! -f "$LW_KEYSTORE" ] && [ "${LW_NEW_KEY:-0}" != "1" ]; then
    # Every update has to be signed with the same key or it will not install over the game
    # already on the phones: a fresh environment restores the owner's backup instead.
    echo "No release key in $HOME/.lonewolf. Restore the owner's backup there (release.keystore,"
    echo "release.pass, save_secret; chmod 600). Only for a brand-new game: LW_NEW_KEY=1 $0"
    exit 1
  fi
  if [ ! -f "$LW_KEYSTORE" ]; then
    brand_new_game_only LW_NEW_KEY
    head -c 24 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' > "$HOME/.lonewolf/release.pass"
    chmod 600 "$HOME/.lonewolf/release.pass"
    keytool -genkeypair -noprompt -keystore "$LW_KEYSTORE" -alias "$LW_KEY_ALIAS" -keyalg RSA -keysize 4096 \
      -validity 10000 -storepass:file "$HOME/.lonewolf/release.pass" \
      -keypass:file "$HOME/.lonewolf/release.pass" -dname "CN=Lone Wolf Arena" 2>/dev/null
    echo "created new release key: $LW_KEYSTORE"
    NEW_KEY=1
  fi
  LW_KEY_PASS="$(cat "$HOME/.lonewolf/release.pass")"
fi

# Certificate fingerprint(s) and the save secret -> build_keys.gd (read by autoload/guard.gd).
# keytool gets the password through its environment only (not its command line). Godot's
# export hands it to apksigner on the command line for the few seconds of signing; on the
# default path it is stored next to the keystore anyway.
: "${LW_KEY_ALIAS:?set LW_KEY_ALIAS (the key alias in LW_KEYSTORE)}" "${LW_KEY_PASS:?set LW_KEY_PASS (the keystore password)}"
export -n LW_KEY_PASS 2>/dev/null || true
SIGNER="$(LW_KEY_PASS="$LW_KEY_PASS" keytool -list -v -keystore "$LW_KEYSTORE" -alias "$LW_KEY_ALIAS" -storepass:env LW_KEY_PASS 2>/dev/null \
  | grep -m1 "SHA256:" | sed 's/.*SHA256: *//' | tr -d ':' | tr 'A-F' 'a-f')"
[[ "$SIGNER" =~ ^[0-9a-f]{64}$ ]] || { echo "could not read the certificate fingerprint"; exit 1; }
# (the key of the game's releases, or nothing is built: tools/release_identity.txt)
WANTED="$(sed -n 's/^certificate //p' tools/release_identity.txt)"
if [ "$SIGNER" != "$WANTED" ]; then
  echo "ERROR: $LW_KEYSTORE is NOT the key of the game's releases: the SHA-256 of its certificate is"
  echo "$SIGNER, the releases' is"
  echo "${WANTED:-(none)} (tools/release_identity.txt). No phone that has the game installs a build signed with"
  echo "another key: restore the owner's backup. Only a new game takes a new key, after"
  echo "  python3 tools/qa/release_identity.py switch <package> <the new certificate's SHA-256>"
  exit 1
fi
SIGNERS="\"$SIGNER\""
for extra in ${LW_EXTRA_SIGNERS:-}; do
  extra="$(echo "$extra" | tr -d ':' | tr 'A-F' 'a-f')"
  [[ "$extra" =~ ^[0-9a-f]{64}$ ]] || { echo "LW_EXTRA_SIGNERS: not a SHA-256: $extra"; exit 1; }
  SIGNERS="$SIGNERS, \"$extra\""
done

SECRET_SRC="${LW_SAVE_SECRET:-$(dirname "$LW_KEYSTORE")/save_secret}"
if [ ! -f "$SECRET_SRC" ]; then
  if [ -n "${LW_SAVE_SECRET:-}" ] || { [ "${NEW_KEY:-0}" != 1 ] && [ "${LW_NEW_SAVE_SECRET:-0}" != 1 ]; }; then
    echo "ERROR: no save-signing secret at $SECRET_SRC. Copy the one used for the previous release"
    echo "(a new one resets every player's profile on update); LW_NEW_SAVE_SECRET=1 makes a new one."
    exit 1
  fi
  brand_new_game_only LW_NEW_SAVE_SECRET
  (umask 077; head -c 24 /dev/urandom | od -An -tx1 | tr -d ' \n' > "$SECRET_SRC")
  echo "created save-signing secret: $SECRET_SRC"
fi
SECRET="$(tr -d ' \n' < "$SECRET_SRC")"
[[ "$SECRET" =~ ^[0-9a-f]{32,}$ ]] || { echo "save-signing secret in $SECRET_SRC is not 32+ hex digits"; exit 1; }
# (the one of the game's releases, or nothing is built: tools/save_secret.sh)
tools/save_secret.sh check "$SECRET_SRC"

trap 'rm -f build_keys.gd build_keys.gd.uid; if [ "$AAB" = 1 ]; then rm -rf android; fi' EXIT
(umask 077; printf '# Written by tools/build_apk.sh for one build and deleted after it. Never commit.\nconst SIGNERS := [%s]\nconst SAVE_SECRET := "%s"\n' \
  "$SIGNERS" "$SECRET" > build_keys.gd)

# A fresh checkout's first import can exit non-zero before the class cache exists; retry once.
godot --headless --path . --import > build_import.log 2>&1 || godot --headless --path . --import > build_import.log 2>&1 \
  || { tail -30 build_import.log; exit 1; }
rm -f build_import.log
godot --headless --path . res://tests/check.tscn
godot --headless --path . res://tests/run_tests.tscn

if [ "$AAB" = 1 ]; then
  # The engine's Gradle template, fresh for every build (what the editor's "Install Android Build
  # Template" does): unpacked, marked with the engine's version, hidden from the importer.
  rm -rf android
  mkdir -p android/build
  unzip -q "$TPL/android_source.zip" -d android/build
  basename "$TPL" > android/.build_version
  touch android/build/.gdignore
  # Voice and PLAY WITHOUT INTERNET are optional: without these two lines the permissions imply that
  # a microphone and Wi-Fi are required, and Play hides the game from devices that lack one.
  python3 - android/build/src/main/AndroidManifest.xml <<'PY'
import sys
p = sys.argv[1]
t = open(p).read()
add = ('    <uses-feature android:name="android.hardware.microphone" android:required="false" />\n'
       '    <uses-feature android:name="android.hardware.wifi" android:required="false" />\n\n')
i = t.index("    <application")
open(p, "w").write(t[:i] + add + t[i:])
PY
  # More Android setting changes ride out without the game closing (tools/apk_config_changes.py).
  python3 tools/apk_config_changes.py manifest android/build/src/main/AndroidManifest.xml
  # No game file leaves the phone in a backup or a device-to-device transfer (tools/apk_backup_rules.py).
  python3 tools/apk_backup_rules.py gradle android/build
  # No Gradle daemon left behind (it would idle with more than a gigabyte of memory).
  export GRADLE_OPTS="${GRADLE_OPTS:-} -Dorg.gradle.daemon=false"
fi

mkdir -p "$(dirname "$OUT")"
GODOT_ANDROID_KEYSTORE_RELEASE_PATH="$LW_KEYSTORE" GODOT_ANDROID_KEYSTORE_RELEASE_USER="$LW_KEY_ALIAS" \
GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD="$LW_KEY_PASS" \
  godot --headless --path . --export-release "$PRESET" "$OUT"
test -s "$OUT"

record_it() {
  echo "Before this build leaves this machine, add its line to tools/version_codes.txt and commit it"
  echo "(the next build then needs a new version code):"
  echo "  $CODE $NAME $(date +%F)"
}

# Checks: signature, permissions, size. Each tool's whole output is captured first:
# with pipefail, "tool | grep -q" fails when grep stops reading early (the tool gets SIGPIPE).
if [ "$AAB" = 1 ]; then
  # A bundle is signed as a jar (the upload key); phones get APKs Play signs.
  CERT="$(keytool -printcert -jarfile "$OUT" 2>/dev/null)"
  SIGNED="$(grep -m1 "SHA256:" <<< "$CERT" | sed 's/.*SHA256: *//' | tr -d ':' | tr 'A-F' 'a-f')"
  echo "bundle signer SHA-256: $SIGNED"
  [ "$SIGNED" = "$SIGNER" ] || { echo "ERROR: bundle signer $SIGNED is not the key the game expects ($SIGNER)"; exit 1; }
  FILES="$(unzip -l "$OUT")"
  grep -q "assets/build_keys.gdc" <<< "$FILES" || { echo "ERROR: the build keys are missing from the bundle"; exit 1; }
  if grep -qE "build_(signer|secret)\.txt|build_keys\.gd$" <<< "$FILES"; then
    echo "ERROR: the bundle carries a plain build key file"; exit 1
  fi
  grep -q "base/lib/arm64-v8a/libgodot_android.so" <<< "$FILES" || { echo "ERROR: no 64-bit library in the bundle"; exit 1; }
  for f in wa_backup_rules wa_data_extraction_rules; do
    grep -q "base/res/xml/$f.xml" <<< "$FILES" || { echo "ERROR: the bundle lacks its backup rules (res/xml/$f.xml)"; exit 1; }
  done
  java -jar "$BUNDLETOOL" validate --bundle="$OUT" > /dev/null
  MANIFEST="$(java -jar "$BUNDLETOOL" dump manifest --bundle="$OUT")"
  grep -oE '(package|android:versionCode|android:versionName|android:minSdkVersion|android:targetSdkVersion)="[^"]*"' <<< "$MANIFEST" | sort -u | tr '\n' ' '; echo
  grep -oE '<uses-permission[^>]*android:name="[^"]+"' <<< "$MANIFEST" | sed 's/.*android:name="//; s/"$//' | sort -u || true
  # Only the permissions in tools/permissions.txt, not debuggable, no backup, and the backup rules.
  python3 tools/qa/check_manifest.py manifest <(printf '%s\n' "$MANIFEST")
  for f in microphone wifi; do
    grep -qE "<uses-feature[^>]*android.hardware.$f\"[^>]*android:required=\"false\"|<uses-feature[^>]*android:required=\"false\"[^>]*android.hardware.$f\"" <<< "$MANIFEST" \
      || { echo "ERROR: the bundle does not declare android.hardware.$f as optional"; exit 1; }
  done
  CONFIG="$(java -jar "$BUNDLETOOL" dump config --bundle="$OUT")"
  grep -q "PAGE_ALIGNMENT_16K" <<< "$CONFIG" \
    || { echo "ERROR: the bundle's native libraries are not aligned for 16 KB pages"; exit 1; }
  python3 tools/qa/check_libs.py "$OUT"
  CFG="$(grep -oE 'android:configChanges="[^"]*"' <<< "$MANIFEST" | head -1)"
  echo "$CFG"
  grep -qE 'fontScale|0x5000ffff' <<< "$CFG" \
    || { echo "ERROR: the bundle's game screen does not ride out font-size changes (configChanges)"; exit 1; }
  echo "bundle manifest, permissions, backup rules, optional features, setting changes and 16 KB alignment: ok"
  ls -la "$OUT"
  record_it
  exit 0
fi
# More Android setting changes ride out without the game closing (tools/apk_config_changes.py says
# which and why) and the backup rules keep every game file on the phone (tools/apk_backup_rules.py):
# the exported APK gets both, then it is aligned and signed again with the same key.
LW_KEY_PASS="$LW_KEY_PASS" tools/apk_config_changes.sh "$OUT" "$LW_KEYSTORE" "$LW_KEY_ALIAS" "$BT"
CERTS="$("$BT/apksigner" verify --print-certs "$OUT" 2>/dev/null)"
grep -E "Signer #1 certificate (DN|SHA-256)" <<< "$CERTS"
# The game must accept its own signature, or every match would be voided.
SIGNED="$(grep -m1 "Signer #1 certificate SHA-256" <<< "$CERTS" | sed 's/.*: *//')"
[ "$SIGNED" = "$SIGNER" ] || { echo "ERROR: APK signer $SIGNED is not the key the game expects ($SIGNER)"; exit 1; }
# The keys ship compiled, and no plain key file does.
FILES="$(unzip -l "$OUT")"
grep -q "assets/build_keys.gdc" <<< "$FILES" || { echo "ERROR: the build keys are missing from the APK"; exit 1; }
if grep -qE "build_(signer|secret)\.txt|build_keys\.gd$" <<< "$FILES"; then
  echo "ERROR: the APK carries a plain build key file"; exit 1
fi
BADGING="$("$BT/aapt" dump badging "$OUT")"
grep -E "^package:|uses-permission|sdkVersion|native-code" <<< "$BADGING"
# Permissions only from tools/permissions.txt (which says why each), not debuggable, no backup, and
# the backup rules that keep every game file on the phone (tools/apk_backup_rules.py): anything
# else (location, ...) fails the build; CI checks the same.
python3 tools/qa/check_manifest.py apk "$OUT" "$BT/aapt2"
python3 tools/qa/check_libs.py "$OUT"
ls -la "$OUT"
record_it
